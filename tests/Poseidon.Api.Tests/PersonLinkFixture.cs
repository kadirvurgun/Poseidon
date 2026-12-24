using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;

namespace Poseidon.Api.Tests;

// NP-01/02 safety QA5: every second-person step that feeds GO or RELEASE needs the deciding account and every earlier writer resolved to a person
// (PersonAccounts.Distinct). In the field HR has linked the accounts before; in the synthetic tests the accounts are made up per test. This fixture plays
// that HR precondition, test-side only: before a request to one of the decision routes below, every account that acted on this host and has no approved
// link gets one (an approved, ended link to a synthetic person of its own: resolved, never a second account of another person); on the routes that did not
// ask for a link before QA5 the deciding account gets an active link too. The refusals themselves are tested with Skip (SecondPersonLinkApiTests) and
// with the explicit link: false / linkVerifier: false paths of the earlier tests. It never links an account to the person of another account.
internal sealed class PersonLinkFixture(Func<string> connection)
{
    private readonly ConcurrentDictionary<Guid, Guid> seen = new();
    private readonly ConcurrentDictionary<Guid, byte> skip = new();
    private readonly SemaphoreSlim gate = new(1, 1);
    // Routes that asked for an active link of the decider before QA5: their tests link the decider themselves.
    private static readonly Regex Writers = new(@"^(POST /api/v1/readiness-changes/[^/]+/[^/]+/[^/]+/confirm|GET /api/v1/readiness-changes/[^/]+/[^/]+/[^/]+|POST /api/v1/vessels/[^/]+/certificates/[^/]+/verification-assertions|" +
        @"POST /api/v1/vessels/[^/]+/crew/[^/]+/certificates/[^/]+/verification|POST /api/v1/vessels/[^/]+/crew/[^/]+/competence/[^/]+/sign-off|POST /api/v1/work-orders/[^/]+/execution/transitions)$", RegexOptions.CultureInvariant);
    // Routes that compare persons both ways since QA5.
    private static readonly Regex Deciders = new(@"^POST /api/v1/(tug-weather/[^/]+/review|tug-weather/[^/]+/withdraw/decision|tug-tow-equipment/[^/]+/verifications|tug-assignments/[^/]+/respond|" +
        @"towage-plans/[^/]+/decisions|hse/risk-assessments/[^/]+/review|tug-readiness/decisions|defects/[^/]+/lifecycle/assess|maintenance-plan/[^/]+/[^/]+/postponements/[^/]+/decision|" +
        @"company-rules/[^/]+/decision|tenant-definitions/[^/]+/decision|vessels/[^/]+/crew/work-rest/ledgers/[^/]+/state|vessels/[^/]+/crew/work-rest/ledgers/[^/]+/signatures|vessels/[^/]+/crew/work-rest/exceptions/[^/]+/decision|safety-records/[^/]+/steps|safety-events/[^/]+/close|" +
        // Safety QA6: verification of evidence, defect verification/effectiveness/closure, investigation review and action steps, the IN_FORCE qualification step.
        @"verifications/[^/]+/events|defects/[^/]+/lifecycle/(verify|effectiveness|close)|safety-events/[^/]+/investigation/review|safety-events/[^/]+/actions/[^/]+/steps|" +
        @"regulatory-source-governance/[^/]+/events)$", RegexOptions.CultureInvariant);

    private const string Author = "person-link-fixture";
    // A test that links an account itself takes the place of the fixture: the fixture's active link of that account ends (it stays approved, so it still resolves).
    internal static async Task Yield(PoseidonDbContext db, IEnumerable<Guid> accounts, CancellationToken ct)
    {
        var ids = accounts.ToArray(); var now = DateTimeOffset.UtcNow;
        foreach (var link in await db.HrPersonAccounts.Where(l => ids.Contains(l.AccountId) && l.State == "Active" && l.Authors.Contains(Author)).ToArrayAsync(ct)) { link.State = "Ended"; link.EndedBy = "synthetic-approver"; link.EndedAt = now; }
        await db.SaveChangesAsync(ct);
    }
    private volatile bool off;
    // A test whose requests are all refused probes (it asserts that nothing is written) plays no HR precondition.
    internal void Off() => off = true;
    // An account that the test keeps without a person link.
    internal void Skip(params Guid[] accounts) { foreach (var a in accounts) skip[a] = 0; }
    internal IStartupFilter StartupFilter() => new Filter(this);

    private async Task Before(HttpContext context)
    {
        if (off) return;
        var auth = await context.AuthenticateAsync("DirectorySynthetic"); if (!auth.Succeeded) return;
        if (context.RequestServices.GetRequiredService<ActorResolver>().Resolve(auth.Principal!) is not { } actor) return;
        seen[actor.Id] = actor.TenantId;
        var route = context.Request.Method + " " + (context.Request.Path.Value ?? "");
        bool writers = Writers.IsMatch(route), decider = Deciders.IsMatch(route); if (!writers && !decider) return;
        await gate.WaitAsync(context.RequestAborted);
        try
        {
            await using var db = new PoseidonDbContext(SeedImporter.Options(connection()), actor.TenantId, new("synthetic-hr", "User", "person-link-fixture"));
            var others = seen.Where(s => s.Value == actor.TenantId && s.Key != actor.Id && !skip.ContainsKey(s.Key)).Select(s => s.Key).ToArray();
            var known = (await db.HrPersonAccounts.AsNoTracking().Where(l => others.Contains(l.AccountId) && l.ApprovedBy != null).Select(l => l.AccountId).ToArrayAsync()).ToHashSet();
            foreach (var account in others.Where(o => !known.Contains(o))) await Link(db, actor.TenantId, account, active: false);
            if (decider && !skip.ContainsKey(actor.Id) && !await db.HrPersonAccounts.AnyAsync(l => l.AccountId == actor.Id && l.State == "Active" && l.ApprovedBy != null)) await Link(db, actor.TenantId, actor.Id, active: true);
            await db.SaveChangesAsync();
        }
        finally { gate.Release(); }
    }

    private static async Task Link(PoseidonDbContext db, Guid tenant, Guid account, bool active)
    {
        var now = DateTimeOffset.UtcNow; var person = Guid.NewGuid(); var employment = Guid.NewGuid();
        var company = await db.Vessels.AsNoTracking().Where(v => v.TenantId == tenant).Select(v => v.CompanyId).FirstAsync();
        db.Persons.Add(new() { TenantId = tenant, Id = person, Provenance = "SyntheticUnverified" });
        db.Employments.Add(new() { TenantId = tenant, Id = employment, PersonId = person, LegalEntityId = company, EmployeeNo = "SYN-" + employment.ToString("N")[..8], EmploymentType = "Employee",
            StartAt = now.AddDays(-30), CreatedBy = "synthetic-test", CreatedAt = now });
        db.HrPersonAccounts.Add(new() { TenantId = tenant, Id = Guid.NewGuid(), EmploymentId = employment, PersonId = person, LegalEntityId = company, AccountId = account, State = active ? "Active" : "Ended",
            Authors = [Author], CreatedBy = "synthetic-test", CreatedAt = now, ApprovedBy = "synthetic-approver", ApprovedAt = now, EndedBy = active ? null : "synthetic-approver", EndedAt = active ? null : now });
    }

    private sealed class Filter(PersonLinkFixture fixture) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, invoke) => { await fixture.Before(context); await invoke(context); });
            next(app);
        };
    }
}
