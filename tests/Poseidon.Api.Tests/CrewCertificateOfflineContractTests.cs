using System.Text.Json;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// OFF-03 / RAD-001-AC4: the wire item carries exactly the policy's projected fields (no database needed).
[Trait("Requirement", "RAD-001-AC4")]
public sealed class CrewCertificateOfflineContractTests
{
    [Fact]
    public void Snapshot_item_wire_fields_are_exactly_the_policy_projection()
    {
        var item = new CrewCertificateOfflineItem(Guid.NewGuid(), Guid.NewGuid(), null, "Restricted", null, null, null, null, null, null, null, null, "Unverified", null, false, "EXPIRY_UNKNOWN");
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(item, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        var names = json.RootElement.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(CrewCertificateOfflineSnapshotPolicy.ProjectedFields.Order(StringComparer.Ordinal).ToArray(), names);
    }

    [Fact]
    public void Snapshot_envelope_is_a_read_only_lookup_classification()
    {
        var at = DateTimeOffset.UnixEpoch;
        var dto = new CrewCertificateOfflineSnapshotDto(Guid.NewGuid(), CrewCertificateOfflineSnapshotPolicy.Version, at, CrewCertificateOfflineSnapshotPolicy.NotAfter(at),
            DateOnly.FromDateTime(at.UtcDateTime), [], false, 0, CrewCertificateOfflineSnapshotPolicy.ExcludedFields, CrewCertificateOfflineSnapshotPolicy.Qualifications);
        Assert.Contains("NotAnEligibilityOrAssignmentDecision", dto.Classification, StringComparison.Ordinal);
        Assert.Equal(CrewCertificateOfflineSnapshotPolicy.SourceLocator, dto.SourceVersion);
    }
}
