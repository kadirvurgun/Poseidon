using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// UX-PEOPLE-GRID: the crew, cyber, assurance and controlled document pages open on the records of every vessel the reader may see, like the
// operation pages (OperationFleetLists.cs). One read-only list per module with the read permission of the one-vessel read; a row holds what
// the one-vessel list shows and nothing more. CanEdit and the other steps say what this reader may do now; the server decides each command again.

// The names, the nationality and the position texts follow the same policies as the roster of one vessel: without the right they stay absent.
public sealed record CrewRosterFleetRow(Guid Id, Guid VesselId, string VesselCode, string VesselName, string? FullName, string PrivacyScope, string? Rank, string? Capacity, string? Department, string? Nationality, string NationalityState,
    DateOnly? From, DateOnly? To, string PresenceState, string ProfileStatus, bool CanEdit);
// Id is the credential. No certificate number, issuer or document is named here; they are read, and that read is audited, one certificate at a time.
public sealed record CrewCertificateFleetRow(Guid Id, Guid VesselId, string VesselCode, string VesselName, Guid AssignmentId, string? DisplayName, string NameState, string? PositionCode, string? Rank, string? CertificateTypeReference,
    DateOnly? IssueDate, DateOnly? ExpiryDate, bool? EndorsementRequired, DateOnly? EndorsementExpiry, string Status, string? AssertionDuty, DateTimeOffset? AssertionAt, string SyncState);
public sealed record CyberControlFleetRow(Guid Id, Guid VesselId, string VesselCode, string VesselName, string Code, string Title, string? ResponsibleRole, string ImplementationState, string State, uint Version,
    bool CanEdit, bool CanRevise, bool CanRetire, DateTimeOffset SavedAt);
public sealed record CyberIncidentFleetRow(Guid Id, Guid VesselId, string VesselCode, string VesselName, string CaseNo, string Summary, string Severity, DateTimeOffset? ObservedAt, string State, uint Version, bool CanEdit, DateTimeOffset SavedAt);
public sealed record AssuranceInspectionFleetRow(Guid Id, Guid VesselId, string VesselCode, string VesselName, string ReferenceNo, DateOnly InspectionDate, string State, string Applicability, int Items, int OpenFindings, bool PendingImport);
public sealed record ControlledDocumentFleetRow(Guid Id, Guid VesselId, string VesselCode, string VesselName, string Code, string Title, string Classification, long? CurrentRevision, long LatestRevision, bool HoldActive, string RetentionState, string DisposalState);

internal static class PeopleFleet
{
    internal static void MapPeopleFleetLists(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization("DirectoryRead");
        g.MapGet("/crew-roster/fleet", CrewEndpoints.Fleet).WithName("CrewRosterFleetList").Produces<OperationFleetPage<CrewRosterFleetRow>>();
        g.MapGet("/crew-certificates/fleet", CrewComplianceEndpoints.Fleet).WithName("CrewCertificateFleetList").Produces<OperationFleetPage<CrewCertificateFleetRow>>();
        g.MapGet("/cyber-controls/fleet", CyberControlEndpoints.Fleet).WithName("CyberControlFleetList").Produces<OperationFleetPage<CyberControlFleetRow>>();
        g.MapGet("/cyber-incidents/fleet", CyberIncidentEndpoints.Fleet).WithName("CyberIncidentFleetList").Produces<OperationFleetPage<CyberIncidentFleetRow>>();
        g.MapGet("/industry-assurance/fleet", IndustryAssuranceEndpoints.Fleet).WithName("AssuranceInspectionFleetList").Produces<OperationFleetPage<AssuranceInspectionFleetRow>>();
        g.MapGet("/controlled-documents/fleet", ControlledDocumentEndpoints.Fleet).WithName("ControlledDocumentFleetList").Produces<OperationFleetPage<ControlledDocumentFleetRow>>();
    }
    // A read that also depends on finer rights is refused when one of them was lost between the read and the answer.
    internal static string Rights(TrustedActor a, params string[] prefixes) => string.Join('|', a.Permissions.Where(p => prefixes.Any(x => p.StartsWith(x, StringComparison.Ordinal))).Order(StringComparer.Ordinal));
}

