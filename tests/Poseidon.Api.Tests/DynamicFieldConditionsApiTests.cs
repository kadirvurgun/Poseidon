using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// UAT3-DYNFIELD-CONDITIONS-20261207 (PO UAT-DYN-02 / AUD-04): conditional visibility and requirement of added change-form fields, on the real host and
// owned PostgreSQL. Partial of DirectoryWorkspaceTests (Integration trait of the class); select with --filter-trait "Requirement=UAT3-DYNFIELD-CONDITIONS".
// FICTIONAL content only. AUTHORED; execution DEFERRED locally (Docker belongs to another session), CI runs it.
public sealed partial class DirectoryWorkspaceTests
{
    private static DynamicFieldCondition WhenEquals(string field, string value) => new(DynamicFieldConditions.All, [new(field, DynamicFieldConditions.EqualsOp, [value])]);

    [Fact]
    [Trait("Requirement", "UAT3-DYNFIELD-CONDITIONS")]
    public async Task A_conditional_field_is_required_for_submission_only_while_its_condition_holds()
    {
        var impact = new SyntheticMocImpact(); await using var host = MocHost(impact); using var c = Client(host);
        var (risk, _) = await ApprovedRisk(c, host.Services, Guid.NewGuid(), Guid.NewGuid());
        var set = await PublishDefinition(c, host.Services, TenantDefinitionPolicy.FieldSet, TenantDefinitionPolicy.Moc, new(null, [],
        [
            new("fic_kind", "FICTIONAL kind", TenantDefinitionPolicy.Text, false, null, 1, true, null),
            new("fic_reason", "FICTIONAL reason", TenantDefinitionPolicy.Text, true, null, 2, true, null, VisibleWhen: WhenEquals("fic_kind", "X")),
        ]));
        Assert.Equal("PUBLISHED", set.State);
        Assert.NotNull(set.Content.Fields[1].VisibleWhen);
        HseActor(host.Services, Guid.NewGuid(), [.. RiskPermissions, .. MocPermissions]); await Token(c);
        var draft = await RiskOk<MocDto>(await Send(c, MocPath(), new MocCreateCommand(Guid.NewGuid(), MocNumber(), MocPlan(risk.Id))));
        var values = $"dynamic-field-values/MOC/{draft.Id}?vesselId={SeedVessel.Id}";

        // Controlling field unanswered: UNKNOWN keeps the dependent field visible and required, marked for review (never silently hidden).
        var form = (await c.GetFromJsonAsync<DynamicFieldValuesDto>("/api/v1/" + values, Ct))!;
        var reason = form.Fields.Single(f => f.Key == "fic_reason");
        Assert.Equal((true, true, true), (reason.State.Visible, reason.State.Required, reason.State.Review));
        Assert.Equal(["extra_field:fic_reason"], form.Missing);

        // Condition false: hidden, not required; the record submits without it.
        var other = await RiskOk<DynamicFieldValuesDto>(await Send(c, values, new DynamicFieldValuesCommand(null, new() { ["fic_kind"] = "Y" }), update: true));
        Assert.Empty(other.Missing);
        Assert.False(other.Fields.Single(f => f.Key == "fic_reason").State.Visible);
        // A hidden field takes no new value.
        await AssertCode(await Send(c, values, new DynamicFieldValuesCommand(other.Version, new() { ["fic_reason"] = "typed while hidden" }), update: true), HttpStatusCode.BadRequest, "validation_failed");

        // Condition true: shown and required; submission is refused until it has a value.
        var shown = await RiskOk<DynamicFieldValuesDto>(await Send(c, values, new DynamicFieldValuesCommand(other.Version, new() { ["fic_kind"] = "X" }), update: true));
        Assert.Equal(["extra_field:fic_reason"], shown.Missing);
        var blocked = await c.GetFromJsonAsync<MocDto>("/api/v1/" + MocPath($"/{draft.Id}"), Ct);
        var response = await Send(c, MocPath($"/{draft.Id}/submit"), new MocSubmitCommand(blocked!.Version, blocked.Hash, ConfigWhy));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Contains("extra_field:fic_reason", (await response.Content.ReadFromJsonAsync<RiskFailure>(Ct))!.Missing);

        // Filled, then the controlling value changes: the stale value is kept and flagged, not discarded, and no longer blocks.
        var filled = await RiskOk<DynamicFieldValuesDto>(await Send(c, values, new DynamicFieldValuesCommand(shown.Version, new() { ["fic_reason"] = "FICTIONAL why" }), update: true));
        var hidden = await RiskOk<DynamicFieldValuesDto>(await Send(c, values, new DynamicFieldValuesCommand(filled.Version, new() { ["fic_kind"] = "Y" }), update: true));
        Assert.Equal("FICTIONAL why", hidden.Values["fic_reason"]);
        Assert.True(hidden.Fields.Single(f => f.Key == "fic_reason").State.HiddenValue);
        Assert.Empty(hidden.Missing);
        var ready = await c.GetFromJsonAsync<MocDto>("/api/v1/" + MocPath($"/{draft.Id}"), Ct);
        Assert.Equal("IN_REVIEW", (await RiskOk<MocDto>(await Send(c, MocPath($"/{draft.Id}/submit"), new MocSubmitCommand(ready!.Version, ready.Hash, ConfigWhy)))).State);
    }

