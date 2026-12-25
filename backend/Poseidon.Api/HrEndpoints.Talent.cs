using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// HR-PARTIAL-SCREENS-20261207 (PO UAT 241-route coverage, U-01): position-definitions, training-plan, crew-qualification-review and
// crew-hr-dashboard. Every read and write is tenant-wide HR data behind its own permission (53.01 paragraph:102 training.plan/record/verify);
// every write goes through the audited HR command pipeline (Run). The software never verifies a completion, never decides a
// qualification and never shows a missing source as zero.
public sealed record HrTalentCapabilitiesDto(bool PositionRead, bool PositionWrite, bool TrainingRead, bool TrainingPlan, bool TrainingRecord, bool TrainingVerify,
    bool QualificationRead, bool QualificationWrite, bool QualificationDecide, bool DashboardRead);
public sealed record HrPositionLinkDto(Guid CrewPositionId, Guid VesselId, string VesselName, string Code, string? Rank, Guid? DefinitionId, long Revision, uint Version);
public sealed record HrPositionDefinitionDto(Guid Id, string Code, string Title, string? Department, string? RankLevel, string[] RequiredCertificates, string[] RequiredCompetences,
    string State, DateTimeOffset UpdatedAt, long Revision, uint Version, string[] AllowedActions, Guid[] LinkedPositionIds);
public sealed record HrPositionRevisionDto(long Revision, string Title, string? Department, string? RankLevel, string[] RequiredCertificates, string[] RequiredCompetences,
    string State, string Change, string? Reason, string ActorId, DateTimeOffset RecordedAt);
public sealed record HrPositionCatalogDto(HrPositionDefinitionDto[] Items, bool Truncated, HrPositionLinkDto[] VesselPositions, bool VesselPositionsTruncated, HrTalentCapabilitiesDto Capabilities);

public sealed record HrTrainingEventDto(long Revision, string Action, string State, string VerificationState, string? Reason, string ActorId, DateTimeOffset RecordedAt);
// FitnessForDuty is always NotDecidedHere: a completed or verified training is never shown as fitness for duty.
public sealed record HrTrainingPlanItemDto(Guid Id, Guid PersonId, HrPersonLabelDto? Person, Guid? VesselId, Guid? RequirementId, string? RequirementCode, string Title, string Source,
    string? DueDate, string? PlannedDate, string? Provider, string State, string? CompletedOn, string VerificationState, DateTimeOffset? VerifiedAt, string FitnessForDuty, string Timeliness,
    long Revision, uint Version, string[] AllowedActions, HrTrainingEventDto[] History, TrainingTypeRefDto? TrainingType, string TrainingTypeState);
public sealed record HrTrainingGapDto(Guid PersonId, HrPersonLabelDto? Person, Guid AssignmentId, Guid RequirementId, string RequirementType, string Reference, string? PositionCode, string Reason);
// GapState: NotRequested (no vessel chosen), Value, NotPermitted (no matrix read right) or NotConfigured (no crew assignment rule).
public sealed record HrTrainingPlanDto(HrTrainingPlanItemDto[] Items, bool Truncated, string GapState, HrTrainingGapDto[] Gaps, bool GapsTruncated, string Today, HrTalentCapabilitiesDto Capabilities);

public sealed record HrQualificationDecisionDto(long Sequence, string Decision, string Reason, string[] EvidenceRefs, string ReviewerId, DateTimeOffset DecidedAt);
public sealed record HrQualificationReviewDto(Guid Id, Guid PersonId, HrPersonLabelDto? Person, Guid? VesselId, Guid? PositionDefinitionId, string? PositionCode, string Subject, string State,
    string OpenedBy, DateTimeOffset OpenedAt, long Revision, uint Version, string[] AllowedActions, HrQualificationDecisionDto[] Decisions, string Authority);
public sealed record HrQualificationListDto(HrQualificationReviewDto[] Items, bool Truncated, HrTalentCapabilitiesDto Capabilities);

