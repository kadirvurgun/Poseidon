using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// Opt-in example company rules for a test environment, loaded with the demo fixtures. Per tenant one FICTIONAL complete DRAFT of every kind that has
// no rule yet. No approval is seeded: a person approves the draft on the rules tab, and only then the step it belongs to opens. Add-missing; edits kept.
public static class CompanyRuleFixtures
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private const string Basis = "FICTIONAL example for testing. Not a company procedure, not an expert opinion and not a legal text.";
    public static Guid RuleId(Guid tenant, string kind) => new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.company-rule.v1:" + tenant.ToString("D") + ":" + kind)).AsSpan(0, 16));
    private static RuleItem Check(string key, string text, string? area, bool notApplicable) => new(key, text, area, true, notApplicable);

    public static CompanyRuleContent Example(string kind) => kind switch
    {
        CompanyRulePolicy.MocImpact => CompanyRuleContent.Empty with { Title = "FICTIONAL impact questions", Basis = Basis, Items =
            [.. CompanyRulePolicy.MocAreas.Select(a => new RuleItem(a, "Does the change affect this area: " + a.ToLowerInvariant() + "?", a, true, null))] },
        CompanyRulePolicy.Arrival => CompanyRuleContent.Empty with { Title = "FICTIONAL arrival checklist", Basis = Basis, ValidityMinutes = 240, AcceptableAreas = ["crew", "technical", "statutory", "cargo", "weather"], Items =
        [
            Check("DRILLS", "Safety equipment and drills are in order for the arrival", "safety", false), Check("MUSTER", "Emergency duties are assigned for the arrival", "emergency", false),
            Check("WATCH", "The watch and rest plan for the arrival is set", "duty", false), Check("PORT-INFO", "Port information and the berth are confirmed", "port", false),
            Check("PILOT", "Pilot boarding time and place are confirmed", "pilotage", true), Check("CARGO", "Cargo papers for the port are ready", "cargo", true), Check("WEATHER", "Weather at the port is within the limits of the ship", "weather", false),
            Check("CERTIFICATES", "The certificate list of the ship was checked against the originals", "statutory", false)
        ] },
        CompanyRulePolicy.VoyageClosure => CompanyRuleContent.Empty with { Title = "FICTIONAL voyage closing list", Basis = Basis, RequireDeparture = true, Items =
            [Check("LOGBOOK", "The log book entries of the voyage are complete", null, false), Check("PORT-PAPERS", "The port papers are filed", null, true), Check("OPEN-POINTS", "Open points were handed over", null, false)] },
        CompanyRulePolicy.Review => CompanyRuleContent.Empty with { Title = "FICTIONAL review rule", Basis = Basis, MinimumPresent = 2, Items =
            [new("SAFETY", "Safety performance", null, null, null), new("AUDITS", "Results of audits and inspections", null, null, null)] },
        CompanyRulePolicy.Mandate => CompanyRuleContent.Empty with { Title = "FICTIONAL approval rule", Basis = Basis, Mandates = [new(CompanyRulePolicy.PermissionHolder, null, CompanyRulePolicy.Approvals)] },
        CompanyRulePolicy.Ports => CompanyRuleContent.Empty with { Title = "FICTIONAL port list", Basis = Basis, Items =
            [new("FIC-NORTH", "FICTIONAL North Harbour", null, null, null), new("FIC-SOUTH", "FICTIONAL South Harbour", null, null, null)] },
        CompanyRulePolicy.Suppliers => CompanyRuleContent.Empty with { Title = "FICTIONAL supplier list", Basis = Basis, Items =
            [new("FIC-BUNKER", "FICTIONAL Bunker Supply", null, null, null), new("FIC-SPARES", "FICTIONAL Spare Parts Trading", null, null, null)] },
        _ => CompanyRuleContent.Empty with { Title = "FICTIONAL independence rule", Basis = Basis, ChairMayApproveMinutes = false, ParticipantMayDecide = false, VerifierMayEvaluate = true }
    };

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Tenant> tenants, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null)
            throw new UnauthorizedAccessException("Synthetic rule fixtures require an administrative audited transaction.");
        var now = db.Clock.GetUtcNow();
        foreach (var tenant in tenants) foreach (var kind in CompanyRulePolicy.Kinds)
        {
            // A rule of the company itself, also an old one, always wins over an example.
            if (await db.CompanyRules.AnyAsync(r => r.TenantId == tenant.Id && r.Kind == kind, ct)) continue;
            var content = Example(kind); if (!CompanyRulePolicy.ValidDraft(kind, content)) throw new InvalidOperationException("Synthetic rule schema unavailable.");
            var json = JsonSerializer.Serialize(content, Json);
            db.CompanyRules.Add(new() { TenantId = tenant.Id, Id = RuleId(tenant.Id, kind), Kind = kind, ContentJson = json, Hash = RegisterStorage.Hash("SyntheticUnverified:" + tenant.Id + ":" + kind + ":" + json), SavedAt = now, Provenance = "SyntheticUnverified" });
        }
        await db.SaveChangesAsync(ct);
        // Caller commits.
    }
}
