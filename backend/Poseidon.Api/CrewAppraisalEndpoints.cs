using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AppraisalTemplateCreateCommand([property: JsonRequired] Guid Id, [property: JsonRequired] string Code, [property: JsonRequired] AppraisalTemplateContent Content);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AppraisalTemplateSaveCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] AppraisalTemplateContent Content);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AppraisalTemplateStepCommand([property: JsonRequired] string Action, [property: JsonRequired] uint ExpectedVersion, string? Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrewAppraisalCreateCommand([property: JsonRequired] Guid Id, [property: JsonRequired] Guid PersonId, [property: JsonRequired] Guid TemplateId, [property: JsonRequired] string Reason, [property: JsonRequired] DateOnly PeriodFrom, [property: JsonRequired] DateOnly PeriodTo);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrewAppraisalSaveCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] AppraisalContent Content) { public override string ToString() => nameof(CrewAppraisalSaveCommand); }
// Comment with ACKNOWLEDGE, ADDENDUM and RECORD_PAPER; Outcome (PAPER or REFUSED), Witness, WitnessPersonId and SignedOn with RECORD_PAPER only; AppraiserId with REASSIGN only.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrewAppraisalStepCommand([property: JsonRequired] string Action, [property: JsonRequired] uint ExpectedVersion, string? Reason, string? Comment, string? Outcome, string? Witness, DateOnly? SignedOn, Guid? WitnessPersonId = null, Guid? AppraiserId = null) { public override string ToString() => nameof(CrewAppraisalStepCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrewAppraisalTrainingCommand([property: JsonRequired] uint ExpectedVersion, DateOnly? DueDate);

public sealed record AppraisalTemplateRowDto(Guid Id, string Code, int VersionNo, string? Title, string State, uint Version, int Questions, bool AllRanks, string[] Ranks, bool CanEdit, bool CanWithdraw, DateTimeOffset SavedAt);
public sealed record AppraisalTemplateListDto(AppraisalTemplateRowDto[] Items, bool Truncated, bool CanWrite);
public sealed record AppraisalTemplateHistoryDto(long Revision, string Action, string State, Guid ActorId, string? Reason, DateTimeOffset SavedAt);
public sealed record AppraisalTemplateDto(Guid Id, string Code, int VersionNo, string State, uint Version, AppraisalTemplateContent Content, Guid CreatedBy, DateTimeOffset CreatedAt, Guid? ApprovedBy, DateTimeOffset? ApprovedAt, DateTimeOffset SavedAt,
    string[] Missing, string[] Steps, bool CanSave, AppraisalTemplateHistoryDto[] History);

// No rating, remark, comment or overall result: the list, its search and its export never carry them.
public sealed record CrewAppraisalRow(Guid Id, Guid VesselId, string VesselCode, string VesselName, HrPersonLabelDto Person, bool Own, string? Rank, string? Template, string Reason, DateOnly PeriodFrom, DateOnly PeriodTo, string State, uint Version, string? Acknowledgement, bool CanEdit, bool CanWithdraw, DateTimeOffset SavedAt);
// ByAnother: a paper that somebody else recorded, not an act of the person in the product.
public sealed record CrewAppraisalAcknowledgementDto(string Kind, bool ByAnother, Guid RecordedBy, DateTimeOffset RecordedAt, string? Witness, DateOnly? SignedOn, string? Comment);
// What the person wrote with the own account after the first acknowledgement. AfterClosure: a dated addendum to a closed appraisal.
public sealed record CrewAppraisalStatementDto(DateTimeOffset At, bool AfterClosure, string? Comment);
// What a paper needs. HasAccount: the person could answer alone, so a reason and one of the named witnesses are asked for.
public sealed record CrewAppraisalPaperDto(DateOnly SharedOn, bool HasAccount, HrPersonLabelDto[] Witnesses);
public sealed record CrewAppraisalPlanDto(Guid NeedId, Guid ItemId);
public sealed record CrewAppraisalHistoryDto(long Revision, string Action, string State, Guid ActorId, string? Reason, string? Comment, DateTimeOffset SavedAt);
// Content and Overall null: this reader may know that the appraisal exists, not what it says.
public sealed record CrewAppraisalDto(Guid Id, Guid VesselId, string VesselCode, string VesselName, HrPersonLabelDto Person, bool Own, string? Rank, Guid TemplateId, string TemplateCode, int TemplateVersion, AppraisalTemplateContent Template, string Reason, DateOnly PeriodFrom, DateOnly PeriodTo,
    string State, uint Version, Guid AppraiserId, AppraisalContent? Content, AppraisalOverall? Overall, CrewAppraisalAcknowledgementDto? Acknowledgement, Guid? ReviewerId, DateTimeOffset? ClosedAt, string[] Missing, string[] Steps, bool CanSave, bool CanPlan, CrewAppraisalPlanDto[] Plans,
    CrewAppraisalHistoryDto[] History, DateTimeOffset CreatedAt, DateTimeOffset SavedAt, CrewAppraisalStatementDto[] Statements, CrewAppraisalPaperDto? Paper, Guid[] Appraisers) { public override string ToString() => nameof(CrewAppraisalDto); }
public sealed record CrewAppraisalPersonDto(HrPersonLabelDto Person, string? Rank, DateOnly From, DateOnly? To);
public sealed record CrewAppraisalTemplateOptionDto(Guid Id, string Code, int VersionNo, string Title, bool AllRanks, string[] Ranks);
public sealed record CrewAppraisalOptionsDto(CrewAppraisalPersonDto[] People, CrewAppraisalTemplateOptionDto[] Templates, bool Truncated);

// NP-11 B. An appraisal is seen by the person, the appraiser, the reviewer and the authorized HR staff. Nothing here writes to eligibility, assignments or pay.
public static class CrewAppraisalEndpoints
{
    private const string ReadAction = "CrewAppraisalRead", Command = "CrewAppraisalCommand", TemplateRead = "AppraisalTemplateRead", TemplateCommand = "AppraisalTemplateCommand";
    private const int Choices = 300;

