using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// SCREENS-WORKFLOW: menu, route and catalogue rules that need no database. Synthetic actors only.
[Trait("Requirement", "SCREENS-WORKFLOW")]
public sealed class WorkflowPolicyApiTests
{
    private static TrustedActor Actor(bool company, params string[] permissions) =>
        new(Guid.NewGuid(), Guid.NewGuid(), ["directory.read", .. permissions], company, false, [new(Guid.NewGuid(), true)]) { RoleContext = Guid.NewGuid().ToString("D") };
    private static bool Offered(TrustedActor actor) => WorkspaceEndpoints.Destinations(actor).Any(d => d is { Key: "workflow-engine", Href: "/app/workflow-engine" });
    private static string[] Types(TrustedActor actor) => [.. WorkflowCatalog.Subjects.Where(s => WorkflowEndpoints.CanReadSubject(actor, s)).Select(s => s.Code)];

    [Fact]
    public void The_screen_needs_its_own_right_and_a_definition_needs_the_whole_company()
    {
        Assert.True(Offered(Actor(false, "workflow.read"))); Assert.False(Offered(Actor(true, "workflow.draft", "workflow.approve", "hse.risk.read")));
        var vessel = Actor(false, "workflow.read", "workflow.draft", "workflow.approve"); Assert.False(WorkflowEndpoints.CanReadDefinitions(vessel)); Assert.False(WorkflowEndpoints.CanWrite(vessel)); Assert.False(WorkflowEndpoints.CanApprove(vessel));
        var writer = Actor(true, "workflow.read", "workflow.draft"); Assert.True(WorkflowEndpoints.CanWrite(writer)); Assert.False(WorkflowEndpoints.CanApprove(writer)); Assert.False(WorkflowEndpoints.CanWrite(writer with { RoleContext = null }));
        var approver = Actor(true, "workflow.read", "workflow.approve"); Assert.True(WorkflowEndpoints.CanApprove(approver)); Assert.False(WorkflowEndpoints.CanWrite(approver)); Assert.False(WorkflowEndpoints.CanApprove(Actor(true, "workflow.approve")));
    }

    // The right for this screen opens no record type: each one needs the reading right of its module.
    [Fact]
    public void A_reader_sees_only_the_types_of_modules_that_reader_may_read()
    {
        Assert.Empty(Types(Actor(false, "workflow.read"))); Assert.Equal([WorkflowCatalog.Definition], Types(Actor(true, "workflow.read")));
        Assert.Equal(["RISK_ASSESSMENT"], Types(Actor(false, "workflow.read", "hse.risk.read"))); Assert.Equal(["MANAGEMENT_OF_CHANGE"], Types(Actor(false, "workflow.read", "hse.moc.read")));
        // People records stay company-wide, as on their own screen.
        Assert.Empty(Types(Actor(false, "workflow.read", "hr.leave.read", "hr.contract.read"))); Assert.Equal(["LEAVE_REQUEST", "LEAVE_CANCELLATION", WorkflowCatalog.Definition], Types(Actor(true, "workflow.read", "hr.leave.read")));
        // Every right about safety reports together shows nothing here.
        Assert.Empty(Types(Actor(false, "workflow.read", "hse.safety_event.read", "hse.safety_event.report", "hse.safety_event.triage", "hse.safety_event.review", "hse.safety_event.investigate")));
    }

    [Fact]
    public void Every_step_names_a_permission_the_product_knows()
    {
        Assert.All(WorkflowCatalog.Subjects.SelectMany(s => s.Steps).Select(s => s.Permission).OfType<string>().Concat(["workflow.read", "workflow.draft", "workflow.approve", "workflow.publish", "workflow.start", "workflow.operate", "workflow.task.decide"]), p => Assert.Contains(p, ActorResolver.KnownPermissions));
        // Every decision route of these modules asks for a human membership.
        Assert.DoesNotContain(WorkflowCatalog.Subjects, s => s.Steps.Any(x => !x.HumanOnly));
        Assert.Subset(HrEndpoints.DecisionPermissions.Append("hr.shift.roster.approve").ToHashSet(), WorkflowCatalog.Subjects.Where(s => s.Group == "PEOPLE").SelectMany(s => s.Steps).Select(s => s.Permission!).ToHashSet());
    }

    // No route of the workflow writes a record of a module: the module decision has no operation here, and an automation has none at all.
    [Fact]
    public async Task The_only_writes_are_definitions_settings_and_runs()
    {
        var builder = WebApplication.CreateSlimBuilder(); builder.Services.AddAuthorization();
        builder.Services.AddScoped<PoseidonDbContext>(_ => throw new InvalidOperationException("no database in this test"));
        await using var app = builder.Build(); app.MapWorkflows();
        var writes = ((IEndpointRouteBuilder)app).DataSources.SelectMany(s => s.Endpoints).Where(e => !e.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Contains("GET"))
            .Select(e => e.Metadata.GetMetadata<IEndpointNameMetadata>()!.EndpointName!).Order(StringComparer.Ordinal).ToArray();
        string[] expected = [.. new[] { "Create", "Decide", "DraftSave", "Publish", "Retire", "Revise", "Simulate", "Submit", "Unpublish" }.Select(s => "WorkflowDefinition" + s), .. new[] { "Advance", "Assign", "Cancel", "Start" }.Select(s => "WorkflowInstance" + s),
            .. new[] { "Create", "Decide", "DraftSave", "Retire", "Revise", "Submit" }.Select(s => "WorkflowSetting" + s), "WorkflowTaskReassign", "WorkflowTaskVote"];
        Assert.Equal(expected, writes);
    }
}
