using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// OFF-04 / RAD-001-AC7: only the revision in force is copied offline; quotas never drop silently.
[Trait("Requirement", "RAD-001-AC7")]
public sealed class ControlledDocumentOfflineSnapshotPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 9, 0, 0, TimeSpan.Zero);

    private static ControlledDocumentOfflineSnapshotPolicy.Candidate C(string code, long revision = 1, string publication = "EFFECTIVE", string intake = "RELEASED",
        DateTimeOffset? published = null, string disposal = "NONE", string classification = "INTERNAL", bool isps = false, long length = 1000, Guid? id = null) =>
        new(id ?? Guid.NewGuid(), code, classification, isps, disposal, revision, intake, publication, published ?? Now.AddDays(-1), length);

    [Theory]
    [InlineData("UNPUBLISHED")] // draft / pending publication approval
    [InlineData("SUPERSEDED")]
    public void Draft_pending_and_superseded_revisions_are_never_copied(string publication)
    {
        var selection = ControlledDocumentOfflineSnapshotPolicy.Select([C("SMS-01", publication: publication)], Now, false, false);
        Assert.Empty(selection.Items);
        Assert.Equal(0, selection.OmittedCount);
        Assert.False(selection.Truncated);
    }

    [Fact]
    public void Future_effective_quarantined_unpublished_time_and_disposed_documents_are_excluded()
    {
        var selection = ControlledDocumentOfflineSnapshotPolicy.Select([
            C("A", published: Now.AddMinutes(1)),
            C("B", intake: "QUARANTINED"),
            C("C") with { PublishedAt = null },
            C("D", disposal: "APPROVED"),
            C("E", length: 0),
            C("F", published: Now)], Now, false, false);
        Assert.Equal(["F"], selection.Items.Select(i => i.Source.Code));
    }

    [Fact]
    public void A_disposal_request_does_not_withdraw_the_revision_in_force()
    {
        var selection = ControlledDocumentOfflineSnapshotPolicy.Select([C("A", disposal: "REQUESTED")], Now, false, false);
        Assert.Equal(ControlledDocumentOfflineSnapshotPolicy.Included, Assert.Single(selection.Items).ContentState);
    }

    [Fact]
    public void Isps_documents_stay_invisible_without_the_named_permission()
    {
        var isps = C("SSP", classification: "RESTRICTED", isps: true);
        Assert.Empty(ControlledDocumentOfflineSnapshotPolicy.Select([isps], Now, false, true).Items);
        Assert.Equal(ControlledDocumentOfflineSnapshotPolicy.Included, Assert.Single(ControlledDocumentOfflineSnapshotPolicy.Select([isps], Now, true, true).Items).ContentState);
    }

    [Fact]
    public void Restricted_content_without_download_permission_is_listed_but_not_copied()
    {
        var selection = ControlledDocumentOfflineSnapshotPolicy.Select([C("R", classification: "RESTRICTED")], Now, false, false);
        var item = Assert.Single(selection.Items);
        Assert.Equal(ControlledDocumentOfflineSnapshotPolicy.DownloadRestricted, item.ContentState);
        Assert.Equal(0, selection.ContentBytes);
        Assert.False(selection.Truncated);
    }

    [Fact]
    public void Count_quota_reports_omitted_documents_and_truncation()
    {
        var candidates = Enumerable.Range(0, 5).Select(i => C($"DOC-{i}")).ToArray();
        var selection = ControlledDocumentOfflineSnapshotPolicy.Select(candidates, Now, false, false, maxItems: 3);
        Assert.Equal(["DOC-0", "DOC-1", "DOC-2"], selection.Items.Select(i => i.Source.Code));
        Assert.Equal(2, selection.OmittedCount);
        Assert.True(selection.Truncated);
    }

    [Fact]
    public void Byte_quota_keeps_the_item_listed_as_over_quota_and_fills_with_what_fits()
    {
        var selection = ControlledDocumentOfflineSnapshotPolicy.Select([C("A", length: 600), C("B", length: 600), C("C", length: 400)], Now, false, false, maxContentBytes: 1000);
        Assert.Equal([ControlledDocumentOfflineSnapshotPolicy.Included, ControlledDocumentOfflineSnapshotPolicy.OverQuota, ControlledDocumentOfflineSnapshotPolicy.Included],
            selection.Items.Select(i => i.ContentState));
        Assert.Equal(1000, selection.ContentBytes);
        Assert.Equal(0, selection.OmittedCount);
        Assert.True(selection.Truncated);
    }

    [Fact]
    public void Order_is_deterministic_and_one_revision_per_document()
    {
        var id = Guid.NewGuid();
        var selection = ControlledDocumentOfflineSnapshotPolicy.Select([C("B"), C("A", revision: 2, id: id), C("A", revision: 3, id: id)], Now, false, false);
        Assert.Equal([("A", 3L), ("B", 1L)], selection.Items.Select(i => (i.Source.Code, i.Source.Revision)));
    }

    [Fact]
    public void Not_after_is_server_snapshot_time_plus_the_fixed_validity()
    {
        Assert.Equal(Now.AddHours(36), ControlledDocumentOfflineSnapshotPolicy.NotAfter(Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => ControlledDocumentOfflineSnapshotPolicy.Select([], Now, false, false, maxItems: 0));
    }
}
