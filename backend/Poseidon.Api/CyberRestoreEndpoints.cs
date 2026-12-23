using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;
using static Poseidon.Api.CrewComplianceEndpoints;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CyberRestoreCommand([property: JsonRequired] Guid Id, [property: JsonRequired] Guid AssetId, [property: JsonRequired] CyberRestoreContent Content);
// The company list of required controls with the targets a restore test is compared with.
public sealed record CyberRequiredListDto(CompanyRuleRefDto Rule, int RecoveryMinutes, int DataLossMinutes, int PeriodMonths)
{
    internal static CyberRequiredListDto? From(CompanyRule? rule) => CompanyRuleEndpoints.Ref(rule) is { } shown && CompanyRuleEndpoints.Content(rule!) is { RecoveryMinutes: { } recovery, DataLossMinutes: { } loss, PeriodMonths: { } months }
        ? new(shown, recovery, loss, months) : null;
}
// Outcome is computed at every read with the list of today: PASS, FAIL or UNKNOWN.
public sealed record CyberRestoreDto(Guid Id, Guid AssetId, string State, string Outcome, CyberRestoreContent Content, double RecoveryMinutes, double? DataLossMinutes, bool RecordedByYou, DateTimeOffset RecordedAt,
    string? VerifyReason, DateTimeOffset? VerifiedAt, uint Version);
public sealed record CyberRestoreList(Guid VesselId, CyberRestoreDto[] Items, bool Truncated, CyberAssetOption[] Assets, CyberRequiredListDto? Required, bool CanWrite, bool CanReview);

// CYP-006. A restore test happened outside this product. A person declares its times and results, another person checks them.
public static class CyberRestoreEndpoints
{
    private const string ReadAction = "CyberControlRead", WriteAction = "CyberControlCommand";

    public static void MapCyberRestoreTests(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/vessels/{vessel:guid}/cyber-restore-tests").RequireAuthorization("DirectoryRead");
        g.MapGet("", (Guid vessel, HttpContext h, PoseidonDbContext db) => List(vessel, h, db)).WithName("CyberRestoreTestList").Produces<CyberRestoreList>();
        g.MapPost("", (Guid vessel, HttpContext h, PoseidonDbContext db) => Record(vessel, h, db)).WithName("CyberRestoreTestRecord").Accepts<CyberRestoreCommand>("application/json").Produces<CrewCommandOutcome>();
        g.MapPost("/{id:guid}/review", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => Review(vessel, id, h, db))
            .WithName("CyberRestoreTestReview").Accepts<CyberStateCommand>("application/json").Produces<CrewCommandOutcome>();
    }

    internal static bool Writes(HttpContext h, TrustedActor? a, Guid vessel) => CyberAccess.ReadsControls(a) && a!.HasWriteAttribution && CertificateRenewalEndpoints.Human(h, a) && a.Permissions.Contains(CyberControlPolicy.WritePermission) && a.CanEditVessel(vessel);
    private static bool Reviews(HttpContext h, TrustedActor? a) => CyberAccess.ReadsControls(a) && a!.HasWriteAttribution && CertificateRenewalEndpoints.Human(h, a) && a.Permissions.Contains(CyberControlPolicy.ApprovePermission);
    internal static CyberRestoreContent Content(CyberRestoreTest t) => JsonSerializer.Deserialize<CyberRestoreContent>(t.ContentJson, Json)!;

