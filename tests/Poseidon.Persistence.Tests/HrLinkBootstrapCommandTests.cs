using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence.Seeding;
using Testcontainers.PostgreSql;
using Xunit;

namespace Poseidon.Persistence.Tests;

// NP-02 safety QA7, finding 7: the argument checks of 'hr-link-bootstrap' that need no database.
[Trait("Category", "Unit")]
[Trait("Requirement", "NP-02")]
public sealed class HrLinkBootstrapCommandTests
{
    [Fact]
    public async Task Wrong_arguments_and_an_invalid_operator_name_are_refused_before_any_database_access()
    {
        const string unreachable = "Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused";
        var output = new StringWriter();
        Assert.Equal(2, await HrLinkBootstrapCommand.RunAsync(unreachable, ["hr-link-bootstrap", "DEMO-A"], () => null, new StringReader(""), output, TestContext.Current.CancellationToken));
        Assert.Equal(2, await HrLinkBootstrapCommand.RunAsync(unreachable, ["hr-link-bootstrap", "DEMO-A", "not-a-guid", "ops.lead"], () => null, new StringReader(""), output, TestContext.Current.CancellationToken));
        // A tenant account id is never an operator name.
        Assert.Equal(2, await HrLinkBootstrapCommand.RunAsync(unreachable, ["hr-link-bootstrap", "DEMO-A", Guid.NewGuid().ToString(), Guid.NewGuid().ToString()], () => null, new StringReader(""), output, TestContext.Current.CancellationToken));
        Assert.Empty(output.ToString());
    }
}