public static partial class CrewEndpoints
{
    internal static async Task<IResult> Fleet(HttpContext h, PoseidonDbContext db)
    {
        string? rights = null; var ct = h.RequestAborted;
        bool Reads(TrustedActor? a) => a != null && Read(a) && (rights == null || PeopleFleet.Rights(a, "crew.") == rights);
        var g = await OperationFleet.Open(h, db, "CrewRead", Reads, shipsOnly: false); if (g.Refusal != null) return g.Refusal;
        rights = PeopleFleet.Rights(g.Actor, "crew."); var ids = g.Reach.Ids;
        // Rows of one vessel stay together and in the order of its own roster. The scope is applied before any personal data is read.
        var keys = await (from c in db.CrewAssignments.AsNoTracking().Where(x => ids.Contains(x.VesselId))
                          join v in db.Vessels.AsNoTracking() on c.VesselId equals v.Id
                          orderby v.Code, v.Id, c.Id
                          select new { c.Id, c.VesselId }).Take(OperationFleet.Page + 1).ToArrayAsync(ct);
        var items = new List<CrewRosterFleetRow>();
        foreach (var group in keys.Take(OperationFleet.Page).GroupBy(k => k.VesselId)) {
            var vessel = g.Reach.Named(group.Key); var edit = Write(g.Actor, vessel.Id);
            var rows = await Rows(db, vessel.Id, Identity(g.Actor), limit: OperationFleet.Page, only: [.. group.Select(k => k.Id)]).ToArrayAsync(ct);
            foreach (var r in await Identities(await Nationalities(rows, h, db), h, db))
                items.Add(new(r.Id, vessel.Id, vessel.Code, vessel.Name, r.FullName, r.PrivacyScope, r.Rank, r.Capacity, r.Department, r.Nationality, r.NationalityState, r.From, r.To, r.PresenceState, r.ProfileStatus, edit));
        }
        return await OperationFleet.Answer(h, db, "CrewRead", g, Reads, items.ToArray(), keys.Length > OperationFleet.Page, v => Write(g.Actor, v));
    }
}

public static partial class CrewComplianceEndpoints
{
    internal static async Task<IResult> Fleet(HttpContext h, PoseidonDbContext db)
    {
        string? rights = null; var ct = h.RequestAborted;
        // The read right of certificates does not depend on the vessel; the vessel scope is applied by the list itself.
        bool Reads(TrustedActor? a) => a != null && CredentialEndpoints.Permitted(a, Guid.Empty, false) && (rights == null || PeopleFleet.Rights(a, "crew.", "file.", "document.") == rights);
        var g = await OperationFleet.Open(h, db, "CredentialRead", Reads, shipsOnly: false); if (g.Refusal != null) return g.Refusal;
        rights = PeopleFleet.Rights(g.Actor, "crew.", "file.", "document."); var ids = g.Reach.Ids;
        // STCW-01: the documents of the people assigned to each reachable vessel; nearest declared expiry first, undated after the dated ones.
        var reference = DateOnly.FromDateTime(Now(h).UtcDateTime);
        var collected = new List<(Guid Vessel, CrewCertificateRegisterRow Row)>(); var truncated = false;
        foreach (var vesselId in ids)
        {
            var (vesselRows, more) = await RegisterRows(h, db, g.Actor, vesselId, reference, OperationFleet.Page, ct);
            truncated |= more; collected.AddRange(vesselRows.Select(r => (vesselId, r)));
            if (collected.Count > OperationFleet.Page * 4) { truncated = true; break; }
        }
        var ordered = collected.OrderBy(x => x.Row.ExpiryDate == null).ThenBy(x => x.Row.ExpiryDate).ThenBy(x => x.Row.CredentialId).ToArray();
        var items = ordered.Take(OperationFleet.Page).Select(x => {
            var vessel = g.Reach.Named(x.Vessel); var r = x.Row;
            return new CrewCertificateFleetRow(r.CredentialId, vessel.Id, vessel.Code, vessel.Name, r.AssignmentId, r.DisplayName, r.NameState, r.PositionCode, r.Rank, r.CertificateTypeReference, r.IssueDate, r.ExpiryDate,
                r.EndorsementRequired, r.EndorsementExpiry, r.Status, r.AssertionDuty, r.AssertionAt, r.SyncState);
        }).ToArray();
        var rows = ordered;
        // A certificate is added in the profile of its person, never from this list.
        return await OperationFleet.Answer(h, db, "CredentialRead", g, Reads, items, truncated || rows.Length > OperationFleet.Page, _ => false);
    }
}

