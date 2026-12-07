using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// UAT5 four-eyes (PO E2E 07.12.2026, docs/phases/UAT5-FOUR-EYES-UX-20261207.md). Real host, antiforgery and owned PostgreSQL; synthetic
// people and FICTIONAL content only. T13 lives in WorkOrderExecutionApiTests and T18 in the HR foundation/workspace tests.
public sealed partial class DirectoryWorkspaceTests
{
    // T26: 52.02 paragraph:152 nobody widens their own authority. A person named in an approver list never approves that list.
    [Fact]
    [Trait("Requirement", "UAT5-T26")]
    public async Task A_person_named_in_an_approver_list_never_approves_that_list()
    {
        await using var host = Host(); using var c = Client(host); var cast = new RunCast(host, c, Token);
        Guid writer = cast.Add("workflow.read", "workflow.draft"), named = cast.Add([.. RiskPermissions, "workflow.read", "workflow.task.decide", "workflow.approve"]),
            third = cast.Add("workflow.read", "workflow.approve"), op = cast.Add("workflow.read", "workflow.start", "workflow.operate", "hse.risk.read");
        await cast.As(writer);
        var draft = await RiskOk<WorkflowCompanySettingDto>(await Send(c, RunSettingRoute, new WorkflowSettingCreateCommand(Guid.NewGuid(), SeedVessel.CompanyId, "APPROVERS", "RISK_ASSESSMENT")));
        var saved = await RiskOk<WorkflowCompanySettingDto>(await Send(c, $"{RunSettingRoute}/{draft.Id}/draft",
            new WorkflowSettingDraftCommand(draft.Version, null, new("FICTIONAL approvers", [new("DECISION", [named], 480)], 240, 60, 60, op, null)), update: true));
        Assert.Empty(saved.Missing);
        var sent = await RiskOk<WorkflowCompanySettingDto>(await Send(c, $"{RunSettingRoute}/{draft.Id}/submit", new DefinitionSubmitCommand(saved.Version, saved.ContentHash)));
        var approve = new DefinitionDecisionCommand(sent.Version, sent.ContentHash, "APPROVE", "FICTIONAL recorded reason");

        await cast.As(named);
        var seen = (await c.GetFromJsonAsync<WorkflowCompanySettingDto>($"/api/v1/{RunSettingRoute}/{draft.Id}", Ct))!;
        Assert.True(seen.CanDecide); Assert.False(seen.CanApprove);
        await AssertCode(await Send(c, $"{RunSettingRoute}/{draft.Id}/decision", approve), HttpStatusCode.Forbidden, "self_authorization");

        await cast.As(third);
        var other = (await c.GetFromJsonAsync<WorkflowCompanySettingDto>($"/api/v1/{RunSettingRoute}/{draft.Id}", Ct))!;
        Assert.True(other.CanDecide); Assert.True(other.CanApprove);
        var approved = await RiskOk<WorkflowCompanySettingDto>(await Send(c, $"{RunSettingRoute}/{draft.Id}/decision", approve));
        Assert.Equal("APPROVED", approved.State);
    }

