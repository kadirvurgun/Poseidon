using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// 63.02 §3-7: what a definition may hold, what is still missing, who decides, and the sample check. Synthetic content only.
[Trait("Category", "Unit")]
[Trait("Requirement", "SCREENS-INTEGRATION")]
public sealed class IntegrationPolicyTests
{
    private const string Why = "FICTIONAL recorded reason";
    private static readonly Guid Owner = Guid.NewGuid();
    private static readonly ConnectorContent Empty = new(null, null, null, null, null, null, null, [], null, null, null, null);
    private static readonly ConnectorContent File = new("FICTIONAL crew file", "FILE_IMPORT", "INBOUND", IntegrationPolicy.ControlledFile, "NONE", null, null, ["crew"], new("MANUAL", null), "STANDARD", Owner, null);
    private static readonly ConnectorContent Pull = new("FICTIONAL feed", "PULL_API", "INBOUND", IntegrationPolicy.HttpsJson, "OAUTH2_CLIENT", "ERP-FEED", new("vault/erp-feed/client", "3"), ["equipment"], new("INTERVAL", 3600), "STANDARD", Owner, null);

    private static ImportTemplateDefinition Equipment(params string[] protectedFields) => new("test/equipment",
        [.. new[] { "record_key", "level", "code", "name", "base_version", "parent_ref", "commission_date", "notes", "location" }.Select(k => new ImportTemplateField(k, k is "record_key" or "level", true)),
            .. protectedFields.Select(k => new ImportTemplateField(k, false, false))], false);
    private static MappingEntry Entry(string target, string path, params MappingStep[] steps) => new(target, [path], null, null, steps, null, "REJECT_ROW", null);
    private static MappingContent Map(params MappingEntry[] entries) => new("equipment", [new("/id", "STRING", true), new("/level", "STRING", false), new("/date", "STRING", false), new("/note", "STRING", false), new("/rev", "INT64", false)], entries, ["/id"]);
    private static readonly MappingContent Good = Map(Entry("record_key", "/id"), Entry("level", "/level", new MappingStep("TRIM", null, null, null), new MappingStep("CASE", "UPPER", "en-US", null)),
        Entry("commission_date", "/date", new MappingStep("PARSE_DATE", null, null, "DMY_DOT")), Entry("notes", "/note") with { DefaultValue = "FICTIONAL default" });
    private static MappingSampleValue[] Sample(string? level = " system ", string date = "31.12.2026") => [new("/id", "VALUE", "11111111-1111-4111-8111-111111111111"), new("/level", level == null ? "NULL" : "VALUE", level), new("/date", "VALUE", date)];

    [Fact]
    public void An_empty_connector_can_be_kept_and_names_everything_that_is_missing()
    {
        Assert.Null(IntegrationPolicy.CheckConnector(Empty));
        Assert.Equal(["name", "connector_type", "direction", "protocol", "auth_type", "domains", "schedule", "criticality", "owner"], IntegrationPolicy.ConnectorMissing(Empty, false));
        Assert.Empty(IntegrationPolicy.ConnectorMissing(File, false)); Assert.Empty(IntegrationPolicy.ConnectorMissing(Pull, true));
        // Without the operator's allow-list an address is never complete.
        Assert.Equal(["endpoint"], IntegrationPolicy.ConnectorMissing(Pull, false));
    }

