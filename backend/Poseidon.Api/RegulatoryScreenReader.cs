using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// Reads only the sections the screen names, inside the endpoint's single database snapshot.
internal sealed class RegulatoryScreenReader(HttpContext h, PoseidonDbContext db, TrustedActor actor, RegulatoryScreen screen, RegulatoryScreenQuery query, DateTimeOffset asOf, CancellationToken ct)
{
    private const int MaxControls = 5, MaxLinks = 10000;
    private sealed record Requirement(RequirementDto Record, RegisterContent? Pinned, string Family, string? Clause);
    private sealed record Source(RegisterDraft Draft, RegisterContent Content);
    private sealed record Rule(Guid Id, long Revision, Guid? SourceId, long? SourceRevision, Guid? RequirementId, long? RequirementRevision, DateTimeOffset SavedAt);
    private sealed record Qualification(Guid RuleId, long RuleRevision, string State, DateTimeOffset SavedAt);
    private sealed record Link(Guid ControlId, long ControlRevision, Guid RequirementId, long RequirementRevision, Guid SourceId, long SourceRevision, Guid? RuleId, long? RuleRevision);
    private sealed record Assessment(string Applicability, bool Bound, Link[] Links, EvaluationPrediction[] Results);

    private bool truncated;
    private Requirement[] requirements = [];
    private Dictionary<Guid, Source> sources = [];
    private Rule[] rules = [];
    private Dictionary<Guid, Qualification> qualifications = [];
    private Link[] links = [];
    private ComplianceApplicabilityDto? review;

    private bool Uses(params string[] sections) => sections.Any(s => screen.Sections.Contains(s));

    // Rule revisions and qualification events belong to the rule endpoints and need their read permission, not only the register permission.
    private readonly bool readsRules = LifecycleApplicabilityEndpoints.Read(actor);

    public async Task<RegulatoryScreenDto> Read(MetricVessel[] vessels)
    {
        // regulatory-versioning lists the sources until one is selected, then its timeline; the change register is always a timeline.
        var timeline = Uses(RegulatoryScreens.Changes) && (query.Source != null || !Uses(RegulatoryScreens.Sources));
        if (!timeline) await LoadRegisters();
        // The rule body needs the read permission of the rule endpoints, not only the register permission.
        var ruleBodies = Uses(RegulatoryScreens.Rules) && readsRules;
        // The source list shows only the derived lifecycle, the same projection as the requirement register.
        if (!timeline && (ruleBodies || Uses(RegulatoryScreens.Sources) || readsRules && Uses(RegulatoryScreens.Impact, RegulatoryScreens.Radar))) await LoadRules();
        if (query.Vessel is { } vessel && ControlEvidenceEndpoints.Read(actor) &&
            Uses(RegulatoryScreens.Requirements, RegulatoryScreens.Coverage, RegulatoryScreens.Summary, RegulatoryScreens.Impact,
                RegulatoryScreens.Reasons, RegulatoryScreens.Controls, RegulatoryScreens.Gates)) await LoadVessel(vessel);
        var selected = requirements.Where(r => Matches(r)).ToArray();
        return new(RegulatoryScreenEndpoints.ContractVersion, screen.Id, asOf, query.Family, query.Vessel, query.Source, ExecutiveDashboardEndpoints.VesselRows(vessels),
            truncated || vessels.Length > MetricRegistry.MaxSourceVessels, AssessmentState(),
            Uses(RegulatoryScreens.Profile) && query.Vessel is { } profiled ? await Profile(profiled) : null,
            Uses(RegulatoryScreens.Summary) ? Summary(selected) : null,
            Uses(RegulatoryScreens.Coverage) ? Coverage(selected) : null,
            Uses(RegulatoryScreens.Plan) ? RegulatoryPlan.Sources : null,
            Uses(RegulatoryScreens.Schema) ? Schema() : null,
            Uses(RegulatoryScreens.Requirements) ? await Requirements(selected) : null,
            Uses(RegulatoryScreens.Sources) && !timeline ? Sources() : null,
            timeline ? await Changes() : null,
            Uses(RegulatoryScreens.Impact) ? Page(Impact()) : null,
            Uses(RegulatoryScreens.Radar) ? Page(Radar()) : null,
            // null: no vessel is selected or the caller may not read its controls (see Assessment), or may not read rule bodies.
            Uses(RegulatoryScreens.Reasons) && review != null ? Reasons(review) : null,
            Uses(RegulatoryScreens.Controls) && review != null ? await ControlPage(query.Vessel!.Value) : null,
            Uses(RegulatoryScreens.Gates) && review != null ? await Gates() : null,
            ruleBodies ? await RulePage() : null,
            !readsRules && (timeline || Uses(RegulatoryScreens.Impact, RegulatoryScreens.Radar)));
    }

