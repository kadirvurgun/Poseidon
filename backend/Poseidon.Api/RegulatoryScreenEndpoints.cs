using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

public sealed record RegulatoryCountDto(string Key, int Count);
// State: KNOWN, UNKNOWN, MISSING or WITHHELD. Only KNOWN carries the declared value.
public sealed record RegulatoryFactDto(string Key, string State, string? Value);
// State: VESSEL_NOT_SELECTED, WITHHELD, NOT_ASSESSED, REVIEW_REQUIRED or CURRENT (the recorded qualified evaluation is current).
public sealed record RegulatoryAssessmentDto(string State, DateTimeOffset? EvaluatedAt, string[] Blockers, string? Href);
// Applicability and Binding are null without a readable vessel assessment; an empty list would read as zero.
public sealed record RegulatorySummaryDto(int Total, RegulatoryCountDto[] Lifecycle, RegulatoryCountDto[] Gaps, RegulatoryCountDto[]? Applicability, RegulatoryCountDto[]? Binding);
public sealed record RegulatoryCoverageDto(string Family, string? Clause, RegulatoryPlanItem[] Planned, int Recorded, RegulatoryCountDto[] Lifecycle,
    RegulatoryCountDto[]? Applicability, RegulatoryCountDto[]? Binding);
public sealed record RegulatorySourcePinDto(Guid Id, long Revision, long? CurrentRevision, TextInput Title, TextInput Authority, TextInput Locator, string Href);
// Verification is the owning control projection (VERIFIED, REVIEW_REQUIRED, UNVERIFIED); LastVerifiedAt only for a current VERIFIED.
public sealed record RegulatoryControlDto(Guid Id, long Revision, string? Title, string State, bool OwnerRecorded, string? Frequency, string? EvidencePolicy, string? VerificationPolicy,
    int Evidence, string Verification, DateTimeOffset? LastVerifiedAt, string Effectiveness);
public sealed record RegulatoryRequirementRowDto(Guid Id, long Revision, string Href, string Family, string? Clause, TextInput Instrument, TextInput Amendment, TextInput EffectiveDate,
    TextInput Declaration, RegulatorySourcePinDto? Source, string Lifecycle, string LifecycleBasis, string Provenance, DateTimeOffset SavedAt, string Applicability, string[] MissingInputs,
    string Status, RegulatoryControlDto[] Controls, int ControlCount, string[] Gaps);
public sealed record RegulatorySourceRowDto(Guid Id, long Revision, string Href, string Family, TextInput Title, TextInput Authority, TextInput Locator, TextInput Amendment, TextInput EffectiveDate,
    TextInput ObservedAt, string Provenance, DateTimeOffset SavedAt, int Requirements, int OutdatedRequirements, int Rules, string Lifecycle, string LifecycleBasis);
public sealed record RegulatoryFieldChangeDto(string Field, TextInput Before, TextInput After);
public sealed record RegulatoryChangeDto(string Kind, Guid Id, long Revision, DateTimeOffset SavedAt, string? Label, string? State, RegulatoryFieldChangeDto[] Changes, string? Href);
public sealed record RegulatoryImpactDto(string Kind, Guid Id, string? Label, string UpstreamKind, Guid UpstreamId, long PinnedRevision, long CurrentRevision, string? Href);
public sealed record RegulatoryRadarDto(string Kind, Guid Id, string? Label, string? State, DateOnly? EffectiveDate, DateTimeOffset SavedAt, string? Href);
// One compared field of a recorded evaluation. Truth: TRUE, FALSE or UNKNOWN; Reason is the evaluator's own code.
public sealed record RegulatoryFactorDto(string Path, string Field, string? Operator, string Truth, string Reason);
// Result follows the applicability rule of the requirement rows: a result that is not current is REVIEW_REQUIRED.
public sealed record RegulatoryReasonDto(Guid RuleId, long Revision, Guid? RequirementId, string? Label, string Result, RegulatoryFactorDto[] Factors, string[] Blockers, string? Href);
// One requirement and control pair; Control is null when no control is linked. OpenSteps grants and opens nothing.
public sealed record RegulatoryGateDto(Guid RequirementId, long Revision, string Href, string Family, string? Clause, string? Label, string Applicability, RegulatoryControlDto? Control, string[] OpenSteps);
// State: READABLE, INCOMPLETE (no rule body saved) or UNREADABLE. Qualification is the head event recorded for this rule revision.
public sealed record RegulatoryRuleDto(Guid Id, long Revision, string State, string? TitleTr, string? TitleEn, string? Label, string ReviewStatus, string? Qualification,
    string? EffectiveFrom, string? EffectiveTo, bool ExampleOnly, RegulatoryCriterion[] Scope, RegulatoryCriterion[] Criteria, string? Result, DateTimeOffset SavedAt, string? Href);
// Known/Unknown/Missing are null for a field whose owner is not the requirement register.
public sealed record RegulatorySchemaDto(string Key, string Owner, int? Known, int? Unknown, int? Missing);
// One read for every regulatory screen. A section the screen does not use is null. Truncated: a source list exceeded the read limit, every count is a lower bound.
public sealed record RegulatoryScreenDto(string ContractVersion, string ScreenId, DateTimeOffset AsOf, string? Family, Guid? VesselId, Guid? SourceId, DashboardVesselDto[] Vessels, bool Truncated,
    RegulatoryAssessmentDto Assessment, RegulatoryFactDto[]? Profile, RegulatorySummaryDto? Summary, RegulatoryCoverageDto[]? Coverage, RegulatoryPlanSource[]? Plan, RegulatorySchemaDto[]? Schema,
    PageDto<RegulatoryRequirementRowDto>? Requirements, PageDto<RegulatorySourceRowDto>? Sources, PageDto<RegulatoryChangeDto>? Changes,
    PageDto<RegulatoryImpactDto>? Impact, PageDto<RegulatoryRadarDto>? Radar,
    PageDto<RegulatoryReasonDto>? Reasons, PageDto<RegulatoryControlDto>? Controls, PageDto<RegulatoryGateDto>? Gates, PageDto<RegulatoryRuleDto>? Rules,
    bool RuleRowsWithheld);

