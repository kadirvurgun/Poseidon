using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowSettingCreateCommand([property: JsonRequired] Guid Id, [property: JsonRequired] Guid CompanyId, [property: JsonRequired] string Kind, string? SubjectType);
// Exactly one of Calendar and Approvers, as the kind of the setting needs it.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowSettingDraftCommand([property: JsonRequired] uint ExpectedVersion, WorkflowCalendarContent? Calendar, WorkflowApproversContent? Approvers);
public sealed record WorkflowCompanySettingRowDto(Guid Id, ReviewCompanyDto Company, string Kind, string? SubjectType, string? Name, int VersionNo, int? ApprovedVersionNo, string State, DateTimeOffset SavedAt);
public sealed record WorkflowCompanySettingsDto(WorkflowCompanySettingRowDto[] Items, ReviewCompanyDto[] Companies, string[] SubjectTypes, bool CanWrite);
// An example of the saved text: when that many working minutes from AsOf would end. Null: the calendar has no working time for it.
public sealed record WorkflowDueExampleDto(int Minutes, DateTimeOffset? DueAt);
public sealed record WorkflowCompanySettingDto(Guid Id, ReviewCompanyDto Company, string Kind, string? SubjectType, int VersionNo, long Revision, uint Version, string State, string ContentHash, int? ApprovedVersionNo, string[] Missing,
    WorkflowCalendarContent? Calendar, WorkflowApproversContent? Approvers, WorkflowStepDto[] ModuleSteps, DateTimeOffset AsOf, WorkflowDueExampleDto[] Examples, DefinitionEventDto[] History, ReviewPersonDto[] People,
    bool CanEdit, bool CanSubmit, bool CanDecide, bool CanApprove, bool CanRevise, bool CanRetire, string Provenance, DateTimeOffset SavedAt);

