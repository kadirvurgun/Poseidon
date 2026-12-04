using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;
using static Poseidon.Api.CrewComplianceEndpoints;

namespace Poseidon.Api;

// 13.05 screens cargo-applicability, imdg-control, bulk-cargo-readiness (62.03) and dangerous-goods-response (61.02 §17). One person
// records what the papers say, another person reviews. Steps that need an approved rule set or classification source are refused here.
public static class CargoCaseEndpoints
{
    private const string ReadAction = "CargoCaseRead", WriteAction = "CargoCaseCommand", ResponseAction = "DangerousGoodsResponseRead";
    private const int Limit = 100, MaxContentBytes = 131072;

    public static void MapCargoCases(this IEndpointRouteBuilder app)
    {
        var v = app.MapGroup("/api/v1/vessels/{vessel:guid}").RequireAuthorization("DirectoryRead");
        v.MapGet("/dangerous-goods-response", (Guid vessel, HttpContext h, PoseidonDbContext db) => Response(vessel, h, db)).WithName("DangerousGoodsResponse").Produces<DangerousGoodsResponseView>();
        var g = v.MapGroup("/cargo-cases");
        g.MapGet("", (Guid vessel, HttpContext h, PoseidonDbContext db) => List(vessel, h, db)).WithName("CargoCaseList").Produces<CargoCaseList>();
        g.MapPost("", (Guid vessel, HttpContext h, PoseidonDbContext db) => Save(vessel, h, db)).WithName("CargoCaseSave").Accepts<CargoCaseCommand>("application/json").Produces<CrewCommandOutcome>();
        g.MapGet("/{id:guid}", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => Detail(vessel, id, h, db)).WithName("CargoCaseDetail").Produces<CargoCaseView>();
        g.MapPost("/{id:guid}/state", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => Step(vessel, id, h, db, "CargoCaseState", a => Submits(h, a, vessel), CargoCasePolicy.Actions))
            .WithName("CargoCaseState").Accepts<CargoStateCommand>("application/json").Produces<CrewCommandOutcome>();
        g.MapPost("/{id:guid}/retraction-review", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) =>
            Step(vessel, id, h, db, "CargoRetractionReview", a => Decides(h, a, CargoCasePolicy.RetractionPermission), CargoCasePolicy.RetractionDecisions))
            .WithName("CargoRetractionReview").Accepts<CargoStateCommand>("application/json").Produces<CrewCommandOutcome>();
        g.MapPost("/{id:guid}/classification-review", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => ReviewClassification(vessel, id, h, db))
            .WithName("CargoClassificationReview").Accepts<CargoReviewCommand>("application/json").Produces<CrewCommandOutcome>();
        g.MapPost("/{id:guid}/observations", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => Observe(vessel, id, h, db))
            .WithName("CargoObservationRecord").Accepts<CargoObservationCommand>("application/json").Produces<CrewCommandOutcome>();
        g.MapPost("/{id:guid}/observations/{observation:guid}/review", (Guid vessel, Guid id, Guid observation, HttpContext h, PoseidonDbContext db) => ReviewObservation(vessel, id, observation, h, db))
            .WithName("CargoObservationReview").Accepts<CargoReviewCommand>("application/json").Produces<CrewCommandOutcome>();
    }

    internal static bool Reads(TrustedActor? a) => VoyageAccess.Has(a, CargoCasePolicy.ReadPermission);
    private static bool ReadsDetails(TrustedActor? a) => Reads(a) && a!.Permissions.Contains(CargoCasePolicy.DetailPermission);
    private static bool ReadsLogistics(TrustedActor? a) => Reads(a) && a!.Permissions.Contains(CargoCasePolicy.LogisticsPermission);
    internal static bool ReadsResponse(TrustedActor? a) => Reads(a) && a!.Permissions.Contains(CargoCasePolicy.ResponsePermission);
    // A writer replaces the whole declaration, so every part has to be readable.
    private static bool Writes(TrustedActor? a, Guid vessel) => ReadsDetails(a) && ReadsLogistics(a) && a!.HasWriteAttribution && a.Permissions.Contains(CargoCasePolicy.WritePermission) && a.CanEditVessel(vessel);
    // Submissions, observations and decisions are steps of one person; an AI or a service may only keep a draft.
    private static bool Submits(HttpContext h, TrustedActor? a, Guid vessel) => Writes(a, vessel) && CertificateRenewalEndpoints.Human(h, a!);
    private static bool Observes(HttpContext h, TrustedActor? a, Guid vessel) => ReadsDetails(a) && a!.HasWriteAttribution && CertificateRenewalEndpoints.Human(h, a) && a.Permissions.Contains(CargoObservationPolicy.RecordPermission) && a.CanEditVessel(vessel);
    private static bool Decides(HttpContext h, TrustedActor? a, string permission) => ReadsDetails(a) && a!.HasWriteAttribution && CertificateRenewalEndpoints.Human(h, a) && a.Permissions.Contains(permission);
    private static CargoRights Rights(HttpContext h, TrustedActor a, Guid vessel) => new(ReadsDetails(a), ReadsLogistics(a), Writes(a, vessel), Submits(h, a, vessel), Observes(h, a, vessel),
        Decides(h, a, CargoClassificationPolicy.VerifyPermission), Decides(h, a, CargoObservationPolicy.ReviewPermission), Decides(h, a, CargoCasePolicy.RetractionPermission));

    private static CargoContent Content(CargoCaseRevision r) => JsonSerializer.Deserialize<CargoContent>(r.ContentJson!, Json)!;
    private static Guid[] Linked(CargoContent c) => c.Details.Documents.Where(d => d.DocumentId != null).Select(d => d.DocumentId!.Value).Distinct().ToArray();
    private static IQueryable<ControlledDocument> Documents(PoseidonDbContext db, TrustedActor a, Guid vessel)
    {
        bool reads = ControlledDocumentEndpoints.CanReadDocuments(a), isps = ControlledDocumentEndpoints.Isps(a);
        return db.ControlledDocuments.AsNoTracking().Where(d => reads && d.VesselId == vessel && (!d.IspsRestricted || isps));
    }
    private static async Task<HashSet<Guid>> Visible(PoseidonDbContext db, TrustedActor a, Guid vessel, IEnumerable<CargoContent> contents, CancellationToken ct)
    {
        var linked = contents.SelectMany(Linked).Distinct().ToArray();
        return linked.Length == 0 ? [] : (await Documents(db, a, vessel).Where(d => linked.Contains(d.Id)).Select(d => d.Id).ToArrayAsync(ct)).ToHashSet();
    }
    // What the reader may see of a version: whole parts by right, links only when the reader can open their target.
    private static CargoContentDto Shown(CargoContent c, TrustedActor a, HashSet<Guid> documents) => new(c.Code, c.CargoName, c.Form, c.DeclaredBy, c.DeclaredAt,
        !ReadsDetails(a) ? null : c.Details with { Documents = c.Details.Documents.Select(d => d.DocumentId is { } id && !documents.Contains(id) ? d with { DocumentId = null } : d).ToArray() },
        !ReadsLogistics(a) ? null : VoyageEndpoints.Reads(a) ? c.Logistics : c.Logistics with { VoyageId = null });
    private static bool HiddenLinks(CargoContent c, TrustedActor a, HashSet<Guid> documents) => c.Logistics.VoyageId != null && !VoyageEndpoints.Reads(a) || Linked(c).Any(id => !documents.Contains(id));

    private static async Task<Dictionary<Guid, CargoContent>> Contents(PoseidonDbContext db, CargoCase[] heads, CancellationToken ct)
    {
        var ids = heads.Select(x => x.Id).ToArray(); var revisions = heads.Select(x => x.ContentRevision).Distinct().ToArray(); var current = heads.ToDictionary(x => x.Id, x => x.ContentRevision);
        return (await db.CargoCaseRevisions.AsNoTracking().Where(r => ids.Contains(r.CaseId) && revisions.Contains(r.Revision) && r.ContentJson != null).ToArrayAsync(ct))
            .Where(r => current[r.CaseId] == r.Revision).ToDictionary(r => r.CaseId, Content);
    }
    // Separation of duties over the whole history: every account that wrote, submitted, corrected or asked to retract, and every observer.
    private static async Task<HashSet<Guid>> Authored(PoseidonDbContext db, Guid[] cases, Guid actor, CancellationToken ct) =>
        (await db.CargoCaseRevisions.AsNoTracking().Where(r => cases.Contains(r.CaseId) && r.ActorId == actor && CargoCasePolicy.AuthorActions.Contains(r.Action)).Select(r => r.CaseId).Distinct().ToArrayAsync(ct)).ToHashSet();
    private static async Task<HashSet<Guid>> Observed(PoseidonDbContext db, Guid[] cases, Guid actor, CancellationToken ct) =>
        (await db.CargoObservations.AsNoTracking().Where(o => cases.Contains(o.CaseId) && o.ActorId == actor).Select(o => o.CaseId).Distinct().ToArrayAsync(ct)).ToHashSet();

    private static async Task<CargoCaseDto[]> Rows(PoseidonDbContext db, TrustedActor actor, Guid vessel, CargoCase[] heads, CancellationToken ct)
    {
        var ids = heads.Select(x => x.Id).ToArray(); var contents = await Contents(db, heads, ct); var documents = await Visible(db, actor, vessel, contents.Values, ct);
        var authored = await Authored(db, ids, actor.Id, ct); var observed = await Observed(db, ids, actor.Id, ct);
        var reviews = await db.CargoReviews.AsNoTracking().Where(r => ids.Contains(r.CaseId)).Select(r => new { r.CaseId, r.ObservationId, r.VersionNo, r.Result }).ToArrayAsync(ct);
        var results = reviews.Where(r => r.ObservationId != null).ToDictionary(r => r.ObservationId!.Value, r => r.Result);
        var observations = (await db.CargoObservations.AsNoTracking().Where(o => ids.Contains(o.CaseId)).Select(o => new { o.CaseId, o.Id, o.Supersedes, o.VersionNo }).ToArrayAsync(ct))
            .ToLookup(o => o.CaseId, o => new CargoReadinessPolicy.Observation(o.Id, o.Supersedes, o.VersionNo, results.GetValueOrDefault(o.Id)));
        bool details = ReadsDetails(actor), logistics = ReadsLogistics(actor), writes = Writes(actor, vessel), links = VoyageEndpoints.Reads(actor) && ControlledDocumentEndpoints.CanReadDocuments(actor);
        return heads.Select(x => {
            var content = contents[x.Id]; var hidden = HiddenLinks(content, actor, documents);
            var classification = x.State == CargoCasePolicy.Draft ? null : reviews.SingleOrDefault(r => r.CaseId == x.Id && r.ObservationId == null && r.VersionNo == x.VersionNo)?.Result;
            // The gaps of the whole declaration decide the reasons; the names of the gaps follow the rights of the reader.
            var (result, reasons) = CargoReadinessPolicy.Assess(x.State, CargoCasePolicy.Missing(content, true, true).Length > 0, classification, CargoReadinessPolicy.Failed([.. observations[x.Id]], x.VersionNo));
            return new CargoCaseDto(x.Id, x.State, x.RetractionCause, x.VersionNo, x.Revision, x.Version, Shown(content, actor, documents), CargoCasePolicy.Missing(content, details, logistics), result, reasons,
                CargoReadinessPolicy.Unresolved, classification, hidden || !links, authored.Contains(x.Id), observed.Contains(x.Id), writes && x.State == CargoCasePolicy.Draft && !hidden, x.SavedAt);
        }).ToArray();
    }

    private static async Task<IResult> List(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        var ct = h.RequestAborted; var actor = Actor(h);
        if (await VoyageAccess.Denied(h, db, ReadAction, vessel, Reads(actor)) is { } denied) return denied;
        var heads = await db.CargoCases.AsNoTracking().Where(x => x.VesselId == vessel).OrderBy(x => x.State == CargoCasePolicy.Closed || x.State == CargoCasePolicy.Retracted).ThenByDescending(x => x.SavedAt).ThenBy(x => x.Id)
            .Take(Limit + 1).ToArrayAsync(ct);
        var rows = await Rows(db, actor!, vessel, heads.Take(Limit).ToArray(), ct);
        var voyages = !ReadsLogistics(actor) || !VoyageEndpoints.Reads(actor) ? [] : await db.Voyages.AsNoTracking().Where(v => v.VesselId == vessel).OrderByDescending(v => v.SavedAt).ThenBy(v => v.Id).Take(200)
            .Select(v => new CargoOption(v.Id, v.Code)).ToArrayAsync(ct);
        var documents = !ReadsDetails(actor) ? [] : await Documents(db, actor!, vessel).OrderBy(d => d.Code).ThenBy(d => d.Id).Take(500).Select(d => new CargoOption(d.Id, d.Code + " - " + d.Title)).ToArrayAsync(ct);
        await Audit(h, ReadAction, "Success", vessel);
        return Results.Ok(new CargoCaseList(vessel, rows, heads.Length > Limit, voyages, documents, Rights(h, actor!, vessel), CargoReadinessPolicy.MissingSources));
    }

    private static async Task<IResult> Detail(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db)
    {
        var ct = h.RequestAborted; var actor = Actor(h);
        if (await VoyageAccess.Denied(h, db, ReadAction, vessel, Reads(actor)) is { } denied) return denied;
        var head = await db.CargoCases.AsNoTracking().SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == id, ct);
        if (head == null) return await Fail(h, ReadAction, 404, "resource_not_found");
        var row = (await Rows(db, actor!, vessel, [head], ct))[0]; var details = ReadsDetails(actor);
        var history = await db.CargoCaseRevisions.AsNoTracking().Where(r => r.CaseId == id && r.Revision <= head.Revision).OrderByDescending(r => r.Revision).Take(Limit + 1).ToArrayAsync(ct);
        var contents = history.Take(Limit).Where(r => r.ContentJson != null).ToDictionary(r => r.Revision, Content); var documents = await Visible(db, actor!, vessel, contents.Values, ct);
        var reviews = !details ? [] : await db.CargoReviews.AsNoTracking().Where(r => r.CaseId == id && r.Revision <= head.Revision).OrderByDescending(r => r.Revision).ToArrayAsync(ct);
        var observations = !details ? [] : await db.CargoObservations.AsNoTracking().Where(o => o.CaseId == id && o.Revision <= head.Revision).OrderByDescending(o => o.Revision).ToArrayAsync(ct);
        CargoReviewDto review(CargoReview r) => new(r.VersionNo, r.Result, r.Reason, r.ActorId, r.ActorId == actor!.Id, r.SavedAt);
        await Audit(h, ReadAction, "Success", id);
        return Results.Ok(new CargoCaseView(row, history.Take(Limit).Select(r => new CargoCaseRevisionDto(r.Revision, r.VersionNo, r.State, r.Action, r.Cause, details ? r.Reason : null, r.ActorId, r.ActorId == actor!.Id, r.SavedAt,
                contents.TryGetValue(r.Revision, out var c) ? Shown(c, actor!, documents) : null)).ToArray(), history.Length > Limit,
            !details ? null : observations.Select(o => new CargoObservationDto(o.Id, o.VersionNo, o.Kind, o.Outcome, o.Description, o.ObservedAt, o.Supersedes, observations.FirstOrDefault(n => n.Supersedes == o.Id)?.Id,
                o.ActorId, o.ActorId == actor!.Id, o.SavedAt, reviews.Where(r => r.ObservationId == o.Id).Select(review).FirstOrDefault())).ToArray(),
            !details ? null : reviews.Where(r => r.ObservationId == null).Select(review).ToArray(), Rights(h, actor!, vessel)));
    }

    private static async Task<IResult> Response(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        var ct = h.RequestAborted; var actor = Actor(h);
        if (await VoyageAccess.Denied(h, db, ResponseAction, vessel, ReadsResponse(actor)) is { } denied) return denied;
        // Open files of every form: a file whose form is unknown is never left out of an emergency view.
        var heads = await db.CargoCases.AsNoTracking().Where(x => x.VesselId == vessel && x.State != CargoCasePolicy.Closed && x.State != CargoCasePolicy.Retracted).OrderBy(x => x.Code).Take(Limit + 1).ToArrayAsync(ct);
        var rows = await Rows(db, actor!, vessel, heads.Take(Limit).ToArray(), ct);
        var ids = rows.SelectMany(r => r.Content.Details?.Documents ?? []).Where(d => d.DocumentId != null).Select(d => d.DocumentId!.Value).Distinct().ToArray();
        var documents = ids.Length == 0 ? [] : await Documents(db, actor!, vessel).Where(d => ids.Contains(d.Id)).OrderBy(d => d.Code).ThenBy(d => d.Id)
            .Select(d => new { d.Id, d.Code, d.Title, d.CurrentRevision }).ToArrayAsync(ct);
        await Audit(h, ResponseAction, "Success", vessel);
        return Results.Ok(new DangerousGoodsResponseView(vessel, rows, heads.Length > Limit, documents.Select(d => new CargoLinkedDocument(d.Id, d.Code, d.Title, d.CurrentRevision, $"/app/document-compare/{vessel}?document={d.Id}")).ToArray(),
            ReadsDetails(actor), ReadsLogistics(actor), ControlledDocumentEndpoints.CanReadDocuments(actor), CargoReadinessPolicy.ResponseMissingSources, true));
    }

    private static bool Line(string? text, int max, bool required = false) => CyberAccess.Line(text, max, required);
    private static bool Valid(CargoContent? c, DateTimeOffset now) =>
        c is { Details: { SubsidiaryRisks: not null, Temperatures: not null, Amounts: not null, Packages: not null, Documents: not null } d, Logistics: { Units: not null } l } &&
        CyberAccess.Key(c.Code) && Line(c.CargoName, 240, true) && CargoCasePolicy.Forms.Contains(c.Form) && Line(c.DeclaredBy, 160, true) && VoyageAccess.Utc(c.DeclaredAt) && (c.DeclaredAt == null || c.DeclaredAt <= now) &&
        CargoCasePolicy.UnShape(d.UnNumber) && Line(d.ProperShippingName, 240) && Line(d.ClassCode, 32) && d.SubsidiaryRisks.Length <= 10 && d.SubsidiaryRisks.All(r => Line(r, 32, true)) &&
        d.SubsidiaryRisks.Distinct().Count() == d.SubsidiaryRisks.Length && CargoCasePolicy.PackingGroups.Contains(d.PackingGroup) && CargoCasePolicy.Choices.Contains(d.MarinePollutant) &&
        Line(d.HazardCategory, 160) && Line(d.PollutionCategory, 160) && Line(d.BulkSchedule, 160) && Line(d.GrainProfile, 160) && Line(d.ResponsibleRole, 160) && Text(d.Remarks, 2000, false) &&
        d.Temperatures.Length <= 10 && d.Temperatures.All(Valid) && d.Amounts.Length <= 20 && d.Amounts.All(a => a != null && CargoCasePolicy.Bases.Contains(a.Basis) && CargoCasePolicy.IsDecimal(a.Value, false) && Line(a.Unit, 32, true)) &&
        d.Packages.Length <= 100 && d.Packages.All(p => p != null && Line(p.Type, 120, true) && p.Count is null or >= 0 and <= 1000000) && d.Documents.Length <= 60 && d.Documents.All(x => Valid(x, now)) &&
        l.VoyageId != Guid.Empty && Line(l.ReportedStowage, 240) && l.Units.Length <= 200 && l.Units.All(Valid) && l.Units.Select(u => u.Identifier.ToUpperInvariant()).Distinct().Count() == l.Units.Length;
    private static bool Valid(CargoTemperature? t) => t != null && CargoCasePolicy.TemperatureKinds.Contains(t.Kind) && CargoCasePolicy.TemperatureUnits.Contains(t.Unit) && CargoCasePolicy.Qualities.Contains(t.Quality) &&
        CargoCasePolicy.IsDecimal(t.Value, t.Unit == "CELSIUS") && (t.Value == null) == (t.Quality == "MISSING");
    private static bool Valid(CargoUnit? u) => u != null && CargoCasePolicy.IdentifierKinds.Contains(u.IdentifierKind) && Line(u.Identifier, 80, true) && Line(u.Seal, 80) && Line(u.Position, 80) &&
        (u.IdentifierKind != CargoCasePolicy.Iso6346 || CargoCasePolicy.ContainerNumber(u.Identifier));
    // Lot, method, sampling time and measure are facts of bulk evidence. They are kept as written and compared with nothing.
    private static bool Valid(CargoDocument? x, DateTimeOffset now) => x != null && CargoCasePolicy.Purposes.Contains(x.Purpose) && Line(x.Reference, 240, true) && Line(x.Edition, 80) && Line(x.Issuer, 160) && x.DocumentId != Guid.Empty &&
        (x.IssuedOn == null || x.ValidUntil == null || x.ValidUntil >= x.IssuedOn) && Line(x.Lot, 80) && Line(x.Method, 160) && VoyageAccess.Utc(x.SampledAt) && (x.SampledAt == null || x.SampledAt <= now) &&
        CargoCasePolicy.IsDecimal(x.Measure, true) && Line(x.MeasureUnit, 32) && (x.Measure == null) == (x.MeasureUnit == null) &&
        (CargoCasePolicy.BulkPurposes.Contains(x.Purpose) || x is { Lot: null, Method: null, SampledAt: null, Measure: null });

    private static Task<IResult> Save(Guid vessel, HttpContext h, PoseidonDbContext db) =>
        Command<CargoCaseCommand>(h, db, WriteAction, "CargoCaseSave", vessel, a => Writes(a, vessel), new { }, c => c.Id != Guid.Empty && Valid(c.Content, Now(h)),
            async (actor, command) => {
                var ct = h.RequestAborted; var c = command.Content;
                if (!await VoyageAccess.Ship(db, actor, vessel, ct)) return new(await Fail(h, WriteAction, 404, "resource_not_found"));
                var head = await db.CargoCases.SingleOrDefaultAsync(x => x.Id == command.Id, ct);
                if (head == null && command.ExpectedVersion != null || head != null && (head.VesselId != vessel || head.Version != command.ExpectedVersion)) return new(await Fail(h, WriteAction, 409, "version_conflict"));
                if (head != null && head.State != CargoCasePolicy.Draft) return new(await Fail(h, WriteAction, 409, "invalid_transition"));
                if (await db.CargoCases.AnyAsync(x => x.Id != command.Id && x.VesselId == vessel && x.Code == c.Code, ct)) return new(await Fail(h, WriteAction, 409, "duplicate_code"));
                var before = head == null ? null : (await Contents(db, [head], ct))[head.Id]; var linked = Linked(c); Guid[] kept = before == null ? [] : Linked(before); var earlier = before?.Logistics.VoyageId;
                // A link this account cannot open would be lost by its save, so the save is refused instead.
                if (before != null && HiddenLinks(before, actor, await Visible(db, actor, vessel, [before], ct))) return new(await Fail(h, WriteAction, 409, "linked_resource_unavailable"));
                if (linked.Length > 0 && await Documents(db, actor, vessel).CountAsync(d => linked.Contains(d.Id) && (d.DisposalState == "NONE" || kept.Contains(d.Id)), ct) != linked.Length ||
                    c.Logistics.VoyageId is { } voyage && (!VoyageEndpoints.Reads(actor) || !await db.Voyages.AnyAsync(v => v.VesselId == vessel && v.Id == voyage && (v.State != VoyagePolicy.Cancelled || v.Id == earlier), ct)))
                    return new(await Fail(h, WriteAction, 400, "linked_resource_unavailable"));
                if (head == null) { head = new() { TenantId = actor.TenantId, Id = command.Id, VesselId = vessel }; db.CargoCases.Add(head); }
                else head.Revision = checked(head.Revision + 1);
                head.ContentRevision = head.Revision; head.Code = c.Code; head.Name = c.CargoName; head.Form = c.Form;
                return await Commit(h, db, actor, head, CargoCasePolicy.Save, null, null, c);
            }, maxBytes: MaxContentBytes, maxDepth: 6);

    private static async Task<Applied> Commit(HttpContext h, PoseidonDbContext db, TrustedActor actor, CargoCase head, string action, string? cause = null, string? reason = null, CargoContent? content = null)
    {
        head.SavedAt = Now(h);
        db.CargoCaseRevisions.Add(new() { TenantId = head.TenantId, CaseId = head.Id, Revision = head.Revision, VesselId = head.VesselId, VersionNo = head.VersionNo, State = head.State, Action = action, Cause = cause, Reason = reason,
            ContentJson = content == null ? null : JsonSerializer.Serialize(content, Json), ActorId = actor.Id, SavedAt = head.SavedAt });
        await db.SaveChangesAsync(h.RequestAborted);
        return new(null, head.Id, head.Revision, head.Version);
    }
    private static async Task<(CargoCase? Head, IResult? Error)> Head(HttpContext h, PoseidonDbContext db, TrustedActor actor, Guid vessel, Guid id, uint version)
    {
        var head = !await VoyageAccess.Ship(db, actor, vessel, h.RequestAborted) ? null : await db.CargoCases.SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == id, h.RequestAborted);
        return head == null ? (null, await Fail(h, WriteAction, 404, "resource_not_found")) : head.Version != version ? (null, await Fail(h, WriteAction, 409, "version_conflict")) : (head, null);
    }

    private static Task<IResult> Step(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db, string receipt, Func<TrustedActor?, bool> permitted, string[] actions) =>
        Command<CargoStateCommand>(h, db, WriteAction, receipt, vessel, permitted, new { id }, c => actions.Contains(c.Action) && CyberAccess.Reason(c.Reason, CargoCasePolicy.NeedsReason(c.Action)) &&
                (c.Action == CargoCasePolicy.RequestRetraction ? c.Cause != null && CargoCasePolicy.Causes.Contains(c.Cause) : c.Cause == null),
            async (actor, command) => {
                var ct = h.RequestAborted; var (head, error) = await Head(h, db, actor, vessel, id, command.ExpectedVersion); if (head == null) return new(error);
                if (CargoCasePolicy.Next(head.State, command.Action, head.PriorState) is not { } next) return new(await Fail(h, WriteAction, 409, "invalid_transition"));
                if (CargoCasePolicy.RetractionDecisions.Contains(command.Action) && (await Authored(db, [id], actor.Id, ct)).Count > 0) return new(await Fail(h, WriteAction, 403, "separation_of_duties"));
                if (command.Action == CargoCasePolicy.Close && (await Contents(db, [head], ct))[id].Logistics.VoyageId is { } voyage &&
                    await db.Voyages.AsNoTracking().SingleOrDefaultAsync(v => v.VesselId == vessel && v.Id == voyage, ct) is { } linked && VoyageEndpoints.Phase(linked) == VoyagePolicy.Underway)
                    return new(await Fail(h, WriteAction, 409, "cargo_operation_active"));
                head.Revision = checked(head.Revision + 1); head.PriorState = next == CargoCasePolicy.RetractionRequested ? head.State : null;
                head.RetractionCause = next switch { CargoCasePolicy.RetractionRequested => command.Cause, CargoCasePolicy.Retracted => head.RetractionCause, _ => null };
                if (command.Action == CargoCasePolicy.Submit) head.VersionNo = checked(head.VersionNo + 1);
                head.State = next;
                return await Commit(h, db, actor, head, command.Action, command.Cause, command.Reason);
            });

    private static Task<IResult> ReviewClassification(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) =>
        Command<CargoReviewCommand>(h, db, WriteAction, "CargoClassificationReview", vessel, a => Decides(h, a, CargoClassificationPolicy.VerifyPermission), new { id },
            c => CargoClassificationPolicy.Results.Contains(c.Result) && CyberAccess.Reason(c.Reason, true), async (actor, command) => {
                var ct = h.RequestAborted; var (head, error) = await Head(h, db, actor, vessel, id, command.ExpectedVersion); if (head == null) return new(error);
                if (head.State != CargoCasePolicy.Submitted || await db.CargoReviews.AnyAsync(r => r.CaseId == id && r.ObservationId == null && r.VersionNo == head.VersionNo, ct)) return new(await Fail(h, WriteAction, 409, "invalid_transition"));
                if ((await Authored(db, [id], actor.Id, ct)).Count > 0) return new(await Fail(h, WriteAction, 403, "separation_of_duties"));
                if (!CargoClassificationPolicy.Storable.Contains(command.Result)) return new(await Fail(h, WriteAction, 422, "classification_source_unavailable"));
                return await Reviewed(h, db, actor, head, null, command, CargoCasePolicy.Review);
            });

    private static Task<IResult> ReviewObservation(Guid vessel, Guid id, Guid observation, HttpContext h, PoseidonDbContext db) =>
        Command<CargoReviewCommand>(h, db, WriteAction, "CargoObservationReview", vessel, a => Decides(h, a, CargoObservationPolicy.ReviewPermission), new { id, observation },
            c => CargoObservationPolicy.Reviews.Contains(c.Result) && CyberAccess.Reason(c.Reason, true), async (actor, command) => {
                var ct = h.RequestAborted; var (head, error) = await Head(h, db, actor, vessel, id, command.ExpectedVersion); if (head == null) return new(error);
                var row = await db.CargoObservations.AsNoTracking().SingleOrDefaultAsync(o => o.CaseId == id && o.Id == observation, ct);
                if (row == null) return new(await Fail(h, WriteAction, 404, "resource_not_found"));
                if (head.State != CargoCasePolicy.Submitted || row.VersionNo != head.VersionNo || await db.CargoObservations.AnyAsync(o => o.CaseId == id && o.Supersedes == observation, ct) ||
                    await db.CargoReviews.AnyAsync(r => r.CaseId == id && r.ObservationId == observation, ct)) return new(await Fail(h, WriteAction, 409, "invalid_transition"));
                if ((await Authored(db, [id], actor.Id, ct)).Count > 0 || (await Observed(db, [id], actor.Id, ct)).Count > 0) return new(await Fail(h, WriteAction, 403, "separation_of_duties"));
                if (!CargoObservationPolicy.Storable.Contains(command.Result)) return new(await Fail(h, WriteAction, 422, command.Result == CargoObservationPolicy.NotApplicable ? "applicability_source_unavailable" : "control_rule_unavailable"));
                return await Reviewed(h, db, actor, head, observation, command, CargoCasePolicy.ReviewObservation);
            });

    private static Task<Applied> Reviewed(HttpContext h, PoseidonDbContext db, TrustedActor actor, CargoCase head, Guid? observation, CargoReviewCommand command, string action)
    {
        head.Revision = checked(head.Revision + 1);
        db.CargoReviews.Add(new() { TenantId = head.TenantId, CaseId = head.Id, Revision = head.Revision, VesselId = head.VesselId, VersionNo = head.VersionNo, ObservationId = observation, Result = command.Result, Reason = command.Reason,
            ActorId = actor.Id, SavedAt = Now(h) });
        return Commit(h, db, actor, head, action);
    }

    private static Task<IResult> Observe(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) =>
        Command<CargoObservationCommand>(h, db, WriteAction, "CargoObservationRecord", vessel, a => Observes(h, a, vessel), new { id },
            c => c.Id != Guid.Empty && CargoObservationPolicy.Kinds.Contains(c.Kind) && CargoObservationPolicy.Outcomes(c.Kind).Contains(c.Outcome) && CyberAccess.Reason(c.Description, true) && VoyageAccess.Utc(c.ObservedAt) &&
                c.ObservedAt <= Now(h) && c.Supersedes != Guid.Empty && c.Supersedes != c.Id,
            async (actor, command) => {
                var ct = h.RequestAborted; var (head, error) = await Head(h, db, actor, vessel, id, command.ExpectedVersion); if (head == null) return new(error);
                if (head.State != CargoCasePolicy.Submitted) return new(await Fail(h, WriteAction, 409, "invalid_transition"));
                if (await db.CargoObservations.AnyAsync(o => o.Id == command.Id, ct)) return new(await Fail(h, WriteAction, 409, "version_conflict"));
                // A correction stays in the same check of the same submitted version, and an observation is corrected once.
                if (command.Supersedes is { } earlier && (!await db.CargoObservations.AnyAsync(o => o.CaseId == id && o.Id == earlier && o.VersionNo == head.VersionNo && o.Kind == command.Kind, ct) ||
                    await db.CargoObservations.AnyAsync(o => o.CaseId == id && o.Supersedes == earlier, ct))) return new(await Fail(h, WriteAction, 409, "invalid_transition"));
                head.Revision = checked(head.Revision + 1);
                db.CargoObservations.Add(new() { TenantId = head.TenantId, Id = command.Id, CaseId = id, VesselId = vessel, VersionNo = head.VersionNo, Revision = head.Revision, Kind = command.Kind, Outcome = command.Outcome,
                    Description = command.Description, ObservedAt = command.ObservedAt, Supersedes = command.Supersedes, ActorId = actor.Id, SavedAt = Now(h) });
                return await Commit(h, db, actor, head, CargoCasePolicy.Observe);
            });
}
