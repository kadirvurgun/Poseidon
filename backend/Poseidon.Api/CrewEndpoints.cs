using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrewSaveCommand(Guid Id, Guid? PersonId, uint? BaseVersion, string? FullName,
    string? EmployeeNo, Guid? PositionId, DateOnly? From, DateOnly? To, DateOnly? ContractEndDate,
    string? WatchGroup, DateTimeOffset? SourceObservedAt, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DeclaredStatus = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AssignmentPolicyVersion = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? IdentityPolicyVersion = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? IdentityPurpose = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PositionPolicyVersion = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrewPositionCommand(Guid Id, string Code, string? Rank, string? Capacity, string? Department, string? PolicyVersion = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrewPersonCommand(uint BaseVersion, string? FullName, string? EmployeeNo,
    string? PolicyVersion = null, string? Purpose = null, bool FullNamePresent = true, bool EmployeeNoPresent = true);
public sealed record CrewSavedDto(Guid Id, long Revision, uint Version, bool Replayed);
public sealed record CrewRow(Guid Id, Guid VesselId, Guid PersonId, uint Version, long Revision,
    Guid? PositionId, string? Rank, string? Capacity, string? Department, DateOnly? From, DateOnly? To,
    DateOnly? ContractEndDate, string? WatchGroup, string AssignmentStatus, string Provenance,
    string? FullName, string? EmployeeNo, string PrivacyScope, DateTimeOffset? SourceObservedAt,
    string EligibilityState = "Unknown", string WorkRestState = "Unknown", string CertificateState = "Unknown",
    string CompetenceState = "Unknown", string ContactStatus = "Unavailable", string? Nationality = null, string NationalityState = "Withheld",
    string PresenceState = "Unknown", string PresenceReason = "assignment_policy_unavailable", string PositionState = "Unknown",
    string ProfileStatus = "REVIEW_REQUIRED", string ProfileStatusBasis = "DECLARED_UNVERIFIED_PRESENCE");
public sealed record CrewDeclarationPolicyDto(string Version, string[] Statuses);
public sealed record CrewIdentityPolicyDto(string Version, string Purpose, string EmployeeNumberMode);
public sealed record CrewRosterFilter(string? Q, string? Presence, string? Department, string? Status, Guid? Position);
public sealed record CrewPage(CrewRow[] Items, int Offset, bool HasMore, bool CanWrite, bool CanWriteIdentity, CrewDeclarationPolicyDto? DeclarationPolicy = null, CrewIdentityPolicyDto? IdentityPolicy = null,
    CrewRosterFilter? Filter = null, int? MatchCount = null, bool FilterTruncated = false);
public sealed record CrewProfile(CrewRow Assignment, string EmploymentState, string FitnessState,
    string IdentityStatus, string ContactStatus, string HealthStatus, uint? PersonVersion, CrewIdentityPolicyDto? IdentityPolicy = null, bool CanConvertIdentity = false, CrewStatusSpecification? StatusSpecification = null);
public sealed record CrewStatusSpecification(string State = "DERIVATION_REQUIRES_SPECIFICATION", string Field = "crew-profile.status", string Source = "14.02/Data Dictionary 2316/row:1615", string Authority = "SYSTEM_DERIVED;BA_DEFINITION_PENDING");

public static partial class CrewEndpoints
{
    public static void MapCrew(this IEndpointRouteBuilder app)
    {
        app.MapCrewCatalog(); app.MapCrewIdentity(); app.MapCrewPositionPolicy(); app.MapCrewOwningInputs();
        var group = app.MapGroup("/api/v1/vessels/{vessel:guid}/crew").RequireAuthorization("DirectoryRead");
        group.MapGet("", List).WithName("CrewList").Produces<CrewPage>();
        group.MapGet("/{id:guid}", Profile).WithName("CrewProfile").Produces<CrewProfile>();
        group.MapGet("/{id:guid}/history", History).WithName("CrewHistory");
        group.MapPost("", Save).WithName("CrewSave").Produces<CrewSavedDto>();
        group.MapPut("/{id:guid}/person", SavePerson).WithName("CrewPersonSave");
        group.MapGet("/positions", Positions).WithName("CrewPositions");
        group.MapPost("/positions", AddPosition).WithName("CrewPositionSave");
    }
    private static TrustedActor Actor(HttpContext h) => h.RequestServices.GetRequiredService<ActorResolver>().Resolve(h.User)!;
    private static bool Read(TrustedActor a) => a.CanRead && a.Permissions.Contains("crew.read");
    private static bool Write(TrustedActor a, Guid vessel) => Read(a) && a.HasWriteAttribution && a.Permissions.Contains("crew.write") &&
        (a.TenantWideManage || a.VesselGrants.Any(g => g.VesselId == vessel && g.CanEdit));
    private static bool Identity(TrustedActor a) => a.Permissions.Contains("crew.identity.read");
    private static bool IdentityWrite(TrustedActor a) => Identity(a) && a.Permissions.Contains("crew.identity.write");
    private static async Task<bool> Scope(PoseidonDbContext db, TrustedActor a, Guid vessel, CancellationToken ct) =>
        Read(a) && await a.Scope(db.Vessels).AnyAsync(v => v.Id == vessel, ct);
    private static async Task<IResult> Fail(HttpContext h, int status, string code)
    {
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, h.Request.Method is "POST" or "PUT" ? "CrewSave" : "CrewRead", code);
        return Results.Json(new { code, correlationId = h.TraceIdentifier }, statusCode: status);
    }
    private static async Task Observe(HttpContext h, string action, Guid vessel) =>
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, action, "Success", resourceId: vessel);

    // Scope before joining or projecting personal data. There is no PII search/export endpoint.
    private static IQueryable<CrewRow> Rows(PoseidonDbContext db, Guid vessel, bool identity, Guid? id = null, int offset = 0, int limit = 26, Guid[]? only = null) =>
        from c in db.CrewAssignments.AsNoTracking().Where(x => x.VesselId == vessel && (id == null || x.Id == id) && (only == null || only.Contains(x.Id)))
            .OrderBy(x => x.Id).Skip(offset).Take(limit)
        join p in db.Persons.AsNoTracking() on new { c.TenantId, Id = c.PersonId } equals new { p.TenantId, p.Id }
        join pos in db.CrewPositions.AsNoTracking().Where(x => x.VesselId == vessel)
            on new { c.TenantId, Id = c.PositionId } equals new { pos.TenantId, Id = (Guid?)pos.Id } into positions
        from pos in positions.DefaultIfEmpty()
        orderby c.Id
        select new CrewRow(c.Id, c.VesselId, c.PersonId, c.Version, c.Revision, c.PositionId,
            pos == null ? null : pos.Rank, pos == null ? null : pos.Capacity, pos == null ? null : pos.Department,
            c.From, c.To, c.ContractEndDate, c.WatchGroup, c.Status, c.Provenance,
            null, null, "Withheld",
            c.SourceObservedAt, "Unknown", "Unknown", "Unknown", "Unknown", "Unavailable", null, "Withheld");

    private static async Task<CrewRow[]> Nationalities(CrewRow[] rows, HttpContext h, PoseidonDbContext db) {
        var a = Actor(h); var policy = h.RequestServices.GetRequiredService<CrewProfilePolicy>();
        if (!Identity(a) || policy.Rule(CrewPersonalField.Nationality, policy.ImportPurpose, a.Permissions, false) == null) return rows;
        var protection = h.RequestServices.GetRequiredService<CrewProfileProtection>();
        if (!protection.Available) return rows.Select(r => r with { NationalityState = "Unavailable" }).ToArray();
        var ids = rows.Select(r => r.PersonId).ToArray();
        var profiles = await db.CrewPersonalProfiles.AsNoTracking().Where(p => ids.Contains(p.PersonId)).ToDictionaryAsync(p => p.PersonId, h.RequestAborted);
        return rows.Select(r => {
            try {
                var value = profiles.TryGetValue(r.PersonId, out var p) ? protection.Decrypt(db.TenantId, r.PersonId, CrewPersonalField.Nationality, p.Nationality) : null;
                return r with { Nationality = value, NationalityState = value == null ? "Missing" : "DeclaredUnverified" };
            } catch (CryptographicException) { return r with { NationalityState = "Unavailable" }; }
        }).ToArray();
    }
    private static async Task<IResult> List(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        var a = Actor(h); var ct = h.RequestAborted;
        if (!Read(a)) return await Fail(h, 403, "permission_denied");
        if (!await Scope(db, a, vessel, ct)) return await Fail(h, 404, "resource_not_found");
        string[] keys = ["offset", "q", "presence", "department", "status", "position"];
        if (h.Request.Query.Any(k => !keys.Contains(k.Key) || k.Value.Count != 1) ||
            h.Request.Query.ContainsKey("offset") && !int.TryParse(h.Request.Query["offset"], out _)) return await Fail(h, 400, "invalid_request");
        var offset = h.Request.Query.ContainsKey("offset") ? int.Parse(h.Request.Query["offset"]!) : 0;
        if (offset < 0 || offset > 100000) return await Fail(h, 400, "invalid_request");
        if (!Filter(h, out var filter)) return await Fail(h, 400, "invalid_request");
        CrewRow[] rows; int? matches = null; var truncated = false;
        if (filter == null) rows = await Identities(await Nationalities(await Rows(db, vessel, Identity(a), offset: offset).ToArrayAsync(ct), h, db), h, db);
        else {
            // DEV-047 server-side search/filter over a bounded window. Derived states are computed
            // first; identity text is only searched when this actor may already see it.
            var all = await Rows(db, vessel, Identity(a), limit: FilterWindow + 1).ToArrayAsync(ct);
            truncated = all.Length > FilterWindow;
            var matched = (await Identities(await Nationalities(all.Take(FilterWindow).ToArray(), h, db), h, db)).Where(r => Matches(r, filter)).ToArray();
            matches = matched.Length; rows = matched.Skip(offset).Take(26).ToArray();
        }
        await Observe(h, "CrewRead", vessel);
        var policy = h.RequestServices.GetRequiredService<CrewAssignmentPolicy>();
        var declaration = policy.Configured && a.Permissions.Contains("crew.assignment.declare") && Write(a, vessel)
            ? new CrewDeclarationPolicyDto(policy.Version, new[] { "Draft" }.Concat(policy.EffectiveStatuses).Concat(policy.PlannedStatuses).Distinct().ToArray()) : null;
        return Results.Ok(new CrewPage(rows.Take(25).ToArray(), offset, rows.Length > 25, Write(a, vessel), IdentityPolicy(h, true) != null, declaration, IdentityPolicy(h, true),
            // The search text is never echoed: it may itself be personal data.
            filter == null ? null : filter with { Q = null }, matches, truncated));
    }
    private const int FilterWindow = 1000;
    private static bool Filter(HttpContext h, out CrewRosterFilter? filter)
    {
        filter = null;
        var q = h.Request.Query;
        string? Value(string key) => q.TryGetValue(key, out var v) ? v.ToString() : null;
        var text = Value("q"); var presence = Value("presence"); var department = Value("department"); var status = Value("status"); var position = Value("position");
        if (text == null && presence == null && department == null && status == null && position == null) return true;
        if (text is { Length: 0 or > 100 } || text?.Any(char.IsControl) == true || department is { Length: 0 or > 100 } || department?.Any(char.IsControl) == true) return false;
        if (presence != null && presence is not ("Draft" or "Unknown" or "Stale" or "OutsidePeriod" or "PlannedDeclaration" or "OnboardDeclaration")) return false;
        if (status != null && !CrewRosterPresencePolicy.ProfileStatuses.Contains(status)) return false;
        Guid? positionId = null;
        if (position != null) { if (!Guid.TryParseExact(position, "D", out var p) || p == Guid.Empty) return false; positionId = p; }
        filter = new(text?.Trim(), presence, department, status, positionId);
        return true;
    }
    private static bool Matches(CrewRow r, CrewRosterFilter f)
    {
        bool Contains(string? value) => value != null && value.Contains(f.Q!, StringComparison.OrdinalIgnoreCase);
        return (f.Presence == null || r.PresenceState == f.Presence) && (f.Status == null || r.ProfileStatus == f.Status) &&
            (f.Position == null || r.PositionId == f.Position) && (f.Department == null || string.Equals(r.Department, f.Department, StringComparison.Ordinal)) &&
            (string.IsNullOrEmpty(f.Q) || Contains(r.Rank) || Contains(r.Capacity) || Contains(r.Department) || Contains(r.WatchGroup) ||
                r.PrivacyScope == "IdentityPermitted" && (Contains(r.FullName) || Contains(r.EmployeeNo)));
    }
    private static async Task<IResult> Profile(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        var a = Actor(h);
        if (!Read(a)) return await Fail(h, 403, "permission_denied");
        if (!await Scope(db, a, vessel, h.RequestAborted)) return await Fail(h, 404, "resource_not_found");
        var row = await Rows(db, vessel, Identity(a), id, limit: 1).SingleOrDefaultAsync(h.RequestAborted);
        if (row == null) return await Fail(h, 404, "resource_not_found");
        row = (await Identities(await Nationalities([row], h, db), h, db))[0];
        var personVersion = IdentityPolicy(h, true) != null ? await db.Persons.Where(x => x.Id == row.PersonId).Select(x => (uint?)x.Version).SingleAsync(h.RequestAborted) : null;
        await Observe(h, "CrewProfile", vessel);
        return Results.Ok(new CrewProfile(row, "Unknown", "Unknown", row.PrivacyScope, "Withheld", "Withheld", personVersion, IdentityPolicy(h, true), a.Permissions.Contains("crew.identity.convert") && IdentityPolicy(h, true) != null, new CrewStatusSpecification()));
    }
    private static Task<IResult> SavePerson(Guid vessel, Guid id, CrewPersonCommand command, HttpContext h, PoseidonDbContext db) =>
        CrewIdentityEndpoints.Apply(vessel, id, command, h, db);

    private static CrewIdentityPolicyDto? IdentityPolicy(HttpContext h, bool write) {
        var policy = h.RequestServices.GetRequiredService<CrewIdentityPolicy>();
        return policy.Allows(Actor(h), write) ? new(policy.Version, policy.Purpose, policy.EmployeeNumberMode) : null;
    }
    private static async Task<CrewRow[]> Identities(CrewRow[] rows, HttpContext h, PoseidonDbContext db) {
        var lookup = await CrewPositionPolicy.Current(h, db, rows.FirstOrDefault()?.VesselId ?? Guid.Empty);
        var declarationPolicy = h.RequestServices.GetRequiredService<CrewAssignmentPolicy>();
        var now = h.UtcNow(); var date = declarationPolicy.ReferenceDate(now);
        var assignmentIds = rows.Select(x => x.Id).ToArray();
        var declarations = await db.CrewAssignments.AsNoTracking().Where(x => assignmentIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, h.RequestAborted);
        var positionIds = rows.Where(x => x.PositionId != null).Select(x => x.PositionId).ToArray();
        var currentPositions = await db.CrewPositions.AsNoTracking().Where(x => positionIds.Contains(x.Id)).ToArrayAsync(h.RequestAborted);
        rows = rows.Select(row => {
            var declaration = declarations[row.Id];
            var presence = CrewRosterPresencePolicy.Evaluate(row.AssignmentStatus, row.Provenance, row.From, row.To, row.SourceObservedAt,
                date ?? DateOnly.FromDateTime(now.UtcDateTime), now, declarationPolicy.Configured,
                declaration.AssignmentPolicyVersion == declarationPolicy.Version && declaration.AssignmentPolicyFingerprint == declarationPolicy.Fingerprint(),
                declarationPolicy.EffectiveStatuses, declarationPolicy.PlannedStatuses, declarationPolicy.Provenances, declarationPolicy.RequireSourceObservation);
            var positionState = row.PositionId == null ? "Missing" : !lookup.Configured ? "PolicyUnavailable" :
                declaration.PositionPolicyVersion != lookup.Version || declaration.PositionPolicyFingerprint != lookup.Fingerprint() ? "Stale" :
                currentPositions.Any(p => p.Id == row.PositionId && p.VesselId == row.VesselId && lookup.AllowsAt(p, h.UtcNow())) ? "DeclaredUnverified" : "Unavailable";
            return row with { PresenceState = presence.State, PresenceReason = presence.Reason, PositionState = positionState, ProfileStatus = CrewRosterPresencePolicy.ProfileStatus(presence),
                Rank = positionState == "DeclaredUnverified" ? row.Rank : null,
                Capacity = positionState == "DeclaredUnverified" ? row.Capacity : null,
                Department = positionState == "DeclaredUnverified" ? row.Department : null };
        }).ToArray();
        if (IdentityPolicy(h, false) == null) return rows;
        var protection = h.RequestServices.GetRequiredService<CrewProfileProtection>();
        var ids = rows.Select(x => x.PersonId).ToArray();
        var persons = await db.Persons.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, h.RequestAborted);
        return rows.Select(row => {
            var p = persons[row.PersonId];
            if (p.IdentityStorageState != "ProtectedV1") return row with { PrivacyScope = "LegacyUnavailable" };
            try { var value = CrewIdentityStorage.Open(p, protection);
                return row with { FullName = value.Name, EmployeeNo = value.Employee, PrivacyScope = "IdentityPermitted" };
            } catch (CryptographicException) { return row with { PrivacyScope = "Unavailable" }; }
        }).ToArray();
    }
    private static async Task<IResult> History(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        var a = Actor(h);
        if (!Read(a) || !a.Permissions.Contains("crew.history.read")) return await Fail(h, 403, "permission_denied");
        if (!await Scope(db, a, vessel, h.RequestAborted) || !await db.CrewAssignments.AnyAsync(x => x.Id == id && x.VesselId == vessel, h.RequestAborted))
            return await Fail(h, 404, "resource_not_found");
        var offset = 0;
        if (h.Request.Query.Any(q => q.Key != "offset" || q.Value.Count != 1) || h.Request.Query.ContainsKey("offset") &&
            (!int.TryParse(h.Request.Query["offset"], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out offset) || offset < 0 || offset > 100000))
            return await Fail(h, 400, "invalid_request");
        var rows = await db.CrewAssignmentRevisions.AsNoTracking().Where(x => x.VesselId == vessel && x.AssignmentId == id)
            .OrderByDescending(x => x.Revision).Skip(offset).Take(26).Select(x => new { x.Revision, x.From, x.To, x.ContractEndDate, x.PositionId, x.Status, x.Provenance, x.SourceObservedAt, x.SavedAt,
                x.AssignmentPolicyVersion, x.PositionPolicyVersion }).ToArrayAsync(h.RequestAborted);
        await Observe(h, "CrewHistory", vessel); return Results.Ok(new { items = rows.Take(25), offset, hasMore = rows.Length > 25, historicalIdentity = "Unavailable" });
    }
    private static async Task<IResult> Positions(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        var a = Actor(h);
        if (!Read(a)) return await Fail(h, 403, "permission_denied");
        if (!await Scope(db, a, vessel, h.RequestAborted)) return await Fail(h, 404, "resource_not_found");
        var stored = await db.CrewPositions.AsNoTracking().Where(x => x.VesselId == vessel).OrderBy(x => x.Code).ToArrayAsync(h.RequestAborted);
        var policy = await CrewPositionPolicy.Current(h, db, vessel);
        var rows = stored.Where(x => policy.AllowsAt(x, h.UtcNow())).Take(200)
            .Select(x => new { x.Id, x.Code, x.Rank, x.Capacity, x.Department, x.Provenance }).ToArray();
        await Observe(h, "CrewPositions", vessel); return Results.Ok(rows);
    }
    private static async Task<IResult> AddPosition(Guid vessel, CrewPositionCommand command, HttpContext h, PoseidonDbContext db, IAntiforgery csrf)
    {
        var a = Actor(h);
        if (!Write(a, vessel) || !a.Permissions.Contains("crew.position.write")) return await Fail(h, 403, "permission_denied");
        if (!await Scope(db, a, vessel, h.RequestAborted)) return await Fail(h, 404, "resource_not_found");
        try { await csrf.ValidateRequestAsync(h); } catch (AntiforgeryValidationException) { return await Fail(h, 400, "csrf_invalid"); }
        if (command.Id == Guid.Empty || string.IsNullOrWhiteSpace(command.Code) || command.Code.Length > 64 ||
            command.Rank?.Length > 100 || command.Capacity?.Length > 100 || command.Department?.Length > 100) return await Fail(h, 400, "validation_failed");
        var lookupPolicy = await CrewPositionPolicy.Current(h, db, vessel);
        if (!lookupPolicy.Configured) return await Fail(h, 403, "field_policy_denied");
        var rule = lookupPolicy.Positions.SingleOrDefault(x => x.TenantId == a.TenantId && x.VesselId == vessel && x.PositionId == command.Id);
        var proposed = new CrewPosition { TenantId = a.TenantId, Id = command.Id, VesselId = vessel, Code = command.Code,
            Rank = command.Rank, Capacity = command.Capacity, Department = command.Department, Provenance = rule?.Provenance ?? "UserDeclaredUnverified" };
        if (command.PolicyVersion != lookupPolicy.Version || !lookupPolicy.AllowsAt(proposed, h.UtcNow())) return await Fail(h, 403, "field_policy_denied");
        // Client UUID makes retry safe; conflicting edits cannot overwrite the existing reference.
        var old = await db.CrewPositions.SingleOrDefaultAsync(x => x.Id == command.Id, h.RequestAborted);
        if (old != null) {
            if (old.VesselId != vessel || old.Code != command.Code || old.Rank != command.Rank || old.Capacity != command.Capacity || old.Department != command.Department)
                return await Fail(h, 409, "version_conflict");
            await Observe(h, "CrewPositions", vessel); return Results.Ok(new { old.Id });
        }
        db.CrewPositions.Add(proposed);
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, "CrewSave", "Attempted", resourceId: vessel);
        try { await db.SaveChangesAsync(h.RequestAborted); return Results.Ok(new { command.Id }); }
        catch (DbUpdateException) { return await Fail(h, 409, "version_conflict"); }
    }

    internal static bool ValidInput(CrewSaveCommand command, DateTimeOffset now) => command.Id != Guid.Empty && command.FullName?.Length is not > 200 &&
        command.EmployeeNo?.Length is not > 64 && CrewIdentityData.Valid(command.FullName, command.EmployeeNo) && command.WatchGroup?.Length is not > 64 && CrewPeriod.Valid(command.From, command.To) &&
        !(command.SourceObservedAt > now);
    // The assignment rules, shared by the crew command, the import and the application of a rotation plan.
    internal static bool Writes(TrustedActor? a, Guid vessel) => a != null && Write(a, vessel);
    internal static async Task<bool> PositionAllowed(HttpContext h, PoseidonDbContext db, Guid tenant, Guid vessel, CrewPositionPolicy policy, Guid? position, string? version) => policy.AllowsReference(tenant, vessel, position, version,
        await db.CrewPositions.AsNoTracking().Where(x => x.VesselId == vessel).ToArrayAsync(h.RequestAborted), h.UtcNow());
    internal static async Task<bool> Overlaps(PoseidonDbContext db, Guid person, Guid assignment, DateOnly? from, DateOnly? to, CancellationToken ct, IQueryable<Guid>? vessels = null) => from != null &&
        // The vessel filter is added outside the predicate: EF cannot translate a test of the query itself for null.
        await (vessels == null ? db.CrewAssignments : db.CrewAssignments.Where(x => vessels.Contains(x.VesselId)))
            .AnyAsync(x => x.PersonId == person && x.Id != assignment && x.From != null && (x.To == null || from < x.To) && (to == null || x.From < to), ct);
    internal static void Declare(HttpContext h, PoseidonDbContext db, CrewAssignment assignment, CrewSaveCommand command, CrewAssignmentPolicy assignmentPolicy, CrewPositionPolicy positionPolicy, bool imported, bool preservePositionLineage)
    {
        if (command.DeclaredStatus != null) {
            assignment.Status = command.DeclaredStatus;
            assignment.AssignmentPolicyVersion = assignmentPolicy.Version;
            assignment.AssignmentPolicyFingerprint = assignmentPolicy.Fingerprint();
        }
        if (!preservePositionLineage) {
            assignment.PositionPolicyVersion = command.PositionId == null ? null : positionPolicy.Version;
            assignment.PositionPolicyFingerprint = command.PositionId == null ? null : positionPolicy.Fingerprint();
        }
        assignment.PositionId = command.PositionId; assignment.From = command.From; assignment.To = command.To;
        assignment.ContractEndDate = command.ContractEndDate; assignment.WatchGroup = command.WatchGroup; assignment.SourceObservedAt = command.SourceObservedAt?.ToUniversalTime();
        assignment.Provenance = imported ? "ImportedDeclaredUnverified" : assignment.Provenance;
        db.CrewAssignmentRevisions.Add(assignment.Snapshot(h.UtcNow()));
    }
    private static Task<IResult> Save(Guid vessel, CrewSaveCommand command, HttpContext h, PoseidonDbContext db, IAntiforgery csrf) => ApplyImport(vessel, command, h, db, csrf, false);
    internal static async Task<IResult> ApplyImport(Guid vessel, CrewSaveCommand command, HttpContext h, PoseidonDbContext db, IAntiforgery csrf, bool imported, bool preservePositionLineage = false)
    {
        var a = Actor(h); var ct = h.RequestAborted;
        if (!Write(a, vessel)) return await Fail(h, 403, "permission_denied");
        if (!await Scope(db, a, vessel, ct)) return await Fail(h, 404, "resource_not_found");
        try { await csrf.ValidateRequestAsync(h); } catch (AntiforgeryValidationException) { return await Fail(h, 400, "csrf_invalid"); }
        if ((command.FullName != null || command.EmployeeNo != null) && !IdentityWrite(a)) return await Fail(h, 403, "permission_denied");
        var identityPolicy = h.RequestServices.GetRequiredService<CrewIdentityPolicy>();
        var protection = h.RequestServices.GetRequiredService<CrewProfileProtection>();
        if (command.FullName != null || command.EmployeeNo != null) {
            if (!identityPolicy.Allows(a, true) || command.IdentityPolicyVersion != identityPolicy.Version || command.IdentityPurpose != identityPolicy.Purpose)
                return await Fail(h, 403, "field_policy_denied");
            if (!protection.Available) return await Fail(h, 503, "protected_storage_unavailable");
        }
        var assignmentPolicy = h.RequestServices.GetRequiredService<CrewAssignmentPolicy>();
        if (!assignmentPolicy.CanDeclare(command.DeclaredStatus, command.AssignmentPolicyVersion, a)) return await Fail(h, 403, "assignment_policy_denied");
        if (!ValidInput(command, h.UtcNow()))
            return await Fail(h, 400, "validation_failed");
        var key = h.Request.Headers["Idempotency-Key"].ToString();
        if (!Guid.TryParseExact(key, "D", out _)) return await Fail(h, 400, "invalid_idempotency_key");
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { vessel, command })));
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, "CrewSave", "Attempted", resourceId: vessel);
        // SERIALIZABLE plus DB exclusion constraint protects overlap and duplicate/restart races.
        await using var tx = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct) : null;
        async Task<IResult?> Replay()
        {
            var receipt = await db.CommandReceipts.AsNoTracking().SingleOrDefaultAsync(x => x.ActorId == a.Id && x.Key == key, ct);
            if (receipt == null) return null;
            if (receipt.Action != "CrewSave" || receipt.Fingerprint != fingerprint) return await Fail(h, 409, "idempotency_key_reused");
            // Replay returns opaque committed reference only, never a stale personal snapshot.
            if (!await db.CrewAssignments.AnyAsync(x => x.Id == receipt.ResourceId && x.VesselId == vessel, ct)) return await Fail(h, 404, "resource_not_found");
            return Results.Ok(new { id = receipt.ResourceId, revision = receipt.RegisterRevision, version = receipt.RegisterVersion, replayed = true });
        }
        // SSI may abort any statement (reads included) with 40001/40P01, possibly wrapped by the
        // execution strategy; a concurrent duplicate must resolve to replay or 409, never 500.
        try {
            var replay = await Replay(); if (replay != null) return replay;
            var assignment = await db.CrewAssignments.SingleOrDefaultAsync(x => x.Id == command.Id && x.VesselId == vessel, ct);
            if (assignment == null && command.BaseVersion != null || assignment != null && command.BaseVersion != assignment.Version)
                return await Fail(h, 409, "version_conflict");
            if (assignment != null && (command.PersonId != assignment.PersonId || command.FullName != null || command.EmployeeNo != null))
                return await Fail(h, 400, "invalid_request");
            var positionPolicy = await CrewPositionPolicy.Current(h, db, vessel);
            if (!await PositionAllowed(h, db, a.TenantId, vessel, positionPolicy, command.PositionId, command.PositionPolicyVersion)) return await Fail(h, 403, "field_policy_denied");
            if (command.PositionId != null && !await db.CrewPositions.AnyAsync(x => x.Id == command.PositionId && x.VesselId == vessel, ct))
                return await Fail(h, 404, "resource_not_found");
            var personId = assignment?.PersonId ?? command.PersonId ?? Guid.NewGuid();
            if (assignment == null && command.PersonId != null && !await db.CrewAssignments.AnyAsync(x => x.PersonId == personId && x.VesselId == vessel, ct))
                return await Fail(h, 404, "resource_not_found");
            if (assignment == null && command.PersonId != null && (command.FullName != null || command.EmployeeNo != null)) return await Fail(h, 400, "invalid_request");
            // Do not expose other-vessel identifiers or periods in the conflict response.
            if (await Overlaps(db, personId, command.Id, command.From, command.To, ct)) return await Fail(h, 409, "version_conflict");
            // RAD-004: an effective (onboard) declaration completes the assignment and needs all six factors PASS. The
            // result is read again here, in the transaction of the command; it never makes the decision itself. In a deployment
            // whose gate is Advisory (CrewAssignmentPolicy.SuitabilityGate) the save goes on, but the evaluation still runs and a
            // result that is not ELIGIBLE is audited with its own outcome; nothing is ever shown or recorded as eligible.
            var gate = CrewAssignmentSuitabilityEndpoints.Gate(assignment, command, assignmentPolicy);
            if (gate == CrewSuitabilityGate.PositionRequired && !assignmentPolicy.SuitabilityAdvisory)
                return await Fail(h, 409, CrewAssignmentSuitabilityEndpoints.PositionRequired);
            if (gate != CrewSuitabilityGate.None) {
                var proposed = new CrewAssignment { TenantId = a.TenantId, Id = command.Id, VesselId = vessel, PersonId = personId, PositionId = command.PositionId,
                    From = command.From, To = command.To, Status = CrewAssignmentSuitabilityEndpoints.ResultingStatus(assignment, command),
                    Provenance = imported ? "ImportedDeclaredUnverified" : assignment?.Provenance ?? "UserDeclaredUnverified", SourceObservedAt = command.SourceObservedAt?.ToUniversalTime(),
                    AssignmentPolicyVersion = command.DeclaredStatus != null ? assignmentPolicy.Version : assignment?.AssignmentPolicyVersion,
                    AssignmentPolicyFingerprint = command.DeclaredStatus != null ? assignmentPolicy.Fingerprint() : assignment?.AssignmentPolicyFingerprint };
                var suitability = await h.RequestServices.GetRequiredService<ICrewAssignmentSuitability>().EvaluateAsync(proposed, h.UtcNow(), ct);
                if (suitability.Result != CrewEligibilityStates.Eligible) {
                    if (!assignmentPolicy.SuitabilityAdvisory) return await Fail(h, 409, CrewAssignmentSuitabilityEndpoints.NotEligible);
                    await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, "CrewSave", "crew_assignment_not_eligible_advisory", resourceId: command.Id);
                }
            }
            if (assignment == null) {
                if (command.PersonId == null) {
                    var person = new Person { TenantId = a.TenantId, Id = personId,
                        Provenance = imported ? "ImportedDeclaredUnverified" : "UserDeclaredUnverified", SourceObservedAt = command.SourceObservedAt?.ToUniversalTime() };
                    try { CrewIdentityStorage.Capture(person, command.FullName, command.EmployeeNo, protection); }
                    catch (CryptographicException) { return await Fail(h, 503, "protected_storage_unavailable"); }
                    db.Persons.Add(person);
                    if (command.FullName != null || command.EmployeeNo != null) db.CrewIdentityRevisions.Add(new() { TenantId = a.TenantId, PersonId = person.Id, Revision = person.IdentityRevision,
                        PolicyVersion = identityPolicy.Version, Purpose = identityPolicy.Purpose, Operation = "Declaration", SavedAt = h.UtcNow() });
                }
                assignment = new() { TenantId = a.TenantId, Id = command.Id, VesselId = vessel, PersonId = personId };
                db.CrewAssignments.Add(assignment);
            } else assignment.Revision = checked(assignment.Revision + 1);
            Declare(h, db, assignment, command, assignmentPolicy, positionPolicy, imported, preservePositionLineage);
            await db.SaveChangesAsync(ct);
            db.CommandReceipts.Add(new() { TenantId = a.TenantId, ActorId = a.Id, Key = key, Action = "CrewSave", Fingerprint = fingerprint,
                ResourceId = assignment.Id, RegisterRevision = assignment.Revision, RegisterVersion = assignment.Version, CommittedAt = h.UtcNow() });
            await db.SaveChangesAsync(ct); if (tx != null) await tx.CommitAsync(ct);
            return Results.Ok(new { id = assignment.Id, assignment.Revision, assignment.Version, replayed = false });
        } catch (Exception e) when (tx != null && PostgresFailure.IsDatabase(e)) {
            await tx.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear();
            var state = PostgresFailure.Provider(e)?.SqlState;
            var conflict = e is DbUpdateException || state is "40001" or "40P01";
            return await Replay() ?? await Fail(h, conflict ? 409 : 503, conflict ? "version_conflict" : "service_unavailable");
        } catch (Exception e) when (tx == null && (e is DbUpdateException || PostgresFailure.IsSerialization(e))) {
            return await Fail(h, 409, "version_conflict");
        }
    }
}
