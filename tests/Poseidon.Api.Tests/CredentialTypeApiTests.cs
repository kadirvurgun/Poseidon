using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// STCW-02 (53.01 §9; PO-20261219-02 paragraph 79-99, 144-145): document type catalog. A type is published by a second person; only a
// published type can carry a person's document; candidate STCW content arrives as unverified drafts. Fictional data only.
public sealed partial class DirectoryWorkspaceTests
{
    [Fact]
    [Trait("Requirement", "STCW-02")]
    public async Task Document_type_is_published_by_a_second_person_and_only_a_published_type_carries_a_person_document()
    {
        await using var authorHost = HrHost(extra: PersonCredentialRights);
        await using var approverHost = HrHost(approver: true, extra: [.. PersonCredentialRights, HrEndpoints.CredentialTypePublish]);
        using var author = Client(authorHost); using var approver = Client(approverHost); await Token(author); await Token(approver);

        var type = await HrJson(await HrSend(author, "hr/credential-types", CredentialTypeBody(null, "fictional-coc-a", endorsement: true)));
        var id = type.GetProperty("id").GetGuid();
        Assert.Equal(("FICTIONAL-COC-A", "Draft", "Manual"), (type.GetProperty("code").GetString(), type.GetProperty("state").GetString(), type.GetProperty("provenance").GetString()));
        Assert.False(type.GetProperty("canPublish").GetBoolean());
        Assert.Equal("credential_type_code_duplicate", await HrRefused(author, "credential-types", CredentialTypeBody(null, "FICTIONAL-COC-A"), HttpStatusCode.Conflict));
        Assert.Equal("validation_failed", await HrRefused(author, "credential-types", CredentialTypeBody(null, "bad code"), HttpStatusCode.BadRequest));

        // The code is permanent; the draft can be corrected by its author.
        Assert.Equal("validation_failed", await HrPutRefused(author, $"credential-types/{id}", CredentialTypeBody(type.GetProperty("version").GetUInt32(), "FICTIONAL-COC-B"), HttpStatusCode.BadRequest));
        type = await HrJson(await HrSend(author, $"hr/credential-types/{id}", CredentialTypeBody(type.GetProperty("version").GetUInt32(), "FICTIONAL-COC-A", endorsement: true), put: true));
        Assert.Equal(2, type.GetProperty("revision").GetInt64());

        // A person's document of an unpublished type cannot be submitted.
        var person = (await HrJson(await HrSend(author, "hr/people", new { personType = "Seafarer", displayName = (string?)null, sourceKind = "UserDeclared", sourceRef = (string?)null })))
            .GetProperty("id").GetGuid();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var doc = await HrJson(await HrSend(author, $"hr/people/{person}/credentials", CredentialBody(null, type: "FICTIONAL-COC-A", issue: today.AddYears(-1), expiry: today.AddYears(3))));
        var refused = await HrJson(await HrSend(author, $"hr/person-credentials/{doc.GetProperty("id").GetGuid()}/submit",
            new { expectedVersion = doc.GetProperty("version").GetUInt32(), reason = (string?)null }), (HttpStatusCode)422);
        Assert.Equal(["credential_type_not_published"], refused.GetProperty("errors").GetProperty("typeCode").EnumerateArray().Select(x => x.GetString()));

        // Four eyes: the author cannot publish; a holder without the catalog right cannot either; another person publishes.
        object Publish(JsonElement t, string state = "Active") => new { expectedVersion = t.GetProperty("version").GetUInt32(), targetState = state, reason = "FICTIONAL content checked" };
        Assert.Equal("permission_denied", HrCode(await HrJson(await HrSend(author, $"hr/credential-types/{id}/status", Publish(type)), HttpStatusCode.Forbidden)));
        type = await HrJson(await HrSend(approver, $"hr/credential-types/{id}/status", Publish(type)));
        Assert.Equal("Active", type.GetProperty("state").GetString()); Assert.Equal(JsonValueKind.String, type.GetProperty("approvedAt").ValueKind);
        Assert.Equal("credential_type_not_editable", await HrPutRefused(author, $"credential-types/{id}", CredentialTypeBody(type.GetProperty("version").GetUInt32(), "FICTIONAL-COC-A"),
            HttpStatusCode.Conflict));

        // Published: the type's endorsement rule now applies at submission.
        doc = (await HrGet(author, $"hr/person-credentials/{doc.GetProperty("id").GetGuid()}")).GetProperty("credential");
        refused = await HrJson(await HrSend(author, $"hr/person-credentials/{doc.GetProperty("id").GetGuid()}/submit",
            new { expectedVersion = doc.GetProperty("version").GetUInt32(), reason = (string?)null }), (HttpStatusCode)422);
        Assert.True(refused.GetProperty("errors").TryGetProperty("endorsementNumber", out _));
        Assert.False(refused.GetProperty("errors").TryGetProperty("typeCode", out _));

        // The publisher who also drafted a type is refused (separation of duties), whatever rights it holds.
        var own = await HrJson(await HrSend(approver, "hr/credential-types", CredentialTypeBody(null, "FICTIONAL-COC-C")));
        Assert.Equal("separation_of_duties", HrCode(await HrJson(await HrSend(approver, $"hr/credential-types/{own.GetProperty("id").GetGuid()}/status", Publish(own)), HttpStatusCode.Conflict)));

        // Candidate STCW content: loaded once as unverified drafts, never active on its own.
        var first = await HrJson(await HrSend(author, "hr/credential-types/candidates", new { confirm = true }));
        Assert.Equal(("Draft", "CandidateUnverified"), (first.GetProperty("state").GetString(), first.GetProperty("provenance").GetString()));
        Assert.Equal("credential_type_candidates_loaded", await HrRefused(author, "credential-types/candidates", new { confirm = true }, HttpStatusCode.Conflict));
        var list = await HrGet(author, "hr/credential-types");
        var items = list.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(CredentialTypePolicy.Candidates.Length + 2, items.Length);
        Assert.All(items.Where(x => x.GetProperty("provenance").GetString() == "CandidateUnverified"), x => Assert.Equal("Draft", x.GetProperty("state").GetString()));
        Assert.False(list.GetProperty("canLoadCandidates").GetBoolean());
        Assert.Single((await HrGet(author, "hr/credential-types?state=Active")).GetProperty("items").EnumerateArray());

        // Retirement keeps existing documents and is a decision of the catalog holder.
        type = await HrJson(await HrSend(approver, $"hr/credential-types/{id}/status", Publish(type, "Retired")));
        Assert.Equal("Retired", type.GetProperty("state").GetString());

        await using var db = Db();
        Assert.Equal(["Create", "Update", "Publish", "Retire"], await db.CredentialTypeRevisions.Where(r => r.TypeId == id).OrderBy(r => r.Revision).Select(r => r.Action).ToArrayAsync(Ct));
        Assert.Contains(await db.AuditEvents.Where(e => e.ResourceId == id).Select(e => e.EntityType).ToArrayAsync(Ct), t => t == nameof(CredentialType));
    }

    [Fact]
    [Trait("Requirement", "STCW-02")]
    public async Task Document_type_catalog_needs_the_certificate_right()
    {
        await using var noRight = HrHost(); using var denied = Client(noRight); await Token(denied);
        Assert.Equal(HttpStatusCode.Forbidden, (await denied.GetAsync("/api/v1/hr/credential-types", Ct)).StatusCode);
        Assert.Equal("permission_denied", HrCode(await HrJson(await HrSend(denied, "hr/credential-types", CredentialTypeBody(null, "FICTIONAL-X")), HttpStatusCode.Forbidden)));
    }
}
