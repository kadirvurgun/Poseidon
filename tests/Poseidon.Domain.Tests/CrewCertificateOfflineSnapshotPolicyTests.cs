using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// OFF-03 / RAD-001-AC4: health categories and personal fields stay off the device; expiry is strict.
[Trait("Requirement", "RAD-001-AC4")]
public class CrewCertificateOfflineSnapshotPolicyTests
{
    private static readonly string[] NoRequirements = [];

    [Theory]
    [InlineData("MEDICAL_FITNESS")]
    [InlineData("Medical certificate (STCW I/9)")]
    [InlineData("ENG 1")]
    [InlineData("eng1")]
    [InlineData("PEME")]
    [InlineData("Yellow Fever Certificate")]
    [InlineData("ICV")]
    [InlineData("Colour vision test")]
    [InlineData("Audiometry")]
    [InlineData("COVID-19 certificate")]
    [InlineData("Dental")]
    [InlineData("Hepatitis B")]
    [InlineData("Sağlık Raporu")]
    [InlineData("SAGLIK_RAPORU")]
    [InlineData("Gemiadamı sağlık yoklama")]
    [InlineData("Health certificate")]
    [InlineData("Yellow fever vaccination")]
    [InlineData("Aşı kartı")]
    [InlineData("Drug and alcohol test")]
    [InlineData("HIV test")]
    [InlineData("Psychometric assessment")]
    public void Health_categories_are_excluded_by_name(string type) =>
        Assert.True(CrewCertificateOfflineSnapshotPolicy.HealthCategory(type, NoRequirements));

    [Theory]
    [InlineData("STCW_II_1_OOW")]
    [InlineData("Basic Safety Training")]
    [InlineData("GMDSS GOC")]
    [InlineData("Tanker Familiarization")]
    [InlineData("Archive copy of COC")]
    [InlineData("Bridge Resource Management")]
    [InlineData("Kaptan yeterliği")]
    [InlineData("Supervision of cargo operations")]
    [InlineData("Revision course")]
    public void Operational_certificates_are_kept(string type) =>
        Assert.False(CrewCertificateOfflineSnapshotPolicy.HealthCategory(type, NoRequirements));

    [Fact]
    public void A_type_referenced_by_a_medical_requirement_is_a_health_category_even_without_a_marker()
    {
        Assert.True(CrewCertificateOfflineSnapshotPolicy.HealthCategory(" ML-5 ", ["ml-5"]));
        Assert.False(CrewCertificateOfflineSnapshotPolicy.HealthCategory("ML-6", ["ML-5"]));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_unknown_type_is_not_silently_classified_as_health(string? type) =>
        Assert.False(CrewCertificateOfflineSnapshotPolicy.HealthCategory(type, ["MEDICAL"]));

    [Fact]
    public void Projected_fields_never_include_personal_or_health_fields()
    {
        var projected = CrewCertificateOfflineSnapshotPolicy.ProjectedFields.Select(f => f.ToUpperInvariant()).ToArray();
        foreach (var excluded in CrewCertificateOfflineSnapshotPolicy.ExcludedFields)
            Assert.DoesNotContain(excluded.ToUpperInvariant(), projected);
        foreach (var word in new[] { "BIRTH", "PASSPORT", "NATIONAL", "ADDRESS", "PHONE", "EMAIL", "MEDICAL", "HEALTH", "NATIONALITY" })
            Assert.DoesNotContain(projected, f => f.Contains(word, StringComparison.Ordinal));
        Assert.Contains("VERIFICATIONSTATE", projected);
        Assert.DoesNotContain("CERTIFICATENUMBER", projected);
        Assert.Equal(projected.Length, projected.Distinct().Count());
    }

    [Fact]
    public void Ended_assignments_are_not_active_and_open_periods_are()
    {
        var day = new DateOnly(2026, 12, 13);
        Assert.True(CrewCertificateOfflineSnapshotPolicy.AssignmentActive(null, day));
        Assert.True(CrewCertificateOfflineSnapshotPolicy.AssignmentActive(day.AddDays(1), day));
        Assert.False(CrewCertificateOfflineSnapshotPolicy.AssignmentActive(day, day));
        Assert.False(CrewCertificateOfflineSnapshotPolicy.AssignmentActive(day.AddDays(-1), day));
    }

    [Fact]
    public void A_copy_expires_at_not_after_and_the_lifetime_does_not_exceed_the_offline_lease_ceiling()
    {
        var at = new DateTimeOffset(2026, 12, 13, 8, 0, 0, TimeSpan.Zero);
        var notAfter = CrewCertificateOfflineSnapshotPolicy.NotAfter(at);
        Assert.Equal(at.AddHours(24), notAfter);
        Assert.True(CrewCertificateOfflineSnapshotPolicy.Lifetime <= TimeSpan.FromSeconds(86400));
        Assert.False(CrewCertificateOfflineSnapshotPolicy.Expired(notAfter, notAfter.AddTicks(-1)));
        Assert.True(CrewCertificateOfflineSnapshotPolicy.Expired(notAfter, notAfter));
        Assert.True(CrewCertificateOfflineSnapshotPolicy.Expired(notAfter, notAfter.AddDays(3)));
    }

    [Fact]
    public void The_snapshot_is_bounded_and_says_it_is_not_a_decision()
    {
        Assert.InRange(CrewCertificateOfflineSnapshotPolicy.MaxItems, 1, CrewCertificateOfflineSnapshotPolicy.RawCeiling);
        Assert.Contains("NOT_AN_ELIGIBILITY_OR_ASSIGNMENT_DECISION", CrewCertificateOfflineSnapshotPolicy.Qualifications);
        Assert.Contains("VERIFICATION_STATE_AS_STORED", CrewCertificateOfflineSnapshotPolicy.Qualifications);
        Assert.Contains("FIELD_MINIMIZATION_PENDING_PRIVACY_DECISION", CrewCertificateOfflineSnapshotPolicy.Qualifications);
    }
}
