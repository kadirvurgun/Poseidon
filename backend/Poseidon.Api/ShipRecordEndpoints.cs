using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ShipRecordSaveCommand([property: JsonRequired] Guid Id, uint? ExpectedVersion, [property: JsonRequired] ShipRecordContent Content);
// Confirmed: the person read the record and stands for the statement. Needed to submit, to verify and to sign.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ShipRecordStepCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Action, string? Cause, string? Reason, [property: JsonRequired] bool Confirmed);

public sealed record ShipRecordTotalDto(string Quantity, string Unit);
public sealed record ShipRecordEntryDto(long Sequence, string EntryKind, long? CorrectsSequence, long Revision, string Hash, DateTimeOffset PostedAt, bool PostedByYou, DateTimeOffset? SignedAt, bool SignedByYou);
// Content is the version somebody works on; Accepted is the verified version in force, when it is an older one.
public sealed record ShipRecordDto(Guid Id, string Kind, long Revision, uint Version, string State, string? Category, DateTimeOffset? OccurredAt, ShipRecordContent Content, ShipRecordTotalDto? Total, string? ComponentResult,
    long? AcceptedRevision, ShipRecordContent? Accepted, string[] Missing, string[] Unknowns, string[] Actions, bool CanEdit, DateTimeOffset SavedAt, ShipRecordEntryDto[] Entries);
public sealed record ShipRecordHistoryDto(long Revision, string Action, string State, string? Cause, string? Reason, ShipRecordContent Content, bool ActorIsYou, DateTimeOffset SavedAt);
// Id is the record id at the top, as every command answer names the record it wrote.
public sealed record ShipRecordDetailDto(Guid Id, ShipRecordDto Record, ShipRecordHistoryDto[] History);
// AcceptanceState: NOT_RECORDED | RECORDED_BY_COMPANY. The second one is the company's own verified record of a document; the product approves no book.
public sealed record ShipBookDto(string AcceptanceState, string? AcceptedBy, string? AcceptanceDocument, string? Conditions, DateOnly? AcceptedFrom, DateOnly? AcceptedUntil, long Lines, long SignedLines, DateTimeOffset? LastSignedAt);
public sealed record ShipRecordListDto(Guid VesselId, string Kind, ShipRecordField[] Fields, ShipRecordDto[] Items, bool HasMore, bool CanWrite, bool CanVerify, bool CanExport, ShipBookDto? Book);

// SHIP-RECORD-BOOKS: one module for every statement the ship keeps about itself. The kind decides the fields, the rights and whether verified records become lines of a book.
public static class ShipRecordEndpoints
{
    private const string ReadAction = "ShipRecordRead", Command = "ShipRecordCommand", ExportAction = "ShipRecordExport", Route = "/api/v1/ship-records/{kind}";
    internal const int Page = 25, MaxExport = 5000, MaxHistory = 200;

    internal static bool Reads(TrustedActor? a, string kind) => a?.CanRead == true && a.Permissions.Contains(ShipRecordPolicy.IsWelfare(kind) ? ShipRecordPolicy.WelfareReadPermission : ShipRecordPolicy.ReadPermission) &&
        // Security records have the same wall as security documents, for every read, write, decision, link and count.
        (kind != ShipRecordPolicy.Security || ControlledDocumentEndpoints.Isps(a));
    internal static bool Writes(TrustedActor? a, string kind, Guid vessel) => Reads(a, kind) && a!.HasWriteAttribution && a.CanEditVessel(vessel) &&
        a.Permissions.Contains(ShipRecordPolicy.IsWelfare(kind) ? ShipRecordPolicy.WelfareWritePermission : ShipRecordPolicy.WritePermission);
    private static bool Verifies(HttpContext h, TrustedActor? a, string kind) => Reads(a, kind) && a!.HasWriteAttribution &&
        a.Permissions.Contains(ShipRecordPolicy.IsWelfare(kind) ? ShipRecordPolicy.WelfareVerifyPermission : ShipRecordPolicy.VerifyPermission) && CertificateRenewalEndpoints.Human(h, a);
    private static bool Exports(TrustedActor? a, string kind) => ShipRecordPolicy.IsBook(kind) && Reads(a, kind) && a!.Permissions.Contains("reporting.run.export");
    private static bool May(HttpContext h, TrustedActor? a, string kind, Guid vessel, string action) => ShipRecordPolicy.DecisionActions.Contains(action) || action == ShipRecordPolicy.SignPage ? Verifies(h, a, kind) :
        Writes(a, kind, vessel) && (action != ShipRecordPolicy.Submit || CertificateRenewalEndpoints.Human(h, a!));