    [Fact]
    [Trait("Requirement", "UAT3-DYNFIELD-CONDITIONS")]
    public async Task Conditions_are_validated_versioned_with_the_revision_and_restored_by_republishing_an_earlier_one()
    {
        var impact = new SyntheticMocImpact(); await using var host = MocHost(impact); using var c = Client(host);
        HseActor(host.Services, Guid.NewGuid(), [.. DefinitionPermissions]); await Token(c);
        // Field-path refusals: self reference and a cycle.
        var bad = await Send(c, "tenant-definitions", new TenantDefinitionCommand(Guid.NewGuid(), TenantDefinitionPolicy.FieldSet, TenantDefinitionPolicy.Moc, null, new(null, [],
        [
            new("fic_a", "FICTIONAL a", TenantDefinitionPolicy.Text, false, null, 1, true, null, VisibleWhen: WhenEquals("fic_b", "1")),
            new("fic_b", "FICTIONAL b", TenantDefinitionPolicy.Text, false, null, 2, true, null, VisibleWhen: WhenEquals("fic_a", "1")),
            new("fic_c", "FICTIONAL c", TenantDefinitionPolicy.Text, false, null, 3, true, null, VisibleWhen: WhenEquals("fic_c", "1")),
        ])));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var errors = JsonDocument.Parse(await bad.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("errors");
        Assert.Equal("condition_cycle", errors.GetProperty("fields[0].visibleWhen")[0].GetString());
        Assert.Equal("self_reference", errors.GetProperty("fields[2].visibleWhen.clauses[0].field")[0].GetString());
        // A lookup code that the product list does not hold is refused at once.
        await AssertCode(await Send(c, "tenant-definitions", new TenantDefinitionCommand(Guid.NewGuid(), TenantDefinitionPolicy.FieldSet, TenantDefinitionPolicy.Moc, null, new(null, [],
        [
            new("fic_type", "FICTIONAL type", TenantDefinitionPolicy.Lookup, false, "SYS_MOC_TYPES", 1, true, null),
            new("fic_d", "FICTIONAL d", TenantDefinitionPolicy.Text, false, null, 2, true, null, VisibleWhen: WhenEquals("fic_type", "NOT_A_TYPE")),
        ]))), HttpStatusCode.BadRequest, "validation_failed");

        TenantDefinitionContent first = new(null, [],
        [
            new("fic_type", "FICTIONAL type", TenantDefinitionPolicy.Lookup, false, "SYS_MOC_TYPES", 1, true, null),
            new("fic_d", "FICTIONAL d", TenantDefinitionPolicy.Text, true, null, 2, true, null, VisibleWhen: WhenEquals("fic_type", MocPolicy.Types[0])),
        ]);
        var one = await PublishDefinition(c, host.Services, TenantDefinitionPolicy.FieldSet, TenantDefinitionPolicy.Moc, first);
        // Revision 2 drops the condition; the published revision 1 is not changed by it.
        var two = await PublishDefinition(c, host.Services, TenantDefinitionPolicy.FieldSet, TenantDefinitionPolicy.Moc, first with { Fields = [first.Fields[0], first.Fields[1] with { VisibleWhen = null }] });
        var list = (await c.GetFromJsonAsync<TenantDefinitionListDto>("/api/v1/tenant-definitions?kind=FIELD_SET", Ct))!;
        var old = list.Items.Single(r => r.Id == one.Id);
        Assert.Equal(("SUPERSEDED", true), (old.State, old.Content.Fields[1].VisibleWhen != null));
        Assert.Null(list.Items.Single(r => r.Id == two.Id).Content.Fields[1].VisibleWhen);
        // Rollback (UAT-DYN-04): the earlier revision's content becomes a new draft and is published by four eyes again; its condition is back.
        var three = await PublishDefinition(c, host.Services, TenantDefinitionPolicy.FieldSet, TenantDefinitionPolicy.Moc, old.Content);
        Assert.Equal((3L, "PUBLISHED"), (three.Revision, three.State));
        Assert.Equal(first.Fields[1].VisibleWhen!.Clauses[0].Values, three.Content.Fields[1].VisibleWhen!.Clauses[0].Values);
    }
}
