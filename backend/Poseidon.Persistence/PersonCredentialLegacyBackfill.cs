using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// STCW-01 data move (PO-20261219-02 "Geçiş planı › Veri taşıma"): every declaration that was typed on a vessel crew card becomes a
// draft personnel document of the same person. Exact copies of one document on several cards (same type, number, issue and expiry)
// become one record; copies that disagree stay separate records and are shown as DUPLICATE_REVIEW_REQUIRED, never chosen
// automatically. A legacy human assertion is not carried over: the moved record is a draft that is submitted and verified again on
// the person. Fully empty declarations are not moved. Idempotent: a moved card row keeps the id of its person record and is skipped
// next time. Writes go through the audited SaveChanges path of an administrative import context under an explicit system actor.
public static class PersonCredentialLegacyBackfill
{
    public sealed record Result(int Moved, int Merged, int Empty);
    public const string Actor = "system:person-credential-backfill";

    private static bool Empty(Credential c) => string.IsNullOrWhiteSpace(c.CertificateTypeReference) && string.IsNullOrWhiteSpace(c.CertificateNumber) &&
        string.IsNullOrWhiteSpace(c.Issuer) && c.IssueDate == null && c.ExpiryDate == null;

    private static string? Fit(string? value, int max) => PersonCredentialPolicy.Clean(value) is { } v && v.Length <= max && !v.Any(ch => char.IsControl(ch) && ch is not '\r' and not '\n' and not '\t') ? v : null;

