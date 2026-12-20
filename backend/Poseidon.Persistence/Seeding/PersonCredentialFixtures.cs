using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// STCW-01 opt-in demo fixture (DemoFixtureCommand only). Per tenant, when a person exists, one FICTIONAL incomplete personnel document draft:
// no number, issuer, dates or scanned copy, so it cannot be submitted and stays REVIEW_REQUIRED. Nothing is submitted, verified or given an
// expiry; no real certificate data. Add-missing by deterministic id; operator edits are kept.
public static class PersonCredentialFixtures
{
    public static Guid DraftId(Guid tenant) => HrFixtures.Id(tenant, "person-credential-draft");

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Tenant> tenants, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null)
            throw new UnauthorizedAccessException("Synthetic person credential fixtures require an administrative audited transaction.");
        var actor = db.AuditActorId;
        foreach (var tenant in tenants)
        {
            var id = DraftId(tenant.Id);
            if (await db.PersonCredentials.FindAsync([tenant.Id, id], ct) != null) continue;
            var person = await db.Persons.Where(x => x.TenantId == tenant.Id).OrderBy(x => x.Id).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
            if (person is not { } owner) continue;
            var row = new PersonCredential { TenantId = tenant.Id, Id = id, PersonId = owner, CreatedBy = actor, CreatedAt = HrFixtures.SyntheticStart,
                Provenance = "SyntheticUnverified", State = PersonCredentialStates.Draft };
            row.Capture(new("FICTIONAL-STCW-EXAMPLE", null, null, null, null, null, PersonCredentialExpiryKinds.Unknown, null, null, null, null, null, null, null,
                "FICTIONAL example draft - enter the real document on the person card"));
            db.PersonCredentials.Add(row);
            await db.SaveChangesAsync(ct);
            db.PersonCredentialRevisions.Add(new() { TenantId = tenant.Id, CredentialId = id, Revision = 1, Action = "Create", State = row.State, ActorId = actor,
                RecordedAt = HrFixtures.SyntheticStart });
            await db.SaveChangesAsync(ct);
        }
        // Caller commits.
    }
}