// SCREENS-COMPLIANCE-1: composition only. Requirement lifecycle, applicability, control and verification states come from
// their owning projections; nothing is stored, qualified, approved or judged compliant here.
public static class RegulatoryScreenEndpoints
{
    public const string ContractVersion = "regulatory-screen.v1";
    private const string ReadAction = "RegulatoryScreenRead";

    internal static bool CanOpen(TrustedActor? actor) => actor?.CanReadRegulatory == true;

    public static void MapRegulatoryScreens(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/v1/regulatory-screens/{screen}", (string screen, HttpContext h, PoseidonDbContext db, [FromQuery] string? vesselId, [FromQuery] string? sourceId,
                [FromQuery] string? family, [FromQuery] string? q, [FromQuery] string? offset) => Read(screen, h, db)).RequireAuthorization("RegulatoryDraftRead")
            .WithName("GetRegulatoryScreen").Produces<RegulatoryScreenDto>().Produces(400).Produces(401).Produces(403).Produces(404).Produces(503)
            .WithSummary("Requirement, control, source and change trace of one regulatory screen. Carries no law text, score or compliance verdict.");

    private static RegulatoryScreenQuery? Parse(HttpContext h, RegulatoryScreen screen)
    {
        var query = h.Request.Query;
        if (query.Any(x => x.Value.Count != 1) || !ExecutiveDashboardEndpoints.Vessel(h, out var vessel)) return null;
        bool Has(params string[] sections) => sections.Any(s => screen.Sections.Contains(s));
        var allowed = new HashSet<string> { "vesselId", "offset" };
        if (Has(RegulatoryScreens.Changes)) allowed.Add("sourceId");
        if (Has(RegulatoryScreens.Requirements, RegulatoryScreens.Coverage, RegulatoryScreens.Sources)) allowed.Add("q");
        if (screen.Family == null && Has(RegulatoryScreens.Requirements, RegulatoryScreens.Coverage)) allowed.Add("family");
        if (query.Keys.Any(k => !allowed.Contains(k))) return null;
        Guid? source = null;
        if (query.TryGetValue("sourceId", out var raw))
        {
            if (!Guid.TryParseExact(raw[0], "D", out var parsed) || parsed == Guid.Empty) return null;
            source = parsed;
        }
        var family = screen.Family;
        if (query.TryGetValue("family", out var declared))
        {
            var value = declared[0] ?? "";
            if (value is not (RegulatoryScreens.Other or RegulatoryScreens.Undeclared) && !RegulatoryScreens.Families.Contains(value)) return null;
            family = value;
        }
        var offset = 0;
        if (query.TryGetValue("offset", out var skip) && (!int.TryParse(skip[0], NumberStyles.None, CultureInfo.InvariantCulture, out offset) || offset > RegulatoryScreens.MaxRows)) return null;
        var text = query["q"].ToString();
        return text.Length > 100 || text.Any(char.IsControl) ? null : new(vessel, source, family, text.Trim(), offset);
    }

    private static async Task<IResult> Read(string screenId, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (RegulatoryScreens.Find(screenId) is not { } screen) return await MetricEndpoints.Fail(h, ReadAction, 404, "resource_not_found");
        if (Parse(h, screen) is not { } query) return await MetricEndpoints.Fail(h, ReadAction, 400, "invalid_query");
        var actor = MetricEndpoints.Actor(h);
        if (actor == null || !CanOpen(actor)) return await MetricEndpoints.Fail(h, ReadAction, 403, "permission_denied");
        var access = MetricEndpoints.AccessHash(actor);
        var ct = h.RequestAborted;
        RegulatoryScreenDto dto;
        await using (var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct))
        {
            var scope = actor.Scope(db.Vessels.AsNoTracking());
            if (query.Vessel is { } selected && !await scope.AnyAsync(v => v.Id == selected, ct) ||
                query.Source is { } source && !await db.RegisterDrafts.AsNoTracking().AnyAsync(d => d.Kind == "Source" && d.Id == source, ct))
            {
                await tx.RollbackAsync(ct);
                return await MetricEndpoints.Fail(h, ReadAction, 404, "resource_not_found");
            }
            dto = await new RegulatoryScreenReader(h, db, actor, screen, query, h.UtcNow(), ct).Read(await MetricEndpoints.Vessels(scope, ct));
            await tx.RollbackAsync(ct);
        }
        // A grant or permission withdrawn during composition denies the response instead of returning a stale scope.
        bool Current() => MetricEndpoints.Actor(h) is { } live && MetricEndpoints.AccessHash(live) == access;
        if (!Current()) return await MetricEndpoints.Fail(h, ReadAction, 403, "permission_denied");
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, "Success", resourceId: query.Vessel);
        return Current() ? Results.Ok(dto) : await MetricEndpoints.Fail(h, ReadAction, 403, "permission_denied");
    }
}

internal sealed record RegulatoryScreenQuery(Guid? Vessel, Guid? Source, string? Family, string Text, int Offset);
