using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// OFF-04 / RAD-001-AC7: the offline controlled-document copy lists ONLY the revision in force (never a draft,
// a released-but-unpublished revision or a superseded one), under the same tenant/vessel scope as the online
// list. Real host, antiforgery, secure-file transport with the clamd protocol peer and owned PostgreSQL;
// FICTIONAL content only. AUTHORED; execution DEFERRED to CI (no Docker in this package).
public sealed partial class DirectoryWorkspaceTests
{
    private string OfflineSnapshotPath(Guid vessel) => $"/api/v1/vessels/{vessel}/controlled-documents/offline-snapshot";

    private async Task<ControlledDocumentOfflineSnapshotDto> OfflineSnapshot(HttpClient client, Guid vessel)
    {
        using var response = await client.GetAsync(OfflineSnapshotPath(vessel), Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"Expected 200, actual {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        return (await response.Content.ReadFromJsonAsync<ControlledDocumentOfflineSnapshotDto>(Ct))!;
    }

    private async Task<Guid> OfflineStage(HttpClient client, byte[] bytes)
    {
        var staged = await StagePng(client, checksum: Convert.ToHexString(SHA256.HashData(bytes)));
        using var uploaded = await PutPng(client, staged.Id, bytes);
        Assert.Equal(HttpStatusCode.OK, uploaded.StatusCode);
        return staged.Id;
    }

    [Fact]
    [Trait("Requirement", "RAD-001-AC7")]
    public async Task Offline_snapshot_lists_only_the_revision_in_force_within_tenant_and_vessel_scope()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-cd-offline-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            using var peer = new ScanPeer("stream: OK\0"); await using var host = FileHost(root, peer.Port); using var client = Client(host); await Token(client);
            var author = Guid.NewGuid(); var publisher = Guid.NewGuid();
            CdActor(host.Services, author);
            byte[] first = Png, second = [.. Png, 0x00];
            var file1 = await OfflineStage(client, first); var file2 = await OfflineStage(client, second); var file3 = await OfflineStage(client, [.. Png, 0x01]);

            // Procedure A: revision 1 published; revision 2 registered + released but NOT published (pending approval).
            var a = await CdCreate(client);
            var aReg1 = await CdOk(await CdSend(client, $"{CdPath}/{a.Id}/revisions", new { fileId = file1 }, a.Version));
            var aRel1 = await CdOk(await CdSend(client, $"{CdPath}/{a.Id}/revisions/1/release", new { }, aReg1.Version));
            // Manual B: registered + released, never published (a draft).
            var b = await CdCreate(client);
            var bReg = await CdOk(await CdSend(client, $"{CdPath}/{b.Id}/revisions", new { fileId = file3 }, b.Version));
            await CdOk(await CdSend(client, $"{CdPath}/{b.Id}/revisions/1/release", new { }, bReg.Version));

            // Before any publication nothing is in force: an empty, non-truncated copy, never a draft.
            var empty = await OfflineSnapshot(client, SeedVessel.Id);
            Assert.DoesNotContain(empty.Items, i => i.DocumentId == a.Id || i.DocumentId == b.Id);

            CdActor(host.Services, publisher, "document.publish");
            var aPub1 = await CdOk(await CdSend(client, $"{CdPath}/{a.Id}/revisions/1/publish", new { }, aRel1.Version));
            CdActor(host.Services, author);
            var aReg2 = await CdOk(await CdSend(client, $"{CdPath}/{a.Id}/revisions", new { fileId = file2 }, aPub1.Version));
            var aRel2 = await CdOk(await CdSend(client, $"{CdPath}/{a.Id}/revisions/2/release", new { }, aReg2.Version));

            var snapshot = await OfflineSnapshot(client, SeedVessel.Id);
            var item = Assert.Single(snapshot.Items, i => i.DocumentId == a.Id);
            Assert.DoesNotContain(snapshot.Items, i => i.DocumentId == b.Id);
            Assert.Equal((1L, file1, Convert.ToHexString(SHA256.HashData(first)), (long)first.Length, ControlledDocumentOfflineSnapshotPolicy.Included),
                (item.Revision, item.FileId, item.ContentSha256, item.ContentLength, item.ContentState));
            Assert.Equal(aPub1.Revisions[0].PublishedAt, item.EffectiveFrom);
            Assert.Equal((SeedVessel.Id, ControlledDocumentOfflineSnapshotPolicy.Version, TimeSpan.FromHours(24)),
                (snapshot.VesselId, snapshot.PolicyVersion, snapshot.NotAfter - snapshot.SnapshotAt));
            Assert.Equal((snapshot.Items.Length, false, 0), (snapshot.ItemCount, snapshot.Truncated, snapshot.OmittedCount));
            // QA finding 7: issuing an offline copy is audited under its own code, distinguishable from a list read.
            await using (var audit = Db())
                Assert.Contains(await audit.Set<SecurityEvent>().Where(e => e.Action == "ControlledDocumentOfflineSnapshotRead").Select(e => e.Result).ToArrayAsync(Ct), r => r == "Success");

            // Publishing revision 2 supersedes revision 1: the copy now carries revision 2 only.
            CdActor(host.Services, publisher, "document.publish");
            await CdOk(await CdSend(client, $"{CdPath}/{a.Id}/revisions/2/publish", new { }, aRel2.Version));
            CdActor(host.Services, author);
            var current = Assert.Single((await OfflineSnapshot(client, SeedVessel.Id)).Items, i => i.DocumentId == a.Id);
            Assert.Equal((2L, file2), (current.Revision, current.FileId));

            // Tenant/vessel isolation: another vessel's copy never carries this vessel's documents; out-of-scope,
            // foreign-tenant and unknown vessels are one generic 404; extra query keys are 400; no file.read is 403.
            Assert.DoesNotContain((await OfflineSnapshot(client, SecondVessel.Id)).Items, i => i.DocumentId == a.Id);
            await AssertCode(await client.GetAsync(OfflineSnapshotPath(ForeignVessel.Id), Ct), HttpStatusCode.NotFound, "resource_not_found");
            await AssertCode(await client.GetAsync(OfflineSnapshotPath(Guid.NewGuid()), Ct), HttpStatusCode.NotFound, "resource_not_found");
            await AssertCode(await client.GetAsync(OfflineSnapshotPath(SeedVessel.Id) + "?offset=0", Ct), HttpStatusCode.BadRequest, "invalid_query");
            OnlySeedVessel(host.Services); await Token(client);
            await AssertCode(await client.GetAsync(OfflineSnapshotPath(SecondVessel.Id), Ct), HttpStatusCode.NotFound, "resource_not_found");
            var settings = host.Services.GetRequiredService<FederationSettings>();
            settings.Memberships[0] = settings.Memberships[0] with { Permissions = ["directory.read"] }; await Token(client);
            await AssertCode(await client.GetAsync(OfflineSnapshotPath(SeedVessel.Id), Ct), HttpStatusCode.Forbidden, "permission_denied");
            foreach (var id in new[] { file1, file2, file3 }) File.Delete(Path.Combine(root, SeedVessel.TenantId.ToString("N") + "-" + id.ToString("N") + ".object"));
        }
        finally { Directory.Delete(root, true); }
    }
}
