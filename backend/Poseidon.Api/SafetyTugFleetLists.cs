using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// UX-SAFETY-GRID: the certificate, safety and tug pages open on the records of every vessel the reader may see, like the operation pages
// (OperationFleetLists.cs). One list per module, read only, with the read permission of the one-vessel read. CanEdit and CanCancel say
// what this reader may do with the record in its present state; the server decides every command again.

// TemporalState and the days are the declared calendar of the one-vessel read, never a statement of legal validity. State SUPERSEDED is locked.
public sealed record CertificateFleetRow(Guid Id, Guid VesselId, string VesselCode, string VesselName, long Revision, uint Version, string? TypeReference, string? CertificateNumber, string? DocumentName, string? Issuer,
    DateOnly? IssueDate, DateOnly? ExpiryDate, string TemporalState, int? DaysToExpiry, string State, string[] Blockers, string? Verification, bool VerificationCurrent, bool CanEdit, bool CanRenew, DateTimeOffset? SavedAt);
// CertificateNumber and CertificateExpiry are those of the exact certificate revision the renewal is pinned to.
public sealed record CertificateRenewalFleetRow(Guid Id, Guid VesselId, string VesselCode, string VesselName, long Revision, uint Version, Guid CertificateId, string? TypeReference, string? CertificateNumber, DateOnly? CertificateExpiry,
    string? RenewalType, DateOnly? DueDate, string State, int BlockerCount, bool CanEdit, bool CanCancel, DateTimeOffset SavedAt);
public sealed record TugDailyLogFleetRow(Guid Id, Guid VesselId, string VesselCode, string VesselName, DateOnly LogDate, string Watch, long Revision, uint Version, string State, int MissingCount, bool CanEdit, DateTimeOffset SavedAt);
public sealed record DrydockFleetRow(Guid Id, Guid VesselId, string VesselCode, string VesselName, long Revision, uint Version, string State, string? ProjectReference, string? Yard, DateOnly? PlannedStart, DateOnly? PlannedFinish,
    DateTimeOffset? ActualStart, DateTimeOffset? ActualFinish, int Items, bool CanEdit, bool CanCancel, DateTimeOffset SavedAt);
// A change led by another vessel of the reader is one row on its lead vessel. A source that could not be read whole is UNKNOWN, never empty.
public sealed record SafetyWorkFleetView(DateTimeOffset AsOf, SafetyWorkSource[] Sources, SafetyWorkRow[] Items, OperationVesselDto[] Fleet, string[] Coverage);
public sealed record SafetyFleetBarrier(Guid VesselId, string VesselCode, string VesselName, BarrierRow Barrier);
public sealed record SafetyFleetObservation(Guid VesselId, string VesselCode, string VesselName, BarrierObservation Observation);
public sealed record SafetyFleetEffectiveness(Guid VesselId, string VesselCode, string VesselName, EffectivenessRow Record);
public sealed record SafetyControlsFleetView(DateTimeOffset AsOf, string RiskState, string EventState, string DefectState, SafetyFleetBarrier[] Barriers, SafetyFleetObservation[] Unlinked, SafetyFleetEffectiveness[] Effectiveness,
    string[] NotRecorded, OperationVesselDto[] Fleet, string[] Coverage);

