using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// v6 system-lookups, dynamic-fields (on the change form), report-builder/saved/scheduled reports and system-branding. Real host and owned
// PostgreSQL; synthetic people and FICTIONAL content only. AUTHORED; execution DEFERRED (no Docker in this session).
public sealed partial class DirectoryWorkspaceTests
{
    private const string ConfigWhy = "FICTIONAL recorded reason";
    private static string[] DefinitionPermissions => [TenantDefinitionPolicy.ReadPermission, TenantDefinitionPolicy.DraftPermission, TenantDefinitionPolicy.ApprovePermission];

    private async Task<TenantDefinitionDto> PublishDefinition(HttpClient c, IServiceProvider services, string kind, string code, TenantDefinitionContent content)
    {
        HseActor(services, Guid.NewGuid(), [.. DefinitionPermissions]); await Token(c);
        var draft = await RiskOk<TenantDefinitionDto>(await Send(c, "tenant-definitions", new TenantDefinitionCommand(Guid.NewGuid(), kind, code, null, content)));
        HseActor(services, Guid.NewGuid(), [.. DefinitionPermissions]); await Token(c);
        return await RiskOk<TenantDefinitionDto>(await Send(c, $"tenant-definitions/{draft.Id}/decision", new TenantDefinitionDecisionCommand(draft.Version, draft.Hash, "PUBLISH", ConfigWhy, null)));
    }