public static partial class CyberControlEndpoints
{
    internal static async Task<IResult> Fleet(HttpContext h, PoseidonDbContext db)
    {
        var g = await OperationFleet.Open(h, db, ReadAction, CyberAccess.ReadsControls, shipsOnly: false); if (g.Refusal != null) return g.Refusal;
        var ids = g.Reach.Ids; var ct = h.RequestAborted;
        var rows = await db.CyberControls.AsNoTracking().Where(x => ids.Contains(x.VesselId)).OrderByDescending(x => x.SavedAt).ThenBy(x => x.Id).Take(OperationFleet.Page + 1).ToArrayAsync(ct);
        var shown = rows.Take(OperationFleet.Page).ToArray(); var current = await CyberAccess.Current(db, CyberControlPolicy.Kind, shown.ToDictionary(x => x.Id, x => x.Revision), ct);
        var items = shown.Select(x => {
            var vessel = g.Reach.Named(x.VesselId); var c = CyberAccess.Content<CyberControlContent>(current[x.Id]); var writes = Writes(g.Actor, vessel.Id);
            return new CyberControlFleetRow(x.Id, vessel.Id, vessel.Code, vessel.Name, c.Code, c.Title, c.ResponsibleRole, c.ImplementationState, x.State, x.Version, writes && CyberControlPolicy.Editable(x.State),
                writes && CyberControlPolicy.Next(x.State, CyberControlPolicy.Revise) != null, writes && CyberControlPolicy.Next(x.State, CyberControlPolicy.Retire) != null, x.SavedAt);
        }).ToArray();
        return await OperationFleet.Answer(h, db, ReadAction, g, CyberAccess.ReadsControls, items, rows.Length > shown.Length, v => Writes(g.Actor, v));
    }
}

public static partial class CyberIncidentEndpoints
{
    internal static async Task<IResult> Fleet(HttpContext h, PoseidonDbContext db)
    {
        var g = await OperationFleet.Open(h, db, ReadAction, CyberAccess.ReadsIncidents, shipsOnly: false); if (g.Refusal != null) return g.Refusal;
        var ids = g.Reach.Ids; var ct = h.RequestAborted;
        var rows = await db.CyberIncidents.AsNoTracking().Where(x => ids.Contains(x.VesselId)).OrderByDescending(x => x.SavedAt).ThenBy(x => x.Id).Take(OperationFleet.Page + 1).ToArrayAsync(ct);
        var shown = rows.Take(OperationFleet.Page).ToArray(); var current = await CyberAccess.Current(db, CyberIncidentPolicy.Kind, shown.ToDictionary(x => x.Id, x => x.Revision), ct);
        var items = shown.Select(x => {
            var vessel = g.Reach.Named(x.VesselId); var c = CyberAccess.Content<CyberIncidentContent>(current[x.Id]);
            return new CyberIncidentFleetRow(x.Id, vessel.Id, vessel.Code, vessel.Name, x.CaseNo, c.Summary, x.Severity, c.ObservedAt, x.State, x.Version, Writes(g.Actor, vessel.Id) && x.State != CyberIncidentPolicy.Closed, x.SavedAt);
        }).ToArray();
        return await OperationFleet.Answer(h, db, ReadAction, g, CyberAccess.ReadsIncidents, items, rows.Length > shown.Length, v => Writes(g.Actor, v));
    }
}

