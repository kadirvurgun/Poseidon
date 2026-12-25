using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EmissionFactorSetCreateCommand([property: JsonRequired] Guid Id, [property: JsonRequired] string Kind, [property: JsonRequired] EmissionFactorContent Content) { public override string ToString() => nameof(EmissionFactorSetCreateCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EmissionFactorSetSaveCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] EmissionFactorContent Content) { public override string ToString() => nameof(EmissionFactorSetSaveCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EmissionStepCommand([property: JsonRequired] string Action, [property: JsonRequired] uint ExpectedVersion, string? Reason) { public override string ToString() => nameof(EmissionStepCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EmissionReportCreateCommand([property: JsonRequired] Guid Id, [property: JsonRequired] EmissionReportContent Content) { public override string ToString() => nameof(EmissionReportCreateCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EmissionReportSaveCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] EmissionReportContent Content) { public override string ToString() => nameof(EmissionReportSaveCommand); }

public sealed record EmissionHistoryDto(long Revision, string Action, string State, Guid ActorId, string? Reason, DateTimeOffset SavedAt);
public sealed record EmissionFactorSetRow(Guid Id, string Kind, int Number, string State, uint Version, string? Title, int MissingCount, DateTimeOffset? ApprovedAt, DateTimeOffset SavedAt, bool CanEdit);
public sealed record EmissionFactorSetsDto(EmissionFactorSetRow[] Items, bool CanDraft, bool CanApprove);
public sealed record EmissionFactorProposalDto(string Kind, EmissionFactorContent Content);
public sealed record EmissionFactorSetDto(Guid Id, string Kind, int Number, string State, uint Version, long Revision, EmissionFactorContent Content, string[] Invalid, string[] Missing, string[] Steps, bool CanSave,
    Guid CreatedBy, DateTimeOffset CreatedAt, DateTimeOffset SavedAt, Guid? ApprovedBy, DateTimeOffset? ApprovedAt, EmissionHistoryDto[] History);
public sealed record EmissionReportRow(Guid Id, Guid VesselId, string VesselCode, string VesselName, string State, uint Version, DateTimeOffset? StartAt, DateTimeOffset? EndAt, string? Scope,
    string? FromPort, string? ToPort, int MissingCount, bool CanEdit, DateTimeOffset SavedAt);
// State UNAVAILABLE: the linked book record is gone or this reader may not open its book.
public sealed record EmissionRecordLinkDto(Guid Id, string? Kind, string? Category, string State, DateTimeOffset? OccurredAt);
public sealed record EmissionReportDto(Guid Id, Guid VesselId, string VesselCode, string VesselName, string State, uint Version, long Revision, EmissionReportContent Content, string[] Missing, string[] Steps, bool CanSave,
    Guid CreatedBy, DateTimeOffset CreatedAt, DateTimeOffset SavedAt, Guid? VerifiedBy, DateTimeOffset? VerifiedAt, EmissionRecordLinkDto[] Records, EmissionHistoryDto[] History);
public sealed record EmissionGapDto(DateTimeOffset From, DateTimeOffset To);
public sealed record EmissionCoverageDto(DateTimeOffset From, DateTimeOffset? CoveredUntil, bool FullYear, EmissionGapDto[] Gaps, int Reports, int Unverified, int Open, bool Finished, EmissionGapDto? Tail);
// The approved set of a kind that the figures used; Id null: none is approved, and every figure that needs it is UNKNOWN.
public sealed record EmissionSetRefDto(string Kind, Guid? Id, int? Number, DateTimeOffset? ApprovedAt);
// As the registry and the regulatory profile declare them. They are not verified by this product.
public sealed record EmissionFactsDto(string Kind, string? ShipType, string ShipTypeKnowledge, decimal? GrossTonnage, string GrossTonnageKnowledge, decimal? Deadweight);
public sealed record EmissionSummaryDto(Guid VesselId, string VesselCode, string VesselName, int Year, DateTimeOffset AsOf, EmissionFactsDto Facts, EmissionCoverageDto Coverage, EmissionSetRefDto[] Sets,
    EmissionTotals Totals, CiiResult Cii, EmissionFigure Eeoi, EtsResult Ets, FuelEuResult FuelEu, string[] Limits, string Finality, string[] FinalityReasons);
// RAD-013 / RAD-014: the cost scenario of one vessel and year. Input echoes what was read from the query; Finality is that of the reports (FINAL, PROVISIONAL, UNKNOWN).
public sealed record EmissionScenarioDto(Guid VesselId, string VesselCode, string VesselName, int Year, DateTimeOffset AsOf, EmissionScenarioInput Input, EmissionCostFigures Baseline,
    EmissionCostFigures Scenario, EmissionCostDelta Delta, EmissionAllocation BaselineAllocation, EmissionAllocation ScenarioAllocation, string[] Hints, string[] Assumptions, string[] Limits,
    string Finality, string[] FinalityReasons);
public sealed record WasteTankDto(string TankId, string Label, WasteQuantity Opening, WasteQuantity Closing, WasteQuantity Landed, WasteQuantity Incinerated, WasteQuantity Transferred, WasteQuantity Discharged,
    WasteQuantity Other, WasteQuantity Generated, bool Verified, Guid[] Records);
public sealed record WasteSoundingGapDto(string TankId, string Label, string[] Missing);
public sealed record WasteBalanceDto(Guid VesselId, string VesselCode, string VesselName, DateTimeOffset From, DateTimeOffset To, WasteTankDto[] Tanks, WasteEpiRow[] Epi, EmissionRecordLinkDto[] Records, int Pending, WasteSoundingGapDto[] SoundingGaps);

// NP-05 energy and emissions: company factor sets (second-person approval), fuel reports per vessel, and the CII, EEOI, EU ETS, FuelEU and waste figures read
// from them. The figures are the company's own calculation from its own data; they are no verified emissions report, no DCS/MRV submission and no rating
// of an administration or a recognised organisation.
public static class EmissionEndpoints
{
    private const string FactorRead = "EmissionFactorRead", FactorCommand = "EmissionFactorCommand", ReportRead = "EmissionReportRead", ReportCommand = "EmissionReportCommand";
    private const int MaxList = 500;
    internal static readonly string[] ScenarioLimits = ["NOT_A_SURRENDER_OR_POOLING_DECISION", "NOT_A_CHARTER_PARTY_INTERPRETATION", "NO_MARKET_PRICE_FEED"];
    internal static readonly string[] Limits = ["NO_CII_CORRECTION_FACTORS", "NO_FUELEU_POOLING_BANKING_OR_RFNBO_REWARD", "NO_ETS_DEROGATIONS", "NOT_A_VERIFIED_REPORT"];

    public static void MapEmissions(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/emissions").RequireAuthorization("DirectoryRead");
        g.MapGet("/factor-sets", Sets).WithName("EmissionFactorSetList").Produces<EmissionFactorSetsDto>();
        g.MapGet("/factor-sets/proposals", Proposals).WithName("EmissionFactorProposalList").Produces<EmissionFactorProposalDto[]>();
        g.MapGet("/factor-sets/{id:guid}", SetDetail).WithName("EmissionFactorSetRead").Produces<EmissionFactorSetDto>();
        g.MapPost("/factor-sets", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<EmissionFactorSetCreateCommand>(h, db, "EmissionFactorSetCreate", FactorCommand, false, null, null, (a, _) => Drafts(h, a), c => c.Id, c => CreateSet(c),
            (d, a, _, id, ct) => ReadSet(h, d, a, id, ct))).WithName("EmissionFactorSetCreate").Accepts<EmissionFactorSetCreateCommand>("application/json").Produces<EmissionFactorSetDto>().Produces<RiskFailure>(422);
        g.MapPut("/factor-sets/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<EmissionFactorSetSaveCommand>(h, db, "EmissionFactorSetSave", FactorCommand, false, id, null, (a, _) => Drafts(h, a), _ => id, c => SaveSet(c),
            (d, a, _, key, ct) => ReadSet(h, d, a, key, ct))).WithName("EmissionFactorSetSave").Accepts<EmissionFactorSetSaveCommand>("application/json").Produces<EmissionFactorSetDto>().Produces<RiskFailure>(422);
        g.MapPost("/factor-sets/{id:guid}/steps", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<EmissionStepCommand>(h, db, "EmissionFactorSetStep", FactorCommand, false, id, null,
            (a, _) => Drafts(h, a) || Approves(h, a), _ => id, c => StepSet(c, h), (d, a, _, key, ct) => ReadSet(h, d, a, key, ct)))
            .WithName("EmissionFactorSetStep").Accepts<EmissionStepCommand>("application/json").Produces<EmissionFactorSetDto>().Produces<RiskFailure>(422);

        g.MapGet("/reports", Reports).WithName("EmissionReportList").Produces<OperationFleetPage<EmissionReportRow>>();
        g.MapGet("/reports/{id:guid}", ReportDetail).WithName("EmissionReportRead").Produces<EmissionReportDto>();
        g.MapPost("/reports", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<EmissionReportCreateCommand>(h, db, "EmissionReportCreate", ReportCommand, true, null, null, (a, v) => Authors(h, a, v!.Value), c => c.Id, CreateReport,
            (d, a, v, id, ct) => ReadReport(h, d, a, v!.Value, id, ct))).WithName("EmissionReportCreate").Accepts<EmissionReportCreateCommand>("application/json").Produces<EmissionReportDto>().Produces<RiskFailure>(422);
        g.MapPut("/reports/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<EmissionReportSaveCommand>(h, db, "EmissionReportSave", ReportCommand, true, id, null, (a, v) => Authors(h, a, v!.Value), _ => id, SaveReport,
            (d, a, v, key, ct) => ReadReport(h, d, a, v!.Value, key, ct))).WithName("EmissionReportSave").Accepts<EmissionReportSaveCommand>("application/json").Produces<EmissionReportDto>().Produces<RiskFailure>(422);
        g.MapPost("/reports/{id:guid}/steps", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<EmissionStepCommand>(h, db, "EmissionReportStep", ReportCommand, true, id, null,
            (a, v) => Authors(h, a, v!.Value) || Verifies(h, a), _ => id, c => StepReport(c, h), (d, a, v, key, ct) => ReadReport(h, d, a, v!.Value, key, ct)))
            .WithName("EmissionReportStep").Accepts<EmissionStepCommand>("application/json").Produces<EmissionReportDto>().Produces<RiskFailure>(422);

        g.MapGet("/vessels/{vesselId:guid}/summary", Summary).WithName("EmissionSummaryRead").Produces<EmissionSummaryDto>();
        g.MapGet("/vessels/{vesselId:guid}/cost-scenario", Scenario).WithName("EmissionCostScenarioRead").Produces<EmissionScenarioDto>();
        g.MapGet("/vessels/{vesselId:guid}/waste-balance", Waste).WithName("WasteBalanceRead").Produces<WasteBalanceDto>();
    }

    // ---- Rights ------------------------------------------------------------------------------------------------------------------------------
    private static bool Has(TrustedActor? a, string permission) => a?.CanRead == true && a.Permissions.Contains(permission);
    internal static bool ReadsFactors(TrustedActor? a) => Has(a, EmissionFactorPolicy.ReadPermission);
    private static bool Drafts(HttpContext h, TrustedActor? a) => ReadsFactors(a) && a!.HasWriteAttribution && Has(a, EmissionFactorPolicy.DraftPermission) && CertificateRenewalEndpoints.Human(h, a);
    private static bool Approves(HttpContext h, TrustedActor? a) => ReadsFactors(a) && a!.HasWriteAttribution && Has(a, EmissionFactorPolicy.ApprovePermission) && CertificateRenewalEndpoints.Human(h, a);
    internal static bool ReadsReports(TrustedActor? a) => Has(a, EmissionReportPolicy.ReadPermission);
    private static bool Writes(TrustedActor? a, Guid vessel) => ReadsReports(a) && a!.HasWriteAttribution && a.CanEditVessel(vessel) && Has(a, EmissionReportPolicy.WritePermission);
    // A fuel report is written and verified by human memberships; an AI or service account does neither.
    private static bool Authors(HttpContext h, TrustedActor? a, Guid vessel) => Writes(a, vessel) && CertificateRenewalEndpoints.Human(h, a!);
    private static bool Verifies(HttpContext h, TrustedActor? a) => ReadsReports(a) && a!.HasWriteAttribution && Has(a, EmissionReportPolicy.VerifyPermission) && CertificateRenewalEndpoints.Human(h, a);

    private static string Hash(Guid id, string json) => EmissionRecords.Hash(id, json);
    // NP-05 QA: who decides is compared as a PERSON through approved account-person links (EmissionSecondPerson); the database trigger repeats it.
    internal static async Task<string?> SecondPerson(PoseidonDbContext db, Guid decider, IEnumerable<Guid> writers, CancellationToken ct)
    {
        var authors = writers.Distinct().ToArray(); var ids = authors.Append(decider).Distinct().ToArray();
        var links = await db.HrPersonAccounts.AsNoTracking().Where(l => ids.Contains(l.AccountId) && l.ApprovedBy != null).Select(l => new { l.AccountId, l.PersonId, l.State }).ToArrayAsync(ct);
        var persons = links.ToLookup(l => l.AccountId, l => l.PersonId);
        return EmissionSecondPerson.Check(decider, links.Any(l => l.AccountId == decider && l.State == "Active"), [.. persons[decider].Distinct()], authors.ToDictionary(w => w, w => persons[w].Distinct().ToArray()));
    }
    private static RiskOutcome PersonRefusal(string code) => RiskOutcome.Fail(code == EmissionSecondPerson.Same ? 403 : 409, code);
    private static T Read<T>(string json) where T : class => JsonSerializer.Deserialize<T>(json, RiskCommands.Json) ?? throw new InvalidDataException("emission_record_unavailable");

    // ---- Factor sets -------------------------------------------------------------------------------------------------------------------------
    private static async Task<IResult> Sets(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var a = RiskCommands.Actor(h);
        if (!ReadsFactors(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, FactorRead, 403, "permission_denied");
        if (h.Request.Query.Count != 0) return await RiskCommands.Fail(h, FactorRead, 400, "invalid_query");
        var rows = await db.EmissionFactorSets.AsNoTracking().OrderBy(s => s.Kind).ThenByDescending(s => s.Number).Take(MaxList).ToArrayAsync(h.RequestAborted);
        var drafts = Drafts(h, a);
        var items = rows.Select(s => { var c = Read<EmissionFactorContent>(s.ContentJson); return new EmissionFactorSetRow(s.Id, s.Kind, s.Number, s.State, s.Version, c.Title, EmissionFactorPolicy.Missing(s.Kind, c).Length, s.ApprovedAt, s.SavedAt, drafts && s.State == EmissionFactorPolicy.Draft); }).ToArray();
        await RiskCommands.Audit(h, FactorRead, "Success");
        return Results.Json(new EmissionFactorSetsDto(items, drafts, Approves(h, a)), RiskCommands.Json);
    }
    private static async Task<IResult> Proposals(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var a = RiskCommands.Actor(h);
        if (!ReadsFactors(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, FactorRead, 403, "permission_denied");
        if (h.Request.Query.Count != 0) return await RiskCommands.Fail(h, FactorRead, 400, "invalid_query");
        await RiskCommands.Audit(h, FactorRead, "Success");
        return Results.Json(EmissionFactorPolicy.Kinds.Select(k => new EmissionFactorProposalDto(k, EmissionFactorPolicy.Proposal(k))).ToArray(), RiskCommands.Json);
    }
    private static async Task<IResult> SetDetail(Guid id, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var a = RiskCommands.Actor(h);
        if (!ReadsFactors(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, FactorRead, 403, "permission_denied", id);
        if (h.Request.Query.Count != 0) return await RiskCommands.Fail(h, FactorRead, 400, "invalid_query", id);
        if (await ReadSet(h, db, a, id, h.RequestAborted) is not { } dto) return await RiskCommands.Fail(h, FactorRead, 404, "resource_not_found", id);
        await RiskCommands.Audit(h, FactorRead, "Success", id);
        return Results.Json(dto, RiskCommands.Json);
    }
    private static async Task<object?> ReadSet(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid id, CancellationToken ct)
    {
        if (!ReadsFactors(a)) return null;
        var s = await db.EmissionFactorSets.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct); if (s == null) return null;
        var c = Read<EmissionFactorContent>(s.ContentJson); var authors = RiskCommands.AuthorIds(s.AuthorsJson);
        var steps = new List<string>();
        if (s.State == EmissionFactorPolicy.Draft && Approves(h, a) && await SecondPerson(db, a.Id, authors, ct) == null) steps.Add(EmissionFactorPolicy.Approve);
        if (s.State is EmissionFactorPolicy.Draft && Drafts(h, a) || s.State == EmissionFactorPolicy.Approved && Approves(h, a)) steps.Add(EmissionFactorPolicy.Withdraw);
        var history = await db.EmissionFactorSetRevisions.AsNoTracking().Where(r => r.SetId == id).OrderByDescending(r => r.Revision).Take(200)
            .Select(r => new EmissionHistoryDto(r.Revision, r.Action, r.State, r.ActorId, r.Reason, r.SavedAt)).ToArrayAsync(ct);
        return new EmissionFactorSetDto(s.Id, s.Kind, s.Number, s.State, s.Version, s.Revision, c, EmissionFactorPolicy.Invalid(s.Kind, c), EmissionFactorPolicy.Missing(s.Kind, c), [.. steps],
            s.State == EmissionFactorPolicy.Draft && Drafts(h, a), s.CreatedBy, s.CreatedAt, s.SavedAt, s.ApprovedBy, s.ApprovedAt, history);
    }
    private static void Record(PoseidonDbContext db, EmissionFactorSet s, string action, Guid actor, string? reason, DateTimeOffset now) => db.EmissionFactorSetRevisions.Add(new()
    { TenantId = s.TenantId, SetId = s.Id, Revision = s.Revision, State = s.State, Action = action, ContentJson = s.ContentJson, Hash = s.Hash, ActorId = actor, Reason = reason, SavedAt = now });
    private static RiskOutcome Refuse(string[] invalid) => RiskOutcome.Invalid(invalid.ToDictionary(k => k, _ => new[] { "invalid_value" }, StringComparer.Ordinal));

    private static async Task<RiskOutcome> CreateSet(RiskContext<EmissionFactorSetCreateCommand> c)
    {
        var cmd = c.Command; if (cmd.Id == Guid.Empty || !EmissionFactorPolicy.Kinds.Contains(cmd.Kind)) return RiskOutcome.Fail(400, "invalid_request");
        if (EmissionFactorPolicy.Invalid(cmd.Kind, cmd.Content) is { Length: > 0 } invalid) return Refuse(invalid);
        if (await c.Db.EmissionFactorSets.AnyAsync(s => s.Id == cmd.Id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        // A second open draft of the same kind would hide the first one.
        if (await c.Db.EmissionFactorSets.AnyAsync(s => s.Kind == cmd.Kind && s.State == EmissionFactorPolicy.Draft, c.Ct)) return RiskOutcome.Fail(409, "emission_factor_draft_exists");
        var number = (await c.Db.EmissionFactorSets.Where(s => s.Kind == cmd.Kind).MaxAsync(s => (int?)s.Number, c.Ct) ?? 0) + 1;
        var json = JsonSerializer.Serialize(cmd.Content, RiskCommands.Json);
        var row = new EmissionFactorSet { TenantId = c.Actor.TenantId, Id = cmd.Id, Kind = cmd.Kind, Number = number, ContentJson = json, Hash = Hash(cmd.Id, json), AuthorsJson = RiskCommands.WithAuthor("[]", c.Actor.Id),
            CreatedBy = c.Actor.Id, CreatedAt = c.Now, SavedAt = c.Now };
        c.Db.EmissionFactorSets.Add(row); Record(c.Db, row, "CREATE", c.Actor.Id, null, c.Now);
        await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(row.Id, row.Revision);
    }
    private static async Task<RiskOutcome> SaveSet(RiskContext<EmissionFactorSetSaveCommand> c)
    {
        var row = await c.Db.EmissionFactorSets.SingleOrDefaultAsync(s => s.Id == c.RouteId, c.Ct); if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (EmissionFactorPolicy.Invalid(row.Kind, c.Command.Content) is { Length: > 0 } invalid) return Refuse(invalid);
        if (row.Version != c.Command.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (row.State != EmissionFactorPolicy.Draft) return RiskOutcome.Fail(409, "invalid_state");
        row.ContentJson = JsonSerializer.Serialize(c.Command.Content, RiskCommands.Json); row.Hash = Hash(row.Id, row.ContentJson); row.AuthorsJson = RiskCommands.WithAuthor(row.AuthorsJson, c.Actor.Id);
        row.Revision++; row.SavedAt = c.Now; Record(c.Db, row, "SAVE", c.Actor.Id, null, c.Now);
        await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(row.Id, row.Revision);
    }
    private static async Task<RiskOutcome> StepSet(RiskContext<EmissionStepCommand> c, HttpContext h)
    {
        var cmd = c.Command; var row = await c.Db.EmissionFactorSets.SingleOrDefaultAsync(s => s.Id == c.RouteId, c.Ct); if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (!EmissionFactorPolicy.Steps.Contains(cmd.Action)) return RiskOutcome.Fail(400, "invalid_request");
        if (row.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        // An approval, and the withdrawal of an approved set, need the approval right; a draft is withdrawn by a drafter.
        var right = cmd.Action == EmissionFactorPolicy.Approve || row.State == EmissionFactorPolicy.Approved ? Approves(h, c.Actor) : Drafts(h, c.Actor);
        if (!right) return RiskOutcome.Fail(403, "permission_denied");
        var content = Read<EmissionFactorContent>(row.ContentJson);
        if (EmissionFactorPolicy.Decide(row.State, cmd.Action, cmd.Reason, c.Actor.Id, RiskCommands.AuthorIds(row.AuthorsJson), EmissionFactorPolicy.Missing(row.Kind, content)) is { } refusal)
            return refusal switch
            {
                "emission_factor_incomplete" => RiskOutcome.Fail(422, refusal, EmissionFactorPolicy.Missing(row.Kind, content)),
                "separation_of_duties" => RiskOutcome.Fail(403, refusal),
                "invalid_state" => RiskOutcome.Fail(409, refusal),
                _ => RiskOutcome.Fail(400, refusal)
            };
        if (cmd.Action == EmissionFactorPolicy.Approve)
        {
            if (await SecondPerson(c.Db, c.Actor.Id, RiskCommands.AuthorIds(row.AuthorsJson), c.Ct) is { } person) return PersonRefusal(person);
            // The approved set of the kind gives way; it stays readable, and a figure computed with it names its number.
            var current = await c.Db.EmissionFactorSets.SingleOrDefaultAsync(s => s.Kind == row.Kind && s.State == EmissionFactorPolicy.Approved, c.Ct);
            if (current != null)
            {
                current.State = EmissionFactorPolicy.Superseded; current.Revision++; current.SavedAt = c.Now; Record(c.Db, current, "SUPERSEDE", c.Actor.Id, null, c.Now);
                await c.Db.SaveChangesAsync(c.Ct);
            }
            row.State = EmissionFactorPolicy.Approved; row.ApprovedBy = c.Actor.Id; row.ApprovedAt = c.Now;
        }
        else row.State = EmissionFactorPolicy.Withdrawn;
        row.Revision++; row.SavedAt = c.Now; Record(c.Db, row, cmd.Action, c.Actor.Id, cmd.Reason, c.Now);
        await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(row.Id, row.Revision);
    }

    // ---- Fuel reports ------------------------------------------------------------------------------------------------------------------------
    private static async Task<IResult> Reports(HttpContext h, PoseidonDbContext db)
    {
        var g = await OperationFleet.Open(h, db, ReportRead, ReadsReports, shipsOnly: false); if (g.Refusal != null) return g.Refusal; var ids = g.Reach.Ids; var ct = h.RequestAborted;
        var rows = await db.EmissionReports.AsNoTracking().Where(r => ids.Contains(r.VesselId)).OrderByDescending(r => r.StartAt).ThenByDescending(r => r.SavedAt).ThenBy(r => r.Id).Take(OperationFleet.Page + 1).ToArrayAsync(ct);
        var vessels = g.Reach.Read.ToDictionary(v => v.Id);
        var items = rows.Take(OperationFleet.Page).Select(r =>
        {
            var c = Read<EmissionReportContent>(r.ContentJson); var v = vessels[r.VesselId];
            return new EmissionReportRow(r.Id, r.VesselId, v.Code, v.Name, r.State, r.Version, r.StartAt, r.EndAt, c.Scope, c.FromPort, c.ToPort, EmissionReportPolicy.Missing(c).Length,
                EmissionReportPolicy.Editable(r.State) && Writes(g.Actor, r.VesselId), r.SavedAt);
        }).ToArray();
        return await OperationFleet.Answer(h, db, ReportRead, g, ReadsReports, items, rows.Length > OperationFleet.Page, v => Writes(g.Actor, v));
    }
    private static async Task<IResult> ReportDetail(Guid id, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var a = RiskCommands.Actor(h);
        if (!ReadsReports(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, ReportRead, 403, "permission_denied", id);
        if (!RiskCommands.Query(h, true, out var vessel)) return await RiskCommands.Fail(h, ReportRead, 400, "invalid_query", id);
        if (await ReadReport(h, db, a, vessel, id, h.RequestAborted) is not { } dto) return await RiskCommands.Fail(h, ReportRead, 404, "resource_not_found", id);
        await RiskCommands.Audit(h, ReportRead, "Success", id);
        return Results.Json(dto, RiskCommands.Json);
    }
    private static async Task<object?> ReadReport(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid vessel, Guid id, CancellationToken ct)
    {
        if (!ReadsReports(a)) return null;
        var v = await RiskCommands.Vessels(db, a, vessel).SingleOrDefaultAsync(ct); if (v == null) return null;
        var r = await db.EmissionReports.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.VesselId == vessel, ct); if (r == null) return null;
        var c = Read<EmissionReportContent>(r.ContentJson); var authors = RiskCommands.AuthorIds(r.AuthorsJson);
        var second = EmissionReportPolicy.Steps.Any(EmissionReportPolicy.ByVerifier) && Verifies(h, a) && await SecondPerson(db, a.Id, authors, ct) == null;
        var steps = EmissionReportPolicy.Steps.Where(s => EmissionReportPolicy.Next(r.State, s) != null && (EmissionReportPolicy.ByVerifier(s) ? second : Authors(h, a, vessel))).ToArray();
        var history = await db.EmissionReportRevisions.AsNoTracking().Where(x => x.ReportId == id).OrderByDescending(x => x.Revision).Take(200)
            .Select(x => new EmissionHistoryDto(x.Revision, x.Action, x.State, x.ActorId, x.Reason, x.SavedAt)).ToArrayAsync(ct);
        return new EmissionReportDto(r.Id, r.VesselId, v.Code, v.Name, r.State, r.Version, r.Revision, c, EmissionReportPolicy.Missing(c), steps, EmissionReportPolicy.Editable(r.State) && Authors(h, a, vessel),
            r.CreatedBy, r.CreatedAt, r.SavedAt, r.VerifiedBy, r.VerifiedAt, await Links(db, a, vessel, c.Records, ct), history);
    }
    // Book records of the same vessel that this reader may open; any other is shown as unavailable, never resolved across vessels.
    private static async Task<EmissionRecordLinkDto[]> Links(PoseidonDbContext db, TrustedActor a, Guid vessel, Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return [];
        var books = ShipRecordPolicy.Books;
        var found = await db.ShipRecords.AsNoTracking().Where(s => s.VesselId == vessel && ids.Contains(s.Id) && books.Contains(s.Kind)).ToDictionaryAsync(s => s.Id, ct);
        return [.. ids.Select(id => found.TryGetValue(id, out var s) && ShipRecordEndpoints.Reads(a, s.Kind) ? new EmissionRecordLinkDto(id, s.Kind, s.Category, s.State, s.OccurredAt) : new EmissionRecordLinkDto(id, null, null, "UNAVAILABLE", null))];
    }
    private static async Task<bool> LinksResolve(PoseidonDbContext db, TrustedActor a, Guid vessel, Guid[] ids, CancellationToken ct) => (await Links(db, a, vessel, ids, ct)).All(l => l.State != "UNAVAILABLE");
    private static void Record(PoseidonDbContext db, EmissionReport r, string action, Guid actor, string? reason, DateTimeOffset now) => db.EmissionReportRevisions.Add(new()
    { TenantId = r.TenantId, VesselId = r.VesselId, ReportId = r.Id, Revision = r.Revision, State = r.State, Action = action, ContentJson = r.ContentJson, Hash = r.Hash, ActorId = actor, Reason = reason, SavedAt = now });
    private static void Fill(EmissionReport r, EmissionReportContent c) { r.ContentJson = JsonSerializer.Serialize(c, RiskCommands.Json); r.Hash = Hash(r.Id, r.ContentJson); r.StartAt = c.StartAt; r.EndAt = c.EndAt; }

    private static async Task<RiskOutcome> CreateReport(RiskContext<EmissionReportCreateCommand> c)
    {
        var cmd = c.Command; var vessel = c.Vessel!.Value; if (cmd.Id == Guid.Empty) return RiskOutcome.Fail(400, "invalid_request");
        if (EmissionReportPolicy.Invalid(cmd.Content, c.Now) is { Length: > 0 } invalid) return Refuse(invalid);
        if (await c.Db.EmissionReports.AnyAsync(r => r.Id == cmd.Id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        if (!await LinksResolve(c.Db, c.Actor, vessel, cmd.Content.Records, c.Ct)) return RiskOutcome.Invalid(new() { ["records"] = ["linked_resource_unavailable"] }, 422, "linked_resource_unavailable");
        var row = new EmissionReport { TenantId = c.Actor.TenantId, VesselId = vessel, Id = cmd.Id, AuthorsJson = RiskCommands.WithAuthor("[]", c.Actor.Id), CreatedBy = c.Actor.Id, CreatedAt = c.Now, SavedAt = c.Now };
        Fill(row, cmd.Content); c.Db.EmissionReports.Add(row); Record(c.Db, row, "CREATE", c.Actor.Id, null, c.Now);
        await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(row.Id, row.Revision);
    }
    private static async Task<RiskOutcome> SaveReport(RiskContext<EmissionReportSaveCommand> c)
    {
        var vessel = c.Vessel!.Value; var row = await c.Db.EmissionReports.SingleOrDefaultAsync(r => r.Id == c.RouteId && r.VesselId == vessel, c.Ct); if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (EmissionReportPolicy.Invalid(c.Command.Content, c.Now) is { Length: > 0 } invalid) return Refuse(invalid);
        if (row.Version != c.Command.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (!EmissionReportPolicy.Editable(row.State)) return RiskOutcome.Fail(409, "invalid_state");
        // A link that was already there may stay, also when the book record later became unreadable to this person.
        var fresh = c.Command.Content.Records.Except(Read<EmissionReportContent>(row.ContentJson).Records).ToArray();
        if (!await LinksResolve(c.Db, c.Actor, vessel, fresh, c.Ct)) return RiskOutcome.Invalid(new() { ["records"] = ["linked_resource_unavailable"] }, 422, "linked_resource_unavailable");
        Fill(row, c.Command.Content); row.AuthorsJson = RiskCommands.WithAuthor(row.AuthorsJson, c.Actor.Id); row.Revision++; row.SavedAt = c.Now; Record(c.Db, row, "SAVE", c.Actor.Id, null, c.Now);
        await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(row.Id, row.Revision);
    }
    private static async Task<RiskOutcome> StepReport(RiskContext<EmissionStepCommand> c, HttpContext h)
    {
        var cmd = c.Command; var vessel = c.Vessel!.Value;
        var row = await c.Db.EmissionReports.SingleOrDefaultAsync(r => r.Id == c.RouteId && r.VesselId == vessel, c.Ct); if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (!EmissionReportPolicy.Steps.Contains(cmd.Action)) return RiskOutcome.Fail(400, "invalid_request");
        if (cmd.Reason != null && !RiskPolicy.Reason(cmd.Reason) || EmissionReportPolicy.NeedsReason(cmd.Action) && cmd.Reason == null) return RiskOutcome.Fail(400, "invalid_reason");
        if (row.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (EmissionReportPolicy.Next(row.State, cmd.Action) is not { } next) return RiskOutcome.Fail(409, "invalid_state");
        if (EmissionReportPolicy.ByVerifier(cmd.Action))
        {
            if (!Verifies(h, c.Actor)) return RiskOutcome.Fail(403, "permission_denied");
            if (await SecondPerson(c.Db, c.Actor.Id, RiskCommands.AuthorIds(row.AuthorsJson), c.Ct) is { } person) return PersonRefusal(person);
        }
        else if (!Authors(h, c.Actor, vessel)) return RiskOutcome.Fail(403, "permission_denied");
        var content = Read<EmissionReportContent>(row.ContentJson);
        if (cmd.Action == EmissionReportPolicy.Submit)
        {
            if (EmissionReportPolicy.Missing(content) is { Length: > 0 } missing) return RiskOutcome.Fail(422, "emission_report_incomplete", missing);
            if (EmissionReportPolicy.Invalid(content, c.Now) is { Length: > 0 } invalid) return Refuse(invalid);
            // Two counted reports of one vessel never cover the same time: the figures would count the fuel twice.
            var counted = EmissionReportPolicy.Counted;
            if (await c.Db.EmissionReports.AnyAsync(r => r.VesselId == vessel && r.Id != row.Id && counted.Contains(r.State) && r.StartAt < content.EndAt && r.EndAt > content.StartAt, c.Ct))
                return RiskOutcome.Fail(409, "emission_report_overlap");
        }
        row.State = next;
        if (next == EmissionReportPolicy.Verified) { row.VerifiedBy = c.Actor.Id; row.VerifiedAt = c.Now; } else { row.VerifiedBy = null; row.VerifiedAt = null; }
        if (cmd.Action is EmissionReportPolicy.Submit or EmissionReportPolicy.Recall) row.AuthorsJson = RiskCommands.WithAuthor(row.AuthorsJson, c.Actor.Id);
        row.Revision++; row.SavedAt = c.Now; Record(c.Db, row, cmd.Action, c.Actor.Id, cmd.Reason, c.Now);
        await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(row.Id, row.Revision);
    }

    // ---- Figures -----------------------------------------------------------------------------------------------------------------------------
    private static async Task<(TrustedActor? Actor, Vessel? Vessel, IResult? Refusal)> OpenVessel(HttpContext h, PoseidonDbContext db, Guid vesselId, string[] keys)
    {
        h.Response.Headers.CacheControl = "no-store"; var a = RiskCommands.Actor(h);
        if (!ReadsReports(a) || db.TenantId != a!.TenantId) return (null, null, await RiskCommands.Fail(h, ReportRead, 403, "permission_denied", vesselId));
        if (h.Request.Query.Any(q => q.Value.Count != 1 || !keys.Contains(q.Key))) return (null, null, await RiskCommands.Fail(h, ReportRead, 400, "invalid_query", vesselId));
        var vessel = await RiskCommands.Vessels(db, a, vesselId).SingleOrDefaultAsync(h.RequestAborted);
        return vessel == null ? (null, null, await RiskCommands.Fail(h, ReportRead, 404, "resource_not_found", vesselId)) : (a, vessel, null);
    }
    private static decimal? Number(ContextFact f) => f.Knowledge is "Known" or "Unverified" && f.Value.ValueKind == JsonValueKind.String && decimal.TryParse(f.Value.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d :
        f.Knowledge is "Known" or "Unverified" && f.Value.ValueKind == JsonValueKind.Number ? f.Value.GetDecimal() : null;

    // The year as the figures read it: the declared facts, the approved set of every kind and the counted reports.
    private sealed record YearInput(EmissionVesselFacts Declared, string? ShipType, string TypeKnowledge, string GtKnowledge, Dictionary<string, EmissionFactorSet> Approved,
        EmissionReport[] Reports, EmissionLeg[] Legs, EmissionReportPolicy.Coverage Coverage)
    {
        public EmissionFactorContent? Set(string kind) => Approved.TryGetValue(kind, out var s) ? Read<EmissionFactorContent>(s.ContentJson) : null;
    }

    private static async Task<YearInput> LoadYear(PoseidonDbContext db, Vessel vessel, int year, DateTimeOffset now, CancellationToken ct)
    {
        var (_, resolved) = await ApplicabilityContextResolver.Resolve(db, vessel, now, ct);
        var facts = EmissionApplicability.Facts(resolved, vessel.GrossTonnage, vessel.Version.ToString(CultureInfo.InvariantCulture));
        var type = facts["vessel.type"]; var gt = facts["vessel.gt"];
        var shipType = type.Knowledge is "Known" or "Unverified" && type.Value.ValueKind == JsonValueKind.String ? type.Value.GetString() : null;
        var declared = new EmissionVesselFacts(vessel.Kind == VesselKind.Tug ? "TUG" : "SHIP", shipType, Number(gt), vessel.Deadweight);
        // The approved set of every kind; no approval, no number.
        var approved = await db.EmissionFactorSets.AsNoTracking().Where(s => s.State == EmissionFactorPolicy.Approved).ToDictionaryAsync(s => s.Kind, ct);
        var from = new DateTimeOffset(year, 1, 1, 0, 0, 0, TimeSpan.Zero); var end = from.AddYears(1);
        var reports = await db.EmissionReports.AsNoTracking().Where(r => r.VesselId == vessel.Id && r.StartAt < end && (r.EndAt == null || r.EndAt > from)).ToArrayAsync(ct);
        var counted = reports.Where(r => EmissionReportPolicy.Counted.Contains(r.State) && r.StartAt != null && r.EndAt != null).ToArray();
        var legs = counted.Select(r => EmissionReportPolicy.Leg(r.Id, r.State, Read<EmissionReportContent>(r.ContentJson))).ToArray();
        return new(declared, shipType, type.Knowledge, gt.Knowledge, approved, reports, legs, EmissionReportPolicy.Covered(year, legs, now));
    }

    private static bool Year(HttpContext h, DateTimeOffset now, out int year)
    {
        year = now.Year;
        return !h.Request.Query.TryGetValue("year", out var y) || int.TryParse(y[0], NumberStyles.None, CultureInfo.InvariantCulture, out year) && year >= 2019 && year <= now.Year;
    }

    private static async Task<IResult> Summary(Guid vesselId, HttpContext h, PoseidonDbContext db)
    {
        var (a, vessel, refusal) = await OpenVessel(h, db, vesselId, ["year"]); if (refusal != null) return refusal; var ct = h.RequestAborted; var now = RiskCommands.Now(h);
        if (!Year(h, now, out var year)) return await RiskCommands.Fail(h, ReportRead, 400, "invalid_query", vesselId);
        var y = await LoadYear(db, vessel!, year, now, ct);
        var (declared, legs, coverage, reports, approved) = (y.Declared, y.Legs, y.Coverage, y.Reports, y.Approved);
        var figures = EmissionCalculations.Year(declared, year, legs, coverage, y.Set(EmissionFactorPolicy.Fuel), y.Set(EmissionFactorPolicy.CiiReference), y.Set(EmissionFactorPolicy.CiiReduction),
            y.Set(EmissionFactorPolicy.Ets), y.Set(EmissionFactorPolicy.FuelEu));
        var dto = new EmissionSummaryDto(vessel!.Id, vessel.Code, vessel.Name, year, now,
            new(declared.Kind, y.ShipType, y.TypeKnowledge, declared.GrossTonnage, y.GtKnowledge, vessel.Deadweight),
            new(coverage.From, coverage.CoveredUntil, coverage.FullYear, [.. coverage.Gaps.Select(x => new EmissionGapDto(x.From, x.To))], legs.Length, legs.Count(l => !l.Verified),
                reports.Count(r => EmissionReportPolicy.Editable(r.State)), coverage.Finished, coverage.Tail is { } tail ? new EmissionGapDto(tail.From, tail.To) : null),
            [.. EmissionFactorPolicy.Kinds.Select(k => approved.TryGetValue(k, out var s) ? new EmissionSetRefDto(k, s.Id, s.Number, s.ApprovedAt) : new EmissionSetRefDto(k, null, null, null))],
            figures.Totals, figures.Cii, figures.Eeoi, figures.Ets, figures.FuelEu, Limits, figures.Finality, figures.FinalityReasons);
        await RiskCommands.Audit(h, ReportRead, "Success", vesselId);
        return Results.Json(dto, RiskCommands.Json);
    }

    // RAD-013 / RAD-014: what the year costs by the approved sets and an assumed EUA price, what a fuel switch would change, and how a contract share
    // splits it. Read only: nothing is stored, the price and the shares are the reader's assumptions and the answer says so.
    private static async Task<IResult> Scenario(Guid vesselId, HttpContext h, PoseidonDbContext db)
    {
        var (a, vessel, refusal) = await OpenVessel(h, db, vesselId, ["year", "switches", "euaPrice", "chartererEts", "chartererFuelEu"]); if (refusal != null) return refusal;
        var ct = h.RequestAborted; var now = RiskCommands.Now(h);
        if (!Year(h, now, out var year)) return await RiskCommands.Fail(h, ReportRead, 400, "invalid_query", vesselId);
        string? Q(string key) => h.Request.Query.TryGetValue(key, out var v) ? v[0] : null;
        var (input, invalid) = EmissionScenarios.Parse(Q("switches"), Q("euaPrice"), Q("chartererEts"), Q("chartererFuelEu"));
        if (invalid.Length > 0) return await RiskCommands.Fail(h, ReportRead, 400, "invalid_query", vesselId);
        var y = await LoadYear(db, vessel!, year, now, ct);
        var result = EmissionScenarios.Run(y.Declared, year, y.Legs, y.Coverage, y.Set(EmissionFactorPolicy.Fuel), y.Set(EmissionFactorPolicy.CiiReference), y.Set(EmissionFactorPolicy.CiiReduction),
            y.Set(EmissionFactorPolicy.Ets), y.Set(EmissionFactorPolicy.FuelEu), input);
        var finality = EmissionCalculations.Year(y.Declared, year, y.Legs, y.Coverage, null, null, null, null, null);
        var dto = new EmissionScenarioDto(vessel!.Id, vessel.Code, vessel.Name, year, now, input, result.Baseline, result.Scenario, result.Delta, result.BaselineAllocation, result.ScenarioAllocation,
            result.Hints, result.Assumptions, [.. Limits, .. ScenarioLimits], finality.Finality, finality.FinalityReasons);
        await RiskCommands.Audit(h, ReportRead, "Success", vesselId);
        return Results.Json(dto, RiskCommands.Json);
    }

    private static async Task<IResult> Waste(Guid vesselId, HttpContext h, PoseidonDbContext db)
    {
        var (a, vessel, refusal) = await OpenVessel(h, db, vesselId, ["from", "to"]); if (refusal != null) return refusal; var ct = h.RequestAborted; var now = RiskCommands.Now(h);
        static bool Day(string? s, out DateTimeOffset at)
        {
            at = default; if (!DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) || d.Year < 2000) return false;
            at = new(d.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero); return true;
        }
        var from = new DateTimeOffset(now.Year, 1, 1, 0, 0, 0, TimeSpan.Zero); var to = now;
        if (h.Request.Query.TryGetValue("from", out var f) && !Day(f[0], out from) || h.Request.Query.TryGetValue("to", out var t) && !Day(t[0], out to)) return await RiskCommands.Fail(h, ReportRead, 400, "invalid_query", vesselId);
        if (h.Request.Query.ContainsKey("to")) to = to.AddDays(1);
        if (to <= from || to - from > TimeSpan.FromDays(366 * 5 + 1)) return await RiskCommands.Fail(h, ReportRead, 400, "invalid_query", vesselId);
        string[] kinds = [.. new[] { ShipRecordPolicy.OilOne, ShipRecordPolicy.OilTwo, ShipRecordPolicy.Garbage, ShipRecordPolicy.Other }.Where(k => ShipRecordEndpoints.Reads(a, k))];
        var rows = await db.ShipRecords.AsNoTracking().Where(s => s.VesselId == vesselId && kinds.Contains(s.Kind) && s.OccurredAt <= to).ToArrayAsync(ct);
        var acceptedIds = rows.Where(s => s.AcceptedRevision != null && s.State != ShipRecordPolicy.Verified).Select(s => s.Id).ToArray();
        var accepted = (await db.ShipRecordRevisions.AsNoTracking().Where(r => acceptedIds.Contains(r.RecordId)).Select(r => new { r.RecordId, r.Revision, r.ContentJson }).ToArrayAsync(ct))
            .Where(r => rows.Any(s => s.Id == r.RecordId && s.AcceptedRevision == r.Revision)).ToDictionary(r => r.RecordId, r => r.ContentJson);
        var entries = new List<WasteEntry>(); var pending = 0;
        foreach (var s in rows)
        {
            // The verified version counts; a submitted or inconclusive one counts as not yet verified; a draft, a withdrawn or a retracted one does not count.
            // While a correction is open the verified version stays in force (62.02 paragraph:264).
            string? json = s.State == ShipRecordPolicy.Verified ? s.ContentJson : s.State == ShipRecordPolicy.Retracted ? null : accepted.GetValueOrDefault(s.Id) ??
                (s.State is ShipRecordPolicy.Submitted or ShipRecordPolicy.Inconclusive ? s.ContentJson : null);
            if (json == null) { if (s.State is ShipRecordPolicy.Draft or ShipRecordPolicy.Returned && s.OccurredAt > from) pending++; continue; }
            var c = ShipRecordPolicy.Read(json); if (ShipRecordPolicy.OccurredAt(s.Kind, c) is not { } at) continue;
            string? Known(string key) => c.Fields.GetValueOrDefault(key) is { State: "Known", Value: { } v } ? v : null;
            entries.Add(new(s.Id, s.Kind, Known("operation"), Known("disposal_route"), at, s.State == ShipRecordPolicy.Verified || accepted.ContainsKey(s.Id), c.Amounts));
        }
        var balance = WasteBalancePolicy.Balance(entries, from, to, pending);
        var registry = DailyOperationsEndpoints.References(h); var links = new DailyReferenceContext(db, a!, vesselId, ShipRecordPolicy.OilOne, now); var reader = registry.For(ShipRecordPolicy.OilOne, ShipRecordPolicy.TankField);
        var tanks = new List<WasteTankDto>();
        foreach (var x in balance.Tanks)
        {
            var label = reader != null && reader.Available(a!) && DailyReferencePin.TryParse(x.TankId + "@1", out var pin) && pin.Source == reader.Source ? await reader.Label(links, pin, ct) : null;
            tanks.Add(new(x.TankId, label ?? "NAME NOT VISIBLE", x.Opening, x.Closing, x.Landed, x.Incinerated, x.Transferred, x.Discharged, x.Other, x.Generated, x.Verified, x.Records));
        }
        var used = balance.Tanks.SelectMany(x => x.Records).Concat(balance.Epi.SelectMany(e => e.Records)).Distinct().ToHashSet();
        var records = rows.Where(s => used.Contains(s.Id)).OrderBy(s => s.OccurredAt).Select(s => new EmissionRecordLinkDto(s.Id, s.Kind, s.Category, s.State, s.OccurredAt)).ToArray();
        await RiskCommands.Audit(h, ReportRead, "Success", vesselId);
        var unsounded = balance.SoundingGaps.Select(g => new WasteSoundingGapDto(g.TankId, tanks.FirstOrDefault(t => t.TankId == g.TankId)?.Label ?? "NAME NOT VISIBLE", g.Missing)).ToArray();
        return Results.Json(new WasteBalanceDto(vessel!.Id, vessel.Code, vessel.Name, from, to, [.. tanks], balance.Epi, records, balance.Pending, unsounded), RiskCommands.Json);
    }
}
