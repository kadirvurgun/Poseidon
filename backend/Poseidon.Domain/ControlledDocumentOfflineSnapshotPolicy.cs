namespace Poseidon.Domain;

// OFF-04 / RAD-001-AC7 "çevrimdışı doküman: son senkron kontrollü revizyon". Selection rules for the
// read-only offline copy of a vessel's controlled documents. Only the revision that is EFFECTIVE now
// (released intake, publication time not in the future, document not disposed) is eligible; drafts
// (UNPUBLISHED, i.e. pending publication/approval), SUPERSEDED and future-effective revisions never are.
// ISPS-sensitive documents stay invisible without document.isps.read (same as the online list).
// The copy is a reading aid: it is never an acknowledgement, approval or a "current" claim after
// NotAfter. Quotas never drop silently: an item beyond the count quota is counted as omitted and an
// item whose bytes do not fit the byte quota stays listed with ContentState OVER_QUOTA; both set Truncated.
public static class ControlledDocumentOfflineSnapshotPolicy
{
    public const string Version = "controlled-document-offline-v1";
    public const int MaxItems = 50;
    public const long MaxContentBytes = 32L * 1024 * 1024;
    // How long the copy may be presented as the last synchronized controlled copy. The lease upper bound
    // for offline work is an open human/customer decision (RAD gap analysis §7.2); after NotAfter the copy
    // stays readable but is labelled expired, never current. Aligned with the current maximum offline lease (24 h, same as
    // the crew certificate copy) so no offline copy outlives offline authority until that decision is made (QA finding 5).
    public static readonly TimeSpan Validity = TimeSpan.FromHours(24);

    public const string Included = "INCLUDED";
    public const string DownloadRestricted = "DOWNLOAD_RESTRICTED";
    public const string OverQuota = "OVER_QUOTA";
    public static readonly string[] ContentStates = [Included, DownloadRestricted, OverQuota];

    public sealed record Candidate(Guid DocumentId, string Code, string Classification, bool IspsRestricted, string DisposalState,
        long Revision, string IntakeState, string PublicationState, DateTimeOffset? PublishedAt, long ContentLength);

    public sealed record Item(Candidate Source, string ContentState);

    public sealed record Selection(IReadOnlyList<Item> Items, int OmittedCount, long ContentBytes, bool Truncated);

    public static DateTimeOffset NotAfter(DateTimeOffset snapshotAt) => snapshotAt + Validity;

    // Effective now for this reader: the single EFFECTIVE revision, released, published at or before now,
    // on an undisposed document the reader may see.
    public static bool Eligible(Candidate c, DateTimeOffset now, bool ispsPermission) =>
        c.PublicationState == "EFFECTIVE" && c.IntakeState == "RELEASED" && c.PublishedAt is { } published && published <= now &&
        c.DisposalState != "APPROVED" && c.Revision > 0 && c.ContentLength > 0 &&
        ControlledDocumentSecurityPolicy.Visible(c.IspsRestricted, ispsPermission);

    public static Selection Select(IEnumerable<Candidate> candidates, DateTimeOffset now, bool ispsPermission, bool restrictedPermission,
        int maxItems = MaxItems, long maxContentBytes = MaxContentBytes)
    {
        if (maxItems <= 0 || maxContentBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maxItems));
        // One eligible revision per document (the DB allows at most one EFFECTIVE); a duplicate is defensive and fails closed to the newest.
        var eligible = candidates.Where(c => Eligible(c, now, ispsPermission))
            .GroupBy(c => c.DocumentId).Select(g => g.OrderByDescending(c => c.Revision).First())
            .OrderBy(c => c.Code, StringComparer.Ordinal).ThenBy(c => c.DocumentId).ToArray();
        var items = new List<Item>(Math.Min(eligible.Length, maxItems));
        long bytes = 0; var overQuota = false;
        foreach (var c in eligible.Take(maxItems))
        {
            if (ControlledDocumentSecurityPolicy.Content(c.Classification, restrictedPermission).Download != "ALLOWED")
            { items.Add(new(c, DownloadRestricted)); continue; }
            if (c.ContentLength > maxContentBytes - bytes) { items.Add(new(c, OverQuota)); overQuota = true; continue; }
            bytes += c.ContentLength; items.Add(new(c, Included));
        }
        var omitted = Math.Max(0, eligible.Length - maxItems);
        return new(items, omitted, bytes, omitted > 0 || overQuota);
    }
}
