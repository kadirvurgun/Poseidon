using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// UXF-05 integration profile rules. Addresses end in ".invalid" and secret entries are invented names.
[Trait("Requirement", "UXF-05")]
public sealed class IntegrationProfilePolicyTests
{
    private static readonly Guid Company = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static IntegrationProfileInput Input(string? name = "KURGUSAL webhook", string? type = IntegrationProfilePolicy.Webhook, string? direction = IntegrationProfilePolicy.Outbound,
        string? endpoint = "https://hooks.example.invalid/poseidon", string? auth = IntegrationProfilePolicy.Hmac, string? secretId = "fictional/webhook-signing", string? secretVersion = "v1",
        string[]? events = null, string? schedule = IntegrationProfilePolicy.OnEvent, string? notes = null, Guid? company = null) =>
        new(name, company ?? Company, type, direction, endpoint, auth, secretId, secretVersion, events ?? [IntegrationProfilePolicy.RunFinished], schedule, null, notes);

    [Fact]
    public void A_complete_webhook_profile_is_valid_and_an_incomplete_draft_is_also_accepted()
    {
        Assert.Empty(IntegrationProfilePolicy.Validate(Input(), null, false));
        // POL-DEFAULT-01: a draft may lack its address, secret entry, events and schedule.
        Assert.Empty(IntegrationProfilePolicy.Validate(Input(endpoint: null, secretId: null, secretVersion: null, events: [], schedule: null), null, false));
    }

    [Fact]
    public void Required_fields_and_closed_codes_are_checked()
    {
        var errors = IntegrationProfilePolicy.Validate(new IntegrationProfileInput(null, null, null, null, null, null, null, null, null, null, null, null), null, true);
        foreach (var field in new[] { "name", "companyId", "connectorType", "direction", "authType", "expectedVersion" }) Assert.Contains(field, errors.Keys);
        Assert.Equal(["invalid"], IntegrationProfilePolicy.Validate(Input(type: "FTP"), null, false)["connectorType"]);
        Assert.Equal(["invalid"], IntegrationProfilePolicy.Validate(Input(events: ["NOT_AN_EVENT"]), null, false)["events"]);
        Assert.Equal(["invalid"], IntegrationProfilePolicy.Validate(Input(events: [IntegrationProfilePolicy.RunFinished, IntegrationProfilePolicy.RunFinished]), null, false)["events"]);
        Assert.Equal(["invalid"], IntegrationProfilePolicy.Validate(Input(schedule: "EVERY_SECOND"), null, false)["schedule"]);
        // A webhook and an e-mail only send; HMAC signing exists only for webhooks.
        Assert.Equal(["invalid"], IntegrationProfilePolicy.Validate(Input(direction: IntegrationProfilePolicy.Inbound), null, false)["direction"]);
        Assert.Equal(["invalid"], IntegrationProfilePolicy.Validate(Input(type: IntegrationProfilePolicy.RestApi, events: []), null, false)["authType"]);
        Assert.Equal(["not_allowed"], IntegrationProfilePolicy.Validate(Input(type: IntegrationProfilePolicy.Erp, direction: IntegrationProfilePolicy.Inbound, auth: IntegrationProfilePolicy.Bearer), null, false)["events"]);
    }

    [Theory]
    [InlineData("http://hooks.example.invalid/poseidon")]
    [InlineData("https://127.0.0.1/hook")]
    [InlineData("https://localhost/hook")]
    [InlineData("https://hooks.internal/hook")]
    [InlineData("https://hooks.example.invalid/hook?next=https://evil.example.invalid")]
    [InlineData("https://user@hooks.example.invalid/hook")]
    [InlineData("ftp://hooks.example.invalid/hook")]
    public void Only_a_plain_https_address_on_a_public_name_is_an_http_endpoint(string address)
    {
        Assert.Null(IntegrationProfilePolicy.Endpoint(IntegrationProfilePolicy.Webhook, address));
        Assert.Contains("endpointUrl", IntegrationProfilePolicy.Validate(Input(endpoint: address), null, false).Keys);
    }

