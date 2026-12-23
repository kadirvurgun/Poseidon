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
    // NP-02 rule applied to person documents (UAT 23.12 decision, docs/phases/STCW-PERSON-CREDENTIALS-01.md): a Verified decision is current only while the
    // verifier's CredentialVerification appointment recorded with it is still provisioned and valid (authorized holds those ids, see AuthorizedAsync).
    // A verification without a recorded appointment, or one whose appointment ended, stays Verified but not current: REVIEW_REQUIRED, never PASS.
    internal static CrewCredentialFact Fact(PersonCredential c, IReadOnlyDictionary<string, bool>? catalog, IReadOnlySet<Guid> authorized) => new(c.Id, c.TypeCode, c.ExpiryDate,
        Endorsement(c, catalog), c.EndorsementExpiry,
        c.State switch { PersonCredentialStates.Verified => CrewEligibilityPolicy.Verified, PersonCredentialStates.Rejected => "Not Verified", _ => null },
        c.State == PersonCredentialStates.Verified && authorized.Contains(c.Id)) { NoStatedExpiry = c.ExpiryKind == PersonCredentialExpiryKinds.NoStatedExpiry };

    // Ids of the Verified records whose latest decision is a Verified one that names the verifier's CredentialVerification appointment, and that appointment
    // is still provisioned, valid and held by the same human verifier (CrewAuthorityResolver.StillValid). Records verified before the appointment was recorded
    // (no appointment on the decision) are never in the set. NP-02 safety QA8 as well: the verifier and every declarer of the record (each revision writer, the
    // creator and the submitter) are distinct persons resolved by approved links (PersonAccounts.Counter), and the verifier is not the holder; an account id
    // that is no id, or an account without an approved person link, never counts. Every reader of person documents uses this one check.
    internal static async Task<HashSet<Guid>> AuthorizedAsync(PoseidonDbContext db, FederationSettings settings, IEnumerable<PersonCredential> rows, DateTimeOffset now, CancellationToken ct)
    {
        var verified = rows.Where(r => r.State == PersonCredentialStates.Verified).ToDictionary(r => r.Id);
        if (verified.Count == 0) return [];
        var ids = verified.Keys.ToArray();
        var latest = (await db.PersonCredentialVerifications.AsNoTracking().Where(v => ids.Contains(v.CredentialId))
                .Select(v => new { v.CredentialId, v.Sequence, v.Decision, v.ActorId, v.AuthorityId, v.AuthorityRoleId, v.AuthorityVesselId }).ToArrayAsync(ct))
            .GroupBy(v => v.CredentialId).Select(g => g.OrderByDescending(v => v.Sequence).First());
        var appointed = latest.Where(v => v.Decision == PersonCredentialDecisions.Verified && v.AuthorityId is { } authority && v.AuthorityRoleId is { } role &&
                v.AuthorityVesselId is { } vessel && Guid.TryParse(v.ActorId, out var actor) &&
                CrewAuthorityResolver.StillValid(settings, verified[v.CredentialId].TenantId, actor, authority, role, CrewAuthorityResolver.CredentialVerification, vessel, now))
            .Select(v => (Id: v.CredentialId, Verifier: Guid.Parse(v.ActorId))).ToArray();
        if (appointed.Length == 0) return [];
        static Guid? Account(string? id) => Guid.TryParse(id, out var g) ? g : null;
        var appointedIds = appointed.Select(a => a.Id).ToArray();
        var declarers = (await db.PersonCredentialRevisions.AsNoTracking().Where(r => appointedIds.Contains(r.CredentialId) && r.Action != "Verify")
                .Select(r => new { r.CredentialId, r.ActorId }).ToArrayAsync(ct))
            .Select(r => (r.CredentialId, Actor: Account(r.ActorId)))
            .Concat(appointedIds.SelectMany(id => new[] { (id, Account(verified[id].CreatedBy)), (id, Account(verified[id].SubmittedBy ?? verified[id].CreatedBy)) }))
            .ToLookup(r => r.Item1, r => r.Item2);
        Guid[] verifiers = [.. appointed.Select(a => a.Verifier).Distinct()];
        var counts = await PersonAccounts.Counter(db, [.. verifiers.Select(v => (Guid?)v), .. declarers.SelectMany(g => g)], ct);
        var persons = await PersonAccounts.PersonsOf(db, verifiers, ct);
        return [.. appointed.Where(a => counts(a.Verifier, declarers[a.Id]) && !persons[a.Verifier].Contains(verified[a.Id].PersonId)).Select(a => a.Id)];
    }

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
    internal static async Task<CrewCredentialFact[]> ReadAsync(PoseidonDbContext db, FederationSettings settings, Guid person, DateTimeOffset now, CancellationToken ct)
    {
        var rows = await db.PersonCredentials.AsNoTracking().Where(c => c.PersonId == person && Evidence.Contains(c.State)).OrderBy(c => c.Id).Take(101).ToArrayAsync(ct);
        var catalog = await CatalogAsync(db, rows, ct);
        var authorized = await AuthorizedAsync(db, settings, rows, now, ct);
        return rows.Select(c => Fact(c, catalog, authorized)).ToArray();
    }

    internal static async Task<Dictionary<Guid, CrewCredentialFact[]>> ReadManyAsync(PoseidonDbContext db, FederationSettings settings, IEnumerable<Guid> people, DateTimeOffset now, CancellationToken ct)
    {
        var ids = people.Distinct().ToArray();
        var rows = await db.PersonCredentials.AsNoTracking().Where(c => ids.Contains(c.PersonId) && Evidence.Contains(c.State)).OrderBy(c => c.Id).Take(5000).ToArrayAsync(ct);
        var catalog = await CatalogAsync(db, rows, ct);
        var authorized = await AuthorizedAsync(db, settings, rows, now, ct);
        return rows.GroupBy(c => c.PersonId).ToDictionary(g => g.Key, g => g.Select(c => Fact(c, catalog, authorized)).ToArray());
    }
}