// The whole command against a real PostgreSQL. DEFERRED locally (no Docker); CI runs it.
[Trait("Category", "Integration")]
[Trait("Requirement", "NP-02")]
public sealed class HrLinkBootstrapCommandPostgresTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer container = new PostgreSqlBuilder("postgres:18.6").Build();
    public async ValueTask InitializeAsync() => await container.StartAsync(TestContext.Current.CancellationToken);
    public async ValueTask DisposeAsync() => await container.DisposeAsync();
    private const string Reason = "FICTIONAL identity checked in person against the employment record";
    private static readonly Guid Tenant = IdentityAdoptCommandTests.Tenant;

    // A proposed link as the API writes it: a new synthetic person, an active employment, one proposing HR account.
    private static async Task<Guid> Proposed(string connection, Guid account, Guid proposer, CancellationToken ct)
    {
        await using var db = new PoseidonDbContext(SeedImporter.Options(connection), Tenant, new ActorContext("system:test", "System", "setup"));
        var company = await db.Vessels.AsNoTracking().Select(v => v.CompanyId).FirstAsync(ct); var now = DateTimeOffset.UtcNow; var person = Guid.NewGuid(); var employment = Guid.NewGuid(); var id = Guid.NewGuid();
        db.Persons.Add(new() { TenantId = Tenant, Id = person, Provenance = "SyntheticUnverified" });
        db.Employments.Add(new() { TenantId = Tenant, Id = employment, PersonId = person, LegalEntityId = company, EmployeeNo = "SYN-" + employment.ToString("N")[..8], EmploymentType = "Employee",
            StartAt = now.AddDays(-30), CreatedBy = "synthetic-test", CreatedAt = now,
            // The command links only an Active employment (the entity default is Draft); CK_Employment_State wants an activator other than the creator.
            State = "Active", ActivatedBy = "synthetic-approver", ActivatedAt = now });
        db.HrPersonAccounts.Add(new() { TenantId = Tenant, Id = id, EmploymentId = employment, PersonId = person, LegalEntityId = company, AccountId = account, Authors = [proposer.ToString()],
            CreatedBy = proposer.ToString(), CreatedAt = now });
        await db.SaveChangesAsync(ct);
        return id;
    }
    // QA8 finding 4: a human account of the tenant as the invitation flow writes it (test database only): invited by an administrator, then accepted.
    private static async Task Human(string connection, Guid account, CancellationToken ct, bool accepted = true)
    {
        await using var db = new PoseidonDbContext(SeedImporter.Options(connection), Tenant, new ActorContext("system:test", "System", "setup"));
        var now = DateTimeOffset.UtcNow; var membership = Guid.NewGuid();
        var user = new UserAccount { TenantId = Tenant, Id = account, Issuer = "https://fictional-invited.example", Subject = null, Source = HrLinkBootstrapCommand.Provisioned, CreatedAt = now };
        var member = new AccountMembership { TenantId = Tenant, Id = membership, AccountId = account, Status = "Invited", StatusReason = "AdminInvitation", StatusChangedAt = now, AccessRevision = 0,
            Source = HrLinkBootstrapCommand.Provisioned, CreatedAt = now };
        var invitation = new MembershipInvitation { TenantId = Tenant, Id = Guid.NewGuid(), MembershipId = membership, TokenHash = new string('b', 48) + membership.ToString("N")[..16], Status = "Pending",
            CreatedAt = now, ExpiresAt = now.AddDays(1), CreatedBy = "synthetic-admin" };
        db.UserAccounts.Add(user); db.AccountMemberships.Add(member); db.MembershipInvitations.Add(invitation);
        await db.SaveChangesAsync(ct);
        if (!accepted) return;
        user.Subject = "fictional-" + account.ToString("N"); member.Status = "Active"; member.StatusReason = "InvitationAccepted"; member.AccessRevision += 1;
        invitation.Status = "Accepted"; invitation.ClosedAt = now;
        await db.SaveChangesAsync(ct);
    }
    private static Task<int> Run(string connection, Guid link, string? reason, string name = "ops.lead") =>
        HrLinkBootstrapCommand.RunAsync(connection, ["hr-link-bootstrap", "DEMO-A", link.ToString(), name], () => reason, new StringReader(""), new StringWriter(), TestContext.Current.CancellationToken);

    [Fact]
    public async Task A_named_operator_approves_two_cross_proposed_links_with_a_reason_and_then_the_tenant_decides_itself()
    {
        var ct = TestContext.Current.CancellationToken; var connection = container.GetConnectionString();
        await using (var setup = new PoseidonDbContext(SeedImporter.Options(connection, SeedValidationTests.Demo()), Guid.Empty, ActorContext.SeedImport(), administrativeImport: true))
            await setup.Database.MigrateAsync(ct);
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid(), unaccepted = Guid.NewGuid(), unknown = Guid.NewGuid();
        foreach (var account in new[] { a, b, c }) await Human(connection, account, ct);
        await Human(connection, unaccepted, ct, accepted: false);
        var forB = await Proposed(connection, b, a, ct); var forA = await Proposed(connection, a, b, ct); var forC = await Proposed(connection, c, a, ct);
        // QA8 finding 4: an account that is no human account of the tenant (unknown here, or an invitation never accepted) is never linked by the operator.
        var forUnknown = await Proposed(connection, unknown, a, ct); var forUnaccepted = await Proposed(connection, unaccepted, a, ct);
        Assert.Equal(2, await Run(connection, forUnknown, Reason));
        Assert.Equal(2, await Run(connection, forUnaccepted, Reason));
        // No identity-check reason: refused, nothing written.
        Assert.Equal(2, await Run(connection, forB, null));
        Assert.Equal(2, await Run(connection, forB, "checked"));
        Assert.Equal(0, await Run(connection, forB, Reason));
        Assert.Equal(0, await Run(connection, forA, Reason, "ops.second"));
        // The cap: a third link is refused; from now on only the API approval (ApprovalRefusal) links accounts.
        Assert.Equal(2, await Run(connection, forC, Reason));
        await using var db = new PoseidonDbContext(SeedImporter.Options(connection), Tenant, new ActorContext("system:test", "System", "read"));
        var links = await db.HrPersonAccounts.AsNoTracking().Where(l => new[] { forA, forB, forC, forUnknown, forUnaccepted }.Contains(l.Id)).ToDictionaryAsync(l => l.Id, ct);
        Assert.All(new[] { forUnknown, forUnaccepted }, id => Assert.Equal(("Proposed", (string?)null), (links[id].State, links[id].ApprovedBy)));
        Assert.Equal(("Active", HrLinkBootstrapPolicy.Approver("ops.lead")), (links[forB].State, links[forB].ApprovedBy));
        Assert.Equal(("Active", HrLinkBootstrapPolicy.Approver("ops.second")), (links[forA].State, links[forA].ApprovedBy));
        Assert.Equal(("Proposed", (string?)null), (links[forC].State, links[forC].ApprovedBy));
        var change = await db.HrStateChanges.AsNoTracking().SingleAsync(s => s.SubjectId == forB, ct);
        Assert.Equal(("AccountLink", "Proposed", "Active", HrLinkBootstrapPolicy.Approver("ops.lead")), (change.SubjectKind, change.FromState, change.ToState, change.ActorId));
        Assert.Equal(HrLinkBootstrapCommand.ReasonPrefix + Reason, change.Reason);
        // The attributed audit of the operator.
        Assert.True(await db.AuditEvents.IgnoreQueryFilters().AnyAsync(e => e.ActorId == HrLinkBootstrapPolicy.Approver("ops.lead"), ct));
    }

    [Fact]
    public async Task The_bootstrap_is_closed_once_a_link_was_approved_through_the_api()
    {
        var ct = TestContext.Current.CancellationToken; var connection = container.GetConnectionString();
        await using (var setup = new PoseidonDbContext(SeedImporter.Options(connection, SeedValidationTests.Demo()), Guid.Empty, ActorContext.SeedImport(), administrativeImport: true))
            await setup.Database.MigrateAsync(ct);
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), approver = Guid.NewGuid();
        foreach (var account in new[] { a, b }) await Human(connection, account, ct);
        var api = await Proposed(connection, b, a, ct); var next = await Proposed(connection, a, b, ct);
        await using (var db = new PoseidonDbContext(SeedImporter.Options(connection), Tenant, new ActorContext("system:test", "System", "api")))
        {
            var row = await db.HrPersonAccounts.SingleAsync(l => l.Id == api, ct); (row.ApprovedBy, row.ApprovedAt, row.State, row.Revision) = (approver.ToString(), DateTimeOffset.UtcNow, "Active", 2);
            await db.SaveChangesAsync(ct);
        }
        Assert.Equal(2, await Run(connection, next, Reason));
        // A link proposed by the linked account itself is never bootstrapped either (checked by the policy before the closed state in a fresh tenant: HrLinkBootstrapPolicy tests).
        await using var read = new PoseidonDbContext(SeedImporter.Options(connection), Tenant, new ActorContext("system:test", "System", "read"));
        Assert.Equal("Proposed", (await read.HrPersonAccounts.AsNoTracking().SingleAsync(l => l.Id == next, ct)).State);
    }
}
