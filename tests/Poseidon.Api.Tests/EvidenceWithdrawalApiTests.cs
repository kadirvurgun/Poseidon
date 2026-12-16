using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Api;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// NP-01: the author takes back an evidence draft that was never submitted; the history stays and nothing else is withdrawn. FICTIONAL records only.
public sealed partial class DirectoryWorkspaceTests
{
    [Fact]
    [Trait("Requirement", "NP-01")]
    public async Task Only_the_author_withdraws_an_evidence_draft_with_a_reason_and_its_history_stays()
    {
        await using var host = Host(); using var c = Client(host); await Token(c); var author = Guid.NewGuid(); Be(host.Services, author); await Token(c);
        async Task<ControlEvidenceDto> Draft() { using var r = await Send(c, GraphRoute("evidence"), GraphCommand(content: new(Title: "FICTIONAL draft"))); Assert.Equal(HttpStatusCode.OK, r.StatusCode); return (await r.Content.ReadFromJsonAsync<ControlEvidenceDto>(Ct))!; }
        Task<HttpResponseMessage> Take(Guid id, object command, string? key = null) => Send(c, GraphRoute($"evidence/{id}/withdraw"), command, key);
        async Task<EvidenceWithdrawal> Listed(Guid id) => (await c.GetFromJsonAsync<JsonElement>("/api/v1/" + GraphRoute("evidence"), Ct)).GetProperty("withdrawals").Deserialize<EvidenceWithdrawal[]>(JsonSerializerOptions.Web)!.Single(x => x.Id == id);
        async Task<bool> Counted(Guid id) => (await c.GetFromJsonAsync<DataTrustPageDto>($"/api/v1/data-trust?vesselId={SeedVessel.Id}&limit=100", Ct))!.Items.Any(i => i.SubjectId == id);

        var draft = await Draft(); Assert.True((await Listed(draft.Id)).CanWithdraw); Assert.True(await Counted(draft.Id));
        var command = new EvidenceWithdrawCommand(draft.Version, draft.Revision, "FICTIONAL entered for the wrong vessel");
        await AssertCode(await Take(draft.Id, command with { Reason = " " }), HttpStatusCode.BadRequest, "invalid_request");
        await AssertCode(await Take(draft.Id, new { draft.Version, draft.Revision, command.Reason }), HttpStatusCode.BadRequest, "invalid_request");
        await AssertCode(await Take(draft.Id, command with { ExpectedVersion = draft.Version + 1 }), HttpStatusCode.Conflict, "version_conflict");
        await AssertCode(await Take(Guid.NewGuid(), command), HttpStatusCode.NotFound, "resource_not_found");
        // Somebody else with the same rights, and a reader without the right to write.
        Be(host.Services, Guid.NewGuid()); await Token(c); Assert.False((await Listed(draft.Id)).CanWithdraw); await AssertCode(await Take(draft.Id, command), HttpStatusCode.Forbidden, "evidence_author_required");
        Be(host.Services, author); await Token(c);

        var key = Guid.NewGuid().ToString(); EvidenceWithdrawOutcome done;
        using (var r = await Take(draft.Id, command, key)) { Assert.Equal(HttpStatusCode.OK, r.StatusCode); done = (await r.Content.ReadFromJsonAsync<EvidenceWithdrawOutcome>(Ct))!; Assert.Equal((draft.Id, draft.Revision, command.Reason), (done.Id, done.Revision, done.Reason)); }
        // The same request again gives the same answer; another one finds the record closed, also for a new revision and as a link.
        using (var r = await Take(draft.Id, command, key)) Assert.Equal(done, await r.Content.ReadFromJsonAsync<EvidenceWithdrawOutcome>(Ct));
        await AssertCode(await Take(draft.Id, command with { ExpectedVersion = done.Version }), HttpStatusCode.Conflict, "evidence_withdrawn");
        await AssertCode(await Send(c, GraphRoute($"evidence/{draft.Id}"), GraphCommand(done.Version, new(Title: "FICTIONAL after the withdrawal")), update: true), HttpStatusCode.Conflict, "evidence_withdrawn");
        await AssertCode(await Send(c, GraphRoute("evidence"), GraphCommand(content: new(Title: "FICTIONAL successor")) with { Links = [new("Evidence", draft.Id, draft.Revision, done.Version)] }), HttpStatusCode.Conflict, "linked_version_conflict");
        var row = await Listed(draft.Id); Assert.Equal((done.WithdrawnAt, command.Reason, false), (row.WithdrawnAt, row.Reason, row.CanWithdraw)); Assert.False(await Counted(draft.Id));
        Assert.Equal(1, (await c.GetFromJsonAsync<JsonElement>("/api/v1/" + GraphRoute($"evidence/{draft.Id}/versions"), Ct)).GetProperty("items").GetArrayLength());
        await using (var db = Db())
        {
            var head = await db.ControlEvidenceHeads.AsNoTracking().SingleAsync(x => x.Id == draft.Id, Ct); Assert.Equal((author, command.Reason), (head.WithdrawnBy, head.WithdrawalReason)); Assert.Equal("DRAFT", (await db.ControlEvidenceRevisions.AsNoTracking().SingleAsync(x => x.Id == draft.Id, Ct)).Lifecycle);
            // Who and that it was withdrawn is in the audit, the reason is not.
            Assert.DoesNotContain(command.Reason, string.Join("", await db.Database.SqlQuery<string>($"SELECT a::text AS \"Value\" FROM audit.\"AuditEvents\" a").ToArrayAsync(Ct)), StringComparison.Ordinal);
            var tracked = await db.ControlEvidenceHeads.SingleAsync(x => x.Id == draft.Id, Ct); tracked.WithdrawnAt = null; tracked.WithdrawnBy = null; tracked.WithdrawalReason = null; await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
        }
        // An example draft that no person wrote has no author, so nobody takes it back: it has to be completed.
        Guid seeded; uint version; long revision; await using (var db = Db()) (seeded, version, revision) = await db.ControlEvidenceHeads.Where(x => x.VesselId == SeedVessel.Id && x.Kind == "Evidence" && db.ControlEvidenceRevisions.Any(r => r.Id == x.Id && r.ReasonCode == "SYNTHETIC_INCOMPLETE_DRAFT")).Select(x => new ValueTuple<Guid, uint, long>(x.Id, x.Version, x.Revision)).FirstAsync(Ct);
        await AssertCode(await Take(seeded, new EvidenceWithdrawCommand(version, revision, command.Reason)), HttpStatusCode.Forbidden, "evidence_author_required");
        // Once a revision was submitted the record is no draft any more, also when a later correction is.
        var sent = await Draft(); await using (var db = Db()) await db.Database.ExecuteSqlAsync($"INSERT INTO core.\"ControlEvidenceRevisions\" SELECT (r).* FROM (SELECT jsonb_populate_record(x, jsonb_build_object('Revision', 2, 'Lifecycle', 'SUBMITTED', 'ReasonCode', 'SUBMIT')) AS r FROM core.\"ControlEvidenceRevisions\" x WHERE x.\"Id\"={sent.Id}) s", Ct);
        await AssertCode(await Take(sent.Id, new EvidenceWithdrawCommand(sent.Version, sent.Revision, command.Reason)), HttpStatusCode.Conflict, "evidence_not_a_draft");
    }
}
