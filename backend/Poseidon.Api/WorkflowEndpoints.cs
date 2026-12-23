using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowCreateCommand([property: JsonRequired] Guid Id, [property: JsonRequired] Guid CompanyId, [property: JsonRequired] string Code, [property: JsonRequired] string SubjectType, string? Name);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowDraftCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] WorkflowContent Content);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowSimulateCommand([property: JsonRequired] long ExpectedRevision, [property: JsonRequired] WorkflowSample Sample)
{ public override string ToString() => nameof(WorkflowSimulateCommand); }

// Held: the reader has the permission. It does not say that the owning module accepts this reader's decision on a given record.
public sealed record WorkflowStepDto(string Code, string? Permission, bool Appointment, bool HumanOnly, string[] Excluded, string[] After, string[] Outcomes, bool Held);
// UXF-06: the vessel of the record (null when the record belongs to no vessel or the vessel is not in the reader's scope).
public sealed record WorkflowWaitingRowDto(Guid Id, string? Reference, string? Title, string State, DateTimeOffset? At, string Href, Guid? VesselId = null, string? VesselName = null);
// State: AVAILABLE, NOT_COLLECTED, OWNER_SCREEN or UNAVAILABLE. Total is null unless the list was read; Partial: some records could not be counted.
public sealed record WorkflowWaitingDto(string State, int? Total, bool Partial, WorkflowWaitingRowDto[] Rows);
// Processes: AUD-11 links to the source process catalogue P-01 ... P-24; always REVIEW_REQUIRED proposals (WorkflowProcessMap).
public sealed record WorkflowSubjectDto(string Code, string Group, string? Href, string[] WaitingStates, WorkflowStepDto[] Steps, WorkflowWaitingDto Waiting, WorkflowProcessLink[] Processes);
// State: OTHER_SCREEN, NOT_IMPLEMENTED or NOT_CONFIGURED. Nothing here can be changed.
public sealed record WorkflowSettingDto(string Key, string State, string? Href);
public sealed record WorkflowStepsDto(DateTimeOffset AsOf, WorkflowSubjectDto[] Subjects, WorkflowSettingDto[] Settings, bool CanReadDefinitions, string SourceVersion);

public sealed record WorkflowRowDto(Guid Id, ReviewCompanyDto Company, string SubjectType, string Code, string? Name, string? Risk, int VersionNo, int? ApprovedVersionNo, int? PublishedVersionNo, string State, string RuntimeState, DateTimeOffset SavedAt);
public sealed record WorkflowPageDto(WorkflowRowDto[] Items, int Offset, int Limit, bool HasMore, bool CanWrite);
public sealed record WorkflowOptionsDto(ReviewCompanyDto[] Companies, ReviewPersonDto[] People, string[] SubjectTypes);
public sealed record WorkflowVersionDto(int VersionNo, string State, DateTimeOffset SavedAt, WorkflowContent Content);
// RuntimeState: NOT_PUBLISHED or PUBLISHED. ActivationBlockers: what is still missing before a person can publish the approved version. OpenRuns: runs of any version.
public sealed record WorkflowDefinitionDto(Guid Id, ReviewCompanyDto Company, string SubjectType, string Code, int VersionNo, long Revision, uint Version, string State, string ContentHash, int? ApprovedVersionNo, int? PublishedVersionNo, string RuntimeState, int OpenRuns,
    string[] Missing, string[] ActivationBlockers, WorkflowContent Content, WorkflowStepDto[] ModuleSteps, WorkflowField[] Fields, WorkflowProcessLink[] Processes, DefinitionEventDto[] History, ReviewPersonDto[] People, WorkflowVersionDto[] OtherVersions,
    bool CanEdit, bool CanSubmit, bool CanDecide, bool CanApprove, bool CanRevise, bool CanRetire, bool CanSimulate, bool CanPublish, bool CanUnpublish, string Provenance, DateTimeOffset SavedAt, string SourceVersion);

// 13.02 paragraph:111 "Workflow & Approval Engine"; 54.03 Rev4. Part 1 reads the approval steps the modules really have. Part 2 keeps versioned
// texts about them and publishes an approved one. WorkflowSettingEndpoints holds the company calendar and the approver mapping, WorkflowRunEndpoints
// the runs. The modules own their rules, and no definition can loosen, replace or bypass one. A confidential safety report is in none of them.
public static partial class WorkflowEndpoints
{
    private const string Read = "WorkflowDefinitionRead", Command = "WorkflowDefinitionCommand", Incomplete = "workflow_incomplete", Published = "PUBLISHED", NotPublished = "NOT_PUBLISHED";
    private const int Page = 25, WaitingRows = 10;

    internal static bool CanRead(TrustedActor? a) => a?.CanRead == true && a.Permissions.Contains(WorkflowPolicy.ReadPermission);
    // A definition belongs to a company, so a vessel-only grant does not open it.
    internal static bool CanReadDefinitions(TrustedActor? a) => CanRead(a) && (a!.TenantWideRead || a.TenantWideManage);
    internal static bool CanWrite(TrustedActor? a) => CanReadDefinitions(a) && a!.HasWriteAttribution && a.Permissions.Contains(WorkflowPolicy.DraftPermission);
    internal static bool CanApprove(TrustedActor? a) => CanReadDefinitions(a) && a!.HasWriteAttribution && a.Permissions.Contains(WorkflowPolicy.ApprovePermission);
    internal static bool CanPublish(TrustedActor? a) => CanReadDefinitions(a) && a!.HasWriteAttribution && a.Permissions.Contains(WorkflowPolicy.PublishPermission);
    // Every step is an attributed act of exactly one human membership: an automation or AI principal is refused.
    private static bool Publisher(HttpContext h, TrustedActor a) => CanPublish(a) && CertificateRenewalEndpoints.Human(h, a);
    private static bool Writer(HttpContext h, TrustedActor a) => CanWrite(a) && CertificateRenewalEndpoints.Human(h, a);
    private static bool Approver(HttpContext h, TrustedActor a) => CanApprove(a) && CertificateRenewalEndpoints.Human(h, a);

