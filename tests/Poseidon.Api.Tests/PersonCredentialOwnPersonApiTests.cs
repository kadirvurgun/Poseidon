using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// SEC-HARDEN-20261225 (06-HR-FIN-05): a personnel document is verified by another PERSON. A verifier whose account was ever linked to the document's
// own person (approved link, ended ones too) does not verify it although a colleague declared it, and a second sign-in account of the declarer does not
// verify it either. The scanned copy goes through the real quarantine and scanner flow. Fictional people, numbers and bytes only. AUTHORED / NOT RUN locally.
public sealed partial class DirectoryWorkspaceTests
{
    private async Task SecLinkAccount(Guid account, Guid person, Guid employment, Guid company)
    {
        await using var db = Db(); var now = DateTimeOffset.UtcNow;
        db.HrPersonAccounts.Add(new() { TenantId = seed.Tenants[0].Id, Id = Guid.NewGuid(), EmploymentId = employment, PersonId = person, LegalEntityId = company, AccountId = account, State = "Ended",
            Authors = ["synthetic-test"], CreatedBy = "synthetic-test", CreatedAt = now.AddDays(-2), ApprovedBy = "synthetic-approver", ApprovedAt = now.AddDays(-2), EndedBy = "synthetic-approver", EndedAt = now.AddDays(-1) });
        await db.SaveChangesAsync(Ct);
    }

    [Fact]
    [Trait("Requirement", "SEC-HARDEN-20261225")]
    public async Task Person_document_is_never_verified_by_its_own_person_or_by_a_second_account_of_its_declarer()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-files-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        // Two documents are uploaded and scanned: the peer answers every scan connection.
        using var clean = new ScanPeer("stream: OK\0", repeat: true);
        await using var authorHost = HrWithFiles(HrHost(extra: PersonCredentialRights), root, clean.Port);
        await using var approverHost = HrWithFiles(HrHost(approver: true, extra: [.. PersonCredentialRights, HrEndpoints.CredentialTypePublish]), root, clean.Port);
        await using var thirdHost = HrWithFiles(HrHost(second: true, extra: PersonCredentialRights), root, clean.Port);
        using var author = Client(authorHost); using var approver = Client(approverHost); using var third = Client(thirdHost); await Token(author); await Token(approver); await Token(third);
        var (company, employment, person) = await HrActiveEmployment(author, approver);
        var code = "FICTIONAL-SEC-" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant(); await PublishedCredentialType(author, approver, code);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // A colleague (author) declares, submits and uploads the scanned copy of one document of the person.
        async Task<(Guid Id, JsonElement Row)> Declared(string number)
        {
            var row = await HrJson(await HrSend(author, $"hr/people/{person}/credentials", CredentialBody(null, type: code, number: number, issue: today.AddYears(-1), expiry: today.AddYears(3))));
            var id = row.GetProperty("id").GetGuid();
            row = await HrJson(await HrSend(author, $"hr/person-credentials/{id}/submit", new { expectedVersion = row.GetProperty("version").GetUInt32(), reason = (string?)null }));
            Assert.Equal("Submitted", row.GetProperty("state").GetString());
            var stage = await HrJson(await HrSend(author, $"hr/person-credentials/{id}/files", new { mime = "image/png", length = Png.Length, checksum = Convert.ToHexString(SHA256.HashData(Png)) }));
            var file = await HrJson(await HrPutFile(author, $"person-credentials/{id}/files/{stage.GetProperty("id").GetGuid()}/bytes", Png));
            Assert.Equal(("CleanTransport", true), (file.GetProperty("state").GetString(), file.GetProperty("current").GetBoolean()));
            return (id, (await HrGet(author, $"hr/person-credentials/{id}")).GetProperty("credential"));
        }
        object Decide(JsonElement r) => new { expectedVersion = r.GetProperty("version").GetUInt32(), credentialRevision = r.GetProperty("revision").GetInt64(),
            decision = "Verified", reasonCode = (string?)null, rationale = "FICTIONAL check against the original", evidenceFileId = r.GetProperty("evidenceFileId").GetGuid() };

        // 1. The verifier's account was once linked to the document's own person: no verify offer, and the decision is refused; nothing is recorded.
        var (own, ownRow) = await Declared("FICTIONAL-SEC-1");
        await SecLinkAccount(HrApprover, person, employment, company);
        var detail = await HrGet(approver, $"hr/person-credentials/{own}");
        Assert.False(detail.GetProperty("credential").GetProperty("canVerify").GetBoolean());
        Assert.Contains("SEPARATION_OF_DUTIES_DECLARER_CANNOT_VERIFY", detail.GetProperty("verifyBlockers").EnumerateArray().Select(b => b.GetString()));
        Assert.All((await HrGet(approver, $"hr/people/{person}/credentials")).GetProperty("items").EnumerateArray(), i => Assert.False(i.GetProperty("canVerify").GetBoolean()));
        Assert.Equal("separation_of_duties", HrCode(await HrJson(await HrSend(approver, $"hr/person-credentials/{own}/verifications", Decide(ownRow)), HttpStatusCode.Forbidden)));
        await using (var db = Db())
        {
            Assert.Equal(0, await db.PersonCredentialVerifications.CountAsync(v => v.CredentialId == own, Ct));
            Assert.Equal("Submitted", (await db.PersonCredentials.AsNoTracking().SingleAsync(x => x.Id == own, Ct)).State);
        }
        // Another person, independent of the declarer and of the document's person, verifies it.
        Assert.True((await HrGet(third, $"hr/person-credentials/{own}")).GetProperty("credential").GetProperty("canVerify").GetBoolean());
        Assert.Equal("Verified", (await HrJson(await HrSend(third, $"hr/person-credentials/{own}/verifications", Decide(ownRow)))).GetProperty("state").GetString());

        // 2. The declarer (author) and the third account are the same human: both accounts carry an approved link to one other synthetic person.
        var (twin, twinRow) = await Declared("FICTIONAL-SEC-2");
        // A link names an employment of its own person (composite foreign key), so the shared person gets one.
        Guid shared = Guid.NewGuid(), sharedJob = Guid.NewGuid(); await using (var db = Db())
        {
            db.Persons.Add(new() { TenantId = seed.Tenants[0].Id, Id = shared, Provenance = "SyntheticUnverified" }); await db.SaveChangesAsync(Ct);
            db.Employments.Add(new() { TenantId = seed.Tenants[0].Id, Id = sharedJob, PersonId = shared, LegalEntityId = company, EmployeeNo = "SEC-" + Guid.NewGuid().ToString("N")[..8], EmploymentType = "Employee",
                StartAt = DateTimeOffset.UtcNow.AddMonths(-3), CreatedBy = "synthetic-test", CreatedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync(Ct);
        }
        await SecLinkAccount(actorId, shared, sharedJob, company); await SecLinkAccount(HrEditor, shared, sharedJob, company);
        Assert.False((await HrGet(third, $"hr/person-credentials/{twin}")).GetProperty("credential").GetProperty("canVerify").GetBoolean());
        Assert.Equal("separation_of_duties", HrCode(await HrJson(await HrSend(third, $"hr/person-credentials/{twin}/verifications", Decide(twinRow)), HttpStatusCode.Forbidden)));
        await using (var db = Db()) Assert.Equal(0, await db.PersonCredentialVerifications.CountAsync(v => v.CredentialId == twin, Ct));
        Directory.Delete(root, true);
    }
}
