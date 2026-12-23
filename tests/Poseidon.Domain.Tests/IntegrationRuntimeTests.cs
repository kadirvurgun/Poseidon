using System.Net;
using System.Text;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// 63.02 §5, §9-14 and §18. FICTIONAL values only; no clock, network or store.
[Trait("Category", "Unit")]
[Trait("Requirement", "OPEN-AUTOMATION")]
public sealed class IntegrationRuntimeTests
{
    private static readonly ImportTemplateDefinition Equipment = new("test/equipment", [.. new[] { "record_key", "level", "code", "name", "notes" }.Select(k => new ImportTemplateField(k, k is "record_key" or "level", true))], false);
    private static MappingEntry Entry(string target, string path, string policy = "REJECT_ROW") => new(target, [path], null, null, [], null, policy, null);
    private static readonly MappingContent Mapping = new("equipment", [new("/id", "STRING", true), new("/kind/name", "STRING", false), new("/count", "INT64", false), new("/note", "STRING", false)],
        [Entry("record_key", "/id"), Entry("level", "/kind/name"), Entry("notes", "/note")], ["/id"]);
    private static readonly ConnectorContent File = new("FICTIONAL file", "FILE_IMPORT", "INBOUND", IntegrationPolicy.ControlledFile, "NONE", null, null, ["equipment"], new("MANUAL", null), "STANDARD", Guid.NewGuid(), null);
    private static readonly ConnectorContent Pull = File with { ConnectorType = "PULL_API", Protocol = IntegrationPolicy.HttpsJson, AuthType = "OAUTH2_CLIENT", EndpointPolicyCode = "ERP", SecretRef = new("vault/erp", "1") };
    private static (SourceRecord[]? Records, string? Failure) Json(string text) => IntegrationRuntime.ReadJson(Encoding.UTF8.GetBytes(text), Mapping);
    private static string Id(int n) => $"11111111-1111-4111-8111-{n:D12}";

    [Fact]
    public void Every_missing_part_of_a_connector_is_named_before_it_can_run()
    {
        Assert.Equal(["approved_version"], IntegrationRuntime.Blockers(null, true, true, true, true, true, true));
        Assert.Empty(IntegrationRuntime.Blockers(Pull, true, true, true, true, true, true)); Assert.Empty(IntegrationRuntime.Blockers(File, false, false, false, false, true, false));
        Assert.Equal(["endpoint_allow_list", "secret_broker", "worker", "approved_mapping"], IntegrationRuntime.Blockers(Pull, false, false, false, false, false, false));
        Assert.Equal(["endpoint_not_listed"], IntegrationRuntime.Blockers(Pull, true, false, false, true, true, true)); Assert.Equal(["token_address"], IntegrationRuntime.Blockers(Pull, true, true, false, true, true, true));
        Assert.Empty(IntegrationRuntime.Blockers(Pull with { AuthType = "MTLS" }, true, true, false, true, true, true));
        Assert.Equal(["approved_mapping"], IntegrationRuntime.Blockers(File, false, false, false, false, false, false)); Assert.Empty(IntegrationRuntime.Blockers(File with { ConnectorType = "OUTBOUND_COMMAND", Direction = "OUTBOUND" }, false, false, false, false, false, false));
        Assert.Contains("webhook_receiver", IntegrationRuntime.Blockers(Pull with { ConnectorType = "PUSH_WEBHOOK", AuthType = "SIGNED_WEBHOOK" }, true, true, true, true, true, true));
    }

    [Theory]
    [InlineData("""{"id":"a"}""", "SOURCE_INVALID")]
    [InlineData("""[1]""", "SOURCE_INVALID")]
    [InlineData("""[{"id":"a","id":"b"}]""", "SOURCE_INVALID")]
    [InlineData("""[{"id":"a"}""", "SOURCE_INVALID")]
    [InlineData("<html></html>", "SOURCE_INVALID")]
    [InlineData("[]", "SOURCE_EMPTY")]
    [InlineData("""{"items":[]}""", "SOURCE_EMPTY")]
    public void A_document_that_is_not_a_list_of_records_is_refused(string text, string code) => Assert.Equal(code, Json(text).Failure);

