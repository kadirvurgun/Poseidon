using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// STCW-01 (53.01 §11-13, §26; PO-20261219-01 #1/#4/#5/#10; PO-20261219-02 "Kabul kriterleri"). A personnel document belongs to the person, is
// entered once and read by every assignment. Fictional data only; verification is a separate human decision on a scanned copy.
public sealed partial class DirectoryWorkspaceTests
{
    private static string[] PersonCredentialRights => ["crew.certificate.read", "crew.certificate.write", "crew.credential.verify", "crew.documents.read", "crew.documents.write"];
    private static object CredentialBody(uint? version, string? type = "FICTIONAL-STCW-II-1", string? number = "FICTIONAL-NO-1", string? issuer = "FICTIONAL Authority",
        DateOnly? issue = null, string? expiryKind = "Dated", DateOnly? expiry = null) =>
        new { expectedVersion = version, typeCode = type, number, numberAbsentReason = (string?)null, issuer, issuingCountryCode = "TR", issueDate = issue, expiryKind,
            expiryDate = expiry, noExpiryReason = (string?)null, limitations = (string?)null, vesselTypeScope = (string?)null, stcwReference = "II/1",
            endorsementNumber = (string?)null, endorsementExpiry = (DateOnly?)null, notes = (string?)null };

    private async Task<string> HrPutRefused(HttpClient client, string path, object body, HttpStatusCode status) =>
        HrCode(await HrJson(await HrSend(client, "hr/" + path, body, put: true), status));
    // A catalog type drafted by one person and published by another (STCW-02 four eyes).
    private async Task<JsonElement> PublishedCredentialType(HttpClient author, HttpClient approver, string code, bool noExpiry = false, bool endorsement = false)
    {
        var type = await HrJson(await HrSend(author, "hr/credential-types", CredentialTypeBody(null, code, noExpiry, endorsement)));
        return await HrJson(await HrSend(approver, $"hr/credential-types/{type.GetProperty("id").GetGuid()}/status",
            new { expectedVersion = type.GetProperty("version").GetUInt32(), targetState = "Active", reason = "FICTIONAL content checked" }));
    }
    private static object CredentialTypeBody(uint? version, string code, bool noExpiry = false, bool endorsement = false) =>
        new { expectedVersion = version, code, name = "FICTIONAL " + code, group = "Coc", stcwReference = "II/1", defaultValidityMonths = noExpiry ? (int?)null : 60,
            noExpiryAllowed = noExpiry, endorsementRequired = endorsement, noticeDays = new[] { 90, 30, 0 }, substitutes = (string[]?)null, notes = (string?)null };

    [Fact]
    [Trait("Requirement", "STCW-01")]
    public async Task Person_document_is_drafted_submitted_and_verified_once_by_another_human_on_its_scanned_copy()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-files-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        using var clean = new ScanPeer("stream: OK\0");
        await using var authorHost = HrWithFiles(HrHost(extra: PersonCredentialRights), root, clean.Port);
        await using var approverHost = HrWithFiles(HrHost(approver: true, extra: [.. PersonCredentialRights, HrEndpoints.CredentialTypePublish]), root, clean.Port);
        using var author = Client(authorHost); using var approver = Client(approverHost); await Token(author); await Token(approver);
        var person = (await HrJson(await HrSend(author, "hr/people", new { personType = "Seafarer", displayName = (string?)null, sourceKind = "UserDeclared", sourceRef = (string?)null })))
            .GetProperty("id").GetGuid();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        // STCW-02: the document is entered against a published catalog type.
        await PublishedCredentialType(author, approver, "FICTIONAL-STCW-II-1");