public static partial class CertificateEndpoints
{
    private static async Task<IResult> Fleet(HttpContext h, PoseidonDbContext db)
    {
        string? rights = null; var ct = h.RequestAborted;
        // After the read the same person must still hold exactly the rights the rows were read under (a lost file.read hides a certificate).
        bool Reads(TrustedActor? a) => CertificateReader.Read(a) && (rights == null || CertificateReader.Rights(a!) == rights);
        var g = await OperationFleet.Open(h, db, "CertificateRead", Reads, shipsOnly: false); if (g.Refusal != null) return g.Refusal;
        rights = CertificateReader.Rights(g.Actor); var ids = g.Reach.Ids; var date = DateOnly.FromDateTime(Now(h).UtcDateTime);
        // Nearest expiry first; a certificate without a declared expiry stays in the list, after the dated ones.
        var rows = await CertificateReader.VisibleIn(db, g.Actor, ids).Where(r => db.VesselCertificates.Any(c => c.Id == r.CertificateId && c.VesselId == r.VesselId && c.Revision == r.Revision))
            .OrderBy(r => r.ExpiryDate == null).ThenBy(r => r.ExpiryDate).ThenBy(r => r.CertificateId).Take(OperationFleet.Page + 1).ToArrayAsync(ct);
        var shown = rows.Take(OperationFleet.Page).Select(r => CertificateReader.Dto(r, g.Actor, date)).ToArray(); var keys = shown.Select(r => r.Id).ToArray();
        var superseded = (await db.CertificateSupersessions.AsNoTracking().Where(s => ids.Contains(s.VesselId) && keys.Contains(s.CertificateId)).Select(s => s.CertificateId).ToArrayAsync(ct)).ToHashSet();
        var items = (await CertificateAssertions.Decorate(h, db, g.Actor, shown, ct)).Select(r => {
            var vessel = g.Reach.Named(r.VesselId); var declared = r.Content.Metadata.Declaration; var locked = superseded.Contains(r.Id);
            return new CertificateFleetRow(r.Id, vessel.Id, vessel.Code, vessel.Name, r.Revision, r.Version, declared.CertificateTypeReference, declared.CertificateNumber, r.Content.DocumentName, declared.Issuer,
                declared.IssueDate, declared.ExpiryDate, r.Calendar.State, r.Calendar.DaysToDeclaredExpiry, locked ? "SUPERSEDED" : r.State, r.Blockers, r.Verification?.State, r.Verification?.Current == true,
                r.CanEdit && !locked, !locked && CertificateRenewalEndpoints.Write(g.Actor, vessel.Id), r.SavedAt);
        }).ToArray();
        return await OperationFleet.Answer(h, db, "CertificateRead", g, Reads, items, rows.Length > OperationFleet.Page, v => CertificateReader.Write(g.Actor, v));
    }
}

public static partial class CertificateRenewalEndpoints
{
    // The current renewal revisions of several vessels, each under exactly the rule Visible applies to its own vessel.
    internal static IQueryable<CertificateRenewalRevision> VisibleIn(PoseidonDbContext db, TrustedActor actor, Guid[] vessels)
    {
        var certificates = CertificateReader.VisibleIn(db, actor, vessels); var files = actor.Permissions.Contains("file.read");
        return db.CertificateRenewalRevisions.AsNoTracking().Where(r => vessels.Contains(r.VesselId) &&
            certificates.Any(c => c.VesselId == r.VesselId && c.CertificateId == r.CertificateId && c.Revision == r.CertificateRevision && c.RecordVersion == r.CertificateVersion) &&
            (r.NewCertificateId == null || certificates.Any(c => c.VesselId == r.VesselId && c.CertificateId == r.NewCertificateId && c.Revision == r.NewCertificateRevision && c.RecordVersion == r.NewCertificateVersion)) &&
            (r.FileId == null || files && db.StoredFiles.Any(f => f.Id == r.FileId && f.VesselId == r.VesselId && f.Revision == r.FileRevision && f.Checksum == r.Checksum &&
                db.FileStages.Any(s => s.Id == f.Id && s.VesselId == r.VesselId && s.PersonId == null && s.DocumentId == null && s.State == "CleanTransport"))) &&
            db.CertificateRenewals.Any(head => head.VesselId == r.VesselId && head.Id == r.RenewalId && head.Revision == r.Revision));
    }