    public static void MapCrewAppraisals(this IEndpointRouteBuilder app)
    {
        var t = app.MapGroup("/api/v1/appraisal-templates").RequireAuthorization("DirectoryRead");
        t.MapGet("", (HttpContext h, PoseidonDbContext db) => Templates(h, db)).WithName("AppraisalTemplateList").Produces<AppraisalTemplateListDto>();
        t.MapGet("/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => Template(id, h, db)).WithName("AppraisalTemplateDetail").Produces<AppraisalTemplateDto>();
        t.MapPost("", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<AppraisalTemplateCreateCommand>(h, db, "AppraisalTemplateCreate", TemplateCommand, false, null, null, (a, _) => Drafts(h, a), c => c.Id, CreateTemplate, FreshTemplate(h)))
            .WithName("AppraisalTemplateCreate").Accepts<AppraisalTemplateCreateCommand>("application/json").Produces<AppraisalTemplateDto>();
        t.MapPut("/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<AppraisalTemplateSaveCommand>(h, db, "AppraisalTemplateSave", TemplateCommand, false, id, null, (a, _) => Drafts(h, a), _ => id, SaveTemplate, FreshTemplate(h)))
            .WithName("AppraisalTemplateSave").Accepts<AppraisalTemplateSaveCommand>("application/json").Produces<AppraisalTemplateDto>();
        t.MapPost("/{id:guid}/steps", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<AppraisalTemplateStepCommand>(h, db, "AppraisalTemplateStep", TemplateCommand, false, id, null, (a, _) => Drafts(h, a) || Approves(h, a), _ => id, c => StepTemplate(c, h), FreshTemplate(h)))
            .WithName("AppraisalTemplateStep").Accepts<AppraisalTemplateStepCommand>("application/json").Produces<AppraisalTemplateDto>().Produces<RiskFailure>(422);

        var g = app.MapGroup("/api/v1/crew-appraisals").RequireAuthorization("DirectoryRead");
        // The appraised person needs neither a permission nor the vessel, only the present link of the account: these three routes ask for a signed-in member and decide inside.
        var own = app.MapGroup("/api/v1/crew-appraisals").RequireAuthorization();
        own.MapGet("", (HttpContext h, PoseidonDbContext db) => Fleet(h, db)).WithName("CrewAppraisalList").Produces<OperationFleetPage<CrewAppraisalRow>>();
        g.MapGet("/options", (HttpContext h, PoseidonDbContext db) => Options(h, db)).WithName("CrewAppraisalOptions").Produces<CrewAppraisalOptionsDto>();
        own.MapGet("/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => Detail(id, h, db)).WithName("CrewAppraisalDetail").Produces<CrewAppraisalDto>();
        g.MapPost("", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<CrewAppraisalCreateCommand>(h, db, "CrewAppraisalCreate", Command, true, null, null, (a, _) => Acts(h, a, CrewAppraisalPolicy.WritePermission), c => c.Id, Create, Fresh(h)))
            .WithName("CrewAppraisalCreate").Accepts<CrewAppraisalCreateCommand>("application/json").Produces<CrewAppraisalDto>();
        g.MapPut("/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<CrewAppraisalSaveCommand>(h, db, "CrewAppraisalSave", Command, true, id, null, (a, _) => Acts(h, a, CrewAppraisalPolicy.WritePermission), _ => id, Save, Fresh(h)))
            .WithName("CrewAppraisalSave").Accepts<CrewAppraisalSaveCommand>("application/json").Produces<CrewAppraisalDto>();
        // Every step of somebody else is checked inside for its permission.
        own.MapPost("/{id:guid}/steps", (Guid id, HttpContext h, PoseidonDbContext db) => { var needed = ""; return RiskCommands.Run<CrewAppraisalStepCommand>(h, db, "CrewAppraisalStep", Command, true, id, null, (a, _) => Acts(h, a, needed), _ => id, c => Step(c, h, right => needed = right), Fresh(h), (a, vessel, ct) => Shown(db, a.Id).AnyAsync(x => x.Id == id && x.VesselId == vessel, ct)); })
            .WithName("CrewAppraisalStep").Accepts<CrewAppraisalStepCommand>("application/json").Produces<CrewAppraisalDto>().Produces<RiskFailure>(422);
        g.MapPost("/{id:guid}/training-needs/{needId:guid}/plan", (Guid id, Guid needId, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<CrewAppraisalTrainingCommand>(h, db, "CrewAppraisalTrainingPlan", Command, true, id, needId, (a, _) => Acts(h, a, "training.plan"), _ => id, c => Plan(c, h), Fresh(h)))
            .WithName("CrewAppraisalTrainingPlan").Accepts<CrewAppraisalTrainingCommand>("application/json").Produces<CrewAppraisalDto>();
    }

    private static bool Has(TrustedActor? a, string permission) => a?.CanRead == true && (permission.Length == 0 || a.Permissions.Contains(permission));
    private static bool Acts(HttpContext h, TrustedActor? a, string permission) => (permission.Length == 0 ? a != null : Has(a, permission)) && a!.HasWriteAttribution && HumanMembership.Is(h, a);
    private static bool Drafts(HttpContext h, TrustedActor? a) => Acts(h, a, CrewAppraisalPolicy.TemplateWritePermission);
    private static bool Approves(HttpContext h, TrustedActor? a) => Acts(h, a, CrewAppraisalPolicy.TemplateApprovePermission);
    internal static bool ReadsTemplates(TrustedActor? a) => CrewAppraisalPolicy.Permissions.Any(p => p != CrewAppraisalPolicy.WitnessPermission && Has(a, p));
    internal static bool Offered(TrustedActor? a) => new[] { CrewAppraisalPolicy.ReadPermission, CrewAppraisalPolicy.WritePermission, CrewAppraisalPolicy.ReviewPermission, CrewAppraisalPolicy.WitnessPermission }.Any(p => Has(a, p));
    // The appraisals an account may see as the appraised person: shown ones, by the present confirmed link. The vessel plays no part.
    // NP-06: the own profile lists the same appraisals.
    internal static IQueryable<CrewAppraisal> ShownTo(PoseidonDbContext db, Guid account) => Shown(db, account);
    private static IQueryable<CrewAppraisal> Shown(PoseidonDbContext db, Guid account) => db.CrewAppraisals.AsNoTracking().Where(x => x.State != CrewAppraisalPolicy.Draft && x.State != CrewAppraisalPolicy.Withdrawn &&
        db.HrPersonAccounts.Any(l => l.AccountId == account && l.PersonId == x.PersonId && l.State == "Active" && l.ApprovedBy != null));
    // The appraised person needs no permission, only the confirmed link of the account.
    // Without the directory right the menu holds this entry alone, or nothing.
    internal static async Task<NavigationDto[]> OwnOnly(PoseidonDbContext db, TrustedActor a, CancellationToken ct) => db.TenantId == a.TenantId && await Shown(db, a.Id).AnyAsync(ct) ? [new("crew-appraisals", "/app/crew-appraisals")] : [];
    internal static async Task<NavigationDto[]> WithOwn(PoseidonDbContext db, TrustedActor a, NavigationDto[] destinations, CancellationToken ct) =>
        !Has(a, "") || destinations.Any(d => d.Key == "crew-appraisals") || !await Shown(db, a.Id).AnyAsync(ct) ? destinations : [.. destinations, new("crew-appraisals", "/app/crew-appraisals")];
    private static string Json<T>(T value) => JsonSerializer.Serialize(value, RiskCommands.Json);
    private static T Open<T>(string json) => JsonSerializer.Deserialize<T>(json, RiskCommands.Json) ?? throw new InvalidDataException("crew_appraisal_unavailable");
    private static DateOnly Today(HttpContext h) => DateOnly.FromDateTime(RiskCommands.Now(h).UtcDateTime);

    // ---------- Templates ----------
    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> FreshTemplate(HttpContext h) => async (db, a, _, id, ct) => await ReadTemplate(h, db, a, id, ct);
    private static void Record(PoseidonDbContext db, AppraisalTemplate row, string action, Guid actor, string? reason, DateTimeOffset now) => db.AppraisalTemplateRevisions.Add(new()
    { TenantId = row.TenantId, TemplateId = row.Id, Revision = row.Revision, State = row.State, Action = action, ContentJson = row.ContentJson, Hash = row.Hash, ActorId = actor, Reason = reason, SavedAt = now });
    private static void Fill(AppraisalTemplate row, AppraisalTemplateContent content) { row.ContentJson = Json(content); row.Hash = RegisterStorage.Hash(Json(new { row.Id, content = row.ContentJson })); }
    private static async Task<HashSet<Guid>> Authors(PoseidonDbContext db, Guid id, CancellationToken ct) =>
        [.. await db.AppraisalTemplateRevisions.AsNoTracking().Where(r => r.TemplateId == id && (r.Action == "CREATE" || r.Action == "SAVE" || r.Action == "SUBMIT")).Select(r => r.ActorId).Distinct().ToArrayAsync(ct)];

    private static async Task<RiskOutcome> CreateTemplate(RiskContext<AppraisalTemplateCreateCommand> c)
    {
        var cmd = c.Command; if (cmd.Id == Guid.Empty || !HrPositionCatalogPolicy.ValidCode(cmd.Code) || !CrewAppraisalPolicy.ValidTemplate(cmd.Content)) return RiskOutcome.Fail(400, "invalid_request");
        if (await c.Db.AppraisalTemplates.AnyAsync(t => t.Id == cmd.Id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        // The same code is the next version of the same template.
        var code = HrPositionCatalogPolicy.NormalizeCode(cmd.Code); var last = await c.Db.AppraisalTemplates.Where(t => t.Code == code).MaxAsync(t => (int?)t.VersionNo, c.Ct) ?? 0;
        var row = new AppraisalTemplate { TenantId = c.Actor.TenantId, Id = cmd.Id, Code = code, VersionNo = last + 1, CreatedBy = c.Actor.Id, CreatedAt = c.Now, SavedAt = c.Now };
        Fill(row, cmd.Content); c.Db.AppraisalTemplates.Add(row); Record(c.Db, row, "CREATE", c.Actor.Id, null, c.Now); await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }
    private static async Task<RiskOutcome> SaveTemplate(RiskContext<AppraisalTemplateSaveCommand> c)
    {
        var row = await c.Db.AppraisalTemplates.SingleOrDefaultAsync(t => t.Id == c.RouteId, c.Ct); if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (!CrewAppraisalPolicy.ValidTemplate(c.Command.Content)) return RiskOutcome.Fail(400, "invalid_request");
        if (row.Version != c.Command.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (row.State != CrewAppraisalPolicy.Draft) return RiskOutcome.Fail(409, "invalid_state");
        Fill(row, c.Command.Content); row.Revision++; row.SavedAt = c.Now; Record(c.Db, row, "SAVE", c.Actor.Id, null, c.Now); await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }
    private static async Task<RiskOutcome> StepTemplate(RiskContext<AppraisalTemplateStepCommand> c, HttpContext h)
    {
        var cmd = c.Command; var row = await c.Db.AppraisalTemplates.SingleOrDefaultAsync(t => t.Id == c.RouteId, c.Ct); if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (!CrewAppraisalPolicy.TemplateActions.Contains(cmd.Action)) return RiskOutcome.Fail(400, "invalid_request");
        if (row.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (CrewAppraisalPolicy.TemplateStep(row.State, cmd.Action) is not { } step) return RiskOutcome.Fail(409, "invalid_state");
        if (!(step.Right == CrewAppraisalPolicy.Author ? Drafts(h, c.Actor) : Approves(h, c.Actor))) return RiskOutcome.Fail(403, "permission_denied");
        if (cmd.Reason != null && !RiskPolicy.Reason(cmd.Reason) || step.Reason && cmd.Reason == null) return RiskOutcome.Fail(400, "invalid_reason");
        if (cmd.Action == "SUBMIT" && CrewAppraisalPolicy.MissingTemplate(Open<AppraisalTemplateContent>(row.ContentJson)) is { Length: > 0 } missing) return RiskOutcome.Fail(422, "appraisal_template_incomplete", missing);
        if (cmd.Action == "APPROVE")
        {
            if ((await Authors(c.Db, row.Id, c.Ct)).Contains(c.Actor.Id)) return RiskOutcome.Fail(403, "separation_of_duties");
            var old = await c.Db.AppraisalTemplates.SingleOrDefaultAsync(t => t.Code == row.Code && t.State == CrewAppraisalPolicy.Approved, c.Ct);
            // A version that is older than the approved one never replaces it.
            if (old?.VersionNo > row.VersionNo) return RiskOutcome.Fail(409, "invalid_state");
            if (old != null)
            {
                old.State = CrewAppraisalPolicy.Superseded; old.Revision++; old.SavedAt = c.Now; Record(c.Db, old, "SUPERSEDE", c.Actor.Id, null, c.Now);
                // One approved version per code: the old one leaves before the new one comes.
                await c.Db.SaveChangesAsync(c.Ct);
            }
            row.ApprovedBy = c.Actor.Id; row.ApprovedAt = c.Now;
        }
        row.State = step.To; row.Revision++; row.SavedAt = c.Now; Record(c.Db, row, cmd.Action, c.Actor.Id, cmd.Reason, c.Now); await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }
    private static async Task<AppraisalTemplateDto?> ReadTemplate(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid id, CancellationToken ct)
    {
        if (!ReadsTemplates(a) || await db.AppraisalTemplates.AsNoTracking().SingleOrDefaultAsync(t => t.Id == id, ct) is not { } row) return null;
        var content = Open<AppraisalTemplateContent>(row.ContentJson); var own = (await Authors(db, id, ct)).Contains(a.Id); var drafts = Drafts(h, a); var approves = Approves(h, a);
        var history = await db.AppraisalTemplateRevisions.AsNoTracking().Where(r => r.TemplateId == id).OrderByDescending(r => r.Revision).Take(300).Select(r => new AppraisalTemplateHistoryDto(r.Revision, r.Action, r.State, r.ActorId, r.Reason, r.SavedAt)).ToArrayAsync(ct);
        return new(row.Id, row.Code, row.VersionNo, row.State, row.Version, content, row.CreatedBy, row.CreatedAt, row.ApprovedBy, row.ApprovedAt, row.SavedAt, row.State == CrewAppraisalPolicy.Draft ? CrewAppraisalPolicy.MissingTemplate(content) : [],
            [.. CrewAppraisalPolicy.TemplateSteps.Where(s => s.From == row.State && (s.Right == CrewAppraisalPolicy.Author ? drafts : approves) && !(s.Action == "APPROVE" && own)).Select(s => s.Action)], drafts && row.State == CrewAppraisalPolicy.Draft, history);
    }
    private static async Task<IResult> Template(Guid id, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var a = RiskCommands.Actor(h);
        if (!ReadsTemplates(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, TemplateRead, 403, "permission_denied", id);
        if (!RiskCommands.Query(h, false, out _)) return await RiskCommands.Fail(h, TemplateRead, 400, "invalid_query", id);
        if (await ReadTemplate(h, db, a, id, h.RequestAborted) is not { } dto) return await RiskCommands.Fail(h, TemplateRead, 404, "resource_not_found", id);
        await RiskCommands.Audit(h, TemplateRead, "Success", id); return Results.Json(dto, RiskCommands.Json);
    }
    private static async Task<IResult> Templates(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var a = RiskCommands.Actor(h);
        if (!ReadsTemplates(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, TemplateRead, 403, "permission_denied");
        if (!RiskCommands.Query(h, false, out _)) return await RiskCommands.Fail(h, TemplateRead, 400, "invalid_query");
        var rows = await db.AppraisalTemplates.AsNoTracking().OrderBy(t => t.Code).ThenByDescending(t => t.VersionNo).Take(OperationFleet.Page + 1).ToArrayAsync(h.RequestAborted); var drafts = Drafts(h, a);
        var items = rows.Take(OperationFleet.Page).Select(t => { var c = Open<AppraisalTemplateContent>(t.ContentJson); var open = drafts && t.State == CrewAppraisalPolicy.Draft;
            return new AppraisalTemplateRowDto(t.Id, t.Code, t.VersionNo, c.Title, t.State, t.Version, c.Questions.Length, c.AllRanks, c.Ranks, open, open || Approves(h, a) && t.State == CrewAppraisalPolicy.Approved, t.SavedAt); }).ToArray();
        await RiskCommands.Audit(h, TemplateRead, "Success"); return Results.Json(new AppraisalTemplateListDto(items, rows.Length > OperationFleet.Page, drafts), RiskCommands.Json);
    }

    // ---------- Who sees what ----------
    // Own: the persons the account is linked to now. Ever: also the ones it was linked to before; the own person stays the own person for every decision.
    private sealed record Links(Guid[] Own, Guid[] Ever);
    private static async Task<Links> Linked(PoseidonDbContext db, Guid account, CancellationToken ct)
    {
        var links = await db.HrPersonAccounts.AsNoTracking().Where(x => x.AccountId == account && x.ApprovedBy != null).Select(x => new { x.PersonId, x.State }).ToArrayAsync(ct);
        return new([.. links.Where(l => l.State == "Active").Select(l => l.PersonId).Distinct()], [.. links.Select(l => l.PersonId).Distinct()]);
    }
    private enum View { None, Shell, Full }
    // Shell: the reader knows the appraisal and its state, without a rating, a remark or a comment.
    // reach: the reader has the vessel of the appraisal. orphan: a draft whose appraiser can no longer act.
    private static View Sees(TrustedActor a, CrewAppraisal x, Links links, bool acted, bool reach, bool orphan)
    {
        var open = x.State is CrewAppraisalPolicy.Draft or CrewAppraisalPolicy.Withdrawn; if (!open && links.Own.Contains(x.PersonId)) return View.Full;
        if (!reach) return View.None;
        if (a.Id == x.AppraiserId && Has(a, CrewAppraisalPolicy.WritePermission)) return View.Full;
        // A draft is unfinished work of the appraiser. HR sees that it exists; the person sees nothing before it is shared, also after the link of the account ended.
        if (open && links.Ever.Contains(x.PersonId)) return acted ? View.Shell : View.None;
        if (Has(a, CrewAppraisalPolicy.ReadPermission)) return open ? View.Shell : View.Full;
        if (Has(a, CrewAppraisalPolicy.ReviewPermission) && x.State is CrewAppraisalPolicy.Acknowledged or CrewAppraisalPolicy.Closed) return View.Full;
        if (orphan && Has(a, CrewAppraisalPolicy.ReviewPermission)) return View.Shell;
        return Has(a, CrewAppraisalPolicy.WitnessPermission) && x.State == CrewAppraisalPolicy.Shared || acted ? View.Shell : View.None;
    }
    private static string Permission(string right) => right switch { CrewAppraisalPolicy.Appraiser => CrewAppraisalPolicy.WritePermission, CrewAppraisalPolicy.Witness => CrewAppraisalPolicy.WitnessPermission, CrewAppraisalPolicy.Reviewer => CrewAppraisalPolicy.ReviewPermission, _ => "" };
    // Why this account may not take the step; null when it may.
    private static string? Refusal(HttpContext h, TrustedActor a, CrewAppraisal x, AppraisalStep step, Links links, AppraisalPeople others, string? reason) => !Acts(h, a, Permission(step.Right)) ? "permission_denied" :
        CrewAppraisalPolicy.Take(step, reason, a.Id, step.Right == CrewAppraisalPolicy.Person ? links.Own : links.Ever, others);
    private static async Task<AppraisalPeople> Others(PoseidonDbContext db, CrewAppraisal x, CancellationToken ct)
    {
        var authors = await db.CrewAppraisalRevisions.AsNoTracking().Where(r => r.AppraisalId == x.Id && (r.Action == "CREATE" || r.Action == "SAVE" || r.Action == "SHARE")).Select(r => r.ActorId).Distinct().ToArrayAsync(ct);
        var persons = await db.HrPersonAccounts.AsNoTracking().Where(l => authors.Contains(l.AccountId) && l.ApprovedBy != null).Select(l => l.PersonId).Distinct().ToArrayAsync(ct);
        return new(x.PersonId, x.AppraiserId, (await Linked(db, x.AppraiserId, ct)).Ever, x.AcknowledgedBy,
        x.AcknowledgedBy is { } recorder ? (await Linked(db, recorder, ct)).Ever : [], x.WitnessPersonId, authors, persons);
    }
    private static async Task<bool> Reaches(PoseidonDbContext db, TrustedActor a, Guid vessel, CancellationToken ct) => a.CanRead && await RiskCommands.Vessels(db, a, vessel).AnyAsync(ct);

    // The accounts that may write an appraisal on a vessel now.
    private static Func<Vessel, Guid[]> Writers(HttpContext h, Guid tenant)
    {
        var people = h.RequestServices.GetRequiredService<FederationSettings>().People(tenant).Where(m => m.ActorKind == "Human" && ActorResolver.TrustedRoleContext(m.RoleReferences) != null).GroupBy(m => m.ActorId).ToArray();
        return vessel => [.. people.Where(g => g.All(m => SafetyEventFileEndpoints.Opens(m, vessel) is { HasWriteAttribution: true } a && Has(a, CrewAppraisalPolicy.WritePermission))).Select(g => g.Key)];
    }
    // Of these accounts, the ones that are linked to a person, and never to the appraised one.
    private static async Task<Guid[]> Able(PoseidonDbContext db, Guid[] accounts, Guid person, CancellationToken ct)
    {
        var links = await db.HrPersonAccounts.AsNoTracking().Where(l => accounts.Contains(l.AccountId) && l.ApprovedBy != null).Select(l => new { l.AccountId, l.PersonId }).ToArrayAsync(ct);
        return [.. accounts.Where(id => links.Any(l => l.AccountId == id) && !links.Any(l => l.AccountId == id && l.PersonId == person))];
    }
    // The drafts whose appraiser lost the account, the right, the vessel or the independence. Only a reviewer is told.
    private static async Task<HashSet<Guid>> Orphans(HttpContext h, PoseidonDbContext db, TrustedActor a, IReadOnlyCollection<CrewAppraisal> rows, CancellationToken ct)
    {
        var drafts = rows.Where(x => x.State == CrewAppraisalPolicy.Draft).ToArray(); var orphans = new HashSet<Guid>(); if (drafts.Length == 0 || !Has(a, CrewAppraisalPolicy.ReviewPermission)) return orphans;
        var ids = drafts.Select(x => x.VesselId).Distinct().ToArray(); var vessels = await db.Vessels.AsNoTracking().Where(v => ids.Contains(v.Id)).ToArrayAsync(ct); var writers = Writers(h, a.TenantId);
        foreach (var vessel in vessels)
        {
            var able = writers(vessel);
            foreach (var group in drafts.Where(x => x.VesselId == vessel.Id).GroupBy(x => (x.AppraiserId, x.PersonId)))
                if (!able.Contains(group.Key.AppraiserId) || (await Able(db, [group.Key.AppraiserId], group.Key.PersonId, ct)).Length == 0) orphans.UnionWith(group.Select(x => x.Id));
        }
        return orphans;
    }

    // ---------- Appraisals ----------
    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> Fresh(HttpContext h) => async (db, a, vessel, id, ct) => await Read(h, db, a, vessel!.Value, id, ct);
    private static void Record(PoseidonDbContext db, CrewAppraisal row, string action, Guid actor, string? reason, DateTimeOffset now, string? addendum = null) => db.CrewAppraisalRevisions.Add(new()
    { TenantId = row.TenantId, VesselId = row.VesselId, AppraisalId = row.Id, Revision = row.Revision, State = row.State, Action = action, ContentJson = row.ContentJson, Hash = row.Hash, ActorId = actor, Reason = reason,
        Acknowledgement = action == "ADDENDUM" ? CrewAppraisalPolicy.Self : action is "ACKNOWLEDGE" or "RECORD_PAPER" ? row.Acknowledgement : null, Comment = action == "ADDENDUM" ? addendum : action is "ACKNOWLEDGE" or "RECORD_PAPER" ? row.Comment : null, SavedAt = now });
    private static void Fill(CrewAppraisal row, AppraisalContent content) { row.ContentJson = Json(content); row.Hash = RegisterStorage.Hash(Json(new { row.Id, content = row.ContentJson })); }
    private static async Task<AppraisalTemplateContent> TemplateOf(PoseidonDbContext db, CrewAppraisal row, CancellationToken ct) => Open<AppraisalTemplateContent>(await db.AppraisalTemplates.AsNoTracking().Where(t => t.Id == row.TemplateId).Select(t => t.ContentJson).SingleAsync(ct));

    private static async Task<RiskOutcome> Create(RiskContext<CrewAppraisalCreateCommand> c)
    {
        var cmd = c.Command; if (cmd.Id == Guid.Empty || !CrewAppraisalPolicy.Reasons.Contains(cmd.Reason) || cmd.PeriodTo < cmd.PeriodFrom) return RiskOutcome.Fail(400, "invalid_request");
        if (await c.Db.CrewAppraisals.AnyAsync(x => x.Id == cmd.Id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        var links = await Linked(c.Db, c.Actor.Id, c.Ct); if (links.Ever.Length == 0) return RiskOutcome.Fail(403, "person_link_required"); if (links.Ever.Contains(cmd.PersonId)) return RiskOutcome.Fail(403, "separation_of_duties");
        // The person served on this vessel in the period, as the crew roster declares it.
        var served = await c.Db.CrewAssignments.AsNoTracking().Where(x => x.VesselId == c.Vessel && x.PersonId == cmd.PersonId && x.From <= cmd.PeriodTo && (x.To == null || x.To >= cmd.PeriodFrom)).OrderByDescending(x => x.From).ThenBy(x => x.Id).Select(x => new { x.PositionId }).Take(20).ToArrayAsync(c.Ct);
        if (served.Length == 0) return RiskOutcome.Fail(422, "appraisal_person_not_on_vessel");
        if (await c.Db.AppraisalTemplates.AsNoTracking().SingleOrDefaultAsync(t => t.Id == cmd.TemplateId && t.State == CrewAppraisalPolicy.Approved, c.Ct) is not { } template) return RiskOutcome.Fail(422, "unresolved_reference", ["template"]);
        var positions = served.Select(s => s.PositionId).OfType<Guid>().ToArray(); var ranks = await c.Db.CrewPositions.AsNoTracking().Where(p => p.VesselId == c.Vessel && positions.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Rank, c.Ct);
        var declared = served.Select(s => s.PositionId is { } p ? ranks.GetValueOrDefault(p) : null).ToArray(); var content = Open<AppraisalTemplateContent>(template.ContentJson);
        if (!declared.Any(r => CrewAppraisalPolicy.Covers(content, r))) return RiskOutcome.Fail(422, "appraisal_rank_not_covered");
        if (await c.Db.CrewAppraisals.AnyAsync(x => x.VesselId == c.Vessel && x.PersonId == cmd.PersonId && x.Reason == cmd.Reason && x.PeriodFrom == cmd.PeriodFrom && x.PeriodTo == cmd.PeriodTo && x.State != CrewAppraisalPolicy.Withdrawn, c.Ct)) return RiskOutcome.Fail(409, "appraisal_exists");
        var row = new CrewAppraisal { TenantId = c.Actor.TenantId, VesselId = c.Vessel!.Value, Id = cmd.Id, PersonId = cmd.PersonId, TemplateId = template.Id, Reason = cmd.Reason, PeriodFrom = cmd.PeriodFrom, PeriodTo = cmd.PeriodTo, Rank = declared.First(r => CrewAppraisalPolicy.Covers(content, r)),
            AppraiserId = c.Actor.Id, CreatedAt = c.Now, SavedAt = c.Now };
        Fill(row, AppraisalContent.Empty); c.Db.CrewAppraisals.Add(row); Record(c.Db, row, "CREATE", c.Actor.Id, null, c.Now); await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }

    private static async Task<RiskOutcome> Save(RiskContext<CrewAppraisalSaveCommand> c)
    {
        // An appraisal of somebody else is not confirmed to exist.
        var row = await c.Db.CrewAppraisals.SingleOrDefaultAsync(x => x.Id == c.RouteId && x.VesselId == c.Vessel && x.AppraiserId == c.Actor.Id, c.Ct); if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (!CrewAppraisalPolicy.Valid(c.Command.Content, await TemplateOf(c.Db, row, c.Ct))) return RiskOutcome.Fail(400, "invalid_request");
        if (row.Version != c.Command.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (row.State != CrewAppraisalPolicy.Draft) return RiskOutcome.Fail(409, "invalid_state");
        if ((await Linked(c.Db, c.Actor.Id, c.Ct)).Ever.Contains(row.PersonId)) return RiskOutcome.Fail(403, "separation_of_duties");
        // A need that is already in the training plan stays.
        var planned = await c.Db.CrewAppraisalTrainings.AsNoTracking().Where(p => p.AppraisalId == row.Id).Select(p => p.NeedId).ToArrayAsync(c.Ct); if (planned.Any(p => c.Command.Content.TrainingNeeds.All(n => n.Id != p))) return RiskOutcome.Fail(409, "appraisal_training_planned");
        Fill(row, c.Command.Content); row.Revision++; row.SavedAt = c.Now; Record(c.Db, row, "SAVE", c.Actor.Id, null, c.Now); await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }

    private static async Task<RiskOutcome> Step(RiskContext<CrewAppraisalStepCommand> c, HttpContext h, Action<string> needs)
    {
        var cmd = c.Command; var row = await c.Db.CrewAppraisals.SingleOrDefaultAsync(x => x.Id == c.RouteId && x.VesselId == c.Vessel, c.Ct); var links = await Linked(c.Db, c.Actor.Id, c.Ct);
        if (row == null) return RiskOutcome.Fail(404, "resource_not_found"); var orphan = (await Orphans(h, c.Db, c.Actor, [row], c.Ct)).Count > 0;
        if (Sees(c.Actor, row, links, await Acted(c.Db, row.Id, c.Actor.Id, c.Ct), await Reaches(c.Db, c.Actor, row.VesselId, c.Ct), orphan) == View.None) return RiskOutcome.Fail(404, "resource_not_found");
        var paper = cmd.Action == "RECORD_PAPER"; var today = DateOnly.FromDateTime(c.Now.UtcDateTime);
        if (!CrewAppraisalPolicy.Actions.Contains(cmd.Action) || (cmd.AppraiserId != null) != (cmd.Action == "REASSIGN") || !paper && cmd.WitnessPersonId != null || cmd.Comment != null && (!paper && cmd.Action is not ("ACKNOWLEDGE" or "ADDENDUM") || !SafetyEventPolicy.Text(cmd.Comment, 1, 4000)) || !paper && (cmd.Outcome != null || cmd.Witness != null || cmd.SignedOn != null) ||
            paper && (cmd.Outcome is not (CrewAppraisalPolicy.Paper or CrewAppraisalPolicy.Refused) || !RiskPolicy.TextShort(cmd.Witness) || cmd.SignedOn == null || cmd.SignedOn > today.AddDays(1))) return RiskOutcome.Fail(400, "invalid_request");
        if (cmd.Reason != null && !RiskPolicy.Reason(cmd.Reason)) return RiskOutcome.Fail(400, "invalid_reason");
        if (row.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (CrewAppraisalPolicy.Step(row.State, cmd.Action) is not { } step) return RiskOutcome.Fail(409, "invalid_state");
        var others = await Others(c.Db, row, c.Ct); needs(Permission(step.Right)); if (Refusal(h, c.Actor, row, step, links, others, cmd.Reason) is { } refusal) return RiskOutcome.Fail(refusal == "invalid_reason" ? 400 : 403, refusal);
        if (cmd.Action == "SHARE" && CrewAppraisalPolicy.Missing(Open<AppraisalContent>(row.ContentJson), await TemplateOf(c.Db, row, c.Ct), row.PeriodTo, today) is { Length: > 0 } missing) return RiskOutcome.Fail(422, "appraisal_incomplete", missing);
        if (CrewAppraisalPolicy.Orphaned(cmd.Action) && !orphan) return RiskOutcome.Fail(409, "appraisal_appraiser_active");
        if (cmd.AppraiserId is { } next)
        {
            var vessel = await c.Db.Vessels.AsNoTracking().SingleAsync(v => v.Id == row.VesselId, c.Ct);
            if (!Writers(h, c.Actor.TenantId)(vessel).Contains(next) || (await Able(c.Db, [next], row.PersonId, c.Ct)).Length == 0) return RiskOutcome.Fail(422, "assignee_unavailable", ["appraiser"]);
            row.AppraiserId = next;
        }
        if (paper)
        {
            // A paper answers what was shown: it is not older than the last time the appraisal was shown. The paper carries the local date, which is at most one day away from the UTC date.
            if (cmd.SignedOn < DateOnly.FromDateTime((await SharedAt(c.Db, row.Id, c.Ct)).UtcDateTime).AddDays(-1)) return RiskOutcome.Fail(422, "appraisal_paper_before_share");
            var account = await HasAccount(c.Db, row.PersonId, c.Ct); if (account && cmd.Reason == null) return RiskOutcome.Fail(400, "invalid_reason");
            if (account && cmd.WitnessPersonId == null || cmd.WitnessPersonId is { } witness && (witness == row.PersonId || others.AppraiserPersons.Contains(witness) || !await c.Db.Persons.AnyAsync(p => p.Id == witness, c.Ct)))
                return RiskOutcome.Fail(422, "appraisal_witness_not_independent");
        }
        // Without a word it is the own acknowledgement beside a paper; that is given once.
        if (cmd.Action == "ADDENDUM" && cmd.Comment == null && (row.Acknowledgement == CrewAppraisalPolicy.Self || (await Statements(c.Db, row, c.Ct)).Length > 0)) return RiskOutcome.Fail(400, "invalid_request");
        if (cmd.Action is "ACKNOWLEDGE" or "RECORD_PAPER")
        { row.Acknowledgement = paper ? cmd.Outcome : CrewAppraisalPolicy.Self; row.AcknowledgedBy = c.Actor.Id; row.AcknowledgedAt = c.Now; row.Comment = cmd.Comment; row.Witness = cmd.Witness; row.WitnessPersonId = cmd.WitnessPersonId; row.SignedOn = cmd.SignedOn; }
        // A returned appraisal is shown and acknowledged again after the correction. The earlier comment stays in the history.
        if (cmd.Action == "RETURN") { row.Acknowledgement = null; row.AcknowledgedBy = null; row.AcknowledgedAt = null; row.Comment = null; row.Witness = null; row.WitnessPersonId = null; row.SignedOn = null; }
        if (cmd.Action == "CLOSE") { row.ReviewerId = c.Actor.Id; row.ClosedAt = c.Now; }
        row.State = step.To; row.Revision++; row.SavedAt = c.Now; Record(c.Db, row, cmd.Action, c.Actor.Id, cmd.Reason, c.Now, cmd.Comment); await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }
    private static Task<DateTimeOffset> SharedAt(PoseidonDbContext db, Guid id, CancellationToken ct) => db.CrewAppraisalRevisions.AsNoTracking().Where(r => r.AppraisalId == id && r.Action == "SHARE").MaxAsync(r => r.SavedAt, ct);
    private static Task<bool> HasAccount(PoseidonDbContext db, Guid person, CancellationToken ct) => db.HrPersonAccounts.AsNoTracking().AnyAsync(l => l.PersonId == person && l.State == "Active" && l.ApprovedBy != null, ct);
    // The own words about the text that is shown now; what was said about an earlier text stays in the history.
    private static Task<CrewAppraisalStatementDto[]> Statements(PoseidonDbContext db, CrewAppraisal x, CancellationToken ct) => db.CrewAppraisalRevisions.AsNoTracking().Where(r => r.AppraisalId == x.Id && r.Action == "ADDENDUM" &&
        !db.CrewAppraisalRevisions.Any(s => s.AppraisalId == x.Id && s.Action == "SHARE" && s.Revision > r.Revision)).OrderBy(r => r.Revision).Take(300).Select(r => new CrewAppraisalStatementDto(r.SavedAt, r.State == CrewAppraisalPolicy.Closed, r.Comment)).ToArrayAsync(ct);
    // Who can be named as the witness of a paper: the people of the vessel and of the company's accounts, without the person and the appraiser.
    private static async Task<CrewAppraisalPaperDto> Paper(HttpContext h, PoseidonDbContext db, TrustedActor a, CrewAppraisal x, AppraisalPeople others, CancellationToken ct)
    {
        Guid[] not = [x.PersonId, .. others.AppraiserPersons]; var since = Today(h).AddYears(-2);
        var people = await db.Persons.AsNoTracking().Where(p => !not.Contains(p.Id) && (db.HrPersonAccounts.Any(l => l.PersonId == p.Id && l.State == "Active" && l.ApprovedBy != null) ||
            db.CrewAssignments.Any(c => c.VesselId == x.VesselId && c.PersonId == p.Id && c.From <= Today(h) && (c.To == null || c.To >= since)))).OrderBy(p => p.Id).Select(p => p.Id).Take(Choices).ToArrayAsync(ct);
        var names = await CrewPlanningEndpoints.Names(h, db, a, people, ct);
        return new(DateOnly.FromDateTime((await SharedAt(db, x.Id, ct)).UtcDateTime), await HasAccount(db, x.PersonId, ct), [.. people.Select(p => names.GetValueOrDefault(p) ?? new(p, null, "Unavailable"))]);
    }
    private static Task<bool> Acted(PoseidonDbContext db, Guid id, Guid actor, CancellationToken ct) => db.CrewAppraisalRevisions.AsNoTracking().AnyAsync(r => r.AppraisalId == id && r.ActorId == actor, ct);

    // A planner turns a need into a planned item. It has no date of its own until somebody plans it, and it blocks nothing.
    private static async Task<RiskOutcome> Plan(RiskContext<CrewAppraisalTrainingCommand> c, HttpContext h)
    {
        var row = await c.Db.CrewAppraisals.SingleOrDefaultAsync(x => x.Id == c.RouteId && x.VesselId == c.Vessel, c.Ct); if (row == null || Sees(c.Actor, row, await Linked(c.Db, c.Actor.Id, c.Ct), false, true, false) != View.Full) return RiskOutcome.Fail(404, "resource_not_found");
        if (row.Version != c.Command.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (row.State is CrewAppraisalPolicy.Draft or CrewAppraisalPolicy.Withdrawn) return RiskOutcome.Fail(409, "invalid_state");
        if (Open<AppraisalContent>(row.ContentJson).TrainingNeeds.SingleOrDefault(n => n.Id == c.SubId) is not { Title: { } title } need) return RiskOutcome.Fail(404, "resource_not_found");
        if (await c.Db.CrewAppraisalTrainings.AnyAsync(p => p.AppraisalId == row.Id && p.NeedId == need.Id, c.Ct)) return RiskOutcome.Fail(409, "appraisal_training_planned");
        if (HrTrainingPlanPolicy.Validate(title, null, c.Command.DueDate, null, null).Count > 0) return RiskOutcome.Fail(400, "invalid_request");
        var actor = c.Actor.Id.ToString("D"); var item = new HrTrainingPlanItem { TenantId = row.TenantId, Id = Guid.NewGuid(), PersonId = row.PersonId, VesselId = row.VesselId, Title = title.Trim(), Source = HrTrainingPlanPolicy.Manual, DueDate = c.Command.DueDate, CreatedBy = actor, CreatedAt = c.Now };
        c.Db.HrTrainingPlanItems.Add(item); c.Db.HrTrainingPlanEvents.Add(new() { TenantId = item.TenantId, ItemId = item.Id, Revision = 1, Action = "Create", State = item.State, VerificationState = item.VerificationState, ActorId = actor, RecordedAt = c.Now });
        c.Db.CrewAppraisalTrainings.Add(new() { TenantId = row.TenantId, VesselId = row.VesselId, AppraisalId = row.Id, NeedId = need.Id, ItemId = item.Id, ActorId = c.Actor.Id, SavedAt = c.Now }); await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }

    private static async Task<CrewAppraisalDto?> Read(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid vesselId, Guid id, CancellationToken ct)
    {
        if (await db.CrewAppraisals.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.VesselId == vesselId, ct) is not { } x) return null;
        var links = await Linked(db, a.Id, ct); var reach = await Reaches(db, a, vesselId, ct); var orphan = (await Orphans(h, db, a, [x], ct)).Count > 0; var sees = Sees(a, x, links, await Acted(db, id, a.Id, ct), reach, orphan); if (sees == View.None) return null;
        // Without the vessel the person learns its name, as the appraisal states it, and nothing else about it.
        var vessel = await db.Vessels.AsNoTracking().SingleAsync(v => v.Id == vesselId, ct); var others = await Others(db, x, ct);
        string[] steps = [.. CrewAppraisalPolicy.Steps.Where(s => s.From == x.State && (orphan || !CrewAppraisalPolicy.Orphaned(s.Action)) && Refusal(h, a, x, s, links, others, new string('x', 10)) == null).Select(s => s.Action)];
        var full = sees == View.Full; var template = await db.AppraisalTemplates.AsNoTracking().SingleAsync(t => t.Id == x.TemplateId, ct); var questions = Open<AppraisalTemplateContent>(template.ContentJson); var content = Open<AppraisalContent>(x.ContentJson);
        var names = await CrewPlanningEndpoints.Names(h, db, a, [x.PersonId], ct); var mine = a.Id == x.AppraiserId;
        var history = await db.CrewAppraisalRevisions.AsNoTracking().Where(r => r.AppraisalId == id).OrderByDescending(r => r.Revision).Take(300).Select(r => new CrewAppraisalHistoryDto(r.Revision, r.Action, r.State, r.ActorId, r.Reason, r.Comment, r.SavedAt)).ToArrayAsync(ct);
        var plans = full ? await db.CrewAppraisalTrainings.AsNoTracking().Where(p => p.AppraisalId == id).Select(p => new CrewAppraisalPlanDto(p.NeedId, p.ItemId)).ToArrayAsync(ct) : [];
        return new(x.Id, x.VesselId, vessel.Code, vessel.Name, names.GetValueOrDefault(x.PersonId) ?? new(x.PersonId, null, "Unavailable"), links.Own.Contains(x.PersonId), x.Rank, x.TemplateId, template.Code, template.VersionNo, questions, x.Reason, x.PeriodFrom, x.PeriodTo, x.State, x.Version, x.AppraiserId,
            full ? content : null, full ? CrewAppraisalPolicy.Overall(content, questions) : null,
            x.Acknowledgement == null ? null : new(x.Acknowledgement, x.Acknowledgement != CrewAppraisalPolicy.Self, x.AcknowledgedBy!.Value, x.AcknowledgedAt!.Value, x.Witness, x.SignedOn, full ? x.Comment : null), x.ReviewerId, x.ClosedAt,
            mine && x.State == CrewAppraisalPolicy.Draft ? CrewAppraisalPolicy.Missing(content, questions, x.PeriodTo, Today(h)) : [], steps,
            mine && x.State == CrewAppraisalPolicy.Draft && Acts(h, a, CrewAppraisalPolicy.WritePermission) && !links.Ever.Contains(x.PersonId), full && x.State is not (CrewAppraisalPolicy.Draft or CrewAppraisalPolicy.Withdrawn) && reach && Acts(h, a, "training.plan"), plans,
            full ? history : [.. history.Select(r => r with { Reason = null, Comment = null })], x.CreatedAt, x.SavedAt,
            [.. (await Statements(db, x, ct)).Select(s => full ? s : s with { Comment = null })], steps.Contains("RECORD_PAPER") ? await Paper(h, db, a, x, others, ct) : null,
            steps.Contains("REASSIGN") ? await Able(db, Writers(h, a.TenantId)(vessel), x.PersonId, ct) : []);
    }
    private static async Task<IResult> Detail(Guid id, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var a = RiskCommands.Actor(h);
        if (a == null || db.TenantId != a.TenantId) return await RiskCommands.Fail(h, ReadAction, 403, "permission_denied", id);
        if (!RiskCommands.Query(h, true, out var vessel)) return await RiskCommands.Fail(h, ReadAction, 400, "invalid_query", id);
        if (await Read(h, db, a, vessel, id, h.RequestAborted) is not { } dto) return await RiskCommands.Fail(h, ReadAction, 404, "resource_not_found", id);
        await RiskCommands.Audit(h, ReadAction, "Success", id); return Results.Json(dto, RiskCommands.Json);
    }

    // Everybody may open the list: without a permission it holds the own appraisals only, also those of a vessel the person has no access to (any more).
    private static async Task<IResult> Fleet(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var a = RiskCommands.Actor(h); var ct = h.RequestAborted; if (a == null || db.TenantId != a.TenantId) return await RiskCommands.Fail(h, ReadAction, 403, "permission_denied");
        if (!OperationVesselList.KnownKeys(h.Request.Query) || !OperationVesselList.OptionalVessel(h.Request.Query, out var filter)) return await RiskCommands.Fail(h, ReadAction, 400, "invalid_query");
        var mine = await Shown(db, a.Id).Where(x => filter == null || x.VesselId == filter).Select(x => x.Id).ToArrayAsync(ct); var reach = a.CanRead ? await OperationVesselList.Reach(db, a, filter, ct) : null;
        if (reach == null && mine.Length == 0) return await (a.CanRead ? RiskCommands.Fail(h, ReadAction, 404, "resource_not_found") : RiskCommands.Fail(h, ReadAction, 403, "permission_denied"));
        var g = new OperationFleet.Gate(null, a, reach ?? new(filter, [], [], false)); var ids = g.Reach.Ids; var links = await Linked(db, a.Id, ct); var own = links.Own;
        bool write = Has(a, CrewAppraisalPolicy.WritePermission), read = Has(a, CrewAppraisalPolicy.ReadPermission), review = Has(a, CrewAppraisalPolicy.ReviewPermission), witness = Has(a, CrewAppraisalPolicy.WitnessPermission);
        var orphans = review ? await Orphans(h, db, a, await db.CrewAppraisals.AsNoTracking().Where(x => ids.Contains(x.VesselId) && x.State == CrewAppraisalPolicy.Draft).OrderByDescending(x => x.SavedAt).Take(OperationFleet.Page).ToArrayAsync(ct), ct) : [];
        // The same rule as Sees; the query only keeps other people's rows out of the page limit.
        var rows = await db.CrewAppraisals.AsNoTracking().Where(x => mine.Contains(x.Id) || ids.Contains(x.VesselId) && (read || write && x.AppraiserId == a.Id || orphans.Contains(x.Id) || review && (x.State == CrewAppraisalPolicy.Acknowledged || x.State == CrewAppraisalPolicy.Closed) || witness && x.State == CrewAppraisalPolicy.Shared ||
            db.CrewAppraisalRevisions.Any(r => r.AppraisalId == x.Id && r.ActorId == a.Id))).OrderByDescending(x => x.SavedAt).ThenBy(x => x.Id).Take(OperationFleet.Page + 1).ToArrayAsync(ct);
        var page = rows.Take(OperationFleet.Page).ToArray(); var pageIds = page.Select(x => x.Id).ToArray(); var acted = (await db.CrewAppraisalRevisions.AsNoTracking().Where(r => pageIds.Contains(r.AppraisalId) && r.ActorId == a.Id).Select(r => r.AppraisalId).Distinct().ToArrayAsync(ct)).ToHashSet();
        var shown = page.Where(x => Sees(a, x, links, acted.Contains(x.Id), ids.Contains(x.VesselId), orphans.Contains(x.Id)) != View.None).ToArray(); var vesselIds = shown.Select(x => x.VesselId).Distinct().ToArray(); var vessels = await db.Vessels.AsNoTracking().Where(v => vesselIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, ct); var names = await CrewPlanningEndpoints.Names(h, db, a, shown.Select(x => x.PersonId), ct); var templates = shown.Select(x => x.TemplateId).Distinct().ToArray();
        var titles = await db.AppraisalTemplates.AsNoTracking().Where(t => templates.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Code + " · " + t.VersionNo, ct); var acts = Acts(h, a, CrewAppraisalPolicy.WritePermission);
        var items = shown.Select(x => { var vessel = vessels[x.VesselId]; var open = acts && ids.Contains(x.VesselId) && x.State == CrewAppraisalPolicy.Draft && x.AppraiserId == a.Id && !links.Ever.Contains(x.PersonId);
            return new CrewAppraisalRow(x.Id, vessel.Id, vessel.Code, vessel.Name, names.GetValueOrDefault(x.PersonId) ?? new(x.PersonId, null, "Unavailable"), own.Contains(x.PersonId), x.Rank, titles.GetValueOrDefault(x.TemplateId), x.Reason, x.PeriodFrom, x.PeriodTo, x.State, x.Version, x.Acknowledgement, open, open, x.SavedAt); }).ToArray();
        return await OperationFleet.Answer(h, db, ReadAction, g, x => x != null && x.CanRead == a.CanRead, items, rows.Length > OperationFleet.Page, v => acts && (ids.Contains(v) || g.Reach.Scoped.Any(s => s.Id == v)));
    }

    // For the appraiser: who served on the vessel in the last two years, and the templates in force.
    private static async Task<IResult> Options(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var a = RiskCommands.Actor(h); var ct = h.RequestAborted;
        if (!Has(a, CrewAppraisalPolicy.WritePermission) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, ReadAction, 403, "permission_denied");
        if (!RiskCommands.Query(h, true, out var id)) return await RiskCommands.Fail(h, ReadAction, 400, "invalid_query");
        if (!await RiskCommands.Vessels(db, a, id).AnyAsync(ct)) return await RiskCommands.Fail(h, ReadAction, 404, "resource_not_found");
        var since = Today(h).AddYears(-2); var ever = (await Linked(db, a.Id, ct)).Ever;
        var rows = await db.CrewAssignments.AsNoTracking().Where(x => x.VesselId == id && x.From != null && x.From <= Today(h) && (x.To == null || x.To >= since) && !ever.Contains(x.PersonId)).OrderBy(x => x.Id).Take(Choices + 1).ToArrayAsync(ct);
        var names = await CrewPlanningEndpoints.Names(h, db, a, rows.Select(r => r.PersonId), ct); var ranks = await db.CrewPositions.AsNoTracking().Where(p => p.VesselId == id).ToDictionaryAsync(p => p.Id, p => p.Rank, ct);
        var templates = await db.AppraisalTemplates.AsNoTracking().Where(t => t.State == CrewAppraisalPolicy.Approved).OrderBy(t => t.Code).Take(Choices).ToArrayAsync(ct);
        var dto = new CrewAppraisalOptionsDto([.. rows.Take(Choices).Select(r => new CrewAppraisalPersonDto(names.GetValueOrDefault(r.PersonId) ?? new(r.PersonId, null, "Unavailable"), r.PositionId is { } p ? ranks.GetValueOrDefault(p) : null, r.From!.Value, r.To))],
            [.. templates.Select(t => { var c = Open<AppraisalTemplateContent>(t.ContentJson); return new CrewAppraisalTemplateOptionDto(t.Id, t.Code, t.VersionNo, c.Title!, c.AllRanks, c.Ranks); })], rows.Length > Choices);
        await RiskCommands.Audit(h, ReadAction, "Success", id); return Results.Json(dto, RiskCommands.Json);
    }
}
