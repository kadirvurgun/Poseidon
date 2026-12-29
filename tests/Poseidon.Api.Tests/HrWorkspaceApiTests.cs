using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// SCREENS-HR / 52.01 Rev6 HR01, HR04, HR05 (paragraph:952-993): list/detail reads and the missing creates of the HR screens.
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] HrOrganization = ["hr.organization.read", "hr.organization.write", "hr.organization.approve"];
    private static readonly string[] HrIdentity = ["crew.identity.read", "crew.identity.write", "crew.profile.identity.read", "crew.profile.identity.write"];

    private async Task<Guid> HrActiveCompany(HttpClient author)
    {
        var created = await HrJson(await Send(author, "companies", new { code = "HR-ORG-" + Guid.NewGuid().ToString("N")[..8], name = "FICTIONAL Organization Co" }));
        var id = created.GetProperty("id").GetGuid();
        var updated = await HrJson(await HrSend(author, $"hr/legal-entities/{id}", HrEntityUpdate(created.GetProperty("version").GetUInt32()), put: true));
        await HrJson(await HrSend(author, $"hr/legal-entities/{id}/status", new { expectedVersion = updated.GetProperty("version").GetUInt32(), targetState = "Active", reason = "Synthetic activation" }));
        return id;
    }

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_people_list_shows_names_only_with_identity_authority_and_omits_unauthorized_sections()
    {
        await using var fullHost = HrHost(extra: HrIdentity); await using var plainHost = HrHost(approver: true, drop: ["hr.employment.read", "hr.assignment.read"]);
        using var full = Client(fullHost); using var plain = Client(plainHost); await Token(full); await Token(plain);
        var marker = "FICTIONAL-" + Guid.NewGuid().ToString("N")[..10];
        var created = await HrJson(await HrSend(full, "hr/people", new { personType = "Shore", displayName = marker + " Person", sourceKind = "UserDeclared", sourceRef = (string?)null }));
        var id = created.GetProperty("id").GetGuid();
        Assert.Equal("Draft", created.GetProperty("masterState").GetString());
        Assert.Equal(1, created.GetProperty("revision").GetInt64());

        var found = await HrGet(full, $"hr/people?q={marker}");
        var row = Assert.Single(found.GetProperty("items").EnumerateArray());
        Assert.Equal(marker + " Person", row.GetProperty("displayName").GetString());
        Assert.Equal("Visible", row.GetProperty("nameState").GetString());
        Assert.Empty(row.GetProperty("employments").EnumerateArray());

        // Without the crew identity authority the same person is listed, but the name is neither shown nor searchable.
        Assert.Empty((await HrGet(plain, $"hr/people?q={marker}")).GetProperty("items").EnumerateArray());
        var detail = await HrGet(plain, $"hr/people/{id}");
        Assert.Equal("Restricted", detail.GetProperty("nameState").GetString());
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("displayName").ValueKind);
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("crewRecords").ValueKind);
        var list = await HrGet(plain, "hr/people?personType=Shore");
        Assert.DoesNotContain(marker, list.GetRawText());
        Assert.False(list.GetProperty("searchAvailable").GetBoolean());
        Assert.All(list.GetProperty("items").EnumerateArray(), x => {
            Assert.Equal(JsonValueKind.Null, x.GetProperty("employments").ValueKind);
            Assert.Equal(JsonValueKind.Null, x.GetProperty("currentPlans").ValueKind);
        });
        // A company filter would disclose the employment relation.
        Assert.Equal("permission_denied", HrCode(await HrGet(plain, $"hr/people?legalEntityId={SeedVessel.CompanyId}", HttpStatusCode.Forbidden)));
        Assert.Equal("field_policy_denied", HrCode(await HrJson(await HrSend(plain, "hr/people",
            new { personType = "Shore", displayName = "FICTIONAL Denied", sourceKind = "UserDeclared", sourceRef = (string?)null }), HttpStatusCode.Forbidden)));
        foreach (var bad in new[] { "q=", "personType=Captain", "masterState=Active", "offset=-1", "offset=1001", "legalEntityId=x", "name=x" })
            Assert.Equal("invalid_query", HrCode(await HrGet(full, "hr/people?" + bad, HttpStatusCode.BadRequest)));

        // The same master row is used, stored protected; the audit carries no name.
        await using var db = Db();
        var person = await db.Persons.SingleAsync(x => x.Id == id, Ct);
        Assert.Null(person.FullName); Assert.Equal("ProtectedV1", person.IdentityStorageState); Assert.DoesNotContain(marker, person.ProtectedFullName!);
        Assert.Single(await db.CrewIdentityRevisions.Where(x => x.PersonId == id).ToArrayAsync(Ct));
        Assert.Single(await db.PersonFieldRevisions.Where(x => x.PersonId == id).ToArrayAsync(Ct));
        var audits = await db.AuditEvents.Where(x => x.ActorId == actorId.ToString()).ToArrayAsync(Ct);
        Assert.DoesNotContain(audits, x => JsonSerializer.Serialize(x).Contains(marker, StringComparison.Ordinal));
    }

    // UAT-QA-058 review: a name change is a master revision with its reason, source and actor but no value; a verified person returns to Draft.
    [Fact]
    [Trait("Requirement", "UAT-QA-058")]
    public async Task Hr_person_name_change_keeps_its_reason_without_the_name_and_returns_a_verified_person_to_draft()
    {
        await using var authorHost = HrHost(extra: HrIdentity); await using var approverHost = HrHost(approver: true);
        using var author = Client(authorHost); using var approver = Client(approverHost); await Token(author); await Token(approver);
        var marker = "FICTIONAL-" + Guid.NewGuid().ToString("N")[..10];
        var person = await HrJson(await HrSend(author, "hr/people", new { personType = "Shore", displayName = marker + " First", sourceKind = "UserDeclared", sourceRef = (string?)null }));
        var id = person.GetProperty("id").GetGuid();
        person = await HrJson(await HrSend(approver, $"hr/people/{id}/verify", new { expectedVersion = person.GetProperty("version").GetUInt32(), reason = "FICTIONAL verification" }));
        Assert.Equal("Verified", (await HrGet(author, $"hr/people/{id}")).GetProperty("masterState").GetString());

        // A correction of a recorded name needs a reason.
        var rename = new { expectedVersion = person.GetProperty("version").GetUInt32(), personType = "Shore", sourceKind = "Document", sourceRef = "FICTIONAL-crew-file",
            reason = (string?)null, displayName = marker + " Second" };
        Assert.Equal("correction_reason_required", (await HrJson(await HrSend(author, $"hr/people/{id}", rename, put: true), HttpStatusCode.BadRequest))
            .GetProperty("errors").GetProperty("reason")[0].GetString());
        await HrJson(await HrSend(author, $"hr/people/{id}", rename with { reason = "FICTIONAL spelling correction" }, put: true));

        var detail = await HrGet(author, $"hr/people/{id}");
        Assert.Equal((marker + " Second", "Draft"), (detail.GetProperty("displayName").GetString(), detail.GetProperty("masterState").GetString()));
        var revisions = (await HrGet(author, $"hr/people/{id}/field-revisions")).GetProperty("items").EnumerateArray().ToArray();
        var name = Assert.Single(revisions, r => r.GetProperty("field").GetString() == "DisplayName");
        Assert.Equal((JsonValueKind.Null, "FICTIONAL spelling correction", "Document", "FICTIONAL-crew-file", actorId.ToString()),
            (name.GetProperty("value").ValueKind, name.GetProperty("reason").GetString(), name.GetProperty("sourceKind").GetString(), name.GetProperty("sourceRef").GetString(), name.GetProperty("actorId").GetString()));
        Assert.Contains(revisions, r => r.GetProperty("field").GetString() == "MasterState" && r.GetProperty("value").GetString() == "Draft"
            && r.GetProperty("revision").GetInt64() == name.GetProperty("revision").GetInt64());
        Assert.DoesNotContain(marker, string.Join(" ", revisions.Select(r => r.GetRawText())));
        await using var db = Db();
        Assert.Equal(2, await db.CrewIdentityRevisions.CountAsync(x => x.PersonId == id, Ct));
        // The same name again is no change: no new revision.
        detail = await HrGet(author, $"hr/people/{id}");
        await HrJson(await HrSend(author, $"hr/people/{id}", rename with { expectedVersion = detail.GetProperty("version").GetUInt32(), reason = "FICTIONAL again" }, put: true));
        Assert.Single((await HrGet(author, $"hr/people/{id}/field-revisions")).GetProperty("items").EnumerateArray(), r => r.GetProperty("field").GetString() == "DisplayName");
    }

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_person_create_replays_one_key_and_allows_an_unnamed_unknown_draft()
    {
        await using var host = HrHost(); using var client = Client(host); await Token(client);
        var body = new { personType = "Unknown", displayName = (string?)null, sourceKind = "UserDeclared", sourceRef = (string?)null };
        var key = Guid.NewGuid().ToString();
        var first = await HrJson(await HrSend(client, "hr/people", body, key));
        using var replay = await HrSend(client, "hr/people", body, key);
        Assert.Equal("true", Assert.Single(replay.Headers.GetValues("Idempotency-Replayed")));
        Assert.Equal(first.GetProperty("id").GetGuid(), (await HrJson(replay)).GetProperty("id").GetGuid());
        Assert.Equal(0, first.GetProperty("revision").GetInt64());
        Assert.Equal("validation_failed", HrCode(await HrJson(await HrSend(client, "hr/people", new { personType = "Captain", displayName = " ", sourceKind = "Synthetic", sourceRef = "" }), HttpStatusCode.BadRequest)));
    }

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_department_needs_independent_approval_active_parent_and_never_reuses_a_code()
    {
        await using var authorHost = HrHost(extra: HrOrganization); await using var approverHost = HrHost(approver: true, extra: HrOrganization);
        await using var writerHost = HrHost(approver: true, extra: ["hr.organization.read", "hr.organization.write"]);
        using var author = Client(authorHost); using var approver = Client(approverHost); using var writer = Client(writerHost);
        await Token(author); await Token(approver); await Token(writer);
        var company = await HrActiveCompany(author); var other = await HrActiveCompany(author);
        var from = HrNow().AddDays(-30);
        Task<HttpResponseMessage> Create(string code, Guid? parent = null, DateTimeOffset? start = null, Guid? entity = null) =>
            HrSend(author, "hr/departments", new { legalEntityId = entity ?? company, code, name = "FICTIONAL " + code, parentId = parent, effectiveFrom = start ?? from });
        Task<HttpResponseMessage> Status(HttpClient client, JsonElement row, string target, DateTimeOffset? endAt = null) =>
            HrSend(client, $"hr/departments/{row.GetProperty("id").GetGuid()}/status", new { expectedVersion = row.GetProperty("version").GetUInt32(), targetState = target, reason = "Synthetic decision", endAt });

        var root = await HrJson(await Create("ops"));
        Assert.Equal("OPS", root.GetProperty("code").GetString()); Assert.Equal("Draft", root.GetProperty("state").GetString());
        var rootId = root.GetProperty("id").GetGuid();
        Assert.Equal("hr_department_code_duplicate", HrCode(await HrJson(await Create("OPS"), HttpStatusCode.Conflict)));
        Assert.Equal("resource_not_found", HrCode(await HrJson(await Create("FOREIGN", rootId, entity: other), HttpStatusCode.NotFound)));
        var child = await HrJson(await Create("OPS-NIGHT", rootId));
        var childId = child.GetProperty("id").GetGuid();

        // A descendant can never become the parent.
        Assert.Equal("hr_department_cycle", HrCode(await HrJson(await HrSend(author, $"hr/departments/{rootId}",
            new { expectedVersion = root.GetProperty("version").GetUInt32(), name = "FICTIONAL ops", parentId = childId, effectiveFrom = from }, put: true), HttpStatusCode.Conflict)));

        // UAT5 T18: the author sees no approve action; a writer without the approval right neither; the independent approver does.
        Assert.False(root.GetProperty("canApprove").GetBoolean());
        Assert.False((await HrGet(writer, $"hr/departments/{rootId}")).GetProperty("canApprove").GetBoolean());
        Assert.True((await HrGet(approver, $"hr/departments/{rootId}")).GetProperty("canApprove").GetBoolean());
        Assert.Equal("separation_of_duties", HrCode(await HrJson(await Status(author, root, "Active"), HttpStatusCode.Forbidden)));
        Assert.Equal("permission_denied", HrCode(await HrJson(await Status(writer, root, "Active"), HttpStatusCode.Forbidden)));
        Assert.Equal("hr_department_parent_inactive", HrCode(await HrJson(await Status(approver, child, "Active"), HttpStatusCode.Conflict)));
        root = await HrJson(await Status(approver, root, "Active"));
        Assert.Equal("Active", root.GetProperty("state").GetString());
        // An active structure is not edited in place.
        Assert.Equal("hr_change_set_required", HrCode(await HrJson(await HrSend(author, $"hr/departments/{rootId}",
            new { expectedVersion = root.GetProperty("version").GetUInt32(), name = "Renamed", parentId = (Guid?)null, effectiveFrom = from }, put: true), HttpStatusCode.Conflict)));
        Assert.Equal("hr_department_has_children", HrCode(await HrJson(await Status(approver, root, "Retired"), HttpStatusCode.Conflict)));
        child = await HrJson(await Status(author, child, "Cancelled"));
        root = await HrJson(await Status(approver, root, "Retired"));
        Assert.NotEqual(JsonValueKind.Null, root.GetProperty("effectiveTo").ValueKind);
        Assert.Equal("hr_department_code_duplicate", HrCode(await HrJson(await Create("OPS-NIGHT"), HttpStatusCode.Conflict)));
        var detail = await HrGet(author, $"hr/departments/{rootId}");
        Assert.Equal(["Draft>Active", "Active>Retired"], detail.GetProperty("stateChanges").EnumerateArray()
            .OrderBy(x => x.GetProperty("recordedAt").GetDateTimeOffset()).Select(x => $"{x.GetProperty("fromState").GetString()}>{x.GetProperty("toState").GetString()}"));

        var future = await HrJson(await Create("LATER", start: HrNow().AddDays(10)));
        // S1 critical-write coverage (HrUpdateDepartment): a draft is edited once per version and stays a draft.
        var edit = new { expectedVersion = future.GetProperty("version").GetUInt32(), name = " FICTIONAL later, renamed ", parentId = (Guid?)null, effectiveFrom = HrNow().AddDays(20) };
        var before = future;
        future = await HrJson(await HrSend(author, $"hr/departments/{before.GetProperty("id").GetGuid()}", edit, put: true));
        Assert.Equal("FICTIONAL later, renamed", future.GetProperty("name").GetString()); Assert.Equal("Draft", future.GetProperty("state").GetString());
        Assert.Equal("LATER", future.GetProperty("code").GetString());
        Assert.True(future.GetProperty("effectiveFrom").GetDateTimeOffset() > before.GetProperty("effectiveFrom").GetDateTimeOffset());
        Assert.NotEqual(before.GetProperty("version").GetUInt32(), future.GetProperty("version").GetUInt32());
        Assert.Equal("version_conflict", HrCode(await HrJson(await HrSend(author, $"hr/departments/{before.GetProperty("id").GetGuid()}", edit, put: true), HttpStatusCode.Conflict)));
        Assert.Equal("hr_effective_in_future", HrCode(await HrJson(await Status(approver, future, "Active"), HttpStatusCode.Conflict)));
        Assert.Equal(3, (await HrGet(author, $"hr/departments?legalEntityId={company}")).GetProperty("items").GetArrayLength());
        Assert.Equal("invalid_query", HrCode(await HrGet(author, "hr/departments", HttpStatusCode.BadRequest)));
    }

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_workspace_and_menu_follow_the_server_permissions()
    {
        await using var hrHost = HrHost(extra: HrOrganization); await using var noneHost = HrHost(hr: false);
        await using var assignmentHost = HrHost(hr: false, extra: ["hr.assignment.read"]);
        using var hr = Client(hrHost); using var none = Client(noneHost); using var assignment = Client(assignmentHost);
        var full = await HrGet(hr, "hr/workspace");
        Assert.True(full.GetProperty("capabilities").GetProperty("organizationApprove").GetBoolean());
        Assert.False(full.GetProperty("capabilities").GetProperty("identityWrite").GetBoolean());
        Assert.All(full.GetProperty("vessels").EnumerateArray(), v => Assert.Contains(seed.Vessels, x => x.Id == v.GetProperty("id").GetGuid() && x.TenantId == SeedVessel.TenantId));
        Assert.Equal("permission_denied", HrCode(await HrGet(none, "hr/workspace", HttpStatusCode.Forbidden)));
        Assert.Equal("permission_denied", HrCode(await HrGet(assignment, "hr/people", HttpStatusCode.Forbidden)));
        Assert.Equal("permission_denied", HrCode(await HrGet(assignment, $"hr/departments?legalEntityId={SeedVessel.CompanyId}", HttpStatusCode.Forbidden)));
        async Task<string[]> Keys(HttpClient client)
        {
            using var response = await client.GetAsync("/api/v1/workspace", Ct);
            return (await HrJson(response)).GetProperty("destinations").EnumerateArray().Select(x => x.GetProperty("key").GetString()!).ToArray();
        }
        var keys = await Keys(hr); Assert.Contains("people-workspace", keys); Assert.Contains("crew-assignments", keys);
        keys = await Keys(assignment); Assert.DoesNotContain("people-workspace", keys); Assert.Contains("crew-assignments", keys);
        keys = await Keys(none); Assert.DoesNotContain("people-workspace", keys); Assert.DoesNotContain("crew-assignments", keys);
    }
}