    private static async Task<IResult> Fleet(HttpContext h, PoseidonDbContext db)
    {
        string? rights = null; var ct = h.RequestAborted;
        bool Reads(TrustedActor? a) => CertificateReader.Read(a) && (rights == null || CertificateReader.Rights(a!) == rights);
        var g = await OperationFleet.Open(h, db, "CertificateRead", Reads, shipsOnly: false); if (g.Refusal != null) return g.Refusal;
        rights = CertificateReader.Rights(g.Actor); var ids = g.Reach.Ids;
        var rows = await VisibleIn(db, g.Actor, ids).OrderByDescending(r => r.SavedAt).ThenBy(r => r.RenewalId).Take(OperationFleet.Page + 1).ToArrayAsync(ct);
        var shown = rows.Take(OperationFleet.Page).ToArray(); var sources = shown.Select(r => r.CertificateId).Distinct().ToArray();
        var pinned = (await CertificateReader.VisibleIn(db, g.Actor, ids).Where(c => sources.Contains(c.CertificateId)).ToArrayAsync(ct)).ToDictionary(c => (c.CertificateId, c.Revision));
        var owners = shown.Select(r => r.VesselId).Distinct().ToDictionary(v => v, v => { var o = Owners(h, g.Actor, v); return o.Length > 256 ? [] : o; });
        var items = shown.Select(r => {
            var vessel = g.Reach.Named(r.VesselId); var dto = Dto(r, g.Actor, true, owners[r.VesselId], h);
            var declared = CertificateReader.Content(pinned[(r.CertificateId, r.CertificateRevision)]).Metadata.Declaration;
            return new CertificateRenewalFleetRow(r.RenewalId, vessel.Id, vessel.Code, vessel.Name, dto.Revision, dto.Version, r.CertificateId, declared.CertificateTypeReference, declared.CertificateNumber, declared.ExpiryDate,
                dto.Content.RenewalType, dto.Content.DueDate, dto.State, dto.Blockers.Length, dto.CanEdit, dto.AllowedTransitions?.Contains("CANCEL") == true, dto.SavedAt);
        }).ToArray();
        return await OperationFleet.Answer(h, db, "CertificateRead", g, Reads, items, rows.Length > OperationFleet.Page, v => Write(g.Actor, v));
    }
}

public static partial class TugDailyLogEndpoints
{
    private static async Task<IResult> Fleet(HttpContext h, PoseidonDbContext db)
    {
        static bool Reads(TrustedActor? a) => a?.CanReadTug == true;
        var g = await OperationFleet.Open(h, db, Read, Reads, shipsOnly: false); if (g.Refusal != null) return g.Refusal;
        // This log is kept by tugs: a ship is as unknown as a vessel of another company.
        g = g with { Reach = g.Reach with { Read = [.. g.Reach.Read.Where(Tug)], Scoped = [.. g.Reach.Scoped.Where(Tug)] } };
        if (g.Reach.Filter != null && g.Reach.Read.Length == 0) return await RiskCommands.Fail(h, Read, 404, "resource_not_found");
        var ids = g.Reach.Ids;
        var rows = await db.TugDailyLogs.AsNoTracking().Where(l => ids.Contains(l.VesselId)).OrderByDescending(l => l.LogDate).ThenByDescending(l => l.SavedAt).ThenBy(l => l.Id).Take(OperationFleet.Page + 1).ToArrayAsync(h.RequestAborted);
        var items = rows.Take(OperationFleet.Page).Select(l => {
            var vessel = g.Reach.Named(l.VesselId); var content = Content(l.ContentJson); var open = l.State is TugDailyLogPolicy.Draft or TugDailyLogPolicy.Returned;
            return new TugDailyLogFleetRow(l.Id, vessel.Id, vessel.Code, vessel.Name, l.LogDate, l.Watch, l.Revision, l.Version, l.State, TugDailyLogPolicy.SubmitBlockers(content, Zone(content.TimeZone) != null).Length,
                open && TugReadinessHttp.Write(g.Actor, vessel.Id), l.SavedAt);
        }).ToArray();
        return await OperationFleet.Answer(h, db, Read, g, Reads, items, rows.Length > OperationFleet.Page, v => TugReadinessHttp.Write(g.Actor, v));
        static bool Tug(Vessel v) => v.Kind == VesselKind.Tug;
    }
}

