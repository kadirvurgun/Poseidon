using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Poseidon.Api.Tests;

// HR-PARTIAL-SCREENS-20261207: position catalog, training plan, qualification review and HR dashboard on the actual host and owned
// PostgreSQL. Synthetic people only; Docker-dependent, run at the bundle gate.
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] HrTalent = ["hr.position.read", "hr.position.write", "training.read", "training.plan", "training.record", "training.verify",
        "hr.qualification.read", "hr.qualification.write", "hr.qualification.decide", "hr.dashboard.read"];
    private async Task<HttpClient> HrTalentClient(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> host) { var client = Client(host); await Token(client); return client; }

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "HR-PARTIAL-SCREENS-20261207")]
    public async Task Hr_position_catalog_keeps_a_unique_code_versioned_edits_and_a_reasoned_retirement()
    {
        await using var host = HrHost(extra: HrTalent); using var client = await HrTalentClient(host);
        var code = "FIC-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var create = new { expectedVersion = (uint?)null, code, title = "FICTIONAL second officer", department = "Deck", rankLevel = "Officer",
            requiredCertificates = new[] { "FIC-CERT-1" }, requiredCompetences = new[] { "FIC-COMP-1" }, reason = (string?)null };
        var row = await HrJson(await HrSend(client, "hr/position-definitions", create));
        var id = row.GetProperty("id").GetGuid();
        Assert.Equal("Active", row.GetProperty("state").GetString());
        Assert.Equal(1, row.GetProperty("revision").GetInt32());
        Assert.Equal("hr_position_code_duplicate", await HrRefused(client, "position-definitions", create, HttpStatusCode.Conflict));
        // An edit needs a reason and the current version; the code never changes.
        var edit = new { expectedVersion = HrVersion(row), code = (string?)null, title = "FICTIONAL second officer (rev)", department = "Deck", rankLevel = "Officer",
            requiredCertificates = new[] { "FIC-CERT-1", "FIC-CERT-2" }, requiredCompetences = Array.Empty<string>(), reason = (string?)null };
        Assert.Equal("validation_failed", HrCode(await HrJson(await HrSend(client, $"hr/position-definitions/{id}", edit, put: true), HttpStatusCode.BadRequest)));
        var edited = await HrJson(await HrSend(client, $"hr/position-definitions/{id}", edit with { reason = "FICTIONAL second certificate added" }, put: true));
        Assert.Equal(2, edited.GetProperty("revision").GetInt32());
        Assert.Equal("version_conflict", await HrRefused(client, $"position-definitions/{id}/status",
            new { expectedVersion = HrVersion(row), action = "Retire", reason = "FICTIONAL" }, HttpStatusCode.Conflict));
        var retired = await HrJson(await HrSend(client, $"hr/position-definitions/{id}/status", new { expectedVersion = HrVersion(edited), action = "Retire", reason = "FICTIONAL no longer used" }));
        Assert.Equal("Retired", retired.GetProperty("state").GetString());
        var revisions = await HrGet(client, $"hr/position-definitions/{id}/revisions");
        Assert.Equal(["Create", "Edit", "Retire"], revisions.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("change").GetString()!).Order().ToArray());
        // A retired catalog entry cannot be linked to a vessel position.
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Poseidon.Persistence.PoseidonDbContext>();
            Assert.Equal(3, await db.HrPositionDefinitionRevisions.IgnoreQueryFilters().CountAsync(x => x.DefinitionId == id, Ct));
        }
        var catalog = await HrGet(client, "hr/position-definitions?state=Retired");
        Assert.Contains(catalog.GetProperty("items").EnumerateArray(), x => x.GetProperty("id").GetGuid() == id);
        await using var reader = HrHost(extra: ["hr.position.read"]); using var readOnly = await HrTalentClient(reader);
        Assert.Equal("permission_denied", await HrRefused(readOnly, "position-definitions", create with { code = code + "X" }, HttpStatusCode.Forbidden));
    }

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "HR-PARTIAL-SCREENS-20261207")]
    public async Task Hr_training_item_completion_is_verified_by_a_second_person_and_never_says_fit_for_duty()
    {
        await using var authorHost = HrHost(extra: HrTalent); await using var approverHost = HrHost(approver: true, extra: HrTalent);
        using var author = await HrTalentClient(authorHost); using var approver = await HrTalentClient(approverHost);
        var person = await HrJson(await HrSend(author, "hr/people", new { personType = "Shore", displayName = (string?)null, sourceKind = "UserDeclared", sourceRef = (string?)null }));
        var personId = person.GetProperty("id").GetGuid();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var item = await HrJson(await HrSend(author, "hr/training-plan", new { personId, vesselId = (Guid?)null, requirementId = (Guid?)null, requirementCode = "FIC-BST",
            title = "FICTIONAL basic safety refresher", dueDate = today.AddDays(-1), plannedDate = (DateOnly?)null, provider = (string?)null }));
        var id = item.GetProperty("id").GetGuid();
        Assert.Equal("Planned", item.GetProperty("state").GetString());
        Assert.Equal("Overdue", item.GetProperty("timeliness").GetString());
        Assert.Equal("NotDecidedHere", item.GetProperty("fitnessForDuty").GetString());
        Assert.Equal("training_schedule_incomplete", await HrRefused(author, $"training-plan/{id}/status",
            new { expectedVersion = HrVersion(item), action = "Schedule", completedOn = (DateOnly?)null, reason = (string?)null }, HttpStatusCode.Conflict));
        var completed = await HrJson(await HrSend(author, $"hr/training-plan/{id}/completion",
            new { expectedVersion = HrVersion(item), action = "Complete", completedOn = today, reason = (string?)null }));
        Assert.Equal("Completed", completed.GetProperty("state").GetString());
        Assert.Equal("NotVerified", completed.GetProperty("verificationState").GetString());
        var verify = new { expectedVersion = HrVersion(completed), action = "Verify", completedOn = (DateOnly?)null, reason = (string?)null };
        Assert.Equal("separation_of_duties", await HrRefused(author, $"training-plan/{id}/verification", verify, HttpStatusCode.Forbidden));
        var verified = await HrJson(await HrSend(approver, $"hr/training-plan/{id}/verification", verify));
        Assert.Equal("Verified", verified.GetProperty("verificationState").GetString());
        Assert.Equal("NotDecidedHere", verified.GetProperty("fitnessForDuty").GetString());
        Assert.Equal("invalid_transition", await HrRefused(approver, $"training-plan/{id}/status",
            new { expectedVersion = HrVersion(verified), action = "Cancel", completedOn = (DateOnly?)null, reason = "FICTIONAL" }, HttpStatusCode.Conflict));
        var listed = await HrGet(author, $"hr/training-plan?personId={personId}");
        var history = listed.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == id).GetProperty("history");
        Assert.Equal(["Complete", "Create", "Verify"], history.EnumerateArray().Select(x => x.GetProperty("action").GetString()!).Order().ToArray());
        Assert.Equal("NotRequested", listed.GetProperty("gapState").GetString());
    }

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "HR-PARTIAL-SCREENS-20261207")]
    public async Task Hr_qualification_review_is_decided_by_a_named_human_other_than_the_opener_with_evidence_for_acceptance()
    {
        await using var authorHost = HrHost(extra: HrTalent); await using var approverHost = HrHost(approver: true, extra: HrTalent);
        await using var serviceHost = HrHost(approver: true, extra: HrTalent, kind: "Service");
        using var author = await HrTalentClient(authorHost); using var approver = await HrTalentClient(approverHost); using var service = await HrTalentClient(serviceHost);
        var person = await HrJson(await HrSend(author, "hr/people", new { personType = "Shore", displayName = (string?)null, sourceKind = "UserDeclared", sourceRef = (string?)null }));
        var review = await HrJson(await HrSend(author, "hr/qualification-reviews", new { personId = person.GetProperty("id").GetGuid(), vesselId = (Guid?)null,
            positionDefinitionId = (Guid?)null, subject = "FICTIONAL second officer suitability" }));
        var id = review.GetProperty("id").GetGuid();
        Assert.Equal("Open", review.GetProperty("state").GetString());
        Assert.Equal("HumanDecisionOnly", review.GetProperty("authority").GetString());
        object Decision(JsonElement row, string decision, string[]? evidence) => new { expectedVersion = HrVersion(row), decision, reason = "FICTIONAL reviewer note", evidenceRefs = evidence };
        Assert.Equal("separation_of_duties", await HrRefused(author, $"qualification-reviews/{id}/decision", Decision(review, "Accepted", ["FIC-DOC-1"]), HttpStatusCode.Forbidden));
        await HrRefused(service, $"qualification-reviews/{id}/decision", Decision(review, "Accepted", ["FIC-DOC-1"]), HttpStatusCode.Forbidden);
        Assert.Equal("validation_failed", await HrRefused(approver, $"qualification-reviews/{id}/decision", Decision(review, "Accepted", null), HttpStatusCode.BadRequest));
        var info = await HrJson(await HrSend(approver, $"hr/qualification-reviews/{id}/decision", Decision(review, "NeedsInfo", null)));
        Assert.Equal("NeedsInfo", info.GetProperty("state").GetString());
        var accepted = await HrJson(await HrSend(approver, $"hr/qualification-reviews/{id}/decision", Decision(info, "Accepted", ["FIC-DOC-1"])));
        Assert.Equal("Accepted", accepted.GetProperty("state").GetString());
        Assert.Equal(2, accepted.GetProperty("decisions").GetArrayLength());
        Assert.Equal("invalid_transition", await HrRefused(approver, $"qualification-reviews/{id}/decision", Decision(accepted, "Rejected", null), HttpStatusCode.Conflict));
    }

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "HR-PARTIAL-SCREENS-20261207")]
    public async Task Hr_dashboard_shows_counts_only_for_granted_sources_and_never_turns_a_missing_grant_into_zero()
    {
        await using var fullHost = HrHost(extra: [.. HrTalent, "hr.contract.read", "hr.leave.read", "crew.read", "crew.certificate.read"]);
        using var full = await HrTalentClient(fullHost);
        var dashboard = await HrGet(full, "hr/dashboard");
        Assert.All(dashboard.GetProperty("metrics").EnumerateArray(), x => Assert.Equal("Value", x.GetProperty("state").GetString()));
        Assert.Equal("Value", dashboard.GetProperty("companyHeadcountState").GetString());
        await using var narrowHost = HrHost(extra: ["hr.dashboard.read"], drop: ["hr.employment.read"]);
        using var narrow = await HrTalentClient(narrowHost);
        var limited = await HrGet(narrow, "hr/dashboard");
        Assert.All(limited.GetProperty("metrics").EnumerateArray(), x => {
            Assert.Equal("NotPermitted", x.GetProperty("state").GetString());
            Assert.Equal(JsonValueKind.Null, x.GetProperty("value").ValueKind);
        });
        Assert.Equal("NotPermitted", limited.GetProperty("companyHeadcountState").GetString());
        Assert.Equal("NotPermitted", limited.GetProperty("vesselHeadcountState").GetString());
        await HrGet(narrow, "hr/dashboard?x=1", HttpStatusCode.BadRequest);
        await using var noneHost = HrHost(); using var none = await HrTalentClient(noneHost);
        await HrGet(none, "hr/dashboard", HttpStatusCode.Forbidden);
    }
}
