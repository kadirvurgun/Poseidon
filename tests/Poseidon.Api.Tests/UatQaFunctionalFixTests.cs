using Microsoft.Extensions.Configuration;
using Poseidon.Api;
using Xunit;

namespace Poseidon.Api.Tests;

// UAT 29.12.2026 functional findings that need no database. FICTIONAL values only.
public sealed class UatQaFunctionalFixTests
{
    // QA-002: binding a configured list appended it to the PNG default, so the file list named PNG twice and the client refused it.
    [Fact]
    [Trait("Requirement", "QA-002")]
    public void Configured_file_types_are_held_once_each_in_their_order()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["Files:AllowedTypes:0"] = "image/png", ["Files:AllowedTypes:1"] = "image/jpeg", ["Files:AllowedTypes:2"] = "application/pdf" }).Build();
        var settings = new SecureFileSettings(); config.GetSection("Files").Bind(settings);
        Assert.Equal(["image/png", "image/jpeg", "application/pdf"], settings.AllowedTypes);
        settings.ConfiguredTypes = ["application/pdf", "application/pdf"]; Assert.Equal(["application/pdf"], settings.AllowedTypes);
        Assert.Equal(["image/png"], new SecureFileSettings().AllowedTypes);
        Assert.Empty(new SecureFileSettings().ConfiguredTypes);
        // Review: a configured list never inherits the PNG default; PNG applies only when nothing is configured.
        var pdfOnly = new SecureFileSettings(); new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Files:AllowedTypes:0"] = "application/pdf" }).Build()
            .GetSection("Files").Bind(pdfOnly);
        Assert.Equal(["application/pdf"], pdfOnly.AllowedTypes);
        var none = new SecureFileSettings(); new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Files:MaxBytes"] = "1024" }).Build().GetSection("Files").Bind(none);
        Assert.Equal(["image/png"], none.AllowedTypes); Assert.Empty(none.ConfiguredTypes);
        var twice = new SecureFileSettings(); new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["Files:AllowedTypes:0"] = "image/jpeg", ["Files:AllowedTypes:1"] = "image/png", ["Files:AllowedTypes:2"] = "image/jpeg" }).Build().GetSection("Files").Bind(twice);
        Assert.Equal(["image/jpeg", "image/png"], twice.AllowedTypes);
        Assert.Equal(pdfOnly.AllowedTypes, pdfOnly.Snapshot().AllowedTypes);
    }

    // QA-055 (m8): a configured file type longer than the stored type column (32) is a startup error, not a later failed save.
    [Fact]
    [Trait("Requirement", "QA-055")]
    public void A_configured_file_type_longer_than_the_stored_column_is_refused_at_startup()
    {
        var ok = new SecureFileSettings { ConfiguredTypes = ["image/png", "image/jpeg", "application/pdf"] };
        Assert.Same(ok, SecureFileSettings.Validated(ok));
        Assert.Equal(["image/png"], SecureFileSettings.Validated(new SecureFileSettings()).AllowedTypes);
        var exactly = new SecureFileSettings { ConfiguredTypes = [new string('a', Poseidon.Persistence.RecordFile.MimeMaxLength)] };
        Assert.Same(exactly, SecureFileSettings.Validated(exactly)); // unsupported but storable: the file service is unavailable, not a startup error
        var tooLong = new SecureFileSettings { ConfiguredTypes = ["application/vnd.openxmlformats-officedocument.wordprocessingml.document"] };
        var error = Assert.Throws<InvalidOperationException>(() => SecureFileSettings.Validated(tooLong));
        Assert.Contains("SecureFiles:AllowedTypes", error.Message);
        Assert.Contains("32", error.Message);
        Assert.Throws<InvalidOperationException>(() => SecureFileSettings.Validated(new SecureFileSettings { ConfiguredTypes = [""] }));
    }

    // QA-003: the user search matches a person's name (case and accents ignored), never an id prefix.
    [Theory]
    [Trait("Requirement", "QA-003")]
    [InlineData("FICTIONAL Çağla Öztürk", "cagla", true)]
    [InlineData("FICTIONAL Çağla Öztürk", "ÖZTÜRK", true)]
    [InlineData("FICTIONAL Deniz Kaptan", "deniz k", true)]
    [InlineData("FICTIONAL Deniz Kaptan", "1a2b", false)]
    public void A_name_is_found_by_part_of_it(string name, string needle, bool found) =>
        Assert.Equal(found, MembershipEndpoints.NameContains(name, needle));

    // QA-023: a refused voyage names its fields instead of only "some fields are not valid".
    [Fact]
    [Trait("Requirement", "QA-023")]
    public void A_refused_voyage_names_its_fields()
    {
        var at = new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
        Assert.Empty(VoyageEndpoints.RefusedFields(new("FIC-V1", "FICTIONAL A", "FICTIONAL B", at, at.AddHours(5), null)));
        Assert.Equal(["plannedArrivalAt"], VoyageEndpoints.RefusedFields(new("FIC-V1", null, null, at, at, null)));
        Assert.Equal(["fromPort", "notes"], VoyageEndpoints.RefusedFields(new("FIC-V1", new string('x', 201), null, null, null, new string('y', 2001))));
        Assert.Empty(VoyageEndpoints.RefusedFields(null));
    }

    // QA-023 remainder (UAT 30.12.2026): a refused cargo readiness record names its fields, nested ones by their form name.
    [Fact]
    [Trait("Requirement", "QA-023")]
    public void A_refused_cargo_record_names_its_fields()
    {
        var now = new DateTimeOffset(2026, 12, 30, 9, 0, 0, TimeSpan.Zero);
        var details = new Poseidon.Domain.CargoDetails(null, null, null, [], "UNKNOWN", "UNKNOWN", null, null, null, null, null, null, [], [], [], []);
        var ok = new Poseidon.Domain.CargoContent("FIC-C1", "FICTIONAL cargo", "UNKNOWN", "FICTIONAL shipper", now.AddHours(-1), details, new(null, null, []));
        Assert.Empty(CargoCaseEndpoints.RefusedFields(ok, now));
        Assert.Equal(["declaredAt", "unNumber", "packingGroup"], CargoCaseEndpoints.RefusedFields(ok with { DeclaredAt = now.AddDays(1),
            Details = details with { UnNumber = "12", PackingGroup = "IV" } }, now));
        Assert.Equal(["form", "logistics"], CargoCaseEndpoints.RefusedFields(ok with { Form = "CRATE", Logistics = null! }, now));
        Assert.Empty(CargoCaseEndpoints.RefusedFields(null, now));
    }
}