    private static async Task<IResult> List(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        var ct = h.RequestAborted; var actor = Actor(h); var now = Now(h);
        if (await CyberAccess.Denied(h, db, ReadAction, vessel, CyberAccess.ReadsControls(actor)) is { } denied) return denied;
        var rows = await db.CyberRestoreTests.AsNoTracking().Where(t => t.VesselId == vessel).OrderByDescending(t => t.CompletedAt).ThenBy(t => t.Id).Take(CyberAccess.Limit + 1).ToArrayAsync(ct);
        var assets = await CyberAccess.Assets(db, vessel, ct); var required = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.CyberControls, ct);
        var targets = CyberReadinessPolicy.From(required == null ? null : CompanyRuleEndpoints.Content(required), required?.ApprovedAt)?.Targets;
        await Audit(h, ReadAction, "Success", vessel);
        return Results.Ok(new CyberRestoreList(vessel, rows.Take(CyberAccess.Limit).Select(t => { var c = Content(t);
            return new CyberRestoreDto(t.Id, t.AssetId, t.State, CyberRestorePolicy.Outcome(t.State, c, targets, now), c, CyberRestorePolicy.RecoveryMinutes(c), CyberRestorePolicy.DataLossMinutes(c), t.ActorId == actor!.Id, t.RecordedAt,
                t.VerifyReason, t.VerifiedAt, t.Version); }).ToArray(), rows.Length > CyberAccess.Limit, assets, CyberRequiredListDto.From(required), Writes(h, actor, vessel), Reviews(h, actor)));
    }

    private static bool Valid(CyberRestoreContent? c, DateTimeOffset now) => c != null && Text(c.Summary, 2000, true) && c.Summary.Trim().Length >= 10 && VoyageAccess.Utc(c.BackupCapturedAt, c.FailureAt, c.StartedAt, c.CompletedAt, c.DataRestoredThrough) &&
        Text(c.DataUnknownReason, 1000, false) && CyberRestorePolicy.Integrities.Contains(c.Integrity) && CyberRestorePolicy.Coverages.Contains(c.Coverage) && CyberRestorePolicy.Times(c, now);

    private static Task<IResult> Record(Guid vessel, HttpContext h, PoseidonDbContext db) =>
        Command<CyberRestoreCommand>(h, db, WriteAction, "CyberRestoreTestRecord", vessel, a => Writes(h, a, vessel), new { }, c => c.Id != Guid.Empty && c.AssetId != Guid.Empty && Valid(c.Content, Now(h)),
            async (actor, command) => {
                var ct = h.RequestAborted;
                if (CyberTextPolicy.Refusal(command.Content.Summary, command.Content.DataUnknownReason) is { } refused) return new(await Fail(h, WriteAction, 422, refused));
                if (await db.CyberRestoreTests.AnyAsync(t => t.Id == command.Id, ct)) return new(await Fail(h, WriteAction, 409, "version_conflict"));
                if (!await CyberAccess.Linkable(db, vessel, [command.AssetId], [], ct)) return new(await Fail(h, WriteAction, 400, "linked_resource_unavailable"));
                var row = new CyberRestoreTest { TenantId = actor.TenantId, Id = command.Id, VesselId = vessel, AssetId = command.AssetId, CompletedAt = command.Content.CompletedAt, ContentJson = JsonSerializer.Serialize(command.Content, Json),
                    ActorId = actor.Id, RecordedAt = Now(h) };
                db.CyberRestoreTests.Add(row);
                await db.SaveChangesAsync(ct);
                return new(null, row.Id, row.Revision, row.Version);
            });

    private static Task<IResult> Review(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) =>
        Command<CyberStateCommand>(h, db, WriteAction, "CyberRestoreTestReview", vessel, a => Reviews(h, a), new { id }, c => CyberRestorePolicy.Decisions.Contains(c.Action) && CyberAccess.Reason(c.Reason, true),
            async (actor, command) => {
                var ct = h.RequestAborted;
                if (CyberTextPolicy.Refusal(command.Reason) is { } refused) return new(await Fail(h, WriteAction, 422, refused));
                var row = await db.CyberRestoreTests.SingleOrDefaultAsync(t => t.VesselId == vessel && t.Id == id, ct);
                if (row == null) return new(await Fail(h, WriteAction, 404, "resource_not_found"));
                if (row.Version != command.ExpectedVersion) return new(await Fail(h, WriteAction, 409, "version_conflict"));
                if (CyberRestorePolicy.Next(row.State, command.Action) is not { } next) return new(await Fail(h, WriteAction, 409, "invalid_transition"));
                if (row.ActorId == actor.Id) return new(await Fail(h, WriteAction, 403, "separation_of_duties"));
                row.State = next; row.VerifiedBy = actor.Id; row.VerifiedAt = Now(h); row.VerifyReason = command.Reason; row.Revision = checked(row.Revision + 1);
                await db.SaveChangesAsync(ct);
                return new(null, row.Id, row.Revision, row.Version);
            });
}