    [Fact]
    public void Type_protocol_login_schedule_and_direction_must_fit_together()
    {
        Assert.Contains("auth_rule", IntegrationPolicy.ConnectorMissing(Pull with { AuthType = "SIGNED_WEBHOOK" }, true));
        Assert.Contains("auth_rule", IntegrationPolicy.ConnectorMissing(Pull with { AuthType = "NONE" }, true));
        Assert.Contains("schedule_rule", IntegrationPolicy.ConnectorMissing(Pull with { ConnectorType = "PUSH_WEBHOOK", AuthType = "SIGNED_WEBHOOK" }, true));
        Assert.Empty(IntegrationPolicy.ConnectorMissing(Pull with { ConnectorType = "PUSH_WEBHOOK", AuthType = "SIGNED_WEBHOOK", Schedule = new("WEBHOOK", null) }, true));
        Assert.Contains("protocol_rule", IntegrationPolicy.ConnectorMissing(File with { SecretRef = new("vault/crew", "1") }, false));
        Assert.Contains("direction_rule", IntegrationPolicy.ConnectorMissing(Pull with { Direction = "OUTBOUND" }, true));
        Assert.Contains("outbound_mapping", IntegrationPolicy.ConnectorMissing(Pull with { Direction = "BIDIRECTIONAL" }, true));
        Assert.Equal("protocol_unsupported", IntegrationPolicy.CheckConnector(Pull with { Protocol = "SFTP_MANIFEST" }));
        Assert.Equal("invalid_request", IntegrationPolicy.CheckConnector(Pull with { Schedule = new("INTERVAL", 59) }));
        Assert.Equal("invalid_request", IntegrationPolicy.CheckConnector(Pull with { Schedule = new("MANUAL", 60) }));
        Assert.Equal("invalid_request", IntegrationPolicy.CheckConnector(Pull with { DomainCodes = ["learning"] }));
        Assert.Equal("invalid_request", IntegrationPolicy.CheckConnector(Pull with { EndpointPolicyCode = "https://example.invalid" }));
    }

    [Fact]
    public void Nothing_makes_a_connector_ready_to_run()
    {
        Assert.Equal(["endpoint_allow_list", "source_system", "adapter", "secret_broker", "worker"], IntegrationPolicy.ActivationBlockers(Pull, false, false));
        Assert.Equal(["endpoint_not_listed", "source_system", "adapter", "secret_broker", "worker"], IntegrationPolicy.ActivationBlockers(Pull, true, false));
        Assert.Equal(["source_system", "adapter", "secret_broker", "worker"], IntegrationPolicy.ActivationBlockers(Pull, true, true));
        Assert.Equal(["source_system", "adapter", "worker"], IntegrationPolicy.ActivationBlockers(File, true, true));
        Assert.DoesNotContain("ACTIVE", IntegrationPolicy.States);
    }

    [Theory]
    [InlineData("-----BEGIN " + "PRIVATE KEY-----")]
    [InlineData("client secret: fictional-value")]
    [InlineData("Password=abc")]
    [InlineData("şifre: 1234")]
    [InlineData("Authorization: Basic abc")]
    [InlineData("use Bearer abcdefgh12345678")]
    [InlineData("eyJhbGciOiJub25lIn0.eyJmaWN0aW9uYWwiOjF9.x")]
    [InlineData("AKIAFICTIONAL0EXAMPLE")]
    [InlineData("https://user:pass@example.invalid/x")]
    [InlineData("0123456789abcdef0123456789abcdef")]
    [InlineData("Fictional0Random1Looking2Value3")]
    public void A_text_that_looks_like_a_secret_is_refused_in_every_free_text(string text)
    {
        Assert.True(SecretText.Looks(text));
        Assert.Equal("secret_material_not_allowed", IntegrationPolicy.CheckConnector(Pull with { Notes = text }));
        Assert.Equal("secret_material_not_allowed", IntegrationPolicy.CheckMapping(Map(Entry("notes", "/note") with { DefaultValue = text }), Equipment()));
        Assert.Equal("secret_material_not_allowed", IntegrationPolicy.CheckMapping(Map(Entry("notes", "/note") with { Notes = text }), Equipment()));
    }

    [Theory]
    [InlineData("/MainEngineCylinder1Temperature", null)]
    [InlineData("/Equipment/SerialNumber2", null)]
    [InlineData("/AKIAFICTIONAL0EXAMPLE", "secret_material_not_allowed")]
    [InlineData("/data/abcdef0123456789abcdef0123456789", "secret_material_not_allowed")]
    public void A_source_field_name_is_refused_only_when_it_has_the_shape_of_a_key(string path, string? expected)
    {
        var map = Map(Entry("record_key", "/id"));
        Assert.Equal(expected, IntegrationPolicy.CheckMapping(map with { SourceFields = [.. map.SourceFields, new(path, "STRING", false)] }, Equipment()));
    }