    public static void MapWorkflows(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/workflows").RequireAuthorization("DirectoryRead");
        g.MapGet("/steps", (HttpContext h, PoseidonDbContext db) => Steps(h, db)).WithName("WorkflowStepList").Produces<WorkflowStepsDto>();
        g.MapGet("/definitions", (HttpContext h, PoseidonDbContext db) => List(h, db)).WithName("WorkflowDefinitionList").Produces<WorkflowPageDto>();
        g.MapGet("/definition-options", (HttpContext h, PoseidonDbContext db) => Options(h, db)).WithName("WorkflowDefinitionOptions").Produces<WorkflowOptionsDto>();
        g.MapGet("/definitions/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => Detail(id, h, db)).WithName("WorkflowDefinitionRead").Produces<WorkflowDefinitionDto>();
        g.MapPost("/definitions", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<WorkflowCreateCommand>(h, db, "WorkflowDefinitionCreate", Command, false, null, null,
                (a, _) => Writer(h, a), c => c.Id, Create, Fresh(h)))
            .WithName("WorkflowDefinitionCreate").Accepts<WorkflowCreateCommand>("application/json").Produces<WorkflowDefinitionDto>();
        g.MapPut("/definitions/{id:guid}/draft", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<WorkflowDraftCommand>(h, db, "WorkflowDefinitionDraftSave", Command, false, id, null,
                (a, _) => Writer(h, a), _ => id, c => SaveDraft(c, h), Fresh(h)))
            .WithName("WorkflowDefinitionDraftSave").Accepts<WorkflowDraftCommand>("application/json").Produces<WorkflowDefinitionDto>();
        g.MapPost("/definitions/{id:guid}/submit", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<DefinitionSubmitCommand>(h, db, "WorkflowDefinitionSubmit", Command, false, id, null,
                (a, _) => Writer(h, a), _ => id, c => Submit(c, h), Fresh(h)))
            .WithName("WorkflowDefinitionSubmit").Accepts<DefinitionSubmitCommand>("application/json").Produces<WorkflowDefinitionDto>().Produces<RiskFailure>(422);
        g.MapPost("/definitions/{id:guid}/decision", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<DefinitionDecisionCommand>(h, db, "WorkflowDefinitionDecide", Command, false, id, null,
                (a, _) => Approver(h, a), _ => id, c => Decide(c, h), Fresh(h)))
            .WithName("WorkflowDefinitionDecide").Accepts<DefinitionDecisionCommand>("application/json").Produces<WorkflowDefinitionDto>().Produces<RiskFailure>(422);
        g.MapPost("/definitions/{id:guid}/revise", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<DefinitionReasonCommand>(h, db, "WorkflowDefinitionRevise", Command, false, id, null,
                (a, _) => Writer(h, a), _ => id, Revise, Fresh(h)))
            .WithName("WorkflowDefinitionRevise").Accepts<DefinitionReasonCommand>("application/json").Produces<WorkflowDefinitionDto>();
        g.MapPost("/definitions/{id:guid}/retire", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<DefinitionReasonCommand>(h, db, "WorkflowDefinitionRetire", Command, false, id, null,
                (a, _) => Writer(h, a), _ => id, Retire, Fresh(h)))
            .WithName("WorkflowDefinitionRetire").Accepts<DefinitionReasonCommand>("application/json").Produces<WorkflowDefinitionDto>();
        g.MapPost("/definitions/{id:guid}/publish", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<DefinitionReasonCommand>(h, db, "WorkflowDefinitionPublish", Command, false, id, null,
                (a, _) => Publisher(h, a), _ => id, c => Publish(c, h), Fresh(h)))
            .WithName("WorkflowDefinitionPublish").Accepts<DefinitionReasonCommand>("application/json").Produces<WorkflowDefinitionDto>().Produces<RiskFailure>(422);
        g.MapPost("/definitions/{id:guid}/unpublish", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<DefinitionReasonCommand>(h, db, "WorkflowDefinitionUnpublish", Command, false, id, null,
                (a, _) => Publisher(h, a), _ => id, Unpublish, Fresh(h)))
            .WithName("WorkflowDefinitionUnpublish").Accepts<DefinitionReasonCommand>("application/json").Produces<WorkflowDefinitionDto>();
        MapSettings(g); MapRuns(g);
        // Not a write: values a person typed in are evaluated and returned to that person only. Nothing is stored, sent or started.
        g.MapPost("/definitions/{id:guid}/simulate", (Guid id, HttpContext h, PoseidonDbContext db) => Simulate(id, h, db))
            .WithName("WorkflowDefinitionSimulate").Accepts<WorkflowSimulateCommand>("application/json").Produces<WorkflowRun>();
    }

    private static WorkflowContent Content(string json) => JsonSerializer.Deserialize<WorkflowContent>(json, RiskCommands.Json) ?? throw new InvalidDataException("workflow_definition_content_unavailable");
    private static WorkflowSubject Subject(string code) => WorkflowCatalog.Definable(code) ?? throw new InvalidDataException("workflow_subject_unavailable");
    private static string Hash(WorkflowDefinition d) => RegisterStorage.Hash(string.Join(':', d.Id, d.VersionNo.ToString(CultureInfo.InvariantCulture), d.SubjectType, d.ContentJson));
    private static RiskOutcome Failed(DefinitionStep s) => s.Failure == "integration_definition_incomplete" ? RiskOutcome.Fail(422, Incomplete, s.Missing) :
        RiskOutcome.Fail(s.Failure switch { "invalid_request" => 400, "separation_of_duties" => 403, _ => 409 }, s.Failure!);
    private static RiskOutcome Refused(string code) => RiskOutcome.Fail(code == "invalid_request" ? 400 : 422, code);
    // With an active company in the session only that company's definitions exist for the caller.
    private static IQueryable<WorkflowDefinition> Visible(PoseidonDbContext db, TrustedActor a) => a.ActiveCompanyId is { } company ? db.WorkflowDefinitions.Where(d => d.CompanyId == company) : db.WorkflowDefinitions;
    private static IQueryable<Company> Companies(PoseidonDbContext db, TrustedActor a) => a.ActiveCompanyId is { } company ? db.Companies.AsNoTracking().Where(c => c.Id == company) : db.Companies.AsNoTracking();

    // ---- The steps that exist -----------------------------------------------------------
    // The rule of the owning module decides whether a record type is in the answer at all.
    internal static bool CanReadSubject(TrustedActor a, WorkflowSubject s) => a.CanRead && s.Code switch
    {
        _ when s.Section != null => CommandDashboardReader.CanRead(a, s.Section),
        "RISK_TEMPLATE" => RiskTemplateEndpoints.CanRead(a),
        "MANAGEMENT_OF_CHANGE" => MocEndpoints.CanRead(a),
        "TUG_DAILY_LOG" => a.CanReadTug,
        "DEFECT_CLOSURE" => DefectAssetContextReader.CanRead(a),
        "LEAVE_REQUEST" or "LEAVE_CANCELLATION" => HrEndpoints.Allowed(a, "hr.leave.read"),
        "EMPLOYMENT_CONTRACT" => HrEndpoints.Allowed(a, "hr.contract.read"),
        "EMPLOYMENT_TRANSFER" => HrEndpoints.Allowed(a, "hr.transfer.read"),
        "EMPLOYMENT_EXIT" => HrEndpoints.Allowed(a, "hr.employment.read"),
        "SHIFT_ROSTER" => HrEndpoints.Allowed(a, "hr.shift.roster.read"),
        "CONNECTOR_DEFINITION" => IntegrationDefinitionEndpoints.CanRead(a, IntegrationPolicy.Connector),
        "MAPPING_DEFINITION" => IntegrationDefinitionEndpoints.CanRead(a, IntegrationPolicy.Mapping),
        WorkflowCatalog.Definition => CanReadDefinitions(a),
        _ => false,
    };
    private static WorkflowStepDto[] StepRows(TrustedActor a, WorkflowSubject s) =>
        [.. s.Steps.Select(x => new WorkflowStepDto(x.Code, x.Permission, x.Appointment, x.HumanOnly, x.Excluded, x.After, x.Outcomes, x.Permission != null && a.Permissions.Contains(x.Permission)))];

    private static async Task<IResult> Steps(HttpContext h, PoseidonDbContext db)
    {
        var (found, failure) = await ReadGate(h, db, CanRead); if (failure != null) return failure;
        var a = found!; var access = MetricEndpoints.AccessHash(a); var ct = h.RequestAborted; var now = RiskCommands.Now(h); var rows = new List<WorkflowSubjectDto>();
        var links = WorkspaceLensPolicy.Available(a, null, null).ToDictionary(x => x.Key, x => x.Href);
        await using (var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct))
        {
            var vessels = await MetricEndpoints.Vessels(a.Scope(db.Vessels.AsNoTracking()), ct); var reader = new CommandDashboardReader(h, db, a, vessels, null, now, ct);
            foreach (var s in WorkflowCatalog.Subjects.Where(s => CanReadSubject(a, s)))
                rows.Add(new(s.Code, s.Group, links.GetValueOrDefault(s.Screen), s.Waiting, StepRows(a, s), await Waiting(db, a, s, reader, vessels, ct), WorkflowProcessMap.For(s.Code)));
            await tx.RollbackAsync(ct);
        }
        // A permission or grant withdrawn while the lists were read denies the answer.
        if (RiskCommands.Actor(h) is not { } live || MetricEndpoints.AccessHash(live) != access) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        await RiskCommands.Audit(h, Read, "Success");
        // 54.03 §9: a delegation is a record of the user administration and always ends; the delegate acts and is refused as that person. Times come from
        // the approved calendar and the approver mapping of the company, which are entered on this screen.
        WorkflowSettingDto[] settings = [new("delegation", "OTHER_SCREEN", links.GetValueOrDefault("user-admin")), new("deadline", "THIS_SCREEN", null), new("reminder", "THIS_SCREEN", null), new("escalation", "THIS_SCREEN", null)];
        return Results.Json(new WorkflowStepsDto(now, [.. rows], settings, CanReadDefinitions(a), WorkflowPolicy.SourceVersion), RiskCommands.Json);
    }

