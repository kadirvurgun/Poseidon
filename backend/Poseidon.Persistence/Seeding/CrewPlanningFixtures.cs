using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// SCREENS-CREW optional administrative fixture (not startup data, not normal seed).
// Adds FICTIONAL drafts only: one incomplete competence definition per tenant and, per synthetic crew assignment, one
// unverified work/rest draft, one vacant emergency duty and one incomplete rotation plan. Nothing is submitted, verified,
// published or acknowledged, so every synthetic result stays UNKNOWN or a known gap. Add-missing only.
public static class CrewPlanningFixtures
{
    public static readonly DateTimeOffset SyntheticStart = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    public const string DefinitionCode = "FICTIONAL-COMPETENCE", Segments =
        """[{"startUtc":"2026-01-01T08:00:00+00:00","endUtc":"2026-01-01T12:00:00+00:00","classification":"WORK","workCategory":"WATCH"}]""";
    public static Guid Id(Guid scope, string slot) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.crew-planning.v1:" + scope.ToString("D") + ":" + slot)).AsSpan(0, 16));

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Vessel> vessels, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null)
            throw new UnauthorizedAccessException("Synthetic crew planning rows require an administrative audited transaction.");
        var now = db.Clock.GetUtcNow();
        foreach (var vessel in vessels)
        {
            var tenant = vessel.TenantId; var definition = Id(tenant, "definition");
            if (!await db.CompetenceDefinitions.AnyAsync(d => d.TenantId == tenant && (d.Id == definition || d.Code == DefinitionCode), ct))
            {
                db.CompetenceDefinitions.Add(new() { TenantId = tenant, Id = definition, Code = DefinitionCode });
                db.CompetenceDefinitionRevisions.Add(new() { TenantId = tenant, DefinitionId = definition, Revision = 1, Title = "FICTIONAL competence draft", Provenance = "SyntheticUnverified", SavedAt = now });
                await db.SaveChangesAsync(ct);
            }
            // The synthetic person, position and assignment share the vessel id (CrewFixtures); without them nothing is attached.
            if (!await db.CrewAssignments.AnyAsync(a => a.TenantId == tenant && a.VesselId == vessel.Id && a.Id == vessel.Id && a.PersonId == vessel.Id, ct)) continue;
            var ledger = Id(vessel.Id, "ledger"); var end = SyntheticStart.AddDays(1);
            if (!await db.CrewDutyLedgers.AnyAsync(l => l.TenantId == tenant && (l.Id == ledger || l.PersonId == vessel.Id && l.CoverageStart < end && l.CoverageEnd > SyntheticStart), ct))
            {
                db.CrewDutyLedgers.Add(new() { TenantId = tenant, Id = ledger, VesselId = vessel.Id, AssignmentId = vessel.Id, PersonId = vessel.Id, CoverageStart = SyntheticStart, CoverageEnd = end });
                db.CrewDutyLedgerRevisions.Add(new() { TenantId = tenant, LedgerId = ledger, VesselId = vessel.Id, Revision = 1, CoverageStart = SyntheticStart, CoverageEnd = end,
                    SegmentsJson = Segments, SourceReference = "FICTIONAL-DUTY-SHEET", SavedAt = now });
                await db.SaveChangesAsync(ct);
            }
            var duty = Id(vessel.Id, "emergency-duty");
            if (!await db.CrewEmergencyDuties.AnyAsync(d => d.TenantId == tenant && (d.Id == duty || d.VesselId == vessel.Id && d.Scenario == "FICTIONAL-FIRE" && d.DutyCode == "FICTIONAL-01"), ct))
            {
                db.CrewEmergencyDuties.Add(new() { TenantId = tenant, Id = duty, VesselId = vessel.Id, Scenario = "FICTIONAL-FIRE", DutyCode = "FICTIONAL-01",
                    VacancyReason = "FICTIONAL vacant duty", Provenance = "SyntheticUnverified", SavedAt = now });
                await db.SaveChangesAsync(ct);
            }
            var plan = Id(vessel.Id, "rotation-plan");
            if (!await db.CrewRotationPlans.AnyAsync(p => p.TenantId == tenant && p.Id == plan, ct))
            {
                var draft = new CrewRotationPlan { TenantId = tenant, Id = plan, VesselId = vessel.Id, PersonId = vessel.Id, CurrentAssignmentId = vessel.Id, PlanningReason = "RELIEF", Provenance = "SyntheticUnverified", SavedAt = now };
                db.CrewRotationPlans.Add(draft); db.CrewRotationPlanRevisions.Add(draft.Snapshot(CrewRotationPolicy.Save));
                await db.SaveChangesAsync(ct);
            }
        }
        // The caller commits.
    }
}
