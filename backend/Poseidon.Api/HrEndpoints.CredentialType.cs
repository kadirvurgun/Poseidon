using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// STCW-02 (53.01 §9; PO-20261219-02 paragraph 79-99, 144-145): personnel document type catalog under Settings. HR/crewing drafts a
// type; a different person with crew.catalog.govern publishes it (four eyes). Only an Active type can be chosen on a person's document.
public sealed record CredentialTypeDto(Guid Id, string Code, string Name, string Group, string? StcwReference, int? DefaultValidityMonths, bool NoExpiryAllowed,
    bool EndorsementRequired, int[]? NoticeDays, string[] Substitutes, string? Notes, string State, string Provenance, string CreatedBy, DateTimeOffset CreatedAt,
    string? ApprovedBy, DateTimeOffset? ApprovedAt, string? StatusReason, long Revision, uint Version, bool CanEdit, bool CanPublish, bool CanRetire, bool CanCancel);
public sealed record CredentialTypeListDto(CredentialTypeDto[] Items, bool CanCreate, bool CanLoadCandidates, string[] Groups, int[] DefaultNoticeDays, int CandidateCount);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CredentialTypeSaveCommand(uint? ExpectedVersion, string? Code, string? Name, string? Group, string? StcwReference, int? DefaultValidityMonths,
    bool? NoExpiryAllowed, bool? EndorsementRequired, int[]? NoticeDays, string[]? Substitutes, string? Notes)
{
    public CredentialTypePolicy.TypeDraft Draft() => new(Code, Name, Group, StcwReference, DefaultValidityMonths, NoExpiryAllowed, EndorsementRequired, NoticeDays, Substitutes, Notes);
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CredentialTypeCandidatesCommand(bool? Confirm);

public static partial class HrEndpoints
{
    internal const string CredentialTypePublish = "crew.catalog.govern";

    private static void MapCredentialTypes(RouteGroupBuilder g)
    {
        g.MapGet("/credential-types", (HttpContext h, string? state) => ListCredentialTypes(h, state)).WithName("HrListCredentialTypes")
            .WithSummary("Personnel document type catalog (code, group, STCW reference, validity, endorsement, warning tiers, substitutes)")
            .Produces<CredentialTypeListDto>().ProducesProblem(400).Produces(401).ProducesProblem(403).Produces(503);
        Command<CredentialTypeSaveCommand, CredentialTypeDto>(g.MapPost("/credential-types", (Delegate)((HttpContext h) =>
            Run<CredentialTypeSaveCommand>(h, "CredentialTypeSave", CredentialWrite, null, null, CreateCredentialType, CredentialTypeRepresentation))), "HrCreateCredentialType");
        Command<CredentialTypeSaveCommand, CredentialTypeDto>(g.MapPut("/credential-types/{id:guid}", (Guid id, HttpContext h) =>
            Run<CredentialTypeSaveCommand>(h, "CredentialTypeSave", CredentialWrite, id, null, UpdateCredentialType, CredentialTypeRepresentation)), "HrUpdateCredentialType");
        Command<HrStatusCommand, CredentialTypeDto>(g.MapPost("/credential-types/{id:guid}/status", (Guid id, HttpContext h) =>
            Run<HrStatusCommand>(h, "CredentialTypeStatus", CredentialWrite, id, null, CredentialTypeStatus, CredentialTypeRepresentation)), "HrChangeCredentialTypeStatus");
        Command<CredentialTypeCandidatesCommand, CredentialTypeDto>(g.MapPost("/credential-types/candidates", (Delegate)((HttpContext h) =>
            Run<CredentialTypeCandidatesCommand>(h, "CredentialTypeCandidates", CredentialWrite, null, null, LoadCredentialTypeCandidates, CredentialTypeRepresentation))), "HrLoadCredentialTypeCandidates");
    }

    private static async Task<IResult> ListCredentialTypes(HttpContext h, string? state)
    {
        var (actor, denied) = await Reader(h, CredentialRead); if (denied != null) return denied;
        if (state != null && !CredentialTypePolicy.States.Contains(state, StringComparer.Ordinal)) return await Fail(h, ReadAction, 400, "invalid_query");
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        var query = db.CredentialTypes.AsNoTracking();
        if (state != null) query = query.Where(x => x.State == state);
        var rows = await query.OrderBy(x => x.Group).ThenBy(x => x.Code).ThenBy(x => x.Id).Take(500).ToArrayAsync(ct);
        var authors = await TypeAuthors(db, rows.Select(x => x.Id).ToArray(), ct);
        var open = rows.Where(x => x.State is CredentialTypePolicy.Draft or CredentialTypePolicy.Active).Select(x => x.Code).ToHashSet(StringComparer.Ordinal);
        var writes = Writes(actor!, CredentialWrite);
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, "Success");
        return Results.Ok(new CredentialTypeListDto(rows.Select(x => CredentialTypeDto(h, actor!, x, authors[x.Id])).ToArray(), writes,
            writes && CredentialTypePolicy.Candidates.Any(x => !open.Contains(x.Code)), CredentialTypePolicy.Groups, PersonCredentialPolicy.DefaultTiers,
            CredentialTypePolicy.Candidates.Length));
    }

    private static async Task<ILookup<Guid, string>> TypeAuthors(PoseidonDbContext db, Guid[] ids, CancellationToken ct) =>
        (await db.CredentialTypeRevisions.AsNoTracking().Where(r => ids.Contains(r.TypeId) && r.Action != "Publish" && r.Action != "Retire")
            .Select(r => new { r.TypeId, r.ActorId }).ToArrayAsync(ct)).ToLookup(x => x.TypeId, x => x.ActorId);

    private static CredentialTypeDto CredentialTypeDto(HttpContext h, TrustedActor a, CredentialType x, IEnumerable<string> authors)
    {
        var writes = Writes(a, CredentialWrite);
        var author = authors.Append(x.CreatedBy).Contains(a.Id.ToString(), StringComparer.Ordinal);
        var draft = x.State == CredentialTypePolicy.Draft;
        return new(x.Id, x.Code, x.Name, x.Group, x.StcwReference, x.DefaultValidityMonths, x.NoExpiryAllowed, x.EndorsementRequired, CredentialTypePolicy.Split(x.NoticeDays),
            CredentialTypePolicy.SplitCodes(x.Substitutes), x.Notes, x.State, x.Provenance, x.CreatedBy, x.CreatedAt, x.ApprovedBy, x.ApprovedAt, x.StatusReason, x.Revision, x.Version,
            writes && draft, writes && draft && !author && Decides(h, a, CredentialTypePublish),
            writes && x.State == CredentialTypePolicy.Active && Decides(h, a, CredentialTypePublish), writes && draft);
    }

    private static async Task<object?> CredentialTypeRepresentation(Ctx c, Guid id)
    {
        var x = await c.Db.CredentialTypes.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, c.Ct);
        return x == null ? null : CredentialTypeDto(c.Http, c.Actor, x, (await TypeAuthors(c.Db, [id], c.Ct))[id]);
    }

    private static void TypeEvent(Ctx c, CredentialType x, string action) => c.Db.CredentialTypeRevisions.Add(new()
    {
        TenantId = x.TenantId, TypeId = x.Id, Revision = x.Revision, Action = action, State = x.State, ActorId = c.ActorId, RecordedAt = c.Now
    });

    private static void Capture(CredentialType row, CredentialTypePolicy.TypeDraft d)
    {
        row.Name = PersonCredentialPolicy.Clean(d.Name)!;
        row.Group = d.Group!;
        row.StcwReference = PersonCredentialPolicy.Clean(d.StcwReference);
        row.DefaultValidityMonths = d.DefaultValidityMonths;
        row.NoExpiryAllowed = d.NoExpiryAllowed!.Value;
        // Not stated means the endorsement is not required by default; a person's document can still record one.
        row.EndorsementRequired = d.EndorsementRequired ?? false;
        row.NoticeDays = CredentialTypePolicy.Join(CredentialTypePolicy.Notice(d.NoticeDays));
        row.Substitutes = d.Substitutes is { Length: > 0 } s ? CredentialTypePolicy.JoinCodes(s) : null;
        row.Notes = PersonCredentialPolicy.Clean(d.Notes);
    }

    private static async Task<Outcome> CreateCredentialType(Ctx c, Guid? _, Guid? __, CredentialTypeSaveCommand cmd)
    {
        if (cmd.ExpectedVersion != null) return Outcome.Fail(400, "validation_failed", Errors(("expectedVersion", "must_be_null_on_create")));
        var errors = CredentialTypePolicy.Errors(cmd.Draft());
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        var code = CredentialTypePolicy.NormalizeCode(cmd.Code)!;
        if (await c.Db.CredentialTypes.AnyAsync(x => x.Code == code && (x.State == CredentialTypePolicy.Draft || x.State == CredentialTypePolicy.Active), c.Ct))
            return Outcome.Fail(409, "credential_type_code_duplicate");
        var row = new CredentialType { TenantId = c.Actor.TenantId, Id = Guid.NewGuid(), Code = code, Name = "", Group = "", CreatedBy = c.ActorId, CreatedAt = c.Now };
        Capture(row, cmd.Draft());
        c.Db.CredentialTypes.Add(row);
        TypeEvent(c, row, "Create");
        return Outcome.Ok(row.Id);
    }

    private static async Task<Outcome> UpdateCredentialType(Ctx c, Guid? id, Guid? _, CredentialTypeSaveCommand cmd)
    {
        var row = await c.Db.CredentialTypes.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        var errors = CredentialTypePolicy.Errors(cmd.Draft());
        if (CredentialTypePolicy.NormalizeCode(cmd.Code) != row.Code) errors["code"] = ["immutable"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (row.State != CredentialTypePolicy.Draft) return Outcome.Fail(409, "credential_type_not_editable");
        Capture(row, cmd.Draft());
        row.Revision = checked(row.Revision + 1);
        TypeEvent(c, row, "Update");
        return Outcome.Ok(row.Id);
    }

    private static async Task<Outcome> CredentialTypeStatus(Ctx c, Guid? id, Guid? _, HrStatusCommand cmd)
    {
        var row = await c.Db.CredentialTypes.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (cmd.ExpectedVersion is null || cmd.TargetState is null || !CredentialTypePolicy.States.Contains(cmd.TargetState, StringComparer.Ordinal) || cmd.EndAt != null ||
            !HrSourcePolicy.ValidReason(cmd.Reason, true))
            return Outcome.Fail(400, "validation_failed", Errors(("targetState", "closed_state_expected_version_and_reason_required")));
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (!CredentialTypePolicy.CanTransition(row.State, cmd.TargetState)) return Outcome.Fail(409, "invalid_transition");
        string action;
        if (cmd.TargetState is CredentialTypePolicy.Active or CredentialTypePolicy.Retired)
        {
            if (DecisionDenied(c, CredentialTypePublish) is { } denied) return denied;
            if (cmd.TargetState == CredentialTypePolicy.Active)
            {
                var authors = (await TypeAuthors(c.Db, [row.Id], c.Ct))[row.Id].Append(row.CreatedBy);
                if (authors.Contains(c.ActorId, StringComparer.Ordinal)) return Outcome.Fail(409, "separation_of_duties");
                if (await c.Db.CredentialTypes.AnyAsync(x => x.Id != row.Id && x.Code == row.Code && x.State == CredentialTypePolicy.Active, c.Ct))
                    return Outcome.Fail(409, "credential_type_code_duplicate");
                (row.ApprovedBy, row.ApprovedAt) = (c.ActorId, c.Now);
                action = "Publish";
            }
            else action = "Retire";
        }
        else action = "Cancel";
        (row.State, row.StatusReason, row.Revision) = (cmd.TargetState, PersonCredentialPolicy.Clean(cmd.Reason), checked(row.Revision + 1));
        TypeEvent(c, row, action);
        return Outcome.Ok(row.Id);
    }

    // Loads the candidate STCW types the tenant does not hold yet as drafts marked CandidateUnverified; a reviewer checks and publishes each.
    private static async Task<Outcome> LoadCredentialTypeCandidates(Ctx c, Guid? _, Guid? __, CredentialTypeCandidatesCommand cmd)
    {
        if (cmd.Confirm != true) return Outcome.Fail(400, "validation_failed", Errors(("confirm", "required")));
        var held = (await c.Db.CredentialTypes.Where(x => x.State == CredentialTypePolicy.Draft || x.State == CredentialTypePolicy.Active).Select(x => x.Code).ToArrayAsync(c.Ct))
            .ToHashSet(StringComparer.Ordinal);
        Guid? first = null;
        foreach (var k in CredentialTypePolicy.Candidates.Where(x => !held.Contains(x.Code)))
        {
            var row = new CredentialType
            {
                TenantId = c.Actor.TenantId, Id = Guid.NewGuid(), Code = k.Code, Name = k.Name, Group = k.Group, StcwReference = k.Reference,
                DefaultValidityMonths = k.ValidityMonths, NoExpiryAllowed = k.NoExpiry, EndorsementRequired = k.Endorsement,
                Substitutes = k.Substitutes.Length > 0 ? CredentialTypePolicy.JoinCodes(k.Substitutes) : null, Provenance = CredentialTypePolicy.Candidate,
                CreatedBy = c.ActorId, CreatedAt = c.Now
            };
            c.Db.CredentialTypes.Add(row);
            TypeEvent(c, row, "LoadCandidate");
            first ??= row.Id;
        }
        return first is { } id ? Outcome.Ok(id) : Outcome.Fail(409, "credential_type_candidates_loaded");
    }
}
