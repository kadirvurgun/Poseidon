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

    internal static CrewCredentialFact Fact(PersonCredential c) => new(c.Id, c.TypeCode, c.ExpiryDate,
        // Until the published catalog states it (STCW-02), the endorsement need is known only when an endorsement was recorded.
        c.EndorsementNumber != null || c.EndorsementExpiry != null ? true : null, c.EndorsementExpiry,
        c.State switch { PersonCredentialStates.Verified => CrewEligibilityPolicy.Verified, PersonCredentialStates.Rejected => "Not Verified", _ => null },
        c.State == PersonCredentialStates.Verified) { NoStatedExpiry = c.ExpiryKind == PersonCredentialExpiryKinds.NoStatedExpiry };

    // 101 rows: the evaluator reports CREW_INPUT_LIMIT_EXCEEDED above 100.
    internal static async Task<CrewCredentialFact[]> ReadAsync(PoseidonDbContext db, Guid person, CancellationToken ct) =>
        (await db.PersonCredentials.AsNoTracking().Where(c => c.PersonId == person && Evidence.Contains(c.State)).OrderBy(c => c.Id).Take(101).ToArrayAsync(ct))
            .Select(Fact).ToArray();

    internal static async Task<Dictionary<Guid, CrewCredentialFact[]>> ReadManyAsync(PoseidonDbContext db, IEnumerable<Guid> people, CancellationToken ct)
    {
        var ids = people.Distinct().ToArray();
        var rows = await db.PersonCredentials.AsNoTracking().Where(c => ids.Contains(c.PersonId) && Evidence.Contains(c.State)).OrderBy(c => c.Id).Take(5000).ToArrayAsync(ct);
        return rows.GroupBy(c => c.PersonId).ToDictionary(g => g.Key, g => g.Select(Fact).ToArray());
    }
}