    [Fact]
    public void Addresses_are_stored_in_one_canonical_form_per_kind()
    {
        Assert.Equal("https://hooks.example.invalid/poseidon", IntegrationProfilePolicy.Endpoint(IntegrationProfilePolicy.Webhook, " https://HOOKS.example.invalid/poseidon/ "));
        Assert.Equal("sftp://files.example.invalid:22/in", IntegrationProfilePolicy.Endpoint(IntegrationProfilePolicy.SftpCsv, "sftp://files.example.invalid:22/in"));
        Assert.Null(IntegrationProfilePolicy.Endpoint(IntegrationProfilePolicy.SftpCsv, "https://files.example.invalid/in"));
        Assert.Equal("ops@example.invalid", IntegrationProfilePolicy.Endpoint(IntegrationProfilePolicy.Email, "Ops@Example.invalid"));
        Assert.Null(IntegrationProfilePolicy.Endpoint(IntegrationProfilePolicy.Email, "not an address"));
    }

    [Fact]
    public void A_pasted_secret_value_is_refused_wherever_it_is_typed()
    {
        // The value below is invented; it only has the shape of a key.
        var pasted = "sk_live_" + new string('a', 6) + "B1c2D3e4F5g6H7i8";
        Assert.Equal(["secret_reference_invalid"], IntegrationProfilePolicy.Validate(Input(secretId: pasted), null, false)["secretId"]);
        Assert.Equal(["secret_material_not_allowed"], IntegrationProfilePolicy.Validate(Input(notes: "token=" + pasted), null, false)["notes"]);
        Assert.Equal(["secret_material_not_allowed"], IntegrationProfilePolicy.Validate(Input(name: "Bearer " + pasted), null, false)["name"]);
        Assert.Equal(["secret_material_not_allowed"], IntegrationProfilePolicy.Validate(Input(endpoint: "https://user:" + pasted + "@hooks.example.invalid/x"), null, false)["endpointUrl"]);
        // No secret entry without a sign-in that needs one.
        Assert.Equal(["not_allowed"], IntegrationProfilePolicy.Validate(Input(type: IntegrationProfilePolicy.RestApi, auth: IntegrationProfilePolicy.NoAuth, events: []), null, false)["secretId"]);
    }

    [Fact]
    public void Switching_on_needs_a_complete_profile_and_a_successful_test_of_the_same_revision()
    {
        var missing = IntegrationProfilePolicy.Missing(IntegrationProfilePolicy.Webhook, IntegrationProfilePolicy.Outbound, null, IntegrationProfilePolicy.Hmac, null, [], IntegrationProfilePolicy.OnEvent);
        Assert.Equal(["endpointUrl", "secret", "events"], missing);
        Assert.Equal("profile_incomplete", IntegrationProfilePolicy.EnableRefusal(missing, IntegrationProfilePolicy.TestOk, 3, 3));
        Assert.Equal("profile_test_required", IntegrationProfilePolicy.EnableRefusal([], null, null, 3));
        Assert.Equal("profile_test_required", IntegrationProfilePolicy.EnableRefusal([], IntegrationProfilePolicy.TestFailed, 3, 3));
        Assert.Equal("profile_test_required", IntegrationProfilePolicy.EnableRefusal([], IntegrationProfilePolicy.TestOk, 2, 3));
        Assert.Null(IntegrationProfilePolicy.EnableRefusal([], IntegrationProfilePolicy.TestOk, 3, 3));
    }

    [Fact]
    public void An_enabled_profile_is_switched_off_before_it_is_changed_or_deleted()
    {
        Assert.False(IntegrationProfilePolicy.CanEdit(IntegrationProfilePolicy.Enabled)); Assert.False(IntegrationProfilePolicy.CanDelete(IntegrationProfilePolicy.Enabled));
        Assert.True(IntegrationProfilePolicy.CanDelete(IntegrationProfilePolicy.Draft)); Assert.True(IntegrationProfilePolicy.CanDelete(IntegrationProfilePolicy.Disabled));
        Assert.True(IntegrationProfilePolicy.Testable(IntegrationProfilePolicy.Erp)); Assert.False(IntegrationProfilePolicy.Testable(IntegrationProfilePolicy.SftpCsv)); Assert.False(IntegrationProfilePolicy.Testable(IntegrationProfilePolicy.Email));
        Assert.Equal(["status"], IntegrationProfilePolicy.ValidateStatus(IntegrationProfilePolicy.Draft, 4).Keys);
    }

