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

    // A distinct, structurally valid 1x1 RGBA PNG per shade: the secure-file policy refuses bytes after IEND, so a revision with
    // other content needs its own complete image (uncompressed deflate block; chunk CRC-32 and zlib Adler-32 recomputed).
    private static byte[] DistinctPng(byte shade)
    {
        static uint Crc(ReadOnlySpan<byte> bytes) { var crc = uint.MaxValue; foreach (var b in bytes) { crc ^= b; for (var i = 0; i < 8; i++) crc = (crc >> 1) ^ ((crc & 1) == 1 ? 0xedb88320u : 0); } return ~crc; }
        static void Chunk(List<byte> png, string type, byte[] data)
        {
            var body = new List<byte>(System.Text.Encoding.ASCII.GetBytes(type)); body.AddRange(data);
            png.AddRange([(byte)(data.Length >> 24), (byte)(data.Length >> 16), (byte)(data.Length >> 8), (byte)data.Length]); png.AddRange(body);
            var crc = Crc(body.ToArray()); png.AddRange([(byte)(crc >> 24), (byte)(crc >> 16), (byte)(crc >> 8), (byte)crc]);
        }
        byte[] raw = [0, shade, 0x40, 0x80, 0xFF]; uint a = 1, b = 0; foreach (var x in raw) { a = (a + x) % 65521; b = (b + a) % 65521; } var adler = (b << 16) | a;
        byte[] idat = [0x78, 0x01, 0x01, (byte)raw.Length, 0, (byte)~raw.Length, 0xFF, .. raw, (byte)(adler >> 24), (byte)(adler >> 16), (byte)(adler >> 8), (byte)adler];
        var png = new List<byte> { 137, 80, 78, 71, 13, 10, 26, 10 };
        Chunk(png, "IHDR", [0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0]); Chunk(png, "IDAT", idat); Chunk(png, "IEND", []);
        return [.. png];
    }

    private async Task<Guid> OfflineStage(HttpClient client, byte[] bytes)
    {
        var staged = await StagePng(client, checksum: Convert.ToHexString(SHA256.HashData(bytes)), length: bytes.Length);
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
            // Three uploads: the scan peer answers every connection (a single-reply peer leaves the 2nd upload unscanned, 503).
            using var peer = new ScanPeer("stream: OK\0", repeat: true); await using var host = FileHost(root, peer.Port); using var client = Client(host); await Token(client);
            var author = Guid.NewGuid(); var publisher = Guid.NewGuid();
            CdActor(host.Services, author);
            byte[] first = Png, second = DistinctPng(1);
            var file1 = await OfflineStage(client, first); var file2 = await OfflineStage(client, second); var file3 = await OfflineStage(client, DistinctPng(2));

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
