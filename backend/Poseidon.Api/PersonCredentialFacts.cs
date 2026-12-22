using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// STCW-01: the eligibility facts of a person's documents, read by every assignment, rotation and register of that person.
// Drafts, cancelled and superseded records are not evidence. A submitted record is unverified; only a recorded human
// "Verified" decision on the current revision counts as verified; a rejected record is negative evidence.
internal static class PersonCredentialFacts
{
    internal static readonly string[] Evidence = [PersonCredentialStates.Submitted, PersonCredentialStates.Verified, PersonCredentialStates.Rejected];

    // The endorsement need comes from the published catalog type (STCW-02); a recorded endorsement always means it is needed.
    // Without a published type and without a recorded endorsement the need stays unknown (never silently "not needed").
    internal static CrewCredentialFact Fact(PersonCredential c, IReadOnlyDictionary<string, bool>? catalog = null) => new(c.Id, c.TypeCode, c.ExpiryDate,
        Endorsement(c, catalog), c.EndorsementExpiry,
        c.State switch { PersonCredentialStates.Verified => CrewEligibilityPolicy.Verified, PersonCredentialStates.Rejected => "Not Verified", _ => null },
        c.State == PersonCredentialStates.Verified) { NoStatedExpiry = c.ExpiryKind == PersonCredentialExpiryKinds.NoStatedExpiry };

    internal static bool? Endorsement(PersonCredential c, IReadOnlyDictionary<string, bool>? catalog) =>
        c.EndorsementNumber != null || c.EndorsementExpiry != null ? true
        : c.TypeCode != null && catalog != null && catalog.TryGetValue(c.TypeCode, out var required) ? required : null;

    // Endorsement need of the published (Active) catalog types used by these records, by type code.
    internal static async Task<Dictionary<string, bool>> CatalogAsync(PoseidonDbContext db, IEnumerable<PersonCredential> rows, CancellationToken ct)
    {
        var codes = rows.Select(r => r.TypeCode).OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
        if (codes.Length == 0) return new(StringComparer.Ordinal);
        var types = await db.CredentialTypes.AsNoTracking().Where(t => codes.Contains(t.Code) && t.State == CredentialTypePolicy.Active)
            .Select(t => new { t.Code, t.EndorsementRequired }).ToArrayAsync(ct);
        return types.GroupBy(t => t.Code, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Any(t => t.EndorsementRequired), StringComparer.Ordinal);
    }

    // 101 rows: the evaluator reports CREW_INPUT_LIMIT_EXCEEDED above 100.
    internal static async Task<CrewCredentialFact[]> ReadAsync(PoseidonDbContext db, Guid person, CancellationToken ct)
    {
        var rows = await db.PersonCredentials.AsNoTracking().Where(c => c.PersonId == person && Evidence.Contains(c.State)).OrderBy(c => c.Id).Take(101).ToArrayAsync(ct);
        var catalog = await CatalogAsync(db, rows, ct);
        return rows.Select(c => Fact(c, catalog)).ToArray();
    }

    internal static async Task<Dictionary<Guid, CrewCredentialFact[]>> ReadManyAsync(PoseidonDbContext db, IEnumerable<Guid> people, CancellationToken ct)
    {
        var ids = people.Distinct().ToArray();
        var rows = await db.PersonCredentials.AsNoTracking().Where(c => ids.Contains(c.PersonId) && Evidence.Contains(c.State)).OrderBy(c => c.Id).Take(5000).ToArrayAsync(ct);
        var catalog = await CatalogAsync(db, rows, ct);
        return rows.GroupBy(c => c.PersonId).ToDictionary(g => g.Key, g => g.Select(c => Fact(c, catalog)).ToArray());
    }
}
