using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// REWARD-INCENTIVE-20261207 opt-in demo fixture (DemoFixtureCommand only). Per tenant one FICTIONAL rubric DRAFT (57.01 §5 starter
// template: three criteria 40/40/20, scores 0-5, none based on accident or report counts) and one FICTIONAL NON_MONETARY catalog DRAFT
// with finite stock. Nothing is submitted, published, reviewed, credited, reserved, approved or delivered; no evidence is verified.
// The administrative import (Guid.Empty, as in FollowUpFixtures) is the only author, so any human publisher stays independent. Add-missing by deterministic ids.
public static class RewardFixtures
{
    public static Guid RubricId(Guid tenant) => HrFixtures.Id(tenant, "reward-rubric");
    public static Guid CatalogId(Guid tenant) => HrFixtures.Id(tenant, "reward-catalog-item");

    internal static readonly RewardRubricContent Rubric = new("FICTIONAL starter rubric - draft",
    [
        new("SAFETY_CONTRIBUTION", "Safety contribution", "FICTIONAL: how the contribution improved a control, a procedure or a hazard report quality.", 0, 5, 0.4m, "RECORD"),
        new("TEAM_LEARNING", "Team learning", "FICTIONAL: how the contribution was shared so others could learn from it.", 0, 5, 0.4m, "DOCUMENT"),
        new("INITIATIVE", "Initiative", "FICTIONAL: whether the person acted beyond the routine task with a documented outcome.", 0, 5, 0.2m, "OBSERVATION"),
    ]);
    internal static readonly RewardCatalogContent Catalog = new("FICTIONAL certificate of appreciation", "NON_MONETARY", 0m, "EUR", "FINITE", 10, null);

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Tenant> tenants, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null)
            throw new UnauthorizedAccessException("Synthetic reward fixtures require an administrative audited transaction.");
        var actor = Guid.Empty; var authors = JsonSerializer.Serialize(new[] { actor });
        foreach (var tenant in tenants)
        {
            foreach (var (id, kind, code, json) in new[] { (RubricId(tenant.Id), RewardPolicy.Rubric, "FIC-RUBRIC-STARTER", JsonSerializer.Serialize(Rubric, Json)),
                (CatalogId(tenant.Id), RewardPolicy.Catalog, "FIC-CATALOG-CERTIFICATE", JsonSerializer.Serialize(Catalog, Json)) })
            {
                if (await db.RewardDefinitions.FindAsync([tenant.Id, id], ct) != null || await db.RewardDefinitions.AnyAsync(x => x.TenantId == tenant.Id && x.Kind == kind && x.Code == code, ct)) continue;
                db.RewardDefinitions.Add(new() { TenantId = tenant.Id, Id = id, RootId = id, Kind = kind, Code = code, ContentJson = json, AuthorsJson = authors, CreatedBy = actor, ActorId = actor,
                    SavedAt = HrFixtures.SyntheticStart });
                db.RewardEvents.Add(new() { TenantId = tenant.Id, SubjectId = id, Revision = 1, SubjectKind = kind, Action = "create", State = RewardPolicy.Draft, ActorId = actor, RecordedAt = HrFixtures.SyntheticStart });
                await db.SaveChangesAsync(ct);
            }
        }
        // Caller commits.
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
}
