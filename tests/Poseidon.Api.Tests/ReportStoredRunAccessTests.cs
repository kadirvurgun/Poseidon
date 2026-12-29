using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// HARDEN-03-F1 (security hardening 25.12.2026): a stored report run keeps rows produced under the rights of that moment. Its rows are shown
// again only while the reader still sees the definition and still reads its active source report. Invented accounts and ids only.
[Trait("Requirement", "SCREENS-REPORTS")]
public sealed class ReportStoredRunAccessTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static TrustedActor Reader(Guid id, params string[] permissions) => new(id, Tenant, ["directory.read", .. permissions], true, false, []) { RoleContext = Guid.NewGuid().ToString("D") };
    private static ReportDefinition Definition(Guid owner, string source) => new() { TenantId = Tenant, Id = Guid.NewGuid(), Name = "FICTIONAL report", SourceReportId = source, OwnerId = owner };

    [Fact]
    public void Rows_of_a_stored_run_follow_the_current_right_on_its_source()
    {
        var owner = Guid.NewGuid();
        var certificates = Definition(owner, StandardReports.CertificateDates);
        Assert.True(ReportDesignEndpoints.ShowsStored(Reader(owner, "certificate.read"), certificates));
        // certificate.read withdrawn after the run: the stored certificate rows stay hidden.
        Assert.False(ReportDesignEndpoints.ShowsStored(Reader(owner), certificates));
        // No reading scope at all.
        Assert.False(ReportDesignEndpoints.ShowsStored(new TrustedActor(owner, Tenant, ["directory.read", "certificate.read"], false, false, []), certificates));
    }

    [Fact]
    public void A_missing_unknown_or_foreign_definition_shows_no_rows()
    {
        var owner = Guid.NewGuid(); var reader = Reader(owner, "certificate.read");
        Assert.False(ReportDesignEndpoints.ShowsStored(reader, null));
        Assert.False(ReportDesignEndpoints.ShowsStored(reader, Definition(owner, "STD-UNKNOWN")));
        // Somebody else's private definition is not visible, so its rows are not either.
        Assert.False(ReportDesignEndpoints.ShowsStored(reader, Definition(Guid.NewGuid(), StandardReports.CertificateDates)));
    }
}