    // T26 for a workflow definition: the owner named in the text never approves it.
    [Fact]
    [Trait("Requirement", "UAT5-T26")]
    public async Task The_owner_named_in_a_workflow_text_never_approves_it()
    {
        await using var host = Host(); using var c = Client(host); Guid writer = Guid.NewGuid(), owner = Guid.NewGuid(), third = Guid.NewGuid();
        SafetyMember(host.Services, owner); await WorkflowActor(host, c, writer, WorkflowEverything);
        var draft = await RiskOk<WorkflowDefinitionDto>(await Send(c, WorkflowRoute, NewWorkflow()));
        var saved = await RiskOk<WorkflowDefinitionDto>(await SaveWorkflow(c, draft, draft.Content with { Risk = "HIGH", OwnerId = owner }));
        var sent = await RiskOk<WorkflowDefinitionDto>(await SubmitWorkflow(c, saved));
        // The owner acts through exactly one configured entry: two entries for one actor are not a person (HumanMembership), so the
        // extra entry that kept the owner a current person while the writer worked is removed first and given back for the third person.
        var settings = host.Services.GetRequiredService<FederationSettings>(); settings.Memberships = [.. settings.Memberships.Where(m => m.ActorId != owner)];
        await WorkflowActor(host, c, owner, WorkflowEverything);
        var seen = (await c.GetFromJsonAsync<WorkflowDefinitionDto>($"/api/v1/{WorkflowRoute}/{draft.Id}", Ct))!;
        Assert.True(seen.CanDecide); Assert.False(seen.CanApprove);
        await AssertCode(await DecideWorkflow(c, sent, "APPROVE"), HttpStatusCode.Forbidden, "self_authorization");
        await WorkflowActor(host, c, third, WorkflowEverything); SafetyMember(host.Services, owner);
        Assert.True((await c.GetFromJsonAsync<WorkflowDefinitionDto>($"/api/v1/{WorkflowRoute}/{draft.Id}", Ct))!.CanApprove);
        Assert.Equal("APPROVED", (await RiskOk<WorkflowDefinitionDto>(await DecideWorkflow(c, sent, "APPROVE"))).State);
    }

    // T25: the reviewer who returned the current version neither edits nor resubmits it; the authors do.
    [Fact]
    [Trait("Requirement", "UAT5-T25")]
    public async Task The_reviewer_who_returned_a_definition_cannot_edit_or_resubmit_it()
    {
        await using var host = Host(); using var c = Client(host); Guid writer = Guid.NewGuid(), reviewer = Guid.NewGuid(), owner = Guid.NewGuid();
        SafetyMember(host.Services, owner); await DefinitionActor(host, c, writer, DefinitionEverything);
        var draft = await RiskOk<ConnectorDto>(await Send(c, ConnectorRoute, NewConnector(FileConnector(owner))));
        Assert.Empty(draft.Head.Missing);
        var sent = await RiskOk<ConnectorDto>(await Submit(c, ConnectorRoute, draft.Head));

        await DefinitionActor(host, c, reviewer, DefinitionEverything);
        var returned = await RiskOk<ConnectorDto>(await Decide(c, ConnectorRoute, sent.Head, "RETURN")); Assert.Equal("RETURNED", returned.Head.State);
        var seen = (await c.GetFromJsonAsync<ConnectorDto>($"/api/v1/{ConnectorRoute}/{draft.Head.Id}", Ct))!;
        Assert.False(seen.Head.CanEdit); Assert.False(seen.Head.CanSubmit);
        await AssertCode(await Send(c, $"{ConnectorRoute}/{draft.Head.Id}/draft", new ConnectorDraftCommand(returned.Head.Version, FileConnector(owner) with { Notes = "FICTIONAL reviewer edit" }), update: true),
            HttpStatusCode.Forbidden, "separation_of_duties");
        await AssertCode(await Submit(c, ConnectorRoute, returned.Head), HttpStatusCode.Forbidden, "separation_of_duties");

        await DefinitionActor(host, c, writer, DefinitionEverything);
        var mine = (await c.GetFromJsonAsync<ConnectorDto>($"/api/v1/{ConnectorRoute}/{draft.Head.Id}", Ct))!;
        Assert.True(mine.Head.CanEdit);
        var edited = await RiskOk<ConnectorDto>(await Send(c, $"{ConnectorRoute}/{draft.Head.Id}/draft", new ConnectorDraftCommand(mine.Head.Version, FileConnector(owner) with { Notes = "FICTIONAL correction" }), update: true));
        Assert.Equal("RETURNED", edited.Head.State);
        Assert.Equal("IN_REVIEW", (await RiskOk<ConnectorDto>(await Submit(c, ConnectorRoute, edited.Head))).Head.State);
    }
}
