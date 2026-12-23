using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// HR-PARTIAL-SCREENS-20261207 opt-in demo fixture (DemoFixtureCommand only). Per tenant one FICTIONAL catalog position without any
// certificate or competence reference (the company fills its own), and, when the tenant already has a person, one Planned training
// item without dates and one Open qualification review without any decision. No completion, verification, decision or evidence is
// seeded; the administrative import is the author, so nobody is blocked from deciding. Add-missing by deterministic ids; operator edits are kept.
public static class HrTalentFixtures
{
    public static Guid PositionId(Guid tenant) => HrFixtures.Id(tenant, "talent-position");
    public static Guid TrainingItemId(Guid tenant) => HrFixtures.Id(tenant, "talent-training-item");
    public static Guid ReviewId(Guid tenant) => HrFixtures.Id(tenant, "talent-qualification-review");

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Tenant> tenants, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null)
            throw new UnauthorizedAccessException("Synthetic HR talent fixtures require an administrative audited transaction.");
        var actor = db.AuditActorId;
        foreach (var tenant in tenants)
        {
            var position = PositionId(tenant.Id);
            if (await db.HrPositionDefinitions.FindAsync([tenant.Id, position], ct) == null &&
                !await db.HrPositionDefinitions.AnyAsync(x => x.TenantId == tenant.Id && x.Code == "FIC-DECK-RATING", ct))
            {
                var row = new HrPositionDefinition { TenantId = tenant.Id, Id = position, Code = "FIC-DECK-RATING", Title = "FICTIONAL deck rating - catalog example",
                    Department = "FICTIONAL Deck", RankLevel = null, CreatedBy = actor, CreatedAt = HrFixtures.SyntheticStart, UpdatedBy = actor, UpdatedAt = HrFixtures.SyntheticStart };
                db.HrPositionDefinitions.Add(row);
                await db.SaveChangesAsync(ct);
                db.HrPositionDefinitionRevisions.Add(new() { TenantId = tenant.Id, DefinitionId = position, Revision = 1, Title = row.Title, Department = row.Department, State = row.State,
                    Change = "Create", ActorId = actor, RecordedAt = HrFixtures.SyntheticStart });
                await db.SaveChangesAsync(ct);
            }
            var person = await db.Persons.Where(x => x.TenantId == tenant.Id).OrderBy(x => x.Id).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
            if (person is not { } owner) continue;
            var item = TrainingItemId(tenant.Id);
            if (await db.HrTrainingPlanItems.FindAsync([tenant.Id, item], ct) == null)
            {
                db.HrTrainingPlanItems.Add(new() { TenantId = tenant.Id, Id = item, PersonId = owner, Title = "FICTIONAL training item - planned, no date yet", Source = HrTrainingPlanPolicy.Manual,
                    CreatedBy = actor, CreatedAt = HrFixtures.SyntheticStart });
                await db.SaveChangesAsync(ct);
                db.HrTrainingPlanEvents.Add(new() { TenantId = tenant.Id, ItemId = item, Revision = 1, Action = "Create", State = HrTrainingPlanPolicy.Planned,
                    VerificationState = HrTrainingPlanPolicy.NotVerified, ActorId = actor, RecordedAt = HrFixtures.SyntheticStart });
                await db.SaveChangesAsync(ct);
            }
            var review = ReviewId(tenant.Id);
            if (await db.HrQualificationReviews.FindAsync([tenant.Id, review], ct) == null)
            {
                db.HrQualificationReviews.Add(new() { TenantId = tenant.Id, Id = review, PersonId = owner, Subject = "FICTIONAL review - open, no decision recorded",
                    OpenedBy = actor, OpenedAt = HrFixtures.SyntheticStart });
                await db.SaveChangesAsync(ct);
            }
        }
        // Caller commits.
    }
}