public static partial class IndustryAssuranceEndpoints
{
    internal static async Task<IResult> Fleet(HttpContext h, PoseidonDbContext db)
    {
        var g = await OperationFleet.Open(h, db, "AssuranceRead", AssuranceAccess.Reader, shipsOnly: false); if (g.Refusal != null) return g.Refusal;
        var ids = g.Reach.Ids; var ct = h.RequestAborted;
        var rows = await db.AssuranceInspections.AsNoTracking().Where(x => ids.Contains(x.VesselId)).OrderByDescending(x => x.InspectionDate).ThenBy(x => x.Id).Take(OperationFleet.Page + 1).ToArrayAsync(ct);
        var shown = rows.Take(OperationFleet.Page).ToArray(); var keys = shown.Select(x => x.Id).ToArray();
        var items = await db.AssuranceInspectionItems.AsNoTracking().Where(x => ids.Contains(x.VesselId) && keys.Contains(x.InspectionId)).GroupBy(x => x.InspectionId)
            .Select(x => new { x.Key, Count = x.Select(i => i.QuestionRef).Distinct().Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var open = await db.AssuranceFindings.AsNoTracking().Where(x => ids.Contains(x.VesselId) && keys.Contains(x.InspectionId) && x.State == "OPEN").GroupBy(x => x.InspectionId)
            .Select(x => new { x.Key, Count = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var pending = (await db.AssuranceImports.AsNoTracking().Where(x => ids.Contains(x.VesselId) && keys.Contains(x.InspectionId) && x.State == "PENDING_REVIEW").Select(x => x.InspectionId).ToArrayAsync(ct)).ToHashSet();
        // A tug is never a tanker, so no import is offered for it; the profile of a ship is judged on its own page and by the command.
        var tugs = g.Reach.Scoped.Where(v => v.Kind == VesselKind.Tug).Select(v => v.Id).ToHashSet();
        return await OperationFleet.Answer(h, db, "AssuranceRead", g, AssuranceAccess.Reader, shown.Select(x => {
            var vessel = g.Reach.Named(x.VesselId);
            return new AssuranceInspectionFleetRow(x.Id, vessel.Id, vessel.Code, vessel.Name, x.ReferenceNo, x.InspectionDate, x.State, x.Applicability, items.GetValueOrDefault(x.Id), open.GetValueOrDefault(x.Id), pending.Contains(x.Id));
        }).ToArray(), rows.Length > shown.Length, v => AssuranceAccess.Importer(g.Actor) && g.Actor.CanEditVessel(v) && !tugs.Contains(v));
    }
}

public static partial class ControlledDocumentEndpoints
{
    internal static async Task<IResult> Fleet(HttpContext h, PoseidonDbContext db)
    {
        string? rights = null;
        bool Reads(TrustedActor? a) => Read(a) && (rights == null || PeopleFleet.Rights(a!, "document.") == rights);
        var g = await OperationFleet.Open(h, db, "ControlledDocumentRead", Reads, shipsOnly: false); if (g.Refusal != null) return g.Refusal;
        rights = PeopleFleet.Rights(g.Actor, "document."); var ids = g.Reach.Ids; var isps = Isps(g.Actor); var today = ControlledDocumentChain.Today(h.UtcNow());
        // A security plan document is absent, not withheld, for a reader without its own right, as in the list of one vessel.
        var rows = await db.ControlledDocuments.AsNoTracking().Where(x => ids.Contains(x.VesselId) && (!x.IspsRestricted || isps)).OrderBy(x => x.Code).ThenBy(x => x.Id).Take(OperationFleet.Page + 1).ToArrayAsync(h.RequestAborted);
        var items = rows.Take(OperationFleet.Page).Select(d => {
            var vessel = g.Reach.Named(d.VesselId);
            return new ControlledDocumentFleetRow(d.Id, vessel.Id, vessel.Code, vessel.Name, d.Code, d.Title, d.Classification, d.CurrentRevision, d.LatestRevision, d.HoldActive,
                ControlledDocumentPolicy.Retention(d.RetentionPolicyRef, d.RetainUntil, today), d.DisposalState);
        }).ToArray();
        return await OperationFleet.Answer(h, db, "ControlledDocumentRead", g, Reads, items, rows.Length > OperationFleet.Page, v => Write(g.Actor, v));
    }
}
