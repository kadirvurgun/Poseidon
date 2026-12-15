using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// NP-03: one FICTIONAL reminder rule DRAFT per source and tenant. No recipient and no "mandatory" answer is given, so a person completes it and
// another one approves it; nothing is approved, raised, sent or switched off here. Add-missing only: a rule of the company is never touched.
public static class DueNoticeFixtures
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static string Label(string source) => source switch
    {
        DueNoticePolicy.VesselCertificate => "FICTIONAL vessel certificate reminder", DueNoticePolicy.CrewCertificate => "FICTIONAL crew certificate reminder", DueNoticePolicy.Drill => "FICTIONAL drill reminder",
        DueNoticePolicy.TrainingItem => "FICTIONAL training plan reminder", DueNoticePolicy.TemporaryMoc => "FICTIONAL temporary change reminder", _ => throw new ArgumentOutOfRangeException(nameof(source))
    };
    public static DueNoticeRuleContent Example(string source) => new(Label(source), source, source == DueNoticePolicy.Drill ? [14, 7] : [90, 60, 30], true, null, null, null, [DueNoticePolicy.InApp], null, true);
    public static Guid RuleId(Guid tenant, string source) => new(SHA256.HashData(Encoding.UTF8.GetBytes($"poseidon.due-notice.fixture.v1|{tenant:D}|{source}")).AsSpan(0, 16));

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Tenant> tenants, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null)
            throw new UnauthorizedAccessException("Synthetic rule fixtures require an administrative audited transaction.");
        var now = db.Clock.GetUtcNow();
        foreach (var tenant in tenants) foreach (var source in DueNoticePolicy.Sources)
        {
            var id = RuleId(tenant.Id, source);
            if (await db.DueNoticeRules.AnyAsync(r => r.TenantId == tenant.Id && r.RuleKey == id, ct)) continue;
            var json = JsonSerializer.Serialize(Example(source), Json);
            db.DueNoticeRules.Add(new() { TenantId = tenant.Id, Id = id, RuleKey = id, ContentJson = json, Hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{id:D}|{json}"))), SavedAt = now, Provenance = "SyntheticUnverified" });
        }
        await db.SaveChangesAsync(ct);
        // Caller commits.
    }
}