// 54.03 §9 and the approver mapping: entered by the company, approved by a third person, versioned. A run pins the approved revision, so a later
// version changes no task that is already open.
public static partial class WorkflowEndpoints
{
    private static void MapSettings(RouteGroupBuilder g)
    {
        g.MapGet("/settings", (HttpContext h, PoseidonDbContext db) => SettingList(h, db)).WithName("WorkflowSettingList").Produces<WorkflowCompanySettingsDto>();
        g.MapGet("/settings/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => SettingDetail(id, h, db)).WithName("WorkflowSettingRead").Produces<WorkflowCompanySettingDto>();
        g.MapPost("/settings", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<WorkflowSettingCreateCommand>(h, db, "WorkflowSettingCreate", Command, false, null, null,
                (a, _) => Writer(h, a), c => c.Id, CreateSetting, FreshSetting(h)))
            .WithName("WorkflowSettingCreate").Accepts<WorkflowSettingCreateCommand>("application/json").Produces<WorkflowCompanySettingDto>();
        g.MapPut("/settings/{id:guid}/draft", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<WorkflowSettingDraftCommand>(h, db, "WorkflowSettingDraftSave", Command, false, id, null,
                (a, _) => Writer(h, a), _ => id, c => SaveSetting(c, h), FreshSetting(h)))
            .WithName("WorkflowSettingDraftSave").Accepts<WorkflowSettingDraftCommand>("application/json").Produces<WorkflowCompanySettingDto>();
        g.MapPost("/settings/{id:guid}/submit", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<DefinitionSubmitCommand>(h, db, "WorkflowSettingSubmit", Command, false, id, null,
                (a, _) => Writer(h, a), _ => id, c => SubmitSetting(c, h), FreshSetting(h)))
            .WithName("WorkflowSettingSubmit").Accepts<DefinitionSubmitCommand>("application/json").Produces<WorkflowCompanySettingDto>().Produces<RiskFailure>(422);
        g.MapPost("/settings/{id:guid}/decision", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<DefinitionDecisionCommand>(h, db, "WorkflowSettingDecide", Command, false, id, null,
                (a, _) => Approver(h, a), _ => id, c => DecideSetting(c, h), FreshSetting(h)))
            .WithName("WorkflowSettingDecide").Accepts<DefinitionDecisionCommand>("application/json").Produces<WorkflowCompanySettingDto>().Produces<RiskFailure>(422);
        g.MapPost("/settings/{id:guid}/revise", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<DefinitionReasonCommand>(h, db, "WorkflowSettingRevise", Command, false, id, null,
                (a, _) => Writer(h, a), _ => id, ReviseSetting, FreshSetting(h)))
            .WithName("WorkflowSettingRevise").Accepts<DefinitionReasonCommand>("application/json").Produces<WorkflowCompanySettingDto>();
        g.MapPost("/settings/{id:guid}/retire", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<DefinitionReasonCommand>(h, db, "WorkflowSettingRetire", Command, false, id, null,
                (a, _) => Writer(h, a), _ => id, RetireSetting, FreshSetting(h)))
            .WithName("WorkflowSettingRetire").Accepts<DefinitionReasonCommand>("application/json").Produces<WorkflowCompanySettingDto>();
    }

    private static T Text<T>(string json) => JsonSerializer.Deserialize<T>(json, RiskCommands.Json) ?? throw new InvalidDataException("workflow_setting_content_unavailable");
    private static IQueryable<WorkflowSetting> VisibleSettings(PoseidonDbContext db, TrustedActor a) => a.ActiveCompanyId is { } company ? db.WorkflowSettings.Where(d => d.CompanyId == company) : db.WorkflowSettings;
    private static string Hash(WorkflowSetting s) => RegisterStorage.Hash(string.Join(':', s.Id, s.VersionNo.ToString(CultureInfo.InvariantCulture), s.Kind, s.SubjectType, s.ContentJson));
    // The revision that new runs use: the last approved one of a setting that is not retired. A new draft does not take it away.
    private static Task<WorkflowSetting?> Approved(PoseidonDbContext db, Guid company, string kind, string subject, CancellationToken ct) =>
        db.WorkflowSettings.AsNoTracking().SingleOrDefaultAsync(s => s.CompanyId == company && s.Kind == kind && s.SubjectType == subject && s.State != IntegrationPolicy.Retired && s.ApprovedRevision != null, ct);
    private static string[] Missing(HttpContext h, WorkflowSetting s)
    {
        if (s.Kind == WorkflowSettingPolicy.Calendar) return WorkflowSettingPolicy.Missing(Text<WorkflowCalendarContent>(s.ContentJson));
        var content = Text<WorkflowApproversContent>(s.ContentJson); var subject = Subject(s.SubjectType); var settings = h.RequestServices.GetRequiredService<FederationSettings>();
        // Only people who can really take the step: a current human account with the permission the module asks for.
        return [.. WorkflowSettingPolicy.Missing(content, subject),
            .. content.Steps.Where(x => x.People.Any(p => !WorkflowPeople.Holds(settings, s.TenantId, p, subject.Steps.Single(y => y.Code == x.Step)))).Select(x => "step_permission:" + x.Step),
            .. content.EscalationId is { } e && WorkflowPeople.Find(settings, s.TenantId, e) == null ? ["escalation_account"] : Array.Empty<string>()];
    }
    private static async Task<(WorkflowSetting? Row, RiskOutcome? Failure)> TrackedSetting<T>(RiskContext<T> c, uint version, string? hash = null)
    {
        var id = c.RouteId!.Value; var s = await VisibleSettings(c.Db, c.Actor).SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        return s == null ? (null, RiskOutcome.Fail(404, "resource_not_found")) : s.Version != version || hash != null && s.Hash != hash ? (null, RiskOutcome.Fail(409, "version_conflict")) : (s, null);
    }
    private static WorkflowSettingRevision Entry(WorkflowSetting s, string code, string? reason) => new() { TenantId = s.TenantId, SettingId = s.Id, Revision = s.Revision, VersionNo = s.VersionNo, State = s.State, ReasonCode = code, Reason = reason,
        ContentJson = s.ContentJson, Hash = s.Hash, ActorId = s.ActorId, SavedAt = s.SavedAt };
    private static async Task<RiskOutcome> Save<T>(RiskContext<T> c, WorkflowSetting s, string state, string code, string? reason, WorkflowSettingDecision? decision = null)
    {
        s.Revision++; s.State = state; s.ActorId = c.Actor.Id; s.SavedAt = c.Now; if (code != "RETIRE") s.Provenance = "UserDeclaredUnverified";
        if (state == IntegrationPolicy.Approved) { s.ApprovedRevision = s.Revision; s.ApprovedVersionNo = s.VersionNo; }
        await c.Db.SaveChangesAsync(c.Ct);
        c.Db.WorkflowSettingRevisions.Add(Entry(s, code, reason)); if (decision != null) c.Db.WorkflowSettingDecisions.Add(decision);
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(s.Id, s.Revision);
    }
    private static async Task<RiskOutcome> CreateSetting(RiskContext<WorkflowSettingCreateCommand> c)
    {
        var cmd = c.Command; var calendar = cmd.Kind == WorkflowSettingPolicy.Calendar;
        if (cmd.Id == Guid.Empty || !WorkflowSettingPolicy.Kinds.Contains(cmd.Kind) || calendar != (cmd.SubjectType == null) || !calendar && WorkflowCatalog.Definable(cmd.SubjectType) == null) return RiskOutcome.Fail(400, "invalid_request");
        if (!await Companies(c.Db, c.Actor).AnyAsync(x => x.Id == cmd.CompanyId, c.Ct)) return RiskOutcome.Fail(422, "company_unavailable");
        var subject = cmd.SubjectType ?? "";
        if (await c.Db.WorkflowSettings.AnyAsync(s => s.Id == cmd.Id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        if (await c.Db.WorkflowSettings.AnyAsync(s => s.CompanyId == cmd.CompanyId && s.Kind == cmd.Kind && s.SubjectType == subject && s.State != IntegrationPolicy.Retired, c.Ct)) return RiskOutcome.Fail(409, "workflow_setting_exists");
        object empty = calendar ? new WorkflowCalendarContent(null, null, [], [], null) : new WorkflowApproversContent(null, [.. WorkflowCatalog.Definable(subject)!.Steps.Select(x => new WorkflowStepPeople(x.Code, [], null))], null, null, null, null, null);
        // Whoever wrote an earlier, retired setting for the same use does not approve a later one that may repeat it.
        var earlier = await c.Db.WorkflowSettings.AsNoTracking().Where(s => s.CompanyId == cmd.CompanyId && s.Kind == cmd.Kind && s.SubjectType == subject).Select(s => s.AuthorsJson).ToArrayAsync(c.Ct);
        var row = new WorkflowSetting { TenantId = c.Actor.TenantId, CompanyId = cmd.CompanyId, Id = cmd.Id, Kind = cmd.Kind, SubjectType = subject, ContentJson = JsonSerializer.Serialize(empty, empty.GetType(), RiskCommands.Json),
            AuthorsJson = RiskCommands.WithAuthor(JsonSerializer.Serialize(earlier.SelectMany(RiskCommands.AuthorIds).ToArray(), RiskCommands.Json), c.Actor.Id), CreatedBy = c.Actor.Id, ActorId = c.Actor.Id, SavedAt = c.Now };
        row.Hash = Hash(row); c.Db.WorkflowSettings.Add(row); await c.Db.SaveChangesAsync(c.Ct);
        c.Db.WorkflowSettingRevisions.Add(Entry(row, "CREATE", null)); await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, 1);
    }
    private static async Task<RiskOutcome> SaveSetting(RiskContext<WorkflowSettingDraftCommand> c, HttpContext h)
    {
        var (s, failure) = await TrackedSetting(c, c.Command.ExpectedVersion); if (failure != null) return failure;
        var calendar = s!.Kind == WorkflowSettingPolicy.Calendar; if (calendar ? c.Command is not { Calendar: not null, Approvers: null } : c.Command is not { Calendar: null, Approvers: not null }) return Refused("invalid_request");
        if ((calendar ? WorkflowSettingPolicy.Check(c.Command.Calendar) : WorkflowSettingPolicy.Check(c.Command.Approvers, Subject(s.SubjectType))) is { } refused) return Refused(refused);
        string?[] texts = calendar ? [c.Command.Calendar!.Name, c.Command.Calendar.Notes, .. c.Command.Calendar.Holidays.Select(x => x.Name)] : [c.Command.Approvers!.Name, c.Command.Approvers.Notes];
        if (texts.Any(SecretText.Looks)) return Refused("secret_material_not_allowed");
        var step = IntegrationPolicy.Edit(s.State); if (step.ToState == null) return Failed(step);
        if (!calendar)
        {
            var stored = WorkflowSettingPolicy.PeopleIn(Text<WorkflowApproversContent>(s.ContentJson)).ToHashSet(); var current = ManagementReviewEndpoints.People(h, s.TenantId).Select(p => p.Id).ToHashSet();
            if (WorkflowSettingPolicy.PeopleIn(c.Command.Approvers!).Any(p => !stored.Contains(p) && !current.Contains(p))) return RiskOutcome.Fail(422, "person_unavailable");
        }
        s.ContentJson = calendar ? JsonSerializer.Serialize(c.Command.Calendar, RiskCommands.Json) : JsonSerializer.Serialize(c.Command.Approvers, RiskCommands.Json);
        s.Hash = Hash(s); s.AuthorsJson = RiskCommands.WithAuthor(s.AuthorsJson, c.Actor.Id);
        return await Save(c, s, step.ToState, "EDIT", null);
    }
    private static async Task<RiskOutcome> SubmitSetting(RiskContext<DefinitionSubmitCommand> c, HttpContext h)
    {
        var (s, failure) = await TrackedSetting(c, c.Command.ExpectedVersion, c.Command.ContentHash ?? ""); if (failure != null) return failure;
        var step = IntegrationPolicy.Submit(s!.State, Missing(h, s)); if (step.ToState == null) return Failed(step);
        s.SubmittedBy = c.Actor.Id; s.AuthorsJson = RiskCommands.WithAuthor(s.AuthorsJson, c.Actor.Id);
        return await Save(c, s, step.ToState, "SUBMIT", null);
    }
    private static async Task<RiskOutcome> DecideSetting(RiskContext<DefinitionDecisionCommand> c, HttpContext h)
    {
        var cmd = c.Command; var (s, failure) = await TrackedSetting(c, cmd.ExpectedVersion, cmd.ContentHash ?? ""); if (failure != null) return failure;
        var step = IntegrationPolicy.Decide(s!.State, cmd.Decision, cmd.Reason, c.Actor.Id, RiskCommands.AuthorIds(s.AuthorsJson), s.SubmittedBy); if (step.ToState == null) return Failed(step);
        if (SecretText.Looks(cmd.Reason)) return Refused("secret_material_not_allowed");
        // UAT5 T26: a person named in an approver list (any step or the escalation contact) never approves the list that authorises them.
        if (s.Kind != WorkflowSettingPolicy.Calendar && SelfAuthorizationPolicy.Blocks(cmd.Decision, c.Actor.Id, WorkflowSettingPolicy.PeopleIn(Text<WorkflowApproversContent>(s.ContentJson))))
            return RiskOutcome.Fail(403, "self_authorization");
        if (step.ToState == IntegrationPolicy.Approved && Missing(h, s) is { Length: > 0 } missing) return RiskOutcome.Fail(422, Incomplete, missing);
        return await Save(c, s, step.ToState, cmd.Decision, cmd.Reason, new() { TenantId = s.TenantId, Id = Guid.NewGuid(), SettingId = s.Id, Revision = s.Revision, Decision = cmd.Decision, ContentHash = s.Hash, Reason = cmd.Reason,
            AuthorsJson = s.AuthorsJson, SubmittedBy = s.SubmittedBy!.Value, ActorId = c.Actor.Id, DecidedAt = c.Now });
    }
    private static async Task<RiskOutcome> ReviseSetting(RiskContext<DefinitionReasonCommand> c)
    {
        var (s, failure) = await TrackedSetting(c, c.Command.ExpectedVersion); if (failure != null) return failure;
        var step = IntegrationPolicy.Revise(s!.State, c.Command.Reason); if (step.ToState == null) return Failed(step);
        if (SecretText.Looks(c.Command.Reason)) return Refused("secret_material_not_allowed");
        s.VersionNo++; s.SubmittedBy = null; s.Hash = Hash(s); s.AuthorsJson = RiskCommands.WithAuthor(s.AuthorsJson, c.Actor.Id);
        return await Save(c, s, step.ToState, "REVISE", c.Command.Reason);
    }
    private static async Task<RiskOutcome> RetireSetting(RiskContext<DefinitionReasonCommand> c)
    {
        var (s, failure) = await TrackedSetting(c, c.Command.ExpectedVersion); if (failure != null) return failure;
        // Open runs keep their pinned revision. Without this setting no new run starts.
        var step = IntegrationPolicy.Retire(s!.State, c.Command.Reason, false); if (step.ToState == null) return Failed(step);
        return SecretText.Looks(c.Command.Reason) ? Refused("secret_material_not_allowed") : await Save(c, s, step.ToState, "RETIRE", c.Command.Reason);
    }

    private static async Task<IResult> SettingList(HttpContext h, PoseidonDbContext db)
    {
        var (a, failure) = await ReadGate(h, db, CanReadDefinitions); if (failure != null) return failure;
        var companies = await CompanyRows(db, a!, h.RequestAborted); var names = companies.ToDictionary(c => c.Id);
        // At most one live setting per company, kind and record type, so the list has a natural end. Retired ones stay readable by their link.
        var rows = await VisibleSettings(db, a!).AsNoTracking().Where(s => s.State != IntegrationPolicy.Retired).OrderBy(s => s.CompanyId).ThenBy(s => s.Kind).ThenBy(s => s.SubjectType).Take(500).ToArrayAsync(h.RequestAborted);
        var items = rows.Select(s => new WorkflowCompanySettingRowDto(s.Id, names[s.CompanyId], s.Kind, s.SubjectType == "" ? null : s.SubjectType,
            s.Kind == WorkflowSettingPolicy.Calendar ? Text<WorkflowCalendarContent>(s.ContentJson).Name : Text<WorkflowApproversContent>(s.ContentJson).Name, s.VersionNo, s.ApprovedVersionNo, s.State, s.SavedAt)).ToArray();
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(new WorkflowCompanySettingsDto(items, companies, WorkflowCatalog.DefinableCodes, Writer(h, a!)), RiskCommands.Json);
    }
    private static async Task<IResult> SettingDetail(Guid id, HttpContext h, PoseidonDbContext db)
    {
        var (a, failure) = await ReadGate(h, db, CanReadDefinitions); if (failure != null) return failure;
        if (await DescribeSetting(h, db, a!, id, h.RequestAborted) is not { } dto) return await RiskCommands.Fail(h, Read, 404, "resource_not_found", id);
        await RiskCommands.Audit(h, Read, "Success", id);
        return Results.Json(dto, RiskCommands.Json);
    }
    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> FreshSetting(HttpContext h) => async (db, actor, _, id, ct) => await DescribeSetting(h, db, actor, id, ct);
    private static async Task<WorkflowCompanySettingDto?> DescribeSetting(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid id, CancellationToken ct)
    {
        var s = await VisibleSettings(db, a).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct); if (s == null) return null;
        var company = await db.Companies.AsNoTracking().Where(c => c.Id == s.CompanyId).Select(c => new ReviewCompanyDto(c.Id, c.Code, c.Name)).SingleAsync(ct);
        var history = await db.WorkflowSettingRevisions.AsNoTracking().Where(r => r.SettingId == id).OrderByDescending(r => r.Revision).Take(50).Select(r => new DefinitionEventDto(r.Revision, r.VersionNo, r.State, r.ReasonCode, r.Reason, r.SavedAt, r.ActorId)).ToArrayAsync(ct);
        var calendar = s.Kind == WorkflowSettingPolicy.Calendar ? Text<WorkflowCalendarContent>(s.ContentJson) : null; var approvers = calendar == null ? Text<WorkflowApproversContent>(s.ContentJson) : null;
        var missing = Missing(h, s); var write = Writer(h, a); var why = new string('x', 10); var now = RiskCommands.Now(h); var people = ManagementReviewEndpoints.People(h, a.TenantId);
        var decides = Approver(h, a) && IntegrationPolicy.Decide(s.State, "RETURN", why, a.Id, RiskCommands.AuthorIds(s.AuthorsJson), s.SubmittedBy).ToState != null;
        return new(s.Id, company, s.Kind, s.SubjectType == "" ? null : s.SubjectType, s.VersionNo, s.Revision, s.Version, s.State, s.Hash, s.ApprovedVersionNo, missing, calendar, approvers, approvers == null ? [] : StepRows(a, Subject(s.SubjectType)), now,
            calendar is { TimeZone: not null } ? [.. new[] { 60, 480, 2400 }.Select(m => new WorkflowDueExampleDto(m, WorkflowSettingPolicy.Due(calendar, now, m)))] : [], history,
            // A writer chooses from the current accounts; a reader sees only the people who are in the text and its history.
            write ? people : [.. people.Where(p => history.Any(e => e.ActorId == p.Id) || approvers != null && WorkflowSettingPolicy.PeopleIn(approvers).Contains(p.Id))],
            write && IntegrationPolicy.Edit(s.State).ToState != null, write && IntegrationPolicy.Submit(s.State, missing).ToState != null,
            decides, decides && (approvers == null || !SelfAuthorizationPolicy.Blocks("APPROVE", a.Id, WorkflowSettingPolicy.PeopleIn(approvers))), write && IntegrationPolicy.Revise(s.State, why).ToState != null,
            write && IntegrationPolicy.Retire(s.State, why, false).ToState != null, s.Provenance, s.SavedAt);
    }
}
