using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// UAT4-FIELDS-SEVERITY-XLSX-20261207. Partial of DirectoryWorkspaceTests (Integration trait of the class); real host and owned PostgreSQL.
// A: an added change-form field conditioned on the change record's own type. B: the tenant's safety-event severity policy, published by
// four eyes, drives the blocker source; without it nothing is derived. FICTIONAL content only; no real company policy.
// AUTHORED; execution DEFERRED locally (Docker belongs to another session), CI runs it.
public sealed partial class DirectoryWorkspaceTests
{
    [Fact]
    [Trait("Requirement", "UAT4-FIELDS-ATTR")]
    public async Task A_field_conditioned_on_the_change_type_follows_the_stored_record()
    {
        var impact = new SyntheticMocImpact(); await using var host = MocHost(impact); using var c = Client(host);
        HseActor(host.Services, Guid.NewGuid(), [.. DefinitionPermissions]); await Token(c);
        // An attribute the MOC host does not register is refused at draft time.
        var bad = await Send(c, "tenant-definitions", new TenantDefinitionCommand(Guid.NewGuid(), TenantDefinitionPolicy.FieldSet, TenantDefinitionPolicy.Moc, null, new(null, [],
            [new("fic_v", "FICTIONAL v", TenantDefinitionPolicy.Text, false, null, 1, true, null, VisibleWhen: new(DynamicFieldConditions.All, [new("record.vesselType", DynamicFieldConditions.Filled, null)]))])));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal("unknown_attribute", JsonDocument.Parse(await bad.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("errors").GetProperty("fields[0].visibleWhen.clauses[0].field")[0].GetString());
        var list = (await c.GetFromJsonAsync<TenantDefinitionListDto>("/api/v1/tenant-definitions?kind=FIELD_SET", Ct))!;
        Assert.Contains(list.RecordAttributes[TenantDefinitionPolicy.Moc], a => a.Key == "type" && a.ListCode == "SYS_MOC_TYPES");

        var (risk, _) = await ApprovedRisk(c, host.Services, Guid.NewGuid(), Guid.NewGuid());
        var software = new DynamicFieldCondition(DynamicFieldConditions.All, [new("record.type", DynamicFieldConditions.EqualsOp, ["SOFTWARE"])]);
        await PublishDefinition(c, host.Services, TenantDefinitionPolicy.FieldSet, TenantDefinitionPolicy.Moc, new(null, [],
            [new("fic_version", "FICTIONAL target version", TenantDefinitionPolicy.Text, false, null, 1, true, null, VisibleWhen: software, RequiredWhen: software)]));
        HseActor(host.Services, Guid.NewGuid(), [.. RiskPermissions, .. MocPermissions]); await Token(c);
        var plan = MocPlan(risk.Id);
        var draft = await RiskOk<MocDto>(await Send(c, MocPath(), new MocCreateCommand(Guid.NewGuid(), MocNumber(), plan)));
        var values = $"/api/v1/dynamic-field-values/MOC/{draft.Id}?vesselId={SeedVessel.Id}";

        // EQUIPMENT change: the field is hidden and not required; the server reports the record attributes it used.
        var equipment = (await c.GetFromJsonAsync<DynamicFieldValuesDto>(values, Ct))!;
        Assert.Equal("EQUIPMENT", equipment.Attributes["type"].Value);
        Assert.False(equipment.Fields.Single(f => f.Key == "fic_version").State.Visible);
        Assert.Empty(equipment.Missing);

        // Type unanswered (POL-DEFAULT-01): UNKNOWN keeps the field visible and required, marked for review.
        var open = await RiskOk<MocDto>(await Send(c, MocPath($"/{draft.Id}/draft"), new MocUpdateCommand(draft.Version, plan with { Type = null }), update: true));
        var unknown = (await c.GetFromJsonAsync<DynamicFieldValuesDto>(values, Ct))!.Fields.Single(f => f.Key == "fic_version").State;
        Assert.Equal((true, true, true), (unknown.Visible, unknown.Required, unknown.Review));

        // SOFTWARE change: shown and required; the submission gate lists it until it has a value.
        var changed = await RiskOk<MocDto>(await Send(c, MocPath($"/{draft.Id}/draft"), new MocUpdateCommand(open.Version, plan with { Type = "SOFTWARE" }), update: true));
        var form = (await c.GetFromJsonAsync<DynamicFieldValuesDto>(values, Ct))!;
        Assert.Equal((true, true, false), (form.Fields[0].State.Visible, form.Fields[0].State.Required, form.Fields[0].State.Review));
        Assert.Equal(["extra_field:fic_version"], form.Missing);
        var blocked = await Send(c, MocPath($"/{draft.Id}/submit"), new MocSubmitCommand(changed.Version, changed.Hash, ConfigWhy));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, blocked.StatusCode);
        Assert.Contains("extra_field:fic_version", (await blocked.Content.ReadFromJsonAsync<RiskFailure>(Ct))!.Missing);
        await RiskOk<DynamicFieldValuesDto>(await Send(c, $"dynamic-field-values/MOC/{draft.Id}?vesselId={SeedVessel.Id}", new DynamicFieldValuesCommand(null, new() { ["fic_version"] = "FICTIONAL 2.1" }), update: true));
        var ready = await c.GetFromJsonAsync<MocDto>("/api/v1/" + MocPath($"/{draft.Id}"), Ct);
        Assert.Equal("IN_REVIEW", (await RiskOk<MocDto>(await Send(c, MocPath($"/{draft.Id}/submit"), new MocSubmitCommand(ready!.Version, ready.Hash, ConfigWhy)))).State);
    }