    [Fact]
    public void Only_the_run_finished_event_is_delivered_today_and_retries_slow_down()
    {
        Assert.Equal([IntegrationProfilePolicy.RunFinished], IntegrationProfilePolicy.Events.Where(e => e.Delivered).Select(e => e.Code));
        Assert.True(IntegrationProfilePolicy.Backoff(1) < IntegrationProfilePolicy.Backoff(2) && IntegrationProfilePolicy.Backoff(3) < IntegrationProfilePolicy.Backoff(4));
    }

    // QA PR #82 (63.02 §5): a stored secret goes only to an operator allow-list address; an entry covers its own address and the paths below it.
    [Fact]
    public void An_address_is_listed_only_as_an_allow_list_entry_or_below_one()
    {
        string[] allowed = ["https://erp.example.invalid/api", "https://hooks.example.invalid"];
        Assert.True(IntegrationProfilePolicy.Listed("https://erp.example.invalid/api", allowed));
        Assert.True(IntegrationProfilePolicy.Listed("https://erp.example.invalid/api/poseidon", allowed));
        Assert.True(IntegrationProfilePolicy.Listed("https://hooks.example.invalid/any/path", allowed));
        Assert.False(IntegrationProfilePolicy.Listed("https://erp.example.invalid/api2", allowed));
        Assert.False(IntegrationProfilePolicy.Listed("https://erp.example.invalid", allowed));
        Assert.False(IntegrationProfilePolicy.Listed("https://erp.example.invalid.attacker.invalid/api", allowed));
        Assert.False(IntegrationProfilePolicy.Listed("https://hooks.example.invalid:8443/x", allowed));
        Assert.False(IntegrationProfilePolicy.Listed("https://hooks.example.invalid/a/../b", allowed));
        Assert.False(IntegrationProfilePolicy.Listed(null, allowed));
        Assert.False(IntegrationProfilePolicy.Listed("https://erp.example.invalid/api", []));
    }

    [Fact]
    public void A_signed_in_call_and_every_switched_on_http_profile_need_a_listed_address()
    {
        Assert.Equal("endpoint_not_allowed", IntegrationProfilePolicy.CallRefusal(IntegrationProfilePolicy.Bearer, false));
        Assert.Equal("endpoint_not_allowed", IntegrationProfilePolicy.CallRefusal(IntegrationProfilePolicy.Hmac, false));
        Assert.Null(IntegrationProfilePolicy.CallRefusal(IntegrationProfilePolicy.Bearer, true));
        // Without sign-in no secret leaves the server: a test may reach any public https address.
        Assert.Null(IntegrationProfilePolicy.CallRefusal(IntegrationProfilePolicy.NoAuth, false));
        // Switching on needs the allow-list even without sign-in; file and e-mail profiles make no HTTP call.
        Assert.Equal("endpoint_not_allowed", IntegrationProfilePolicy.EnableAddressRefusal(IntegrationProfilePolicy.Webhook, false));
        Assert.Equal("endpoint_not_allowed", IntegrationProfilePolicy.EnableAddressRefusal(IntegrationProfilePolicy.RestApi, false));
        Assert.Null(IntegrationProfilePolicy.EnableAddressRefusal(IntegrationProfilePolicy.Erp, true));
        Assert.Null(IntegrationProfilePolicy.EnableAddressRefusal(IntegrationProfilePolicy.SftpCsv, false));
        Assert.Contains(IntegrationProfilePolicy.EndpointNotListed, IntegrationProfilePolicy.ResultCodes);
        Assert.Contains("endpoint_not_allowed", IntegrationProfilePolicy.AuditCodes);
    }
}
