using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// SHIP-RECORD-BOOKS: 62.02 §4-5, 62.01 §13-14, 60.01 paragraph:305-307 and 342-345, 59.03 paragraph:75-118. Real host and owned
// PostgreSQL; synthetic people and FICTIONAL content only. AUTHORED; execution DEFERRED (no Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private const string ShipWhy = "FICTIONAL recorded reason for the record";
    private static readonly string[] ShipRecordRights = [ShipRecordPolicy.ReadPermission, ShipRecordPolicy.WritePermission, ShipRecordPolicy.VerifyPermission];

    private Task ShipRecordActor(HttpClient c, IServiceProvider services, Guid actor, params string[] permissions) => ShipRecordAccount(c, services, actor, "Human", permissions);
    private async Task ShipRecordAccount(HttpClient c, IServiceProvider services, Guid actor, string actorKind, params string[] permissions)
    {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        string[] own = [.. ShipRecordRights, ShipRecordPolicy.WelfareReadPermission, ShipRecordPolicy.WelfareWritePermission, ShipRecordPolicy.WelfareVerifyPermission, ShipRecordPolicy.AcceptanceVerifyPermission,
            ControlledDocumentSecurityPolicy.IspsReadPermission, "reporting.run.export", "certificate.read"];
        settings.Memberships[0] = m with { ActorId = actor, ActorKind = actorKind, Permissions = [.. m.Permissions.Except(own), .. permissions] };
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
    private Task<HttpResponseMessage> ShipRecordStep(HttpClient c, string kind, ShipRecordDto r, string action, bool confirmed = false, string? reason = null, string? cause = null) =>
        Send(c, ShipRecordPath(kind, $"/{r.Id}/steps"), new ShipRecordStepCommand(r.Version, action, cause, reason, confirmed));
    private static string ShipAt(double hours) => DateTimeOffset.UtcNow.AddHours(hours).ToString("yyyy-MM-dd'T'HH:mm'Z'", System.Globalization.CultureInfo.InvariantCulture);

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
        // The checker is offered a return or a not conclusive close, never a verification over an unknown fact.
        var offered = (await Read<ShipRecordDetailDto>(c, ShipRecordPath(kind, $"/{id}"))).Record.Actions;
        Assert.DoesNotContain(ShipRecordPolicy.Verify, offered); Assert.Contains(ShipRecordPolicy.Return, offered); Assert.Contains(ShipRecordPolicy.MarkInconclusive, offered);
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

    // QA H1 and M1, 62.01 paragraph:340-341: a result belongs to the verified version in force only; READY needs an approved comparison method, a draft above the mark stops.
    [Fact]
    [Trait("Requirement", "SHIP-RECORD-BOOKS")]
    public async Task A_load_line_record_is_verified_by_another_person_and_shown_on_its_command_screen()
    {
        await using var host = Host(); using var c = Client(host); Guid author = Guid.NewGuid(), checker = Guid.NewGuid();
        var kind = ShipRecordPolicy.LoadLine;
        await OpenRule(c, host.Services, CompanyRulePolicy.LoadLineMethods);
        await ShipRecordActor(c, host.Services, author, ShipRecordRights);
        var method = Assert.Single((await Choices(c, kind, ShipRecordPolicy.ComparisonMethod)).Items).Token;
        Dictionary<string, ShipFact> fields(string forward, string aft, bool approved, string mark = "S") => new()
        {
            ["observed_at"] = ShipKnown(ShipAt(-1)), ["summer_freeboard"] = ShipKnown("2100"), ["summer_draft"] = ShipKnown("9.5"), ["draft_forward"] = ShipKnown(forward), ["draft_aft"] = ShipKnown(aft),
            ["zone"] = ShipKnown("FICTIONAL summer zone"), ["seasonal_mark"] = ShipKnown(mark), ["marks_visible"] = ShipKnown("YES"), ["closures"] = ShipKnown("EFFECTIVE_REPORTED"),
            ["freeing_ports"] = ShipKnown("CLEAR"), ["officer"] = new("Unknown", null, "FICTIONAL officer not recorded"),
            [ShipRecordPolicy.ComparisonMethod] = approved ? ShipKnown(method) : new("Unknown", null, "FICTIONAL no approved method")
        };
        async Task<ShipRecordDto> verified(Dictionary<string, ShipFact> content)
        {
            await ShipRecordActor(c, host.Services, author, ShipRecordRights);
            var saved = await ShipRecordOk(await Send(c, ShipRecordPath(kind), new ShipRecordSaveCommand(Guid.NewGuid(), null, new(content, []))));
            // A draft has no result: nothing was verified yet.
            Assert.Null(saved.ComponentResult);
            var submitted = await ShipRecordOk(await ShipRecordStep(c, kind, saved, ShipRecordPolicy.Submit, confirmed: true));
            Assert.Null(submitted.ComponentResult);
            await ShipRecordActor(c, host.Services, checker, ShipRecordRights);
            var done = await ShipRecordOk(await ShipRecordStep(c, kind, submitted, ShipRecordPolicy.Verify, confirmed: true));
            Assert.Equal((ShipRecordPolicy.Verified, (long?)done.Revision), (done.State, done.AcceptedRevision));
            return done;
        }
        var ready = await verified(fields("8.1", "8.4", true));
        Assert.Equal("READY", ready.ComponentResult);
        // The QA case: drafts 10.2 and 10.4 over a summer draft of 9.5 stop, with or without a method.
        Assert.Equal("NO_GO", (await verified(fields("10.2", "10.4", true))).ComponentResult);
        Assert.Equal("NO_GO", (await verified(fields("10.2", "10.4", false))).ComponentResult);
        // Without an approved method nothing is compared.
        var unknown = await verified(fields("8.1", "8.4", false));
        Assert.Equal("UNKNOWN", unknown.ComponentResult);

        // Re-review 3: a winter mark is compared with its own seasonal draft; without it the result is unknown, never ready against the summer draft.
        Assert.Equal("UNKNOWN", (await verified(fields("8.1", "8.4", true, "W"))).ComponentResult);
        Assert.Equal("READY", (await verified(new(fields("8.1", "8.4", true, "W")) { ["seasonal_draft"] = ShipKnown("9.3") })).ComponentResult);
        Assert.Equal("NO_GO", (await verified(new(fields("8.1", "8.4", true, "W")) { ["seasonal_draft"] = ShipKnown("8.3") })).ComponentResult);

        // Re-review 1, 62.02 paragraph:264: while a correction is open current use is on hold. The result in force is UNKNOWN, before and after
        // the drafts 10.2 and 10.4 are saved; the verified version stays readable as the version in force.
        await ShipRecordActor(c, host.Services, author, ShipRecordRights);
        var correcting = await ShipRecordOk(await ShipRecordStep(c, kind, ready, ShipRecordPolicy.Correct, reason: ShipWhy));
        Assert.Equal((ShipRecordPolicy.Draft, "UNKNOWN", (long?)ready.Revision), (correcting.State, correcting.ComponentResult, correcting.AcceptedRevision));
        Assert.Equal("8.1", correcting.Accepted!.Fields["draft_forward"].Value);
        var changed = await ShipRecordOk(await Send(c, ShipRecordPath(kind), new ShipRecordSaveCommand(ready.Id, correcting.Version, new(fields("10.2", "10.4", true), []))));
        Assert.Equal(("UNKNOWN", "8.1"), (changed.ComponentResult, changed.Accepted!.Fields["draft_forward"].Value));
        var submitted = await ShipRecordOk(await ShipRecordStep(c, kind, changed, ShipRecordPolicy.Submit, confirmed: true));
        Assert.Equal("UNKNOWN", submitted.ComponentResult);
        // A requested retraction holds the result too.
        var other = await verified(fields("8.1", "8.4", true));
        await ShipRecordActor(c, host.Services, author, ShipRecordRights);
        var retracting = await ShipRecordOk(await ShipRecordStep(c, kind, other, ShipRecordPolicy.Retract, reason: ShipWhy, cause: "DUPLICATE"));
        Assert.Equal((ShipRecordPolicy.RetractionRequested, "UNKNOWN"), (retracting.State, retracting.ComponentResult));
        var still = await verified(fields("8.1", "8.4", true));
        Assert.Equal("READY", still.ComponentResult);

        // The command screen shows the same result in force as the record screen.
        await ShipRecordActor(c, host.Services, checker, ShipRecordRights);
        var screen = await Command(c, "loadline-control", SeedVessel.Id);
        CommandRow Row(Guid id) => Assert.Single(PlatformSection(screen, "loadline_measurement").Rows, r => r.SourceId == id);
        var row = Row(unknown.Id);
        Assert.Equal(("ShipRecord", ShipRecordPolicy.Verified, $"/app/loadline-control?vessel={SeedVessel.Id}"), (row.Kind, row.State, row.Href));
        Assert.Contains(new CommandRowFact("loadline_result", "UNKNOWN"), row.Facts);
        Assert.Contains(new CommandRowFact("loadline_result", "READY"), Row(still.Id).Facts);
        Assert.Contains(new CommandRowFact("loadline_result", "UNKNOWN"), Row(ready.Id).Facts);
        Assert.Contains(new CommandRowFact("loadline_result", "UNKNOWN"), Row(other.Id).Facts);
        Assert.DoesNotContain("FICTIONAL", JsonSerializer.Serialize(screen));

        // Re-review 2: a later list version that changes the method's text replaces it; a record verified under the old method stays readable
        // and verifiable, but its result is UNKNOWN on both screens. A list that is withdrawn has the same effect.
        await ShipRecordActor(c, host.Services, author, ShipRecordRights);
        var pending = await ShipRecordOk(await Send(c, ShipRecordPath(kind), new ShipRecordSaveCommand(Guid.NewGuid(), null, new(fields("8.1", "8.4", true), []))));
        pending = await ShipRecordOk(await ShipRecordStep(c, kind, pending, ShipRecordPolicy.Submit, confirmed: true));
        var example = CompanyRuleFixtures.Example(CompanyRulePolicy.LoadLineMethods);
        await OpenRule(c, host.Services, CompanyRulePolicy.LoadLineMethods, example with { Items = [.. example.Items.Select(i => i with { Text = i.Text + " FICTIONAL revised" })] });
        await ShipRecordActor(c, host.Services, checker, ShipRecordRights);
        Assert.Equal("UNKNOWN", (await Read<ShipRecordDetailDto>(c, ShipRecordPath(kind, $"/{still.Id}"))).Record.ComponentResult);
        Assert.Contains(new CommandRowFact("loadline_result", "UNKNOWN"), Assert.Single(PlatformSection(await Command(c, "loadline-control", SeedVessel.Id), "loadline_measurement").Rows, r => r.SourceId == still.Id).Facts);
        // A record submitted under the replaced method can still be verified, as UNKNOWN.
        var late = await ShipRecordOk(await ShipRecordStep(c, kind, pending, ShipRecordPolicy.Verify, confirmed: true));
        Assert.Equal((ShipRecordPolicy.Verified, "UNKNOWN"), (late.State, late.ComponentResult));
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

        // Record rights without the ISPS right: no list, no record, no row, no count and no link option. The screen opens on its certificates.
        await ShipRecordActor(c, host.Services, reader, [.. ShipRecordRights, "certificate.read"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/" + ShipRecordPath(kind), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/" + ShipRecordPath(kind, $"/{saved.Id}"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(c, ShipRecordPath(kind), new ShipRecordSaveCommand(Guid.NewGuid(), null, ShipRecordContent.Empty))).StatusCode);
        var screen = await Command(c, "isps-security", SeedVessel.Id);
        Assert.DoesNotContain("security_records", screen.Sections.Select(s => s.Key));
        Assert.DoesNotContain(saved.Id.ToString(), JsonSerializer.Serialize(screen), StringComparison.OrdinalIgnoreCase);
        // The other books stay readable for the same person.
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/v1/" + ShipRecordPath(ShipRecordPolicy.OilOne), Ct)).StatusCode);
    }

    // QA tests: a verified book entry becomes a line; a disputed quantity is not verified; the author does not sign; a correction and an accepted
    // retraction are new lines; only the requester takes a retraction request back; the export keeps formulas out, unknown values unknown and the period.
    [Fact]
    [Trait("Requirement", "SHIP-RECORD-BOOKS")]
    public async Task Verified_book_entries_become_signed_lines_and_the_export_keeps_the_period_and_the_unknowns()
    {
        await using var host = OfficerHost(); using var c = Client(host); Guid author = Guid.NewGuid(), checker = Guid.NewGuid();
        var kind = ShipRecordPolicy.Garbage; var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var (assignment, revision) = await DeclareOfficer(host.Services, c, today.AddDays(-1), today.AddDays(2));
        var officer = new DailyReferencePin("crew-assignment", assignment, revision).Token;
        await ShipRecordActor(c, host.Services, author, [.. ShipRecordRights, "reporting.run.export"]);
        Dictionary<string, ShipFact> fields() => new()
        {
            ["operation"] = ShipKnown("GARBAGE_HANDOVER"), ["start_time"] = ShipKnown(ShipAt(-2)), ["end_time"] = ShipKnown(ShipAt(-1)), ["position"] = ShipKnown("FICTIONAL berth 4"),
            ["position_lat"] = ShipKnown("-12.5"), ["position_lon"] = ShipKnown("29.25"), ["method"] = ShipKnown("=1+1"), ["officer"] = ShipKnown(officer),
            ["record_book_no"] = new("Unknown", null, "FICTIONAL page number not read")
        };
        ShipAmount part(string quality) => new(null, "FICTIONAL plastics", "0.5", "m3", quality);
        var id = Guid.NewGuid();
        var disputed = await ShipRecordOk(await Send(c, ShipRecordPath(kind), new ShipRecordSaveCommand(id, null, new(fields(), [part(ShipRecordPolicy.Disputed)]))));
        Assert.Null(disputed.Total); Assert.Equal("DISPUTED_PART", disputed.TotalGap);
        var submitted = await ShipRecordOk(await ShipRecordStep(c, kind, disputed, ShipRecordPolicy.Submit, confirmed: true));
        await ShipRecordActor(c, host.Services, checker, ShipRecordRights);
        await ShipRecordRefused(await ShipRecordStep(c, kind, submitted, ShipRecordPolicy.Verify, confirmed: true), HttpStatusCode.UnprocessableEntity, "record_facts_unknown", "amounts");
        var returned = await ShipRecordOk(await ShipRecordStep(c, kind, submitted, ShipRecordPolicy.Return, reason: ShipWhy));

        await ShipRecordActor(c, host.Services, author, [.. ShipRecordRights, "reporting.run.export"]);
        var measured = await ShipRecordOk(await Send(c, ShipRecordPath(kind), new ShipRecordSaveCommand(id, returned.Version, new(fields(), [part(ShipRecordPolicy.Measured)]))));
        submitted = await ShipRecordOk(await ShipRecordStep(c, kind, measured, ShipRecordPolicy.Submit, confirmed: true));
        await ShipRecordActor(c, host.Services, checker, ShipRecordRights);
        var verified = await ShipRecordOk(await ShipRecordStep(c, kind, submitted, ShipRecordPolicy.Verify, confirmed: true));
        var line = Assert.Single(verified.Entries); Assert.Equal((1L, ShipRecordPolicy.Original, (long?)null), (line.Sequence, line.EntryKind, line.CorrectsSequence));
        Assert.Contains(ShipRecordPolicy.SignPage, verified.Actions);

        // The author does not sign a line of a record they wrote; the checker does.
        await ShipRecordActor(c, host.Services, author, [.. ShipRecordRights, "reporting.run.export"]);
        Assert.DoesNotContain(ShipRecordPolicy.SignPage, (await Read<ShipRecordDetailDto>(c, ShipRecordPath(kind, $"/{id}"))).Record.Actions);
        await ShipRecordRefused(await ShipRecordStep(c, kind, verified, ShipRecordPolicy.SignPage, confirmed: true), HttpStatusCode.Forbidden, "separation_of_duties");
        await ShipRecordActor(c, host.Services, checker, ShipRecordRights);
        var signed = await ShipRecordOk(await ShipRecordStep(c, kind, verified, ShipRecordPolicy.SignPage, confirmed: true));
        Assert.NotNull(Assert.Single(signed.Entries).SignedAt);
        Assert.Equal((1L, 1L), ((await Read<ShipRecordListDto>(c, ShipRecordPath(kind))).Book!.Lines, (await Read<ShipRecordListDto>(c, ShipRecordPath(kind))).Book!.SignedLines));

        // A correction is a new line that names the line it replaces.
        await ShipRecordActor(c, host.Services, author, [.. ShipRecordRights, "reporting.run.export"]);
        var correcting = await ShipRecordOk(await ShipRecordStep(c, kind, signed, ShipRecordPolicy.Correct, reason: ShipWhy));
        var corrected = await ShipRecordOk(await Send(c, ShipRecordPath(kind), new ShipRecordSaveCommand(id, correcting.Version, new(fields(), [part(ShipRecordPolicy.Measured) with { Quantity = "0.6" }]))));
        submitted = await ShipRecordOk(await ShipRecordStep(c, kind, corrected, ShipRecordPolicy.Submit, confirmed: true));
        await ShipRecordActor(c, host.Services, checker, ShipRecordRights);
        verified = await ShipRecordOk(await ShipRecordStep(c, kind, submitted, ShipRecordPolicy.Verify, confirmed: true));
        Assert.Equal((ShipRecordPolicy.Correction, (long?)1), (verified.Entries[^1].EntryKind, verified.Entries[^1].CorrectsSequence));

        // Only the person who asked for a retraction takes the request back; another person decides it, and the decision is a retraction line.
        await ShipRecordActor(c, host.Services, author, [.. ShipRecordRights, "reporting.run.export"]);
        var requested = await ShipRecordOk(await ShipRecordStep(c, kind, verified, ShipRecordPolicy.Retract, reason: ShipWhy, cause: "DUPLICATE"));
        await ShipRecordActor(c, host.Services, checker, ShipRecordRights);
        var seen = (await Read<ShipRecordDetailDto>(c, ShipRecordPath(kind, $"/{id}"))).Record;
        Assert.DoesNotContain(ShipRecordPolicy.Recall, seen.Actions); Assert.Contains(ShipRecordPolicy.AcceptRetraction, seen.Actions);
        await ShipRecordRefused(await ShipRecordStep(c, kind, requested, ShipRecordPolicy.Recall), HttpStatusCode.Forbidden, "permission_denied");
        var retracted = await ShipRecordOk(await ShipRecordStep(c, kind, requested, ShipRecordPolicy.AcceptRetraction, reason: ShipWhy));
        Assert.Equal((ShipRecordPolicy.Retracted, ShipRecordPolicy.RetractionNotice, 3), (retracted.State, retracted.Entries[^1].EntryKind, retracted.Entries.Length));
        await using (var db = Db()) Assert.All(await db.ShipRecordEntries.Where(e => e.RecordId == id).ToArrayAsync(Ct), e => Assert.Null(e.AcceptanceId));

        // The export: every line with the acceptance it was written under, no formula, unknown as UNKNOWN with its reason, negative numbers as numbers.
        await ShipRecordActor(c, host.Services, author, [.. ShipRecordRights, "reporting.run.export"]);
        async Task<string> export(string period)
        {
            using var response = await c.GetAsync("/api/v1/" + ShipRecordPath(kind, "/export") + period, Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode); return await response.Content.ReadAsStringAsync(Ct);
        }
        var day = today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var csv = await export($"&from={day}&to={day}");
        var rows = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries); Assert.Equal(4, rows.Length);
        Assert.All(rows.Skip(1), r => Assert.StartsWith("\"COMPANY RECORD - FLAG ACCEPTANCE NOT RECORDED\"", r.TrimStart('\uFEFF'), StringComparison.Ordinal));
        Assert.Contains("\"'=1+1\"", csv, StringComparison.Ordinal); Assert.DoesNotContain(",\"=1+1\"", csv, StringComparison.Ordinal);
        Assert.Contains("\"UNKNOWN: FICTIONAL page number not read\"", csv, StringComparison.Ordinal);
        Assert.Contains(",\"-12.5\",", csv, StringComparison.Ordinal);
        // A period after the lines holds none of them; an inverted period is refused, not exported.
        var later = today.AddDays(1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Single((await export($"&from={later}")).Split("\r\n", StringSplitOptions.RemoveEmptyEntries));
        using (var bad = await c.GetAsync("/api/v1/" + ShipRecordPath(kind, "/export") + $"&from={later}&to={day}", Ct)) Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
    }

    // QA M4, M6, L2, M5: no AI or service account writes; the acceptance of a book has its own right; a key is bound to its book; raw SQL cannot forge a verification.
    [Fact]
    [Trait("Requirement", "SHIP-RECORD-BOOKS")]
    public async Task Only_people_write_the_acceptance_has_its_own_right_and_the_head_cannot_be_forged()
    {
        await using var host = Host(); using var c = Client(host); Guid robot = Guid.NewGuid(), author = Guid.NewGuid(), checker = Guid.NewGuid();
        var kind = ShipRecordPolicy.Garbage; var draft = new ShipRecordContent(new() { ["operation"] = ShipKnown("GARBAGE_HANDOVER") }, []);
        foreach (var actorKind in new[] { "AI", "Service" })
        {
            await ShipRecordAccount(c, host.Services, robot, actorKind, ShipRecordRights);
            Assert.False((await Read<ShipRecordListDto>(c, ShipRecordPath(kind))).CanWrite);
            await ShipRecordRefused(await Send(c, ShipRecordPath(kind), new ShipRecordSaveCommand(Guid.NewGuid(), null, draft)), HttpStatusCode.Forbidden, "permission_denied");
        }

        await ShipRecordActor(c, host.Services, author, ShipRecordRights);
        var key = Guid.NewGuid().ToString(); var command = new ShipRecordSaveCommand(Guid.NewGuid(), null, draft);
        var saved = await ShipRecordOk(await Send(c, ShipRecordPath(kind), command, key));
        // The same key and body sent to another book is another command, not a repeat.
        await ShipRecordRefused(await Send(c, ShipRecordPath(ShipRecordPolicy.OilOne), command, key), HttpStatusCode.Conflict, "idempotency_key_reused");
        // A recorded AI account cannot recall, withdraw or retract either: every author step needs a person.
        await ShipRecordAccount(c, host.Services, author, "AI", ShipRecordRights);
        await ShipRecordRefused(await ShipRecordStep(c, kind, saved, ShipRecordPolicy.Withdraw, reason: ShipWhy), HttpStatusCode.Forbidden, "permission_denied");

        // The generic verify right does not decide the acceptance of an electronic book.
        await ShipRecordActor(c, host.Services, checker, ShipRecordRights);
        Assert.False((await Read<ShipRecordListDto>(c, ShipRecordPath(ShipRecordPolicy.Acceptance))).CanVerify);
        await ShipRecordRefused(await Send(c, ShipRecordPath(ShipRecordPolicy.Acceptance, $"/{Guid.NewGuid()}/steps"), new ShipRecordStepCommand(1, ShipRecordPolicy.Verify, null, null, true)),
            HttpStatusCode.Forbidden, "permission_denied");
        await ShipRecordActor(c, host.Services, checker, [.. ShipRecordRights, ShipRecordPolicy.AcceptanceVerifyPermission]);
        Assert.True((await Read<ShipRecordListDto>(c, ShipRecordPath(ShipRecordPolicy.Acceptance))).CanVerify);

        // Raw SQL on purpose: the head cannot claim a verification its history does not hold.
        await using var db = Db();
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync(
            $"""UPDATE ship."ShipRecords" SET "State"='VERIFIED', "Revision"="Revision"+1, "AcceptedRevision"="Revision"+1 WHERE "Id"={saved.Id}""", Ct));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""UPDATE ship."ShipRecords" SET "AcceptedRevision"=1 WHERE "Id"={saved.Id}""", Ct));
        var head = await db.ShipRecords.AsNoTracking().SingleAsync(r => r.Id == saved.Id, Ct);
        Assert.Equal((ShipRecordPolicy.Draft, (long?)null), (head.State, head.AcceptedRevision));
    }
}
