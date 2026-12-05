using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;
using static Poseidon.Api.CrewComplianceEndpoints;

namespace Poseidon.Api;

// SCREENS-CREW competency-pool (53.02 paragraph:24-157): tenant competence definitions, independent publication, immutable revisions.
public static class CompetencePoolEndpoints
{
    private const string ReadAction = "CompetencePoolRead", WriteAction = "CompetencePoolCommand";

    public static void MapCompetencePool(this IEndpointRouteBuilder app)
    {
        var pool = app.MapGroup("/api/v1/competency-pool").RequireAuthorization("DirectoryRead");
        pool.MapGet("", (HttpContext h, PoseidonDbContext db) => List(h, db)).WithName("CompetencePoolList").Produces<CompetencePool>();
        pool.MapPost("", (HttpContext h, PoseidonDbContext db) => Save(h, db))
            .WithName("CompetenceDefinitionSave").Accepts<CompetenceDefinitionCommand>("application/json").Produces<CrewCommandOutcome>();
        pool.MapGet("/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => Detail(id, h, db)).WithName("CompetenceDefinitionDetail").Produces<CompetenceDefinitionView>();
        pool.MapPost("/{id:guid}/state", (Guid id, HttpContext h, PoseidonDbContext db) => State(id, h, db))
            .WithName("CompetenceDefinitionState").Accepts<CrewPlanningStateCommand>("application/json").Produces<CrewCommandOutcome>();
    }

    // The pool is tenant configuration: only a tenant-wide actor changes it.
    private static bool Writes(TrustedActor? a, string permission) =>
        CompetenceRead(a) && a!.HasWriteAttribution && a.Permissions.Contains(permission) && (a.TenantWideRead || a.TenantWideManage);
    private static bool Edits(TrustedActor? a) => Writes(a, "competence.catalog.edit");
    private static bool Publishes(TrustedActor? a) => Writes(a, "competence.catalog.publish");

    private static CompetenceDefinitionContent Content(CompetenceDefinitionRevision r) =>
        new(r.Title, r.Family, r.Statement, r.Critical, r.VesselTypeScope, r.EvidenceType, r.SourceReference, r.RegulatoryReference, r.ValidityMonths, r.Scale) { Knowledge = r.Knowledge, EvaluationCriteria = r.EvaluationCriteria };
    private static string[] Missing(CompetenceDefinitionRevision r) =>
        CompetenceDefinitionPolicy.Missing(r.Family, r.Statement, r.Critical, r.VesselTypeScope, r.EvidenceType, r.SourceReference, r.Scale);
    private static CompetenceDefinitionDto Dto(CompetenceDefinition d, CompetenceDefinitionRevision r) =>
        new(d.Id, d.Code, d.State, d.Revision, d.PublishedRevision, d.Version, Content(r), Missing(r), r.Provenance, r.SavedAt);

    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        var ct = h.RequestAborted; var actor = Actor(h);
        if (!CompetenceRead(actor)) return await Fail(h, ReadAction, 403, "permission_denied");
        if (h.Request.Query.Count != 0) return await Fail(h, ReadAction, 400, "invalid_query");
        var rows = await (from d in db.CompetenceDefinitions.AsNoTracking()
                          join r in db.CompetenceDefinitionRevisions.AsNoTracking() on new { d.TenantId, DefinitionId = d.Id, d.Revision } equals new { r.TenantId, r.DefinitionId, r.Revision }
                          orderby d.Code
                          select new { Head = d, Current = r }).Take(501).ToArrayAsync(ct);
        await Audit(h, ReadAction, "Success", null);
        return Results.Ok(new CompetencePool(rows.Take(500).Select(x => Dto(x.Head, x.Current)).ToArray(), rows.Length > 500, Edits(actor), Publishes(actor) && CertificateRenewalEndpoints.Human(h, actor!),
            CompetenceDefinitionPolicy.EvidenceTypes, ["OPERATOR_DECLARED_CATALOG", "PUBLISHED_REVISION_IS_IMMUTABLE", "DEFINITION_IS_NOT_A_COMPETENT_PERSON"]));
    }