    [Theory]
    [InlineData("Ask the security team for the secret store entry.")]
    [InlineData("The token is rotated every 90 days by the operator.")]
    [InlineData("Record 11111111-1111-4111-8111-111111111111, order 20261204-0001")]
    [InlineData("Yakıt ve bakım kayıtları haftada bir kez gelir.")]
    public void Ordinary_notes_are_accepted(string text) => Assert.False(SecretText.Looks(text));

    [Theory]
    [InlineData("vault/erp-feed/client", "3", true)]
    [InlineData("vault/erp-feed", "2026-12", true)]
    [InlineData("vault/erp-feed", "v12", true)]
    [InlineData("password", "1", false)]
    [InlineData("Vault/ERP", "1", false)]
    [InlineData("vault/a1b2c3d4e5f60718293a", "1", false)]
    [InlineData("vault/erp-feed", "fictional-key", false)]
    [InlineData("vault/erp feed", "1", false)]
    public void A_credential_is_only_the_name_of_a_store_entry(string id, string version, bool accepted) =>
        Assert.Equal(accepted ? null : "secret_material_not_allowed", IntegrationPolicy.CheckConnector(Pull with { SecretRef = new(id, version) }));

    [Theory]
    [InlineData("https://API.Example.invalid/v1/", "https://api.example.invalid/v1")]
    [InlineData("https://api.example.invalid:8443/v1", "https://api.example.invalid:8443/v1")]
    [InlineData("https://bücher.example.invalid", "https://xn--bcher-kva.example.invalid")]
    [InlineData("http://api.example.invalid", null)]
    [InlineData("https://user@api.example.invalid", null)]
    [InlineData("https://api.example.invalid/?a=1", null)]
    [InlineData("https://api.example.invalid/#a", null)]
    [InlineData("https://api.example.invalid/a/../b", null)]
    [InlineData("https://api.example.invalid/a%2fb", null)]
    [InlineData("https://api.example.invalid//b", null)]
    [InlineData("https://127.0.0.1/", null)]
    [InlineData("https://2130706433/", null)]
    [InlineData("https://0x7f.1/", null)]
    [InlineData("https://[::1]/", null)]
    [InlineData("https://localhost/", null)]
    [InlineData("https://erp/", null)]
    [InlineData("https://erp.local/", null)]
    [InlineData("https://metadata.google.internal/", null)]
    public void Only_a_plain_public_https_address_can_be_listed(string address, string? canonical) => Assert.Equal(canonical, EndpointAddress.Canonical(address));

    [Fact]
    public void A_mapping_writes_only_fields_that_the_target_lets_a_person_write()
    {
        var target = Equipment("verification_status");
        Assert.Null(IntegrationPolicy.CheckMapping(Good, target)); Assert.Empty(IntegrationPolicy.MappingMissing(Good, target));
        Assert.Equal("protected_target_field", IntegrationPolicy.CheckMapping(Map(Entry("verification_status", "/note")), target));
        Assert.Equal("target_schema_unsupported", IntegrationPolicy.CheckMapping(Map(Entry("unknown", "/note")), target));
        Assert.Equal("target_schema_unsupported", IntegrationPolicy.CheckMapping(Good, null));
        Assert.Equal("source_path_invalid", IntegrationPolicy.CheckMapping(Map(Entry("notes", "/other")), target));
        Assert.Equal("invalid_request", IntegrationPolicy.CheckMapping(Map(Entry("notes", "/note"), Entry("notes", "/id")), target));
        // A fixed text never becomes an identity, a date or a level.
        Assert.Equal("default_not_allowed", IntegrationPolicy.CheckMapping(Map(Entry("level", "/level") with { DefaultValue = "SYSTEM" }), target));
        Assert.Equal("default_not_allowed", IntegrationPolicy.CheckMapping(Map(Entry("code", "/id") with { SourcePaths = [], Literal = "X1" }), target));
        Assert.Equal("identity_source_invalid", IntegrationPolicy.CheckMapping(Map(Entry("record_key", "/id") with { SourcePaths = ["/id", "/note"] }), target));
        Assert.Equal("identity_source_invalid", IntegrationPolicy.CheckMapping(Good with { IdentityPaths = ["/note"] }, target));
    }

