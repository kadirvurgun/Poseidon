using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// NP-03: a new RuleKey starts a rule; a known RuleKey without an open draft starts its next revision.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DueNoticeRuleCommand([property: JsonRequired] Guid Id, [property: JsonRequired] Guid RuleKey, uint? ExpectedVersion, [property: JsonRequired] DueNoticeRuleContent Content)
{ public override string ToString() => nameof(DueNoticeRuleCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DueNoticeRuleDecisionCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string ContentHash, [property: JsonRequired] string Decision, [property: JsonRequired] string Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
// NP-07: MutedPush (reminder sources and INBOX) is optional; left out, the stored choice stays.
public sealed record NoticePreferenceCommand(uint? ExpectedVersion, [property: JsonRequired] string[] MutedInApp, [property: JsonRequired] string[] MutedEmail, string[]? MutedPush = null);

public sealed record DueNoticeRuleDto(Guid Id, Guid RuleKey, long Revision, uint Version, string State, DueNoticeRuleContent Content, string Hash, string[] Missing, Guid? ActorId, DateTimeOffset SavedAt, string Provenance,
    Guid? ApprovedBy, DateTimeOffset? ApprovedAt, string? ApprovalReason, DateTimeOffset? EndedAt, string? EndReason, bool CanEdit, bool CanApprove, bool CanWithdraw, bool Unreadable);
// Unreadable: the stored text of this version cannot be read; its content is empty and an approved one tells nobody. CalendarZone and CalendarBasis
// (COMPANY_CALENDAR, UTC_NO_CALENDAR, UTC_SEVERAL_ZONES) say which day counts as today. LastCheck: the last check on the answering server, if any.
// EmailState and CheckRunning say what this server can do, so that an approved rule never looks as if it reached somebody when it cannot.
public sealed record DueNoticeRuleListDto(DueNoticeRuleDto[] Items, string[] Sources, string[] Roles, string[] Channels, int[] SuggestedThresholds, bool CanDraft, bool CanApprove, string EmailState, bool CheckRunning,
    string CalendarZone, string CalendarBasis, DueNoticeCheckDto? LastCheck);
public sealed record NoticeDeliveryDto(Guid Id, Guid RecipientId, string[] Roles, string Channel, string State, int Attempts, DateTimeOffset? NextAttemptAt, DateTimeOffset? CompletedAt, string? ErrorCode);
// Withheld: the viewer may see that there was a reminder, but not read that record: its date, detail and step (which tells the date) are left out.
public sealed record DueNoticeEmissionDto(Guid Id, string? RuleName, long RuleRevision, string Source, string? Detail, Guid? VesselId, string? VesselName, DateOnly? DueDate, string? Step, string Level, string State, bool Mandatory,
    DateTimeOffset RaisedAt, NoticeDeliveryDto[] Deliveries, bool Withheld);
public sealed record DueNoticeVesselDto(Guid Id, string Name);
public sealed record DueNoticeEmissionPageDto(DueNoticeEmissionDto[] Items, DueNoticeVesselDto[] Vessels, int Offset, int Limit, int Total, string EmailState);
// MandatorySources: the company has a mandatory rule for them, so they stay in the app.
public sealed record NoticePreferenceDto(uint? Version, string[] MutedInApp, string[] MutedEmail, string[] Sources, string[] MandatorySources, string EmailState, bool EmailAddressConfirmed,
    string[] MutedPush, string PushState, bool PushDevice);

// Reminder rules are tenant configuration with the rights of the parameter register: config.draft enters, config.approve of another person approves,
// config.read sees the rules and what became of every reminder. Preferences belong to the signed-in person only.
public static class DueNoticeEndpoints
{
    private const string Read = "DueNoticeRead", Command = "DueNoticeCommand";
    private const int Limit = 500, Page = 50, MaxPage = 100;
    private static bool CanDraft(HttpContext h, TrustedActor? a) => ParameterEndpoints.CanWrite(a, CompanyRulePolicy.DraftPermission) && CertificateRenewalEndpoints.Human(h, a!);
    private static bool CanApprove(HttpContext h, TrustedActor? a) => ParameterEndpoints.CanWrite(a, CompanyRulePolicy.ApprovePermission) && CertificateRenewalEndpoints.Human(h, a!);

    public static void MapDueNotices(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/due-notices").RequireAuthorization("DirectoryRead");
        g.MapGet("/rules", (HttpContext h, PoseidonDbContext db) => Rules(h, db)).WithName("DueNoticeRuleList").Produces<DueNoticeRuleListDto>();
        g.MapPost("/rules", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<DueNoticeRuleCommand>(h, db, "DueNoticeRuleSave", Command, false, null, null, (a, _) => CanDraft(h, a), c => c.Id, Save, Fresh(h)))
            .WithName("DueNoticeRuleSave").Accepts<DueNoticeRuleCommand>("application/json").Produces<DueNoticeRuleDto>();
        g.MapPost("/rules/{id:guid}/decision", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<DueNoticeRuleDecisionCommand>(h, db, "DueNoticeRuleDecide", Command, false, id, null, (a, _) => CanApprove(h, a), _ => id, Decide, Fresh(h)))
            .WithName("DueNoticeRuleDecide").Accepts<DueNoticeRuleDecisionCommand>("application/json").Produces<DueNoticeRuleDto>().Produces<RiskFailure>(422);
        g.MapGet("/deliveries", (HttpContext h, PoseidonDbContext db) => Deliveries(h, db)).WithName("DueNoticeDeliveryList").Produces<DueNoticeEmissionPageDto>();
        var me = app.MapGroup("/api/v1/me/notice-preferences").RequireAuthorization("DirectoryRead");
        me.MapGet("", (HttpContext h, PoseidonDbContext db) => Preferences(h, db)).WithName("NoticePreferenceRead").Produces<NoticePreferenceDto>();
        me.MapPost("", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<NoticePreferenceCommand>(h, db, "NoticePreferenceSave", Command, false, null, null, (a, _) => InboxNoticeEndpoints.CanUse(a), _ => RiskCommands.Actor(h)?.Id,
                SavePreferences, async (d, a, _, _, ct) => await Preference(h, d, a, ct)))
            .WithName("NoticePreferenceSave").Accepts<NoticePreferenceCommand>("application/json").Produces<NoticePreferenceDto>();
    }

    internal static DueNoticeRuleContent Content(DueNoticeRule r) => JsonSerializer.Deserialize<DueNoticeRuleContent>(r.ContentJson, RiskCommands.Json) ?? throw new InvalidDataException("due_notice_rule_unavailable");
    // Null: the stored text cannot be read. One such rule never hides the others or stops their reminders.
    internal static DueNoticeRuleContent? Readable(DueNoticeRule r) => DueNoticeSources.Read(() => Content(r)) is { ThresholdDays: not null, Channels: not null } c ? c : null;
    private static readonly DueNoticeRuleContent Nothing = new(null, null, [], null, null, null, null, [], null, null);
    // The source of a rule that was approved once is fixed; when its text cannot be read, the reminders it raised still name the source.
    private static async Task<bool> OtherSource(PoseidonDbContext db, DueNoticeRule[] versions, Guid ruleKey, string? source, CancellationToken ct) =>
        versions.Where(r => r.ApprovedAt != null).Select(Readable).Any(c => c != null && c.Source != source) ||
        versions.Any(r => r.ApprovedAt != null && Readable(r) == null) && await db.DueNoticeEmissions.AnyAsync(e => e.RuleKey == ruleKey && e.Source != source, ct);
    private static string EmailState(HttpContext h) => h.RequestServices.GetServices<INoticeChannel>().Any(c => c is { Code: DueNoticePolicy.Email, Configured: true }) ? "CONFIGURED" : NoticeDeliveryPolicy.NotConfigured;

    private static async Task<RiskOutcome> Save(RiskContext<DueNoticeRuleCommand> c)
    {
        var cmd = c.Command; if (cmd.Id == Guid.Empty || cmd.RuleKey == Guid.Empty || !DueNoticePolicy.ValidDraft(cmd.Content)) return RiskOutcome.Fail(400, "invalid_request");
        // UAT QA-005: a draft rule may stay incomplete, but it has a name, or the list cannot tell it apart ("unnamed rule").
        if (!RecordIdentity.Text(cmd.Content.Name)) return RiskOutcome.Fail(422, RecordIdentity.Missing);
        var row = await c.Db.DueNoticeRules.SingleOrDefaultAsync(r => r.Id == cmd.Id, c.Ct);
        if (row == null ? cmd.ExpectedVersion != null : row.RuleKey != cmd.RuleKey || row.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (row != null && row.State != CompanyRulePolicy.Draft) return RiskOutcome.Fail(409, "invalid_state");
        if (row == null)
        {
            var earlier = await c.Db.DueNoticeRules.AsNoTracking().Where(r => r.RuleKey == cmd.RuleKey).ToArrayAsync(c.Ct);
            if (earlier.Any(r => r.State == CompanyRulePolicy.Draft)) return RiskOutcome.Fail(409, "version_conflict");
            // The raised reminders of a rule name one source; another source is another rule.
            if (await OtherSource(c.Db, earlier, cmd.RuleKey, cmd.Content.Source, c.Ct)) return RiskOutcome.Fail(409, "rule_identity_immutable");
            if (await c.Db.DueNoticeRules.CountAsync(c.Ct) >= Limit) return RiskOutcome.Fail(409, "definition_limit_reached");
            // Whoever wrote an earlier version does not approve a later one that may repeat the same text.
            row = new() { TenantId = c.Actor.TenantId, Id = cmd.Id, RuleKey = cmd.RuleKey, Revision = earlier.Select(r => r.Revision).DefaultIfEmpty(0).Max() + 1,
                AuthorsJson = JsonSerializer.Serialize(earlier.SelectMany(r => RiskCommands.AuthorIds(r.AuthorsJson)).Distinct().Order().ToArray(), RiskCommands.Json) };
            c.Db.DueNoticeRules.Add(row);
        }
        else if (await c.Db.DueNoticeRules.AsNoTracking().Where(r => r.RuleKey == cmd.RuleKey && r.ApprovedAt != null).ToArrayAsync(c.Ct) is var used && await OtherSource(c.Db, used, cmd.RuleKey, cmd.Content.Source, c.Ct))
            return RiskOutcome.Fail(409, "rule_identity_immutable");
        row.ContentJson = JsonSerializer.Serialize(cmd.Content with { ThresholdDays = [.. cmd.Content.ThresholdDays.OrderDescending()] }, RiskCommands.Json); row.AuthorsJson = RiskCommands.WithAuthor(row.AuthorsJson, c.Actor.Id);
        row.Hash = RegisterStorage.Hash(JsonSerializer.Serialize(new { row.Id, row.RuleKey, row.Revision, content = row.ContentJson }, RiskCommands.Json));
        row.ActorId = c.Actor.Id; row.SavedAt = c.Now; row.Provenance = "UserDeclaredUnverified";
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }

    private static async Task<RiskOutcome> Decide(RiskContext<DueNoticeRuleDecisionCommand> c)
    {
        var cmd = c.Command; var row = await c.Db.DueNoticeRules.SingleOrDefaultAsync(r => r.Id == c.RouteId, c.Ct); if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (row.Version != cmd.ExpectedVersion || row.Hash != cmd.ContentHash) return RiskOutcome.Fail(409, "version_conflict");
        var missing = DueNoticePolicy.Missing(Readable(row) ?? Nothing);
        if (CompanyRulePolicy.Decide(row.State, cmd.Decision, cmd.Reason, c.Actor.Id, RiskCommands.AuthorIds(row.AuthorsJson), missing) is { } failure)
            return RiskOutcome.Fail(failure switch { "invalid_request" => 400, "separation_of_duties" => 403, "rule_incomplete" => 422, _ => 409 }, failure, failure == "rule_incomplete" ? missing : null);
        if (cmd.Decision == "WITHDRAW") End(row, CompanyRulePolicy.Withdrawn);
        else
        {
            // The earlier version ends first, so that a rule never has two approved versions.
            if (await c.Db.DueNoticeRules.SingleOrDefaultAsync(r => r.RuleKey == row.RuleKey && r.State == CompanyRulePolicy.Approved, c.Ct) is { } before) { End(before, CompanyRulePolicy.Superseded); await c.Db.SaveChangesAsync(c.Ct); }
            row.State = CompanyRulePolicy.Approved; row.ApprovedBy = c.Actor.Id; row.ApprovedAt = c.Now; row.ApprovalReason = cmd.Reason;
        }
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
        void End(DueNoticeRule r, string state) { r.State = state; r.EndedBy = c.Actor.Id; r.EndedAt = c.Now; r.EndReason = cmd.Reason; }
    }

    private static DueNoticeRuleDto Dto(HttpContext h, TrustedActor a, DueNoticeRule r)
    {
        var text = Readable(r); var c = text ?? Nothing; var missing = r.State == CompanyRulePolicy.Draft ? DueNoticePolicy.Missing(c) : []; var reason = new string('x', 10); var approve = CanApprove(h, a); var authors = RiskCommands.AuthorIds(r.AuthorsJson);
        bool May(string decision) => approve && CompanyRulePolicy.Decide(r.State, decision, reason, a.Id, authors, missing) == null;
        return new(r.Id, r.RuleKey, r.Revision, r.Version, r.State, c, r.Hash, missing, r.ActorId == Guid.Empty ? null : r.ActorId, r.SavedAt, r.Provenance, r.ApprovedBy, r.ApprovedAt, r.ApprovalReason, r.EndedAt, r.EndReason,
            r.State == CompanyRulePolicy.Draft && CanDraft(h, a), May("APPROVE"), May("WITHDRAW"), text == null);
    }
    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> Fresh(HttpContext h) => async (db, a, _, id, ct) =>
        await db.DueNoticeRules.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, ct) is { } row ? Dto(h, a, row) : null;

    private static async Task<IResult> Rules(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (!RiskCommands.Query(h, false, out _)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h);
        if (!ParameterEndpoints.Can(a, CompanyRulePolicy.ReadPermission) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        var rows = await db.DueNoticeRules.AsNoTracking().OrderBy(r => r.RuleKey).ThenByDescending(r => r.Revision).Take(Limit).ToArrayAsync(h.RequestAborted);
        var day = await CompanyDay.Load(db, h.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow(), h.RequestAborted);
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(new DueNoticeRuleListDto([.. rows.Select(r => Dto(h, a, r))], DueNoticePolicy.Sources, DueNoticePolicy.Roles, DueNoticePolicy.Channels, DueNoticePolicy.SuggestedThresholds, CanDraft(h, a), CanApprove(h, a),
            EmailState(h), h.RequestServices.GetRequiredService<DueNoticeSettings>().Enabled,
            day.Zone, day.Basis, h.RequestServices.GetRequiredService<DueNoticeHealth>().Last(a.TenantId)), RiskCommands.Json);
    }

    // What became of every reminder. A person without access to the vessel does not see its reminders; addresses, record ids and links are never shown here.
    private static async Task<IResult> Deliveries(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted; var q = h.Request.Query; var offset = 0; var limit = Page; var vessel = Guid.Empty;
        if (q.Any(x => x.Value.Count != 1 || x.Key is not ("offset" or "limit" or "vesselId" or "source" or "state")) ||
            q.ContainsKey("offset") && (!int.TryParse(q["offset"], NumberStyles.None, CultureInfo.InvariantCulture, out offset) || offset > WorkflowNoticePolicy.MaxOffset) ||
            q.ContainsKey("limit") && (!int.TryParse(q["limit"], NumberStyles.None, CultureInfo.InvariantCulture, out limit) || limit is < 1 or > MaxPage) ||
            q.ContainsKey("vesselId") && !Guid.TryParseExact(q["vesselId"], "D", out vessel) ||
            q.ContainsKey("source") && !DueNoticePolicy.Sources.Contains(q["source"].ToString()) ||
            q.ContainsKey("state") && q["state"] != DueNoticePolicy.NoRecipient && !NoticeDeliveryPolicy.States.Contains(q["state"].ToString())) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h);
        if (!ParameterEndpoints.Can(a, CompanyRulePolicy.ReadPermission) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        var scope = a.Scope(db.Vessels.AsNoTracking()).Select(v => v.Id); var source = q["source"].ToString(); var state = q["state"].ToString();
        var found = db.DueNoticeEmissions.AsNoTracking().Where(e => (e.VesselId == null || scope.Contains(e.VesselId.Value)) && (vessel == Guid.Empty || e.VesselId == vessel) && (source == "" || e.Source == source));
        if (state != "") found = state == DueNoticePolicy.NoRecipient ? found.Where(e => e.State == state) : found.Where(e => db.NoticeDeliveries.Any(d => d.EmissionId == e.Id && d.State == state));
        var total = await found.CountAsync(ct); var page = await found.OrderByDescending(e => e.RaisedAt).ThenBy(e => e.Id).Skip(offset).Take(limit).ToArrayAsync(ct);
        var ids = page.Select(e => e.Id).ToArray(); var ruleIds = page.Select(e => e.RuleId).Distinct().ToArray(); var vesselIds = page.Select(e => e.VesselId).OfType<Guid>().Distinct().ToArray();
        var deliveries = (await db.NoticeDeliveries.AsNoTracking().Where(d => ids.Contains(d.EmissionId)).OrderBy(d => d.RecipientId).ThenBy(d => d.Channel).ToArrayAsync(ct)).ToLookup(d => d.EmissionId);
        var rules = await db.DueNoticeRules.AsNoTracking().Where(r => ruleIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, ct);
        var vessels = await db.Vessels.AsNoTracking().Where(v => vesselIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.Name, ct);
        var people = ManagementReviewEndpoints.People(h, a.TenantId).ToDictionary(p => p.Id, p => p.Roles);
        // config.read shows that a reminder went out; what the record says needs the reading right of its own module.
        var reader = new DueNoticeReader(db, page.Select(e => e.RecordId)); var readable = new HashSet<Guid>();
        foreach (var e in page) if (await reader.MayRead(a, e.Source, e.RecordId, e.VesselId, ct)) readable.Add(e.Id);
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(new DueNoticeEmissionPageDto([.. page.Select(e => new DueNoticeEmissionDto(e.Id, Readable(rules[e.RuleId])?.Name, rules[e.RuleId].Revision, e.Source, readable.Contains(e.Id) ? e.Detail : null, e.VesselId, e.VesselId is { } v ? vessels[v] : null, readable.Contains(e.Id) ? e.DueDate : null, readable.Contains(e.Id) ? e.Step : null, e.Level,
            e.State, e.Mandatory, e.RaisedAt, [.. deliveries[e.Id].Select(d => new NoticeDeliveryDto(d.Id, d.RecipientId, people.GetValueOrDefault(d.RecipientId) ?? [], d.Channel, d.State, d.Attempts, d.State == NoticeDeliveryPolicy.Queued ? d.NextAttemptAt : null, d.CompletedAt, d.LastErrorCode))], !readable.Contains(e.Id)))],
            await a.Scope(db.Vessels.AsNoTracking()).OrderBy(v => v.Name).ThenBy(v => v.Id).Select(v => new DueNoticeVesselDto(v.Id, v.Name)).ToArrayAsync(ct), offset, limit, total, EmailState(h)), RiskCommands.Json);
    }

    private static async Task<string[]> Mandatory(PoseidonDbContext db, CancellationToken ct) =>
        [.. (await db.DueNoticeRules.AsNoTracking().Where(r => r.State == CompanyRulePolicy.Approved).ToArrayAsync(ct)).Select(Readable).Where(c => c is { Active: true, Mandatory: true }).Select(c => c!.Source!).Distinct().Order(StringComparer.Ordinal)];
    private static async Task<NoticePreferenceDto> Preference(HttpContext h, PoseidonDbContext db, TrustedActor a, CancellationToken ct)
    {
        var row = await db.NoticeChannelPreferences.AsNoTracking().SingleOrDefaultAsync(p => p.ActorId == a.Id, ct); var email = h.RequestServices.GetServices<INoticeChannel>().SingleOrDefault(c => c.Code == DueNoticePolicy.Email);
        // Only the sources this person could be told about.
        return new(row?.Version, row?.MutedInApp ?? [], row?.MutedEmail ?? [], DueNoticePolicy.Sources, await Mandatory(db, ct), EmailState(h), email != null && await email.AddressAsync(db, a.Id, ct) != null,
            row?.MutedPush ?? [], WebPushEndpoints.State(h), await WebPushDevices.AnyAsync(db, a.Id, ct));
    }
    private static async Task<IResult> Preferences(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (!RiskCommands.Query(h, false, out _)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h);
        if (!InboxNoticeEndpoints.CanUse(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        var dto = await Preference(h, db, a, h.RequestAborted);
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(dto, RiskCommands.Json);
    }
    private static async Task<RiskOutcome> SavePreferences(RiskContext<NoticePreferenceCommand> c)
    {
        var cmd = c.Command; if (!DueNoticePolicy.ValidMutes(cmd.MutedInApp) || !DueNoticePolicy.ValidMutes(cmd.MutedEmail) || cmd.MutedPush != null && !WebPushPolicy.ValidMutes(cmd.MutedPush)) return RiskOutcome.Fail(400, "invalid_request");
        if (cmd.MutedInApp.Intersect(await Mandatory(c.Db, c.Ct)).Any()) return RiskOutcome.Fail(409, "mandatory_notice");
        var row = await c.Db.NoticeChannelPreferences.SingleOrDefaultAsync(p => p.ActorId == c.Actor.Id, c.Ct);
        if (row?.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (row == null) c.Db.NoticeChannelPreferences.Add(row = new() { TenantId = c.Actor.TenantId, ActorId = c.Actor.Id }); else row.Revision++;
        row.MutedInApp = [.. cmd.MutedInApp.Order(StringComparer.Ordinal)]; row.MutedEmail = [.. cmd.MutedEmail.Order(StringComparer.Ordinal)]; row.SavedAt = c.Now;
        if (cmd.MutedPush != null) row.MutedPush = [.. cmd.MutedPush.Order(StringComparer.Ordinal)];
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(c.Actor.Id, row.Revision);
    }
}