    private PageDto<T> Page<T>(IReadOnlyCollection<T> rows) =>
        new(rows.Skip(query.Offset).Take(RegulatoryScreens.PageSize).ToArray(), query.Offset, RegulatoryScreens.PageSize, rows.Count > query.Offset + RegulatoryScreens.PageSize);
    private T[] Bounded<T>(T[] rows, int limit = RegulatoryScreens.MaxRows)
    {
        if (rows.Length <= limit) return rows;
        truncated = true;
        return rows[..limit];
    }
    private static RegulatoryCountDto[] Counts(IEnumerable<string> keys) =>
        keys.GroupBy(k => k).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => new RegulatoryCountDto(g.Key, g.Count())).ToArray();
    private static string? Known(TextInput? value) => value?.State == "Known" ? value.Value : null;
    private bool Contains(params string?[] values) => values.Any(v => v != null && v.Contains(query.Text, StringComparison.OrdinalIgnoreCase));
    private static string RequirementHref(Guid id) => $"/app/requirements/{id:D}";
    private static string SourceHref(Guid id) => $"/app/sources/{id:D}";
    // A rule has no screen of its own; it opens the requirement it is bound to, else its source.
    private static string? RuleHref(Guid? requirement, Guid? source) => requirement is { } r ? RequirementHref(r) : source is { } s ? SourceHref(s) : null;

    private async Task LoadRegisters()
    {
        var drafts = Bounded(await db.RegisterDrafts.AsNoTracking().Where(d => d.Kind == "Source").OrderByDescending(d => d.SavedAt).ThenBy(d => d.Id)
            .Take(RegulatoryScreens.MaxRows + 1).ToArrayAsync(ct));
        sources = drafts.ToDictionary(d => d.Id, d => new Source(d, RegisterStorage.Deserialize(d.ContentJson)));
        var rows = Bounded(await (from d in db.RegisterDrafts.AsNoTracking()
            join r in db.RegisterRevisions.AsNoTracking() on new { d.TenantId, d.Kind, d.Id, d.Revision } equals new { r.TenantId, r.Kind, r.Id, r.Revision }
            join s in db.RegisterRevisions.AsNoTracking().Where(x => x.Kind == "Source")
                on new { r.TenantId, Id = r.SourceId, Revision = r.SourceRevision } equals new { s.TenantId, Id = (Guid?)s.Id, Revision = (long?)s.Revision } into pinned
            from s in pinned.DefaultIfEmpty()
            where d.Kind == "Requirement"
            orderby d.SavedAt descending, d.Id
            select new { Draft = d, Revision = r, Pinned = s == null ? null : s.ContentJson }).Take(RegulatoryScreens.MaxRows + 1).ToArrayAsync(ct));
        var heads = await RequirementEndpoints.Qualifications(db, rows.Select(x => x.Draft.Id).ToArray(), ct);
        requirements = rows.Select(x =>
        {
            var record = RequirementEndpoints.Dto(x.Draft, x.Revision, heads);
            var pinned = x.Pinned == null ? null : RegisterStorage.Deserialize(x.Pinned);
            var family = RegulatoryScreens.Family(record.Content.Instrument, pinned?.Title);
            return new Requirement(record, pinned, family, RegulatoryScreens.Clause(record.Content.Instrument, family));
        }).ToArray();
    }

    // Current rule revisions and the head qualification event of each rule.
    private async Task LoadRules()
    {
        rules = Bounded(await (from d in db.RuleDrafts.AsNoTracking()
            join r in db.RuleRevisions.AsNoTracking() on new { d.TenantId, d.Id, d.Revision } equals new { r.TenantId, r.Id, r.Revision }
            orderby r.SavedAt descending, r.Id
            select new Rule(r.Id, r.Revision, r.SourceId, r.SourceRevision, r.RequirementId, r.RequirementRevision, r.SavedAt)).Take(RegulatoryScreens.MaxRows + 1).ToArrayAsync(ct));
        qualifications = Bounded(await (from head in db.RegulatoryQualificationHeads.AsNoTracking()
            join e in db.RegulatoryQualificationEvents.AsNoTracking() on new { head.TenantId, head.RuleId, head.Revision } equals new { e.TenantId, e.RuleId, e.Revision }
            orderby e.SavedAt descending, e.RuleId
            select new Qualification(e.RuleId, e.RuleRevision, e.State, e.SavedAt)).Take(RegulatoryScreens.MaxRows + 1).ToArrayAsync(ct)).ToDictionary(x => x.RuleId);
    }

    private ILookup<Guid, Link> linksByRequirement = Array.Empty<Link>().ToLookup(l => l.RequirementId);
    private async Task LoadVessel(Guid vessel)
    {
        review = await ComplianceWorkspaceEndpoints.Review(vessel, actor, h, db, asOf);
        var effective = ControlEvidenceEndpoints.EffectiveVisible(db, vessel, actor);
        links = Bounded(await db.ControlEvidenceRequirements.AsNoTracking()
            .Where(p => p.VesselId == vessel && p.Kind == "Control" && effective.Any(r => r.Kind == p.Kind && r.Id == p.Id && r.Revision == p.Revision))
            .OrderBy(p => p.Id).ThenBy(p => p.RequirementId).ThenBy(p => p.RuleId)
            .Select(p => new Link(p.Id, p.Revision, p.RequirementId, p.RequirementRevision, p.SourceId, p.SourceRevision, p.RuleId, p.RuleRevision))
            .Take(MaxLinks + 1).ToArrayAsync(ct), MaxLinks);
        linksByRequirement = links.ToLookup(l => l.RequirementId);
    }

    private bool Matches(Requirement r) => (query.Family == null || r.Family == query.Family) && (query.Text == "" ||
        Contains(Known(r.Record.Content.Instrument), Known(r.Record.Content.Amendment), Known(r.Record.Content.Declaration), Known(r.Pinned?.Title), Known(r.Pinned?.Authority), r.Record.Id.ToString("D")));

    // null: no vessel is selected or the caller may not read its controls; the caller sees the reason, never a zero.
    private Assessment? Assess(Requirement r)
    {
        if (review == null) return null;
        var mine = review.Results.Where(x => x.RequirementId == r.Record.Id && x.RequirementRevision == r.Record.Revision).ToArray();
        var linked = linksByRequirement[r.Record.Id].Where(l => l.RequirementRevision == r.Record.Revision && l.SourceId == r.Record.SourceId && l.SourceRevision == r.Record.SourceRevision).ToArray();
        var applicable = mine.Where(x => x.Prediction.Result == RegulatoryScreens.Applicable).ToArray();
        return new(RegulatoryScreens.Applicability(review.Current, mine.Select(x => x.Prediction.Result).ToArray()),
            applicable.Length > 0 && applicable.All(x => linked.Any(l => l.RuleId == x.RuleId && l.RuleRevision == x.Revision)), linked, mine);
    }

    private RegulatoryAssessmentDto AssessmentState()
    {
        if (query.Vessel is not { } vessel) return new(RegulatoryScreens.VesselNotSelected, null, [], null);
        if (!ControlEvidenceEndpoints.Read(actor)) return new(RegulatoryScreens.Withheld, null, [], null);
        var href = $"/app/fleet/{vessel:D}/passport";
        return review is not { Available: true } ? new(RegulatoryScreens.NotAssessed, null, review?.Blockers ?? [], href)
            : new(review.Current ? "CURRENT" : RegulatoryScreens.ReviewRequired, review.EvaluatedAt, review.Blockers, href);
    }

    private async Task<RegulatoryFactDto[]> Profile(Guid vessel)
    {
        string[] keys = ["imo", "flag", "shipType", "classSociety", "gt", "buildDate", "tradingArea", "cargoContext"];
        var current = await RegulatoryDraftEndpoints.ReadCurrent(actor, vessel, db, ct);
        if (!current.Readable) return keys.Select(k => new RegulatoryFactDto(k, RegulatoryScreens.Withheld, null)).ToArray();
        if (current.Draft == null) return keys.Select(k => new RegulatoryFactDto(k, "MISSING", null)).ToArray();
        var c = RegulatoryDraftStorage.Deserialize(current.Draft.ContentJson);
        (string State, string? Value)[] values = [(c.Imo.State, c.Imo.Value), (c.Flag.State, c.Flag.Value), (c.ShipType.State, c.ShipType.Value), (c.ClassSociety.State, c.ClassSociety.Value),
            (c.Gt.State, c.Gt.Value), (c.BuildDate.State, c.BuildDate.Value), (c.TradingArea.State, c.TradingArea.Value), (c.CargoContext.State, c.CargoContext.Value)];
        return keys.Zip(values, (key, v) => v.State == "Known" ? new RegulatoryFactDto(key, "KNOWN", v.Value) : new RegulatoryFactDto(key, v.State == "Unknown" ? "UNKNOWN" : "MISSING", null)).ToArray();
    }

    private string[] Gaps(Requirement r)
    {
        long? current = r.Record.SourceId is { } id && sources.TryGetValue(id, out var source) ? source.Draft.Revision : null;
        return RegulatoryScreens.Gaps(r.Record.Content, r.Family, r.Clause, r.Record.SourceRevision, current, r.Record.LifecycleBasis);
    }
    private RegulatoryCountDto[]? Applicability(IEnumerable<Requirement> rows) => review == null ? null : Counts(rows.Select(r => Assess(r)!.Applicability));
    // Only requirements recorded as applicable are asked for a control.
    private RegulatoryCountDto[]? Binding(IEnumerable<Requirement> rows) => review == null ? null :
        Counts(rows.Select(r => Assess(r)!).Where(a => a.Applicability == RegulatoryScreens.Applicable).Select(a => a.Bound ? "BOUND" : RegulatoryScreens.Unbound));

    private RegulatorySummaryDto Summary(Requirement[] rows) =>
        new(rows.Length, Counts(rows.Select(r => r.Record.Lifecycle)), Counts(rows.SelectMany(r => Gaps(r))), Applicability(rows), Binding(rows));

    // The rows are the planned clauses (candidate work plan) plus every group that has a recorded requirement.
    private RegulatoryCoverageDto[] Coverage(Requirement[] rows)
    {
        var planned = RegulatoryPlan.Items.Select(i => (Family: i.Family ?? RegulatoryScreens.Other, i.Clause, Item: i)).Where(x => query.Family == null || x.Family == query.Family).ToArray();
        string[] order = [.. RegulatoryScreens.Families, RegulatoryScreens.Other, RegulatoryScreens.Undeclared];
        return planned.Select(x => (x.Family, x.Clause)).Concat(rows.Select(r => (r.Family, r.Clause))).Distinct()
            .OrderBy(k => Array.IndexOf(order, k.Family)).ThenBy(k => k.Clause == null)
            .ThenBy(k => Array.FindIndex(planned, p => p.Family == k.Family && p.Clause == k.Clause))
            .Select(k =>
            {
                var recorded = rows.Where(r => r.Family == k.Family && r.Clause == k.Clause).ToArray();
                return new RegulatoryCoverageDto(k.Family, k.Clause, planned.Where(p => p.Family == k.Family && p.Clause == k.Clause).Select(p => p.Item).ToArray(), recorded.Length,
                    Counts(recorded.Select(r => r.Record.Lifecycle)), Applicability(recorded), Binding(recorded));
            }).ToArray();
    }

    private async Task<PageDto<RegulatoryRequirementRowDto>> Requirements(Requirement[] rows)
    {
        var page = Page(rows);
        var assessments = page.Items.ToDictionary(r => r.Record.Id, r => Assess(r));
        var linked = assessments.ToDictionary(x => x.Key, x => x.Value == null ? [] : x.Value.Links.Select(l => l.ControlId).Distinct().ToArray());
        var controls = await Controls(linked.Values.SelectMany(ids => ids.Take(MaxControls)).Distinct().ToArray());
        var items = new List<RegulatoryRequirementRowDto>();
        foreach (var r in page.Items)
        {
            var (record, c, assessment, ids) = (r.Record, r.Record.Content, assessments[r.Record.Id], linked[r.Record.Id]);
            var own = ids.Take(MaxControls).Where(id => controls.ContainsKey(id)).Select(id => controls[id]).ToArray();
            var verifications = own.Select(x => x.Verification).ToList();
            // A linked control that is not listed here was not checked, so it can never count as verified.
            if (own.Length < ids.Length) verifications.Add(RegulatoryScreens.NotVerified);
            RegulatorySourcePinDto? pin = null;
            if (record.SourceId is { } source && record.SourceRevision is { } revision && r.Pinned is { } pinned)
                pin = new(source, revision, sources.TryGetValue(source, out var head) ? head.Draft.Revision : null, pinned.Title, pinned.Authority, pinned.Locator, SourceHref(source));
            items.Add(new(record.Id, record.Revision, RequirementHref(record.Id), r.Family, r.Clause, c.Instrument, c.Amendment, c.EffectiveDate, c.Declaration, pin,
                record.Lifecycle, record.LifecycleBasis, record.Provenance, record.SavedAt,
                assessment?.Applicability ?? (query.Vessel == null ? RegulatoryScreens.VesselNotSelected : RegulatoryScreens.Withheld),
                assessment == null ? [] : assessment.Results.SelectMany(x => UnknownFields(x.Prediction.Reason)).Distinct().Order(StringComparer.Ordinal).Take(20).ToArray(),
                RegulatoryScreens.Status(query.Vessel != null, assessment != null, assessment?.Applicability ?? RegulatoryScreens.NotAssessed, assessment?.Bound == true, verifications),
                own, ids.Length, Gaps(r)));
        }
        return new(items.ToArray(), page.Offset, page.Limit, page.HasMore);
    }
    private static IEnumerable<string> UnknownFields(PredicateReason reason)
    {
        if (reason.Truth == RuleTruth.Unknown && reason.Field != null) yield return reason.Field;
        foreach (var field in (reason.Children ?? []).SelectMany(child => UnknownFields(child))) yield return field;
    }

    private async Task<Dictionary<Guid, RegulatoryControlDto>> Controls(Guid[] ids)
    {
        var items = new Dictionary<Guid, RegulatoryControlDto>();
        if (query.Vessel is not { } vessel || ids.Length == 0) return items;
        var settings = h.RequestServices.GetRequiredService<FederationSettings>();
        var heads = await db.ControlEvidenceHeads.AsNoTracking().Where(x => x.VesselId == vessel && x.Kind == "Control" && ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        var rows = await ControlEvidenceEndpoints.EffectiveVisible(db, vessel, actor).Where(r => r.Kind == "Control" && ids.Contains(r.Id)).ToArrayAsync(ct);
        var current = ControlEvidenceEndpoints.CurrentVisible(db, vessel, actor);
        foreach (var row in rows)
        {
            var head = heads[row.Id];
            var control = await ControlEvidenceEndpoints.ProjectCurrent(db, row, head.Version, asOf, ct, actor, settings);
            var evidence = await current.CountAsync(r => r.Kind == "Evidence" && db.ControlEvidenceEdges.Any(e => e.VesselId == vessel && e.Kind == r.Kind && e.Id == r.Id && e.Revision == r.Revision &&
                e.TargetKind == "Control" && e.TargetId == row.Id && e.TargetRevision == row.Revision), ct);
            DateTimeOffset? verified = null;
            if (control.Verification == RegulatoryScreens.Verified)
                verified = await db.HumanReviewEvents.AsNoTracking().Where(e => e.VesselId == vessel && e.Kind == "Verification" && e.State == "VERIFIED" &&
                    e.ControlId == row.Id && e.ControlRevision == row.Revision && e.SavedAt <= asOf).MaxAsync(e => (DateTimeOffset?)e.SavedAt, ct);
            items[row.Id] = new(row.Id, row.Revision, control.Content.Title, head.PublishedRevision == row.Revision ? "PUBLISHED" : ControlLifecyclePolicy.State(head.ControlState),
                control.Content.OwnerId != null || control.Content.OwnerRole != null, control.Content.Frequency, control.Content.EvidencePolicy, control.Content.VerificationPolicy,
                evidence, control.Verification, verified, control.Effectiveness);
        }
        return items;
    }

    private static string Truth(RuleTruth value) => value switch { RuleTruth.True => "TRUE", RuleTruth.False => "FALSE", _ => "UNKNOWN" };
    private static IEnumerable<RegulatoryFactorDto> Factors(PredicateReason reason) => reason.Field is { } field
        ? [new(reason.Path, field, reason.Operator, Truth(reason.Truth), reason.Reason)] : (reason.Children ?? []).SelectMany(child => Factors(child));

    // The recorded evaluation as it was saved: nothing is evaluated again and no fact value is added.
    private PageDto<RegulatoryReasonDto> Reasons(ComplianceApplicabilityDto recorded)
    {
        var heads = requirements.ToDictionary(r => r.Record.Id);
        var page = Page(recorded.Results);
        return new(page.Items.Select(x => new RegulatoryReasonDto(x.RuleId, x.Revision, x.RequirementId,
            x.RequirementId is { } id && heads.TryGetValue(id, out var owner) ? Known(owner.Record.Content.Instrument) : null,
            RegulatoryScreens.Applicability(recorded.Current, [x.Prediction.Result]), Factors(x.Prediction.Reason).ToArray(), x.Prediction.Blockers, RuleHref(x.RequirementId, x.SourceId))).ToArray(),
            page.Offset, page.Limit, page.HasMore);
    }

    // Every effective control of the vessel, with or without a requirement link. A retired control has no effective revision.
    private async Task<PageDto<RegulatoryControlDto>> ControlPage(Guid vessel)
    {
        var ids = await ControlEvidenceEndpoints.EffectiveVisible(db, vessel, actor).Where(r => r.Kind == "Control").OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id)
            .Skip(query.Offset).Take(RegulatoryScreens.PageSize + 1).Select(r => r.Id).ToArrayAsync(ct);
        var items = await Controls(ids.Take(RegulatoryScreens.PageSize).ToArray());
        return new(ids.Take(RegulatoryScreens.PageSize).Select(id => items[id]).ToArray(), query.Offset, RegulatoryScreens.PageSize, ids.Length > RegulatoryScreens.PageSize);
    }

    // A requirement without a control keeps its own row. Only a current recorded NOT_APPLICABLE result removes a requirement.
    private async Task<PageDto<RegulatoryGateDto>> Gates()
    {
        var page = Page(requirements.Select(r => (Requirement: r, Assessment: Assess(r)!)).Where(x => x.Assessment.Applicability != RegulatoryScreens.NotApplicable)
            .SelectMany(x => x.Assessment.Links.Select(l => (Guid?)l.ControlId).Distinct().DefaultIfEmpty().Select(control => (x.Requirement, x.Assessment.Applicability, Control: control))).ToArray());
        var controls = await Controls(page.Items.Where(x => x.Control != null).Select(x => x.Control!.Value).Distinct().ToArray());
        return new(page.Items.Select(x => {
            var control = x.Control is { } id ? controls.GetValueOrDefault(id) : null;
            return new RegulatoryGateDto(x.Requirement.Record.Id, x.Requirement.Record.Revision, RequirementHref(x.Requirement.Record.Id), x.Requirement.Family, x.Requirement.Clause,
                Known(x.Requirement.Record.Content.Instrument), x.Applicability, control,
                RegulatoryScreens.OpenSteps(x.Applicability, control != null, control?.State, control?.Evidence ?? 0, control?.Verification));
        }).ToArray(), page.Offset, page.Limit, page.HasMore);
    }

    private async Task<PageDto<RegulatoryRuleDto>> RulePage()
    {
        var heads = requirements.ToDictionary(r => r.Record.Id);
        var page = Page(rules);
        var ids = page.Items.Select(r => r.Id).ToArray();
        var bodies = await db.RuleRevisions.AsNoTracking().Where(r => ids.Contains(r.Id) && db.RuleDrafts.Any(d => d.Id == r.Id && d.Revision == r.Revision))
            .Select(r => new { r.Id, r.RuleJson, r.ReviewStatus }).ToDictionaryAsync(r => r.Id, ct);
        return new(page.Items.Select(r => {
            var body = bodies[r.Id];
            ApplicabilityRule? rule = null;
            try { rule = body.RuleJson == null ? null : ApplicabilityEngine.Parse(body.RuleJson); }
            catch (Exception e) when (e is JsonException or InvalidOperationException) { }
            return new RegulatoryRuleDto(r.Id, r.Revision, rule != null ? "READABLE" : body.RuleJson == null ? "INCOMPLETE" : "UNREADABLE", Title(rule?.TitleTr), Title(rule?.TitleEn), Label(r, heads),
                body.ReviewStatus, qualifications.GetValueOrDefault(r.Id) is { } q && q.RuleRevision == r.Revision ? q.State : null, rule?.Lifecycle.EffectiveFrom, rule?.Lifecycle.EffectiveTo,
                rule?.ExampleOnly == true, rule == null ? [] : RegulatoryScreens.Scope(rule.Scope), rule == null ? [] : RegulatoryScreens.Criteria(rule.When), rule?.Then.GetProperty("result").GetString(), r.SavedAt,
                RuleHref(r.RequirementId, r.SourceId));
        }).ToArray(), page.Offset, page.Limit, page.HasMore);
    }
    private static string? Title(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private PageDto<RegulatorySourceRowDto> Sources()
    {
        var pins = requirements.Where(r => r.Record.SourceId != null).ToLookup(r => r.Record.SourceId!.Value);
        var bound = rules.Where(r => r.SourceId != null).ToLookup(r => r.SourceId!.Value);
        var page = Page(sources.Values.Where(s => query.Text == "" || Contains(Known(s.Content.Title), Known(s.Content.Authority), Known(s.Content.Locator), Known(s.Content.Amendment), s.Draft.Id.ToString("D")))
            .OrderByDescending(s => s.Draft.SavedAt).ThenBy(s => s.Draft.Id).ToArray());
        return new(page.Items.Select(s =>
        {
            var (id, revision, c) = (s.Draft.Id, s.Draft.Revision, s.Content);
            // A qualification counts only for the rule revision it was recorded on and for this source revision.
            var (lifecycle, basis) = RequirementLifecyclePolicy.Derive(bound[id].Where(r => r.SourceRevision == revision && qualifications.GetValueOrDefault(r.Id)?.RuleRevision == r.Revision)
                .Select(r => qualifications[r.Id].State));
            return new RegulatorySourceRowDto(id, revision, SourceHref(id), RegulatoryScreens.Family(c.Title), c.Title, c.Authority, c.Locator, c.Amendment, c.EffectiveDate, c.ObservedAt,
                s.Draft.Provenance, s.Draft.SavedAt, pins[id].Count(), pins[id].Count(r => r.Record.SourceRevision < revision), bound[id].Count(), lifecycle, basis);
        }).ToArray(), page.Offset, page.Limit, page.HasMore);
    }

    private RegulatorySchemaDto[] Schema()
    {
        int In(Func<RegisterContent, TextInput> field, string state) => requirements.Count(r => field(r.Record.Content).State == state);
        RegulatorySchemaDto Declared(RegulatorySchemaField f, Func<RegisterContent, TextInput> field) => new(f.Key, f.Owner, In(field, "Known"), In(field, "Unknown"), In(field, "Missing"));
        return RegulatoryScreens.SchemaFields.Select(f => f.Key switch
        {
            "record_id" or "requirement_ref" or "record_datetime" => new RegulatorySchemaDto(f.Key, f.Owner, requirements.Length, 0, 0),
            "instrument" => Declared(f, c => c.Instrument),
            "clause" => new RegulatorySchemaDto(f.Key, f.Owner, requirements.Count(r => r.Clause != null), 0, requirements.Count(r => r.Clause == null)),
            "edition" => Declared(f, c => c.Amendment),
            "effective_date" => Declared(f, c => c.EffectiveDate),
            "notes" => Declared(f, c => c.Declaration),
            _ => new RegulatorySchemaDto(f.Key, f.Owner, null, null, null)
        }).ToArray();
    }

    // Append-only revisions of sources, requirements and rules plus recorded qualification events, newest first.
    private async Task<PageDto<RegulatoryChangeDto>> Changes()
    {
        var take = query.Offset + RegulatoryScreens.PageSize + 1;
        var source = query.Source;
        var registers = await db.RegisterRevisions.AsNoTracking().Where(r => source == null || r.Kind == "Source" && r.Id == source || r.SourceId == source)
            .OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id).ThenByDescending(r => r.Revision).Take(take).ToArrayAsync(ct);
        var ruleRows = await db.RuleRevisions.AsNoTracking().Where(r => readsRules && (source == null || r.SourceId == source))
            .OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id).ThenByDescending(r => r.Revision).Take(take)
            .Select(r => new { r.Id, r.Revision, r.SavedAt, r.RequirementId, r.SourceId }).ToArrayAsync(ct);
        var events = await (from e in db.RegulatoryQualificationEvents.AsNoTracking()
            join r in db.RuleRevisions.AsNoTracking() on new { e.TenantId, Id = e.RuleId, Revision = e.RuleRevision } equals new { r.TenantId, r.Id, r.Revision }
            where readsRules && (source == null || r.SourceId == source)
            orderby e.SavedAt descending, e.RuleId, e.Revision descending
            select new { e.RuleId, e.Revision, e.SavedAt, e.State, r.RequirementId, r.SourceId }).Take(take).ToArrayAsync(ct);
        var merged = registers.Select(r => new RegulatoryChangeDto(r.Kind == "Source" ? "SOURCE_REVISION" : "REQUIREMENT_REVISION", r.Id, r.Revision, r.SavedAt, null, null, [],
                r.Kind == "Source" ? SourceHref(r.Id) : RequirementHref(r.Id)))
            .Concat(ruleRows.Select(r => new RegulatoryChangeDto("RULE_REVISION", r.Id, r.Revision, r.SavedAt, null, null, [], RuleHref(r.RequirementId, r.SourceId))))
            .Concat(events.Select(e => new RegulatoryChangeDto("QUALIFICATION", e.RuleId, e.Revision, e.SavedAt, null, e.State, [], RuleHref(e.RequirementId, e.SourceId))))
            .OrderByDescending(x => x.SavedAt).ThenBy(x => x.Kind, StringComparer.Ordinal).ThenBy(x => x.Id).ThenByDescending(x => x.Revision)
            .Skip(query.Offset).Take(RegulatoryScreens.PageSize + 1).ToArray();
        // A register revision is compared with its immediate predecessor; a first revision has nothing to compare.
        var contents = registers.ToDictionary(r => (r.Kind, r.Id, r.Revision), r => r.ContentJson);
        var shown = merged.Take(RegulatoryScreens.PageSize).Select(x => (Row: x, Register: x.Kind switch { "SOURCE_REVISION" => "Source", "REQUIREMENT_REVISION" => "Requirement", _ => null })).ToArray();
        var ids = shown.Where(x => x.Register != null).Select(x => x.Row.Id).Distinct().ToArray();
        var numbers = shown.Where(x => x.Register != null).Select(x => x.Row.Revision - 1).Distinct().ToArray();
        var prior = (await db.RegisterRevisions.AsNoTracking().Where(r => ids.Contains(r.Id) && numbers.Contains(r.Revision)).Select(r => new { r.Kind, r.Id, r.Revision, r.ContentJson }).ToArrayAsync(ct))
            .ToDictionary(r => (r.Kind, r.Id, r.Revision), r => r.ContentJson);
        return new(shown.Select(x =>
        {
            if (x.Register is not { } kind) return x.Row;
            var after = RegisterStorage.Deserialize(contents[(kind, x.Row.Id, x.Row.Revision)]);
            var row = x.Row with { Label = Known(kind == "Source" ? after.Title : after.Instrument) };
            if (!prior.TryGetValue((kind, x.Row.Id, x.Row.Revision - 1), out var json)) return row;
            return row with { Changes = RegulatoryScreens.Fields(RegisterStorage.Deserialize(json)).Zip(RegulatoryScreens.Fields(after))
                .Where(pair => pair.First.Value != pair.Second.Value).Select(pair => new RegulatoryFieldChangeDto(pair.First.Field, pair.First.Value, pair.Second.Value)).ToArray() };
        }).ToArray(), query.Offset, RegulatoryScreens.PageSize, merged.Length > RegulatoryScreens.PageSize);
    }

    // Records that still pin an older revision. Being listed is a review candidate, not a statement that the change matters.
    private List<RegulatoryImpactDto> Impact()
    {
        var items = new List<RegulatoryImpactDto>();
        var heads = requirements.ToDictionary(r => r.Record.Id);
        void Add(string kind, Guid id, string? label, string upstream, Guid? upstreamId, long? pinned, string? href)
        {
            if (upstreamId is not { } target || pinned is not { } revision) return;
            long current = 0;
            if (upstream == "SOURCE" && sources.TryGetValue(target, out var s)) current = s.Draft.Revision;
            if (upstream == "REQUIREMENT" && heads.TryGetValue(target, out var r)) current = r.Record.Revision;
            if (current > revision) items.Add(new(kind, id, label, upstream, target, revision, current, href));
        }
        foreach (var r in requirements) Add("REQUIREMENT", r.Record.Id, Known(r.Record.Content.Instrument), "SOURCE", r.Record.SourceId, r.Record.SourceRevision, RequirementHref(r.Record.Id));
        foreach (var r in rules)
        {
            var (label, href) = (Label(r, heads), RuleHref(r.RequirementId, r.SourceId));
            Add("RULE", r.Id, label, "SOURCE", r.SourceId, r.SourceRevision, href);
            Add("RULE", r.Id, label, "REQUIREMENT", r.RequirementId, r.RequirementRevision, href);
        }
        // Several rule links of one control may pin the same older revision; the control is listed once per upstream record.
        var passport = $"/app/fleet/{query.Vessel:D}/passport";
        foreach (var l in links.DistinctBy(l => (l.ControlId, l.SourceId, l.SourceRevision))) Add("CONTROL", l.ControlId, null, "SOURCE", l.SourceId, l.SourceRevision, passport);
        foreach (var l in links.DistinctBy(l => (l.ControlId, l.RequirementId, l.RequirementRevision))) Add("CONTROL", l.ControlId, null, "REQUIREMENT", l.RequirementId, l.RequirementRevision, passport);
        return items;
    }
    private static string? Label(Rule rule, Dictionary<Guid, Requirement> heads) =>
        rule.RequirementId is { } id && heads.TryGetValue(id, out var owner) ? Known(owner.Record.Content.Instrument) : null;

    // Internal records only: there is no external regulatory feed and no watched-source policy.
    private List<RegulatoryRadarDto> Radar()
    {
        var today = DateOnly.FromDateTime(asOf.UtcDateTime);
        static DateOnly? Date(TextInput value) => DateOnly.TryParseExact(Known(value), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
        var heads = requirements.ToDictionary(r => r.Record.Id);
        var dated = sources.Values.Select(s => new RegulatoryRadarDto("FUTURE_SOURCE", s.Draft.Id, Known(s.Content.Title), null, Date(s.Content.EffectiveDate), s.Draft.SavedAt, SourceHref(s.Draft.Id)))
            .Concat(requirements.Select(r => new RegulatoryRadarDto("FUTURE_REQUIREMENT", r.Record.Id, Known(r.Record.Content.Instrument), r.Record.Lifecycle, Date(r.Record.Content.EffectiveDate),
                r.Record.SavedAt, RequirementHref(r.Record.Id)))).Where(x => x.EffectiveDate > today).OrderBy(x => x.EffectiveDate).ThenBy(x => x.Id);
        var pending = rules.Where(r => qualifications.GetValueOrDefault(r.Id)?.State is "DRAFT" or "IN_REVIEW" or "IN_PRINCIPLE" or "ADOPTED" or "AWAITING" or "FUTURE_EFFECTIVE")
            .Select(r => new RegulatoryRadarDto("PENDING_QUALIFICATION", r.Id, Label(r, heads), qualifications[r.Id].State, null, qualifications[r.Id].SavedAt, RuleHref(r.RequirementId, r.SourceId)));
        var pinned = requirements.Select(r => (r.Record.SourceId, r.Record.SourceRevision)).ToHashSet();
        var unadopted = sources.Values.Where(s => !pinned.Contains((s.Draft.Id, s.Draft.Revision))).OrderByDescending(s => s.Draft.SavedAt).ThenBy(s => s.Draft.Id)
            .Select(s => new RegulatoryRadarDto("SOURCE_NOT_ADOPTED", s.Draft.Id, Known(s.Content.Title), null, null, s.Draft.SavedAt, SourceHref(s.Draft.Id)));
        return [.. dated, .. pending, .. unadopted];
    }
}