    [Fact]
    [Trait("Requirement", "UAT4-SEVERITY-POLICY")]
    public async Task The_published_severity_policy_decides_the_blocker_source_and_its_absence_stays_unknown()
    {
        await using var host = Host(); using var c = Client(host);
        Guid reporter = Guid.NewGuid(), lead = Guid.NewGuid();
        async Task<SafetyEventDto> Triaged(string severity)
        {
            SafetyActor(host.Services, reporter, SafetyPermissions); await Token(c);
            var created = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath(), new SafetyEventCreateCommand(Guid.NewGuid(), SafetyEventPolicy.Named, NearMiss(DateTimeOffset.UtcNow.AddHours(-2)))));
            var submitted = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{created.Id}/submit"), new SafetyEventSubmitCommand(created.Version, created.Hash)));
            SafetyActor(host.Services, lead, SafetyPermissions); await Token(c);
            var triaged = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{created.Id}/triage"),
                new SafetyEventTriageCommand(submitted.Version, "TRIAGE", severity, "NO", "FICTIONAL triage for the severity policy test")));
            // NP-01: an assessment below what the reporter claimed counts only after a second person, who is not the reporter, confirmed it.
            if ((await Changes(c, ReadinessEasingPolicy.SafetyEvent, SeedVessel.Id, created.Id)).Waiting)
            {
                Assert.True((await Blockers()).Items.Single(b => b.EventId == created.Id).Waiting); await AssertCode(await ConfirmChange(c, ReadinessEasingPolicy.SafetyEvent, SeedVessel.Id, created.Id), HttpStatusCode.Forbidden, "separation_of_duties");
                SafetyActor(host.Services, Guid.NewGuid(), SafetyPermissions); await Token(c); await ConfirmedChange(c, ReadinessEasingPolicy.SafetyEvent, SeedVessel.Id, created.Id);
            }
            return triaged;
        }
        async Task<SafetyEventBlockerSnapshot> Blockers()
        {
            SafetyActor(host.Services, lead, SafetyPermissions); await Token(c);
            return (await c.GetFromJsonAsync<SafetyEventPageDto>("/api/v1/" + SafetyPath(), Ct))!.Blockers!;
        }

        // No published policy: a LOW event is not silently harmless; it is a review item and the coverage says the policy is missing.
        var low = await Triaged("LOW");
        Assert.Equal("UNCONFIGURED", low.SeverityPolicy);
        var before = await Blockers();
        Assert.Contains(SafetyEventSeverityPolicyCoverage, before.Coverage);
        Assert.Contains(before.Items, b => b.EventId == low.Id && b.Reason == SafetyEventSeverityPolicy.UnconfiguredReason && !b.Blocking);

        // An incomplete policy cannot be published (four eyes, POL-DEFAULT-01).
        HseActor(host.Services, Guid.NewGuid(), [.. DefinitionPermissions]); await Token(c);
        var partial = await RiskOk<TenantDefinitionDto>(await Send(c, "tenant-definitions", new TenantDefinitionCommand(Guid.NewGuid(), TenantDefinitionPolicy.SeverityPolicy,
            SafetyEventSeverityPolicy.Code, null, new("FICTIONAL policy", [], [], [new("HIGH", SafetyEventSeverityPolicy.Blocking)]))));
        Assert.Contains("severity:LOW", partial.Missing);
        // A weaker outcome for a higher severity is refused.
        await AssertCode(await Send(c, "tenant-definitions", new TenantDefinitionCommand(partial.Id, TenantDefinitionPolicy.SeverityPolicy, SafetyEventSeverityPolicy.Code, partial.Version,
            new("FICTIONAL policy", [], [], [new("HIGH", SafetyEventSeverityPolicy.NotBlocking), new("MEDIUM", SafetyEventSeverityPolicy.Blocking)]))), HttpStatusCode.BadRequest, "validation_failed");
        HseActor(host.Services, Guid.NewGuid(), [.. DefinitionPermissions]); await Token(c);
        Assert.Equal("WITHDRAWN", (await RiskOk<TenantDefinitionDto>(await Send(c, $"tenant-definitions/{partial.Id}/decision", new TenantDefinitionDecisionCommand(partial.Version, partial.Hash, "WITHDRAW", ConfigWhy, null)))).State);

        var policy = await PublishDefinition(c, host.Services, TenantDefinitionPolicy.SeverityPolicy, SafetyEventSeverityPolicy.Code, new("FICTIONAL policy", [], [],
            [new("LOW", SafetyEventSeverityPolicy.NotBlocking), new("MEDIUM", SafetyEventSeverityPolicy.Review), new("HIGH", SafetyEventSeverityPolicy.Blocking), new("CRITICAL", SafetyEventSeverityPolicy.Blocking)]));
        Assert.Equal("PUBLISHED", policy.State);

        var medium = await Triaged("MEDIUM");
        Assert.Equal("CONFIGURED", medium.SeverityPolicy);
        var after = await Blockers();
        Assert.DoesNotContain(SafetyEventSeverityPolicyCoverage, after.Coverage);
        Assert.DoesNotContain(after.Items, b => b.EventId == low.Id);
        Assert.Contains(after.Items, b => b.EventId == medium.Id && b.Reason == SafetyEventSeverityPolicy.ReviewReason && !b.Blocking);
        var high = await Triaged("HIGH");
        var blocking = await Blockers();
        Assert.Equal("BLOCKERS_PRESENT", blocking.State);
        Assert.Contains(blocking.Items, b => b.EventId == high.Id && b.Reason == SafetyEventSeverityPolicy.BlockingReason && b.Blocking);
    }

    private const string SafetyEventSeverityPolicyCoverage = "SeverityPolicyUnconfigured";
}