    [Theory]
    [InlineData("EVAL", null, null, null)]
    [InlineData("REGEX", null, null, null)]
    [InlineData("CASE", "UPPER", "xx-XX", null)]
    [InlineData("CASE", "TITLE", "en-US", null)]
    [InlineData("PARSE_DATE", null, null, "yyyy-MM-dd")]
    [InlineData("TRIM", "UPPER", null, null)]
    public void Only_the_closed_steps_exist(string op, string? mode, string? locale, string? format) =>
        Assert.Equal("invalid_request", IntegrationPolicy.CheckMapping(Map(Entry("notes", "/note", new MappingStep(op, mode, locale, format))), Equipment()));

    [Theory]
    [InlineData("/a/*")]
    [InlineData("a")]
    [InlineData("/")]
    [InlineData("/a~0b")]
    [InlineData("/a\n")]
    public void A_source_path_is_a_plain_pointer(string path) =>
        Assert.Equal("invalid_request", IntegrationPolicy.CheckMapping(new("equipment", [new(path, "STRING", true)], [], []), Equipment()));

    [Fact]
    public void An_incomplete_mapping_can_be_kept_and_names_its_open_fields()
    {
        var empty = new MappingContent("equipment", [], [], []);
        Assert.Null(IntegrationPolicy.CheckMapping(empty, Equipment()));
        Assert.Equal(["source_fields", "identity_paths", "target_required:record_key", "target_required:level"], IntegrationPolicy.MappingMissing(empty, Equipment()));
        var open = Map(Entry("record_key", "/id"), Entry("level", "/level") with { SourcePaths = [] }, Entry("commission_date", "/date"), Entry("base_version", "/rev"));
        Assert.Equal(["entry_source:level", "entry_type:commission_date"], IntegrationPolicy.MappingMissing(open, Equipment()));
    }

    [Fact]
    public void The_sample_check_is_exact_and_keeps_missing_and_empty_apart()
    {
        var run = IntegrationPolicy.Run(Good, Equipment(), Sample());
        Assert.Equal("MAPPED", run.Outcome); Assert.Equal(["11111111-1111-4111-8111-111111111111", "SYSTEM", "2026-12-31", "FICTIONAL default"], run.Results.Select(r => r.Value)); Assert.True(run.Results[3].DefaultApplied);
        // The default replaces an absent field only, never an empty one.
        var empty = IntegrationPolicy.Run(Good, Equipment(), [.. Sample(), new("/note", "NULL", null)]); Assert.Equal(("NULL", (string?)null, false), (empty.Results[3].State, empty.Results[3].Value, empty.Results[3].DefaultApplied));
        var missing = IntegrationPolicy.Run(Good, Equipment(), Sample(level: null)); Assert.Equal(("REJECT_ROW", "TARGET_REQUIRED"), (missing.Outcome, missing.Results[1].Code));
        Assert.Equal("VALUE_NOT_READABLE", IntegrationPolicy.Run(Good, Equipment(), Sample(date: "12/31/2026")).Results[2].Code);
        var none = IntegrationPolicy.Run(Good, Equipment(), []); Assert.Equal(["IDENTITY_MISSING"], none.Codes); Assert.Equal("REJECT_ROW", none.Outcome);
    }

    [Fact]
    public void Case_follows_the_chosen_language_and_the_error_rule_of_the_field_decides_the_row()
    {
        var turkish = Map([.. Good.Entries.Select(e => e.TargetField == "level" ? e with { Steps = [new("CASE", "UPPER", "tr-TR", null)], ErrorPolicy = "QUARANTINE_ROW" } : e)]);
        Assert.Equal("SİSTEM", IntegrationPolicy.Run(turkish, Equipment(), Sample("sistem")).Results[1].Value);
        Assert.Equal("QUARANTINE_ROW", IntegrationPolicy.Run(turkish, Equipment(), Sample(level: null)).Outcome);
        var stop = Map([.. turkish.Entries.Select(e => e.TargetField == "commission_date" ? e with { ErrorPolicy = "STOP_RUN" } : e)]);
        Assert.Equal("STOP_RUN", IntegrationPolicy.Run(stop, Equipment(), Sample(level: null, date: "x")).Outcome);
        var wrong = IntegrationPolicy.Run(Good, Equipment(), [.. Sample().Skip(1), new("/id", "VALUE", "7")]); Assert.Equal("REFERENCE_INVALID", wrong.Results[0].Code);
        Assert.Equal("SOURCE_TYPE_INVALID", IntegrationPolicy.Run(Map(Entry("base_version", "/rev")), Equipment(), [new("/rev", "VALUE", "1.5")]).Results[0].Code);
        var joined = Map(Entry("notes", "/note") with { SourcePaths = ["/note", "/level"], Separator = "-" });
        Assert.Equal("a-b", IntegrationPolicy.Run(joined, Equipment(), [new("/note", "VALUE", "a"), new("/level", "VALUE", "b")]).Results[0].Value);
        Assert.Equal("MAPPING_LIMIT_EXCEEDED", IntegrationPolicy.Run(joined, Equipment(), [new("/note", "VALUE", new('a', 3000)), new("/level", "VALUE", new('b', 3000))]).Results[0].Code);
    }

