using System.Net;
using System.Data.Common;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// S1-FILES-REJECTION-01 / DEV-018 / T-S1-006. Real HTTP/PostgreSQL;
// scripted scanner peers exercise failures and concurrency, not malware deployment efficacy.
public sealed partial class DirectoryWorkspaceTests
{
    [Theory]
    [InlineData("checksum")]
    [InlineData("magic")]
    [InlineData("overflow")]
    [InlineData("truncated")]
    [InlineData("malware")]
    [InlineData("scanner-unavailable")]
    public async Task Rejected_actual_bytes_preserve_exact_pending_intent_and_all_previously_accepted_content(string rejection)
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-files-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        using var scanner = new ScanPeer("stream: OK\0");
        await using var host = FileHost(root, scanner.Port); using var client = Client(host); FilePermissions(host.Services); await Token(client);
        var acceptedIntent = await StagePng(client);
        using var acceptedResponse = await PutPng(client, acceptedIntent.Id); Assert.Equal(HttpStatusCode.OK, acceptedResponse.StatusCode);
        var accepted = (await acceptedResponse.Content.ReadFromJsonAsync<FileDto>(Ct))!;
        using var rejectingScanner = rejection == "malware" ? new ScanPeer("stream: FOUND\0") : null;
        if (rejectingScanner != null) host.Services.GetRequiredService<SecureFileSettings>().ClamdPort = rejectingScanner.Port;
        if (rejection == "scanner-unavailable") host.Services.GetRequiredService<SecureFileSettings>().ClamdPort = 1;
        await using var db = Db();
        var acceptedFile = await db.StoredFiles.AsNoTracking().SingleAsync(x => x.Id == accepted.Id, Ct);
        var receipt = await db.CommandReceipts.AsNoTracking().SingleAsync(x => x.ResourceId == accepted.Id, Ct);
        var documents = await db.DocumentVersions.AsNoTracking().OrderBy(x => x.DocumentId).ThenBy(x => x.Revision).Select(x => new { x.DocumentId, x.Revision }).ToArrayAsync(Ct);
        var evidence = await db.ControlEvidenceRevisions.AsNoTracking().OrderBy(x => x.Id).ThenBy(x => x.Revision).Select(x => new { x.Id, x.Revision }).ToArrayAsync(Ct);
        var bytes = rejection == "magic" ? Encoding.ASCII.GetBytes("<html>FICTIONAL invalid PNG</html>") :
            rejection == "overflow" ? Png.Concat(Png).ToArray() : rejection == "truncated" ? Png[..^1] : Png;
        using var declared = await Send(client, $"vessels/{SeedVessel.Id}/files", new {
            name = "rejected.png", mime = "image/png", length = rejection == "magic" ? bytes.Length : Png.Length,
            checksum = rejection == "checksum" ? new string('0', 64) : Convert.ToHexString(SHA256.HashData(rejection == "magic" ? bytes : Png))
        });
        Assert.Equal(HttpStatusCode.OK, declared.StatusCode); var stage = (await declared.Content.ReadFromJsonAsync<FileDto>(Ct))!;
        var auditIds = await db.AuditEvents.OrderBy(x => x.Id).Select(x => x.Id).ToArrayAsync(Ct);
        using var put = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/vessels/{SeedVessel.Id}/files/{stage.Id}/bytes") {
            Content = new UnknownLengthContent(bytes)
        };
        put.Content.Headers.ContentType = new("image/png");
        put.Headers.Add("X-Correlation-ID", "untrusted-file-correlation");
        using var rejected = await client.SendAsync(put, Ct); Assert.Equal(HttpStatusCode.ServiceUnavailable, rejected.StatusCode);
        var problem = await rejected.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(Ct);
        Assert.Equal("file_upload_not_accepted", problem.GetProperty("code").GetString());
        var correlation = Assert.Single(rejected.Headers.GetValues("X-Correlation-ID"));
        Assert.True(Guid.TryParseExact(correlation, "N", out _));
        Assert.NotEqual("untrusted-file-correlation", correlation);
        var rejectionEvent = Assert.Single(await db.Set<SecurityEvent>().Where(x => x.CorrelationId == correlation).ToArrayAsync(Ct));
        Assert.Equal("FileRequest", rejectionEvent.Action); Assert.Equal("file_upload_not_accepted", rejectionEvent.Result);
        Assert.Equal(actorId.ToString(), rejectionEvent.ActorId); Assert.Equal(acceptedFile.TenantId, rejectionEvent.TenantId);
        Assert.Equal(stage.Id, rejectionEvent.ResourceId); Assert.NotEqual(default, rejectionEvent.OccurredAt);
        await AssertUnchangedRejectedIntent(db, stage);
        Assert.Equal(auditIds, await db.AuditEvents.OrderBy(x => x.Id).Select(x => x.Id).ToArrayAsync(Ct));
        var retained = await db.StoredFiles.AsNoTracking().SingleAsync(x => x.Id == accepted.Id, Ct);
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(acceptedFile), System.Text.Json.JsonSerializer.Serialize(retained));
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(receipt), System.Text.Json.JsonSerializer.Serialize(await db.CommandReceipts.AsNoTracking().SingleAsync(x => x.ResourceId == accepted.Id, Ct)));
        Assert.Equal(documents, await db.DocumentVersions.AsNoTracking().OrderBy(x => x.DocumentId).ThenBy(x => x.Revision).Select(x => new { x.DocumentId, x.Revision }).ToArrayAsync(Ct));
        Assert.Equal(evidence, await db.ControlEvidenceRevisions.AsNoTracking().OrderBy(x => x.Id).ThenBy(x => x.Revision).Select(x => new { x.Id, x.Revision }).ToArrayAsync(Ct));
        using var access = await client.PostAsync($"/api/v1/vessels/{SeedVessel.Id}/files/{accepted.Id}/access", null, Ct);
        Assert.Equal(HttpStatusCode.OK, access.StatusCode);
        var token = (await access.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(Ct)).GetProperty("token").GetString();
        client.DefaultRequestHeaders.Add("X-File-Capability", token);
        using var download = await client.GetAsync($"/api/v1/vessels/{SeedVessel.Id}/files/{accepted.Id}/bytes", Ct);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode); Assert.Equal(Png, await download.Content.ReadAsByteArrayAsync(Ct));
        Assert.Equal(2, Directory.GetFiles(root).Length);
        await FileReconciliation.AbandonAsync(db, new LocalFileObjects(new() { Root = root }), DateTimeOffset.UtcNow, 10, Ct);
        var path = Assert.Single(Directory.GetFiles(root));
        Assert.EndsWith(accepted.Id.ToString("N") + ".object", path);
        File.Delete(path); Directory.Delete(root, false);
    }

    [Theory]
    [InlineData("retired-type")]
    [InlineData("lowered-limit")]
    [InlineData("wrong-type")]
    [InlineData("wrong-length")]
    public async Task Metadata_or_current_operator_policy_rejection_does_not_claim_or_freeze_pending_intent(string rejection)
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-files-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        using var scanner = new ScanPeer("stream: OK\0");
        await using var host = FileHost(root, scanner.Port); using var client = Client(host); FilePermissions(host.Services); await Token(client);
        var stage = await StagePng(client); var settings = host.Services.GetRequiredService<SecureFileSettings>();
        if (rejection == "retired-type") settings.ConfiguredTypes = ["application/pdf"];
        if (rejection == "lowered-limit") settings.MaxBytes = Png.Length - 1;
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/vessels/{SeedVessel.Id}/files/{stage.Id}/bytes") {
            Content = new ByteArrayContent(rejection == "wrong-length" ? Png[..^1] : Png)
        };
        request.Content.Headers.ContentType = new(rejection == "wrong-type" ? "application/pdf" : "image/png");
        using var response = await client.SendAsync(request, Ct); Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await using var db = Db(); await AssertUnchangedRejectedIntent(db, stage); Assert.Empty(Directory.GetFiles(root));
        settings.ConfiguredTypes = ["image/png"]; settings.MaxBytes = 1024 * 1024;
        using var corrected = await PutPng(client, stage.Id); Assert.Equal(HttpStatusCode.OK, corrected.StatusCode);
        Assert.Single(await db.StoredFiles.Where(x => x.Id == stage.Id).ToArrayAsync(Ct));
        Assert.Single(await db.CommandReceipts.Where(x => x.ResourceId == stage.Id && x.Action == "FileFinalize").ToArrayAsync(Ct));
        File.Delete(Assert.Single(Directory.GetFiles(root)));
        Directory.Delete(root, false);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Membership_or_type_policy_withdrawn_during_clean_scan_preserves_pending_state_for_explicit_reconciliation(bool withdrawPolicy)
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-files-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        FederationSettings? federation = null; SecureFileSettings? settings = null;
        using var scanner = new ScanPeer("stream: OK\0", beforeReply: () => {
            if (withdrawPolicy) settings!.ConfiguredTypes = ["application/pdf"];
            else federation!.Memberships[0] = federation.Memberships[0] with { Permissions = ["directory.read", "file.read"] };
            return Task.CompletedTask;
        });
        await using var host = FileHost(root, scanner.Port); using var client = Client(host); FilePermissions(host.Services); await Token(client);
        federation = host.Services.GetRequiredService<FederationSettings>(); settings = host.Services.GetRequiredService<SecureFileSettings>();
        var stage = await StagePng(client);
        using var response = await PutPng(client, stage.Id);
        Assert.Equal(withdrawPolicy ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.Forbidden, response.StatusCode);
        await using var db = Db(); await AssertUnchangedRejectedIntent(db, stage); Assert.Single(Directory.GetFiles(root));
        await FileReconciliation.AbandonAsync(db, new LocalFileObjects(new() { Root = root }), DateTimeOffset.UtcNow, 10, Ct);
        Assert.Empty(Directory.GetFiles(root));
        Directory.Delete(root, false);
    }

    [Fact]
    public async Task A_parallel_upload_cannot_delete_the_exclusive_spool_owned_by_the_scanning_request()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-files-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        var scanning = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var scanner = new ScanPeer("stream: OK\0", beforeReply: async () => { scanning.TrySetResult(); await release.Task.WaitAsync(Ct); });
        await using var host = FileHost(root, scanner.Port); using var client = Client(host); FilePermissions(host.Services); await Token(client);
        host.Services.GetRequiredService<SecureFileSettings>().ScanSeconds = 10;
        var stage = await StagePng(client); var first = PutPng(client, stage.Id);
        try {
            await scanning.Task.WaitAsync(Ct);
            using var duplicate = await PutPng(client, stage.Id); Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
            Assert.Single(Directory.GetFiles(root));
            await using var db = Db();
            var pending = await db.FileStages.AsNoTracking().SingleAsync(x => x.Id == stage.Id, Ct);
            Assert.Equal("Pending", pending.State); Assert.Equal(stage.Version, pending.Version);
            Assert.False(await db.StoredFiles.AnyAsync(x => x.Id == stage.Id, Ct));
        } finally { release.TrySetResult(); }
        using var accepted = await first; Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        await using (var db = Db()) {
            Assert.Single(await db.StoredFiles.Where(x => x.Id == stage.Id).ToArrayAsync(Ct));
            Assert.Single(await db.CommandReceipts.Where(x => x.ResourceId == stage.Id).ToArrayAsync(Ct));
        }
        File.Delete(Assert.Single(Directory.GetFiles(root))); Directory.Delete(root, false);
    }

    [Fact]
    public async Task Reconciliation_that_fences_a_pending_scan_prevents_late_finalization()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-files-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        using var scanner = new ScanPeer("stream: OK\0", beforeReply: async () => {
            await using var reconciler = Db();
            await FileReconciliation.AbandonAsync(reconciler, new LocalFileObjects(new() { Root = root }), DateTimeOffset.UtcNow, 10, Ct);
        });
        await using var host = FileHost(root, scanner.Port); using var client = Client(host); FilePermissions(host.Services); await Token(client);
        host.Services.GetRequiredService<SecureFileSettings>().ScanSeconds = 10;
        var stage = await StagePng(client);
        using var response = await PutPng(client, stage.Id); Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await using var db = Db();
        Assert.Equal("Abandoned", (await db.FileStages.AsNoTracking().SingleAsync(x => x.Id == stage.Id, Ct)).State);
        Assert.False(await db.StoredFiles.AnyAsync(x => x.Id == stage.Id, Ct));
        Assert.False(await db.CommandReceipts.AnyAsync(x => x.ResourceId == stage.Id, Ct));
        await FileReconciliation.AbandonAsync(db, new LocalFileObjects(new() { Root = root }), DateTimeOffset.UtcNow, 10, Ct);
        Assert.Empty(Directory.GetFiles(root)); Directory.Delete(root, false);
    }

    [Fact]
    public async Task Cancelled_stream_preserves_pending_intent_without_receipt_until_explicit_spool_reconciliation()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-files-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        await using var host = FileHost(root, 1); using var client = Client(host); FilePermissions(host.Services); await Token(client);
        var stage = await StagePng(client);
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        using var content = new InterruptedFileContent(Png[..8], cancelled.Token);
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/vessels/{SeedVessel.Id}/files/{stage.Id}/bytes") { Content = content };
        content.Headers.ContentType = new("image/png");
        var response = client.SendAsync(request, cancelled.Token);
        await content.Started.Task.WaitAsync(Ct);
        try { await WaitForOwnedSpoolCount(root, 1); }
        finally { cancelled.Cancel(); }
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => { using var result = await response; });
        await using var db = Db();
        using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct)) {
            deadline.CancelAfter(TimeSpan.FromSeconds(10));
            while (!await db.Set<SecurityEvent>().AnyAsync(x => x.Action == "FileRequest" && x.ResourceId == stage.Id, deadline.Token))
                await Task.Delay(20, deadline.Token);
        }
        await AssertUnchangedRejectedIntent(db, stage); Assert.Single(Directory.GetFiles(root));
        await FileReconciliation.AbandonAsync(db, new LocalFileObjects(new() { Root = root }), DateTimeOffset.UtcNow, 10, Ct);
        Assert.Empty(Directory.GetFiles(root));
        Directory.Delete(root, false);
    }

    [Fact]
    public async Task Late_xmin_conflict_does_not_unlink_a_recreated_spool_after_reconciliation()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-files-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        using var scanner = new ScanPeer("stream: OK\0"); var pause = new ReceivingClaimPause();
        await using var host = FileHost(root, scanner.Port, pause); using var client = Client(host); FilePermissions(host.Services); await Token(client);
        var stage = await StagePng(client); var pending = PutPng(client, stage.Id);
        var replacement = Encoding.ASCII.GetBytes("FICTIONAL bytes owned by a different stale transport attempt");
        try {
            await pause.Entered.Task.WaitAsync(Ct);
            await using var reconciler = Db();
            await FileReconciliation.AbandonAsync(reconciler, new LocalFileObjects(new() { Root = root }), DateTimeOffset.UtcNow, 10, Ct);
            Assert.Empty(Directory.GetFiles(root));
            // Reproduce the real unlink/recreate ABA filesystem effect, rather than assuming
            // FileShare.None prevents Unix deletion. This is no StoredFile/scan/receipt fixture.
            await using var other = new LocalFileObjects(new() { Root = root }).Create(SeedVessel.TenantId, stage.Id);
            await other.WriteAsync(replacement, Ct);
        } finally { pause.Release.TrySetResult(); }
        using var response = await pending; Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(replacement, await File.ReadAllBytesAsync(Assert.Single(Directory.GetFiles(root)), Ct));
        await using var db = Db();
        Assert.Equal("Abandoned", (await db.FileStages.AsNoTracking().SingleAsync(x => x.Id == stage.Id, Ct)).State);
        Assert.False(await db.StoredFiles.AnyAsync(x => x.Id == stage.Id, Ct));
        Assert.False(await db.CommandReceipts.AnyAsync(x => x.ResourceId == stage.Id, Ct));
        await FileReconciliation.AbandonAsync(db, new LocalFileObjects(new() { Root = root }), DateTimeOffset.UtcNow, 10, Ct);
        Assert.Empty(Directory.GetFiles(root)); Directory.Delete(root, false);
    }

    private sealed class ReceivingClaimPause : DbCommandInterceptor
    {
        private int intercepted;
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("UPDATE files.\"FileStages\"", StringComparison.Ordinal) &&
                command.Parameters.Cast<DbParameter>().Any(x => x.Value is string state && state == "Receiving") &&
                Interlocked.CompareExchange(ref intercepted, 1, 0) == 0) {
                Entered.TrySetResult(); await Release.Task.WaitAsync(cancellationToken);
            }
            return result;
        }
    }

    private async Task WaitForOwnedSpoolCount(string root, int expected)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct); timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while (Directory.GetFiles(root).Length != expected) await Task.Delay(20, timeout.Token);
    }

    private sealed class InterruptedFileContent(byte[] prefix, CancellationToken cancelled) : HttpContent
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override bool TryComputeLength(out long length) { length = 0; return false; }
        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            await stream.WriteAsync(prefix, cancelled); await stream.FlushAsync(cancelled);
            Started.TrySetResult(); await Task.Delay(Timeout.Infinite, cancelled);
        }
    }

    private async Task AssertUnchangedRejectedIntent(PoseidonDbContext db, FileDto staged)
    {
        var row = await db.FileStages.AsNoTracking().SingleAsync(x => x.Id == staged.Id, Ct);
        Assert.Equal("Pending", row.State); Assert.Equal(staged.Version, row.Version);
        Assert.False(await db.StoredFiles.AnyAsync(x => x.Id == staged.Id, Ct));
        Assert.False(await db.CommandReceipts.AnyAsync(x => x.ResourceId == staged.Id, Ct));
        Assert.Single(await db.AuditEvents.Where(x => x.EntityType == nameof(FileStage) && x.ResourceId == staged.Id).ToArrayAsync(Ct));
        Assert.False(await db.AuditEvents.AnyAsync(x => x.EntityType == nameof(StoredFile) && x.ResourceId == staged.Id, Ct));
        Assert.True(await db.Set<SecurityEvent>().AnyAsync(x => x.Action == "FileRequest" && x.ResourceId == staged.Id, Ct));
    }
}
