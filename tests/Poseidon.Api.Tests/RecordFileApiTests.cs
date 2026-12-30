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

// UAT QA-055 (30.12.2026): the common Files section of a vessel certificate and an invoice; QA-062 remainder: the audit history person
// filter respects anonymity and the server sorts all records. FICTIONAL content and bytes only. AUTHORED; execution DEFERRED to CI (no local Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private static RecordFileStageCommand RecordStage(string mime = "image/png", string name = "FICTIONAL scan.png") => new(name, mime, Png.Length, Convert.ToHexString(SHA256.HashData(Png)));
    private async Task<HttpResponseMessage> RecordPut(HttpClient client, string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, "/api/v1/" + path) { Content = new ByteArrayContent(Png) };
        request.Content.Headers.ContentType = new("image/png"); return await client.SendAsync(request, Ct);
    }
    // A certificate document is a vessel file: the certificate rights and the file rights of the vessel files together.
    private static void CertificateFilePermissions(IServiceProvider services, bool fileRead = true, bool fileWrite = true)
    {
        CertificatePermissions(services);
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { Permissions = [.. m.Permissions, fileRead ? "file.read" : "unused", fileWrite ? "file.write" : "unused"] };
    }

    [Fact]
    [Trait("Requirement", "QA-055")]
    public async Task A_certificate_takes_scanned_files_by_its_own_rights_and_withdraws_one_by_its_version()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-record-files-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        using var scanner = new ScanPeer("stream: OK\0", repeat: true);
        await using var host = FileHost(root, scanner.Port); using var c = Client(host);
        CertificateFilePermissions(host.Services); await Token(c);
        var command = new CertificateSaveCommand(Guid.NewGuid(), 0, new(new(new(Issuer: "FICTIONAL declared issuer", IssueDate: new(2020, 1, 1), ExpiryDate: new(2090, 1, 1))), DocumentName: "FICTIONAL certificate"), "INITIAL_AUTHORING");
        var cert = await RiskOk<CertificateDto>(await Send(c, CertificatePath(), command));
        var files = CertificatePath(cert.Id) + "/files";

        // The configured types only; an unsupported type names the file field and stages nothing.
        var empty = (await c.GetFromJsonAsync<RecordFileListDto>("/api/v1/" + files, Ct))!;
        Assert.True(empty.CanWrite); Assert.Empty(empty.Items); Assert.False(empty.Truncated); Assert.Equal(["image/png"], empty.AllowedTypes); // the test host configures no Files:AllowedTypes: the source default only
        await AssertCode(await Send(c, files, RecordStage("text/html", "FICTIONAL page.html")), HttpStatusCode.BadRequest, "file_type_or_size_invalid");
        await AssertCode(await Send(c, files, RecordStage(name: "bad/../name.png")), HttpStatusCode.BadRequest, "invalid_file_metadata");
        await AssertCode(await Send(c, files, RecordStage(), key: ""), HttpStatusCode.BadRequest, "invalid_idempotency_key");

        // Stage, send the same bytes, list, open: the bytes come back whole by a capability bound to this certificate.
        var key = Guid.NewGuid().ToString("D");
        var staged = await RiskOk<RecordFileDto>(await Send(c, files, RecordStage(), key));
        Assert.Equal(staged.Id, (await RiskOk<RecordFileDto>(await Send(c, files, RecordStage(), key))).Id); // replay, one effect
        await AssertCode(await Send(c, files, RecordStage(name: "FICTIONAL other.png"), key), HttpStatusCode.Conflict, "idempotency_key_reused");
        var clean = await RiskOk<RecordFileDto>(await RecordPut(c, $"{files}/{staged.Id}/bytes"));
        Assert.Equal(("CleanTransport", "CERTIFICATE", cert.Id, true), (clean.State, clean.OwnerKind, clean.OwnerId, clean.CanWithdraw));
        var access = await RiskOk<RecordFileAccessDto>(await c.PostAsync($"/api/v1/{files}/{clean.Id}/access", null, Ct));
        using (var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/{files}/{clean.Id}/bytes"))
        { request.Headers.Add("X-File-Capability", access.Token); using var bytes = await c.SendAsync(request, Ct); Assert.Equal(HttpStatusCode.OK, bytes.StatusCode); Assert.Equal(Png, await bytes.Content.ReadAsByteArrayAsync(Ct)); }
        // The capability of this certificate's file opens nothing under another certificate.
        var other = await RiskOk<CertificateDto>(await Send(c, CertificatePath(), command with { Id = Guid.NewGuid() }));
        using (var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/{CertificatePath(other.Id)}/files/{clean.Id}/bytes"))
        { request.Headers.Add("X-File-Capability", access.Token); using var bytes = await c.SendAsync(request, Ct); Assert.NotEqual(HttpStatusCode.OK, bytes.StatusCode); }
        // The certificate is not on another vessel's route.
        await AssertCode(await c.GetAsync($"/api/v1/{CertificatePath(cert.Id, Guid.NewGuid())}/files", Ct), HttpStatusCode.NotFound, "resource_not_found");

        // Withdraw by version: a stale version is a conflict, the current one withdraws; the row stays for the audit trail.
        await AssertCode(await Send(c, $"{files}/{clean.Id}/withdraw", new RecordFileWithdrawCommand(clean.Version + 1)), HttpStatusCode.Conflict, "version_conflict");
        var withdrawn = await RiskOk<RecordFileDto>(await Send(c, $"{files}/{clean.Id}/withdraw", new RecordFileWithdrawCommand(clean.Version)));
        Assert.Equal("Withdrawn", withdrawn.State);
        Assert.DoesNotContain((await c.GetFromJsonAsync<RecordFileListDto>("/api/v1/" + files, Ct))!.Items, x => x.Id == clean.Id && x.State == "CleanTransport");

        // A reader without certificate write lists but neither stages nor withdraws.
        var settings = host.Services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { Permissions = [.. m.Permissions.Where(p => p != "certificate.write")] }; await Token(c);
        var read = (await c.GetFromJsonAsync<RecordFileListDto>("/api/v1/" + files, Ct))!; Assert.False(read.CanWrite);
        await AssertCode(await Send(c, files, RecordStage()), HttpStatusCode.Forbidden, "permission_denied");

        await using var db = Db();
        var row = await db.RecordFiles.AsNoTracking().SingleAsync(x => x.Id == clean.Id, Ct);
        Assert.Equal((RecordFile.Certificate, cert.Id, (Guid?)null, "Withdrawn"), (row.OwnerKind, row.CertificateId, row.InvoiceId, row.State));
        Assert.True(await db.AuditEvents.AnyAsync(a => a.ResourceId == clean.Id && a.EntityType == nameof(RecordFile), Ct));
        Assert.DoesNotContain("FICTIONAL scan", string.Join("|", await db.AuditEvents.Where(a => a.ResourceId == clean.Id).Select(a => a.ChangeSummary).ToArrayAsync(Ct)));
        Directory.Delete(root, true);
    }

    [Fact]
    [Trait("Requirement", "QA-055")]
    public async Task Certificate_rights_alone_neither_open_nor_change_certificate_files_without_the_file_rights()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-record-files-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        using var scanner = new ScanPeer("stream: OK\0", repeat: true);
        await using var host = FileHost(root, scanner.Port); using var c = Client(host);
        CertificateFilePermissions(host.Services); await Token(c);
        var command = new CertificateSaveCommand(Guid.NewGuid(), 0, new(new(new(Issuer: "FICTIONAL declared issuer", IssueDate: new(2020, 1, 1), ExpiryDate: new(2090, 1, 1))), DocumentName: "FICTIONAL certificate"), "INITIAL_AUTHORING");
        var cert = await RiskOk<CertificateDto>(await Send(c, CertificatePath(), command));
        var files = CertificatePath(cert.Id) + "/files";
        var clean = await RiskOk<RecordFileDto>(await RecordPut(c, $"{files}/{(await RiskOk<RecordFileDto>(await Send(c, files, RecordStage()))).Id}/bytes"));
        Assert.Equal("CleanTransport", clean.State);

        // certificate.read and certificate.write without file.read: no list, no capability, no bytes, no stage.
        var settings = host.Services.GetRequiredService<FederationSettings>(); var full = settings.Memberships[0];
        settings.Memberships[0] = full with { Permissions = [.. full.Permissions.Where(p => p != "file.read")] }; await Token(c);
        var refused = new[] { HttpStatusCode.Forbidden, HttpStatusCode.NotFound };
        Assert.Contains((await c.GetAsync("/api/v1/" + files, Ct)).StatusCode, refused);
        Assert.Contains((await c.PostAsync($"/api/v1/{files}/{clean.Id}/access", null, Ct)).StatusCode, refused);
        Assert.Contains((await c.GetAsync($"/api/v1/{files}/{clean.Id}/bytes", Ct)).StatusCode, refused);
        Assert.Contains((await Send(c, files, RecordStage())).StatusCode, refused);

        // file.read but no file.write: the reader lists and opens, but neither stages, uploads nor withdraws.
        settings.Memberships[0] = full with { Permissions = [.. full.Permissions.Where(p => p != "file.write")] }; await Token(c);
        var list = (await c.GetFromJsonAsync<RecordFileListDto>("/api/v1/" + files, Ct))!;
        Assert.False(list.CanWrite); Assert.Contains(list.Items, x => x.Id == clean.Id && !x.CanWithdraw);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/v1/{files}/{clean.Id}/access", null, Ct)).StatusCode);
        await AssertCode(await Send(c, files, RecordStage()), HttpStatusCode.Forbidden, "permission_denied");
        await AssertCode(await Send(c, $"{files}/{clean.Id}/withdraw", new RecordFileWithdrawCommand(clean.Version)), HttpStatusCode.Forbidden, "permission_denied");
        await AssertCode(await RecordPut(c, $"{files}/{clean.Id}/bytes"), HttpStatusCode.Forbidden, "permission_denied");

        await using var db = Db();
        Assert.Equal("CleanTransport", (await db.RecordFiles.AsNoTracking().SingleAsync(x => x.Id == clean.Id, Ct)).State);
        Assert.Single(await db.RecordFiles.AsNoTracking().Where(x => x.CertificateId == cert.Id).ToArrayAsync(Ct));
        Directory.Delete(root, true);
    }

    [Fact]
    [Trait("Requirement", "QA-062")]
    public async Task The_person_filter_never_finds_an_anonymous_report_and_the_server_sorts_every_record()
    {
        await using var host = Host(auditRead: true); using var c = Client(host);
        var reporter = Guid.NewGuid();
        SafetyActor(host.Services, reporter, SafetyEventPolicy.ReportPermission); await Token(c);
        var draft = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath(), new SafetyEventCreateCommand(Guid.NewGuid(), SafetyEventPolicy.Confidential, NearMiss(DateTimeOffset.UtcNow.AddHours(-2)), "IN_APP_FOLLOW_UP")));

        // Another reader with audit rights asks for the reporter's rows: the confidential report is not among them, by person or by its id.
        SafetyActor(host.Services, Guid.NewGuid(), SafetyPermissions); await Token(c);
        var page = (await c.GetFromJsonAsync<AuditPageDto>($"/api/v1/audit?actorId={reporter:D}", Ct))!;
        Assert.DoesNotContain(page.Items, x => x.EntityType.StartsWith("SafetyEvent", StringComparison.Ordinal) || x.ResourceId == draft.Id);
        Assert.All(page.Items, x => Assert.Equal(reporter.ToString("D"), x.ActorReference));
        await using (var db = Db()) Assert.True(await db.AuditEvents.AnyAsync(a => a.ActorId == reporter.ToString("D") && a.ResourceId == draft.Id, Ct)); // it was recorded
        await AssertCode(await c.GetAsync("/api/v1/audit?actorId=not-a-guid", Ct), HttpStatusCode.BadRequest, "invalid_audit_query");

        // Server sort over all records: whitelisted keys only; two pages of an order are disjoint and keep the order across the page break.
        await AssertCode(await c.GetAsync("/api/v1/audit?sort=changeSummary", Ct), HttpStatusCode.BadRequest, "invalid_audit_query");
        var first = (await c.GetFromJsonAsync<AuditPageDto>("/api/v1/audit?sort=action&dir=asc&limit=2", Ct))!;
        Assert.True(first.Items.Length > 0);
        Assert.Equal(first.Items.Select(x => x.Action).Order(StringComparer.Ordinal), first.Items.Select(x => x.Action));
        if (first.NextCursor is { } cursor)
        {
            var second = (await c.GetFromJsonAsync<AuditPageDto>($"/api/v1/audit?sort=action&dir=asc&limit=2&cursor={Uri.EscapeDataString(cursor)}", Ct))!;
            Assert.Empty(second.Items.Select(x => x.Id).Intersect(first.Items.Select(x => x.Id)));
            if (second.Items.Length > 0) Assert.True(string.CompareOrdinal(first.Items[^1].Action, second.Items[0].Action) <= 0);
            Assert.Equal(first.Total, second.Total);
        }

        // A page chosen by number pages no deeper than the cap; a deeper one is a clear refusal, the filter is narrowed instead.
        var cutoff = (first.NextCursor ?? $"{DateTimeOffset.UtcNow.AddMinutes(-1).Ticks}~p2").Split('~')[0];
        await AssertCode(await c.GetAsync($"/api/v1/audit?sort=action&cursor={cutoff}~p{AuditHistoryEndpoints.MaxOffset + 1}", Ct), HttpStatusCode.BadRequest, "audit_page_too_deep");
        // An upper-case account id is the same person (the server compares the canonical form).
        Assert.All((await c.GetFromJsonAsync<AuditPageDto>($"/api/v1/audit?actorId={reporter.ToString("D").ToUpperInvariant()}", Ct))!.Items, x => Assert.Equal(reporter.ToString("D"), x.ActorReference));

        // People are found by name only under the reader's name rights; a short needle is refused.
        await AssertCode(await c.GetAsync("/api/v1/audit/people?q=a", Ct), HttpStatusCode.BadRequest, "invalid_audit_query");
    }

    [Fact]
    [Trait("Requirement", "QA-055")]
    public async Task An_invoice_takes_files_by_its_write_right_and_a_reader_of_another_tenant_scope_sees_nothing()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-record-files-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        using var scanner = new ScanPeer("stream: OK\0", repeat: true);
        await using var host = FileHost(root, scanner.Port); using var c = Client(host); var services = host.Services;
        var supplier = Guid.NewGuid(); await Buyer(services, c, Guid.NewGuid(), "supplier.write");
        await RiskOk<SupplierDto>(await Send(c, $"purchasing/suppliers/{supplier}", new SupplierSaveCommand(0, new("FICT-" + supplier.ToString("N")[..8].ToUpperInvariant(), "FICTIONAL supplier", null, [], [], null)), update: true));
        await Accountant(services, c, Guid.NewGuid(), "finance.read", "finance.invoice.write");
        var bill = await RiskOk<InvoiceDto>(await SaveInvoice(c, Guid.NewGuid(), 0, Bill(supplier, null, "FICT-FILE-1", "10", "1")));
        var files = $"finance/invoices/{bill.Id}/files";

        Assert.True((await c.GetFromJsonAsync<RecordFileListDto>("/api/v1/" + files, Ct))!.CanWrite);
        await AssertCode(await c.GetAsync($"/api/v1/{files}?vesselId={SeedVessel.Id}", Ct), HttpStatusCode.BadRequest, "invalid_query"); // the scope is the invoice's own
        var staged = await RiskOk<RecordFileDto>(await Send(c, files, RecordStage()));
        Assert.Equal(("INVOICE", bill.Id), (staged.OwnerKind, staged.OwnerId));
        var clean = await RiskOk<RecordFileDto>(await RecordPut(c, $"{files}/{staged.Id}/bytes")); Assert.Equal("CleanTransport", clean.State);
        // A second scan of the invoice replaces nothing; the wrong one is withdrawn by its version, a replay of that withdrawal changes nothing.
        var second = await RiskOk<RecordFileDto>(await Send(c, files, RecordStage(name: "FICTIONAL second.png")));
        second = await RiskOk<RecordFileDto>(await RecordPut(c, $"{files}/{second.Id}/bytes"));
        var gone = await RiskOk<RecordFileDto>(await Send(c, $"{files}/{second.Id}/withdraw", new RecordFileWithdrawCommand(second.Version)));
        Assert.Equal("Withdrawn", gone.State);
        Assert.Equal("Withdrawn", (await RiskOk<RecordFileDto>(await Send(c, $"{files}/{second.Id}/withdraw", new RecordFileWithdrawCommand(second.Version)))).State);
        Assert.Contains((await c.GetFromJsonAsync<RecordFileListDto>("/api/v1/" + files, Ct))!.Items, x => x.Id == clean.Id && x.State == "CleanTransport");

        // A reader keeps reading, without the upload; somebody without finance read sees no invoice and no file.
        await Accountant(services, c, Guid.NewGuid(), "finance.read");
        Assert.False((await c.GetFromJsonAsync<RecordFileListDto>("/api/v1/" + files, Ct))!.CanWrite);
        await AssertCode(await Send(c, files, RecordStage()), HttpStatusCode.Forbidden, "permission_denied");
        await Accountant(services, c, Guid.NewGuid());
        Assert.Contains((await c.GetAsync("/api/v1/" + files, Ct)).StatusCode, new[] { HttpStatusCode.Forbidden, HttpStatusCode.NotFound });

        await using var db = Db();
        var row = await db.RecordFiles.AsNoTracking().SingleAsync(x => x.Id == staged.Id, Ct);
        Assert.Equal((RecordFile.Invoice, (Guid?)bill.Id, (Guid?)null), (row.OwnerKind, row.InvoiceId, row.CertificateId));
        Directory.Delete(root, true);
    }
}
