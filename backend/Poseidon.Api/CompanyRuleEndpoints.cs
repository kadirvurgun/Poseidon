using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CompanyRuleCommand([property: JsonRequired] Guid Id, [property: JsonRequired] string Kind, uint? ExpectedVersion, [property: JsonRequired] CompanyRuleContent Content)
{ public override string ToString() => nameof(CompanyRuleCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CompanyRuleDecisionCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string ContentHash, [property: JsonRequired] string Decision, [property: JsonRequired] string Reason);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CompanyRuleDiscardCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string ContentHash);

public sealed record CompanyRuleDto(Guid Id, string Kind, long Revision, uint Version, string State, CompanyRuleContent Content, string Hash, string[] Missing, Guid? ActorId, DateTimeOffset SavedAt, string Provenance,
    Guid? ApprovedBy, DateTimeOffset? ApprovedAt, string? ApprovalReason, DateTimeOffset? EndedAt, string? EndReason, bool CanEdit, bool CanApprove, bool CanWithdraw);
// The answer service the server is configured for and the models a COPILOT_USE_RULE may choose; DefaultModel is used when the rule chooses none.
public sealed record CopilotCatalogueDto(string? Provider, string[] Models, string? DefaultModel);
public sealed record CompanyRuleListDto(CompanyRuleDto[] Items, ReviewPersonDto[] People, string[] Roles, bool CanDraft, bool CanApprove, CopilotCatalogueDto Copilot);
// What an operational record shows of the rule it works with: always one approved version, with its number.
public sealed record CompanyRuleRefDto(Guid Id, string Kind, long Revision, string State, string Title, string Basis, RuleItem[] Items, string[] AcceptableAreas, int? ValidityMinutes, bool? RequireDeparture, DateTimeOffset ApprovedAt);

// Rules the sources leave to the company (50.01 §14-15, 60.01 paragraph 239 and 281, 63.04 §23). Tenant configuration with the rights of the
// parameter register: config.draft enters, config.approve of another person approves. Operational modules only read the approved version.
public static class CompanyRuleEndpoints
{
    private const string Read = "CompanyRuleRead", Command = "CompanyRuleCommand";
    private const int Limit = 200;
    private static bool CanDraft(HttpContext h, TrustedActor? a) => ParameterEndpoints.CanWrite(a, CompanyRulePolicy.DraftPermission) && CertificateRenewalEndpoints.Human(h, a!);
    private static bool CanApprove(HttpContext h, TrustedActor? a) => ParameterEndpoints.CanWrite(a, CompanyRulePolicy.ApprovePermission) && CertificateRenewalEndpoints.Human(h, a!);

    public static void MapCompanyRules(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/company-rules").RequireAuthorization("DirectoryRead");
        g.MapGet("", (HttpContext h, PoseidonDbContext db) => List(h, db)).WithName("CompanyRuleList").Produces<CompanyRuleListDto>();
        g.MapPost("", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<CompanyRuleCommand>(h, db, "CompanyRuleSave", Command, false, null, null, (a, _) => CanDraft(h, a), c => c.Id, c => Save(c, h), Fresh(h)))
            .WithName("CompanyRuleSave").Accepts<CompanyRuleCommand>("application/json").Produces<CompanyRuleDto>();
        g.MapPost("/{id:guid}/decision", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<CompanyRuleDecisionCommand>(h, db, "CompanyRuleDecide", Command, false, id, null, (a, _) => CanApprove(h, a), _ => id, c => Decide(c, h), Fresh(h)))
            .WithName("CompanyRuleDecide").Accepts<CompanyRuleDecisionCommand>("application/json").Produces<CompanyRuleDto>().Produces<RiskFailure>(422);
        // UXF-04: "Sil" of a draft in the rules grid. The draft ends as WITHDRAWN (DRAFT_DISCARDED); the row and its writers stay.
        g.MapPost("/{id:guid}/discard", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<CompanyRuleDiscardCommand>(h, db, "CompanyRuleDiscard", Command, false, id, null, (a, _) => CanDraft(h, a), _ => id, c => Discard(c, h), Fresh(h)))
            .WithName("CompanyRuleDiscard").Accepts<CompanyRuleDiscardCommand>("application/json").Produces<CompanyRuleDto>();
    }

    internal static async Task<RiskOutcome> Discard(RiskContext<CompanyRuleDiscardCommand> c, HttpContext h)
    {
        var cmd = c.Command; var row = await c.Db.CompanyRules.SingleOrDefaultAsync(r => r.Id == c.RouteId, c.Ct); if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (row.Version != cmd.ExpectedVersion || row.Hash != cmd.ContentHash) return RiskOutcome.Fail(409, "version_conflict");
        if (CompanyRulePolicy.Discard(row.State, c.Actor.Id, row.ActorId, CanApprove(h, c.Actor)) is { } failure) return RiskOutcome.Fail(failure == "invalid_state" ? 409 : 403, failure);
        row.State = CompanyRulePolicy.Withdrawn; row.EndedBy = c.Actor.Id; row.EndedAt = c.Now; row.EndReason = CompanyRulePolicy.DiscardedReason;
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }

    internal static CompanyRuleContent Content(CompanyRule r) => JsonSerializer.Deserialize<CompanyRuleContent>(r.ContentJson, RiskCommands.Json) ?? throw new InvalidDataException("company_rule_unavailable");
    internal static Task<CompanyRule?> Current(PoseidonDbContext db, string kind, CancellationToken ct) =>
        CompanyRulePolicy.SecondPersonOnly(kind) ? db.CompanyRules.AsNoTracking().SingleOrDefaultAsync(r => r.Kind == kind && r.State == CompanyRulePolicy.Approved && !r.SelfApproved, ct) :
        db.CompanyRules.AsNoTracking().SingleOrDefaultAsync(r => r.Kind == kind && r.State == CompanyRulePolicy.Approved, ct);
    internal static Task<CompanyRule?> Pinned(PoseidonDbContext db, Guid? id, CancellationToken ct) => id == null ? Task.FromResult<CompanyRule?>(null) : db.CompanyRules.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, ct);
    // Only a revision that was approved once reaches an operational record.
    internal static CompanyRuleRefDto? Ref(CompanyRule? r)
    {
        if (r?.ApprovedAt is not { } at) return null;
        var c = Content(r); return new(r.Id, r.Kind, r.Revision, r.State, c.Title!, c.Basis!, c.Items, c.AcceptableAreas, c.ValidityMinutes, c.RequireDeparture, at);
    }

    private static async Task<RiskOutcome> Save(RiskContext<CompanyRuleCommand> c, HttpContext h)
    {
        var cmd = c.Command; if (cmd.Id == Guid.Empty || !CompanyRulePolicy.ValidDraft(cmd.Kind, cmd.Content)) return RiskOutcome.Fail(400, "invalid_request");
        var members = ManagementReviewEndpoints.People(h, c.Actor.TenantId).Select(p => p.Id).ToHashSet();
        if (cmd.Content.Mandates.Any(m => m.PersonId is { } p && !members.Contains(p))) return RiskOutcome.Fail(422, "person_unavailable");
        if (!ModelAvailable(h, cmd.Content)) return RiskOutcome.Fail(409, "copilot_model_unavailable");
        var row = await c.Db.CompanyRules.SingleOrDefaultAsync(r => r.Id == cmd.Id, c.Ct);
        if (row == null ? cmd.ExpectedVersion != null : row.Kind != cmd.Kind || row.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (row != null && row.State != CompanyRulePolicy.Draft) return RiskOutcome.Fail(409, "invalid_state");
        if (row == null)
        {
            // A second open draft of the same kind would hide the first one.
            if (await c.Db.CompanyRules.AnyAsync(r => r.Kind == cmd.Kind && r.State == CompanyRulePolicy.Draft, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
            row = new() { TenantId = c.Actor.TenantId, Id = cmd.Id, Kind = cmd.Kind, Revision = (await c.Db.CompanyRules.Where(r => r.Kind == cmd.Kind).MaxAsync(r => (long?)r.Revision, c.Ct) ?? 0) + 1 };
            // Whoever wrote an earlier or a withdrawn version of this rule does not approve a later one that may repeat the same text.
            var earlier = await c.Db.CompanyRules.AsNoTracking().Where(r => r.Kind == cmd.Kind).Select(r => r.AuthorsJson).ToArrayAsync(c.Ct);
            row.AuthorsJson = JsonSerializer.Serialize(earlier.SelectMany(RiskCommands.AuthorIds).Distinct().Order().ToArray(), RiskCommands.Json);
            c.Db.CompanyRules.Add(row);
        }
        row.ContentJson = JsonSerializer.Serialize(cmd.Content, RiskCommands.Json); row.AuthorsJson = RiskCommands.WithAuthor(row.AuthorsJson, c.Actor.Id);
        row.Hash = RegisterStorage.Hash(JsonSerializer.Serialize(new { row.Id, row.Kind, row.Revision, content = row.ContentJson }, RiskCommands.Json));
        row.ActorId = c.Actor.Id; row.SavedAt = c.Now; row.Provenance = "UserDeclaredUnverified";
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }

    private static async Task<RiskOutcome> Decide(RiskContext<CompanyRuleDecisionCommand> c, HttpContext h)
    {
        var cmd = c.Command; var row = await c.Db.CompanyRules.SingleOrDefaultAsync(r => r.Id == c.RouteId, c.Ct); if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (row.Version != cmd.ExpectedVersion || row.Hash != cmd.ContentHash) return RiskOutcome.Fail(409, "version_conflict");
        var missing = CompanyRulePolicy.Missing(row.Kind, Content(row));
        // SYSADMIN-02: the tenant may let its system administrator approve its own rule (SystemAdministratorSelfApproval).
        var authors = RiskCommands.AuthorIds(row.AuthorsJson);
        var self = cmd.Decision == "APPROVE" && !CompanyRulePolicy.SecondPersonOnly(row.Kind) && authors.Contains(c.Actor.Id) && await SystemAdministration.SelfApprovalAsync(h, c.Db, c.Actor, c.Ct);
        // A second account of an author is no second person.
        if (CompanyRulePolicy.Decide(row.State, cmd.Decision, cmd.Reason, c.Actor.Id, await PersonAccounts.Own(c.Db, c.Actor.Id, authors, c.Ct), missing, self) is { } failure)
            return RiskOutcome.Fail(failure switch { "invalid_request" => 400, "separation_of_duties" => 403, "rule_incomplete" => 422, _ => 409 }, failure, failure == "rule_incomplete" ? missing : null);
        // NP-01/02 QA5: a rule that RELEASE or GO reads (second person only) compares persons both ways: approver and every author linked to persons (PersonAccounts.Distinct).
        if (cmd.Decision == "APPROVE" && CompanyRulePolicy.SecondPersonOnly(row.Kind) && await PersonAccounts.Distinct(c.Db, c.Actor.Id, [.. authors.Select(x => (Guid?)x)], c.Ct) is { } distinct)
            return RiskOutcome.Fail(PersonAccounts.Status(distinct), distinct == PersonAccounts.SamePerson ? "separation_of_duties" : distinct);
        if (cmd.Decision == "WITHDRAW") End(row, CompanyRulePolicy.Withdrawn);
        else
        {
            // The catalogue of the server can have changed since the draft was saved.
            if (!ModelAvailable(h, Content(row))) return RiskOutcome.Fail(409, "copilot_model_unavailable");
            // The earlier version ends first, so that a kind never has two approved versions.
            if (await c.Db.CompanyRules.SingleOrDefaultAsync(r => r.Kind == row.Kind && r.State == CompanyRulePolicy.Approved, c.Ct) is { } before) { End(before, CompanyRulePolicy.Superseded); await c.Db.SaveChangesAsync(c.Ct); }
            row.State = CompanyRulePolicy.Approved; row.ApprovedBy = c.Actor.Id; row.ApprovedAt = c.Now; row.ApprovalReason = cmd.Reason; row.SelfApproved = self;
            if (self) SystemAdministration.MarkSelfApproved(h);
        }
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
        void End(CompanyRule r, string state) { r.State = state; r.EndedBy = c.Actor.Id; r.EndedAt = c.Now; r.EndReason = cmd.Reason; }
    }

    // A model chosen by the rule must be one of the configured service; otherwise the answers would silently use another one.
    private static bool ModelAvailable(HttpContext h, CompanyRuleContent content) => content.Model == null || h.RequestServices.GetRequiredService<CopilotSettings>().Catalogue.Contains(content.Model);
    private static CopilotCatalogueDto Catalogue(HttpContext h)
    { var s = h.RequestServices.GetRequiredService<CopilotSettings>(); return new(s.Provider, s.Catalogue, s.Provider == CopilotPolicy.Anthropic ? s.Model : null); }

    // self: SystemAdministration.SelfApprovalAsync for this request (SYSADMIN-02).
    private static CompanyRuleDto Dto(HttpContext h, TrustedActor a, CompanyRule r, bool self)
    {
        var c = Content(r); var missing = r.State == CompanyRulePolicy.Draft ? CompanyRulePolicy.Missing(r.Kind, c) : []; var reason = new string('x', 10); var approve = CanApprove(h, a); var authors = RiskCommands.AuthorIds(r.AuthorsJson);
        // U-19: a FICTIONAL example written by the synthetic fixture has no writer; it is sent as null, never as the empty GUID.
        return new(r.Id, r.Kind, r.Revision, r.Version, r.State, c, r.Hash, missing, r.ActorId == Guid.Empty ? null : r.ActorId, r.SavedAt, r.Provenance, r.ApprovedBy, r.ApprovedAt, r.ApprovalReason, r.EndedAt, r.EndReason,
            r.State == CompanyRulePolicy.Draft && CanDraft(h, a), approve && CompanyRulePolicy.Decide(r.State, "APPROVE", reason, a.Id, authors, missing, self && !CompanyRulePolicy.SecondPersonOnly(r.Kind)) == null,
            approve && CompanyRulePolicy.Decide(r.State, "WITHDRAW", reason, a.Id, authors, missing) == null);
    }
    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> Fresh(HttpContext h) => async (db, a, _, id, ct) =>
        await db.CompanyRules.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, ct) is { } row ? Dto(h, a, row, await SystemAdministration.SelfApprovalAsync(h, db, a, ct)) : null;

    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (!RiskCommands.Query(h, false, out _)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h);
        if (!ParameterEndpoints.Can(a, CompanyRulePolicy.ReadPermission) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        var rows = await db.CompanyRules.AsNoTracking().OrderByDescending(r => r.State == CompanyRulePolicy.Approved || r.State == CompanyRulePolicy.Draft).ThenBy(r => r.Kind).ThenByDescending(r => r.Revision).Take(Limit).ToArrayAsync(h.RequestAborted);
        var self = await SystemAdministration.SelfApprovalAsync(h, db, a, h.RequestAborted);
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(new CompanyRuleListDto([.. rows.Select(r => Dto(h, a, r, self))], ManagementReviewEndpoints.People(h, a.TenantId), MembershipRoleBundles.Codes, CanDraft(h, a), CanApprove(h, a), Catalogue(h)), RiskCommands.Json);
    }
}