    [Fact]
    public void Size_and_number_of_records_are_limited()
    {
        Assert.Equal("SOURCE_TOO_LARGE", Json(new string(' ', IntegrationRuntime.MaxBytes + 1)).Failure);
        Assert.Equal("SOURCE_TOO_LARGE", Json("[" + string.Join(',', Enumerable.Repeat("{}", IntegrationRuntime.MaxRecords + 1)) + "]").Failure);
        Assert.Equal("SOURCE_INVALID", Json("[" + string.Concat(Enumerable.Repeat("{\"a\":", 20)) + "1" + new string('}', 20) + "]").Failure);
    }

    [Fact]
    public void Missing_empty_and_wrong_typed_values_stay_different()
    {
        var (records, failure) = Json($$$"""{"items":[{"id":"{{{Id(1)}}}","kind":{"name":"Equipment"},"count":7,"note":null},{"id":5,"kind":"text","count":"7"}]}"""); Assert.Null(failure);
        Assert.Equal([("/id", "VALUE", Id(1)), ("/kind/name", "VALUE", "Equipment"), ("/count", "VALUE", "7"), ("/note", "NULL", (string?)null)], records![0].Values.Select(v => (v.Path, v.State, v.Value))); Assert.Empty(records[0].Mismatch);
        Assert.Equal(["/id", "/count"], records[1].Mismatch); Assert.Equal(["NULL", "MISSING", "NULL", "MISSING"], records[1].Values.Select(v => v.State));
    }

    [Fact]
    public void Only_rows_without_any_finding_are_staged_and_the_others_are_listed()
    {
        var (records, _) = Json($$$"""[{"id":"{{{Id(1)}}}","kind":{"name":"Equipment"},"note":"a"},{"id":"{{{Id(2)}}}","kind":{},"note":"b"},{"id":7,"kind":{"name":"Equipment"},"note":"c"},{"id":"{{{Id(4)}}}","kind":{"name":"Equipment"}}]""");
        var result = IntegrationRuntime.Map(Mapping, Equipment, records!); Assert.Null(result.Failure); Assert.Equal(["record_key", "level", "notes"], result.Table.Headers);
        Assert.Equal([Id(1), "Equipment", "a"], Assert.Single(result.Table.Rows)); Assert.Equal([1, 2, 3, 4], result.Rows.Select(r => r.Number));
        Assert.Equal("MAPPED", result.Rows[0].Outcome); Assert.All(result.Rows.Skip(1), r => { Assert.NotEqual("MAPPED", r.Outcome); Assert.NotEmpty(r.Codes); });
        Assert.Contains("SOURCE_TYPE_INVALID", result.Rows[2].Codes); Assert.Contains("notes:FIELD_PARTLY_MISSING", result.Rows[3].Codes);
        // Codes carry no value of the source.
        Assert.DoesNotContain(result.Rows.SelectMany(r => r.Codes), c => c.Contains("1111", StringComparison.Ordinal));
    }

    [Fact]
    public void A_repeated_identity_refuses_every_copy_and_a_field_that_nobody_sends_is_not_cleared()
    {
        var (records, _) = Json($$$"""[{"id":"{{{Id(1)}}}","kind":{"name":"Equipment"}},{"id":"{{{Id(1).ToUpperInvariant()}}}","kind":{"name":"Equipment"}},{"id":"{{{Id(2)}}}","kind":{"name":"Equipment"}}]""");
        var result = IntegrationRuntime.Map(Mapping, Equipment, records!); Assert.Equal(["record_key", "level"], result.Table.Headers); Assert.Equal(Id(2), Assert.Single(result.Table.Rows)[0]);
        Assert.All(result.Rows.Take(2), r => Assert.Contains("IDENTITY_REPEATED", r.Codes));
        Assert.Equal("NO_USABLE_ROW", IntegrationRuntime.Map(Mapping, Equipment, records![..2]).Failure);
    }

    [Fact]
    public void One_row_can_stop_the_whole_run_when_the_mapping_says_so()
    {
        var stop = Mapping with { Entries = [Entry("record_key", "/id"), Entry("level", "/kind/name", "STOP_RUN")] };
        var (records, _) = Json($$$"""[{"id":"{{{Id(1)}}}","kind":{"name":"Equipment"}},{"id":"{{{Id(2)}}}","kind":{"name":null}}]"""); var result = IntegrationRuntime.Map(stop, Equipment, records!);
        Assert.Equal("MAPPING_STOPPED", result.Failure); Assert.Empty(result.Table.Rows);
    }