        // An incomplete draft is kept (POL-DEFAULT-01) and refused at submission with every missing field named.
        var row = await HrJson(await HrSend(author, $"hr/people/{person}/credentials", CredentialBody(null, number: null, issuer: null, expiryKind: null)));
        var id = row.GetProperty("id").GetGuid(); Assert.Equal("Draft", row.GetProperty("state").GetString());
        Assert.Equal("REVIEW_REQUIRED", row.GetProperty("alertState").GetString()); Assert.False(row.GetProperty("canSubmit").GetBoolean());
        var problem = await HrJson(await HrSend(author, $"hr/person-credentials/{id}/submit", new { expectedVersion = row.GetProperty("version").GetUInt32(), reason = (string?)null }),
            (HttpStatusCode)422);
        Assert.Equal("credential_incomplete", HrCode(problem));
        foreach (var field in new[] { "number", "issuer", "issueDate", "expiryKind" }) Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _), field);

        // A future issue date and an expiry before the issue date are refused, not only noted.
        row = await HrJson(await HrSend(author, $"hr/person-credentials/{id}", CredentialBody(row.GetProperty("version").GetUInt32(), issue: today.AddDays(3), expiry: today.AddYears(4)), put: true));
        Assert.Equal("credential_incomplete", HrCode(await HrJson(await HrSend(author, $"hr/person-credentials/{id}/submit",
            new { expectedVersion = row.GetProperty("version").GetUInt32(), reason = (string?)null }), (HttpStatusCode)422)));
        Assert.Equal("validation_failed", await HrPutRefused(author, $"person-credentials/{id}", CredentialBody(row.GetProperty("version").GetUInt32(), expiryKind: "Ready"), HttpStatusCode.BadRequest));
        row = await HrJson(await HrSend(author, $"hr/person-credentials/{id}", CredentialBody(row.GetProperty("version").GetUInt32(), issue: today.AddYears(-1), expiry: today.AddDays(20)), put: true));
        row = await HrJson(await HrSend(author, $"hr/person-credentials/{id}/submit", new { expectedVersion = row.GetProperty("version").GetUInt32(), reason = (string?)null }));
        Assert.Equal("Submitted", row.GetProperty("state").GetString());
        // Time state first: 20 days left is critical, and it stays visibly unverified.
        Assert.Equal(("DUE_SOON", "CRITICAL", 30), (row.GetProperty("alertState").GetString(), row.GetProperty("badge").GetString(), row.GetProperty("tier").GetInt32()));
        Assert.Contains("CREDENTIAL_UNVERIFIED", row.GetProperty("reasons").EnumerateArray().Select(r => r.GetString()));
        Assert.Equal("credential_not_editable", await HrPutRefused(author, $"person-credentials/{id}", CredentialBody(row.GetProperty("version").GetUInt32()), HttpStatusCode.Conflict));

        // No decision without the scanned copy.
        object Decide(JsonElement r, string decision, Guid evidence) => new { expectedVersion = r.GetProperty("version").GetUInt32(), credentialRevision = r.GetProperty("revision").GetInt64(),
            decision, reasonCode = (string?)null, rationale = "FICTIONAL check against the original", evidenceFileId = evidence };
        Assert.Equal("credential_document_required", HrCode(await HrJson(await HrSend(approver, $"hr/person-credentials/{id}/verifications", Decide(row, "Verified", Guid.NewGuid())),
            HttpStatusCode.Forbidden)));
        var stage = await HrJson(await HrSend(author, $"hr/person-credentials/{id}/files", new { mime = "image/png", length = Png.Length, checksum = Convert.ToHexString(SHA256.HashData(Png)) }));
        var file = await HrJson(await HrPutFile(author, $"person-credentials/{id}/files/{stage.GetProperty("id").GetGuid()}/bytes", Png));
        Assert.Equal(("CleanTransport", true), (file.GetProperty("state").GetString(), file.GetProperty("current").GetBoolean()));
        var detail = await HrGet(approver, $"hr/person-credentials/{id}");
        row = detail.GetProperty("credential"); var evidence = row.GetProperty("evidenceFileId").GetGuid();
        Assert.Equal(file.GetProperty("id").GetGuid(), evidence); Assert.Empty(detail.GetProperty("verifyBlockers").EnumerateArray());

        // The declarer never verifies; another human records the decision once.
        Assert.Equal("separation_of_duties", HrCode(await HrJson(await HrSend(author, $"hr/person-credentials/{id}/verifications", Decide(row, "Verified", evidence)), HttpStatusCode.Forbidden)));
        // UAT 23.12 (NP-02 rule): an appointment the verifier does not hold is refused; without any CredentialVerification appointment the decision is
        // recorded with none, and such a verification is never a current one for crew eligibility (PersonCredentialVerifierApiTests).
        Assert.Equal("authority_not_current", HrCode(await HrJson(await HrSend(approver, $"hr/person-credentials/{id}/verifications", new { expectedVersion = row.GetProperty("version").GetUInt32(),
            credentialRevision = row.GetProperty("revision").GetInt64(), decision = "Verified", reasonCode = (string?)null, rationale = "FICTIONAL check against the original", evidenceFileId = evidence,
            authorityId = Guid.NewGuid() }), HttpStatusCode.Forbidden)));
        row = await HrJson(await HrSend(approver, $"hr/person-credentials/{id}/verifications", Decide(row, "Verified", evidence)));
        await using (var vdb = Db()) Assert.Null(await vdb.PersonCredentialVerifications.AsNoTracking().Where(v => v.CredentialId == id).Select(v => v.AuthorityId).SingleAsync(Ct));
        Assert.Equal("Verified", row.GetProperty("state").GetString()); Assert.DoesNotContain("CREDENTIAL_UNVERIFIED", row.GetProperty("reasons").EnumerateArray().Select(r => r.GetString()));

        // The person's list is the single register, read by every assignment.
        var list = await HrGet(author, $"hr/people/{person}/credentials");
        var listed = Assert.Single(list.GetProperty("items").EnumerateArray()); Assert.Equal(id, listed.GetProperty("id").GetGuid());
        Assert.Equal(1, list.GetProperty("summary").GetProperty("critical").GetInt32());

        // A newly issued document is a new record; only one renewal is open at a time and the old one stays until the new one is verified.
        var renewal = await HrJson(await HrSend(author, $"hr/person-credentials/{id}/renew", new { expectedVersion = row.GetProperty("version").GetUInt32(), reason = (string?)null }));
        Assert.Equal(("Draft", id), (renewal.GetProperty("state").GetString(), renewal.GetProperty("supersedesCredentialId").GetGuid()));
        Assert.Equal(JsonValueKind.Null, renewal.GetProperty("number").ValueKind);
        row = (await HrGet(author, $"hr/person-credentials/{id}")).GetProperty("credential");
        Assert.Equal("Verified", row.GetProperty("state").GetString());
        Assert.Equal("credential_renewal_open", await HrRefused(author, $"person-credentials/{id}/renew", new { expectedVersion = row.GetProperty("version").GetUInt32(), reason = (string?)null },
            HttpStatusCode.Conflict));
        // An unneeded renewal draft is withdrawn with a reason; the verified record stays and can be renewed again.
        var renewalId = renewal.GetProperty("id").GetGuid();
        Assert.Equal("validation_failed", await HrRefused(author, $"person-credentials/{renewalId}/cancel",
            new { expectedVersion = renewal.GetProperty("version").GetUInt32(), reason = (string?)null }, HttpStatusCode.BadRequest));
        var cancelled = await HrJson(await HrSend(author, $"hr/person-credentials/{renewalId}/cancel",
            new { expectedVersion = renewal.GetProperty("version").GetUInt32(), reason = "Renewal opened by mistake" }));
        Assert.Equal("Cancelled", cancelled.GetProperty("state").GetString());
        Assert.Equal("invalid_transition", await HrRefused(author, $"person-credentials/{id}/cancel",
            new { expectedVersion = row.GetProperty("version").GetUInt32(), reason = "Not a draft" }, HttpStatusCode.Conflict));
        Assert.Equal("Draft", (await HrJson(await HrSend(author, $"hr/person-credentials/{id}/renew",
            new { expectedVersion = row.GetProperty("version").GetUInt32(), reason = (string?)null }))).GetProperty("state").GetString());

        await using var db = Db();
        Assert.Equal(1, await db.PersonCredentialVerifications.CountAsync(v => v.CredentialId == id, Ct));
        Assert.Contains(await db.AuditEvents.Where(e => e.ResourceId == id).Select(e => e.EntityType).ToArrayAsync(Ct), t => t == nameof(PersonCredential));
        Assert.DoesNotContain("FICTIONAL-NO-1", JsonSerializer.Serialize(await db.AuditEvents.Where(e => e.ResourceId == id).Select(e => e.ChangeSummary).ToArrayAsync(Ct)));
        Directory.Delete(root, true);
    }

    [Fact]
    [Trait("Requirement", "STCW-01")]
    public async Task Person_documents_need_the_certificate_right_and_stay_inside_the_tenant()
    {
        await using var noRight = HrHost(); using var denied = Client(noRight); await Token(denied);
        var person = (await HrJson(await HrSend(denied, "hr/people", new { personType = "Seafarer", displayName = (string?)null, sourceKind = "UserDeclared", sourceRef = (string?)null })))
            .GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Forbidden, (await denied.GetAsync($"/api/v1/hr/people/{person}/credentials", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await HrSend(denied, $"hr/people/{person}/credentials", CredentialBody(null))).StatusCode);
        await using var host = HrHost(extra: PersonCredentialRights); using var client = Client(host); await Token(client);
        Guid foreignPerson; await using (var foreign = Db(seed.Tenants[1].Id)) foreignPerson = await foreign.Persons.Select(p => p.Id).FirstAsync(Ct);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/hr/people/{foreignPerson}/credentials", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await HrSend(client, $"hr/people/{foreignPerson}/credentials", CredentialBody(null))).StatusCode);
    }

    [Fact]
    [Trait("Requirement", "STCW-01")]
    public async Task A_vessel_card_declaration_is_written_through_to_one_person_draft_and_never_verifies_it()
    {
        await using var host = Host(crewRead: true, crewWrite: true, crewIdentity: true, certificateRead: true, certificateWrite: true); using var client = Client(host);
        CrewCompliancePermissions(host.Services); await Token(client);
        var id = Guid.NewGuid(); var path = $"vessels/{SeedVessel.Id}/crew/{SeedVessel.Id}/certificates";
        Assert.Equal(HttpStatusCode.OK, (await Send(client, path, new CredentialSaveCommand(id, null,
            new(new("FICTIONAL-GOC", "FICTIONAL-GOC-1", "FICTIONAL issuer", new(2025, 1, 1), new(2030, 1, 1)))))).StatusCode);
        await using (var db = Db())
        {
            var moved = await db.PersonCredentials.AsNoTracking().SingleAsync(x => x.LegacyCredentialId == id, Ct);
            Assert.Equal((PersonCredentialStates.Draft, "FICTIONAL-GOC", (DateOnly?)new DateOnly(2030, 1, 1)), (moved.State, moved.TypeCode, moved.ExpiryDate));
            Assert.Equal(moved.Id, (await db.Credentials.AsNoTracking().SingleAsync(x => x.Id == id, Ct)).PersonCredentialId);
            var version = (await db.Credentials.AsNoTracking().SingleAsync(x => x.Id == id, Ct)).Version;
            // A later save of the same declaration follows into the untouched person draft; it is never a second person record.
            Assert.Equal(HttpStatusCode.OK, (await Send(client, path, new CredentialSaveCommand(id, version,
                new(new("FICTIONAL-GOC", "FICTIONAL-GOC-1", "FICTIONAL issuer", new(2025, 1, 1), new(2031, 1, 1)))))).StatusCode);
        }
        await using var after = Db();
        var synced = await after.PersonCredentials.AsNoTracking().SingleAsync(x => x.LegacyCredentialId == id, Ct);
        Assert.Equal(((DateOnly?)new DateOnly(2031, 1, 1), PersonCredentialStates.Draft, 2L), (synced.ExpiryDate, synced.State, synced.Revision));
        Assert.Equal(0, await after.PersonCredentialVerifications.CountAsync(v => v.CredentialId == synced.Id, Ct));
    }
}
