using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// One certificate row of the offline lookup copy. Exactly CrewCertificateOfflineSnapshotPolicy.ProjectedFields.
public sealed record CrewCertificateOfflineItem(Guid CredentialId, Guid AssignmentId, string? HolderDisplayName, string HolderNameState,
    string? PositionCode, string? Rank, string? CertificateTypeReference, DateOnly? IssueDate, DateOnly? ExpiryDate,
    bool? EndorsementRequired, DateOnly? EndorsementExpiry, string VerificationState, string? AssertionState, bool AssertionCurrent, string StatusAtSnapshot);
public sealed record CrewCertificateOfflineSnapshotDto(Guid VesselId, string PolicyVersion, DateTimeOffset SnapshotAt, DateTimeOffset NotAfter,
    DateOnly ReferenceDate, CrewCertificateOfflineItem[] Items, bool Truncated, int ExcludedHealthCount, string[] ExcludedFields, string[] Qualifications,
    string Classification = "ReadOnlyLookupSnapshot;NotAnEligibilityOrAssignmentDecision",
    string SourceVersion = CrewCertificateOfflineSnapshotPolicy.SourceLocator);

// OFF-03 / RAD-001-AC4 GET /api/v1/vessels/{vessel}/crew-certificate-offline/snapshot. A read-only copy of the crew
// certificates of the ACTIVE assignments of one vessel, for lookup while the device is offline. The server time
// (snapshotAt) and expiry (notAfter) travel with it; the device labels the copy with that time and never turns it into
// a decision. Same rights as reading one crew member's certificate list (CredentialEndpoints.Permitted: crew.read,
// crew.certificate.read, crew.identity.read), tenant + vessel scope, document authorization per row as the register.
// Health/medical certificate categories and personal sensitive fields are excluded by the named domain policy.
// Nothing is written except the attributed security audit event; no API response is cached by the service worker.
public static class CrewCertificateOfflineEndpoints
{
    private const string Action = "CredentialOfflineSnapshotRead";

    public static void MapCrewCertificateOffline(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/vessels/{vessel:guid}/crew-certificate-offline").RequireAuthorization("DirectoryRead");
        g.MapGet("/snapshot", (Guid vessel, HttpContext h, PoseidonDbContext db) => Snapshot(vessel, h, db))
            .WithName("CrewCertificateOfflineSnapshot").Produces<CrewCertificateOfflineSnapshotDto>();
    }

    private static DateTimeOffset Now(HttpContext h) { var now = CrewComplianceEndpoints.Now(h).ToUniversalTime(); return now.AddTicks(-(now.Ticks % 10)); }

    private static async Task<IResult> Snapshot(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        var ct = h.RequestAborted; var actor = CrewComplianceEndpoints.Actor(h);
        if (actor == null || db.TenantId != actor.TenantId || !CredentialEndpoints.Permitted(actor, vessel, false))
            return await CrewComplianceEndpoints.Fail(h, Action, 403, "permission_denied");
        if (!await CrewComplianceEndpoints.InScope(db, actor, vessel, ct)) return await CrewComplianceEndpoints.Fail(h, Action, 404, "resource_not_found");
        if (h.Request.Query.Count != 0) return await CrewComplianceEndpoints.Fail(h, Action, 400, "invalid_query");
        var snapshotAt = Now(h); var reference = DateOnly.FromDateTime(snapshotAt.UtcDateTime);
        // OFF-09: the tenant's approved offline policy setting may close this copy or shorten its validity (never lengthen it).
        if (OfflineTenantPolicy.SnapshotNotAfter(h, actor.TenantId, OfflinePolicySettingsPolicy.CertificateSnapshot, snapshotAt,
                CrewCertificateOfflineSnapshotPolicy.NotAfter(snapshotAt)) is not { } notAfter)
            return await CrewComplianceEndpoints.Fail(h, Action, 403, "offline_policy_denied");
        var active = db.CrewAssignments.AsNoTracking().Where(a => a.VesselId == vessel && (a.To == null || a.To > reference));
        var activeIds = active.Select(a => a.Id);
        var rows = await db.Credentials.AsNoTracking().Where(c => c.VesselId == vessel && activeIds.Contains(c.AssignmentId))
            .OrderBy(c => c.AssignmentId).ThenBy(c => c.Id).Take(CrewCertificateOfflineSnapshotPolicy.RawCeiling + 1).ToArrayAsync(ct);
        var rawTruncated = rows.Length > CrewCertificateOfflineSnapshotPolicy.RawCeiling;
        rows = rows.Take(CrewCertificateOfflineSnapshotPolicy.RawCeiling).ToArray();
        var assignmentIds = rows.Select(r => r.AssignmentId).Distinct().ToArray();
        var assignments = await active.Where(a => assignmentIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
        var medical = await db.CrewCompetenceRequirements.AsNoTracking()
            .Where(r => r.VesselId == vessel && r.RequirementType == CrewRequirementTypes.Medical).Select(r => r.Reference).ToArrayAsync(ct);
        var posts = await db.CrewPositions.AsNoTracking().Where(p => p.VesselId == vessel).ToDictionaryAsync(p => p.Id, ct);
        var names = await CrewPlanningEndpoints.Names(h, db, actor, rows.Select(r => r.PersonId), ct);
        var items = new List<CrewCertificateOfflineItem>(); var excludedHealth = 0; var capped = false;
        foreach (var c in rows) {
            // Policy re-check in memory: the query and the policy must agree on "active".
            if (!assignments.TryGetValue(c.AssignmentId, out var assignment) || !CrewCertificateOfflineSnapshotPolicy.AssignmentActive(assignment.To, reference)) continue;
            if (CrewCertificateOfflineSnapshotPolicy.HealthCategory(c.CertificateTypeReference, medical)) { excludedHealth++; continue; }
            // Same document authorization as the online register: a hidden file hides the row.
            if (c.DocumentReference is { } file && !await CrewFileEndpoints.AuthorizedDocument(vessel, c.AssignmentId, file, h, db)) continue;
            if (items.Count >= CrewCertificateOfflineSnapshotPolicy.MaxItems) { capped = true; break; }
            var (latest, current) = await CrewComplianceEndpoints.LatestAssertion(h, db, c, ct);
            var fact = new CrewCredentialFact(c.Id, c.CertificateTypeReference, c.ExpiryDate, c.EndorsementRequired, c.EndorsementExpiry, latest?.State, current);
            var post = assignment.PositionId is { } p ? posts.GetValueOrDefault(p) : null; var name = names.GetValueOrDefault(c.PersonId);
            items.Add(new(c.Id, c.AssignmentId, name?.DisplayName, name?.NameState ?? "Restricted", post?.Code, post?.Rank, c.CertificateTypeReference,
                c.IssueDate, c.ExpiryDate, c.EndorsementRequired, c.EndorsementExpiry, c.VerificationState, latest?.State, current,
                CrewEligibilityPolicy.CredentialStatus(fact, reference)));
        }
        await CrewComplianceEndpoints.Audit(h, Action, "Success", vessel);
        return Results.Ok(new CrewCertificateOfflineSnapshotDto(vessel, CrewCertificateOfflineSnapshotPolicy.Version, snapshotAt,
            notAfter, reference, items.ToArray(), rawTruncated || capped, excludedHealth,
            CrewCertificateOfflineSnapshotPolicy.ExcludedFields, CrewCertificateOfflineSnapshotPolicy.Qualifications));
    }
}