    [Fact]
    public void A_sheet_is_read_by_its_header_names()
    {
        var flat = Mapping with { SourceFields = [new("/id", "STRING", true), new("/level", "STRING", false), new("/note", "STRING", false)], Entries = [Entry("record_key", "/id"), Entry("level", "/level")] };
        var (records, failure) = IntegrationRuntime.ReadTable(new(["level", "id"], [["Equipment", Id(1)], ["", Id(2)]]), flat); Assert.Null(failure);
        Assert.Equal(["VALUE", "VALUE", "MISSING"], records![0].Values.Select(v => v.State)); Assert.Equal("NULL", records[1].Values[1].State);
        Assert.Equal("SOURCE_EMPTY", IntegrationRuntime.ReadTable(new(["id"], []), flat).Failure); Assert.Equal("SOURCE_INVALID", IntegrationRuntime.ReadTable(new(["id", "id"], [["a", "b"]]), flat).Failure);
    }

    [Fact]
    public void Attempts_wait_longer_each_time_and_then_stop()
    {
        Assert.Equal([1, 5, 15], Enumerable.Range(1, 3).Select(n => (int)IntegrationRuntime.RetryAfter(n)!.Value.TotalMinutes)); Assert.Null(IntegrationRuntime.RetryAfter(IntegrationRuntime.MaxAttempts)); Assert.Null(IntegrationRuntime.RetryAfter(0));
    }

    [Fact]
    public void Health_is_unknown_without_a_real_attempt_and_old_success_is_not_healthy()
    {
        var now = new DateTimeOffset(2026, 12, 4, 12, 0, 0, TimeSpan.Zero); string Of(string? state, double hours, int? interval = null, bool blocked = false) => IntegrationRuntime.Health(blocked, state, state == null ? null : now.AddHours(-hours), interval, now);
        Assert.Equal("UNKNOWN", Of(null, 0)); Assert.Equal("BLOCKED", Of("ACCEPTED", 1, null, true)); Assert.Equal("HEALTHY", Of("STAGED", 1)); Assert.Equal("STALE", Of("ACCEPTED", 25)); Assert.Equal("HEALTHY", Of("ACCEPTED", 25, 86400)); Assert.Equal("STALE", Of("ACCEPTED", 49, 86400));
        Assert.Equal("UNAVAILABLE", Of("DEAD_LETTER", 1)); Assert.Equal("UNAVAILABLE", Of("UNKNOWN", 1)); Assert.Equal("DEGRADED", Of("RETRY_WAIT", 1));
        Assert.Equal("UNAVAILABLE", IntegrationRuntime.Worst(["HEALTHY", "UNAVAILABLE", "UNKNOWN"])); Assert.Equal("UNKNOWN", IntegrationRuntime.Worst([]));
    }

    [Theory]
    [InlineData("10.1.2.3")]
    [InlineData("100.64.0.1")]
    [InlineData("127.0.0.1")]
    [InlineData("169.254.169.254")]
    [InlineData("172.31.255.255")]
    [InlineData("192.168.1.1")]
    [InlineData("198.18.0.1")]
    [InlineData("203.0.113.7")]
    [InlineData("224.0.0.1")]
    [InlineData("255.255.255.255")]
    [InlineData("0.0.0.0")]
    [InlineData("::")]
    [InlineData("::1")]
    [InlineData("::ffff:10.0.0.1")]
    [InlineData("::ffff:169.254.169.254")]
    [InlineData("64:ff9b::a9fe:a9fe")]
    [InlineData("2002:0a00:0001::1")]
    [InlineData("2001::1")]
    [InlineData("2001:db8::1")]
    [InlineData("fc00::1")]
    [InlineData("fd00:ec2::254")]
    [InlineData("fe80::1")]
    [InlineData("ff02::1")]
    public void Private_local_metadata_and_carrier_addresses_are_never_used(string address) => Assert.False(PublicAddress.Is(IPAddress.Parse(address)));

    [Theory]
    [InlineData("8.8.8.8")]
    [InlineData("172.32.0.1")]
    [InlineData("::ffff:8.8.8.8")]
    [InlineData("2606:4700:4700::1111")]
    public void A_public_address_can_be_used(string address) => Assert.True(PublicAddress.Is(IPAddress.Parse(address)));
}