    private static async Task<IResult> Detail(Guid id, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        var ct = h.RequestAborted; var actor = Actor(h);
        if (!CompetenceRead(actor)) return await Fail(h, ReadAction, 403, "permission_denied");
        if (h.Request.Query.Count != 0) return await Fail(h, ReadAction, 400, "invalid_query");
        var head = await db.CompetenceDefinitions.AsNoTracking().SingleOrDefaultAsync(d => d.Id == id, ct);
        if (head == null) return await Fail(h, ReadAction, 404, "resource_not_found");
        var history = await db.CompetenceDefinitionRevisions.AsNoTracking().Where(r => r.DefinitionId == id).OrderByDescending(r => r.Revision).Take(50).ToArrayAsync(ct);
        if (history.FirstOrDefault(r => r.Revision == head.Revision) is not { } current) return await Fail(h, ReadAction, 404, "resource_not_found");
        // Only vessels the reader may see; a hidden vessel is neither named nor counted.
        var usage = await actor!.Scope(db.Vessels.AsNoTracking())
            .Select(v => new { v.Id, v.Name, Count = db.CrewCompetenceRequirements.Count(r => r.VesselId == v.Id && r.Status == "ACTIVE" && r.RequirementType == CrewRequirementTypes.Competence && r.Reference == head.Code) })
            .Where(x => x.Count > 0).OrderBy(x => x.Name).ThenBy(x => x.Id).Take(100).ToArrayAsync(ct);
        await Audit(h, ReadAction, "Success", id);
        return Results.Ok(new CompetenceDefinitionView(Dto(head, current),
            history.Select(r => new CompetenceDefinitionRevisionDto(r.Revision, r.State, r.Action, r.Reason, r.ActorId == actor.Id, r.SavedAt, Content(r))).ToArray(),
            usage.Select(x => new CompetenceUsageDto(x.Id, x.Name, x.Count)).ToArray(), await Prepared(db, head, actor.Id, ct), Edits(actor), Publishes(actor) && CertificateRenewalEndpoints.Human(h, actor)));
    }

    private static async Task<bool> Prepared(PoseidonDbContext db, CompetenceDefinition d, Guid actor, CancellationToken ct) =>
        Authored(await db.CompetenceDefinitionRevisions.AsNoTracking().Where(r => r.DefinitionId == d.Id).ToArrayAsync(ct), actor);

    // The content being published is the current revision, whoever wrote its parts and whenever. A person is its author with any of these:
    // - a save, submission or revision since the last publication;
    // - a change of the title or the statement at any time, because a later text builds on the earlier one;
    // - a change of another field to the value that is still in the current revision.
    // A person whose value was replaced, or who only submitted or published an earlier version, wrote nothing of it.
    // The database trigger crew.guard_competence_definition_review applies the same rule.
    internal static bool Authored(IReadOnlyCollection<CompetenceDefinitionRevision> history, Guid actor)
    {
        if (history.MaxBy(r => r.Revision) is not { } current) return false;
        var published = history.Where(r => r.Action == "PUBLISH").Max(r => (long?)r.Revision) ?? 0; var byRevision = history.ToDictionary(r => r.Revision);
        return history.Where(r => r.ActorId == actor).Any(r => {
            if (r.Revision > published && r.Action is "SAVE" or "SUBMIT" or "REVISE") return true;
            if (r.Action != "SAVE") return false;
            var before = byRevision.GetValueOrDefault(r.Revision - 1);
            bool Kept<T>(Func<CompetenceDefinitionRevision, T?> field) {
                var value = field(r); var old = before == null ? default : field(before);
                return !EqualityComparer<T?>.Default.Equals(value, old) && EqualityComparer<T?>.Default.Equals(value, field(current));
            }
            return r.Title != before?.Title || r.Statement != before?.Statement || Kept(x => x.Family) || Kept(x => x.Critical) || Kept(x => x.VesselTypeScope) || Kept(x => x.EvidenceType) ||
                Kept(x => x.SourceReference) || Kept(x => x.RegulatoryReference) || Kept(x => x.ValidityMonths) || Kept(x => x.Scale) ||
                Kept(x => x.Knowledge) || Kept(x => x.EvaluationCriteria);
        });
    }

    private static bool Valid(CompetenceDefinitionContent? c) => c != null && Text(c.Title, 200, true) && c.Title.Trim() == c.Title && c.Title.Length >= 3 && Code(c.Family, 100) &&
        Text(c.Statement, 4000, false) && Code(c.VesselTypeScope, 100) && (c.EvidenceType == null || CompetenceDefinitionPolicy.EvidenceTypes.Contains(c.EvidenceType)) &&
        Code(c.SourceReference, 200) && Code(c.RegulatoryReference, 200) && c.ValidityMonths is null or (>= 1 and <= 240) && Code(c.Scale, 100) &&
        Text(c.Knowledge, 4000, false) && Text(c.EvaluationCriteria, 4000, false);

    private static CompetenceDefinitionRevision Snapshot(CompetenceDefinition d, CompetenceDefinitionContent c, string action, string? reason, Guid actor, DateTimeOffset now) => new() {
        TenantId = d.TenantId, DefinitionId = d.Id, Revision = d.Revision, State = d.State, Action = action, Title = c.Title, Family = c.Family, Statement = c.Statement, Critical = c.Critical,
        VesselTypeScope = c.VesselTypeScope, EvidenceType = c.EvidenceType, SourceReference = c.SourceReference, RegulatoryReference = c.RegulatoryReference, ValidityMonths = c.ValidityMonths,
        Scale = c.Scale, Knowledge = c.Knowledge, EvaluationCriteria = c.EvaluationCriteria, Reason = reason, ActorId = actor, SavedAt = now };

