using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// PO UAT 05.12.2026 U-02 / U-14 / U-21. Real host + owned PostgreSQL; synthetic memberships only. Authored; execution
// DEFERRED locally (Docker belongs to another session) - CI runs it with the Integration trait of this class.
public sealed partial class DirectoryWorkspaceTests
{
    private void AllKnownPermissions(IServiceProvider services)
    {
        var settings = services.GetRequiredService<FederationSettings>();
        settings.Memberships[0] = settings.Memberships[0] with { Permissions = ActorResolver.KnownPermissions.ToArray() };
    }
    private CriticalSpareSaveCommand FictionalSpare(string? min = "4", string? max = "8", string? count = "2") =>
        new(Guid.NewGuid(), 0, 0, new("FICTIONAL-MAN-" + Guid.NewGuid().ToString("N")[..6], "FICTIONAL injector nozzle", "pcs", "CRITICAL_DECLARED", null, min, max),
            count == null ? null : new(count, DateTimeOffset.UtcNow.AddHours(-1)));
    private async Task<JsonElement> Errors(HttpResponseMessage response, HttpStatusCode status)
    {
        using (response)
        {
            Assert.Equal(status, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.Equal("validation_failed", body.GetProperty("code").GetString());
            return body.GetProperty("errors");
        }
    }

    [Fact]
    [Trait("Requirement", "U-02")]
    public async Task A_role_holding_the_whole_permission_catalogue_can_write_and_its_audit_row_keeps_the_full_capability_context()
    {
        await using var host = Host(); using var client = Client(host); AllKnownPermissions(host.Services); await Token(client);
        var expected = string.Join(',', ActorResolver.KnownPermissions.Distinct().Order(StringComparer.Ordinal));
        Assert.True(expected.Length > 2048, "the catalogue must exceed the former varchar(2048) for this regression to mean anything");
        var command = FictionalSpare();
        using (var created = await Send(client, "critical-spares?vesselId=" + SeedVessel.Id, command)) Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var tug = Draft();
        using (var saved = await Send(client, $"tug-jobs?vessel={Tug.Id}", tug)) Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        await using var db = Db();
        var audit = await db.AuditEvents.Where(e => e.ActorId == actorId.ToString() && (e.ResourceId == command.Id || e.ResourceId == tug.ClientId)).ToArrayAsync(Ct);
        Assert.NotEmpty(audit);
        Assert.All(audit, e => Assert.Equal(expected, e.CapabilityContext));
    }

    [Fact]
    [Trait("Requirement", "U-02")]
    public async Task A_non_conflict_database_rejection_of_a_tug_save_is_service_unavailable_not_a_version_conflict()
    {
        var fault = new RejectAuditRow(); await using var host = Host(interceptor: fault, tugRead: true, tugWrite: true); using var c = Client(host); await Token(c);
        fault.Armed = true;
        using (var rejected = await Send(c, TugUrl, Draft()))
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, rejected.StatusCode);
            Assert.Equal("service_unavailable", (await rejected.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        }
        fault.Armed = false;
        var draft = Draft();
        using var created = await Send(c, TugUrl, draft); Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var saved = (await created.Content.ReadFromJsonAsync<TugRequestDto>(Ct))!;
        // The same baseVersion as the server still saves; a stale one is the only 409.
        var update = draft with { BaseVersion = saved.Version, Inputs = draft.Inputs with { RequiredBollardPull = "45" } };
        using (var updated = await Send(c, $"tug-jobs/{draft.ClientId}?vessel={Tug.Id}", update, update: true)) Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        await AssertCode(await Send(c, $"tug-jobs/{draft.ClientId}?vessel={Tug.Id}", update, update: true), HttpStatusCode.Conflict, "version_conflict");
    }

    [Fact]
    [Trait("Requirement", "U-14")]
    public async Task Tug_request_with_end_before_start_marks_the_end_field()
    {
        await using var host = Host(tugRead: true, tugWrite: true); using var c = Client(host); await Token(c);
        var start = new DateTimeOffset(2026, 12, 6, 8, 0, 0, TimeSpan.Zero);
        var draft = Draft() with { Inputs = new(AssistedVessel: "FICTIONAL assisted vessel", RequestedStart: start, RequestedEnd: start.AddHours(-2)) };
        var errors = await Errors(await Send(c, TugUrl, draft), HttpStatusCode.BadRequest);
        Assert.Equal("end_before_start", errors.GetProperty("inputs.requestedEnd")[0].GetString());
    }

    [Fact]
    [Trait("Requirement", "U-21")]
    public async Task Critical_spare_command_refuses_the_unauthorized_alike_and_validates_the_authorized_per_field()
    {
        // Without spare.write: the same 403 for a missing vessel, an empty body and a valid body.
        await using (var readOnly = Host())
        {
            using var r = Client(readOnly); ExecutionActor(readOnly.Services, actorId); await Token(r);
            var settings = readOnly.Services.GetRequiredService<FederationSettings>();
            settings.Memberships[0] = settings.Memberships[0] with { Permissions = settings.Memberships[0].Permissions.Where(p => p != "spare.write").ToArray() };
            await AssertCode(await Send(r, "critical-spares", new { }), HttpStatusCode.Forbidden, "permission_denied");
            await AssertCode(await Send(r, "critical-spares?vesselId=" + SeedVessel.Id, new { }), HttpStatusCode.Forbidden, "permission_denied");
            await AssertCode(await Send(r, "critical-spares?vesselId=" + SeedVessel.Id, FictionalSpare()), HttpStatusCode.Forbidden, "permission_denied");
        }
        await using var host = Host(); using var c = Client(host); ExecutionActor(host.Services, actorId, "Human", "spare.write"); await Token(c);
        await AssertCode(await Send(c, "critical-spares", FictionalSpare()), HttpStatusCode.BadRequest, "invalid_request");
        var empty = await Errors(await Send(c, "critical-spares?vesselId=" + SeedVessel.Id, new { }), HttpStatusCode.BadRequest);
        Assert.Equal("invalid_body", empty.GetProperty("$")[0].GetString());
        var negative = await Errors(await Send(c, "critical-spares?vesselId=" + SeedVessel.Id, FictionalSpare(count: "-3")), HttpStatusCode.BadRequest);
        Assert.Equal("negative_not_allowed", negative.GetProperty("count.quantity")[0].GetString());
        var inverted = await Errors(await Send(c, "critical-spares?vesselId=" + SeedVessel.Id, FictionalSpare(min: "600", max: "200")), HttpStatusCode.BadRequest);
        Assert.Equal("below_minimum", inverted.GetProperty("definition.maxQuantity")[0].GetString());
    }

    private sealed class RejectAuditRow : DbCommandInterceptor
    {
        public bool Armed { get; set; }
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (Armed && command.CommandText.Contains("INSERT INTO audit.\"AuditEvents\"", StringComparison.Ordinal))
                throw new Npgsql.PostgresException("synthetic value too long", "ERROR", "ERROR", "22001");
            return ValueTask.FromResult(result);
        }
    }
}