    public static void MapShipRecords(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup(Route).RequireAuthorization("DirectoryRead");
        g.MapGet("", (string kind, HttpContext h, PoseidonDbContext db) => List(kind, h, db)).WithName("ShipRecordList").Produces<ShipRecordListDto>();
        g.MapGet("/{id:guid}", (string kind, Guid id, HttpContext h, PoseidonDbContext db) => Detail(kind, id, h, db)).WithName("ShipRecordRead").Produces<ShipRecordDetailDto>();
        g.MapGet("/export", (string kind, HttpContext h, PoseidonDbContext db) => Export(kind, h, db)).WithName("ShipRecordExport").Produces(200, contentType: "text/csv");
        g.MapPost("", (string kind, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<ShipRecordSaveCommand>(h, db, "ShipRecordSave", Command, true, null, null,
                (a, v) => ShipRecordPolicy.Kinds.Contains(kind) && Writes(a, kind, v!.Value), c => c.Id, c => Save(h, kind, c), Fresh(h, kind)))
            .WithName("ShipRecordSave").Accepts<ShipRecordSaveCommand>("application/json").Produces<ShipRecordDetailDto>().Produces<RiskFailure>(422);
        g.MapPost("/{id:guid}/steps", (string kind, Guid id, HttpContext h, PoseidonDbContext db) =>
        {
            // Before the body is read any right on the record is enough; afterwards the right of exactly this step, also at the last check before the commit.
            string? action = null;
            return RiskCommands.Run<ShipRecordStepCommand>(h, db, "ShipRecordStep", Command, true, id, null,
                (a, v) => ShipRecordPolicy.Kinds.Contains(kind) && (action == null ? Writes(a, kind, v!.Value) || Verifies(h, a, kind) : May(h, a, kind, v!.Value, action)), _ => id,
                c => { action = c.Command.Action; return Step(h, kind, c); }, Fresh(h, kind));
        }).WithName("ShipRecordStep").Accepts<ShipRecordStepCommand>("application/json").Produces<ShipRecordDetailDto>().Produces<RiskFailure>(422);
    }

    private static DailyReferenceContext Links(PoseidonDbContext db, TrustedActor a, Guid vessel, string kind, ShipRecordContent c, DateTimeOffset now) => new(db, a, vessel, kind, now, ShipRecordPolicy.Values(kind, c, now));
    // The first link that cannot be used, by its field name. Tanks are one link per amount.
    private static async Task<string?> Broken(HttpContext h, DailyReferenceContext links, ShipRecordContent c, CancellationToken ct)
    {
        var registry = DailyOperationsEndpoints.References(h);
        if (await registry.BrokenLink(links, ct) is { } field) return field;
        return await registry.BrokenLink(links, c.Amounts.Where(a => a.TankId != null).Select(a => (ShipRecordPolicy.TankField, a.TankId!)), ct);
    }

    private static async Task<RiskOutcome> Save(HttpContext h, string kind, RiskContext<ShipRecordSaveCommand> c)
    {
        var cmd = c.Command; var vessel = c.Vessel!.Value;
        if (cmd.Id == Guid.Empty) return RiskOutcome.Fail(400, "invalid_request");
        if (ShipRecordPolicy.Invalid(kind, cmd.Content, c.Now) is { Length: > 0 } bad) return RiskOutcome.Fail(400, "validation_failed", bad);
        var json = ShipRecordPolicy.Write(cmd.Content); if (json.Length > ShipRecordPolicy.MaxJson) return RiskOutcome.Fail(400, "validation_failed", ["content"]);
        // A record of another vessel or another book is not found here, whoever asks.
        var row = await c.Db.ShipRecords.SingleOrDefaultAsync(r => r.Id == cmd.Id, c.Ct);
        if (row != null && (row.VesselId != vessel || row.Kind != kind)) return RiskOutcome.Fail(404, "resource_not_found");
        if (row == null ? cmd.ExpectedVersion != null : row.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (row != null && !ShipRecordPolicy.Editable(row.State)) return RiskOutcome.Fail(409, "invalid_state");
        var before = row == null ? ShipRecordContent.Empty : ShipRecordPolicy.Read(row.ContentJson);
        var links = Links(c.Db, c.Actor, vessel, kind, cmd.Content, c.Now); var registry = DailyOperationsEndpoints.References(h);
        var refused = await registry.RefusedLink(links, links.Fields!, ShipRecordPolicy.Values(kind, before, c.Now), c.Ct);
        foreach (var tank in cmd.Content.Amounts.Where(a => a.TankId != null && before.Amounts.All(b => b.TankId != a.TankId)))
            if (refused == null && (await registry.Describe(links, ShipRecordPolicy.TankField, new("Known", tank.TankId), c.Ct)).State != "Current") refused = ShipRecordPolicy.TankField;
        if (refused != null) return RiskOutcome.Fail(422, "linked_resource_unavailable", [refused]);
        if (row == null) c.Db.ShipRecords.Add(row = new() { TenantId = c.Actor.TenantId, Id = cmd.Id, VesselId = vessel, Kind = kind, Revision = 0 });
        Set(row, json, cmd.Content);
        await Append(c.Db, row, ShipRecordPolicy.Save, ShipRecordPolicy.Draft, null, null, c.Actor.Id, c.Now, c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }
    private static void Set(ShipRecord row, string json, ShipRecordContent content)
    {
        row.ContentJson = json; row.Hash = RegisterStorage.Hash(json); row.Category = ShipRecordPolicy.Category(row.Kind, content); row.OccurredAt = ShipRecordPolicy.OccurredAt(row.Kind, content);
    }
    private static async Task Append(PoseidonDbContext db, ShipRecord row, string action, string state, string? cause, string? reason, Guid actor, DateTimeOffset now, CancellationToken ct)
    {
        row.Revision++; row.State = state; row.SavedAt = now;
        if (ShipRecordPolicy.AuthorActions.Contains(action)) row.AuthorsJson = RiskCommands.WithAuthor(row.AuthorsJson, actor);
        if (action == ShipRecordPolicy.Verify) row.AcceptedRevision = row.Revision;
        db.ShipRecordRevisions.Add(new() { TenantId = row.TenantId, RecordId = row.Id, VesselId = row.VesselId, Revision = row.Revision, State = state, Action = action, ContentJson = row.ContentJson, Hash = row.Hash, Cause = cause, Reason = reason, ActorId = actor, SavedAt = now });
        await db.SaveChangesAsync(ct);
    }

    private static async Task<RiskOutcome> Step(HttpContext h, string kind, RiskContext<ShipRecordStepCommand> c)
    {
        var cmd = c.Command; var vessel = c.Vessel!.Value;
        if (!ShipRecordPolicy.Steps.Contains(cmd.Action) || (cmd.Action == ShipRecordPolicy.Retract ? !ShipRecordPolicy.Causes.Contains(cmd.Cause) : cmd.Cause != null) ||
            (ShipRecordPolicy.NeedsReason(cmd.Action) ? !RiskPolicy.Reason(cmd.Reason) : cmd.Reason != null) || cmd.Action is ShipRecordPolicy.Submit or ShipRecordPolicy.Verify or ShipRecordPolicy.SignPage && !cmd.Confirmed) return RiskOutcome.Fail(400, "invalid_request");
        if (!May(h, c.Actor, kind, vessel, cmd.Action)) return RiskOutcome.Fail(403, "permission_denied");
        var row = await c.Db.ShipRecords.SingleOrDefaultAsync(r => r.VesselId == vessel && r.Kind == kind && r.Id == c.RouteId, c.Ct);
        if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (row.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (cmd.Action == ShipRecordPolicy.SignPage) return await Sign(c, row);
        if (ShipRecordPolicy.Next(row.State, row.AcceptedRevision != null, cmd.Action) is not { } next) return RiskOutcome.Fail(409, "invalid_state");
        if (ShipRecordPolicy.DecisionActions.Contains(cmd.Action) && RiskCommands.AuthorIds(row.AuthorsJson).Contains(c.Actor.Id)) return RiskOutcome.Fail(403, "separation_of_duties");
        var content = ShipRecordPolicy.Read(row.ContentJson);
        if (cmd.Action is ShipRecordPolicy.Submit or ShipRecordPolicy.Verify)
        {
            if (ShipRecordPolicy.Open(kind, content) is { Length: > 0 } open) return RiskOutcome.Fail(422, "required_fields_missing", open);
            if (cmd.Action == ShipRecordPolicy.Verify && ShipRecordPolicy.Unknowns(kind, content) is { Length: > 0 } unknown) return RiskOutcome.Fail(422, "record_facts_unknown", unknown);
            // The links are read again in this transaction: a target that was withdrawn since is refused, a newer version of it is not.
            if (await Broken(h, Links(c.Db, c.Actor, vessel, kind, content, c.Now), content, c.Ct) is { } field) return RiskOutcome.Fail(422, "linked_resource_unavailable", [field]);
        }
        if (cmd.Action == ShipRecordPolicy.Withdraw && next == ShipRecordPolicy.Verified)
        {
            var accepted = await c.Db.ShipRecordRevisions.AsNoTracking().SingleAsync(r => r.RecordId == row.Id && r.Revision == row.AcceptedRevision, c.Ct);
            Set(row, accepted.ContentJson, ShipRecordPolicy.Read(accepted.ContentJson));
        }
        await Append(c.Db, row, cmd.Action, next, cmd.Cause, cmd.Reason, c.Actor.Id, c.Now, c.Ct);
        if (ShipRecordPolicy.IsBook(kind) && cmd.Action is ShipRecordPolicy.Verify or ShipRecordPolicy.AcceptRetraction) await Post(c, row, cmd.Action);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }
    private static async Task Post(RiskContext<ShipRecordStepCommand> c, ShipRecord row, string action)
    {
        var last = await c.Db.ShipRecordEntries.AsNoTracking().Where(e => e.VesselId == row.VesselId && e.Kind == row.Kind).OrderByDescending(e => e.Sequence).Select(e => new { e.Sequence, e.Hash }).FirstOrDefaultAsync(c.Ct);
        var earlier = await c.Db.ShipRecordEntries.AsNoTracking().Where(e => e.RecordId == row.Id).MaxAsync(e => (long?)e.Sequence, c.Ct); var sequence = (last?.Sequence ?? 0) + 1;
        var entryKind = action == ShipRecordPolicy.AcceptRetraction ? ShipRecordPolicy.RetractionNotice : earlier == null ? ShipRecordPolicy.Original : ShipRecordPolicy.Correction;
        c.Db.ShipRecordEntries.Add(new() { TenantId = row.TenantId, VesselId = row.VesselId, Kind = row.Kind, Sequence = sequence, RecordId = row.Id, Revision = row.Revision, EntryKind = entryKind, CorrectsSequence = earlier, PreviousHash = last?.Hash,
            Hash = ShipRecordPolicy.EntryHash(last?.Hash, row.Kind, sequence, entryKind, row.Id, row.Revision, row.Hash), ActorId = c.Actor.Id, PostedAt = c.Now });
        await c.Db.SaveChangesAsync(c.Ct);
    }
    // 62.02 paragraph:1419-1468: the responsible person signs all lines since the last signature. Nobody signs a line they wrote.
    private static async Task<RiskOutcome> Sign(RiskContext<ShipRecordStepCommand> c, ShipRecord row)
    {
        var entries = c.Db.ShipRecordEntries.AsNoTracking().Where(e => e.VesselId == row.VesselId && e.Kind == row.Kind);
        var last = await entries.Where(e => e.RecordId == row.Id).OrderByDescending(e => e.Sequence).FirstOrDefaultAsync(c.Ct); var signed = await Signed(c.Db, row.VesselId, row.Kind, c.Ct);
        if (last == null || last.Sequence <= signed) return RiskOutcome.Fail(409, "invalid_state");
        if (await Written(c.Db, entries, signed, c.Actor.Id).AnyAsync(s => s <= last.Sequence, c.Ct)) return RiskOutcome.Fail(403, "separation_of_duties");
        c.Db.ShipRecordPages.Add(new() { TenantId = row.TenantId, VesselId = row.VesselId, Kind = row.Kind, FromSequence = signed + 1, ToSequence = last.Sequence, LastHash = last.Hash, ActorId = c.Actor.Id, SignedAt = c.Now });
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }
    private static async Task<long> Signed(PoseidonDbContext db, Guid vessel, string kind, CancellationToken ct) => await db.ShipRecordPages.Where(p => p.VesselId == vessel && p.Kind == kind).MaxAsync(p => (long?)p.ToSequence, ct) ?? 0;
    // Unsigned lines whose record this person wrote a part of.
    private static IQueryable<long> Written(PoseidonDbContext db, IQueryable<ShipRecordEntry> entries, long signed, Guid actor)
    {
        var id = actor.ToString("D"); return entries.Where(e => e.Sequence > signed && db.ShipRecords.Any(r => r.Id == e.RecordId && r.AuthorsJson.Contains(id))).Select(e => e.Sequence);
    }

    private static async Task<ShipRecordDto[]> Rows(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid vessel, string kind, ShipRecord[] rows, CancellationToken ct)
    {
        var ids = rows.Select(r => r.Id).ToArray(); bool writes = Writes(a, kind, vessel), verifies = Verifies(h, a, kind);
        // The verified version of a record that is being corrected.
        var older = rows.Where(r => r.AcceptedRevision != null && r.State is not (ShipRecordPolicy.Verified or ShipRecordPolicy.RetractionRequested or ShipRecordPolicy.Retracted)).Select(r => r.Id).ToArray();
        var accepted = older.Length == 0 ? [] : await (from r in db.ShipRecords.AsNoTracking().Where(r => older.Contains(r.Id))
            join v in db.ShipRecordRevisions.AsNoTracking() on new { r.TenantId, r.Id, Revision = r.AcceptedRevision!.Value } equals new { v.TenantId, Id = v.RecordId, v.Revision }
            select new { v.RecordId, v.ContentJson }).ToDictionaryAsync(v => v.RecordId, v => v.ContentJson, ct);
        var entries = ShipRecordPolicy.IsBook(kind) ? await db.ShipRecordEntries.AsNoTracking().Where(e => ids.Contains(e.RecordId)).OrderBy(e => e.Sequence).ToArrayAsync(ct) : [];
        ShipRecordPage[] pages = []; long signed = 0; long? own = null;
        if (entries.Length > 0)
        {
            long first = entries.Min(e => e.Sequence), last = entries.Max(e => e.Sequence);
            pages = await db.ShipRecordPages.AsNoTracking().Where(p => p.VesselId == vessel && p.Kind == kind && p.ToSequence >= first && p.FromSequence <= last).ToArrayAsync(ct); signed = await Signed(db, vessel, kind, ct);
            if (verifies) own = await Written(db, db.ShipRecordEntries.AsNoTracking().Where(e => e.VesselId == vessel && e.Kind == kind), signed, a.Id).MinAsync(s => (long?)s, ct);
        }
        return [.. rows.Select(r =>
        {
            var content = ShipRecordPolicy.Read(r.ContentJson); var author = RiskCommands.AuthorIds(r.AuthorsJson).Contains(a.Id); var lines = entries.Where(e => e.RecordId == r.Id).ToArray(); var total = ShipRecordPolicy.Total(kind, content);
            var open = ShipRecordPolicy.Open(kind, content); var unknown = ShipRecordPolicy.Unknowns(kind, content); var last = lines.LastOrDefault()?.Sequence;
            // A step is offered only to a person for whom the command accepts it. Links are checked by the step itself.
            var actions = ShipRecordPolicy.Actions.Where(x => x != ShipRecordPolicy.Save && ShipRecordPolicy.Next(r.State, r.AcceptedRevision != null, x) != null && May(h, a, kind, vessel, x) && (!author || !ShipRecordPolicy.DecisionActions.Contains(x)) &&
                (x is not (ShipRecordPolicy.Submit or ShipRecordPolicy.Verify) || open.Length == 0) && (x != ShipRecordPolicy.Verify || unknown.Length == 0)).ToList();
            if (verifies && last > signed && !(own <= last)) actions.Add(ShipRecordPolicy.SignPage);
            return new ShipRecordDto(r.Id, r.Kind, r.Revision, r.Version, r.State, r.Category, r.OccurredAt, content, total is { } t ? new(t.Quantity, t.Unit) : null, ShipRecordPolicy.LoadLineResult(kind, content), r.AcceptedRevision,
                accepted.TryGetValue(r.Id, out var old) ? ShipRecordPolicy.Read(old) : null, open, unknown, [.. actions], writes && ShipRecordPolicy.Editable(r.State), r.SavedAt,
                [.. lines.Select(e =>
                {
                    var page = pages.SingleOrDefault(p => p.FromSequence <= e.Sequence && p.ToSequence >= e.Sequence);
                    return new ShipRecordEntryDto(e.Sequence, e.EntryKind, e.CorrectsSequence, e.Revision, e.Hash, e.PostedAt, e.ActorId == a.Id, page?.SignedAt, page != null && page.ActorId == a.Id);
                })]);
        })];
    }
    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> Fresh(HttpContext h, string kind) => async (db, a, vessel, id, ct) => await Read(h, db, a, vessel!.Value, kind, id, ct);
    private static async Task<ShipRecordDetailDto?> Read(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid vessel, string kind, Guid id, CancellationToken ct)
    {
        var row = await db.ShipRecords.AsNoTracking().SingleOrDefaultAsync(r => r.VesselId == vessel && r.Kind == kind && r.Id == id, ct); if (row == null) return null;
        var history = await db.ShipRecordRevisions.AsNoTracking().Where(r => r.RecordId == id).OrderByDescending(r => r.Revision).Take(MaxHistory).ToArrayAsync(ct);
        return new(row.Id, (await Rows(h, db, a, vessel, kind, [row], ct))[0], [.. history.Select(r => new ShipRecordHistoryDto(r.Revision, r.Action, r.State, r.Cause, r.Reason, ShipRecordPolicy.Read(r.ContentJson), r.ActorId == a.Id, r.SavedAt))]);
    }

    // What the company itself recorded about the acceptance of this book: a verified record, in force today, whose document is still in force.
    private static async Task<ShipRecordContent?> AcceptedBook(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid vessel, string kind, CancellationToken ct)
    {
        var now = RiskCommands.Now(h); var today = DateOnly.FromDateTime(now.UtcDateTime); const string acceptance = ShipRecordPolicy.Acceptance;
        var rows = await (from r in db.ShipRecords.AsNoTracking().Where(r => r.VesselId == vessel && r.Kind == acceptance && r.AcceptedRevision != null && r.State != ShipRecordPolicy.RetractionRequested && r.State != ShipRecordPolicy.Retracted)
                          join v in db.ShipRecordRevisions.AsNoTracking() on new { r.TenantId, r.Id, Revision = r.AcceptedRevision!.Value } equals new { v.TenantId, Id = v.RecordId, v.Revision }
                          orderby v.SavedAt descending, v.RecordId select v.ContentJson).ToArrayAsync(ct);
        foreach (var content in rows.Select(ShipRecordPolicy.Read))
            if (ShipRecordPolicy.Category(acceptance, content) == kind && ShipRecordPolicy.OccurredAt(acceptance, content) is { } from && DateOnly.FromDateTime(from.UtcDateTime) <= today && !(ShipRecordPolicy.Until(content) < today) &&
                await Broken(h, Links(db, a, vessel, acceptance, content, now), content, ct) == null) return content;
        return null;
    }
    private static async Task<ShipBookDto> Book(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid vessel, string kind, CancellationToken ct)
    {
        var content = await AcceptedBook(h, db, a, vessel, kind, ct); string? known(string key) => content?.Fields.GetValueOrDefault(key)?.Value;
        var lines = await db.ShipRecordEntries.Where(e => e.VesselId == vessel && e.Kind == kind).MaxAsync(e => (long?)e.Sequence, ct) ?? 0;
        var page = await db.ShipRecordPages.AsNoTracking().Where(p => p.VesselId == vessel && p.Kind == kind).OrderByDescending(p => p.ToSequence).Select(p => new { p.ToSequence, p.SignedAt }).FirstOrDefaultAsync(ct);
        return new(content == null ? "NOT_RECORDED" : "RECORDED_BY_COMPANY", known("accepted_by"), known("acceptance_document"), known("conditions"), content == null ? null : DateOnly.FromDateTime(ShipRecordPolicy.OccurredAt(ShipRecordPolicy.Acceptance, content)!.Value.UtcDateTime),
            content == null ? null : ShipRecordPolicy.Until(content), lines, page?.ToSequence ?? 0, page?.SignedAt);
    }

    private static Task<bool> Scope(PoseidonDbContext db, TrustedActor a, Guid vessel, CancellationToken ct) => RiskCommands.Vessels(db, a, vessel).AnyAsync(ct);
    private static async Task<IResult> List(string kind, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted; var q = h.Request.Query; var skip = 0;
        if (!RiskCommands.Query(h, true, out var vessel, ["state", "offset"]) || q.ContainsKey("state") && !ShipRecordPolicy.States.Contains(q["state"].ToString()) ||
            q.ContainsKey("offset") && (!int.TryParse(q["offset"], NumberStyles.None, CultureInfo.InvariantCulture, out skip) || skip > 100000)) return await RiskCommands.Fail(h, ReadAction, 400, "invalid_query");
        var a = RiskCommands.Actor(h);
        if (!ShipRecordPolicy.Kinds.Contains(kind) || !Reads(a, kind)) return await RiskCommands.Fail(h, ReadAction, 403, "permission_denied");
        if (db.TenantId != a!.TenantId || !await Scope(db, a, vessel, ct)) return await RiskCommands.Fail(h, ReadAction, 404, "resource_not_found");
        var state = q["state"].ToString();
        var rows = await db.ShipRecords.AsNoTracking().Where(r => r.VesselId == vessel && r.Kind == kind && (state == "" || r.State == state)).OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id).Skip(skip).Take(Page + 1).ToArrayAsync(ct);
        var result = new ShipRecordListDto(vessel, kind, ShipRecordPolicy.Schema(kind), await Rows(h, db, a, vessel, kind, [.. rows.Take(Page)], ct), rows.Length > Page, Writes(a, kind, vessel), Verifies(h, a, kind), Exports(a, kind),
            ShipRecordPolicy.IsBook(kind) ? await Book(h, db, a, vessel, kind, ct) : null);
        return await Answer(h, ReadAction, kind, vessel, Results.Json(result, RiskCommands.Json));
    }
    private static async Task<IResult> Detail(string kind, Guid id, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (!RiskCommands.Query(h, true, out var vessel)) return await RiskCommands.Fail(h, ReadAction, 400, "invalid_query");
        var a = RiskCommands.Actor(h);
        if (!ShipRecordPolicy.Kinds.Contains(kind) || !Reads(a, kind)) return await RiskCommands.Fail(h, ReadAction, 403, "permission_denied");
        if (db.TenantId != a!.TenantId || !await Scope(db, a, vessel, ct) || await Read(h, db, a, vessel, kind, id, ct) is not { } detail) return await RiskCommands.Fail(h, ReadAction, 404, "resource_not_found");
        return await Answer(h, ReadAction, kind, id, Results.Json(detail, RiskCommands.Json));
    }
    private static async Task<IResult> Answer(HttpContext h, string action, string kind, Guid id, IResult result)
    {
        await RiskCommands.Audit(h, action, "Success", id);
        return Reads(RiskCommands.Actor(h), kind) ? result : await RiskCommands.Fail(h, action, 403, "permission_denied", id);
    }

    private static string Stamp(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
    // The lines of one book as a company copy (62.02 paragraph:600-601). Names of linked records need the caller's own right on them.
    private static async Task<IResult> Export(string kind, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted; var q = h.Request.Query; DateOnly from = default, to = default;
        if (!RiskCommands.Query(h, true, out var vessel, ["from", "to"]) || q.ContainsKey("from") && !ShipRecordPolicy.Day(q["from"].ToString(), out from) || q.ContainsKey("to") && !ShipRecordPolicy.Day(q["to"].ToString(), out to) ||
            q.ContainsKey("from") && q.ContainsKey("to") && to < from) return await RiskCommands.Fail(h, ExportAction, 400, "invalid_query");
        var a = RiskCommands.Actor(h);
        if (!Exports(a, kind)) return await RiskCommands.Fail(h, ExportAction, 403, "permission_denied");
        if (db.TenantId != a!.TenantId || !await Scope(db, a, vessel, ct)) return await RiskCommands.Fail(h, ExportAction, 404, "resource_not_found");
        var lines = db.ShipRecordEntries.AsNoTracking().Where(e => e.VesselId == vessel && e.Kind == kind);
        if (q.ContainsKey("from")) { var first = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero); lines = lines.Where(e => e.PostedAt >= first); }
        if (q.ContainsKey("to")) { var end = new DateTimeOffset(to.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero); lines = lines.Where(e => e.PostedAt < end); }
        var rows = await (from e in lines join r in db.ShipRecordRevisions.AsNoTracking() on new { e.TenantId, e.RecordId, e.Revision } equals new { r.TenantId, r.RecordId, r.Revision }
                          orderby e.Sequence select new { Entry = e, r.ContentJson, r.Cause, r.Reason }).Take(MaxExport + 1).ToArrayAsync(ct);
        if (rows.Length > MaxExport) return await RiskCommands.Fail(h, ExportAction, 422, "record_limit_reached");
        var pages = await db.ShipRecordPages.AsNoTracking().Where(p => p.VesselId == vessel && p.Kind == kind).OrderBy(p => p.FromSequence).ToArrayAsync(ct);
        var status = await AcceptedBook(h, db, a, vessel, kind, ct) == null ? "COMPANY RECORD - FLAG ACCEPTANCE NOT RECORDED" : "COMPANY RECORD - ACCEPTANCE RECORDED BY THE COMPANY";
        var fields = ShipRecordPolicy.Schema(kind); var names = new Dictionary<(string, string), string>(); var registry = DailyOperationsEndpoints.References(h); var links = new DailyReferenceContext(db, a, vessel, kind, RiskCommands.Now(h));
        async Task<string> Name(string field, string pin)
        {
            if (names.TryGetValue((field, pin), out var known)) return known;
            var reader = registry.For(kind, field);
            return names[(field, pin)] = (reader != null && DailyReferencePin.TryParse(pin, out var p) && p.Source == reader.Source && reader.Available(a) ? await reader.Label(links, p, ct) : null) ?? "NAME NOT VISIBLE";
        }
        var table = new List<IReadOnlyList<string?>>();
        foreach (var row in rows)
        {
            var c = ShipRecordPolicy.Read(row.ContentJson); var e = row.Entry; var cells = new List<string?> { status, e.Sequence.ToString(CultureInfo.InvariantCulture), e.EntryKind, e.CorrectsSequence?.ToString(CultureInfo.InvariantCulture) ?? "", Stamp(e.PostedAt) };
            foreach (var f in fields) cells.Add(c.Fields.GetValueOrDefault(f.Key) switch
            {
                null => "", { State: "Known", Value: { } v } => f.Type == ShipRecordPolicy.Reference ? await Name(f.Key, v) : v, { Reason: var why } => "UNKNOWN" + (why == null ? "" : ": " + why)
            });
            var amounts = new List<string>();
            foreach (var x in c.Amounts) amounts.Add(ReferenceText.Join(x.TankId != null ? await Name(ShipRecordPolicy.TankField, x.TankId) : x.Name, x.Quantity ?? "UNKNOWN", x.Unit, x.Quality));
            var total = ShipRecordPolicy.Total(kind, c); var page = pages.SingleOrDefault(p => p.FromSequence <= e.Sequence && p.ToSequence >= e.Sequence);
            cells.AddRange([string.Join("; ", amounts), total?.Quantity ?? "UNKNOWN", total?.Unit ?? "", row.Cause ?? "", row.Reason ?? "", page == null ? "NOT SIGNED" : Stamp(page.SignedAt), e.PreviousHash ?? "", e.Hash]);
            table.Add(cells);
        }
        string[] columns = ["record_status", "line", "line_kind", "replaces_line", "entered_at_utc", .. fields.Select(f => f.Key), "amounts", "total", "total_unit", "retraction_cause", "reason", "page_signed_at_utc", "previous_hash", "line_hash"];
        var text = StandardReports.Csv(columns, table);
        await RiskCommands.Audit(h, ExportAction, "Success", vessel);
        if (!Exports(RiskCommands.Actor(h), kind)) return await RiskCommands.Fail(h, ExportAction, 403, "permission_denied", vessel);
        return Results.File(Encoding.UTF8.GetBytes("﻿" + text), "text/csv; charset=utf-8", $"poseidon-{kind.ToLowerInvariant().Replace('_', '-')}.csv");
    }
}