public static partial class DrydockEndpoints
{
    private static async Task<IResult> Fleet(HttpContext h, PoseidonDbContext db)
    {
        var g = await OperationFleet.Open(h, db, Read, CanRead, shipsOnly: false); if (g.Refusal != null) return g.Refusal;
        var ids = g.Reach.Ids;
        var rows = await db.DrydockPackages.AsNoTracking().Where(p => ids.Contains(p.VesselId)).OrderByDescending(p => p.SavedAt).ThenBy(p => p.Id).Take(OperationFleet.Page + 1).ToArrayAsync(h.RequestAborted);
        var items = rows.Take(OperationFleet.Page).Select(p => {
            var vessel = g.Reach.Named(p.VesselId); var c = Content(p.ContentJson); var writes = CanWrite(g.Actor, vessel.Id);
            return new DrydockFleetRow(p.Id, vessel.Id, vessel.Code, vessel.Name, p.Revision, p.Version, p.State, c.ProjectReference, c.Yard, c.PlannedStart, c.PlannedFinish, p.ActualStart, p.ActualFinish, c.Items.Length,
                writes && p.State is DrydockPolicy.Draft or DrydockPolicy.Planned or DrydockPolicy.InProgress, writes && DrydockPolicy.Transition(p.State, "CANCEL").To != null, p.SavedAt);
        }).ToArray();
        return await OperationFleet.Answer(h, db, Read, g, CanRead, items, rows.Length > OperationFleet.Page, v => CanWrite(g.Actor, v));
    }
}

public static partial class SafetyWorkEndpoints
{
    private static async Task<IResult> Fleet(HttpContext h, PoseidonDbContext db)
    {
        var g = await OperationFleet.Open(h, db, Read, CanRead, shipsOnly: false); if (g.Refusal != null) return g.Refusal;
        var now = TechnicalRecordCommands.Now(h); var (rows, sources) = await Collect(h, db, g.Actor, g.Reach.Ids, DateOnly.FromDateTime(now.UtcDateTime), h.RequestAborted);
        var fleet = OperationVesselList.Describe(g.Reach.Scoped, _ => false);
        await TechnicalRecordCommands.Audit(h, Read, "Success", g.Reach.Filter);
        return await OperationFleet.Moved(h, db, Read, g, CanRead) ?? Results.Json(new SafetyWorkFleetView(now, sources, Ordered(rows), fleet, g.Reach.Coverage), TechnicalRecordCommands.Json);
    }
}

public static partial class SafetyInsightEndpoints
{
    private static async Task<IResult> ControlsFleet(HttpContext h, PoseidonDbContext db)
    {
        var g = await OperationFleet.Open(h, db, ControlsRead, CanReadControls, shipsOnly: false); if (g.Refusal != null) return g.Refusal;
        var c = await Collect(db, g.Actor, g.Reach.Ids, h.RequestAborted); var fleet = OperationVesselList.Describe(g.Reach.Scoped, _ => false);
        await TechnicalRecordCommands.Audit(h, ControlsRead, "Success", g.Reach.Filter);
        if (await OperationFleet.Moved(h, db, ControlsRead, g, CanReadControls) is { } refusal) return refusal;
        T[] Named<T, S>(IEnumerable<(Guid Vessel, S Row)> rows, Func<Guid, string, string, S, T> row) =>
            [.. rows.Select(r => (Vessel: g.Reach.Named(r.Vessel), r.Row)).OrderBy(r => r.Vessel.Code, StringComparer.Ordinal).Select(r => row(r.Vessel.Id, r.Vessel.Code, r.Vessel.Name, r.Row))];
        return Results.Json(new SafetyControlsFleetView(TechnicalRecordCommands.Now(h), c.RiskState, c.EventState, c.DefectState, Named(c.Barriers, (id, code, name, r) => new SafetyFleetBarrier(id, code, name, r)),
            Named(c.Unlinked, (id, code, name, r) => new SafetyFleetObservation(id, code, name, r)), Named(c.Effectiveness, (id, code, name, r) => new SafetyFleetEffectiveness(id, code, name, r)),
            ControlsNotRecorded, fleet, g.Reach.Coverage), TechnicalRecordCommands.Json);
    }
}