// State is Value, NotPermitted or NotConfigured (HrDashboardPolicy); Value is null unless State is Value.
public sealed record HrDashboardMetricDto(string Key, string State, int? Value, string Href);
public sealed record HrHeadcountDto(Guid Id, string Code, string Name, int Count);
public sealed record HrDashboardDto(string AsOf, int WindowDays, HrDashboardMetricDto[] Metrics, string CompanyHeadcountState, HrHeadcountDto[] Companies,
    string VesselHeadcountState, HrHeadcountDto[] Vessels, HrTalentCapabilitiesDto Capabilities);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrPositionDefinitionCommand(uint? ExpectedVersion, string? Code, string? Title, string? Department, string? RankLevel, string[]? RequiredCertificates,
    string[]? RequiredCompetences, string? Reason = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrPositionStatusCommand(uint? ExpectedVersion, string? Action, string? Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrPositionLinkCommand(uint? ExpectedVersion, Guid? DefinitionId);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrTrainingPlanCreateCommand(Guid? PersonId, Guid? VesselId, Guid? RequirementId, string? RequirementCode, string? Title, string? DueDate, string? PlannedDate, string? Provider,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? TrainingTypeId = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrTrainingPlanUpdateCommand(uint? ExpectedVersion, string? RequirementCode, string? Title, string? DueDate, string? PlannedDate, string? Provider,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? TrainingTypeId = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrTrainingPlanStepCommand(uint? ExpectedVersion, string? Action, string? CompletedOn = null, string? Reason = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrQualificationOpenCommand(Guid? PersonId, Guid? VesselId, Guid? PositionDefinitionId, string? Subject);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrQualificationDecisionCommand(uint? ExpectedVersion, string? Decision, string? Reason, string[]? EvidenceRefs);

public static partial class HrEndpoints
{
    private const int TalentPage = 200, GapPage = 300;
    internal static bool ShowsPositionCatalog(TrustedActor? a) => Allowed(a, "hr.position.read");
    internal static bool ShowsTrainingPlan(TrustedActor? a) => Allowed(a, "training.read");
    internal static bool ShowsQualificationReviews(TrustedActor? a) => Allowed(a, "hr.qualification.read");
    internal static bool ShowsHrDashboard(TrustedActor? a) => Allowed(a, "hr.dashboard.read");
    private static HrTalentCapabilitiesDto TalentCapabilities(HttpContext h, TrustedActor a) => new(Allowed(a, "hr.position.read"), Writes(a, "hr.position.write"),
        Allowed(a, "training.read"), Writes(a, "training.plan"), Writes(a, "training.record"), Decides(h, a, "training.verify"),
        Allowed(a, "hr.qualification.read"), Writes(a, "hr.qualification.write"), Decides(h, a, "hr.qualification.decide"), Allowed(a, "hr.dashboard.read"));
    private static DateOnly Today(DateTimeOffset now) => DateOnly.FromDateTime(now.UtcDateTime);

    private static void MapTalent(RouteGroupBuilder g)
    {
        g.MapGet("/position-definitions", (HttpContext h, string? state) => ListPositionDefinitions(h)).WithName("HrListPositionDefinitions")
            .WithSummary("Tenant position catalog with the vessel positions that refer to it").Produces<HrPositionCatalogDto>().ProducesProblem(400).Produces(401).ProducesProblem(403).Produces(503);
        g.MapGet("/position-definitions/{id:guid}/revisions", (Guid id, HttpContext h) => PositionRevisions(id, h)).WithName("HrListPositionDefinitionRevisions")
            .Produces<HrListDto<HrPositionRevisionDto>>().Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);
        Command<HrPositionDefinitionCommand, HrPositionDefinitionDto>(g.MapPost("/position-definitions", (Delegate)((HttpContext h) =>
            Run<HrPositionDefinitionCommand>(h, "HrPositionDefinitionCreate", "hr.position.write", null, null, CreatePositionDefinition, PositionDefinitionRepresentation))), "HrCreatePositionDefinition");
        Command<HrPositionDefinitionCommand, HrPositionDefinitionDto>(g.MapPut("/position-definitions/{id:guid}", (Guid id, HttpContext h) =>
            Run<HrPositionDefinitionCommand>(h, "HrPositionDefinitionUpdate", "hr.position.write", id, null, UpdatePositionDefinition, PositionDefinitionRepresentation)), "HrUpdatePositionDefinition");
        Command<HrPositionStatusCommand, HrPositionDefinitionDto>(g.MapPost("/position-definitions/{id:guid}/status", (Guid id, HttpContext h) =>
            Run<HrPositionStatusCommand>(h, "HrPositionDefinitionStatus", "hr.position.write", id, null, PositionDefinitionStatus, PositionDefinitionRepresentation)), "HrChangePositionDefinitionStatus");
        Command<HrPositionLinkCommand, HrPositionLinkDto>(g.MapPost("/position-links/{crewPositionId:guid}", (Guid crewPositionId, HttpContext h) =>
            Run<HrPositionLinkCommand>(h, "HrPositionLinkSave", "hr.position.write", crewPositionId, null, SavePositionLink, PositionLinkRepresentation)), "HrSavePositionLink");

        g.MapGet("/training-plan", (HttpContext h, string? personId, string? vesselId, string? state) => ListTrainingPlan(h)).WithName("HrListTrainingPlan")
            .WithSummary("Training plan items and, for one vessel, the matrix gaps without a plan item").Produces<HrTrainingPlanDto>().ProducesProblem(400).Produces(401).ProducesProblem(403).Produces(503);
        Command<HrTrainingPlanCreateCommand, HrTrainingPlanItemDto>(g.MapPost("/training-plan", (Delegate)((HttpContext h) =>
            Run<HrTrainingPlanCreateCommand>(h, "HrTrainingPlanCreate", "training.plan", null, null, CreateTrainingItem, TrainingItemRepresentation))), "HrCreateTrainingPlanItem");
        Command<HrTrainingPlanUpdateCommand, HrTrainingPlanItemDto>(g.MapPut("/training-plan/{id:guid}", (Guid id, HttpContext h) =>
            Run<HrTrainingPlanUpdateCommand>(h, "HrTrainingPlanUpdate", "training.plan", id, null, UpdateTrainingItem, TrainingItemRepresentation)), "HrUpdateTrainingPlanItem");
        Command<HrTrainingPlanStepCommand, HrTrainingPlanItemDto>(g.MapPost("/training-plan/{id:guid}/status", (Guid id, HttpContext h) =>
            Run<HrTrainingPlanStepCommand>(h, "HrTrainingPlanStatus", "training.plan", id, null, (c, i, _, cmd) => StepTrainingItem(c, i, cmd, ["Schedule", "Cancel"]), TrainingItemRepresentation)), "HrChangeTrainingPlanItemStatus");
        Command<HrTrainingPlanStepCommand, HrTrainingPlanItemDto>(g.MapPost("/training-plan/{id:guid}/completion", (Guid id, HttpContext h) =>
            Run<HrTrainingPlanStepCommand>(h, "HrTrainingPlanCompletion", "training.record", id, null, (c, i, _, cmd) => StepTrainingItem(c, i, cmd, ["Complete"]), TrainingItemRepresentation)), "HrRecordTrainingCompletion");
        Command<HrTrainingPlanStepCommand, HrTrainingPlanItemDto>(g.MapPost("/training-plan/{id:guid}/verification", (Guid id, HttpContext h) =>
            Run<HrTrainingPlanStepCommand>(h, "HrTrainingPlanVerification", "training.verify", id, null, VerifyTrainingItem, TrainingItemRepresentation)), "HrVerifyTrainingCompletion");

        g.MapGet("/qualification-reviews", (HttpContext h, string? personId, string? state) => ListQualificationReviews(h)).WithName("HrListQualificationReviews")
            .WithSummary("Recorded human qualification reviews with every decision").Produces<HrQualificationListDto>().ProducesProblem(400).Produces(401).ProducesProblem(403).Produces(503);
        Command<HrQualificationOpenCommand, HrQualificationReviewDto>(g.MapPost("/qualification-reviews", (Delegate)((HttpContext h) =>
            Run<HrQualificationOpenCommand>(h, "HrQualificationReviewOpen", "hr.qualification.write", null, null, OpenQualificationReview, QualificationRepresentation))), "HrOpenQualificationReview");
        Command<HrQualificationDecisionCommand, HrQualificationReviewDto>(g.MapPost("/qualification-reviews/{id:guid}/decision", (Guid id, HttpContext h) =>
            Run<HrQualificationDecisionCommand>(h, "HrQualificationReviewDecision", "hr.qualification.decide", id, null, DecideQualificationReview, QualificationRepresentation)), "HrDecideQualificationReview");

        g.MapGet("/dashboard", (Delegate)((HttpContext h) => GetHrDashboard(h))).WithName("HrGetDashboard")
            .WithSummary("HR manager counts; a source without a read right or a rule is NotPermitted or NotConfigured, never zero").Produces<HrDashboardDto>().ProducesProblem(400).Produces(401).ProducesProblem(403).Produces(503);
    }

    private static string? DayOrNull(DateOnly? value) => value is { } day ? Day(day) : null;
    // An absent date is null; a present but unreadable date is an error, never ignored.
    private static bool ReadDate(string? text, string field, Dictionary<string, string[]> errors, out DateOnly? value)
    {
        value = HrShiftPolicy.ParseDate(text);
        if (text != null && value == null) { errors[field] = ["date_required"]; return false; }
        return true;
    }
    private static string? Trimmed(string? value) => value?.Trim();

    // ---------- Position catalog ----------
    private static void PositionRevision(Ctx c, HrPositionDefinition row, string change, string? reason) => c.Db.HrPositionDefinitionRevisions.Add(new()
    {
        TenantId = row.TenantId, DefinitionId = row.Id, Revision = row.Revision, Title = row.Title, Department = row.Department, RankLevel = row.RankLevel,
        RequiredCertificates = row.RequiredCertificates, RequiredCompetences = row.RequiredCompetences, State = row.State, Change = change, Reason = reason, ActorId = c.ActorId, RecordedAt = c.Now
    });

    private static async Task<Outcome> CreatePositionDefinition(Ctx c, Guid? _, Guid? __, HrPositionDefinitionCommand cmd)
    {
        var errors = HrPositionCatalogPolicy.Validate(cmd.Code, true, cmd.Title, cmd.Department, cmd.RankLevel, cmd.RequiredCertificates, cmd.RequiredCompetences);
        if (cmd.ExpectedVersion != null) errors["expectedVersion"] = ["not_for_new_record"];
        if (cmd.Reason != null) errors["reason"] = ["not_for_new_record"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        var code = HrPositionCatalogPolicy.NormalizeCode(cmd.Code!);
        if (await c.Db.HrPositionDefinitions.AnyAsync(x => x.Code == code, c.Ct)) return Outcome.Fail(409, "hr_position_code_duplicate");
        var row = new HrPositionDefinition { TenantId = c.Actor.TenantId, Id = Guid.NewGuid(), Code = code, Title = cmd.Title!.Trim(), Department = Trimmed(cmd.Department), RankLevel = Trimmed(cmd.RankLevel),
            RequiredCertificates = HrPositionCatalogPolicy.References(cmd.RequiredCertificates), RequiredCompetences = HrPositionCatalogPolicy.References(cmd.RequiredCompetences),
            CreatedBy = c.ActorId, CreatedAt = c.Now, UpdatedBy = c.ActorId, UpdatedAt = c.Now };
        c.Db.HrPositionDefinitions.Add(row);
        PositionRevision(c, row, "Create", null);
        return Outcome.Ok(row.Id);
    }

    private static async Task<Outcome> UpdatePositionDefinition(Ctx c, Guid? id, Guid? _, HrPositionDefinitionCommand cmd)
    {
        var row = await c.Db.HrPositionDefinitions.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        var errors = HrPositionCatalogPolicy.Validate(cmd.Code, false, cmd.Title, cmd.Department, cmd.RankLevel, cmd.RequiredCertificates, cmd.RequiredCompetences);
        if (cmd.ExpectedVersion is null) errors["expectedVersion"] = ["required"];
        // An edit of a catalog position that other records refer to states why (versioned edits with a reason).
        if (!HrPositionCatalogPolicy.ValidText(cmd.Reason, HrPositionCatalogPolicy.ReasonMax, true)) errors["reason"] = ["text_1_500"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (row.State != HrPositionCatalogPolicy.Active) return Outcome.Fail(409, "invalid_transition");
        (row.Title, row.Department, row.RankLevel) = (cmd.Title!.Trim(), Trimmed(cmd.Department), Trimmed(cmd.RankLevel));
        (row.RequiredCertificates, row.RequiredCompetences) = (HrPositionCatalogPolicy.References(cmd.RequiredCertificates), HrPositionCatalogPolicy.References(cmd.RequiredCompetences));
        (row.UpdatedBy, row.UpdatedAt, row.Revision) = (c.ActorId, c.Now, checked(row.Revision + 1));
        PositionRevision(c, row, "Edit", cmd.Reason!.Trim());
        return Outcome.Ok(row.Id);
    }

    private static async Task<Outcome> PositionDefinitionStatus(Ctx c, Guid? id, Guid? _, HrPositionStatusCommand cmd)
    {
        var row = await c.Db.HrPositionDefinitions.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (cmd.ExpectedVersion is null) return Outcome.Fail(400, "validation_failed", Errors(("expectedVersion", "required")));
        var (failure, target) = HrPositionCatalogPolicy.Move(row.State, cmd.Action, cmd.Reason);
        if (failure is "reason_required" or "invalid_action") return Outcome.Fail(400, "validation_failed", Errors((failure == "reason_required" ? "reason" : "action", failure)));
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (failure != null) return Outcome.Fail(409, failure);
        (row.State, row.UpdatedBy, row.UpdatedAt, row.Revision) = (target!, c.ActorId, c.Now, checked(row.Revision + 1));
        PositionRevision(c, row, cmd.Action!, cmd.Reason!.Trim());
        return Outcome.Ok(row.Id);
    }

    // A vessel position refers to one active catalog position or to none; the crew position itself is not changed.
    private static async Task<Outcome> SavePositionLink(Ctx c, Guid? crewPositionId, Guid? _, HrPositionLinkCommand cmd)
    {
        var position = await c.Db.CrewPositions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == crewPositionId, c.Ct);
        if (position == null) return Outcome.Fail(404, "resource_not_found");
        if (cmd.DefinitionId == Guid.Empty) return Outcome.Fail(400, "validation_failed", Errors(("definitionId", "guid_or_null")));
        if (cmd.DefinitionId is { } definition && !await c.Db.HrPositionDefinitions.AnyAsync(x => x.Id == definition && x.State == HrPositionCatalogPolicy.Active, c.Ct))
            return Outcome.Fail(409, "hr_position_definition_inactive");
        var link = await c.Db.HrPositionLinks.SingleOrDefaultAsync(x => x.CrewPositionId == position.Id, c.Ct);
        if (link == null)
        {
            if (cmd.ExpectedVersion != null) return Outcome.Fail(409, "version_conflict");
            if (cmd.DefinitionId == null) return Outcome.Fail(409, "invalid_transition");
            c.Db.HrPositionLinks.Add(new() { TenantId = c.Actor.TenantId, CrewPositionId = position.Id, VesselId = position.VesselId, DefinitionId = cmd.DefinitionId, LinkedBy = c.ActorId, LinkedAt = c.Now });
            return Outcome.Ok(position.Id);
        }
        if (cmd.ExpectedVersion is null) return Outcome.Fail(400, "validation_failed", Errors(("expectedVersion", "required")));
        if (!Cas(c, link, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (link.DefinitionId == cmd.DefinitionId) return Outcome.Fail(409, "invalid_transition");
        (link.DefinitionId, link.LinkedBy, link.LinkedAt, link.Revision) = (cmd.DefinitionId, c.ActorId, c.Now, checked(link.Revision + 1));
        return Outcome.Ok(position.Id);
    }

    private static HrPositionDefinitionDto PositionDefinitionDto(TrustedActor a, HrPositionDefinition x, Guid[] linked)
    {
        var write = Writes(a, "hr.position.write");
        return new(x.Id, x.Code, x.Title, x.Department, x.RankLevel, x.RequiredCertificates, x.RequiredCompetences, x.State, x.UpdatedAt, x.Revision, x.Version,
            Actions((write && x.State == HrPositionCatalogPolicy.Active, "Edit"), (write && x.State == HrPositionCatalogPolicy.Active, "Retire"), (write && x.State == HrPositionCatalogPolicy.Retired, "Reactivate")), linked);
    }
    private static async Task<object?> PositionDefinitionRepresentation(Ctx c, Guid id) =>
        await c.Db.HrPositionDefinitions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, c.Ct) is { } row
            ? PositionDefinitionDto(c.Actor, row, await c.Db.HrPositionLinks.AsNoTracking().Where(x => x.DefinitionId == id).Select(x => x.CrewPositionId).ToArrayAsync(c.Ct)) : null;

    // The link version is PostgreSQL xmin (type xid): a CASE that mixes it with an integer literal is rejected (42804) and the read
    // failed with 503. The query keeps it nullable and the missing link becomes version 0 only after materialisation.
    private sealed record VesselPositionRow(Guid CrewPositionId, Guid VesselId, string VesselName, string Code, string? Rank, Guid? DefinitionId, long? Revision, uint? Version)
    {
        public HrPositionLinkDto Dto() => new(CrewPositionId, VesselId, VesselName, Code, Rank, DefinitionId, Revision ?? 0, Version ?? 0u);
    }
    // Filter before the constructor projection: EF cannot translate a Where over a positional record's members.
    private static IQueryable<VesselPositionRow> VesselPositions(PoseidonDbContext db, Guid? crewPositionId = null) =>
        from p in db.CrewPositions.AsNoTracking()
        where crewPositionId == null || p.Id == crewPositionId
        join v in db.Vessels.AsNoTracking() on new { p.TenantId, Id = p.VesselId } equals new { v.TenantId, v.Id }
        join l in db.HrPositionLinks.AsNoTracking() on new { p.TenantId, Id = p.Id } equals new { l.TenantId, Id = l.CrewPositionId } into links
        from l in links.DefaultIfEmpty()
        orderby v.Name, p.Code, p.Id
        select new VesselPositionRow(p.Id, p.VesselId, v.Name, p.Code, p.Rank, l == null ? null : l.DefinitionId, l == null ? null : l.Revision, l == null ? null : l.Version);

    private static async Task<object?> PositionLinkRepresentation(Ctx c, Guid crewPositionId) =>
        (await VesselPositions(c.Db, crewPositionId).SingleOrDefaultAsync(c.Ct))?.Dto();

    private static async Task<IResult> ListPositionDefinitions(HttpContext h)
    {
        var (actor, denied) = await Reader(h, "hr.position.read"); if (denied != null) return denied;
        if (!LeaveFilters(h, [], HrPositionCatalogPolicy.States, out _, out var state)) return await Fail(h, ReadAction, 400, "invalid_query");
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        var query = db.HrPositionDefinitions.AsNoTracking();
        if (state != null) query = query.Where(x => x.State == state);
        var rows = await query.OrderBy(x => x.Code).ThenBy(x => x.Id).Take(TalentPage + 1).ToArrayAsync(ct);
        var shown = rows.Take(TalentPage).ToArray();
        var positions = (await VesselPositions(db).Take(TalentPage * 5 + 1).ToArrayAsync(ct)).Select(x => x.Dto()).ToArray();
        var links = positions.Where(x => x.DefinitionId != null).ToLookup(x => x.DefinitionId!.Value, x => x.CrewPositionId);
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, "Success");
        return Results.Ok(new HrPositionCatalogDto(shown.Select(x => PositionDefinitionDto(actor!, x, links[x.Id].ToArray())).ToArray(), rows.Length > TalentPage,
            positions.Take(TalentPage * 5).ToArray(), positions.Length > TalentPage * 5, TalentCapabilities(h, actor!)));
    }

    private static async Task<IResult> PositionRevisions(Guid id, HttpContext h)
    {
        var (_, denied) = await Reader(h, "hr.position.read", id); if (denied != null) return denied;
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        if (!await db.HrPositionDefinitions.AnyAsync(x => x.Id == id, ct)) return await Fail(h, ReadAction, 404, "resource_not_found", id);
        var rows = await db.HrPositionDefinitionRevisions.AsNoTracking().Where(x => x.DefinitionId == id).OrderByDescending(x => x.Revision).Take(TalentPage + 1).ToArrayAsync(ct);
        return await Found(h, new HrListDto<HrPositionRevisionDto>(rows.Take(TalentPage).Select(x => new HrPositionRevisionDto(x.Revision, x.Title, x.Department, x.RankLevel,
            x.RequiredCertificates, x.RequiredCompetences, x.State, x.Change, x.Reason, x.ActorId, x.RecordedAt)).ToArray(), rows.Length > TalentPage), id);
    }

    // ---------- Training plan ----------
    private static void TrainingEvent(Ctx c, HrTrainingPlanItem row, string action, string? reason) => c.Db.HrTrainingPlanEvents.Add(new()
    {
        TenantId = row.TenantId, ItemId = row.Id, Revision = row.Revision, Action = action, State = row.State, VerificationState = row.VerificationState, Reason = reason, ActorId = c.ActorId, RecordedAt = c.Now
    });

    private static async Task<Outcome> CreateTrainingItem(Ctx c, Guid? _, Guid? __, HrTrainingPlanCreateCommand cmd)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (cmd.PersonId is null || cmd.PersonId == Guid.Empty) errors["personId"] = ["required"];
        if (cmd.VesselId == Guid.Empty) errors["vesselId"] = ["guid_or_null"];
        if (cmd.RequirementId == Guid.Empty || cmd.RequirementId != null && cmd.VesselId == null) errors["requirementId"] = ["requires_vessel"];
        ReadDate(cmd.DueDate, "dueDate", errors, out var due); ReadDate(cmd.PlannedDate, "plannedDate", errors, out var planned);
        var requirement = cmd.RequirementId is { } rid && cmd.VesselId is { } rv && errors.Count == 0
            ? await c.Db.CrewCompetenceRequirements.AsNoTracking().SingleOrDefaultAsync(x => x.Id == rid && x.VesselId == rv, c.Ct) : null;
        if (cmd.RequirementId != null && errors.Count == 0 && requirement == null) return Outcome.Fail(404, "resource_not_found");
        // A gap item takes the requirement text unless the planner names the course.
        var title = cmd.Title ?? requirement?.Reference;
        foreach (var e in HrTrainingPlanPolicy.Validate(title, cmd.RequirementCode, due, planned, cmd.Provider)) errors.TryAdd(e.Key, e.Value);
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        if (!await c.Db.Persons.AnyAsync(x => x.Id == cmd.PersonId, c.Ct) || cmd.VesselId is { } vessel && !await c.Db.Vessels.AnyAsync(x => x.Id == vessel, c.Ct)) return Outcome.Fail(404, "resource_not_found");
        if (requirement != null && await c.Db.HrTrainingPlanItems.AnyAsync(x => x.PersonId == cmd.PersonId && x.RequirementId == requirement.Id && HrTrainingPlanPolicy.OpenStates.Contains(x.State), c.Ct))
            return Outcome.Fail(409, "hr_training_item_open");
        // MD-03: a chosen catalog type (same tenant, Active) gives the code; a gap item inherits the matrix requirement's type.
        if (cmd.TrainingTypeId != null && requirement != null && !TrainingTypePolicy.AppliesTo(requirement.RequirementType))
            return Outcome.Fail(400, "validation_failed", Errors(("trainingTypeId", TrainingTypePolicy.NotTrainingRequirement)));
        var (typeId, code, typeFailure) = await PlanTrainingType(c, cmd.TrainingTypeId, cmd.RequirementCode, null);
        if (typeFailure != null) return typeFailure;
        // QA MD-03 #4: an inherited type keeps the invariant "a linked item's code is its type's code"; a different text is refused.
        // The requirement's type is inherited even when it was deactivated since: the gap names that requirement, not a new choice.
        if (typeId == null && requirement?.TrainingTypeId is { } inherited)
        {
            var inheritedCode = await c.Db.TrainingTypes.AsNoTracking().Where(t => t.Id == inherited).Select(t => t.Code).SingleOrDefaultAsync(c.Ct);
            if (inheritedCode == null) return Outcome.Fail(409, "version_conflict");
            if (!TrainingTypePolicy.CodeMatches(code, inheritedCode))
                return Outcome.Fail(400, "validation_failed", Errors(("requirementCode", TrainingTypePolicy.CodeMismatch)));
            (typeId, code) = (inherited, inheritedCode);
        }
        var row = new HrTrainingPlanItem { TenantId = c.Actor.TenantId, Id = Guid.NewGuid(), PersonId = cmd.PersonId!.Value, VesselId = cmd.VesselId, RequirementId = requirement?.Id,
            TrainingTypeId = typeId, RequirementCode = code ?? requirement?.RequirementType, Title = title!.Trim(), Source = requirement != null ? HrTrainingPlanPolicy.MatrixGap : HrTrainingPlanPolicy.Manual,
            DueDate = due, PlannedDate = planned, Provider = Trimmed(cmd.Provider), CreatedBy = c.ActorId, CreatedAt = c.Now };
        c.Db.HrTrainingPlanItems.Add(row);
        TrainingEvent(c, row, "Create", null);
        return Outcome.Ok(row.Id);
    }

    private static async Task<Outcome> UpdateTrainingItem(Ctx c, Guid? id, Guid? _, HrTrainingPlanUpdateCommand cmd)
    {
        var row = await c.Db.HrTrainingPlanItems.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        ReadDate(cmd.DueDate, "dueDate", errors, out var due); ReadDate(cmd.PlannedDate, "plannedDate", errors, out var planned);
        foreach (var e in HrTrainingPlanPolicy.Validate(cmd.Title, cmd.RequirementCode, due, planned, cmd.Provider)) errors.TryAdd(e.Key, e.Value);
        if (cmd.ExpectedVersion is null) errors["expectedVersion"] = ["required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (!HrTrainingPlanPolicy.OpenStates.Contains(row.State)) return Outcome.Fail(409, "invalid_transition");
        // A scheduled item keeps its date and provider; clearing them goes through a cancellation and a new plan item.
        if (row.State == HrTrainingPlanPolicy.Scheduled && (planned == null || Trimmed(cmd.Provider) == null)) return Outcome.Fail(409, "training_schedule_incomplete");
        // The edit replaces the whole item, its training type included: the type it already carries stays valid even when deactivated.
        if (cmd.TrainingTypeId != null && row.RequirementId is { } requirementId && await c.Db.CrewCompetenceRequirements.AsNoTracking()
                .Where(x => x.Id == requirementId).Select(x => x.RequirementType).SingleOrDefaultAsync(c.Ct) is { } requirementType && !TrainingTypePolicy.AppliesTo(requirementType))
            return Outcome.Fail(400, "validation_failed", Errors(("trainingTypeId", TrainingTypePolicy.NotTrainingRequirement)));
        // QA MD-03 #5: an edit without trainingTypeId keeps the item's type while its code text is still that type's code.
        var chosenType = cmd.TrainingTypeId;
        if (chosenType == null && row.TrainingTypeId is { } currentType)
            chosenType = TrainingTypePolicy.RetainedLink(null, currentType,
                await c.Db.TrainingTypes.AsNoTracking().Where(t => t.Id == currentType).Select(t => t.Code).SingleOrDefaultAsync(c.Ct), cmd.RequirementCode);
        var (typeId, code, typeFailure) = await PlanTrainingType(c, chosenType, cmd.RequirementCode, row.TrainingTypeId);
        if (typeFailure != null) return typeFailure;
        (row.Title, row.RequirementCode, row.TrainingTypeId, row.DueDate, row.PlannedDate, row.Provider, row.Revision) = (cmd.Title!.Trim(), code, typeId, due, planned, Trimmed(cmd.Provider), checked(row.Revision + 1));
        TrainingEvent(c, row, "Edit", null);
        return Outcome.Ok(row.Id);
    }

    // Without a type the code stays the planner's text (shown as review required when it names a training). With a type the code is the
    // type's code; another text sent with it is refused. Unknown (or another tenant's) type: 400; a deactivated new choice: 409.
    private static async Task<(Guid? TypeId, string? Code, Outcome? Failure)> PlanTrainingType(Ctx c, Guid? chosen, string? requirementCode, Guid? current)
    {
        if (chosen is not { } id) return (null, Trimmed(requirementCode), null);
        if (id == Guid.Empty) return (null, null, Outcome.Fail(400, "validation_failed", Errors(("trainingTypeId", TrainingTypePolicy.UnknownReference))));
        var (type, rejection) = await TrainingTypeEndpoints.Choose(c.Db, id, current, c.Ct);
        if (rejection == TrainingTypePolicy.InactiveSelection) return (null, null, Outcome.Fail(409, TrainingTypePolicy.InactiveSelection, Errors(("trainingTypeId", rejection))));
        if (rejection != null) return (null, null, Outcome.Fail(400, "validation_failed", Errors(("trainingTypeId", rejection))));
        if (!TrainingTypePolicy.CodeMatches(requirementCode, type!.Code)) return (null, null, Outcome.Fail(400, "validation_failed", Errors(("requirementCode", TrainingTypePolicy.CodeMismatch))));
        return (type.Id, type.Code, null);
    }

    private static async Task<Outcome> StepTrainingItem(Ctx c, Guid? id, HrTrainingPlanStepCommand cmd, string[] allowed)
    {
        var row = await c.Db.HrTrainingPlanItems.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (cmd.ExpectedVersion is null) errors["expectedVersion"] = ["required"];
        if (cmd.Action == null || !allowed.Contains(cmd.Action, StringComparer.Ordinal)) errors["action"] = ["closed_action_required"];
        ReadDate(cmd.CompletedOn, "completedOn", errors, out var completed);
        if (cmd.Action != "Complete" && cmd.CompletedOn != null) errors["completedOn"] = ["only_for_completion"];
        if (cmd.Action != "Cancel" && cmd.Reason != null) errors["reason"] = ["only_for_cancellation"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        var (failure, target) = HrTrainingPlanPolicy.Move(row.State, cmd.Action, row.PlannedDate, row.Provider, completed, Today(c.Now), cmd.Reason);
        if (failure == "reason_required") return Outcome.Fail(400, "validation_failed", Errors(("reason", "text_1_500")));
        if (failure == "training_completion_date_invalid") return Outcome.Fail(400, "validation_failed", Errors(("completedOn", "not_in_future")));
        if (failure != null) return Outcome.Fail(409, failure);
        row.State = target!;
        if (target == HrTrainingPlanPolicy.Completed) (row.CompletedOn, row.CompletedBy) = (completed, c.ActorId);
        row.Revision = checked(row.Revision + 1);
        TrainingEvent(c, row, cmd.Action!, Trimmed(cmd.Reason));
        return Outcome.Ok(row.Id);
    }

    // The second person's check of a completion record. It says the record is correct, never that the person is fit for duty.
    private static async Task<Outcome> VerifyTrainingItem(Ctx c, Guid? id, Guid? _, HrTrainingPlanStepCommand cmd)
    {
        var row = await c.Db.HrTrainingPlanItems.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (cmd.ExpectedVersion is null || cmd.Action != "Verify" || cmd.CompletedOn != null || cmd.Reason != null)
            return Outcome.Fail(400, "validation_failed", Errors(("action", "closed_action_required")));
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (HrTrainingPlanPolicy.VerifyRejection(row.State, row.VerificationState, row.CompletedBy, c.ActorId) is { } refused) return Outcome.Fail(refused == "separation_of_duties" ? 403 : 409, refused);
        if (await NotSecondPerson(c, row.PersonId, row.CompletedBy)) return Outcome.Fail(403, "separation_of_duties");
        (row.VerificationState, row.VerifiedBy, row.VerifiedAt, row.Revision) = (HrTrainingPlanPolicy.Verified, c.ActorId, c.Now, checked(row.Revision + 1));
        TrainingEvent(c, row, "Verify", null);
        return Outcome.Ok(row.Id);
    }

    // SEC-HARDEN-20261225 (06b): a training completion and a qualification review concern a person; the second person is another PERSON. Refused: an account
    // ever linked to that person (IsOwn, ended links count) and an account that shares a linked person with the recorder/opener account (PersonAccounts).
    private static async Task<bool> NotSecondPerson(Ctx c, Guid person, string? recorder) =>
        await IsOwn(c, person) || Guid.TryParse(recorder, out var account) && account != c.Actor.Id && await PersonAccounts.Same(c.Db, c.Actor.Id, [account], c.Ct);

    private static HrTrainingPlanItemDto TrainingItemDto(HttpContext h, TrustedActor a, HrTrainingPlanItem x, HrPersonLabelDto? person, HrTrainingEventDto[] history, DateOnly today,
        IReadOnlyDictionary<Guid, TrainingTypeRefDto> types, IReadOnlyDictionary<Guid, string> requirementTypes, IReadOnlyCollection<Guid>? own = null)
    {
        var (plan, record) = (Writes(a, "training.plan"), Writes(a, "training.record"));
        var verify = Decides(h, a, "training.verify") && HrTrainingPlanPolicy.VerifyRejection(x.State, x.VerificationState, x.CompletedBy, a.Id.ToString()) == null && own?.Contains(x.PersonId) != true;
        var open = HrTrainingPlanPolicy.OpenStates.Contains(x.State);
        return new(x.Id, x.PersonId, person, x.VesselId, x.RequirementId, x.RequirementCode, x.Title, x.Source, DayOrNull(x.DueDate), DayOrNull(x.PlannedDate), x.Provider, x.State,
            DayOrNull(x.CompletedOn), x.VerificationState, x.VerifiedAt, HrTrainingPlanPolicy.FitnessForDuty, HrTrainingPlanPolicy.TimelinessOf(x.State, x.DueDate, today), x.Revision, x.Version,
            Actions((plan && open, "Edit"), (plan && x.State == HrTrainingPlanPolicy.Planned, "Schedule"), (plan && open, "Cancel"), (record && open, "Complete"), (verify, "Verify")), history,
            x.TrainingTypeId is { } type ? types.GetValueOrDefault(type) : null, TrainingTypePolicy.PlanLinkState(x.RequirementCode, x.TrainingTypeId,
                x.RequirementId is { } requirement ? requirementTypes.GetValueOrDefault(requirement) : null));
    }
    // The matrix requirement type behind gap items (tenant query filter); only the closed type word is read.
    private static async Task<IReadOnlyDictionary<Guid, string>> RequirementTypes(PoseidonDbContext db, IEnumerable<Guid?> ids, CancellationToken ct)
    {
        var wanted = ids.OfType<Guid>().Distinct().ToArray();
        return wanted.Length == 0 ? new Dictionary<Guid, string>()
            : await db.CrewCompetenceRequirements.AsNoTracking().Where(x => wanted.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.RequirementType, ct);
    }
    private static async Task<object?> TrainingItemRepresentation(Ctx c, Guid id)
    {
        if (await c.Db.HrTrainingPlanItems.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, c.Ct) is not { } row) return null;
        var history = await c.Db.HrTrainingPlanEvents.AsNoTracking().Where(x => x.ItemId == id).OrderByDescending(x => x.Revision).Take(TalentPage)
            .Select(x => new HrTrainingEventDto(x.Revision, x.Action, x.State, x.VerificationState, x.Reason, x.ActorId, x.RecordedAt)).ToArrayAsync(c.Ct);
        return TrainingItemDto(c.Http, c.Actor, row, (await Labels(c.Http, c.Actor, [row.PersonId])).GetValueOrDefault(row.PersonId), history, Today(c.Now),
            await TrainingTypeEndpoints.Refs(c.Db, [row.TrainingTypeId], c.Ct), await RequirementTypes(c.Db, [row.RequirementId], c.Ct), await OwnPersons(c.Db, c.Actor.Id, c.Ct));
    }

    private static async Task<IResult> ListTrainingPlan(HttpContext h)
    {
        var (actor, denied) = await Reader(h, "training.read"); if (denied != null) return denied;
        if (!LeaveFilters(h, ["personId", "vesselId"], HrTrainingPlanPolicy.States, out var f, out var state)) return await Fail(h, ReadAction, 400, "invalid_query");
        var (db, ct, today) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted, Today(Clock(h)));
        var query = db.HrTrainingPlanItems.AsNoTracking();
        if (f.TryGetValue("personId", out var person)) query = query.Where(x => x.PersonId == person);
        if (f.TryGetValue("vesselId", out var vessel)) query = query.Where(x => x.VesselId == vessel);
        if (state != null) query = query.Where(x => x.State == state);
        var rows = await query.OrderBy(x => x.DueDate == null).ThenBy(x => x.DueDate).ThenBy(x => x.CreatedAt).ThenBy(x => x.Id).Take(TalentPage + 1).ToArrayAsync(ct);
        var shown = rows.Take(TalentPage).ToArray(); var ids = shown.Select(x => x.Id).ToArray();
        var history = (await db.HrTrainingPlanEvents.AsNoTracking().Where(x => ids.Contains(x.ItemId)).ToArrayAsync(ct))
            .ToLookup(x => x.ItemId, x => new HrTrainingEventDto(x.Revision, x.Action, x.State, x.VerificationState, x.Reason, x.ActorId, x.RecordedAt));
        var (gapState, gaps, gapsTruncated) = f.ContainsKey("vesselId") ? await TrainingGaps(h, actor!, db, vessel, today, ct) : ("NotRequested", Array.Empty<HrTrainingGapDto>(), false);
        var names = await Labels(h, actor!, shown.Select(x => x.PersonId).Concat(gaps.Select(x => x.PersonId)));
        var types = await TrainingTypeEndpoints.Refs(db, shown.Select(x => x.TrainingTypeId), ct);
        var requirementTypes = await RequirementTypes(db, shown.Select(x => x.RequirementId), ct); var own = await OwnPersons(db, actor!.Id, ct);
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, "Success");
        return Results.Ok(new HrTrainingPlanDto(shown.Select(x => TrainingItemDto(h, actor!, x, names.GetValueOrDefault(x.PersonId), [.. history[x.Id].OrderByDescending(e => e.Revision)], today, types, requirementTypes, own)).ToArray(),
            rows.Length > TalentPage, gapState, gaps.Select(x => x with { Person = names.GetValueOrDefault(x.PersonId) }).ToArray(), gapsTruncated, Day(today), TalentCapabilities(h, actor!)));
    }

    // Matrix gaps of one vessel: a mandatory requirement of a current crew member's position without a current completion record and
    // without an open plan item. The matrix is a company declaration; a gap is a planning prompt, never a finding about the person.
    private static async Task<(string State, HrTrainingGapDto[] Gaps, bool Truncated)> TrainingGaps(HttpContext h, TrustedActor a, PoseidonDbContext db, Guid vessel, DateOnly today, CancellationToken ct)
    {
        if (!Allowed(a, "crew.read") || !Allowed(a, "crew.competence.read")) return (HrDashboardPolicy.NotPermitted, [], false);
        var policy = h.RequestServices.GetRequiredService<CrewAssignmentPolicy>();
        if (!policy.Configured) return (HrDashboardPolicy.NotConfigured, [], false);
        var effective = policy.EffectiveStatuses;
        var crew = await db.CrewAssignments.AsNoTracking().Where(x => x.VesselId == vessel && x.PositionId != null && effective.Contains(x.Status) &&
            (x.From == null || x.From <= today) && (x.To == null || x.To > today)).Take(500).ToArrayAsync(ct);
        var positions = crew.Select(x => x.PositionId!.Value).Distinct().ToArray();
        var requirements = await db.CrewCompetenceRequirements.AsNoTracking().Where(x => x.VesselId == vessel && x.Mandatory && positions.Contains(x.PositionId)).Take(1000).ToArrayAsync(ct);
        var assignments = crew.Select(x => x.Id).ToArray();
        var records = (await db.CrewCompetenceRecords.AsNoTracking().Where(x => x.VesselId == vessel && assignments.Contains(x.AssignmentId)).ToArrayAsync(ct)).ToLookup(x => (x.AssignmentId, x.RequirementId));
        var people = crew.Select(x => x.PersonId).Distinct().ToArray();
        var open = (await db.HrTrainingPlanItems.AsNoTracking().Where(x => people.Contains(x.PersonId) && x.RequirementId != null && HrTrainingPlanPolicy.OpenStates.Contains(x.State))
            .Select(x => new { x.PersonId, x.RequirementId }).ToArrayAsync(ct)).Select(x => (x.PersonId, x.RequirementId!.Value)).ToHashSet();
        var codes = await db.CrewPositions.AsNoTracking().Where(x => x.VesselId == vessel).ToDictionaryAsync(x => x.Id, x => x.Code, ct);
        var gaps = new List<HrTrainingGapDto>();
        foreach (var member in crew.OrderBy(x => x.PersonId))
            foreach (var r in requirements.Where(x => x.PositionId == member.PositionId).OrderBy(x => x.Reference))
            {
                var current = records[(member.Id, r.Id)].OrderByDescending(x => x.CompletedOn).FirstOrDefault();
                if (!HrTrainingPlanPolicy.IsGap(r.Mandatory, current?.CompletedOn, current?.ValidUntil, today, open.Contains((member.PersonId, r.Id)))) continue;
                var reason = current == null ? "NoRecord" : current.CompletedOn == null ? "DatesMissing" : "Expired";
                gaps.Add(new(member.PersonId, null, member.Id, r.Id, r.RequirementType, r.Reference, codes.GetValueOrDefault(r.PositionId), reason));
            }
        return (HrDashboardPolicy.Value, gaps.Take(GapPage).ToArray(), gaps.Count > GapPage || crew.Length == 500);
    }

    // ---------- Qualification review ----------
    private const string HumanDecisionOnly = "HumanDecisionOnly";
    private static async Task<Outcome> OpenQualificationReview(Ctx c, Guid? _, Guid? __, HrQualificationOpenCommand cmd)
    {
        var errors = HrQualificationReviewPolicy.ValidateOpen(cmd.Subject);
        if (cmd.PersonId is null || cmd.PersonId == Guid.Empty) errors["personId"] = ["required"];
        if (cmd.VesselId == Guid.Empty) errors["vesselId"] = ["guid_or_null"];
        if (cmd.PositionDefinitionId == Guid.Empty) errors["positionDefinitionId"] = ["guid_or_null"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        if (!await c.Db.Persons.AnyAsync(x => x.Id == cmd.PersonId, c.Ct) || cmd.VesselId is { } vessel && !await c.Db.Vessels.AnyAsync(x => x.Id == vessel, c.Ct) ||
            cmd.PositionDefinitionId is { } definition && !await c.Db.HrPositionDefinitions.AnyAsync(x => x.Id == definition, c.Ct)) return Outcome.Fail(404, "resource_not_found");
        var row = new HrQualificationReview { TenantId = c.Actor.TenantId, Id = Guid.NewGuid(), PersonId = cmd.PersonId!.Value, VesselId = cmd.VesselId, PositionDefinitionId = cmd.PositionDefinitionId,
            Subject = cmd.Subject!.Trim(), OpenedBy = c.ActorId, OpenedAt = c.Now };
        c.Db.HrQualificationReviews.Add(row);
        return Outcome.Ok(row.Id);
    }

    private static async Task<Outcome> DecideQualificationReview(Ctx c, Guid? id, Guid? _, HrQualificationDecisionCommand cmd)
    {
        var row = await c.Db.HrQualificationReviews.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        var errors = HrQualificationReviewPolicy.ValidateDecision(cmd.Decision, cmd.Reason, cmd.EvidenceRefs);
        if (cmd.ExpectedVersion is null) errors["expectedVersion"] = ["required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (HrQualificationReviewPolicy.Rejection(row.State, row.OpenedBy, c.ActorId, CertificateRenewalEndpoints.Human(c.Http, c.Actor)) is { } refused)
            return Outcome.Fail(refused == "invalid_transition" ? 409 : 403, refused);
        if (await NotSecondPerson(c, row.PersonId, row.OpenedBy)) return Outcome.Fail(403, "separation_of_duties");
        var sequence = await c.Db.HrQualificationDecisions.Where(x => x.ReviewId == row.Id).Select(x => (long?)x.Sequence).MaxAsync(c.Ct) ?? 0;
        c.Db.HrQualificationDecisions.Add(new() { TenantId = row.TenantId, ReviewId = row.Id, Sequence = sequence + 1, Decision = cmd.Decision!, Reason = cmd.Reason!.Trim(),
            EvidenceRefs = [.. (cmd.EvidenceRefs ?? []).Select(x => x.Trim())], ReviewerId = c.ActorId, DecidedAt = c.Now });
        (row.State, row.Revision) = (cmd.Decision!, checked(row.Revision + 1));
        return Outcome.Ok(row.Id);
    }

    private static HrQualificationReviewDto QualificationDto(HttpContext h, TrustedActor a, HrQualificationReview x, HrPersonLabelDto? person, string? positionCode, HrQualificationDecisionDto[] decisions,
        IReadOnlyCollection<Guid>? own = null) =>
        new(x.Id, x.PersonId, person, x.VesselId, x.PositionDefinitionId, positionCode, x.Subject, x.State, x.OpenedBy, x.OpenedAt, x.Revision, x.Version,
            Actions((Decides(h, a, "hr.qualification.decide") && HrQualificationReviewPolicy.Rejection(x.State, x.OpenedBy, a.Id.ToString(), true) == null && own?.Contains(x.PersonId) != true, "Decide")), decisions, HumanDecisionOnly);
    private static async Task<object?> QualificationRepresentation(Ctx c, Guid id)
    {
        if (await c.Db.HrQualificationReviews.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, c.Ct) is not { } row) return null;
        var decisions = await c.Db.HrQualificationDecisions.AsNoTracking().Where(x => x.ReviewId == id).OrderByDescending(x => x.Sequence)
            .Select(x => new HrQualificationDecisionDto(x.Sequence, x.Decision, x.Reason, x.EvidenceRefs, x.ReviewerId, x.DecidedAt)).ToArrayAsync(c.Ct);
        var code = row.PositionDefinitionId is { } d ? await c.Db.HrPositionDefinitions.AsNoTracking().Where(x => x.Id == d).Select(x => x.Code).SingleOrDefaultAsync(c.Ct) : null;
        return QualificationDto(c.Http, c.Actor, row, (await Labels(c.Http, c.Actor, [row.PersonId])).GetValueOrDefault(row.PersonId), code, decisions, await OwnPersons(c.Db, c.Actor.Id, c.Ct));
    }

    private static async Task<IResult> ListQualificationReviews(HttpContext h)
    {
        var (actor, denied) = await Reader(h, "hr.qualification.read"); if (denied != null) return denied;
        if (!LeaveFilters(h, ["personId"], HrQualificationReviewPolicy.States, out var f, out var state)) return await Fail(h, ReadAction, 400, "invalid_query");
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        var query = db.HrQualificationReviews.AsNoTracking();
        if (f.TryGetValue("personId", out var person)) query = query.Where(x => x.PersonId == person);
        if (state != null) query = query.Where(x => x.State == state);
        var rows = await query.OrderByDescending(x => x.OpenedAt).ThenBy(x => x.Id).Take(TalentPage + 1).ToArrayAsync(ct);
        var shown = rows.Take(TalentPage).ToArray(); var ids = shown.Select(x => x.Id).ToArray();
        var decisions = (await db.HrQualificationDecisions.AsNoTracking().Where(x => ids.Contains(x.ReviewId)).ToArrayAsync(ct))
            .ToLookup(x => x.ReviewId, x => new HrQualificationDecisionDto(x.Sequence, x.Decision, x.Reason, x.EvidenceRefs, x.ReviewerId, x.DecidedAt));
        var definitions = shown.Where(x => x.PositionDefinitionId != null).Select(x => x.PositionDefinitionId!.Value).Distinct().ToArray();
        var codes = await db.HrPositionDefinitions.AsNoTracking().Where(x => definitions.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Code, ct);
        var names = await Labels(h, actor!, shown.Select(x => x.PersonId)); var own = await OwnPersons(db, actor!.Id, ct);
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, "Success");
        return Results.Ok(new HrQualificationListDto(shown.Select(x => QualificationDto(h, actor!, x, names.GetValueOrDefault(x.PersonId),
            x.PositionDefinitionId is { } d ? codes.GetValueOrDefault(d) : null, [.. decisions[x.Id].OrderByDescending(e => e.Sequence)], own)).ToArray(), rows.Length > TalentPage, TalentCapabilities(h, actor!)));
    }

    // ---------- HR manager dashboard ----------
    private static async Task<IResult> GetHrDashboard(HttpContext h)
    {
        var (actor, denied) = await Reader(h, "hr.dashboard.read"); if (denied != null) return denied;
        if (h.Request.Query.Count != 0) return await Fail(h, ReadAction, 400, "invalid_query");
        var a = actor!; var (db, ct, now) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted, Clock(h));
        var today = Today(now); var until = today.AddDays(HrDashboardPolicy.ExpiryWindowDays);
        async Task<HrDashboardMetricDto> Metric(string key, string permission, string href, Func<Task<int>> count) =>
            Allowed(a, permission) ? new(key, HrDashboardPolicy.Value, await count(), href) : new(key, HrDashboardPolicy.NotPermitted, null, href);
        HrDashboardMetricDto[] metrics = [
            await Metric("contractsExpiring", "hr.contract.read", "/app/people-workspace/contracts", () =>
                db.HrContracts.AsNoTracking().CountAsync(x => HrContractPolicy.ApprovedStates.Contains(x.State) && x.State != "Terminated" && x.State != "Superseded" && x.LastDay != null && x.LastDay >= today && x.LastDay <= until, ct)),
            await Metric("leavePending", "hr.leave.read", "/app/people-workspace/leave", () => db.HrLeaveRequests.AsNoTracking().CountAsync(x => x.State == "Submitted" || x.State == "CancelRequested", ct)),
            await Metric("certificatesExpiring", "crew.certificate.read", "/app/crew-certificates", () => db.PersonCredentials.AsNoTracking().CountAsync(x => x.State != PersonCredentialStates.Cancelled && x.State != PersonCredentialStates.Superseded && x.ExpiryDate != null && x.ExpiryDate >= today && x.ExpiryDate <= until, ct)),
            // A certificate without an expiry date is not "not expiring": it is shown as its own count to be completed.
            await Metric("certificatesWithoutExpiry", "crew.certificate.read", "/app/crew-certificates", () => db.PersonCredentials.AsNoTracking().CountAsync(x => x.State != PersonCredentialStates.Cancelled && x.State != PersonCredentialStates.Superseded && x.ExpiryDate == null && x.ExpiryKind != PersonCredentialExpiryKinds.NoStatedExpiry, ct)),
            await Metric("trainingOverdue", "training.read", "/app/training-plan", () =>
                db.HrTrainingPlanItems.AsNoTracking().CountAsync(x => HrTrainingPlanPolicy.OpenStates.Contains(x.State) && x.DueDate != null && x.DueDate < today, ct)),
            await Metric("trainingUnverified", "training.read", "/app/training-plan", () =>
                db.HrTrainingPlanItems.AsNoTracking().CountAsync(x => x.State == HrTrainingPlanPolicy.Completed && x.VerificationState == HrTrainingPlanPolicy.NotVerified, ct)),
            await Metric("qualificationOpen", "hr.qualification.read", "/app/crew-qualification-review", () =>
                db.HrQualificationReviews.AsNoTracking().CountAsync(x => HrQualificationReviewPolicy.OpenStates.Contains(x.State), ct)),
        ];
        var companyState = Allowed(a, "hr.employment.read") ? HrDashboardPolicy.Value : HrDashboardPolicy.NotPermitted;
        var companies = Array.Empty<HrHeadcountDto>();
        if (companyState == HrDashboardPolicy.Value)
        {
            var counts = await db.Employments.AsNoTracking().Where(x => x.State == "Active" && x.StartAt <= now && (x.EndAt == null || x.EndAt > now))
                .GroupBy(x => x.LegalEntityId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
            companies = (await db.Companies.AsNoTracking().OrderBy(x => x.Code).Take(500).Select(x => new { x.Id, x.Code, x.Name }).ToArrayAsync(ct))
                .Select(x => new HrHeadcountDto(x.Id, x.Code, x.Name, counts.GetValueOrDefault(x.Id))).ToArray();
        }
        var policy = h.RequestServices.GetRequiredService<CrewAssignmentPolicy>();
        var vesselState = !Allowed(a, "crew.read") ? HrDashboardPolicy.NotPermitted : !policy.Configured ? HrDashboardPolicy.NotConfigured : HrDashboardPolicy.Value;
        var vessels = Array.Empty<HrHeadcountDto>();
        if (vesselState == HrDashboardPolicy.Value)
        {
            var effective = policy.EffectiveStatuses;
            var counts = await db.CrewAssignments.AsNoTracking().Where(x => effective.Contains(x.Status) && (x.From == null || x.From <= today) && (x.To == null || x.To > today))
                .GroupBy(x => x.VesselId).Select(g => new { g.Key, Count = g.Select(x => x.PersonId).Distinct().Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
            vessels = (await db.Vessels.AsNoTracking().OrderBy(x => x.Name).Take(500).Select(x => new { x.Id, x.Code, x.Name }).ToArrayAsync(ct))
                .Select(x => new HrHeadcountDto(x.Id, x.Code, x.Name, counts.GetValueOrDefault(x.Id))).ToArray();
        }
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, "Success");
        return Results.Ok(new HrDashboardDto(Day(today), HrDashboardPolicy.ExpiryWindowDays, metrics, companyState, companies, vesselState, vessels, TalentCapabilities(h, a)));
    }
}
