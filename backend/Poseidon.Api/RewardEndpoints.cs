using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RewardDefinitionCreateCommand([property: JsonRequired] string Code, RewardRubricContent? Rubric, RewardCatalogContent? Catalog);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RewardDefinitionDraftCommand([property: JsonRequired] uint ExpectedVersion, RewardRubricContent? Rubric, RewardCatalogContent? Catalog);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RewardDefinitionCommand([property: JsonRequired] uint ExpectedVersion, string? Reason) { public override string ToString() => nameof(RewardDefinitionCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RewardSettingsCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Mode, string? PrivacyMode, Guid? RubricRevisionId, Guid? BudgetRef,
    decimal? BudgetAmount, string? Currency, decimal? MaxPointsPerDecision, int? AppealDays);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RewardReviewOpenCommand([property: JsonRequired] Guid NominationId);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RewardReviewCommand([property: JsonRequired] uint ExpectedVersion, Guid? ReviewerAccountId, string? Decision, RewardScore[]? CriterionScores, string? ConflictDeclaration, string? Reason)
{ public override string ToString() => nameof(RewardReviewCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RewardLedgerReverseCommand([property: JsonRequired] decimal Points, [property: JsonRequired] string Reason) { public override string ToString() => nameof(RewardLedgerReverseCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RewardAwardCreateCommand([property: JsonRequired] Guid ReviewId, [property: JsonRequired] Guid CatalogItemRevisionId, [property: JsonRequired] int Quantity);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RewardAwardCommand([property: JsonRequired] uint ExpectedVersion, string? Reason, string? ProofRef, DateTimeOffset? ReceivedAt) { public override string ToString() => nameof(RewardAwardCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RewardAppealCreateCommand([property: JsonRequired] Guid ReviewId, [property: JsonRequired] string Reason, string? LateReason) { public override string ToString() => nameof(RewardAppealCreateCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RewardAppealCommand([property: JsonRequired] uint ExpectedVersion, Guid? ReviewerAccountId, string? Outcome, string? Reason) { public override string ToString() => nameof(RewardAppealCommand); }

public sealed record RewardResultDto(Guid Id, string Kind, string State, uint Version);
public sealed record RewardEventDto(long Revision, string Action, string State, string? Reason, Guid ActorId, DateTimeOffset At);
public sealed record RewardCapabilitiesDto(bool Nominate, bool Manage, bool Publish, bool ReviewAssign, bool ReviewDecide, bool EvidenceVerify, bool AwardReserve, bool AwardApprove,
    bool FulfillmentRecord, bool AppealAssign, bool AppealDecide);
public sealed record RewardStockDto(int Quantity, int Reserved, int Committed, int Available);
// Problems: what blocks submission (field paths), never a reason to refuse saving a draft (POL-DEFAULT-01).
public sealed record RewardDefinitionDto(Guid Id, Guid RootId, string Kind, string Code, long RevisionNo, string State, RewardRubricContent? Rubric, RewardCatalogContent? Catalog, RewardStockDto? Stock,
    string[] Problems, Guid CreatedBy, DateTimeOffset SavedAt, uint Version, string[] AllowedActions, RewardEventDto[] History);
public sealed record RewardSettingsDto(string Mode, string PrivacyMode, Guid? RubricRevisionId, string? RubricCode, Guid? BudgetRef, decimal? BudgetAmount, string? Currency,
    decimal MaxPointsPerDecision, int AppealDays, uint Version);
public sealed record RewardBudgetDto(string Currency, decimal Amount, decimal Reserved, decimal Committed, decimal Available);
public sealed record RewardProgramDto(Guid Id, string Code, string? Name, string State, DateOnly? PeriodStart, DateOnly? PeriodEnd, string Mode, string PrivacyMode, RewardSettingsDto? Settings,
    RewardBudgetDto? Budget, string[] Missing, string[] AllowedActions);
public sealed record RewardReviewDto(Guid Id, string State, string AssignmentState, Guid? ReviewerId, string EvidenceState, string DuplicateState, string? Decision, RewardScore[] Scores,
    decimal? ComputedPoints, decimal MaxPoints, RewardCriterion[] Criteria, string? Reason, Guid? DecidedBy, DateTimeOffset? DecidedAt, uint Version, string[] AllowedActions, RewardEventDto[] History);
// AiAssist is always DISABLED_RELEASE_PENDING (57.01 §21): no suggestion exists, and a suggestion would never be a decision or a default.
public sealed record RewardNominationDto(Guid Id, Guid ProgramId, string ProgramCode, string Mode, string? Title, string? ContributionType, string? ImpactCategory, DateOnly? OccurredOn,
    string? EvidenceReference, Guid NomineeId, Guid NominatorId, string State, string AiAssist, RewardReviewDto? Review, string[] AllowedActions);
public sealed record RewardLedgerEntryDto(Guid Id, Guid ProgramId, Guid ReviewId, Guid RecipientId, string EntryType, decimal SignedPoints, Guid? OriginalEntryId, decimal? Reversible,
    DateTimeOffset RecordedAt, string[] AllowedActions);
public sealed record RewardAwardDto(Guid Id, Guid ReviewId, Guid ProgramId, Guid RecipientId, Guid CatalogRevisionId, string CatalogCode, string Kind, int Quantity, decimal UnitValue, decimal TotalValue,
    string Currency, string State, string DeliveryState, string? ProofRef, DateTimeOffset? ReceivedAt, string FinancialRefund, uint Version, string[] AllowedActions, RewardEventDto[] History);
public sealed record RewardAppealDto(Guid Id, Guid ReviewId, Guid NominationId, Guid FiledBy, string Reason, bool Late, string? LateReason, DateTimeOffset FiledAt, Guid? ReviewerId, string State,
    string? Outcome, string? DecisionReason, DateTimeOffset? DecidedAt, uint Version, string[] AllowedActions);
// No ranking, no per-person totals of other people and no count that could point to a person: only the reader's own balance is projected.
public sealed record RewardWorkspaceDto(string SchemaVersion, DateTimeOffset AsOf, RewardCapabilitiesDto Capabilities, RewardProgramDto[] Programs, RewardDefinitionDto[] Rubrics,
    RewardDefinitionDto[] Catalog, RewardNominationDto[] Nominations, RewardLedgerEntryDto[] Ledger, decimal? OwnBalance, RewardAwardDto[] Awards, RewardAppealDto[] Appeals,
    ReviewPersonDto[] People, string[] Disabled, string UsePolicy, bool Truncated);

// REWARD-INCENTIVE-20261207 (PO UAT reward-and-incentive; 57.01 Rev3 §3, §7, §8, §14-§19). Programs and nominations are the 13.05
// recognition records (RecognitionEndpoints); this adds rubrics, catalog, reward settings, rubric reviews, the points ledger, awards and
// appeals. Every write goes through RiskCommands.Run (CSRF, UUID Idempotency-Key, closed JSON, SERIALIZABLE, receipt, audited SaveChanges,
// fresh-rights fence). Separation of duties compares people, not accounts: a second account of the same person is the same person.
public static class RewardEndpoints
{
    private const string Read = "RewardRead", Command = "RewardCommand", Contract = "reward-incentive.v1", AiDisabled = "DISABLED_RELEASE_PENDING";
    private const int Max = 200;
    private static readonly string[] Disabled = ["AI_ASSIST", "EXTERNAL_DISPATCH", "MONETARY_FULFILLMENT", "TEAM_NOMINATION", "ADJUST", "INTERNAL_ANNOUNCEMENT", "REPORT_EXPORT"];
    private static bool Has(TrustedActor? a, string permission) => a?.CanRead == true && a.Permissions.Contains(permission);
    private static bool Staff(TrustedActor? a, string permission) => Has(a, permission) && RecognitionEndpoints.Wide(a!);
    internal static bool CanRead(TrustedActor? a) => RecognitionEndpoints.CanRead(a) || RewardPolicy.AddedPermissions.Any(p => Staff(a, p));
    private static bool Human(HttpContext h, TrustedActor a) => a.HasWriteAttribution && CertificateRenewalEndpoints.Human(h, a);
    private static readonly string[] HumanOnly = [RewardPolicy.Publish, RewardPolicy.Decide, RewardPolicy.EvidenceVerify, RewardPolicy.AwardApprove, RewardPolicy.AppealDecide];

    public static void MapReward(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization("DirectoryRead");
        g.MapGet("/reward-incentive", (HttpContext h, PoseidonDbContext db) => Workspace(h, db)).WithName("RewardWorkspaceRead").Produces<RewardWorkspaceDto>();
        foreach (var (path, kind, name) in new[] { ("reward-rubrics", RewardPolicy.Rubric, "Rubric"), ("reward-catalog-items", RewardPolicy.Catalog, "Catalog") })
        {
            Write<RewardDefinitionCreateCommand>(g.MapPost("/" + path, (HttpContext h, PoseidonDbContext db) => Act<RewardDefinitionCreateCommand>(h, db, $"Reward{name}Create", null, RewardPolicy.Manage, (c, id) => CreateDefinition(c, id, kind))), $"Reward{name}Create");
            Write<RewardDefinitionDraftCommand>(g.MapPut($"/{path}/{{id:guid}}/draft", (Guid id, HttpContext h, PoseidonDbContext db) => Act<RewardDefinitionDraftCommand>(h, db, $"Reward{name}DraftSave", id, RewardPolicy.Manage, (c, _) => SaveDefinition(c, kind))), $"Reward{name}DraftSave");
            Write<RewardDefinitionCommand>(g.MapPost($"/{path}/{{id:guid}}/commands/{{command}}", (Guid id, string command, HttpContext h, PoseidonDbContext db) => Act<RewardDefinitionCommand>(h, db, $"Reward{name}Command", id,
                !RewardPolicy.DefinitionActions.Contains(command) ? null : command == "approve" ? RewardPolicy.Publish : RewardPolicy.Manage, (c, _) => StepDefinition(c, kind, command))), $"Reward{name}Command");
        }
        Write<RewardSettingsCommand>(g.MapPut("/reward-programs/{id:guid}/settings", (Guid id, HttpContext h, PoseidonDbContext db) => Act<RewardSettingsCommand>(h, db, "RewardProgramSettingsSave", id, RewardPolicy.Manage, (c, _) => SaveSettings(c))), "RewardProgramSettingsSave");
        Write<RewardReviewOpenCommand>(g.MapPost("/reward-reviews", (HttpContext h, PoseidonDbContext db) => Act<RewardReviewOpenCommand>(h, db, "RewardReviewOpen", null, RewardPolicy.ReviewAssign, OpenReview)), "RewardReviewOpen");
        Write<RewardReviewCommand>(g.MapPost("/reward-reviews/{id:guid}/commands/{command}", (Guid id, string command, HttpContext h, PoseidonDbContext db) => Act<RewardReviewCommand>(h, db, "RewardReviewCommand", id,
            command switch { "assign" or "block" => RewardPolicy.ReviewAssign, "verifyEvidence" or "resolveDuplicate" => RewardPolicy.EvidenceVerify, "decide" => RewardPolicy.Decide, _ => null },
            (c, _) => StepReview(c, h, command))), "RewardReviewCommand");
        Write<RewardLedgerReverseCommand>(g.MapPost("/points-ledger/{id:guid}/commands/reverse", (Guid id, HttpContext h, PoseidonDbContext db) => Act<RewardLedgerReverseCommand>(h, db, "RewardLedgerReverse", id, RewardPolicy.Decide, (c, _) => ReverseEntry(c))), "RewardLedgerReverse");
        Write<RewardAwardCreateCommand>(g.MapPost("/reward-awards", (HttpContext h, PoseidonDbContext db) => Act<RewardAwardCreateCommand>(h, db, "RewardAwardCreate", null, RewardPolicy.AwardReserve, CreateAward)), "RewardAwardCreate");
        Write<RewardAwardCommand>(g.MapPost("/reward-awards/{id:guid}/commands/{command}", (Guid id, string command, HttpContext h, PoseidonDbContext db) => Act<RewardAwardCommand>(h, db, "RewardAwardCommand", id,
            RewardPolicy.AwardPermission(command), (c, _) => StepAward(c, command))), "RewardAwardCommand");
        Write<RewardAppealCreateCommand>(g.MapPost("/reward-appeals", (HttpContext h, PoseidonDbContext db) => Act<RewardAppealCreateCommand>(h, db, "RewardAppealCreate", null, RewardPolicy.Nominate, CreateAppeal, wide: false)), "RewardAppealCreate");
        Write<RewardAppealCommand>(g.MapPost("/reward-appeals/{id:guid}/commands/{command}", (Guid id, string command, HttpContext h, PoseidonDbContext db) => Act<RewardAppealCommand>(h, db, "RewardAppealCommand", id,
            command switch { "assign" => RewardPolicy.AppealAssign, "resolve" => RewardPolicy.AppealDecide, "withdraw" => RewardPolicy.Nominate, _ => null }, (c, _) => StepAppeal(c, h, command), wide: command != "withdraw")), "RewardAppealCommand");
    }

    private static void Write<T>(RouteHandlerBuilder route, string name) where T : notnull => route.WithName(name).Accepts<T>("application/json").Produces<RewardResultDto>().Produces<RiskFailure>(422);

    // The permission is chosen from the route action; an unknown action is a missing resource. Decisions are the act of one human person.
    private static async Task<IResult> Act<T>(HttpContext h, PoseidonDbContext db, string name, Guid? id, string? permission, Func<RiskContext<T>, Guid, Task<RiskOutcome>> apply, bool wide = true) where T : class
    {
        if (permission == null) return await RiskCommands.Fail(h, Command, 404, "resource_not_found", id);
        var target = id ?? Guid.NewGuid(); var human = HumanOnly.Contains(permission);
        return await RiskCommands.Run<T>(h, db, name, Command, false, id, null, (a, _) => Has(a, permission) && (!wide || RecognitionEndpoints.Wide(a)) && (!human || Human(h, a)), _ => target,
            c => apply(c, target), (d, _, _, key, ct) => Result(d, key, ct));
    }

    private static async Task<object?> Result(PoseidonDbContext db, Guid id, CancellationToken ct) =>
        await db.RewardDefinitions.AsNoTracking().Where(x => x.Id == id).Select(x => new RewardResultDto(x.Id, x.Kind, x.State, x.Version)).SingleOrDefaultAsync(ct)
        ?? await db.RewardProgramSettings.AsNoTracking().Where(x => x.ProgramId == id).Select(x => new RewardResultDto(x.ProgramId, "SETTINGS", x.Mode, x.Version)).SingleOrDefaultAsync(ct)
        ?? await db.RewardReviews.AsNoTracking().Where(x => x.Id == id).Select(x => new RewardResultDto(x.Id, "REVIEW", x.State, x.Version)).SingleOrDefaultAsync(ct)
        ?? await db.RewardLedgerEntries.AsNoTracking().Where(x => x.Id == id).Select(x => new RewardResultDto(x.Id, "LEDGER", x.EntryType, 0u)).SingleOrDefaultAsync(ct)
        ?? await db.RewardAwards.AsNoTracking().Where(x => x.Id == id).Select(x => new RewardResultDto(x.Id, "AWARD", x.State, x.Version)).SingleOrDefaultAsync(ct)
        ?? (object?)await db.RewardAppeals.AsNoTracking().Where(x => x.Id == id).Select(x => new RewardResultDto(x.Id, "APPEAL", x.State, x.Version)).SingleOrDefaultAsync(ct);

    private static string Json<T>(T value) => JsonSerializer.Serialize(value, RiskCommands.Json);
    private static T Content<T>(string json) => JsonSerializer.Deserialize<T>(json, RiskCommands.Json) ?? throw new InvalidDataException("reward_content_unavailable");
    private static RiskOutcome Fail(RewardStep s) => RiskOutcome.Fail(s.Status, s.Failure!);
    private static RiskOutcome Invalid(Dictionary<string, string[]> errors, int status = 400) => RiskOutcome.Invalid(errors, status);
    private static void History<T>(RiskContext<T> c, Guid subject, long revision, string kind, string action, string state, string? reason) =>
        c.Db.RewardEvents.Add(new() { TenantId = c.Actor.TenantId, SubjectId = subject, Revision = revision, SubjectKind = kind, Action = action, State = state, Reason = reason, ActorId = c.Actor.Id, RecordedAt = c.Now });

    // Every person an account was ever confirmed for, plus the account itself (52.02 person-account links).
    internal static async Task<Dictionary<Guid, Guid[]>> Keys(PoseidonDbContext db, IEnumerable<Guid> accounts, CancellationToken ct)
    {
        var ids = accounts.Distinct().ToArray();
        var links = (await db.HrPersonAccounts.AsNoTracking().Where(x => ids.Contains(x.AccountId) && x.ApprovedBy != null).Select(x => new { x.AccountId, x.PersonId }).ToArrayAsync(ct)).ToLookup(x => x.AccountId, x => x.PersonId);
        return ids.ToDictionary(id => id, id => links[id].Prepend(id).Distinct().ToArray());
    }
    private static async Task<bool> SameAsAny(PoseidonDbContext db, Guid actor, IEnumerable<Guid?> others, CancellationToken ct)
    {
        var list = others.OfType<Guid>().ToArray(); var keys = await Keys(db, list.Append(actor), ct);
        return list.Any(o => RewardPolicy.SamePerson(keys[actor], keys[o]));
    }

    // ---- Integration with the recognition program and nomination (RecognitionEndpoints) --------------------------------------------
    internal static async Task<bool> RewardMode(PoseidonDbContext db, Guid program, CancellationToken ct) =>
        await db.RewardProgramSettings.AsNoTracking().AnyAsync(s => s.ProgramId == program && s.Mode != RewardPolicy.RecognitionOnly, ct);
    // A POINTS or CONTROLLED_AWARD program takes its criteria from one published rubric: free-text criteria are not used and must be empty.
    internal static async Task<string[]> ProgramMissing(PoseidonDbContext db, RecognitionRecord program, string[] missing, CancellationToken ct)
    {
        var s = await db.RewardProgramSettings.AsNoTracking().SingleOrDefaultAsync(x => x.ProgramId == program.Id, ct);
        if (s == null || s.Mode == RewardPolicy.RecognitionOnly) return missing;
        var criteria = RecognitionEndpoints.Content<RecognitionProgramContent>(program.ContentJson).Criteria;
        var rubric = await db.RewardDefinitions.AsNoTracking().AnyAsync(d => d.Id == s.RubricRevisionId && d.Kind == RewardPolicy.Rubric && d.State == RewardPolicy.Published, ct);
        return [.. missing.Where(m => m != "criteria"), .. criteria.Length > 0 ? new[] { "rw_criteria_from_rubric" } : [], .. rubric ? Array.Empty<string>() : ["rubric"]];
    }

    // ---- Rubrics and catalog items -------------------------------------------------------------------------------------------------
    private static Dictionary<string, string[]> Problems(string kind, RewardRubricContent? rubric, RewardCatalogContent? catalog) =>
        kind == RewardPolicy.Rubric ? RewardPolicy.ValidateRubric(rubric) : RewardPolicy.ValidateCatalog(catalog);
    private static string? Material(string kind, RewardRubricContent? rubric, RewardCatalogContent? catalog) =>
        kind == RewardPolicy.Rubric ? (rubric is { Criteria: not null } && catalog == null && rubric.Criteria.Length <= RewardPolicy.MaxCriteria && (rubric.Name?.Length ?? 0) <= 200 ? Json(rubric) : null)
            : catalog != null && rubric == null && (catalog.Name?.Length ?? 0) <= 200 ? Json(catalog) : null;

    private static async Task<RiskOutcome> CreateDefinition(RiskContext<RewardDefinitionCreateCommand> c, Guid id, string kind)
    {
        var cmd = c.Command; var json = Material(kind, cmd.Rubric, cmd.Catalog);
        if (json == null || !RewardPolicy.Code(cmd.Code)) return RiskOutcome.Fail(400, "invalid_request");
        if (await c.Db.RewardDefinitions.AnyAsync(d => d.Kind == kind && d.Code == cmd.Code, c.Ct)) return RiskOutcome.Fail(409, "duplicate_code");
        c.Db.RewardDefinitions.Add(new() { TenantId = c.Actor.TenantId, Id = id, RootId = id, Kind = kind, Code = cmd.Code, ContentJson = json, AuthorsJson = RiskCommands.WithAuthor("[]", c.Actor.Id),
            CreatedBy = c.Actor.Id, ActorId = c.Actor.Id, SavedAt = c.Now });
        History(c, id, 1, kind, "create", RewardPolicy.Draft, null);
        return RiskOutcome.Ok(id, 1);
    }

    private static async Task<(RewardDefinition? Row, RiskOutcome? Failure)> Definition(PoseidonDbContext db, Guid id, string kind, uint version, CancellationToken ct)
    {
        var row = await db.RewardDefinitions.SingleOrDefaultAsync(d => d.Id == id && d.Kind == kind, ct);
        return row == null ? (null, RiskOutcome.Fail(404, "resource_not_found")) : row.Version != version ? (null, RiskOutcome.Fail(409, "version_conflict")) : (row, null);
    }

    private static async Task<RiskOutcome> SaveDefinition(RiskContext<RewardDefinitionDraftCommand> c, string kind)
    {
        var (row, failure) = await Definition(c.Db, c.RouteId!.Value, kind, c.Command.ExpectedVersion, c.Ct); if (failure != null) return failure;
        var json = Material(kind, c.Command.Rubric, c.Command.Catalog); if (json == null) return RiskOutcome.Fail(400, "invalid_request");
        if (row!.State != RewardPolicy.Draft) return RiskOutcome.Fail(409, "invalid_state");
        row.ContentJson = json; row.AuthorsJson = RiskCommands.WithAuthor(row.AuthorsJson, c.Actor.Id); row.ActorId = c.Actor.Id; row.SavedAt = c.Now; row.Revision++;
        History(c, row.Id, row.Revision, kind, "edit", row.State, null);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }

    private static async Task<RiskOutcome> StepDefinition(RiskContext<RewardDefinitionCommand> c, string kind, string action)
    {
        var (row, failure) = await Definition(c.Db, c.RouteId!.Value, kind, c.Command.ExpectedVersion, c.Ct); if (failure != null) return failure;
        var reason = c.Command.Reason; if (action == "submit" && reason != null) return RiskOutcome.Fail(400, "invalid_request");
        // RW-33: the writer, the submitter or a second account of either never approves.
        var author = action == "approve" && await SameAsAny(c.Db, c.Actor.Id, RiskCommands.AuthorIds(row!.AuthorsJson).Cast<Guid?>(), c.Ct);
        var step = RewardPolicy.Definition(row!.State, action, author, reason); if (step.ToState == null) return Fail(step);
        RewardRubricContent? rubric = kind == RewardPolicy.Rubric ? Content<RewardRubricContent>(row.ContentJson) : null; RewardCatalogContent? catalog = kind == RewardPolicy.Catalog ? Content<RewardCatalogContent>(row.ContentJson) : null;
        if (action is "submit" or "approve" && Problems(kind, rubric, catalog) is { Count: > 0 } errors) return Invalid(errors, 422);
        if (action == "approve" && catalog != null && RewardPolicy.PublishBlock(catalog) is { } blocked) return RiskOutcome.Fail(422, blocked);
        if (action == "revise")
        {
            if (await c.Db.RewardDefinitions.AnyAsync(d => d.RootId == row.RootId && (d.State == RewardPolicy.Draft || d.State == RewardPolicy.InReview), c.Ct)) return RiskOutcome.Fail(409, "rw_working_revision_exists");
            var next = await c.Db.RewardDefinitions.Where(d => d.RootId == row.RootId).MaxAsync(d => d.RevisionNo, c.Ct) + 1; var id = Guid.NewGuid();
            c.Db.RewardDefinitions.Add(new() { TenantId = row.TenantId, Id = id, RootId = row.RootId, Kind = kind, Code = row.Code, RevisionNo = next, ContentJson = row.ContentJson,
                AuthorsJson = RiskCommands.WithAuthor("[]", c.Actor.Id), CreatedBy = c.Actor.Id, ActorId = c.Actor.Id, SavedAt = c.Now });
            History(c, id, 1, kind, "revise", RewardPolicy.Draft, reason);
            return RiskOutcome.Ok(id, 1);
        }
        if (action == "submit") row.AuthorsJson = RiskCommands.WithAuthor(row.AuthorsJson, c.Actor.Id);
        if (action == "approve")
        {
            (row.PublishedBy, row.PublishedAt) = (c.Actor.Id, c.Now);
            if (catalog is { StockMode: "FINITE", StockQuantity: { } quantity } && !await c.Db.RewardStocks.AnyAsync(s => s.CatalogRevisionId == row.Id, c.Ct))
                c.Db.RewardStocks.Add(new() { TenantId = row.TenantId, CatalogRevisionId = row.Id, Quantity = quantity });
        }
        // RW-37: the retirement time is the server's; a retired revision takes no new use, earlier snapshots stay.
        if (action == "retire") row.RetiredAt = c.Now;
        row.State = step.ToState; row.ActorId = c.Actor.Id; row.SavedAt = c.Now; row.Revision++;
        History(c, row.Id, row.Revision, kind, action, row.State, reason);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }

    // ---- Program reward settings ---------------------------------------------------------------------------------------------------
    private static async Task<RiskOutcome> SaveSettings(RiskContext<RewardSettingsCommand> c)
    {
        var cmd = c.Command; var id = c.RouteId!.Value;
        var program = await RecognitionEndpoints.Visible(c.Db, c.Actor, RecognitionPolicy.Program).AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, c.Ct);
        if (program == null) return RiskOutcome.Fail(404, "resource_not_found");
        var input = new RewardSettingsInput(cmd.Mode, cmd.PrivacyMode, cmd.RubricRevisionId, cmd.BudgetRef, cmd.BudgetAmount, cmd.Currency, cmd.MaxPointsPerDecision, cmd.AppealDays);
        if (RewardPolicy.ValidateSettings(input) is { Count: > 0 } errors) return Invalid(errors);
        // A published program revision is immutable (57.01 §4 paragraph:80): settings change only while its text is a draft.
        if (program.State is not (RecognitionPolicy.Draft or RecognitionPolicy.Returned)) return RiskOutcome.Fail(409, "rw_settings_locked");
        if (cmd.RubricRevisionId is { } rubric && !await c.Db.RewardDefinitions.AnyAsync(d => d.Id == rubric && d.Kind == RewardPolicy.Rubric && d.State == RewardPolicy.Published, c.Ct))
            return RiskOutcome.Fail(422, "rw_rubric_not_effective");
        if (cmd.Mode != RewardPolicy.RecognitionOnly && RecognitionEndpoints.Content<RecognitionProgramContent>(program.ContentJson).Criteria.Length > 0) return RiskOutcome.Fail(422, "rw_criteria_from_rubric");
        var row = await c.Db.RewardProgramSettings.SingleOrDefaultAsync(s => s.ProgramId == id, c.Ct);
        if (row == null ? cmd.ExpectedVersion != 0 : row.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (row == null) { row = new() { TenantId = c.Actor.TenantId, ProgramId = id, Revision = 0 }; c.Db.RewardProgramSettings.Add(row); }
        (row.Mode, row.PrivacyMode, row.RubricRevisionId, row.BudgetRef, row.BudgetAmount, row.Currency) = (cmd.Mode, cmd.PrivacyMode ?? "PRIVATE", cmd.RubricRevisionId, cmd.BudgetRef, cmd.BudgetAmount, cmd.Currency);
        (row.MaxPointsPerDecision, row.AppealDays, row.ActorId, row.SavedAt) = (cmd.MaxPointsPerDecision ?? RewardPolicy.DefaultMaxPoints, cmd.AppealDays ?? RewardPolicy.DefaultAppealDays, c.Actor.Id, c.Now);
        row.Revision++;
        History(c, id, row.Revision, "SETTINGS", "save", row.Mode, null);
        return RiskOutcome.Ok(id, row.Revision);
    }

    // ---- Rubric reviews ------------------------------------------------------------------------------------------------------------
    private static IQueryable<RecognitionRecord> Nominations(PoseidonDbContext db, TrustedActor a) =>
        db.RecognitionRecords.Where(r => r.Kind == RecognitionPolicy.Nomination && RecognitionEndpoints.Companies(db, a).Select(x => x.Id).Contains(r.CompanyId));

    private static async Task<RiskOutcome> OpenReview(RiskContext<RewardReviewOpenCommand> c, Guid id)
    {
        var n = await Nominations(c.Db, c.Actor).AsNoTracking().SingleOrDefaultAsync(r => r.Id == c.Command.NominationId, c.Ct);
        if (n == null || n.NomineeId == c.Actor.Id) return RiskOutcome.Fail(404, "resource_not_found");
        if (n.State != RecognitionPolicy.InReview) return RiskOutcome.Fail(409, "rw_nomination_not_in_review");
        var settings = await c.Db.RewardProgramSettings.AsNoTracking().SingleOrDefaultAsync(s => s.ProgramId == n.ProgramId, c.Ct);
        if (settings is null || settings.Mode == RewardPolicy.RecognitionOnly) return RiskOutcome.Fail(422, "rw_mode_not_allowed");
        if (await c.Db.RewardReviews.AnyAsync(r => r.NominationId == n.Id && r.State != RewardPolicy.Superseded, c.Ct)) return RiskOutcome.Fail(409, "rw_review_exists");
        if (await SameAsAny(c.Db, c.Actor.Id, [n.NomineeId, n.CreatedBy], c.Ct)) return RiskOutcome.Fail(403, "rw_review_conflict");
        var content = RecognitionEndpoints.Content<RecognitionNominationContent>(n.ContentJson);
        var keys = RewardPolicy.Fingerprints(n.ProgramId!.Value, n.NomineeId!.Value, content.Title, content.OccurredOn, content.EvidenceReference);
        // RW-07: the same event in another nomination of the program opens a human duplicate review; nothing is deleted or merged.
        var others = await c.Db.RecognitionRecords.AsNoTracking().Where(r => r.Kind == RecognitionPolicy.Nomination && r.ProgramId == n.ProgramId && r.Id != n.Id && r.State != RecognitionPolicy.Withdrawn)
            .OrderBy(r => r.Id).Take(500).Select(r => new { r.NomineeId, r.ContentJson }).ToArrayAsync(c.Ct);
        var duplicate = others.Any(o => RecognitionEndpoints.Content<RecognitionNominationContent>(o.ContentJson) is var x && RewardPolicy.Fingerprints(n.ProgramId.Value, o.NomineeId!.Value, x.Title, x.OccurredOn, x.EvidenceReference).Intersect(keys).Any());
        c.Db.RewardReviews.Add(new() { TenantId = c.Actor.TenantId, Id = id, NominationId = n.Id, ProgramId = n.ProgramId.Value, RubricRevisionId = settings.RubricRevisionId, NomineeId = n.NomineeId.Value,
            NominatorId = n.CreatedBy, FingerprintsJson = Json(keys), DuplicateState = duplicate ? "REVIEW_REQUIRED" : "NONE", CreatedBy = c.Actor.Id, CreatedAt = c.Now });
        History(c, id, 1, "REVIEW", "open", RewardPolicy.Open, null);
        return RiskOutcome.Ok(id, 1);
    }

    private static async Task<RiskOutcome> StepReview(RiskContext<RewardReviewCommand> c, HttpContext h, string action)
    {
        var cmd = c.Command; var review = await c.Db.RewardReviews.SingleOrDefaultAsync(r => r.Id == c.RouteId, c.Ct);
        var nomination = review == null ? null : await Nominations(c.Db, c.Actor).SingleOrDefaultAsync(r => r.Id == review.NominationId, c.Ct);
        if (review == null || nomination == null || review.NomineeId == c.Actor.Id) return RiskOutcome.Fail(404, "resource_not_found");
        if (review.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (action != "decide" && (cmd.Decision != null || cmd.CriterionScores != null || cmd.ConflictDeclaration != null) || action != "assign" && cmd.ReviewerAccountId != null) return RiskOutcome.Fail(400, "invalid_request");
        if (review.State != RewardPolicy.Open) return RiskOutcome.Fail(409, "invalid_state");
        if (await SameAsAny(c.Db, c.Actor.Id, [review.NomineeId, review.NominatorId], c.Ct)) return RiskOutcome.Fail(403, "rw_review_conflict");
        string? reason = cmd.Reason;
        switch (action)
        {
            case "assign":
                if (cmd.ReviewerAccountId is not { } reviewer || reason != null && !RewardPolicy.Reason(reason)) return RiskOutcome.Fail(400, "invalid_request");
                // RW-03: the nominee, the nominator and any second account of them are never assigned.
                if (await SameAsAny(c.Db, reviewer, [review.NomineeId, review.NominatorId], c.Ct)) return RiskOutcome.Fail(403, "rw_review_conflict");
                if (ManagementReviewEndpoints.People(h, c.Actor.TenantId).All(p => p.Id != reviewer)) return RiskOutcome.Fail(422, "person_unavailable");
                (review.ReviewerId, review.AssignmentState) = (reviewer, "ASSIGNED"); break;
            case "block":
                // No independent reviewer is available: the task waits, it is never approved automatically.
                if (!RewardPolicy.Reason(reason)) return RiskOutcome.Fail(400, "invalid_request");
                (review.ReviewerId, review.AssignmentState) = (null, "BLOCKED"); break;
            case "verifyEvidence":
                if (!RewardPolicy.Reason(reason)) return RiskOutcome.Fail(400, "invalid_request");
                if (nomination.State != RecognitionPolicy.InReview) return RiskOutcome.Fail(409, "rw_nomination_not_in_review");
                (review.EvidenceState, review.EvidenceRevision, review.EvidenceVerifiedBy) = ("VERIFIED", nomination.Revision, c.Actor.Id); break;
            case "resolveDuplicate":
                if (!RewardPolicy.Reason(reason)) return RiskOutcome.Fail(400, "invalid_request");
                if (review.DuplicateState != "REVIEW_REQUIRED") return RiskOutcome.Fail(409, "invalid_state");
                review.DuplicateState = "RESOLVED_DISTINCT"; break;
            case "decide":
                return await DecideReview(c, review, nomination);
        }
        review.Revision++;
        History(c, review.Id, review.Revision, "REVIEW", action, review.AssignmentState, reason);
        return RiskOutcome.Ok(review.Id, review.Revision);
    }

    private static async Task<RiskOutcome> DecideReview(RiskContext<RewardReviewCommand> c, RewardReview review, RecognitionRecord nomination)
    {
        var cmd = c.Command;
        if (cmd.Reason is { Length: > 1000 }) return RiskOutcome.Fail(400, "invalid_request");
        var settings = await c.Db.RewardProgramSettings.AsNoTracking().SingleAsync(s => s.ProgramId == review.ProgramId, c.Ct);
        var rubric = review.RubricRevisionId is { } r ? await c.Db.RewardDefinitions.AsNoTracking().SingleAsync(d => d.Id == r, c.Ct) : null;
        // RW-20/RW-36: the review keeps the rubric revision pinned when it was opened, even if that rubric was retired since.
        var criteria = rubric == null ? [] : Content<RewardRubricContent>(rubric.ContentJson).Criteria;
        if (nomination.State != RecognitionPolicy.InReview) return RiskOutcome.Fail(409, "rw_nomination_not_in_review");
        if (await SameAsAny(c.Db, c.Actor.Id, RiskCommands.AuthorIds(nomination.AuthorsJson).Cast<Guid?>(), c.Ct)) return RiskOutcome.Fail(403, "rw_review_conflict");
        var evidence = review.EvidenceState == "VERIFIED" && review.EvidenceRevision == nomination.Revision;
        var (step, points) = RewardPolicy.DecideReview(review.State, review.AssignmentState, review.ReviewerId == c.Actor.Id, evidence, review.DuplicateState, cmd.Decision, cmd.ConflictDeclaration,
            cmd.Reason, criteria, cmd.CriterionScores, settings.MaxPointsPerDecision);
        if (step.ToState == null) return Fail(step);
        (review.State, review.Decision, review.ScoresJson, review.ComputedPoints, review.Reason, review.DecidedBy, review.DecidedAt, review.AssignmentState) =
            (step.ToState, cmd.Decision, Json(cmd.CriterionScores ?? []), points ?? RewardPolicy.Score(criteria, cmd.CriterionScores).Total, cmd.Reason, c.Actor.Id, c.Now, "COMPLETED");
        if (!evidence) review.EvidenceState = "UNVERIFIED";
        review.Revision++;
        History(c, review.Id, review.Revision, "REVIEW", "decide", review.State, null);
        // The recognition record follows the decision in the same transaction: one appended revision, event and decision (13.05 history).
        nomination.Revision++; nomination.State = cmd.Decision == "APPROVE" ? RecognitionPolicy.Approved : RecognitionPolicy.Rejected; nomination.ActorId = c.Actor.Id; nomination.SavedAt = c.Now;
        c.Db.RecognitionEvents.Add(new() { TenantId = nomination.TenantId, RecordId = nomination.Id, Revision = nomination.Revision, State = nomination.State, ReasonCode = cmd.Decision!, Reason = cmd.Reason,
            ContentJson = nomination.ContentJson, ActorId = c.Actor.Id, SavedAt = c.Now });
        c.Db.RecognitionDecisions.Add(new() { TenantId = nomination.TenantId, RecordId = nomination.Id, Revision = nomination.Revision, Decision = cmd.Decision!, Reason = cmd.Reason!, AssessmentJson = "[]",
            AuthorsJson = nomination.AuthorsJson, NomineeId = nomination.NomineeId, ActorId = c.Actor.Id, DecidedAt = c.Now });
        // Exactly one credit per approved decision; the operation id is the review, so a replay can never credit twice (RW-01). A rejection
        // and a RECOGNITION_ONLY approval write no points (RW-25); a zero total writes no row.
        if (points is > 0) c.Db.RewardLedgerEntries.Add(new() { TenantId = review.TenantId, Id = Guid.NewGuid(), ProgramId = review.ProgramId, ReviewId = review.Id, RecipientId = review.NomineeId,
            EntryType = RewardPolicy.Credit, SignedPoints = points.Value, OperationId = review.Id, RecordedBy = c.Actor.Id, RecordedAt = c.Now });
        return RiskOutcome.Ok(review.Id, review.Revision);
    }

    // ---- Points ledger -------------------------------------------------------------------------------------------------------------
    private static async Task<decimal> Reversed(PoseidonDbContext db, Guid credit, CancellationToken ct) =>
        -await db.RewardLedgerEntries.Where(e => e.OriginalEntryId == credit && e.EntryType == RewardPolicy.Reversal).SumAsync(e => (decimal?)e.SignedPoints, ct) ?? 0m;

    private static async Task<RiskOutcome> ReverseEntry(RiskContext<RewardLedgerReverseCommand> c)
    {
        var entry = await c.Db.RewardLedgerEntries.AsNoTracking().SingleOrDefaultAsync(e => e.Id == c.RouteId && e.EntryType == RewardPolicy.Credit, c.Ct);
        if (entry == null || !await RecognitionEndpoints.Visible(c.Db, c.Actor, RecognitionPolicy.Program).AnyAsync(p => p.Id == entry.ProgramId, c.Ct)) return RiskOutcome.Fail(404, "resource_not_found");
        if (!RewardPolicy.Reason(c.Command.Reason)) return RiskOutcome.Fail(400, "invalid_request");
        if (await SameAsAny(c.Db, c.Actor.Id, [entry.RecipientId], c.Ct)) return RiskOutcome.Fail(403, "rw_review_conflict");
        if (RewardPolicy.Reverse(entry.SignedPoints, await Reversed(c.Db, entry.Id, c.Ct), c.Command.Points) is { } refused) return RiskOutcome.Fail(refused == "invalid_request" ? 400 : 409, refused);
        var id = Guid.NewGuid();
        c.Db.RewardLedgerEntries.Add(new() { TenantId = entry.TenantId, Id = id, ProgramId = entry.ProgramId, ReviewId = entry.ReviewId, RecipientId = entry.RecipientId, EntryType = RewardPolicy.Reversal,
            SignedPoints = -c.Command.Points, OriginalEntryId = entry.Id, OperationId = id, Reason = c.Command.Reason, RecordedBy = c.Actor.Id, RecordedAt = c.Now });
        return RiskOutcome.Ok(id, 1);
    }

    // ---- Awards --------------------------------------------------------------------------------------------------------------------
    private static async Task<RiskOutcome> CreateAward(RiskContext<RewardAwardCreateCommand> c, Guid id)
    {
        var cmd = c.Command; if (cmd.Quantity is < 1 or > 1000) return RiskOutcome.Fail(400, "invalid_request");
        var review = await c.Db.RewardReviews.AsNoTracking().SingleOrDefaultAsync(r => r.Id == cmd.ReviewId, c.Ct);
        if (review == null || !await RecognitionEndpoints.Visible(c.Db, c.Actor, RecognitionPolicy.Program).AnyAsync(p => p.Id == review.ProgramId, c.Ct)) return RiskOutcome.Fail(404, "resource_not_found");
        if (review.State != RewardPolicy.Decided || review.Decision != "APPROVE") return RiskOutcome.Fail(409, "invalid_state");
        var settings = await c.Db.RewardProgramSettings.AsNoTracking().SingleAsync(s => s.ProgramId == review.ProgramId, c.Ct);
        // RW-25: only a CONTROLLED_AWARD program allocates awards; points are never turned into an award or money automatically.
        if (settings.Mode != RewardPolicy.ControlledAward) return RiskOutcome.Fail(422, "rw_mode_not_allowed");
        var item = await c.Db.RewardDefinitions.AsNoTracking().SingleOrDefaultAsync(d => d.Id == cmd.CatalogItemRevisionId && d.Kind == RewardPolicy.Catalog, c.Ct);
        if (item?.State != RewardPolicy.Published) return RiskOutcome.Fail(422, "rw_catalog_not_effective");
        var catalog = Content<RewardCatalogContent>(item.ContentJson);
        if (catalog.Currency != settings.Currency) return RiskOutcome.Fail(422, "rw_currency_mismatch");
        if (await SameAsAny(c.Db, c.Actor.Id, [review.NomineeId], c.Ct)) return RiskOutcome.Fail(403, "rw_review_conflict");
        // The same decision, recipient and catalog revision give one award: asking again returns the first one (57.01 §15 paragraph:469).
        if (await c.Db.RewardAwards.AsNoTracking().Where(a => a.ReviewId == review.Id && a.RecipientId == review.NomineeId && a.CatalogRevisionId == item.Id).Select(a => (Guid?)a.Id).SingleOrDefaultAsync(c.Ct) is { } existing)
            return RiskOutcome.Ok(existing, 1);
        c.Db.RewardAwards.Add(new() { TenantId = review.TenantId, Id = id, ReviewId = review.Id, ProgramId = review.ProgramId, RecipientId = review.NomineeId, CatalogRevisionId = item.Id, Kind = catalog.Kind,
            Quantity = cmd.Quantity, UnitValue = catalog.UnitValue, TotalValue = cmd.Quantity * catalog.UnitValue, Currency = catalog.Currency, RequestedBy = c.Actor.Id, CreatedAt = c.Now });
        History(c, id, 1, "AWARD", "request", "REQUESTED", null);
        return RiskOutcome.Ok(id, 1);
    }

    private static async Task<RiskOutcome> StepAward(RiskContext<RewardAwardCommand> c, string action)
    {
        var cmd = c.Command; var award = await c.Db.RewardAwards.SingleOrDefaultAsync(a => a.Id == c.RouteId, c.Ct);
        if (award == null || !await RecognitionEndpoints.Visible(c.Db, c.Actor, RecognitionPolicy.Program).AnyAsync(p => p.Id == award.ProgramId, c.Ct)) return RiskOutcome.Fail(404, "resource_not_found");
        if (award.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        var step = RewardPolicy.Award(award.State, action); if (step.ToState == null) return Fail(step);
        if (action is "approve" or "cancel" or "return" ? !RewardPolicy.Reason(cmd.Reason) : cmd.Reason != null) return RiskOutcome.Fail(400, "invalid_request");
        if (action is "confirm" or "return" ? !RewardPolicy.Text(cmd.ProofRef, 200) : cmd.ProofRef != null) return RiskOutcome.Fail(400, "invalid_request");
        if (action == "confirm" ? cmd.ReceivedAt is not { } at || at > c.Now : cmd.ReceivedAt != null) return RiskOutcome.Fail(400, "invalid_request");
        if (await SameAsAny(c.Db, c.Actor.Id, action == "approve" ? [award.RecipientId, award.ReservedBy] : [award.RecipientId], c.Ct)) return RiskOutcome.Fail(403, "rw_review_conflict");
        // A monetary award is never delivered here: monetary fulfillment stays closed (57.01 §13 paragraph:399).
        if (action == "confirm" && award.Kind == "MONETARY") return RiskOutcome.Fail(422, "rw_monetary_policy_unverified");
        var moves = RewardPolicy.Moves(award.State, action);
        if (moves != (0, 0))
        {
            var settings = await c.Db.RewardProgramSettings.AsNoTracking().SingleAsync(s => s.ProgramId == award.ProgramId, c.Ct);
            var item = await c.Db.RewardDefinitions.AsNoTracking().SingleAsync(d => d.Id == award.CatalogRevisionId, c.Ct);
            // RW-34: a retired catalog revision takes no new reservation; later steps of an earlier reservation keep its snapshot.
            if (action == "reserve" && item.State != RewardPolicy.Published) return RiskOutcome.Fail(422, "rw_catalog_not_effective");
            if (settings.Currency != award.Currency) return RiskOutcome.Fail(422, "rw_currency_mismatch");
            var budget = await c.Db.RewardBudgets.SingleOrDefaultAsync(b => b.ProgramId == award.ProgramId, c.Ct);
            if (budget == null) { budget = new() { TenantId = award.TenantId, ProgramId = award.ProgramId, Currency = settings.Currency!, Amount = settings.BudgetAmount!.Value }; c.Db.RewardBudgets.Add(budget); }
            var catalog = Content<RewardCatalogContent>(item.ContentJson);
            var stock = catalog.StockMode != "FINITE" ? null : await c.Db.RewardStocks.SingleOrDefaultAsync(s => s.CatalogRevisionId == item.Id, c.Ct);
            if (catalog.StockMode == "FINITE" && stock == null) { stock = new() { TenantId = award.TenantId, CatalogRevisionId = item.Id, Quantity = catalog.StockQuantity ?? 0 }; c.Db.RewardStocks.Add(stock); }
            // RW-08/RW-28: the check and the change happen in one SERIALIZABLE transaction under row versions; the database CHECK keeps
            // reserved + committed within the amount and the stock even if a write bypassed this code.
            if (action == "reserve" && RewardPolicy.Reserve(RewardPolicy.Available(budget.Amount, budget.Reserved, budget.Committed), award.TotalValue, stock == null ? null : stock.Quantity - stock.Reserved - stock.Committed, award.Quantity) is { } full)
                return RiskOutcome.Fail(409, full);
            budget.Reserved += moves.Reserved * award.TotalValue; budget.Committed += moves.Committed * award.TotalValue;
            if (stock != null) { stock.Reserved += moves.Reserved * award.Quantity; stock.Committed += moves.Committed * award.Quantity; }
        }
        switch (action)
        {
            case "reserve": award.ReservedBy = c.Actor.Id; break;
            case "approve": award.ApprovedBy = c.Actor.Id; break;
            // Internal handover of a non-monetary item with a proof reference; "sent" is never "delivered" and no money moves.
            case "confirm": (award.FulfilledBy, award.ProofRef, award.ReceivedAt, award.DeliveryState) = (c.Actor.Id, cmd.ProofRef, cmd.ReceivedAt, "CONFIRMED"); break;
            // RW-32: a return keeps the committed budget; a financial refund is an external process this module never confirms.
            case "return": award.ReturnProofRef = cmd.ProofRef; break;
        }
        award.State = step.ToState; award.Revision++;
        History(c, award.Id, award.Revision, "AWARD", action, award.State, cmd.Reason);
        return RiskOutcome.Ok(award.Id, award.Revision);
    }

    // ---- Appeals -------------------------------------------------------------------------------------------------------------------
    private static async Task<RiskOutcome> CreateAppeal(RiskContext<RewardAppealCreateCommand> c, Guid id)
    {
        var cmd = c.Command; var review = await c.Db.RewardReviews.AsNoTracking().SingleOrDefaultAsync(r => r.Id == cmd.ReviewId, c.Ct);
        // Only the recipient of the decision appeals; for anybody else the decision does not exist.
        if (review == null || review.NomineeId != c.Actor.Id || review.State != RewardPolicy.Decided) return RiskOutcome.Fail(404, "resource_not_found");
        if (!RewardPolicy.Text(cmd.Reason, 2000) || cmd.LateReason != null && !RewardPolicy.Text(cmd.LateReason, 2000)) return RiskOutcome.Fail(400, "invalid_request");
        var settings = await c.Db.RewardProgramSettings.AsNoTracking().SingleAsync(s => s.ProgramId == review.ProgramId, c.Ct);
        var late = RewardPolicy.Late(review.DecidedAt!.Value, settings.AppealDays, c.Now);
        if (late && cmd.LateReason == null) return RiskOutcome.Fail(422, "rw_late_reason_required");
        if (await c.Db.RewardAppeals.AnyAsync(a => a.ReviewId == review.Id && (a.State == "OPEN" || a.State == "IN_REVIEW"), c.Ct)) return RiskOutcome.Fail(409, "rw_appeal_open");
        c.Db.RewardAppeals.Add(new() { TenantId = review.TenantId, Id = id, ReviewId = review.Id, NominationId = review.NominationId, FiledBy = c.Actor.Id, Reason = cmd.Reason, Late = late,
            LateReason = late ? cmd.LateReason : null, FiledAt = c.Now });
        History(c, id, 1, "APPEAL", "file", "OPEN", null);
        return RiskOutcome.Ok(id, 1);
    }

    // Everyone who acted on the first decision: they never decide the appeal (RW-13, RW-30).
    private static async Task<Guid?[]> FirstActors(PoseidonDbContext db, RewardReview review, CancellationToken ct) =>
        [review.NomineeId, review.NominatorId, review.ReviewerId, review.DecidedBy, review.EvidenceVerifiedBy, review.CreatedBy,
            .. (await db.RewardAwards.AsNoTracking().Where(a => a.ReviewId == review.Id).Select(a => new { a.ReservedBy, a.ApprovedBy }).ToArrayAsync(ct))
                .SelectMany(a => new[] { a.ReservedBy, a.ApprovedBy })];

    private static async Task<RiskOutcome> StepAppeal(RiskContext<RewardAppealCommand> c, HttpContext h, string action)
    {
        var cmd = c.Command; var appeal = await c.Db.RewardAppeals.SingleOrDefaultAsync(a => a.Id == c.RouteId, c.Ct);
        var review = appeal == null ? null : await c.Db.RewardReviews.SingleOrDefaultAsync(r => r.Id == appeal.ReviewId, c.Ct);
        if (appeal == null || review == null || action == "withdraw" ? appeal?.FiledBy != c.Actor.Id : appeal!.FiledBy == c.Actor.Id ||
            !await RecognitionEndpoints.Visible(c.Db, c.Actor, RecognitionPolicy.Program).AnyAsync(p => p.Id == review!.ProgramId, c.Ct)) return RiskOutcome.Fail(404, "resource_not_found");
        if (appeal!.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (action != "assign" && cmd.ReviewerAccountId != null || action != "resolve" && cmd.Outcome != null || action == "assign" && cmd.Reason != null) return RiskOutcome.Fail(400, "invalid_request");
        var step = RewardPolicy.Appeal(appeal.State, action, cmd.Outcome, cmd.Reason); if (step.ToState == null) return Fail(step);
        var first = await FirstActors(c.Db, review!, c.Ct);
        if (action == "assign")
        {
            if (cmd.ReviewerAccountId is not { } reviewer) return RiskOutcome.Fail(400, "invalid_request");
            if (await SameAsAny(c.Db, reviewer, first, c.Ct)) return RiskOutcome.Fail(403, "rw_review_conflict");
            if (ManagementReviewEndpoints.People(h, c.Actor.TenantId).All(p => p.Id != reviewer)) return RiskOutcome.Fail(422, "person_unavailable");
            appeal.ReviewerId = reviewer;
        }
        if (action == "resolve")
        {
            if (appeal.ReviewerId != c.Actor.Id || await SameAsAny(c.Db, c.Actor.Id, first, c.Ct)) return RiskOutcome.Fail(403, "rw_review_conflict");
            (appeal.Outcome, appeal.DecisionReason, appeal.DecidedBy, appeal.DecidedAt) = (cmd.Outcome, cmd.Reason, c.Actor.Id, c.Now);
            // The first decision stays as it was; what is left of its credit is reversed and linked to it. A delivered award is not taken back.
            if (RewardPolicy.ReversesCredit(cmd.Outcome!) && await c.Db.RewardLedgerEntries.AsNoTracking().SingleOrDefaultAsync(e => e.ReviewId == review!.Id && e.EntryType == RewardPolicy.Credit, c.Ct) is { } credit &&
                credit.SignedPoints - await Reversed(c.Db, credit.Id, c.Ct) is var left and > 0)
                c.Db.RewardLedgerEntries.Add(new() { TenantId = credit.TenantId, Id = Guid.NewGuid(), ProgramId = credit.ProgramId, ReviewId = credit.ReviewId, RecipientId = credit.RecipientId,
                    EntryType = RewardPolicy.Reversal, SignedPoints = -left, OriginalEntryId = credit.Id, OperationId = appeal.Id, Reason = cmd.Reason, RecordedBy = c.Actor.Id, RecordedAt = c.Now });
            if (cmd.Outcome == "REASSESS") { review!.State = RewardPolicy.Superseded; review.Revision++; History(c, review.Id, review.Revision, "REVIEW", "supersede", review.State, null); }
        }
        appeal.State = step.ToState; appeal.Revision++;
        History(c, appeal.Id, appeal.Revision, "APPEAL", action, appeal.State, action == "assign" ? null : cmd.Reason);
        return RiskOutcome.Ok(appeal.Id, appeal.Revision);
    }

    // ---- Read --------------------------------------------------------------------------------------------------------------------
    private static string[] Actions(params (bool Allowed, string Action)[] items) => [.. items.Where(x => x.Allowed).Select(x => x.Action)];

    private static async Task<IResult> Workspace(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (h.Request.Query.Count != 0) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h); if (!CanRead(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        var me = a.Id; var now = RiskCommands.Now(h); var human = Human(h, a);
        bool Can(string p, bool wide = true) => Has(a, p) && (!wide || RecognitionEndpoints.Wide(a)) && a.HasWriteAttribution && (!HumanOnly.Contains(p) || human);
        var caps = new RewardCapabilitiesDto(Can(RewardPolicy.Nominate, false), Can(RewardPolicy.Manage), Can(RewardPolicy.Publish), Can(RewardPolicy.ReviewAssign), Can(RewardPolicy.Decide),
            Can(RewardPolicy.EvidenceVerify), Can(RewardPolicy.AwardReserve), Can(RewardPolicy.AwardApprove), Can(RewardPolicy.FulfillmentRecord), Can(RewardPolicy.AppealAssign), Can(RewardPolicy.AppealDecide));
        var staff = RewardPolicy.StaffPermissions.Any(p => Staff(a, p));
        var designer = Staff(a, RewardPolicy.Manage) || Staff(a, RewardPolicy.Publish);

        var programs = await RecognitionEndpoints.Visible(db, a, RecognitionPolicy.Program).AsNoTracking().OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id).Take(Max).ToArrayAsync(ct);
        var programIds = programs.Select(p => p.Id).ToArray();
        var settings = await db.RewardProgramSettings.AsNoTracking().Where(s => programIds.Contains(s.ProgramId)).ToDictionaryAsync(s => s.ProgramId, ct);
        var budgets = await db.RewardBudgets.AsNoTracking().Where(b => programIds.Contains(b.ProgramId)).ToDictionaryAsync(b => b.ProgramId, ct);
        var rewardPrograms = settings.Values.Where(s => s.Mode != RewardPolicy.RecognitionOnly).Select(s => s.ProgramId).ToArray();

        var definitions = await db.RewardDefinitions.AsNoTracking().Where(d => designer || d.State == RewardPolicy.Published || d.State == RewardPolicy.Retired)
            .OrderBy(d => d.Code).ThenByDescending(d => d.RevisionNo).Take(Max).ToArrayAsync(ct);
        var defIds = definitions.Select(d => d.Id).ToArray();
        var stocks = await db.RewardStocks.AsNoTracking().Where(s => defIds.Contains(s.CatalogRevisionId)).ToDictionaryAsync(s => s.CatalogRevisionId, ct);

        // Nominations: the 13.05 visibility, plus reward staff on reward-mode programs. Never the nominee's own row before a decision.
        var review = RecognitionEndpoints.CanReview(a);
        var nominations = await RecognitionEndpoints.Visible(db, a, RecognitionPolicy.Nomination).AsNoTracking()
            .Union(db.RecognitionRecords.AsNoTracking().Where(r => r.Kind == RecognitionPolicy.Nomination && rewardPrograms.Contains(r.ProgramId!.Value) &&
                (staff && r.NomineeId != me && r.State != RecognitionPolicy.Draft || r.NomineeId == me && (r.State == RecognitionPolicy.Approved || r.State == RecognitionPolicy.Rejected))))
            .Where(r => programIds.Contains(r.ProgramId!.Value)).OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id).Take(Max + 1).ToArrayAsync(ct);
        var nominationIds = nominations.Select(n => n.Id).ToArray();
        var reviews = await db.RewardReviews.AsNoTracking().Where(r => nominationIds.Contains(r.NominationId)).ToArrayAsync(ct);
        var activeReview = reviews.GroupBy(r => r.NominationId).ToDictionary(g => g.Key, g => g.OrderBy(r => r.State == RewardPolicy.Superseded).ThenByDescending(r => r.CreatedAt).First());
        var reviewIds = reviews.Select(r => r.Id).ToArray();
        var rubricIds = reviews.Select(r => r.RubricRevisionId).OfType<Guid>().Concat(settings.Values.Select(s => s.RubricRevisionId).OfType<Guid>()).Distinct().ToArray();
        var rubrics = await db.RewardDefinitions.AsNoTracking().Where(d => rubricIds.Contains(d.Id)).ToDictionaryAsync(d => d.Id, ct);

        var ledgerStaff = Staff(a, RewardPolicy.Decide) || Staff(a, RewardPolicy.Manage) || Staff(a, RewardPolicy.AwardApprove) || Staff(a, RewardPolicy.AppealDecide);
        var ledger = await db.RewardLedgerEntries.AsNoTracking().Where(e => programIds.Contains(e.ProgramId) && (e.RecipientId == me || ledgerStaff)).OrderByDescending(e => e.RecordedAt).ThenBy(e => e.Id).Take(Max + 1).ToArrayAsync(ct);
        var credits = ledger.Where(e => e.EntryType == RewardPolicy.Credit).Select(e => e.Id).ToArray();
        var reversed = await db.RewardLedgerEntries.AsNoTracking().Where(e => e.OriginalEntryId != null && credits.Contains(e.OriginalEntryId.Value)).GroupBy(e => e.OriginalEntryId!.Value)
            .Select(g => new { g.Key, Sum = g.Sum(e => e.SignedPoints) }).ToDictionaryAsync(x => x.Key, x => -x.Sum, ct);
        decimal? balance = await db.RewardLedgerEntries.AsNoTracking().AnyAsync(e => e.RecipientId == me, ct) ? await db.RewardLedgerEntries.AsNoTracking().Where(e => e.RecipientId == me).SumAsync(e => e.SignedPoints, ct) : null;

        var awardStaff = Staff(a, RewardPolicy.AwardReserve) || Staff(a, RewardPolicy.AwardApprove) || Staff(a, RewardPolicy.FulfillmentRecord) || Staff(a, RewardPolicy.Manage);
        var awards = await db.RewardAwards.AsNoTracking().Where(x => programIds.Contains(x.ProgramId) && (x.RecipientId == me || awardStaff)).OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id).Take(Max + 1).ToArrayAsync(ct);
        var appealStaff = Staff(a, RewardPolicy.AppealAssign) || Staff(a, RewardPolicy.AppealDecide);
        var appeals = await db.RewardAppeals.AsNoTracking().Where(x => x.FiledBy == me || appealStaff && reviewIds.Contains(x.ReviewId)).OrderByDescending(x => x.FiledAt).ThenBy(x => x.Id).Take(Max + 1).ToArrayAsync(ct);
        var appealReviews = await db.RewardReviews.AsNoTracking().Where(r => appeals.Select(x => x.ReviewId).Contains(r.Id)).ToDictionaryAsync(r => r.Id, ct);
        var awardFirst = await db.RewardAwards.AsNoTracking().Where(x => appeals.Select(p => p.ReviewId).Contains(x.ReviewId)).Select(x => new { x.ReviewId, x.ReservedBy, x.ApprovedBy }).ToArrayAsync(ct);

        var subjects = defIds.Concat(reviewIds).Concat(awards.Select(x => x.Id)).ToArray();
        var events = (await db.RewardEvents.AsNoTracking().Where(e => subjects.Contains(e.SubjectId)).OrderByDescending(e => e.Revision).ToArrayAsync(ct))
            .ToLookup(e => e.SubjectId, e => new RewardEventDto(e.Revision, e.Action, e.State, e.Reason, e.ActorId, e.RecordedAt));
        var keys = await Keys(db, nominations.SelectMany(n => new[] { n.NomineeId!.Value, n.CreatedBy }).Concat(ledger.Select(e => e.RecipientId)).Concat(awards.SelectMany(x => new[] { x.RecipientId, x.ReservedBy ?? Guid.Empty }))
            .Concat(definitions.SelectMany(d => RiskCommands.AuthorIds(d.AuthorsJson))).Append(me), ct);
        bool Same(Guid other) => keys.TryGetValue(other, out var k) && RewardPolicy.SamePerson(keys[me], k);

        RewardDefinitionDto Def(RewardDefinition d)
        {
            RewardRubricContent? rubric = d.Kind == RewardPolicy.Rubric ? Content<RewardRubricContent>(d.ContentJson) : null; RewardCatalogContent? catalog = d.Kind == RewardPolicy.Catalog ? Content<RewardCatalogContent>(d.ContentJson) : null;
            var author = RiskCommands.AuthorIds(d.AuthorsJson).Any(Same);
            var stock = stocks.TryGetValue(d.Id, out var s) ? new RewardStockDto(s.Quantity, s.Reserved, s.Committed, s.Quantity - s.Reserved - s.Committed)
                : catalog is { StockMode: "FINITE", StockQuantity: { } q } ? new RewardStockDto(q, 0, 0, q) : null;
            var problems = Problems(d.Kind, rubric, catalog).Keys.ToList(); if (catalog != null && RewardPolicy.PublishBlock(catalog) is { } block) problems.Add(block);
            var root = definitions.Where(x => x.RootId == d.RootId).ToArray(); var working = root.Any(x => x.State is RewardPolicy.Draft or RewardPolicy.InReview);
            return new(d.Id, d.RootId, d.Kind, d.Code, d.RevisionNo, d.State, rubric, catalog, stock, [.. problems], d.CreatedBy, d.SavedAt, d.Version, Actions(
                (caps.Manage && d.State == RewardPolicy.Draft, "edit"), (caps.Manage && d.State == RewardPolicy.Draft && problems.Count == 0, "submit"),
                (caps.Publish && d.State == RewardPolicy.InReview && !author && problems.Count == 0, "approve"), (caps.Publish && d.State == RewardPolicy.InReview, "return"),
                (caps.Manage && d.State == RewardPolicy.Published, "retire"), (caps.Manage && d.State is RewardPolicy.Published or RewardPolicy.Retired && !working, "revise")), [.. events[d.Id].Take(50)]);
        }

        RewardProgramDto Program(RecognitionRecord p)
        {
            var content = RecognitionEndpoints.Content<RecognitionProgramContent>(p.ContentJson); settings.TryGetValue(p.Id, out var s);
            var budget = s is { Mode: RewardPolicy.ControlledAward } ? budgets.TryGetValue(p.Id, out var b) ? new RewardBudgetDto(b.Currency, b.Amount, b.Reserved, b.Committed, RewardPolicy.Available(b.Amount, b.Reserved, b.Committed))
                : new RewardBudgetDto(s.Currency!, s.BudgetAmount!.Value, 0, 0, s.BudgetAmount.Value) : null;
            string[] missing = s == null || s.Mode == RewardPolicy.RecognitionOnly ? [] : [.. content.Criteria.Length > 0 ? new[] { "rw_criteria_from_rubric" } : [],
                .. s.RubricRevisionId is { } r && rubrics.TryGetValue(r, out var rubric) && rubric.State == RewardPolicy.Published ? Array.Empty<string>() : ["rubric"]];
            var dto = s == null ? null : new RewardSettingsDto(s.Mode, s.PrivacyMode, s.RubricRevisionId, s.RubricRevisionId is { } id && rubrics.TryGetValue(id, out var rr) ? $"{rr.Code} r{rr.RevisionNo}" : null,
                s.BudgetRef, s.BudgetAmount, s.Currency, s.MaxPointsPerDecision, s.AppealDays, s.Version);
            return new(p.Id, p.Code!, content.Name, p.State, content.PeriodStart, content.PeriodEnd, s?.Mode ?? RewardPolicy.RecognitionOnly, s?.PrivacyMode ?? "PRIVATE", dto, budget, missing,
                Actions((caps.Manage && p.State is RecognitionPolicy.Draft or RecognitionPolicy.Returned, "editSettings")));
        }

        RewardReviewDto? Review(RecognitionRecord n)
        {
            if (!activeReview.TryGetValue(n.Id, out var r)) return null;
            var own = n.NomineeId == me; var criteria = r.RubricRevisionId is { } id && rubrics.TryGetValue(id, out var rubric) ? Content<RewardRubricContent>(rubric.ContentJson).Criteria : [];
            var independent = !Same(r.NomineeId) && !Same(r.NominatorId) && !RiskCommands.AuthorIds(n.AuthorsJson).Any(Same); var open = r.State == RewardPolicy.Open;
            var max = settings.TryGetValue(r.ProgramId, out var s) ? s.MaxPointsPerDecision : RewardPolicy.DefaultMaxPoints;
            // The nominee sees the outcome of a decided review, not the work in progress or the reviewer's notes before a decision.
            return new(r.Id, r.State, r.AssignmentState, own ? null : r.ReviewerId, r.EvidenceState, own ? "NONE" : r.DuplicateState, r.Decision, own && open ? [] : Content<RewardScore[]>(r.ScoresJson), r.ComputedPoints, max, criteria,
                own && open ? null : r.Reason, own ? null : r.DecidedBy, r.DecidedAt, r.Version, Actions(
                    (caps.ReviewAssign && open && independent, "assign"), (caps.ReviewAssign && open && independent && r.AssignmentState != "BLOCKED", "block"),
                    (caps.EvidenceVerify && open && independent && n.State == RecognitionPolicy.InReview, "verifyEvidence"), (caps.EvidenceVerify && open && independent && r.DuplicateState == "REVIEW_REQUIRED", "resolveDuplicate"),
                    (caps.ReviewDecide && open && independent && r.AssignmentState == "ASSIGNED" && r.ReviewerId == me && n.State == RecognitionPolicy.InReview, "decide"),
                    (!own && caps.AwardReserve && r.State == RewardPolicy.Decided && r.Decision == "APPROVE" && s?.Mode == RewardPolicy.ControlledAward, "requestAward"),
                    (own && caps.Nominate && r.State == RewardPolicy.Decided && !appeals.Any(x => x.ReviewId == r.Id && x.State is "OPEN" or "IN_REVIEW"), "appeal")),
                own ? [] : [.. events[r.Id].Take(50)]);
        }

        var programRows = programs.ToDictionary(p => p.Id);
        RewardNominationDto Nomination(RecognitionRecord n)
        {
            var c = RecognitionEndpoints.Content<RecognitionNominationContent>(n.ContentJson); var mode = settings.TryGetValue(n.ProgramId!.Value, out var s) ? s.Mode : RewardPolicy.RecognitionOnly;
            var r = Review(n); var independent = n.NomineeId != me && !Same(n.NomineeId!.Value) && !Same(n.CreatedBy);
            return new(n.Id, n.ProgramId.Value, programRows[n.ProgramId.Value].Code!, mode, c.Title, c.ContributionType, c.ImpactCategory, c.OccurredOn, n.NomineeId == me ? null : c.EvidenceReference,
                n.NomineeId!.Value, n.CreatedBy, n.State, AiDisabled, r, Actions((caps.ReviewAssign && mode != RewardPolicy.RecognitionOnly && n.State == RecognitionPolicy.InReview && r == null && independent, "openReview")));
        }

        RewardAwardDto Award(RewardAward x)
        {
            var item = definitions.FirstOrDefault(d => d.Id == x.CatalogRevisionId); var mine = x.RecipientId == me || Same(x.RecipientId);
            return new(x.Id, x.ReviewId, x.ProgramId, x.RecipientId, x.CatalogRevisionId, item?.Code ?? "", x.Kind, x.Quantity, x.UnitValue, x.TotalValue, x.Currency, x.State, x.DeliveryState, x.ProofRef, x.ReceivedAt,
                "NOT_HANDLED_HERE", x.Version, Actions((!mine && caps.AwardReserve && x.State == "REQUESTED", "reserve"),
                    (!mine && caps.AwardApprove && x.State == "RESERVED" && x.ReservedBy is { } rb && rb != me && !Same(rb), "approve"),
                    (!mine && caps.FulfillmentRecord && x.State == "APPROVED" && x.Kind == "NON_MONETARY", "confirm"), (!mine && caps.FulfillmentRecord && x.State is "REQUESTED" or "RESERVED" or "APPROVED", "cancel"),
                    (!mine && caps.FulfillmentRecord && x.State == "DELIVERED", "return")), mine && !awardStaff ? [] : [.. events[x.Id].Take(50)]);
        }

        RewardAppealDto Appeal(RewardAppeal x)
        {
            var r = appealReviews[x.ReviewId]; var mine = x.FiledBy == me;
            var first = new Guid?[] { r.NomineeId, r.NominatorId, r.ReviewerId, r.DecidedBy, r.EvidenceVerifiedBy, r.CreatedBy }.Concat(awardFirst.Where(w => w.ReviewId == r.Id).SelectMany(w => new[] { w.ReservedBy, w.ApprovedBy })).OfType<Guid>();
            var free = !first.Contains(me);
            return new(x.Id, x.ReviewId, x.NominationId, x.FiledBy, x.Reason, x.Late, x.LateReason, x.FiledAt, mine ? null : x.ReviewerId, x.State, x.Outcome, x.DecisionReason, x.DecidedAt, x.Version, Actions(
                (!mine && caps.AppealAssign && x.State == "OPEN", "assign"), (!mine && caps.AppealDecide && x.State == "IN_REVIEW" && x.ReviewerId == me && free, "resolve"),
                (mine && caps.Nominate && x.State is "OPEN" or "IN_REVIEW", "withdraw")));
        }

        var shownNominations = nominations.Take(Max).Select(Nomination).ToArray();
        var named = shownNominations.SelectMany(n => new Guid?[] { n.NomineeId, n.NominatorId, n.Review?.ReviewerId, n.Review?.DecidedBy }).Concat(ledger.Select(e => (Guid?)e.RecipientId))
            .Concat(awards.Select(x => (Guid?)x.RecipientId)).Concat(appeals.SelectMany(x => new[] { (Guid?)x.FiledBy, x.ReviewerId })).OfType<Guid>().ToHashSet();
        var people = ManagementReviewEndpoints.People(h, a.TenantId);
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(new RewardWorkspaceDto(Contract, now, caps, [.. programs.Select(Program)], [.. definitions.Where(d => d.Kind == RewardPolicy.Rubric).Select(Def)],
            [.. definitions.Where(d => d.Kind == RewardPolicy.Catalog).Select(Def)], shownNominations,
            [.. ledger.Take(Max).Select(e => new RewardLedgerEntryDto(e.Id, e.ProgramId, e.ReviewId, e.RecipientId, e.EntryType, e.SignedPoints, e.OriginalEntryId,
                e.EntryType == RewardPolicy.Credit ? e.SignedPoints - reversed.GetValueOrDefault(e.Id) : null, e.RecordedAt,
                Actions((caps.ReviewDecide && e.EntryType == RewardPolicy.Credit && e.SignedPoints - reversed.GetValueOrDefault(e.Id) > 0 && e.RecipientId != me && !Same(e.RecipientId), "reverse"))))],
            balance, [.. awards.Take(Max).Select(Award)], [.. appeals.Take(Max).Select(Appeal)],
            caps.ReviewAssign || caps.AppealAssign ? people : [.. people.Where(p => named.Contains(p.Id))], Disabled, "NOT_FOR_EMPLOYMENT_DECISIONS",
            nominations.Length > Max || ledger.Length > Max || awards.Length > Max || appeals.Length > Max || definitions.Length >= Max), RiskCommands.Json);
    }
}