    private static Task<IResult> Save(HttpContext h, PoseidonDbContext db) =>
        Command<CompetenceDefinitionCommand>(h, db, WriteAction, "CompetenceDefinitionSave", null, Edits, new { },
            c => c.Id != Guid.Empty && CompetenceDefinitionPolicy.Code(c.Code) && Valid(c.Content),
            async (actor, command) => {
                var ct = h.RequestAborted;
                var head = await db.CompetenceDefinitions.SingleOrDefaultAsync(d => d.Id == command.Id, ct);
                if (head == null && command.ExpectedVersion != null || head != null && head.Version != command.ExpectedVersion) return new(await Fail(h, WriteAction, 409, "version_conflict"));
                if (head != null && head.Code != command.Code) return new(await Fail(h, WriteAction, 400, "invalid_request"));
                if (head != null && head.State != CompetenceDefinitionPolicy.Draft) return new(await Fail(h, WriteAction, 409, "invalid_transition"));
                if (head == null) {
                    if (await db.CompetenceDefinitions.AnyAsync(d => d.Code == command.Code, ct)) return new(await Fail(h, WriteAction, 409, "code_already_used"));
                    head = new() { TenantId = actor.TenantId, Id = command.Id, Code = command.Code };
                    db.CompetenceDefinitions.Add(head);
                } else head.Revision = checked(head.Revision + 1);
                db.CompetenceDefinitionRevisions.Add(Snapshot(head, command.Content, "SAVE", null, actor.Id, Now(h)));
                await db.SaveChangesAsync(ct);
                return new(null, head.Id, head.Revision, head.Version);
            });

    private static Task<IResult> State(Guid id, HttpContext h, PoseidonDbContext db) =>
        Command<CrewPlanningStateCommand>(h, db, WriteAction, "CompetenceDefinitionState", null, a => Edits(a) || Publishes(a), new { id },
            c => CompetenceDefinitionPolicy.Actions.Contains(c.Action) && ReasonGiven(c.Action, c.Reason),
            async (actor, command) => {
                var ct = h.RequestAborted;
                var decision = command.Action is not ("SUBMIT" or "REVISE");
                if (!(decision ? Publishes(actor) : Edits(actor))) return new(await Fail(h, WriteAction, 403, "permission_denied"));
                // A publication, a return and a retirement are the act of one person.
                if (decision && !CertificateRenewalEndpoints.Human(h, actor)) return new(await Fail(h, WriteAction, 403, "human_actor_required"));
                var head = await db.CompetenceDefinitions.SingleOrDefaultAsync(d => d.Id == id, ct);
                if (head == null) return new(await Fail(h, WriteAction, 404, "resource_not_found"));
                if (head.Version != command.ExpectedVersion) return new(await Fail(h, WriteAction, 409, "version_conflict"));
                if (CompetenceDefinitionPolicy.Next(head.State, command.Action) is not { } next) return new(await Fail(h, WriteAction, 409, "invalid_transition"));
                var current = await db.CompetenceDefinitionRevisions.AsNoTracking().SingleAsync(r => r.DefinitionId == id && r.Revision == head.Revision, ct);
                if (command.Action is "SUBMIT" or "PUBLISH" && Missing(current).Length > 0) return new(await Fail(h, WriteAction, 400, "required_fields_missing"));
                if (CompetenceDefinitionPolicy.Reviewer(command.Action) && await Prepared(db, head, actor.Id, ct)) return new(await Fail(h, WriteAction, 403, "separation_of_duties"));
                if (command.Action == "RETIRE" && await db.CrewCompetenceRequirements.AnyAsync(r => r.Status == "ACTIVE" && r.RequirementType == CrewRequirementTypes.Competence && r.Reference == head.Code, ct))
                    return new(await Fail(h, WriteAction, 409, "resource_in_use"));
                head.Revision = checked(head.Revision + 1); head.State = next;
                if (next == CompetenceDefinitionPolicy.Published) head.PublishedRevision = head.Revision;
                db.CompetenceDefinitionRevisions.Add(Snapshot(head, Content(current), command.Action, command.Reason, actor.Id, Now(h)));
                await db.SaveChangesAsync(ct);
                return new(null, head.Id, head.Revision, head.Version);
            });

    // Every step that withdraws, returns or reopens a record carries a written reason.
    internal static bool ReasonGiven(string action, string? reason) =>
        Text(reason, 1000, action is "RETURN" or "REVISE" or "RETIRE" or "REOPEN" or "WITHDRAW" or "REJECT" or "CANCEL");
}