    [Fact]
    public void A_sample_names_only_fields_of_the_mapping()
    {
        Assert.True(IntegrationPolicy.ValidSample(Good, Sample())); Assert.False(IntegrationPolicy.ValidSample(Good, null)); Assert.False(IntegrationPolicy.ValidSample(Good, [new("/other", "VALUE", "x")]));
        Assert.False(IntegrationPolicy.ValidSample(Good, [new("/id", "MISSING", "x")])); Assert.False(IntegrationPolicy.ValidSample(Good, [new("/id", "VALUE", null)])); Assert.False(IntegrationPolicy.ValidSample(Good, [null!]));
    }

    // Three people: whoever wrote, submitted or reopened any version decides on none of them.
    [Fact]
    public void Only_a_person_who_wrote_no_version_decides()
    {
        Guid writer = Guid.NewGuid(), submitter = Guid.NewGuid(), third = Guid.NewGuid(); Guid[] authors = [writer, submitter];
        Assert.Equal("separation_of_duties", IntegrationPolicy.Decide("IN_REVIEW", "APPROVE", Why, writer, authors, submitter).Failure);
        Assert.Equal("separation_of_duties", IntegrationPolicy.Decide("IN_REVIEW", "REJECT", Why, submitter, authors, submitter).Failure);
        Assert.Equal("separation_of_duties", IntegrationPolicy.Decide("IN_REVIEW", "RETURN", Why, submitter, [writer], submitter).Failure);
        Assert.Equal(IntegrationPolicy.Approved, IntegrationPolicy.Decide("IN_REVIEW", "APPROVE", Why, third, authors, submitter).ToState);
        Assert.Equal(IntegrationPolicy.Returned, IntegrationPolicy.Decide("IN_REVIEW", "RETURN", Why, third, authors, submitter).ToState);
        Assert.Equal(IntegrationPolicy.Rejected, IntegrationPolicy.Decide("IN_REVIEW", "REJECT", Why, third, authors, submitter).ToState);
        Assert.Equal("invalid_request", IntegrationPolicy.Decide("IN_REVIEW", "ACTIVATE", Why, third, authors, submitter).Failure);
        Assert.Equal("invalid_request", IntegrationPolicy.Decide("IN_REVIEW", "APPROVE", "short", third, authors, submitter).Failure);
    }

    [Fact]
    public void Each_step_is_possible_from_its_own_states_only()
    {
        string[] From(Func<string, DefinitionStep> step) => [.. IntegrationPolicy.States.Where(s => step(s).ToState != null)];
        Assert.Equal(["DRAFT", "RETURNED"], From(IntegrationPolicy.Edit)); Assert.Equal(["DRAFT", "RETURNED"], From(s => IntegrationPolicy.Submit(s, [])));
        Assert.Equal(["REJECTED", "APPROVED"], From(s => IntegrationPolicy.Revise(s, Why))); Assert.Equal(["DRAFT", "RETURNED", "REJECTED", "APPROVED"], From(s => IntegrationPolicy.Retire(s, Why, false)));
        Assert.Equal("definition_in_use", IntegrationPolicy.Retire("DRAFT", Why, true).Failure); Assert.Equal(["name"], IntegrationPolicy.Submit("DRAFT", ["name"]).Missing);
    }
}