    private static async Task<WorkflowWaitingDto> Waiting(PoseidonDbContext db, TrustedActor a, WorkflowSubject s, CommandDashboardReader reader, MetricVessel[] vessels, CancellationToken ct)
    {
        static WorkflowWaitingDto None(string state) => new(state, null, false, []);
        if (s.Section == null && !s.OwnQueue) return None("OWNER_SCREEN");
        if (s.Section != null)
        {
            if (vessels.Length > MetricRegistry.MaxSourceVessels && s.Code != "PARAMETER_CHANGE") return None(CommandDashboards.Unavailable);
            // null: the reader may see the type, but no visible vessel can have such a record.
            if (await reader.Read(s.Section) is not { } section) return None(CommandDashboards.NotCollected);
            if (section.State != CommandDashboards.Available) return None(section.State == CommandDashboards.NotCollected ? section.State : CommandDashboards.Unavailable);
            // The renewal list also holds renewals that still wait for a writer or an authority; it is read completely, so it can be narrowed here.
            var narrow = s.Code == "CERTIFICATE_RENEWAL"; var waiting = narrow ? reader.Candidates.Where(r => r.Section == s.Section && s.Waiting.Contains(r.State)).ToArray() : section.Rows;
            return new(section.State, narrow ? waiting.Length : section.Total, section.Partial, [.. waiting.Where(r => r.Href != null).Take(WaitingRows).Select(r => new WorkflowWaitingRowDto(r.SourceId, r.Reference, r.Title, r.State, r.At, r.Href!, r.VesselId, VesselName(vessels, r.VesselId)))]);
        }
        // Lists that no existing work list holds. Only identifiers, states and times: a person's leave, contract or exit is named on the owner screen.
        async Task<WorkflowWaitingDto> List(IQueryable<Guid> recorded, IQueryable<Waits> waits, Func<Waits, string> href)
        {
            if (!await recorded.AnyAsync(ct)) return None(CommandDashboards.NotCollected);
            var page = await waits.OrderBy(r => r.At).ThenBy(r => r.Id).Take(WaitingRows).ToArrayAsync(ct);
            return new(CommandDashboards.Available, await waits.CountAsync(ct), false, [.. page.Select(r => new WorkflowWaitingRowDto(r.Id, r.Reference, null, r.State, r.At, href(r), r.VesselId, VesselName(vessels, r.VesselId)))]);
        }
        static string People(Waits _) => "/app/people-workspace";
        switch (s.Code)
        {
            case "RISK_TEMPLATE":
                return await List(db.RiskTemplates.Select(t => t.Id), db.RiskTemplateRevisions.AsNoTracking().Where(r => r.Status == RiskPolicy.InReview).Join(db.RiskTemplates.AsNoTracking(), r => r.TemplateId, t => t.Id,
                    (r, t) => new Waits { Id = t.Id, Reference = t.TemplateCode, State = r.Status, At = r.SavedAt }), r => "/app/risk-template-library?id=" + r.Id);
            case "MANAGEMENT_OF_CHANGE":
                var scope = a.Scope(db.Vessels.AsNoTracking()); var changes = db.MocRecords.AsNoTracking().Where(r => scope.Any(v => v.Id == r.VesselId));
                return await List(changes.Select(r => r.Id), changes.Where(r => r.State == MocPolicy.InReview).Select(r => new Waits { Id = r.Id, Reference = r.MocNo, State = r.State, At = r.SavedAt, VesselId = r.VesselId }), r => $"/app/management-of-change/{r.VesselId}?id={r.Id}");
            case "LEAVE_REQUEST" or "LEAVE_CANCELLATION":
                var state = s.Waiting[0]; return await List(db.HrLeaveRequests.Select(r => r.Id), db.HrLeaveRequests.AsNoTracking().Where(r => r.State == state).Select(r => new Waits { Id = r.Id, State = r.State, At = r.SubmittedAt }), People);
            case "EMPLOYMENT_CONTRACT":
                return await List(db.HrContracts.Select(r => r.Id), db.HrContracts.AsNoTracking().Where(r => r.State == "InReview").Select(r => new Waits { Id = r.Id, Reference = r.Code, State = r.State, At = r.SubmittedAt }), People);
            case "EMPLOYMENT_TRANSFER":
                return await List(db.HrTransfers.Select(r => r.Id), db.HrTransfers.AsNoTracking().Where(r => r.State == "InReview" || r.State == "PartlyApproved").Select(r => new Waits { Id = r.Id, State = r.State, At = r.SubmittedAt }), People);
            case "EMPLOYMENT_EXIT":
                return await List(db.HrExitPlans.Select(r => r.Id), db.HrExitPlans.AsNoTracking().Where(r => r.State == "InReview").Select(r => new Waits { Id = r.Id, State = r.State, At = r.SubmittedAt }), People);
            case "SHIFT_ROSTER":
                return await List(db.HrShiftRosters.Select(r => r.Id), db.HrShiftRosters.AsNoTracking().Where(r => r.State == "InReview").Select(r => new Waits { Id = r.Id, State = r.State, At = r.SubmittedAt }), People);
            case "CONNECTOR_DEFINITION" or "MAPPING_DEFINITION":
                var definitions = IntegrationDefinitionEndpoints.Visible(db, a, s.Code == "CONNECTOR_DEFINITION" ? IntegrationPolicy.Connector : IntegrationPolicy.Mapping).AsNoTracking();
                return await List(definitions.Select(d => d.Id), definitions.Where(d => d.State == IntegrationPolicy.InReview).Select(d => new Waits { Id = d.Id, Reference = d.Code, State = d.State, At = d.SavedAt }), r => $"/app/{s.Screen}?id={r.Id}");
            default:
                var own = Visible(db, a).AsNoTracking();
                return await List(own.Select(d => d.Id), own.Where(d => d.State == IntegrationPolicy.InReview).Select(d => new Waits { Id = d.Id, Reference = d.Code, State = d.State, At = d.SavedAt }), r => $"/app/{s.Screen}?id={r.Id}");
        }
    }
    private static string? VesselName(MetricVessel[] vessels, Guid? id) => id is { } v ? vessels.FirstOrDefault(x => x.Id == v)?.Name : null;
    private sealed class Waits { public Guid Id { get; init; } public string? Reference { get; init; } public string State { get; init; } = ""; public DateTimeOffset? At { get; init; } public Guid? VesselId { get; init; } }

