using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Xunit;

namespace Poseidon.Api.Tests;

// OPEN-HR: the document of a contract version, through the shared quarantine spool and scanner protocol. Fictional bytes only.
public sealed partial class DirectoryWorkspaceTests
{
    private static WebApplicationFactory<Program> HrWithFiles(WebApplicationFactory<Program> host, string root, int port) => host.WithWebHostBuilder(b => {
        b.UseEnvironment("Development");
        b.ConfigureServices(s => s.AddSingleton(new SecureFileSettings { Adapter = "LocalDevelopment", Root = root, MaxBytes = 1024 * 1024, MaxPixels = 1024 * 1024, ClamdPort = port, ScanSeconds = 1, CapabilitySeconds = 10,
            RetentionReference = "synthetic-policy", ScannerReference = "protocol-peer-test-only" }));
    });
    private async Task<HttpResponseMessage> HrPutFile(HttpClient client, string path, byte[] bytes)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, "/api/v1/hr/" + path) { Content = new ByteArrayContent(bytes) };
        request.Content.Headers.ContentType = new("image/png"); return await client.SendAsync(request, Ct);
    }

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_contract_document_is_scanned_belongs_to_one_version_and_opens_only_with_its_own_permission()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-files-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        using var clean = new ScanPeer("stream: OK\0"); using var infected = new ScanPeer("stream: FOUND\0");
        string[] withOpen = [.. HrContracts, "hr.contract.document.read"];
        await using var authorHost = HrWithFiles(HrHost(extra: HrContracts), root, infected.Port); await using var approverHost = HrWithFiles(HrHost(approver: true, extra: withOpen), root, clean.Port);
        using var author = Client(authorHost); using var approver = Client(approverHost); await Token(author); await Token(approver);
        var (company, employment, _) = await HrActiveEmployment(author, approver); var type = await HrActiveContractType(author, approver, company);
        var row = await HrJson(await HrSend(author, "hr/contracts", HrContractBody(employment, type, -100, 100, "REG-1"))); var path = $"contracts/{row.GetProperty("id").GetGuid()}";
        object Declare(string mime = "image/png") => new { mime, length = Png.Length, checksum = Convert.ToHexString(SHA256.HashData(Png)) };

        // A refused scan accepts nothing and links nothing.
        var refused = await HrJson(await HrSend(author, $"hr/{path}/files", Declare())); var refusedPath = $"{path}/files/{refused.GetProperty("id").GetGuid()}";
        Assert.Equal("file_upload_not_accepted", HrCode(await HrJson(await HrPutFile(author, refusedPath + "/bytes", Png), HttpStatusCode.ServiceUnavailable)));
        Assert.Equal(JsonValueKind.Null, (await HrGet(author, "hr/" + path)).GetProperty("documentFileId").ValueKind);
        Assert.Equal("invalid_file_metadata", await HrRefused(author, path + "/files", Declare("text/html"), HttpStatusCode.BadRequest));

        authorHost.Services.GetRequiredService<SecureFileSettings>().ClamdPort = clean.Port;
        var file = await HrJson(await HrSend(author, $"hr/{path}/files", Declare())); var fileId = file.GetProperty("id").GetGuid(); var filePath = $"{path}/files/{fileId}";
        Assert.Equal("contract.png", file.GetProperty("name").GetString()); // the original name is never kept
        Assert.Equal("resource_not_found", HrCode(await HrJson(await HrPutFile(approver, filePath + "/bytes", Png), HttpStatusCode.NotFound))); // only the declaring person sends the bytes
        file = await HrJson(await HrPutFile(author, filePath + "/bytes", Png));
        Assert.True(file.GetProperty("current").GetBoolean()); Assert.Equal("CleanTransport", file.GetProperty("state").GetString());
        row = await HrGet(author, "hr/" + path);
        Assert.Equal(fileId, row.GetProperty("documentFileId").GetGuid()); Assert.Equal("PendingVerification", row.GetProperty("evidenceState").GetString());

        // The author may write contracts but not open documents; the checking person may.
        async Task<JsonElement> Access(HttpClient client, HttpStatusCode status) { using var response = await client.PostAsync($"/api/v1/hr/{filePath}/access", null, Ct); return await HrJson(response, status); }
        Assert.Equal("permission_denied", HrCode(await Access(author, HttpStatusCode.Forbidden)));
        Assert.False((await HrGet(author, $"hr/{path}/files")).GetProperty("canOpen").GetBoolean());
        Assert.Equal("file_capability_invalid", HrCode(await HrJson(await approver.GetAsync($"/api/v1/hr/{filePath}/bytes", Ct), HttpStatusCode.Forbidden)));
        var token = (await Access(approver, HttpStatusCode.OK)).GetProperty("token").GetString();
        using (var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/hr/{filePath}/bytes"))
        {
            request.Headers.Add("X-File-Capability", token); using var bytes = await approver.SendAsync(request, Ct);
            Assert.Equal(HttpStatusCode.OK, bytes.StatusCode); Assert.Equal(Png, await bytes.Content.ReadAsByteArrayAsync(Ct));
        }

        // After submission the document is fixed; a correction is a new version and starts without it.
        row = await HrStep(author, path + "/status", row, "Submit");
        Assert.Equal("invalid_transition", await HrRefused(author, path + "/files", Declare(), HttpStatusCode.Conflict));
        row = await HrStep(approver, path + "/evidence", row, "VerifyEvidence"); row = await HrStep(approver, path + "/decision", row, "Activate");
        Assert.Equal(fileId, row.GetProperty("documentFileId").GetGuid());
        var next = await HrJson(await HrSend(author, "hr/contracts", HrContractBody(employment, type, -100, 90, "REG-2", row.GetProperty("id").GetGuid(), "Correction")));
        Assert.Equal(JsonValueKind.Null, next.GetProperty("documentFileId").ValueKind);

        await using var db = Db();
        Assert.Equal(1, await db.CommandReceipts.CountAsync(x => x.ResourceId == fileId && x.Action == "HrContractFileAccept", Ct));
        Assert.False(await db.FileStages.AnyAsync(x => x.Id == fileId, Ct)); Assert.False(await db.StoredFiles.AnyAsync(x => x.Id == fileId, Ct)); // invisible on every vessel route
        await FileReconciliation.AbandonAsync(db, new LocalFileObjects(new() { Root = root }), DateTimeOffset.UtcNow, 100, Ct);
        Assert.Equal("Abandoned", (await db.HrContractFiles.AsNoTracking().SingleAsync(x => x.Id == refused.GetProperty("id").GetGuid(), Ct)).State);
        Assert.Single(Directory.GetFiles(root)); Directory.Delete(root, true);
    }
}