    [Fact]
    [Trait("Requirement", "CONFIG-REPORTS")]
    public async Task A_code_list_is_published_by_another_person_and_a_used_code_is_only_made_inactive()
    {
        var impact = new SyntheticMocImpact(); await using var host = MocHost(impact); using var c = Client(host);
        Guid author = Guid.NewGuid(), approver = Guid.NewGuid();
        async Task As(Guid actor, params string[] permissions) { HseActor(host.Services, actor, permissions); await Token(c); }
        await As(author, "hse.moc.read"); Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/tenant-definitions?kind=LOOKUP_LIST", Ct)).StatusCode);
        await As(author, DefinitionPermissions);
        var empty = await RiskOk<TenantDefinitionDto>(await Send(c, "tenant-definitions", new TenantDefinitionCommand(Guid.NewGuid(), TenantDefinitionPolicy.LookupList, "FIC_PRIORITY", null, new(null, [], []))));
        Assert.Equal(["name", "items"], empty.Missing);
        // Field-path errors, not a generic refusal.
        var bad = await Send(c, "tenant-definitions", new TenantDefinitionCommand(Guid.NewGuid(), TenantDefinitionPolicy.LookupList, "FIC_OTHER", null, new("x", [new("bad code", "x", true, 1)], [])));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal("invalid_code", JsonDocument.Parse(await bad.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("errors").GetProperty("items[0].code")[0].GetString());
        TenantDefinitionContent list = new("FICTIONAL priority", [new("LOW", "FICTIONAL low", true, 1), new("HIGH", "FICTIONAL high", true, 2)], []);
        var draft = await RiskOk<TenantDefinitionDto>(await Send(c, "tenant-definitions", new TenantDefinitionCommand(empty.Id, TenantDefinitionPolicy.LookupList, "FIC_PRIORITY", empty.Version, list)));
        await AssertCode(await Send(c, $"tenant-definitions/{draft.Id}/decision", new TenantDefinitionDecisionCommand(draft.Version, draft.Hash, "PUBLISH", ConfigWhy, null)), HttpStatusCode.Forbidden, "separation_of_duties");
        await As(approver, DefinitionPermissions);
        var published = await RiskOk<TenantDefinitionDto>(await Send(c, $"tenant-definitions/{draft.Id}/decision", new TenantDefinitionDecisionCommand(draft.Version, draft.Hash, "PUBLISH", ConfigWhy, null)));
        Assert.Equal(("PUBLISHED", true), (published.State, published.InForce));

        // A change form field uses the list; a change record stores HIGH.
        await PublishDefinition(c, host.Services, TenantDefinitionPolicy.FieldSet, TenantDefinitionPolicy.Moc, new(null, [],
            [new("fic_priority", "FICTIONAL priority", TenantDefinitionPolicy.Lookup, true, "FIC_PRIORITY", 1, true, null)]));
        string[] permissions = [.. RiskPermissions, .. MocPermissions]; await As(author, permissions);
        var change = await RiskOk<MocDto>(await Send(c, MocPath(), new MocCreateCommand(Guid.NewGuid(), MocNumber(), MocPlan(null))));
        var values = $"dynamic-field-values/MOC/{change.Id}?vesselId={SeedVessel.Id}";
        var form = (await c.GetFromJsonAsync<DynamicFieldValuesDto>("/api/v1/" + values, Ct))!;
        Assert.Equal(["extra_field:fic_priority"], form.Missing); Assert.True(form.Editable);
        var refused = await Send(c, values, new DynamicFieldValuesCommand(null, new() { ["fic_priority"] = "MEDIUM" }), update: true);
        Assert.Equal("unknown_code", JsonDocument.Parse(await refused.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("errors").GetProperty("values.fic_priority")[0].GetString());
        var saved = await RiskOk<DynamicFieldValuesDto>(await Send(c, values, new DynamicFieldValuesCommand(null, new() { ["fic_priority"] = "HIGH" }), update: true));
        Assert.Empty(saved.Missing);

        // HIGH is used: a new revision may make it inactive but may not drop it.
        await As(author, DefinitionPermissions);
        await AssertCode(await Send(c, "tenant-definitions", new TenantDefinitionCommand(Guid.NewGuid(), TenantDefinitionPolicy.LookupList, "FIC_PRIORITY", null, list with { Items = [list.Items[0]] })),
            HttpStatusCode.Conflict, "value_in_use");
        var inactive = await RiskOk<TenantDefinitionDto>(await Send(c, "tenant-definitions", new TenantDefinitionCommand(Guid.NewGuid(), TenantDefinitionPolicy.LookupList, "FIC_PRIORITY", null,
            list with { Items = [list.Items[0], list.Items[1] with { Active = false }] })));
        Assert.Equal(["HIGH"], inactive.InUse);
        await As(approver, DefinitionPermissions);
        var second = await RiskOk<TenantDefinitionDto>(await Send(c, $"tenant-definitions/{inactive.Id}/decision", new TenantDefinitionDecisionCommand(inactive.Version, inactive.Hash, "PUBLISH", ConfigWhy, null)));
        Assert.Equal(2L, second.Revision);
        var all = (await c.GetFromJsonAsync<TenantDefinitionListDto>("/api/v1/tenant-definitions?kind=LOOKUP_LIST", Ct))!;
        Assert.Equal("SUPERSEDED", all.Items.Single(r => r.Id == published.Id).State);
        Assert.Contains(all.SystemLists, s => s.Code == "SYS_MOC_TYPES");

        // The stored record keeps its inactive code and its old meaning.
        await As(author, permissions);
        Assert.Equal("HIGH", (await c.GetFromJsonAsync<DynamicFieldValuesDto>("/api/v1/" + values, Ct))!.Values["fic_priority"]);
        await using var db = Db(); var id = published.Id;
        // Raw SQL on purpose: the trigger refuses a rewrite without the application.
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""UPDATE config."TenantDefinitions" SET "ContentJson"='changed' WHERE "Id"={id}""", Ct));
        Assert.DoesNotContain("FICTIONAL", JsonSerializer.Serialize(await db.AuditEvents.Where(e => e.ResourceId == id || e.ResourceId == change.Id).ToArrayAsync(Ct)));
    }

    [Fact]
    [Trait("Requirement", "CONFIG-REPORTS")]
    public async Task A_missing_required_added_field_blocks_the_change_submission_but_not_its_draft()
    {
        var impact = new SyntheticMocImpact(); await using var host = MocHost(impact); using var c = Client(host);
        var (risk, _) = await ApprovedRisk(c, host.Services, Guid.NewGuid(), Guid.NewGuid());
        await PublishDefinition(c, host.Services, TenantDefinitionPolicy.FieldSet, TenantDefinitionPolicy.Moc, new(null, [],
            [new("fic_cost", "FICTIONAL cost", TenantDefinitionPolicy.Number, true, null, 1, true, null), new("fic_note", "FICTIONAL note", TenantDefinitionPolicy.Text, false, null, 2, true, null)]));
        var author = Guid.NewGuid(); HseActor(host.Services, author, [.. RiskPermissions, .. MocPermissions]); await Token(c);
        var draft = await RiskOk<MocDto>(await Send(c, MocPath(), new MocCreateCommand(Guid.NewGuid(), MocNumber(), MocPlan(risk.Id))));
        Assert.Contains("extra_field:fic_cost", draft.Missing);
        var response = await Send(c, MocPath($"/{draft.Id}/submit"), new MocSubmitCommand(draft.Version, draft.Hash, ConfigWhy));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Contains("extra_field:fic_cost", (await response.Content.ReadFromJsonAsync<RiskFailure>(Ct))!.Missing);
        var values = $"dynamic-field-values/MOC/{draft.Id}?vesselId={SeedVessel.Id}";
        await AssertCode(await Send(c, values, new DynamicFieldValuesCommand(null, new() { ["fic_cost"] = "12,5" }), update: true), HttpStatusCode.BadRequest, "validation_failed");
        await RiskOk<DynamicFieldValuesDto>(await Send(c, values, new DynamicFieldValuesCommand(null, new() { ["fic_cost"] = "1250.50" }), update: true));
        var ready = await c.GetFromJsonAsync<MocDto>("/api/v1/" + MocPath($"/{draft.Id}"), Ct);
        Assert.DoesNotContain("extra_field:fic_cost", ready!.Missing);
        var submitted = await RiskOk<MocDto>(await Send(c, MocPath($"/{draft.Id}/submit"), new MocSubmitCommand(ready.Version, ready.Hash, ConfigWhy)));
        Assert.Equal("IN_REVIEW", submitted.State);
        // After the submission the added fields are closed like the plan.
        var closed = (await c.GetFromJsonAsync<DynamicFieldValuesDto>("/api/v1/" + values, Ct))!;
        Assert.False(closed.Editable);
        await AssertCode(await Send(c, values, new DynamicFieldValuesCommand(closed.Version, new() { ["fic_note"] = "x" }), update: true), HttpStatusCode.Conflict, "invalid_state");
        // A reader without the change rights reads no values.
        HseActor(host.Services, Guid.NewGuid(), "hse.risk.read"); await Token(c);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/" + values, Ct)).StatusCode);
    }

    [Fact]
    [Trait("Requirement", "CONFIG-REPORTS")]
    public async Task A_saved_report_is_evaluated_with_the_readers_rights_shared_by_role_and_scheduled_into_the_ready_box()
    {
        await using var host = Host(); using var c = Client(host);
        Guid owner = Guid.NewGuid(), other = Guid.NewGuid();
        // HseActor only replaces the hse./defect./... rights; the rights granted here would otherwise stay with the next person.
        string[] granted = ["certificate.read", StandardReports.ExportPermission, TenantDefinitionPolicy.ReadPermission, TenantDefinitionPolicy.DraftPermission];
        async Task As(Guid actor, params string[] permissions)
        {
            var settings = host.Services.GetRequiredService<FederationSettings>();
            settings.Memberships[0] = settings.Memberships[0] with { Permissions = [.. settings.Memberships[0].Permissions.Where(p => !granted.Contains(p))] };
            HseActor(host.Services, actor, permissions); await Token(c);
        }
        await As(owner, "certificate.read", StandardReports.ExportPermission, TenantDefinitionPolicy.ReadPermission, TenantDefinitionPolicy.DraftPermission);
        var center = (await c.GetFromJsonAsync<ReportCenterDto>("/api/v1/reporting/definitions", Ct))!;
        Assert.Contains(center.Sources, s => s.Id == StandardReports.CertificateDates);
        Assert.Equal("IN_APP_ONLY", center.Delivery);
        var bad = await Send(c, "reporting/definitions", new ReportDefinitionCommand(Guid.NewGuid(), null, "FICTIONAL", StandardReports.CertificateDates, new(["nope"], null, null, null), []));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var saved = await RiskOk<ReportDefinitionDto>(await Send(c, "reporting/definitions", new ReportDefinitionCommand(Guid.NewGuid(), null, "FICTIONAL expiry by vessel",
            StandardReports.CertificateDates, new(["vesselCode", "expiryDate"], null, 365, "vesselCode"), ["master"])));
        Assert.True(saved.Mine); Assert.Equal(["master"], saved.SharedRoles);
        var result = (await c.GetFromJsonAsync<ReportDesignResultDto>($"/api/v1/reporting/definitions/{saved.Id}/result", Ct))!;
        Assert.True(result.Grouped); Assert.Equal(["vesselCode", "count"], result.Columns);
        var csv = await c.GetAsync($"/api/v1/reporting/definitions/{saved.Id}/export?format=csv", Ct);
        Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
        var xlsx = await c.GetAsync($"/api/v1/reporting/definitions/{saved.Id}/export?format=xlsx", Ct);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", xlsx.Content.Headers.ContentType!.MediaType);
        // UAT4-XLSX-HEADERS-20261207: the workbook header row carries the screen's column names in the request language, not the technical keys.
        var turkish = ImportWorkbook.Parse(await (await c.GetAsync($"/api/v1/reporting/definitions/{saved.Id}/export?format=xlsx&lang=tr", Ct)).Content.ReadAsByteArrayAsync(Ct));
        Assert.Equal(["Gemi kodu", "Kayıt sayısı"], turkish.Headers);
        Assert.Equal(["Vessel code", "Number of records"], ImportWorkbook.Parse(await xlsx.Content.ReadAsByteArrayAsync(Ct)).Headers);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync($"/api/v1/reporting/definitions/{saved.Id}/export?format=xlsx&lang=t%3Dr", Ct)).StatusCode);

        // Another person without the certificate right does not see the private definition, nor the source.
        await As(other);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/v1/reporting/definitions/{saved.Id}/result", Ct)).StatusCode);
        await AssertCode(await Send(c, "reporting/definitions", new ReportDefinitionCommand(saved.Id, saved.Version, "x", StandardReports.CertificateDates, new(["vesselCode"], null, null, null), [])),
            HttpStatusCode.UnprocessableEntity, "report_source_unavailable");
        // Sharing needs the tenant configuration right.
        await AssertCode(await Send(c, "reporting/definitions", new ReportDefinitionCommand(Guid.NewGuid(), null, "FICTIONAL fleet", StandardReports.FleetInventory, new(["vesselCode"], null, null, null), ["master"])),
            HttpStatusCode.Forbidden, "permission_denied");

        // A schedule produces into the owner's box only when the owner asks for due runs.
        await As(owner, "certificate.read", StandardReports.ExportPermission, TenantDefinitionPolicy.ReadPermission, TenantDefinitionPolicy.DraftPermission);
        var scheduled = await RiskOk<ReportDefinitionDto>(await Send(c, "reporting/definitions/schedules", new ReportScheduleCommand(Guid.NewGuid(), saved.Id, null, "DAILY", 0, null, null, true)));
        Assert.True(scheduled.Schedule!.NextRunAt > DateTimeOffset.UtcNow);
        var manual = await RiskOk<ReportRunDetailDto>(await Send(c, $"reporting/definitions/{saved.Id}/runs", new ReportRunCommand(Guid.NewGuid())));
        Assert.Equal(("MANUAL", "READY"), (manual.Run.Trigger, manual.Run.State));
        var inbox = (await c.GetFromJsonAsync<ReportInboxDto>("/api/v1/reporting/inbox", Ct))!;
        Assert.Equal((0, manual.Run.Id), (inbox.DueRuns, inbox.Items[0].Id));
        await As(other);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/v1/reporting/inbox/{manual.Run.Id}", Ct)).StatusCode);
    }

    [Fact]
    [Trait("Requirement", "CONFIG-REPORTS")]
    public async Task A_due_schedule_is_produced_once_into_the_owners_box_and_archiving_the_report_stops_it()
    {
        // Server time is the only clock: the schedule becomes due when the server day passes, not when a client says so.
        var clock = new MembershipClock(DateTimeOffset.UtcNow);
        await using var host = Host().WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(clock))); using var c = Client(host);
        Guid owner = Guid.NewGuid(), other = Guid.NewGuid();
        string[] rights = ["certificate.read", StandardReports.ExportPermission, TenantDefinitionPolicy.ReadPermission, TenantDefinitionPolicy.DraftPermission];
        async Task As(Guid actor, params string[] permissions)
        {
            var settings = host.Services.GetRequiredService<FederationSettings>();
            settings.Memberships[0] = settings.Memberships[0] with { Permissions = [.. settings.Memberships[0].Permissions.Where(p => !rights.Contains(p))] };
            HseActor(host.Services, actor, permissions); await Token(c);
        }
        await As(owner, rights);
        var saved = await RiskOk<ReportDefinitionDto>(await Send(c, "reporting/definitions", new ReportDefinitionCommand(Guid.NewGuid(), null, "FICTIONAL expiry list",
            StandardReports.CertificateDates, new(["vesselCode", "expiryDate"], null, null, null), [])));
        var scheduled = await RiskOk<ReportDefinitionDto>(await Send(c, "reporting/definitions/schedules", new ReportScheduleCommand(Guid.NewGuid(), saved.Id, null, "DAILY", 0, null, null, true)));
        var due = scheduled.Schedule!.NextRunAt;
        Assert.True(due > clock.Now);

        // Nothing is due yet: the request produces nothing.
        var early = await RiskOk<ReportInboxDto>(await Send(c, "reporting/inbox/due", new ReportRunCommand(Guid.NewGuid())));
        Assert.Equal(0, early.DueRuns); Assert.Empty(early.Items);

        // Two server days later one occurrence is due; missed ones are not back-filled.
        clock.Now = clock.Now.AddDays(2); await Token(c);
        Assert.Equal(1, (await c.GetFromJsonAsync<ReportInboxDto>("/api/v1/reporting/inbox", Ct))!.DueRuns);
        var produced = await RiskOk<ReportInboxDto>(await Send(c, "reporting/inbox/due", new ReportRunCommand(Guid.NewGuid())));
        var run = Assert.Single(produced.Items);
        Assert.Equal((ReportDesignPolicy.Scheduled, ReportDesignPolicy.Ready, due, saved.Id), (run.Trigger, run.State, run.DueAt!.Value, run.DefinitionId));
        Assert.Equal(0, produced.DueRuns);
        var center = (await c.GetFromJsonAsync<ReportCenterDto>("/api/v1/reporting/definitions", Ct))!.Definitions.Single(d => d.Id == saved.Id);
        Assert.True(center.Schedule!.NextRunAt > clock.Now); Assert.NotNull(center.Schedule.LastRunAt);
        // Asking again produces nothing new.
        Assert.Single((await RiskOk<ReportInboxDto>(await Send(c, "reporting/inbox/due", new ReportRunCommand(Guid.NewGuid())))).Items);

        // Only the owner archives; an archived report is no longer produced on schedule and keeps its stored run.
        await As(other, rights);
        await AssertCode(await Send(c, $"reporting/definitions/{saved.Id}/archive", new ReportArchiveCommand(center.Version)), HttpStatusCode.NotFound, "resource_not_found");
        await As(owner, rights);
        await AssertCode(await Send(c, $"reporting/definitions/{saved.Id}/archive", new ReportArchiveCommand(center.Version + 1u)), HttpStatusCode.Conflict, "version_conflict");
        var archived = await RiskOk<ReportDefinitionDto>(await Send(c, $"reporting/definitions/{saved.Id}/archive", new ReportArchiveCommand(center.Version)));
        Assert.Equal((ReportDesignPolicy.Archived, false), (archived.State, archived.Schedule!.Active));
        Assert.True(archived.Revision > center.Revision);
        await AssertCode(await Send(c, $"reporting/definitions/{saved.Id}/archive", new ReportArchiveCommand(archived.Version)), HttpStatusCode.Conflict, "invalid_state");
        clock.Now = clock.Now.AddDays(2); await Token(c);
        var after = await RiskOk<ReportInboxDto>(await Send(c, "reporting/inbox/due", new ReportRunCommand(Guid.NewGuid())));
        Assert.Equal((0, run.Id), (after.DueRuns, Assert.Single(after.Items).Id));
    }

    [Fact]
    [Trait("Requirement", "CONFIG-REPORTS")]
    public async Task Tenant_branding_is_read_by_every_member_and_written_with_the_configuration_right()
    {
        await using var host = Host(); using var c = Client(host);
        HseActor(host.Services, Guid.NewGuid()); await Token(c);
        var empty = (await c.GetFromJsonAsync<TenantBrandingDto>("/api/v1/tenant-branding", Ct))!;
        Assert.Equal((false, "harbor", "NONE", false), (empty.Configured, empty.Palette, empty.LogoState, empty.CanEdit));
        Assert.Equal((128 * 1024, 240, 64, 64), (empty.LogoLimits!.MaxBytes, empty.LogoLimits.WideWidth, empty.LogoLimits.WideHeight, empty.LogoLimits.Square));
        await AssertCode(await Send(c, "tenant-branding", new TenantBrandingCommand(null, "FICTIONAL Denizcilik", "FD", "ocean", "dark")), HttpStatusCode.Forbidden, "permission_denied");
        HseActor(host.Services, Guid.NewGuid(), TenantDefinitionPolicy.ReadPermission, TenantDefinitionPolicy.DraftPermission); await Token(c);
        await AssertCode(await Send(c, "tenant-branding", new TenantBrandingCommand(null, "FICTIONAL Denizcilik", "<svg>", "#ff0000", "dark")), HttpStatusCode.BadRequest, "validation_failed");
        var saved = await RiskOk<TenantBrandingDto>(await Send(c, "tenant-branding", new TenantBrandingCommand(null, "FICTIONAL Denizcilik", "fd", "ocean", "dark")));
        Assert.Equal((true, "FD", "ocean", 1L), (saved.Configured, saved.ShortName, saved.Palette, saved.Revision));
        await AssertCode(await Send(c, "tenant-branding", new TenantBrandingCommand(null, "x", "X", "ocean", "dark")), HttpStatusCode.Conflict, "version_conflict");
        // UXF-04: the saved name is read back on the next request (shell after a reload).
        var reread = (await c.GetFromJsonAsync<TenantBrandingDto>("/api/v1/tenant-branding", Ct))!;
        Assert.Equal(("FICTIONAL Denizcilik", "FD", 1L), (reread.DisplayName, reread.ShortName, reread.Revision));
        // UXF-04: a logo is a PNG/JPEG typed by its bytes; an SVG is refused, a PNG is kept and served nosniff.
        await AssertCode(await Send(c, "tenant-branding/logo", new TenantLogoCommand(saved.Version!.Value, Convert.ToBase64String("<svg xmlns='http://www.w3.org/2000/svg'/>"u8.ToArray()))), HttpStatusCode.BadRequest, "validation_failed");
        var withLogo = await RiskOk<TenantBrandingDto>(await Send(c, "tenant-branding/logo", new TenantLogoCommand(saved.Version!.Value, Convert.ToBase64String(TenantLogoPolicyTests.Png(240, 64)))));
        Assert.Equal(("PRESENT", 240, 64, 2L), (withLogo.LogoState, withLogo.Logo!.Width, withLogo.Logo.Height, withLogo.Revision));
        using var image = await c.GetAsync(withLogo.Logo.Url, Ct);
        Assert.Equal(("image/png", "nosniff"), (image.Content.Headers.ContentType!.MediaType, image.Headers.GetValues("X-Content-Type-Options").Single()));
        var removed = await RiskOk<TenantBrandingDto>(await Send(c, "tenant-branding/logo", new TenantLogoCommand(withLogo.Version!.Value, null)));
        Assert.Equal(("NONE", "FICTIONAL Denizcilik"), (removed.LogoState, removed.DisplayName));
    }
}
