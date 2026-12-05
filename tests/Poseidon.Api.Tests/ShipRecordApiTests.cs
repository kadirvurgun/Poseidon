using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// SHIP-RECORD-BOOKS: 62.02 §4-5, 62.01 §13-14, 60.01 paragraph:305-307 and 342-345, 59.03 paragraph:75-118. Real host and owned
// PostgreSQL; synthetic people and FICTIONAL content only. AUTHORED; execution DEFERRED (no Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private const string ShipWhy = "FICTIONAL recorded reason for the record";
    private static readonly string[] ShipRecordRights = [ShipRecordPolicy.ReadPermission, ShipRecordPolicy.WritePermission, ShipRecordPolicy.VerifyPermission];

    private async Task ShipRecordActor(HttpClient c, IServiceProvider services, Guid actor, params string[] permissions)
    {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        string[] own = [.. ShipRecordRights, ShipRecordPolicy.WelfareReadPermission, ShipRecordPolicy.WelfareWritePermission, ShipRecordPolicy.WelfareVerifyPermission, ControlledDocumentSecurityPolicy.IspsReadPermission];
        settings.Memberships[0] = m with { ActorId = actor, ActorKind = "Human", Permissions = [.. m.Permissions.Except(own), .. permissions] };
        await Token(c);
    }
    private string ShipRecordPath(string kind, string suffix = "") => $"ship-records/{kind}{suffix}?vesselId={SeedVessel.Id}";
    private static ShipFact ShipKnown(string value) => new("Known", value, null);
    private async Task<ShipRecordDto> ShipRecordOk(HttpResponseMessage response)
    {
        using (response) { Assert.Equal(HttpStatusCode.OK, response.StatusCode); return (await response.Content.ReadFromJsonAsync<ShipRecordDetailDto>(Ct))!.Record; }
    }
    private async Task ShipRecordRefused(HttpResponseMessage response, HttpStatusCode status, string code, params string[] fields)
    {
        using (response)
        {
            Assert.Equal(status, response.StatusCode); var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.Equal(code, body.GetProperty("code").GetString());
            if (fields.Length > 0) Assert.Equal(fields, body.GetProperty("missing").EnumerateArray().Select(x => x.GetString()).ToArray());
        }
    }
    private Task<HttpResponseMessage> ShipRecordStep(HttpClient c, string kind, ShipRecordDto r, string action, bool confirmed = false, string? reason = null) =>
        Send(c, ShipRecordPath(kind, $"/{r.Id}/steps"), new ShipRecordStepCommand(r.Version, action, null, reason, confirmed));

    [Fact]
    [Trait("Requirement", "SHIP-RECORD-BOOKS")]
    public async Task A_book_entry_is_written_by_one_person_and_verified_by_another_and_unknown_facts_block_the_verification()
    {
        await using var host = Host(); using var c = Client(host); Guid author = Guid.NewGuid(), checker = Guid.NewGuid();
        var kind = ShipRecordPolicy.Garbage; var at = DateTimeOffset.UtcNow.AddHours(-2).ToString("yyyy-MM-dd'T'HH:mm'Z'", System.Globalization.CultureInfo.InvariantCulture);
        await ShipRecordActor(c, host.Services, author, ShipRecordRights);
        var list = await Read<ShipRecordListDto>(c, ShipRecordPath(kind));
        Assert.Equal(("NOT_RECORDED", true, true), (list.Book!.AcceptanceState, list.CanWrite, list.CanVerify)); Assert.NotEmpty(list.Fields);

        // A draft may be incomplete; the submission names what is missing.
        var id = Guid.NewGuid();
        var draft = await ShipRecordOk(await Send(c, ShipRecordPath(kind), new ShipRecordSaveCommand(id, null, new(new() { ["operation"] = ShipKnown("GARBAGE_HANDOVER") }, []))));
        Assert.Equal(ShipRecordPolicy.Draft, draft.State); Assert.Contains("start_time", draft.Missing); Assert.Contains("amounts", draft.Missing);
        await ShipRecordRefused(await ShipRecordStep(c, kind, draft, ShipRecordPolicy.Submit, confirmed: true), HttpStatusCode.UnprocessableEntity, "required_fields_missing");
        // A tank that does not exist is refused by its field name.
        var ghost = new DailyReferencePin("equipment", Guid.NewGuid(), 1).Token;
        await ShipRecordRefused(await Send(c, ShipRecordPath(kind), new ShipRecordSaveCommand(id, draft.Version, new(draft.Content.Fields, [new(ghost, null, "1", "m3", ShipRecordPolicy.Measured)]))),
            HttpStatusCode.UnprocessableEntity, "linked_resource_unavailable", ShipRecordPolicy.TankField);

        var fields = new Dictionary<string, ShipFact>
        {
            ["operation"] = ShipKnown("GARBAGE_HANDOVER"), ["start_time"] = ShipKnown(at), ["end_time"] = ShipKnown(at), ["position"] = ShipKnown("FICTIONAL berth 4"),
            ["method"] = ShipKnown("FICTIONAL reception facility"), ["officer"] = new("Unknown", null, "FICTIONAL officer not yet named")
        };
        var complete = await ShipRecordOk(await Send(c, ShipRecordPath(kind), new ShipRecordSaveCommand(id, draft.Version, new(fields, [new(null, "FICTIONAL plastics", "0.5", "m3", ShipRecordPolicy.Measured)]))));
        Assert.Empty(complete.Missing); Assert.Equal(["officer"], complete.Unknowns); Assert.Equal(("0.5", "m3"), (complete.Total!.Quantity, complete.Total.Unit));
        var submitted = await ShipRecordOk(await ShipRecordStep(c, kind, complete, ShipRecordPolicy.Submit, confirmed: true));
        Assert.Equal(ShipRecordPolicy.Submitted, submitted.State); Assert.DoesNotContain(ShipRecordPolicy.Verify, submitted.Actions);
        // The author may not decide, even with the right to verify.
        await ShipRecordRefused(await ShipRecordStep(c, kind, submitted, ShipRecordPolicy.Verify, confirmed: true), HttpStatusCode.Forbidden, "separation_of_duties");

        await ShipRecordActor(c, host.Services, checker, ShipRecordRights);
        Assert.Contains(ShipRecordPolicy.Verify, (await Read<ShipRecordDetailDto>(c, ShipRecordPath(kind, $"/{id}"))).Record.Actions);
        // UNKNOWN never becomes verified: the book entry is returned or closed as not conclusive instead.
        await ShipRecordRefused(await ShipRecordStep(c, kind, submitted, ShipRecordPolicy.Verify, confirmed: true), HttpStatusCode.UnprocessableEntity, "record_facts_unknown", "officer");
        var returned = await ShipRecordOk(await ShipRecordStep(c, kind, submitted, ShipRecordPolicy.Return, reason: ShipWhy));
        Assert.Equal(ShipRecordPolicy.Returned, returned.State);

        // After a return the author submits again; every version stays in the history.
        await ShipRecordActor(c, host.Services, author, ShipRecordRights);
        var again = await ShipRecordOk(await ShipRecordStep(c, kind, returned, ShipRecordPolicy.Submit, confirmed: true));
        Assert.Equal(ShipRecordPolicy.Submitted, again.State);
        await using var db = Db();
        Assert.Equal(5, await db.ShipRecordRevisions.CountAsync(r => r.RecordId == id, Ct));
        Assert.Empty(await db.ShipRecordEntries.Where(e => e.RecordId == id).ToArrayAsync(Ct));
        // Raw SQL on purpose: the trigger refuses a rewrite of the history without the application.
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""UPDATE ship."ShipRecordRevisions" SET "Reason"='changed' WHERE "RecordId"={id}""", Ct));
        Assert.DoesNotContain("FICTIONAL", JsonSerializer.Serialize(await db.AuditEvents.Where(e => e.ResourceId == id).ToArrayAsync(Ct)));
    }

    [Fact]
    [Trait("Requirement", "SHIP-RECORD-BOOKS")]
    public async Task A_load_line_record_is_verified_by_another_person_and_shown_on_its_command_screen()
    {
        await using var host = Host(); using var c = Client(host); Guid author = Guid.NewGuid(), checker = Guid.NewGuid();
        var kind = ShipRecordPolicy.LoadLine; var at = DateTimeOffset.UtcNow.AddHours(-1).ToString("yyyy-MM-dd'T'HH:mm'Z'", System.Globalization.CultureInfo.InvariantCulture);
        await ShipRecordActor(c, host.Services, author, ShipRecordRights);
        var fields = new Dictionary<string, ShipFact>
        {
            ["observed_at"] = ShipKnown(at), ["summer_freeboard"] = ShipKnown("2100"), ["summer_draft"] = ShipKnown("9.5"), ["draft_forward"] = ShipKnown("8.1"), ["draft_aft"] = ShipKnown("8.4"),
            ["zone"] = ShipKnown("FICTIONAL summer zone"), ["seasonal_mark"] = ShipKnown("S"), ["marks_visible"] = ShipKnown("YES"), ["closures"] = ShipKnown("EFFECTIVE_REPORTED"),
            ["freeing_ports"] = ShipKnown("CLEAR"), ["officer"] = new("Unknown", null, "FICTIONAL officer not recorded")
        };
        var saved = await ShipRecordOk(await Send(c, ShipRecordPath(kind), new ShipRecordSaveCommand(Guid.NewGuid(), null, new(fields, []))));
        Assert.Equal("READY", saved.ComponentResult);
        var submitted = await ShipRecordOk(await ShipRecordStep(c, kind, saved, ShipRecordPolicy.Submit, confirmed: true));
        await ShipRecordActor(c, host.Services, checker, ShipRecordRights);
        var verified = await ShipRecordOk(await ShipRecordStep(c, kind, submitted, ShipRecordPolicy.Verify, confirmed: true));
        Assert.Equal((ShipRecordPolicy.Verified, (long?)verified.Revision), (verified.State, verified.AcceptedRevision));

        var screen = await Command(c, "loadline-control", SeedVessel.Id);
        var row = Assert.Single(PlatformSection(screen, "loadline_measurement").Rows, r => r.SourceId == saved.Id);
        Assert.Equal(("ShipRecord", ShipRecordPolicy.Verified, $"/app/loadline-control?vessel={SeedVessel.Id}"), (row.Kind, row.State, row.Href));
        Assert.Contains(new CommandRowFact("loadline_result", "READY"), row.Facts);
        Assert.DoesNotContain("FICTIONAL", JsonSerializer.Serialize(screen));
    }

    [Fact]
    [Trait("Requirement", "SHIP-RECORD-BOOKS")]
    public async Task Security_records_stay_behind_the_isps_right_in_lists_screens_and_links()
    {
        await using var host = Host(); using var c = Client(host); Guid officer = Guid.NewGuid(), reader = Guid.NewGuid();
        var kind = ShipRecordPolicy.Security; var at = DateTimeOffset.UtcNow.AddHours(-1).ToString("yyyy-MM-dd'T'HH:mm'Z'", System.Globalization.CultureInfo.InvariantCulture);
        await ShipRecordActor(c, host.Services, officer, [.. ShipRecordRights, ControlledDocumentSecurityPolicy.IspsReadPermission]);
        var saved = await ShipRecordOk(await Send(c, ShipRecordPath(kind), new ShipRecordSaveCommand(Guid.NewGuid(), null, new(new() { ["reported_at"] = ShipKnown(at), ["security_level"] = ShipKnown("1") }, []))));
        Assert.Contains(PlatformSection(await Command(c, "isps-security", SeedVessel.Id), "security_records").Rows, r => r.SourceId == saved.Id);

        // Record rights without the ISPS right: no list, no record, no row, no count and no link option.
        await ShipRecordActor(c, host.Services, reader, ShipRecordRights);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/" + ShipRecordPath(kind), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/" + ShipRecordPath(kind, $"/{saved.Id}"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(c, ShipRecordPath(kind), new ShipRecordSaveCommand(Guid.NewGuid(), null, ShipRecordContent.Empty))).StatusCode);
        var screen = await Command(c, "isps-security", SeedVessel.Id);
        Assert.DoesNotContain("security_records", screen.Sections.Select(s => s.Key));
        Assert.DoesNotContain(saved.Id.ToString(), JsonSerializer.Serialize(screen), StringComparison.OrdinalIgnoreCase);
        // The other books stay readable for the same person.
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/v1/" + ShipRecordPath(ShipRecordPolicy.OilOne), Ct)).StatusCode);
    }
}
