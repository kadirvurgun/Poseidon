using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// 54.03 optional administrative fixture, not wired into normal startup or seed import. Per company one FICTIONAL workflow DRAFT without
// steps, owner, submission or decision, so it can never be approved as it is. Add-missing; operator edits kept.
public static class WorkflowFixtures
{
    private const string Draft = """{"name":"FICTIONAL risk assessment steps - incomplete draft","risk":null,"ownerId":null,"notes":null,"nodes":[],"edges":[]}""";
    public static Guid DefinitionId(Guid company) => new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.workflow.definition.v1:" + company.ToString("D"))).AsSpan(0, 16));

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Company> companies, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null)
            throw new UnauthorizedAccessException("Synthetic workflow fixtures require an administrative audited transaction.");
        foreach (var company in companies)
        {
            if (!await db.Companies.AnyAsync(c => c.TenantId == company.TenantId && c.Id == company.Id, ct)) throw new InvalidOperationException("Synthetic workflow scope is unavailable.");
            var id = DefinitionId(company.Id); if (await db.WorkflowDefinitions.AnyAsync(d => d.TenantId == company.TenantId && d.Id == id, ct)) continue;
            var now = db.Clock.GetUtcNow(); var hash = RegisterStorage.Hash(string.Join(':', id, "1", "RISK_ASSESSMENT", Draft));
            db.WorkflowDefinitions.Add(new() { TenantId = company.TenantId, CompanyId = company.Id, Id = id, SubjectType = "RISK_ASSESSMENT", Code = "FICTIONAL_" + id.ToString("N")[..8].ToUpperInvariant(), ContentJson = Draft, Hash = hash, SavedAt = now, Provenance = "SyntheticUnverified" });
            await db.SaveChangesAsync(ct);
            db.WorkflowDefinitionRevisions.Add(new() { TenantId = company.TenantId, DefinitionId = id, Revision = 1, VersionNo = 1, ReasonCode = "SYNTHETIC_INCOMPLETE_DRAFT", ContentJson = Draft, Hash = hash, SavedAt = now });
            await db.SaveChangesAsync(ct);
        }
        // Caller commits.
    }

    // OPEN-AUTOMATION: per company one working calendar DRAFT and one approver mapping DRAFT for the risk assessment type, both named FICTIONAL.
    // Part of the opt-in demo command. No person, submission or approval: people enter the approvers and approve both on the screen.
    private static readonly WorkflowCalendarContent Calendar = new("FICTIONAL working week - check and change before use", "Europe/Istanbul", [.. Enumerable.Range(1, 5).Select(d => new WorkflowWorkday(d, [new("09:00", "12:30"), new("13:30", "18:00")]))],
        [new(new DateOnly(2027, 1, 1), "FICTIONAL company holiday", [])], null);
    private static readonly WorkflowApproversContent Approvers = new("FICTIONAL approvers - enter the people", [.. WorkflowCatalog.Definable("RISK_ASSESSMENT")!.Steps.Select(x => new WorkflowStepPeople(x.Code, [], 480))], 480, 60, null, null, null);
    public static Guid SettingId(Guid company, string kind) => new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.workflow.setting.v1:" + kind + ":" + company.ToString("D"))).AsSpan(0, 16));
    public static async Task AddMissingSettingsAsync(PoseidonDbContext db, IEnumerable<Company> companies, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null)
            throw new UnauthorizedAccessException("Synthetic workflow fixtures require an administrative audited transaction.");
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        foreach (var company in companies)
            foreach (var (kind, subject, text) in new[] { (WorkflowSettingPolicy.Calendar, "", JsonSerializer.Serialize(Calendar, json)), (WorkflowSettingPolicy.Approvers, "RISK_ASSESSMENT", JsonSerializer.Serialize(Approvers, json)) })
            {
                var id = SettingId(company.Id, kind);
                // A setting that people already made for this company wins; a retired one is not brought back.
                if (await db.WorkflowSettings.AnyAsync(s => s.TenantId == company.TenantId && (s.Id == id || s.CompanyId == company.Id && s.Kind == kind && s.SubjectType == subject && s.State != "RETIRED"), ct)) continue;
                var now = db.Clock.GetUtcNow(); var hash = RegisterStorage.Hash(string.Join(':', id, "1", kind, subject, text));
                db.WorkflowSettings.Add(new() { TenantId = company.TenantId, CompanyId = company.Id, Id = id, Kind = kind, SubjectType = subject, ContentJson = text, Hash = hash, SavedAt = now, Provenance = "SyntheticUnverified" });
                await db.SaveChangesAsync(ct);
                db.WorkflowSettingRevisions.Add(new() { TenantId = company.TenantId, SettingId = id, Revision = 1, VersionNo = 1, ReasonCode = "SYNTHETIC_INCOMPLETE_DRAFT", ContentJson = text, Hash = hash, SavedAt = now });
                await db.SaveChangesAsync(ct);
            }
        // Caller commits.
    }
}