    // ---- Commands ----------------------------------------------------------------------
    private static async Task<(WorkflowDefinition? Row, RiskOutcome? Failure)> Tracked<T>(RiskContext<T> c, uint version, string? hash = null)
    {
        var id = c.RouteId!.Value; var d = await Visible(c.Db, c.Actor).SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        return d == null ? (null, RiskOutcome.Fail(404, "resource_not_found")) : d.Version != version || hash != null && d.Hash != hash ? (null, RiskOutcome.Fail(409, "version_conflict")) : (d, null);
    }
    private static WorkflowDefinitionRevision Entry(WorkflowDefinition d, string code, string? reason) => new() { TenantId = d.TenantId, DefinitionId = d.Id, Revision = d.Revision, VersionNo = d.VersionNo, State = d.State, ReasonCode = code, Reason = reason,
        ContentJson = d.ContentJson, Hash = d.Hash, ActorId = d.ActorId, SavedAt = d.SavedAt };
    // The head moves first, so a concurrent command on the same definition loses.
    private static async Task<RiskOutcome> Save<T>(RiskContext<T> c, WorkflowDefinition d, string state, string code, string? reason, WorkflowDefinitionDecision? decision = null)
    {
        d.Revision++; d.State = state; d.ActorId = c.Actor.Id; d.SavedAt = c.Now; if (code != "RETIRE") d.Provenance = "UserDeclaredUnverified";
        if (state == IntegrationPolicy.Approved) { d.ApprovedRevision = d.Revision; d.ApprovedVersionNo = d.VersionNo; }
        await c.Db.SaveChangesAsync(c.Ct);
        c.Db.WorkflowDefinitionRevisions.Add(Entry(d, code, reason)); if (decision != null) c.Db.WorkflowDefinitionDecisions.Add(decision);
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(d.Id, d.Revision);
    }
    private static async Task<RiskOutcome> Create(RiskContext<WorkflowCreateCommand> c)
    {
        var cmd = c.Command;
        if (cmd.Id == Guid.Empty || !WorkflowPolicy.Code(cmd.Code) || cmd.Name != null && !RiskPolicy.TextShort(cmd.Name) || WorkflowCatalog.Definable(cmd.SubjectType) is not { } subject) return RiskOutcome.Fail(400, "invalid_request");
        if (SecretText.Looks(cmd.Name)) return Refused("secret_material_not_allowed");
        if (!await Companies(c.Db, c.Actor).AnyAsync(x => x.Id == cmd.CompanyId, c.Ct)) return RiskOutcome.Fail(422, "company_unavailable");
        if (await c.Db.WorkflowDefinitions.AnyAsync(d => d.Id == cmd.Id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        if (await c.Db.WorkflowDefinitions.AnyAsync(d => d.CompanyId == cmd.CompanyId && d.Code == cmd.Code, c.Ct)) return RiskOutcome.Fail(409, "duplicate_code");
        // A new text starts with the steps the module has today, never with an empty page.
        var row = new WorkflowDefinition { TenantId = c.Actor.TenantId, CompanyId = cmd.CompanyId, Id = cmd.Id, SubjectType = subject.Code, Code = cmd.Code,
            ContentJson = JsonSerializer.Serialize(WorkflowPolicy.Template(subject) with { Name = cmd.Name }, RiskCommands.Json),
            AuthorsJson = RiskCommands.WithAuthor("[]", c.Actor.Id), CreatedBy = c.Actor.Id, ActorId = c.Actor.Id, SavedAt = c.Now };
        row.Hash = Hash(row); c.Db.WorkflowDefinitions.Add(row); await c.Db.SaveChangesAsync(c.Ct);
        c.Db.WorkflowDefinitionRevisions.Add(Entry(row, "CREATE", null)); await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, 1);
    }
    private static IEnumerable<Guid> PeopleIn(WorkflowContent c) => c.Nodes.SelectMany(n => n.Named).Concat(c.OwnerId is { } owner ? [owner] : []);
    private static async Task<RiskOutcome> SaveDraft(RiskContext<WorkflowDraftCommand> c, HttpContext h)
    {
        var (d, failure) = await Tracked(c, c.Command.ExpectedVersion); if (failure != null) return failure;
        var content = c.Command.Content; if (WorkflowPolicy.Check(content, Subject(d!.SubjectType)) is { } refused) return Refused(refused);
        if (WorkflowPolicy.Texts(content).Any(SecretText.Looks)) return Refused("secret_material_not_allowed");
        var step = IntegrationPolicy.Edit(d.State); if (step.ToState == null) return Failed(step);
        // A draft takes only people with a current account; a stored person who left may stay in the text and then blocks the review.
        var stored = PeopleIn(Content(d.ContentJson)).ToHashSet(); var current = ManagementReviewEndpoints.People(h, d.TenantId).Select(p => p.Id).ToHashSet();
        if (PeopleIn(content).Any(p => !stored.Contains(p) && !current.Contains(p))) return RiskOutcome.Fail(422, "person_unavailable");
        var json = JsonSerializer.Serialize(content, RiskCommands.Json); if (System.Text.Encoding.UTF8.GetByteCount(json) > WorkflowPolicy.MaxBytes) return RiskOutcome.Fail(400, "invalid_request");
        d.ContentJson = json; d.Hash = Hash(d); d.AuthorsJson = RiskCommands.WithAuthor(d.AuthorsJson, c.Actor.Id);
        return await Save(c, d, step.ToState, "EDIT", null);
    }
    // The same list at submission, at approval and on the screen, always against the current module steps and accounts.
    private static string[] Missing(HttpContext h, WorkflowDefinition d, WorkflowContent content)
    {
        var current = ManagementReviewEndpoints.People(h, d.TenantId).Select(p => p.Id).ToHashSet(); var missing = WorkflowPolicy.Missing(content, Subject(d.SubjectType)).ToList();
        if (content.OwnerId is { } owner && !current.Contains(owner)) missing.Add("owner_account");
        missing.AddRange(content.Nodes.Where(n => n.Named.Any(p => !current.Contains(p))).Select(n => "named_account:" + n.Id));
        return [.. missing];
    }
    private static async Task<RiskOutcome> Submit(RiskContext<DefinitionSubmitCommand> c, HttpContext h)
    {
        var (d, failure) = await Tracked(c, c.Command.ExpectedVersion, c.Command.ContentHash ?? ""); if (failure != null) return failure;
        var step = IntegrationPolicy.Submit(d!.State, Missing(h, d, Content(d.ContentJson))); if (step.ToState == null) return Failed(step);
        d.SubmittedBy = c.Actor.Id; d.AuthorsJson = RiskCommands.WithAuthor(d.AuthorsJson, c.Actor.Id);
        return await Save(c, d, step.ToState, "SUBMIT", null);
    }
    private static async Task<RiskOutcome> Decide(RiskContext<DefinitionDecisionCommand> c, HttpContext h)
    {
        var cmd = c.Command; var (d, failure) = await Tracked(c, cmd.ExpectedVersion, cmd.ContentHash ?? ""); if (failure != null) return failure;
        var step = IntegrationPolicy.Decide(d!.State, cmd.Decision, cmd.Reason, c.Actor.Id, RiskCommands.AuthorIds(d.AuthorsJson), d.SubmittedBy); if (step.ToState == null) return Failed(step);
        if (SecretText.Looks(cmd.Reason)) return Refused("secret_material_not_allowed");
        // UAT5 T26: a person named in the definition (owner or approval step) never approves the text that gives them that authority.
        if (SelfAuthorizationPolicy.Blocks(cmd.Decision, c.Actor.Id, PeopleIn(Content(d.ContentJson)))) return RiskOutcome.Fail(403, "self_authorization");
        // The module's steps or an account may have changed since the submission: an approval is given on the current list only.
        if (step.ToState == IntegrationPolicy.Approved && Missing(h, d, Content(d.ContentJson)) is { Length: > 0 } missing) return RiskOutcome.Fail(422, Incomplete, missing);
        return await Save(c, d, step.ToState, cmd.Decision, cmd.Reason, new() { TenantId = d.TenantId, Id = Guid.NewGuid(), DefinitionId = d.Id, Revision = d.Revision, Decision = cmd.Decision, ContentHash = d.Hash, Reason = cmd.Reason,
            AuthorsJson = d.AuthorsJson, SubmittedBy = d.SubmittedBy!.Value, ActorId = c.Actor.Id, DecidedAt = c.Now });
    }
    private static async Task<RiskOutcome> Revise(RiskContext<DefinitionReasonCommand> c)
    {
        var (d, failure) = await Tracked(c, c.Command.ExpectedVersion); if (failure != null) return failure;
        var step = IntegrationPolicy.Revise(d!.State, c.Command.Reason); if (step.ToState == null) return Failed(step);
        if (SecretText.Looks(c.Command.Reason)) return Refused("secret_material_not_allowed");
        d.VersionNo++; d.SubmittedBy = null; d.Hash = Hash(d); d.AuthorsJson = RiskCommands.WithAuthor(d.AuthorsJson, c.Actor.Id);
        return await Save(c, d, step.ToState, "REVISE", c.Command.Reason);
    }
    private static async Task<RiskOutcome> Retire(RiskContext<DefinitionReasonCommand> c)
    {
        var (d, failure) = await Tracked(c, c.Command.ExpectedVersion); if (failure != null) return failure;
        // Open runs keep their pinned version, so they do not hold a definition back. New runs stop with the publication.
        var step = IntegrationPolicy.Retire(d!.State, c.Command.Reason, false); if (step.ToState == null) return Failed(step);
        if (SecretText.Looks(c.Command.Reason)) return Refused("secret_material_not_allowed");
        if (await c.Db.WorkflowPublications.SingleOrDefaultAsync(p => p.DefinitionId == d.Id && p.EndedAt == null, c.Ct) is { } open) (open.EndedBy, open.EndedAt) = (c.Actor.Id, c.Now);
        return await Save(c, d, step.ToState, "RETIRE", c.Command.Reason);
    }

    // ---- Publication -------------------------------------------------------------------
    private static async Task<string?> ApprovedText(PoseidonDbContext db, WorkflowDefinition d, CancellationToken ct) => d.ApprovedRevision is { } r && d.State != IntegrationPolicy.Retired ?
        await db.WorkflowDefinitionRevisions.AsNoTracking().Where(x => x.DefinitionId == d.Id && x.Revision == r).Select(x => x.ContentJson).SingleAsync(ct) : null;
    private static async Task<string[]> PublishBlockers(HttpContext h, PoseidonDbContext db, WorkflowDefinition d, CancellationToken ct)
    {
        var text = await ApprovedText(db, d, ct); var ready = WorkflowPolicy.PublishBlockers(text != null, await Approved(db, d.CompanyId, WorkflowSettingPolicy.Calendar, "", ct) != null, await Approved(db, d.CompanyId, WorkflowSettingPolicy.Approvers, d.SubjectType, ct) != null);
        if (text == null) return ready;
        // The approved text is checked again against the module's current steps and the current accounts: a run needs people who can act.
        var content = Content(text); var settings = h.RequestServices.GetRequiredService<FederationSettings>();
        return [.. ready, .. WorkflowPolicy.Issues(content, Subject(d.SubjectType)),
            .. content.Nodes.Where(n => n is { Kind: WorkflowPolicy.Approval, Step: null } && n.Named.Count(p => WorkflowPeople.Holds(settings, d.TenantId, p, null)) < WorkflowRuntime.Needed(n)).Select(n => "named_permission:" + n.Id)];
    }
    private static async Task<RiskOutcome> Publish(RiskContext<DefinitionReasonCommand> c, HttpContext h)
    {
        var (d, failure) = await Tracked(c, c.Command.ExpectedVersion); if (failure != null) return failure;
        if (!RiskPolicy.Reason(c.Command.Reason)) return RiskOutcome.Fail(400, "invalid_request");
        if (SecretText.Looks(c.Command.Reason)) return Refused("secret_material_not_allowed");
        // Whoever wrote or submitted a version does not put it into use.
        if (RiskCommands.AuthorIds(d!.AuthorsJson).Contains(c.Actor.Id)) return RiskOutcome.Fail(403, "separation_of_duties");
        if (await PublishBlockers(h, c.Db, d, c.Ct) is { Length: > 0 } blockers) return RiskOutcome.Fail(422, Incomplete, blockers);
        var open = await c.Db.WorkflowPublications.SingleOrDefaultAsync(p => p.CompanyId == d.CompanyId && p.SubjectType == d.SubjectType && p.EndedAt == null, c.Ct);
        if (open != null && open.DefinitionId == d.Id && open.DefinitionRevision == d.ApprovedRevision) return RiskOutcome.Fail(409, "invalid_state");
        if (open != null) { (open.EndedBy, open.EndedAt) = (c.Actor.Id, c.Now); await c.Db.SaveChangesAsync(c.Ct); }
        c.Db.WorkflowPublications.Add(new() { TenantId = d.TenantId, CompanyId = d.CompanyId, Id = Guid.NewGuid(), SubjectType = d.SubjectType, DefinitionId = d.Id, DefinitionRevision = d.ApprovedRevision!.Value, VersionNo = d.ApprovedVersionNo!.Value,
            PublishedBy = c.Actor.Id, PublishedAt = c.Now, Reason = c.Command.Reason });
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(d.Id, d.Revision);
    }
    private static async Task<RiskOutcome> Unpublish(RiskContext<DefinitionReasonCommand> c)
    {
        var (d, failure) = await Tracked(c, c.Command.ExpectedVersion); if (failure != null) return failure;
        if (!RiskPolicy.Reason(c.Command.Reason)) return RiskOutcome.Fail(400, "invalid_request");
        if (await c.Db.WorkflowPublications.SingleOrDefaultAsync(p => p.DefinitionId == d!.Id && p.EndedAt == null, c.Ct) is not { } open) return RiskOutcome.Fail(409, "invalid_state");
        (open.EndedBy, open.EndedAt) = (c.Actor.Id, c.Now); await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(d!.Id, d.Revision);
    }

    private static async Task<IResult> Simulate(Guid id, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (!RiskCommands.Query(h, false, out _)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h);
        if (!CanWrite(a) && !CanApprove(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied", id);
        try { await h.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(h); }
        catch (AntiforgeryValidationException) { return await RiskCommands.Fail(h, Read, 403, "csrf_invalid", id); }
        if (await RiskCommands.Body<WorkflowSimulateCommand>(h, ct) is not { } cmd) return await RiskCommands.Fail(h, Read, 400, "invalid_request", id);
        var d = await Visible(db, a).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct); if (d == null) return await RiskCommands.Fail(h, Read, 404, "resource_not_found", id);
        if (d.Revision != cmd.ExpectedRevision) return await RiskCommands.Fail(h, Read, 409, "version_conflict", id);
        var content = Content(d.ContentJson); var subject = Subject(d.SubjectType);
        if (WorkflowPolicy.Issues(content, subject).Length > 0) return await RiskCommands.Fail(h, Read, 422, Incomplete, id);
        if (!WorkflowPolicy.ValidSample(content, subject, cmd.Sample)) return await RiskCommands.Fail(h, Read, 400, "invalid_request", id);
        var result = WorkflowPolicy.Simulate(content, cmd.Sample); await RiskCommands.Audit(h, Read, "Success", id);
        return Results.Json(result, RiskCommands.Json);
    }

    // ---- Reads -------------------------------------------------------------------------
    private static async Task<(TrustedActor? Actor, IResult? Failure)> ReadGate(HttpContext h, PoseidonDbContext db, Func<TrustedActor?, bool> allowed, string[]? extra = null)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (!RiskCommands.Query(h, false, out _, extra)) return (null, await RiskCommands.Fail(h, Read, 400, "invalid_query"));
        var actor = RiskCommands.Actor(h);
        return allowed(actor) && db.TenantId == actor!.TenantId ? (actor, null) : (null, await RiskCommands.Fail(h, Read, 403, "permission_denied"));
    }
    private static Task<ReviewCompanyDto[]> CompanyRows(PoseidonDbContext db, TrustedActor a, CancellationToken ct) => Companies(db, a).OrderBy(c => c.Code).Select(c => new ReviewCompanyDto(c.Id, c.Code, c.Name)).ToArrayAsync(ct);

    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        var (found, failure) = await ReadGate(h, db, CanReadDefinitions, ["offset"]); if (failure != null) return failure;
        var a = found!; var offset = 0;
        if (h.Request.Query.ContainsKey("offset") && (!int.TryParse(h.Request.Query["offset"], NumberStyles.None, CultureInfo.InvariantCulture, out offset) || offset > 100000)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var companies = (await CompanyRows(db, a, h.RequestAborted)).ToDictionary(c => c.Id);
        var rows = await Visible(db, a).AsNoTracking().OrderByDescending(d => d.SavedAt).ThenBy(d => d.Id).Skip(offset).Take(Page + 1).ToArrayAsync(h.RequestAborted);
        var ids = rows.Select(d => d.Id).ToArray(); var published = await db.WorkflowPublications.AsNoTracking().Where(p => ids.Contains(p.DefinitionId) && p.EndedAt == null).ToDictionaryAsync(p => p.DefinitionId, p => p.VersionNo, h.RequestAborted);
        var items = rows.Take(Page).Select(d =>
        {
            var c = Content(d.ContentJson); return new WorkflowRowDto(d.Id, companies[d.CompanyId], d.SubjectType, d.Code, c.Name, c.Risk, d.VersionNo, d.ApprovedVersionNo, published.TryGetValue(d.Id, out var v) ? v : null, d.State, published.ContainsKey(d.Id) ? Published : NotPublished, d.SavedAt);
        }).ToArray();
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(new WorkflowPageDto(items, offset, Page, rows.Length > Page, Writer(h, a)), RiskCommands.Json);
    }
    private static async Task<IResult> Options(HttpContext h, PoseidonDbContext db)
    {
        var (a, failure) = await ReadGate(h, db, CanWrite); if (failure != null) return failure;
        var companies = await CompanyRows(db, a!, h.RequestAborted); await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(new WorkflowOptionsDto(companies, ManagementReviewEndpoints.People(h, a!.TenantId), WorkflowCatalog.DefinableCodes), RiskCommands.Json);
    }
    private static async Task<IResult> Detail(Guid id, HttpContext h, PoseidonDbContext db)
    {
        var (actor, failure) = await ReadGate(h, db, CanReadDefinitions); if (failure != null) return failure;
        var dto = await Describe(h, db, actor!, id, h.RequestAborted); if (dto == null) return await RiskCommands.Fail(h, Read, 404, "resource_not_found", id);
        await RiskCommands.Audit(h, Read, "Success", id);
        return Results.Json(dto, RiskCommands.Json);
    }
    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> Fresh(HttpContext h) => async (db, actor, _, id, ct) => await Describe(h, db, actor, id, ct);

    private static async Task<WorkflowDefinitionDto?> Describe(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid id, CancellationToken ct)
    {
        var d = await Visible(db, a).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct); if (d == null) return null;
        var company = await db.Companies.AsNoTracking().Where(c => c.Id == d.CompanyId).Select(c => new ReviewCompanyDto(c.Id, c.Code, c.Name)).SingleAsync(ct);
        var revisions = db.WorkflowDefinitionRevisions.AsNoTracking().Where(r => r.DefinitionId == id);
        var history = await revisions.OrderByDescending(r => r.Revision).Take(50).Select(r => new DefinitionEventDto(r.Revision, r.VersionNo, r.State, r.ReasonCode, r.Reason, r.SavedAt, r.ActorId)).ToArrayAsync(ct);
        // The last text of every earlier version: a decided text stays readable after a new version is opened.
        var versions = (await revisions.Where(r => r.VersionNo < d.VersionNo && !revisions.Any(n => n.VersionNo == r.VersionNo && n.Revision > r.Revision)).OrderByDescending(r => r.VersionNo).Take(20).ToArrayAsync(ct))
            .Select(v => new WorkflowVersionDto(v.VersionNo, v.State, v.SavedAt, Content(v.ContentJson))).ToArray();
        var content = Content(d.ContentJson); var subject = Subject(d.SubjectType); var missing = Missing(h, d, content); var write = Writer(h, a); var why = new string('x', 10);
        var publication = await db.WorkflowPublications.AsNoTracking().SingleOrDefaultAsync(p => p.DefinitionId == id && p.EndedAt == null, ct); var blockers = await PublishBlockers(h, db, d, ct); var runs = await db.WorkflowInstances.CountAsync(i => i.DefinitionId == id && i.EndedAt == null, ct);
        var named = history.Select(e => e.ActorId).Concat(PeopleIn(content)).Concat(versions.SelectMany(v => PeopleIn(v.Content))).ToHashSet();
        var decides = Approver(h, a) && IntegrationPolicy.Decide(d.State, "RETURN", why, a.Id, RiskCommands.AuthorIds(d.AuthorsJson), d.SubmittedBy).ToState != null;
        return new(d.Id, company, d.SubjectType, d.Code, d.VersionNo, d.Revision, d.Version, d.State, d.Hash, d.ApprovedVersionNo, publication?.VersionNo, publication == null ? NotPublished : Published, runs, missing, blockers, content, StepRows(a, subject), subject.Fields, WorkflowProcessMap.For(d.SubjectType), history,
            [.. ManagementReviewEndpoints.People(h, a.TenantId).Where(p => named.Contains(p.Id))], versions, write && IntegrationPolicy.Edit(d.State).ToState != null, write && IntegrationPolicy.Submit(d.State, missing).ToState != null,
            decides, decides && !SelfAuthorizationPolicy.Blocks("APPROVE", a.Id, PeopleIn(content)), write && IntegrationPolicy.Revise(d.State, why).ToState != null,
            write && IntegrationPolicy.Retire(d.State, why, false).ToState != null, (CanWrite(a) || CanApprove(a)) && WorkflowPolicy.Issues(content, subject).Length == 0,
            Publisher(h, a) && blockers.Length == 0 && publication?.DefinitionRevision != d.ApprovedRevision && !RiskCommands.AuthorIds(d.AuthorsJson).Contains(a.Id), Publisher(h, a) && publication != null, d.Provenance, d.SavedAt, WorkflowPolicy.SourceVersion);
    }
}
