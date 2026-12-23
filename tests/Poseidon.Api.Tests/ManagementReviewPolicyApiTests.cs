using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// SCREENS-MGMT-REVIEW: menu and route rules that need no database. Synthetic actors only.
[Trait("Requirement", "SCREENS-MGMT-REVIEW")]
public sealed class ManagementReviewPolicyApiTests
{
    private static readonly string[] Screens = ["management-governance", "management-review"];
    private static TrustedActor Actor(bool company, params string[] permissions) =>
        new(Guid.NewGuid(), Guid.NewGuid(), ["directory.read", .. permissions], company, false, [new(Guid.NewGuid(), true)]) { RoleContext = Guid.NewGuid().ToString("D") };
    private static string[] Offered(TrustedActor actor) => [.. WorkspaceEndpoints.Destinations(actor).Select(d => d.Key).Intersect(Screens).Order(StringComparer.Ordinal)];

    [Fact]
    public void Both_screens_open_with_the_governance_read_right_of_the_whole_company_only()
    {
        Assert.Equal(Screens, Offered(Actor(true, ManagementReviewPolicy.ReadPermission)));
        Assert.Empty(Offered(Actor(false, ManagementReviewPolicy.ReadPermission)));
        // Reading the sources of a review, or writing without reading, opens neither screen.
        Assert.Empty(Offered(Actor(true, "assurance.inspection.read", SafetyEventPolicy.ReadPermission, MocPolicy.ReadPermission, ManagementReviewPolicy.WritePermission, ManagementReviewPolicy.AttendancePermission)));
    }

    [Fact]
    public void Both_screens_belong_to_the_company_and_carry_no_vessel()
    {
        var items = WorkspaceLensPolicy.Available(Actor(true, ManagementReviewPolicy.ReadPermission), Guid.NewGuid(), VesselKind.Ship).Where(i => Screens.Contains(i.Key)).ToArray();
        Assert.Equal(Screens, items.Select(i => i.Key).Order(StringComparer.Ordinal)); Assert.All(items, i => Assert.Equal(("/app/" + i.Key, "review"), (i.Href, i.Group)));
        Assert.Null(CommandDashboards.Find("management-review"));
    }

    [Fact]
    public void Writing_and_attendance_are_separate_rights_on_top_of_reading()
    {
        var read = Actor(true, ManagementReviewPolicy.ReadPermission); Assert.False(ManagementReviewEndpoints.CanWrite(read)); Assert.False(ManagementReviewEndpoints.CanReadAttendance(read));
        Assert.True(ManagementReviewEndpoints.CanWrite(Actor(true, ManagementReviewPolicy.ReadPermission, ManagementReviewPolicy.WritePermission)));
        Assert.False(ManagementReviewEndpoints.CanWrite(Actor(true, ManagementReviewPolicy.WritePermission)));
        Assert.False(ManagementReviewEndpoints.CanWrite(Actor(true, ManagementReviewPolicy.ReadPermission, ManagementReviewPolicy.WritePermission) with { RoleContext = null }));
        Assert.False(ManagementReviewEndpoints.CanReadAttendance(Actor(false, ManagementReviewPolicy.ReadPermission, ManagementReviewPolicy.AttendancePermission)));
    }

    // 63.04 §23: an operation that the product must keep closed does not exist, so nothing can open it by accident.
    [Fact]
    public async Task No_route_submits_approves_opens_or_closes_a_review()
    {
        var builder = WebApplication.CreateSlimBuilder(); builder.Services.AddAuthorization();
        builder.Services.AddScoped<PoseidonDbContext>(_ => throw new InvalidOperationException("no database in this test"));
        await using var app = builder.Build(); app.MapManagementReviews();
        var writes = ((IEndpointRouteBuilder)app).DataSources.SelectMany(s => s.Endpoints).Where(e => !e.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Contains("GET"))
            .Select(e => e.Metadata.GetMetadata<IEndpointNameMetadata>()!.EndpointName).Order(StringComparer.Ordinal);
        Assert.Equal(["ManagementReviewCancel", "ManagementReviewCreate", "ManagementReviewDraftSave", "ManagementReviewFactRecord", "ManagementReviewStepRecord"], writes);
    }
}