    public static async Task<Result> RunAsync(PoseidonDbContext db, DateTimeOffset now, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport) throw new InvalidOperationException("The person credential backfill runs only on an administrative import context.");
        int moved = 0, merged = 0, empty = 0;
        var tenants = await db.Credentials.AsNoTracking().Where(c => c.PersonCredentialId == null).Select(c => c.TenantId).Distinct().ToArrayAsync(ct);
        foreach (var tenant in tenants)
        {
            var rows = await db.Credentials.Where(c => c.TenantId == tenant && c.PersonCredentialId == null).OrderBy(c => c.PersonId).ThenBy(c => c.Id).ToArrayAsync(ct);
            var existing = await db.PersonCredentials.AsNoTracking().Where(p => p.TenantId == tenant && p.LegacyCredentialId != null).ToListAsync(ct);
            foreach (var group in rows.Where(c => !Empty(c)).GroupBy(c => (c.PersonId, Type: PersonCredentialPolicy.Clean(c.CertificateTypeReference)?.ToUpperInvariant(),
                Number: PersonCredentialPolicy.NormalizeNumber(c.CertificateNumber), c.IssueDate, c.ExpiryDate)))
            {
                var first = group.First();
                // A copy already moved earlier (same document on another card) is joined, not moved twice.
                var target = existing.FirstOrDefault(p => p.PersonId == group.Key.PersonId && p.TypeCode == Fit(group.Key.Type, PersonCredentialPolicy.MaxCode) &&
                    p.NormalizedNumber == group.Key.Number && p.IssueDate == group.Key.IssueDate && p.ExpiryDate == group.Key.ExpiryDate);
                if (target == null)
                {
                    target = NewRecord(db, first, Actor, now);
                    existing.Add(target);
                    moved++;
                    merged += group.Count() - 1;
                }
                else merged += group.Count();
                foreach (var card in group) card.PersonCredentialId = target.Id;
            }
            empty += rows.Count(Empty);
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }
        return new(moved, merged, empty);
    }

    // The person record of one vessel-card declaration (also used by the controlled certificate import, which still reads the card
    // template): a draft of the same person, no verification carried over. The caller saves through the audited path.
    public static PersonCredential NewRecord(PoseidonDbContext db, Credential first, string actor, DateTimeOffset now)
    {
        var target = new PersonCredential
        {
            TenantId = first.TenantId, Id = Guid.NewGuid(), PersonId = first.PersonId, LegacyCredentialId = first.Id, CreatedBy = actor, CreatedAt = now,
            Provenance = first.Provenance == "ImportedDeclaredUnverified" ? "ImportedDeclaredUnverified" : "LegacyVesselCardMoved", State = PersonCredentialStates.Draft,
            ExpiryKind = first.ExpiryDate != null ? PersonCredentialExpiryKinds.Dated : PersonCredentialExpiryKinds.Unknown
        };
        target.Capture(new(Fit(first.CertificateTypeReference, PersonCredentialPolicy.MaxCode), Fit(first.CertificateNumber, PersonCredentialPolicy.MaxNumber), null,
            Fit(first.Issuer, PersonCredentialPolicy.MaxIssuer), null, first.IssueDate, target.ExpiryKind, first.ExpiryDate, null,
            Fit(first.Limitations, PersonCredentialPolicy.MaxText), Fit(first.VesselTypeScope, PersonCredentialPolicy.MaxIssuer), Fit(first.StcwReference, PersonCredentialPolicy.MaxIssuer),
            Fit(first.EndorsementNumber, PersonCredentialPolicy.MaxNumber), first.EndorsementExpiry, Fit(first.Notes, PersonCredentialPolicy.MaxText)));
        // A type text that does not fit the code field stays visible as a note and the draft cannot be submitted without a type.
        if (target.TypeCode == null && Fit(first.CertificateTypeReference, PersonCredentialPolicy.MaxIssuer) is { } longType && target.Notes == null) target.Notes = longType;
        db.PersonCredentials.Add(target);
        db.PersonCredentialRevisions.Add(new() { TenantId = first.TenantId, CredentialId = target.Id, Revision = 1, Action = MoveAction, State = target.State, ActorId = actor, RecordedAt = now });
        return target;
    }

    public const string MoveAction = "MoveFromVesselCard", SyncAction = "SyncFromVesselCard";

    // A later save through the legacy vessel template (import, integration, API clients) follows into the person draft only while nobody has
    // worked on that draft on the person card. Once HR edits, submits or verifies it, the person record is theirs and is not overwritten.
    public static async Task<bool> SyncAsync(PoseidonDbContext db, Credential legacy, string actor, DateTimeOffset now, CancellationToken ct)
    {
        if (legacy.PersonCredentialId is not { } id) return false;
        var target = await db.PersonCredentials.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == legacy.TenantId, ct);
        if (target == null || target.State != PersonCredentialStates.Draft || target.LegacyCredentialId != legacy.Id) return false;
        var last = await db.PersonCredentialRevisions.AsNoTracking().Where(x => x.CredentialId == id).OrderByDescending(x => x.Revision).Select(x => x.Action).FirstAsync(ct);
        if (last is not (MoveAction or SyncAction)) return false;
        var expiryKind = legacy.ExpiryDate != null ? PersonCredentialExpiryKinds.Dated : PersonCredentialExpiryKinds.Unknown;
        target.Capture(new(Fit(legacy.CertificateTypeReference, PersonCredentialPolicy.MaxCode), Fit(legacy.CertificateNumber, PersonCredentialPolicy.MaxNumber), null,
            Fit(legacy.Issuer, PersonCredentialPolicy.MaxIssuer), null, legacy.IssueDate, expiryKind, legacy.ExpiryDate, null,
            Fit(legacy.Limitations, PersonCredentialPolicy.MaxText), Fit(legacy.VesselTypeScope, PersonCredentialPolicy.MaxIssuer), Fit(legacy.StcwReference, PersonCredentialPolicy.MaxIssuer),
            Fit(legacy.EndorsementNumber, PersonCredentialPolicy.MaxNumber), legacy.EndorsementExpiry, Fit(legacy.Notes, PersonCredentialPolicy.MaxText)));
        if (target.TypeCode == null && Fit(legacy.CertificateTypeReference, PersonCredentialPolicy.MaxIssuer) is { } longType && target.Notes == null) target.Notes = longType;
        target.Revision = checked(target.Revision + 1);
        db.PersonCredentialRevisions.Add(new() { TenantId = legacy.TenantId, CredentialId = target.Id, Revision = target.Revision, Action = SyncAction, State = target.State, ActorId = actor, RecordedAt = now });
        return true;
    }
}
