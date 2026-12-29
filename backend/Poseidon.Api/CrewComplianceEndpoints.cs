using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// ---- DTOs (S7 WP-A: DEV-048 / DEV-049 / DEV-050) ----
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrewCredentialAssertionCommand([property: JsonRequired] long CredentialRevision, [property: JsonRequired] long ExpectedSequence,
    [property: JsonRequired] Guid AuthorityId, [property: JsonRequired] string State, [property: JsonRequired] string Rationale);
public sealed record CrewCredentialAssertionDto(Guid Id, Guid CredentialId, long CredentialRevision, long Sequence, string State, Guid ActorId,
    Guid RoleId, string Duty, DateTimeOffset SavedAt, bool Current);
public sealed record CrewCredentialVerificationView(Guid CredentialId, Guid AssignmentId, long CredentialRevision, long Sequence, string Status,
    CrewCredentialAssertionDto? Latest, CrewCredentialAssertionDto[] History, CrewAuthorityDto[] Authorities, bool CanRecord, bool ActorIsDeclarer,
    bool DocumentAvailable, string[] States, string[] Blockers, string[] Qualifications);
public sealed record CrewCertificateRegisterRow(Guid CredentialId, Guid AssignmentId, Guid? PositionId, string? CertificateTypeReference,
    DateOnly? ExpiryDate, bool? EndorsementRequired, DateOnly? EndorsementExpiry, long Revision, string? AssertionState, bool AssertionCurrent, string Status,
    string? DisplayName, string NameState, string? PositionCode, string? Rank, DateOnly? IssueDate, string? VesselTypeScope, string SyncState, string? AssertionDuty, DateTimeOffset? AssertionAt);
public sealed record CrewCertificateRegister(Guid VesselId, DateOnly ReferenceDate, CrewCertificateRegisterRow[] Items, bool Truncated, string[] Qualifications);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrewCompetenceRequirementCommand([property: JsonRequired] Guid Id, uint? ExpectedVersion, [property: JsonRequired] Guid PositionId,
    [property: JsonRequired] string RequirementType, [property: JsonRequired] string Reference, [property: JsonRequired] bool Mandatory,
    int? ValidityMonths, string? VesselTypeScope, string? CargoScope, Guid? CompetenceLinkId, Guid? FamiliarizationLinkId, [property: JsonRequired] string Status)
{
    // Optional matrix fields: left out of the request fingerprint when empty, so earlier commands keep theirs.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? RequiredLevel { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? RenewalRule { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? RegulatoryReference { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? CompanyStandardReference { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Owner { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateOnly? EffectiveFrom { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateOnly? EffectiveTo { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Notes { get; init; }
    // MD-03: the tenant catalog training type of a TRAINING/FAMILIARIZATION requirement; Reference must then be its code.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Guid? TrainingTypeId { get; init; }
}
public sealed record CrewCompetenceRequirementDto(Guid Id, Guid PositionId, string? PositionCode, string RequirementType, string Reference, bool Mandatory,
    int? ValidityMonths, string? VesselTypeScope, string? CargoScope, Guid? CompetenceLinkId, Guid? FamiliarizationLinkId, string Status,
    string Provenance, long Revision, uint Version, DateTimeOffset SavedAt, string? RequiredLevel, string? RenewalRule, string? RegulatoryReference, string? CompanyStandardReference, string? Owner,
    DateOnly? EffectiveFrom, DateOnly? EffectiveTo, string? Notes, TrainingTypeRefDto? TrainingType, string TrainingTypeState, bool Waiting = false);
public sealed record CrewCompetenceMatrix(Guid VesselId, CrewCompetenceRequirementDto[] Items, bool CanWrite, string[] RequirementTypes, string[] Qualifications);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrewCompetenceRecordCommand([property: JsonRequired] Guid Id, uint? ExpectedVersion, [property: JsonRequired] Guid RequirementId,
    [property: JsonRequired] string Kind, DateOnly? CompletedOn, DateOnly? ValidUntil, string? Reference)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? CurrentLevel { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? AssessmentMethod { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ObjectiveEvidence { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? DevelopmentAction { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Notes { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public CompetenceEvidenceLink? Evidence { get; init; }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CompetenceEvidenceLink([property: JsonRequired] string Kind, [property: JsonRequired] Guid Id, [property: JsonRequired] long Revision);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrewCompetenceSignOffCommand([property: JsonRequired] long RecordRevision, [property: JsonRequired] long ExpectedSequence,
    [property: JsonRequired] Guid AuthorityId, [property: JsonRequired] string Outcome, [property: JsonRequired] string Rationale);
public sealed record CrewCompetenceSignOffDto(Guid Id, long RecordRevision, long Sequence, string Outcome, Guid ActorId, Guid RoleId, string Duty, DateTimeOffset SavedAt, bool Current);
public sealed record CrewCompetenceRecordDto(Guid Id, Guid RequirementId, string Kind, DateOnly? CompletedOn, DateOnly? ValidUntil, string? Reference,
    string Provenance, long Revision, uint Version, DateTimeOffset SavedAt, bool ActorIsRecorder, CrewCompetenceSignOffDto? SignOff,
    string? CurrentLevel, string? AssessmentMethod, string? ObjectiveEvidence, string? DevelopmentAction, string? Notes, CompetenceEvidenceLink? Evidence, string? EvidenceLabel, string? AssessorName);
public sealed record CrewCompetenceView(Guid VesselId, Guid AssignmentId, Guid? PositionId, CrewEligibilityWindow Window, CrewCompetenceRecordDto[] Records,
    CrewEligibilityResult Evaluation, CrewAuthorityDto[] Authorities, bool CanWrite, bool CanSignOff, string[] Kinds, string[] Qualifications, CrewRequirementOption[] Requirements, ManningEvidenceOption[] EvidenceOptions);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SafeManningDecisionCommand([property: JsonRequired] DateOnly From, [property: JsonRequired] DateOnly To,
    [property: JsonRequired] string EvaluationHash, [property: JsonRequired] long ExpectedSequence, [property: JsonRequired] Guid AuthorityId,
    [property: JsonRequired] string Decision, [property: JsonRequired] string Rationale,
    ManningReviewAcknowledgement[]? Acknowledgements = null, ManningDispensation[]? Dispensations = null);
public sealed record SafeManningDecisionDto(Guid Id, long Sequence, string Decision, string EvaluationState, string EvaluationHash, DateOnly WindowFrom,
    DateOnly WindowTo, Guid ActorId, Guid RoleId, string Duty, DateTimeOffset SavedAt, string[]? AcknowledgedReasonCodes = null, ManningDispensation[]? Dispensations = null);
public sealed record ManningDispensationMember(Guid AssignmentId, Guid? PositionId);
public sealed record ManningEvidenceOption(string Kind, Guid Id, long Revision, string Label);
public sealed record SafeManningView(SafeManningEvaluation Evaluation, CrewAuthorityDto[] Authorities, bool CanDecide, long Sequence,
    SafeManningDecisionDto? LatestDecision, string[] Decisions, string[]? ReviewReasonCodes = null, ManningDispensationMember[]? DispensationMembers = null,
    ManningEvidenceOption[]? EvidenceOptions = null, string[]? Posts = null, string[]? Rules = null,
    CrewManningMemberDto[]? Members = null, CrewPositionOption[]? Positions = null, MsmdDocumentDto? Msmd = null);
// A crew member in the safe manning table: the assignment, never the person record. The name follows the crew identity policy.
public sealed record CrewManningMemberDto(Guid AssignmentId, string? DisplayName, string NameState, string? PositionCode, string? Rank, string Presence);
// What the minimum safe manning document itself says, for readers of the evidence library only.
public sealed record MsmdDocumentDto(Guid Id, long Revision, string? DocumentReference, string? IssuerReference, string? WatchPattern, DateTimeOffset? ValidFrom, DateTimeOffset? ValidUntil);
public sealed record SafeManningDecisionPage(SafeManningDecisionDto[] Items, int Offset, bool HasMore);
public sealed record CrewCommandOutcome(Guid Id, long Revision, uint Version, bool Replayed);

public static partial class CrewComplianceEndpoints
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, MaxDepth = 8 };
    private static readonly string[] ManningQualifications = ["ADVISORY_EVALUATION_ONLY", "DECISION_IS_AN_ATTRIBUTED_HUMAN_RECORD", "NOT_A_GO_OR_RELEASE"];

    public static void MapCrewCompliance(this IEndpointRouteBuilder app)
    {
        var crew = app.MapGroup("/api/v1/vessels/{vessel:guid}/crew").RequireAuthorization("DirectoryRead");
        crew.MapGet("/certificates", (Guid vessel, HttpContext h, PoseidonDbContext db) => Register(vessel, h, db))
            .WithName("CrewCertificateRegister").Produces<CrewCertificateRegister>();
        crew.MapGet("/{assignment:guid}/certificates/{id:guid}/verification", (Guid vessel, Guid assignment, Guid id, HttpContext h, PoseidonDbContext db) => Verification(vessel, assignment, id, h, db))
            .WithName("CrewCredentialVerification").Produces<CrewCredentialVerificationView>();
        crew.MapPost("/{assignment:guid}/certificates/{id:guid}/verification", (Guid vessel, Guid assignment, Guid id, HttpContext h, PoseidonDbContext db) => RecordAssertion(vessel, assignment, id, h, db))
            .WithName("CrewCredentialAssertionRecord").Accepts<CrewCredentialAssertionCommand>("application/json").Produces<CrewCommandOutcome>();
        crew.MapGet("/competence-matrix", (Guid vessel, HttpContext h, PoseidonDbContext db) => Matrix(vessel, h, db))
            .WithName("CrewCompetenceMatrix").Produces<CrewCompetenceMatrix>();
        crew.MapPost("/competence-matrix", (Guid vessel, HttpContext h, PoseidonDbContext db) => SaveRequirement(vessel, h, db))
            .WithName("CrewCompetenceRequirementSave").Accepts<CrewCompetenceRequirementCommand>("application/json").Produces<CrewCommandOutcome>();
        crew.MapGet("/{assignment:guid}/competence", (Guid vessel, Guid assignment, HttpContext h, PoseidonDbContext db) => Competence(vessel, assignment, h, db))
            .WithName("CrewCompetenceGaps").Produces<CrewCompetenceView>();
        crew.MapPost("/{assignment:guid}/competence", (Guid vessel, Guid assignment, HttpContext h, PoseidonDbContext db) => SaveRecord(vessel, assignment, h, db))
            .WithName("CrewCompetenceRecordSave").Accepts<CrewCompetenceRecordCommand>("application/json").Produces<CrewCommandOutcome>();
        crew.MapPost("/{assignment:guid}/competence/{record:guid}/sign-off", (Guid vessel, Guid assignment, Guid record, HttpContext h, PoseidonDbContext db) => SignOff(vessel, assignment, record, h, db))
            .WithName("CrewCompetenceSignOff").Accepts<CrewCompetenceSignOffCommand>("application/json").Produces<CrewCommandOutcome>();
        var manning = app.MapGroup("/api/v1/vessels/{id:guid}/safe-manning").RequireAuthorization("DirectoryRead");
        manning.MapGet("/evaluate", (Guid id, HttpContext h, PoseidonDbContext db) => Evaluate(id, h, db))
            .WithName("SafeManningEvaluate").Produces<SafeManningView>();
        manning.MapGet("/decisions", (Guid id, HttpContext h, PoseidonDbContext db) => Decisions(id, h, db))
            .WithName("SafeManningDecisions").Produces<SafeManningDecisionPage>();
        manning.MapPost("/decisions", (Guid id, HttpContext h, PoseidonDbContext db) => RecordDecision(id, h, db))
            .WithName("SafeManningDecisionRecord").Accepts<SafeManningDecisionCommand>("application/json").Produces<CrewCommandOutcome>();
    }

    // ---- shared guards ----
    internal static TrustedActor? Actor(HttpContext h) => h.RequestServices.GetRequiredService<ActorResolver>().Resolve(h.User);
    internal static DateTimeOffset Now(HttpContext h) => h.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
    private static FederationSettings Settings(HttpContext h) => h.RequestServices.GetRequiredService<FederationSettings>();
    internal static bool CrewRead(TrustedActor? a) => a != null && a.CanRead && a.Permissions.Contains("crew.read");
    internal static bool CompetenceRead(TrustedActor? a) => CrewRead(a) && a!.Permissions.Contains("crew.competence.read");
    private static bool CompetenceWrite(TrustedActor? a, Guid vessel) => CompetenceRead(a) && a!.HasWriteAttribution && a.Permissions.Contains("crew.competence.write") && a.CanEditCrew(vessel);
    private static bool CompetenceAssess(TrustedActor? a) => CompetenceRead(a) && a!.HasWriteAttribution && a.Permissions.Contains("crew.competence.assess");
    internal static bool ManningRead(TrustedActor? a) => CrewRead(a) && a!.Permissions.Contains("crew.safe_manning.read");
    private static bool ManningDecide(TrustedActor? a) => ManningRead(a) && a!.HasWriteAttribution && a.Permissions.Contains("crew.safe_manning.decide");
    internal static bool CredentialVerify(TrustedActor? a, Guid vessel) => a != null && CredentialEndpoints.Permitted(a, vessel, false) && a.HasWriteAttribution && a.Permissions.Contains("crew.credential.verify");
    internal static Task<bool> InScope(PoseidonDbContext db, TrustedActor a, Guid vessel, CancellationToken ct) => a.Scope(db.Vessels.AsNoTracking()).AnyAsync(v => v.Id == vessel, ct);

    internal static async Task<IResult> Fail(HttpContext h, string action, int status, string code)
    {
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, action, code);
        return Results.Json(new { code, correlationId = h.TraceIdentifier }, statusCode: status);
    }
    // UAT QA-023 (29.12.2026): a refused value names its fields (closed names of the command, never the typed value), so the form marks
    // them instead of only "some fields are not valid".
    internal static async Task<IResult> Refused(HttpContext h, string action, string[] fields)
    {
        if (fields.Length == 0) return await Fail(h, action, 400, "validation_failed");
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, action, "validation_failed");
        return Results.Json(new { code = "validation_failed", errors = fields.Distinct(StringComparer.Ordinal).ToDictionary(f => f, _ => new[] { "validation_failed" }, StringComparer.Ordinal),
            correlationId = h.TraceIdentifier }, statusCode: 400);
    }
    // The refused field, in the shape the crew forms already show.
    internal static async Task<IResult> Fail(HttpContext h, string action, int status, string code, string field)
    {
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, action, code);
        return Results.Json(new { code, errors = new Dictionary<string, string[]> { [field] = [code] }, correlationId = h.TraceIdentifier }, statusCode: status);
    }
    internal static Task Audit(HttpContext h, string action, string result, Guid? resource) =>
        h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, action, result, resourceId: resource);

    internal static bool Text(string? value, int max, bool required) => value == null ? !required :
        value.Length <= max && (!required || !string.IsNullOrWhiteSpace(value)) && !value.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t'));
    internal static bool Code(string? value, int max) => value == null || value.Length > 0 && value.Length <= max && value.Trim() == value && !value.Any(char.IsControl);

    // Window query: optional from/to (yyyy-MM-dd); defaults to the policy reference date.
    internal static bool Window(HttpContext h, string[] extra, out CrewEligibilityWindow window, out int offset)
    {
        offset = 0;
        var today = h.RequestServices.GetRequiredService<CrewAssignmentPolicy>().ReferenceDate(Now(h)) ?? DateOnly.FromDateTime(Now(h).UtcDateTime);
        window = new(today, today);
        var q = h.Request.Query;
        if (q.Any(k => k.Value.Count != 1 || k.Key is not ("from" or "to") && !extra.Contains(k.Key))) return false;
        static bool Day(string? v, out DateOnly d) => DateOnly.TryParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d);
        var from = today; var to = today;
        if (q.ContainsKey("from") && !Day(q["from"], out from)) return false;
        if (q.ContainsKey("to") && !Day(q["to"], out to)) return false;
        if (q.ContainsKey("from") && !q.ContainsKey("to")) to = from;
        if (q.ContainsKey("offset") && (!int.TryParse(q["offset"], NumberStyles.None, CultureInfo.InvariantCulture, out offset) || offset > 100000)) return false;
        window = new(from, to);
        return true;
    }

    private static async Task<T?> Body<T>(HttpContext h, int maxBytes, int maxDepth) where T : class
    {
        if (!h.Request.HasJsonContentType()) return null;
        using var buffer = new MemoryStream();
        await SecureFilePolicy.CopyAsync(h.Request.Body, buffer, maxBytes, h.RequestAborted);
        using var document = JsonDocument.Parse(buffer.ToArray(), new() { MaxDepth = maxDepth });
        ApplicabilityEngine.RejectDuplicateKeys(document.RootElement);
        return document.RootElement.Deserialize<T>(Json);
    }

    internal sealed record Applied(IResult? Error, Guid Id = default, long Revision = 0, uint Version = 0);

    // One audited, idempotent, SERIALIZABLE command. The handler adds rows and returns the
    // committed resource; the receipt binds the key to the exact request fingerprint.
    // A null vessel is a tenant-level resource: the permitted predicate carries the tenant-wide check.
    internal static async Task<IResult> Command<T>(HttpContext h, PoseidonDbContext db, string auditAction, string receiptAction, Guid? vessel,
        Func<TrustedActor?, bool> permitted, object scope, Func<T, bool> valid, Func<TrustedActor, T, Task<Applied>> apply, Func<TrustedActor, T, Task>? prepare = null, int maxBytes = 16384, int maxDepth = 4,
        Func<T, string[]>? refusedFields = null) where T : class
    {
        h.Response.Headers.CacheControl = "no-store";
        var ct = h.RequestAborted; var actor = Actor(h);
        if (!permitted(actor)) return await Fail(h, auditAction, 403, "permission_denied");
        if (vessel is { } scoped && !await InScope(db, actor!, scoped, ct)) return await Fail(h, auditAction, 404, "resource_not_found");
        if (h.Request.Query.Count != 0) return await Fail(h, auditAction, 400, "invalid_query");
        try { await h.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(h); }
        catch (AntiforgeryValidationException) { return await Fail(h, auditAction, 403, "csrf_invalid"); }
        var keys = h.Request.Headers["Idempotency-Key"]; var key = keys.Count == 1 ? keys[0] : null;
        if (key == null || !Guid.TryParseExact(key, "D", out _)) return await Fail(h, auditAction, 400, "invalid_idempotency_key");
        T? command;
        try { command = await Body<T>(h, maxBytes, maxDepth); }
        catch (Exception e) when (e is JsonException or InvalidDataException) { command = null; }
        if (command == null) return await Fail(h, auditAction, 400, "invalid_request");
        if (!valid(command)) return await Refused(h, auditAction, refusedFields?.Invoke(command) ?? []);
        var fingerprint = RegisterStorage.Hash(JsonSerializer.Serialize(new { receiptAction, vessel, scope, command }, Json));
        async Task<IResult?> Replay() {
            var receipt = await db.CommandReceipts.AsNoTracking().SingleOrDefaultAsync(x => x.ActorId == actor!.Id && x.Key == key, ct);
            if (receipt == null) return null;
            if (receipt.Action != receiptAction || receipt.Fingerprint != fingerprint) return await Fail(h, auditAction, 409, "idempotency_key_reused");
            await Audit(h, auditAction, "Success", receipt.ResourceId);
            return Results.Ok(new CrewCommandOutcome(receipt.ResourceId, receipt.RegisterRevision ?? 0, receipt.RegisterVersion ?? 0, true));
        }
        await Audit(h, auditAction, "Attempted", vessel);
        // Reads of other modules that bring their own transaction; the write rechecks the version they belong to.
        if (prepare != null) await prepare(actor!, command);
        IDbContextTransaction? tx = null;
        try {
            tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            if (db.TenantId != actor!.TenantId) return await Fail(h, auditAction, 403, "permission_denied");
            var replay = await Replay(); if (replay != null) return replay;
            var applied = await apply(actor, command);
            if (applied.Error != null) return applied.Error;
            db.CommandReceipts.Add(new() { TenantId = actor.TenantId, ActorId = actor.Id, Key = key, Action = receiptAction, Fingerprint = fingerprint,
                ResourceId = applied.Id, RegisterRevision = applied.Revision, RegisterVersion = applied.Version, CommittedAt = Now(h) });
            await db.SaveChangesAsync(ct);
            // Fresh rights fence: the actor must still hold the same permission after the write.
            if (!permitted(Actor(h))) return await Fail(h, auditAction, 403, "permission_denied");
            await tx.CommitAsync(ct);
            await Audit(h, auditAction, "Success", applied.Id);
            return Results.Ok(new CrewCommandOutcome(applied.Id, applied.Revision, applied.Version, false));
        } catch (Exception e) when (PostgresFailure.IsDatabase(e) || e is DbUpdateException) {
            if (tx != null) await tx.RollbackAsync(CancellationToken.None);
            db.ChangeTracker.Clear();
            var conflict = e is DbUpdateException || PostgresFailure.IsConflict(e);
            return await Replay() ?? await Fail(h, auditAction, conflict ? 409 : 503, conflict ? "version_conflict" : "service_unavailable");
        } finally { if (tx != null) await tx.DisposeAsync(); }
    }

    // ---- DEV-048: credential register + independent human verification assertion ----
    internal static async Task<(CrewCredentialAssertion? Latest, bool Current)> LatestAssertion(HttpContext h, PoseidonDbContext db, Credential c, CancellationToken ct)
    {
        var latest = await db.CrewCredentialAssertions.AsNoTracking().Where(a => a.VesselId == c.VesselId && a.CredentialId == c.Id)
            .OrderByDescending(a => a.Sequence).FirstOrDefaultAsync(ct);
        return (latest, latest != null && latest.CredentialRevision == c.Revision && CrewAuthorityResolver.StillValid(Settings(h), c.TenantId, latest.ActorId,
            latest.AuthorityId, latest.RoleId, CrewAuthorityResolver.CredentialVerification, c.VesselId, Now(h)));
    }
    private static CrewCredentialAssertionDto AssertionDto(CrewCredentialAssertion a, bool current) =>
        new(a.Id, a.CredentialId, a.CredentialRevision, a.Sequence, a.State, a.ActorId, a.RoleId, a.Duty, a.SavedAt, current);
    private static async Task<bool> Declarer(PoseidonDbContext db, Credential c, Guid actor, CancellationToken ct) =>
        await PersonAccounts.All(db, actor, ct) is var self && await db.CredentialRevisions.AsNoTracking().AnyAsync(r => r.VesselId == c.VesselId && r.CredentialId == c.Id && (r.ActorId == null || self.Contains(r.ActorId.Value)), ct);

    private static async Task<IResult> Register(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        var ct = h.RequestAborted; var actor = Actor(h);
        if (actor == null || !CredentialEndpoints.Permitted(actor, vessel, false)) return await Fail(h, "CredentialRead", 403, "permission_denied");
        if (!await InScope(db, actor, vessel, ct)) return await Fail(h, "CredentialRead", 404, "resource_not_found");
        if (h.Request.Query.Count != 0) return await Fail(h, "CredentialRead", 400, "invalid_query");
        var reference = DateOnly.FromDateTime(Now(h).UtcDateTime);
        var (items, truncated) = await RegisterRows(h, db, actor, vessel, reference, 200, ct);
        await Audit(h, "CredentialRead", "Success", vessel);
        return Results.Ok(new CrewCertificateRegister(vessel, reference, items, truncated,
            ["DECLARED_DATA_UNVERIFIED_UNTIL_HUMAN_ASSERTION", "EXPIRED_OR_UNVERIFIED_NEVER_POSITIVE", "NO_CERTIFICATE_NUMBER_PROJECTED", "NAME_NEEDS_THE_IDENTITY_RIGHT",
             "DOCUMENTS_BELONG_TO_THE_PERSON", "VESSEL_FILTER_MEANS_ASSIGNED_ON_DATE"]));
    }

    // STCW-01 (53.01 §24): one row per document of each person assigned to the vessel on the reference date (planned or running).
    // The document is the person's; the assignment is only the context. Drafts are listed (they need work); cancelled and
    // superseded records are history and not listed. The fleet list reads each of its vessels with the same rule.
    internal static async Task<(CrewCertificateRegisterRow[] Items, bool Truncated)> RegisterRows(HttpContext h, PoseidonDbContext db, TrustedActor actor, Guid vessel, DateOnly reference, int limit, CancellationToken ct)
    {
        var assignments = await db.CrewAssignments.AsNoTracking().Where(a => a.VesselId == vessel && (a.To == null || a.To >= reference))
            .OrderBy(a => a.Id).Take(501).ToArrayAsync(ct);
        var people = assignments.Select(a => a.PersonId).Distinct().ToArray();
        var credentials = await db.PersonCredentials.AsNoTracking().Where(c => people.Contains(c.PersonId) && c.State != PersonCredentialStates.Cancelled && c.State != PersonCredentialStates.Superseded)
            .OrderBy(c => c.ExpiryDate == null).ThenBy(c => c.ExpiryDate).ThenBy(c => c.Id).Take(limit * 2 + 1).ToArrayAsync(ct);
        var ids = credentials.Select(c => c.Id).ToArray();
        var catalog = await PersonCredentialFacts.CatalogAsync(db, credentials, ct);
        var authorized = await PersonCredentialFacts.AuthorizedAsync(db, h.RequestServices.GetRequiredService<FederationSettings>(), credentials, Now(h), ct);
        var decisions = (await db.PersonCredentialVerifications.AsNoTracking().Where(v => ids.Contains(v.CredentialId)).ToArrayAsync(ct))
            .GroupBy(v => v.CredentialId).ToDictionary(g => g.Key, g => g.OrderByDescending(v => v.Sequence).First());
        // Position texts and names belong to the crew list; a name also needs the identity right of the crew identity policy.
        var posts = CrewRead(actor) ? await db.CrewPositions.AsNoTracking().Where(p => p.VesselId == vessel).ToDictionaryAsync(p => p.Id, ct) : [];
        var names = CrewRead(actor) ? await CrewPlanningEndpoints.Names(h, db, actor, people, ct) : [];
        var items = new List<CrewCertificateRegisterRow>();
        foreach (var c in credentials)
            foreach (var assignment in assignments.Where(a => a.PersonId == c.PersonId).Take(1))
            {
                var fact = PersonCredentialFacts.Fact(c, catalog, authorized); var decision = decisions.GetValueOrDefault(c.Id);
                var post = assignment.PositionId is { } p ? posts.GetValueOrDefault(p) : null; var name = names.GetValueOrDefault(c.PersonId);
                var status = c.State == PersonCredentialStates.Draft ? "DRAFT_NOT_SUBMITTED" : CrewEligibilityPolicy.CredentialStatus(fact, reference);
                items.Add(new(c.Id, assignment.Id, assignment.PositionId, c.TypeCode, c.ExpiryDate, fact.EndorsementRequired, c.EndorsementExpiry, c.Revision,
                    fact.AssertionState, fact.AssertionCurrent, status, name?.DisplayName, name?.NameState ?? "Restricted", post?.Code, post?.Rank, c.IssueDate,
                    c.VesselTypeScope, "Unknown", decision == null ? null : "HR", decision?.RecordedAt));
            }
        return (items.Take(limit).ToArray(), items.Count > limit || credentials.Length > limit * 2 || assignments.Length > 500);
    }

    private static async Task<IResult> Verification(Guid vessel, Guid assignment, Guid id, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        var ct = h.RequestAborted; var actor = Actor(h);
        if (actor == null || !CredentialEndpoints.Permitted(actor, vessel, false)) return await Fail(h, "CredentialVerificationRead", 403, "permission_denied");
        if (!await InScope(db, actor, vessel, ct)) return await Fail(h, "CredentialVerificationRead", 404, "resource_not_found");
        if (h.Request.Query.Count != 0) return await Fail(h, "CredentialVerificationRead", 400, "invalid_query");
        var c = await db.Credentials.AsNoTracking().SingleOrDefaultAsync(x => x.VesselId == vessel && x.AssignmentId == assignment && x.Id == id, ct);
        if (c == null) return await Fail(h, "CredentialVerificationRead", 404, "resource_not_found");
        var document = c.DocumentReference is { } file && await CrewFileEndpoints.AuthorizedDocument(vessel, assignment, file, h, db);
        if (c.DocumentReference != null && !document) return await Fail(h, "CredentialVerificationRead", 404, "resource_not_found");
        var history = await db.CrewCredentialAssertions.AsNoTracking().Where(a => a.VesselId == vessel && a.CredentialId == id)
            .OrderByDescending(a => a.Sequence).Take(25).ToArrayAsync(ct);
        var (latest, current) = await LatestAssertion(h, db, c, ct);
        var declarer = await Declarer(db, c, actor.Id, ct);
        var authorities = CredentialVerify(actor, vessel) ? CrewAuthorityResolver.Resolve(Settings(h), actor, vessel, CrewAuthorityResolver.CredentialVerification, Now(h)) : [];
        var blockers = new List<string>();
        if (!document) blockers.Add("CREDENTIAL_DOCUMENT_REQUIRED");
        if (declarer) blockers.Add("SEPARATION_OF_DUTIES_DECLARER_CANNOT_VERIFY");
        if (authorities.Length == 0) blockers.Add("NO_CURRENT_VERIFICATION_APPOINTMENT");
        var fact = new CrewCredentialFact(c.Id, c.CertificateTypeReference, c.ExpiryDate, c.EndorsementRequired, c.EndorsementExpiry, latest?.State, current);
        await Audit(h, "CredentialVerificationRead", "Success", id);
        return Results.Ok(new CrewCredentialVerificationView(c.Id, assignment, c.Revision, latest?.Sequence ?? 0,
            CrewEligibilityPolicy.CredentialStatus(fact, DateOnly.FromDateTime(Now(h).UtcDateTime)), latest == null ? null : AssertionDto(latest, current),
            history.Select(a => AssertionDto(a, a.Id == latest?.Id && current)).ToArray(), CrewAuthorityResolver.Dto(authorities),
            blockers.Count == 0, declarer, document, CrewCompetenceStorage.AssertionStates, blockers.ToArray(),
            ["RECORDED_HUMAN_ASSERTION_ONLY", "NOT_LEGAL_CERTIFICATE_STATUS", "DECLARER_NEVER_VERIFIES"]));
    }

    private static Task<IResult> RecordAssertion(Guid vessel, Guid assignment, Guid id, HttpContext h, PoseidonDbContext db) =>
        Command<CrewCredentialAssertionCommand>(h, db, "CredentialVerificationCommand", "CrewCredentialAssertionRecord", vessel, a => CredentialVerify(a, vessel), new { assignment, id },
            c => c.CredentialRevision > 0 && c.ExpectedSequence >= 0 && c.AuthorityId != Guid.Empty && CrewCompetenceStorage.AssertionStates.Contains(c.State) && Text(c.Rationale, 2000, true),
            async (actor, command) => {
                var ct = h.RequestAborted; var now = Now(h);
                var c = await db.Credentials.AsNoTracking().SingleOrDefaultAsync(x => x.VesselId == vessel && x.AssignmentId == assignment && x.Id == id, ct);
                if (c == null) return new(await Fail(h, "CredentialVerificationCommand", 404, "resource_not_found"));
                // STCW-01: this assertion qualifies the assignment-scoped evidence binding of the regulatory input chain. It is not the person
                // document verification (POST /api/v1/hr/person-credentials/{id}/verifications) and never marks the person record verified.
                if (c.Revision != command.CredentialRevision) return new(await Fail(h, "CredentialVerificationCommand", 409, "version_conflict"));
                if (c.DocumentReference is not { } file || !await CrewFileEndpoints.AuthorizedDocument(vessel, assignment, file, h, db))
                    return new(await Fail(h, "CredentialVerificationCommand", 403, "credential_document_required"));
                var grant = CrewAuthorityResolver.Resolve(Settings(h), actor, vessel, CrewAuthorityResolver.CredentialVerification, now).SingleOrDefault(g => g.Id == command.AuthorityId);
                if (grant == null) return new(await Fail(h, "CredentialVerificationCommand", 403, "human_authority_required"));
                // SoD: whoever declared any revision (or an unattributed historical revision) never verifies it.
                if (await Declarer(db, c, actor.Id, ct)) return new(await Fail(h, "CredentialVerificationCommand", 403, "separation_of_duties"));
                // NP-02 QA4: the holder never verifies the own credential, with any account (ended links count); an account without a person link cannot be told apart.
                if (await IsPerson(db, actor.Id, c.PersonId, ct)) return new(await Fail(h, "CredentialVerificationCommand", 409, "credential_holder_cannot_verify"));
                // NP-02 QA5: symmetric; every declarer account must be resolved to a person as well (PersonAccounts.Distinct).
                if (await PersonAccounts.Distinct(db, actor.Id, await db.CredentialRevisions.AsNoTracking().Where(r => r.VesselId == vessel && r.CredentialId == id).Select(r => r.ActorId).Distinct().ToArrayAsync(ct), ct) is { } distinct)
                    return new(await Fail(h, "CredentialVerificationCommand", PersonAccounts.Status(distinct), distinct == PersonAccounts.SamePerson ? "separation_of_duties" : distinct));
                var sequence = await db.CrewCredentialAssertions.Where(a => a.VesselId == vessel && a.CredentialId == id).MaxAsync(a => (long?)a.Sequence, ct) ?? 0;
                if (sequence != command.ExpectedSequence) return new(await Fail(h, "CredentialVerificationCommand", 409, "version_conflict"));
                var row = new CrewCredentialAssertion { TenantId = actor.TenantId, Id = Guid.NewGuid(), VesselId = vessel, CredentialId = id, CredentialRevision = c.Revision,
                    Sequence = sequence + 1, State = command.State, ActorId = actor.Id, RoleId = grant.RoleId, AuthorityId = grant.Id, Duty = grant.Duty,
                    AuthorityHash = CrewAuthorityResolver.Hash(grant, actor), Rationale = command.Rationale, SavedAt = now };
                db.CrewCredentialAssertions.Add(row);
                await db.SaveChangesAsync(ct);
                return new(null, row.Id, row.Sequence, 0);
            });

    // ---- DEV-049: training-position/competence matrix and gap reasons ----
    private static CrewCompetenceRequirementDto RequirementDto(CrewCompetenceRequirement r, string? code, IReadOnlyDictionary<Guid, TrainingTypeRefDto> types) => new(r.Id, r.PositionId, code, r.RequirementType, r.Reference,
        r.Mandatory, r.ValidityMonths, r.VesselTypeScope, r.CargoScope, r.CompetenceLinkId, r.FamiliarizationLinkId, r.Status, r.Provenance, r.Revision, r.Version, r.SavedAt,
        r.RequiredLevel, r.RenewalRule, r.RegulatoryReference, r.CompanyStandardReference, r.Owner, r.EffectiveFrom, r.EffectiveTo, r.Notes,
        r.TrainingTypeId is { } type ? types.GetValueOrDefault(type) : null, TrainingTypePolicy.MatrixLinkState(r.RequirementType, r.TrainingTypeId));

    private static async Task<IResult> Matrix(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        var ct = h.RequestAborted; var actor = Actor(h);
        if (!CompetenceRead(actor)) return await Fail(h, "CrewCompetenceRead", 403, "permission_denied");
        if (!await InScope(db, actor!, vessel, ct)) return await Fail(h, "CrewCompetenceRead", 404, "resource_not_found");
        if (h.Request.Query.Count != 0) return await Fail(h, "CrewCompetenceRead", 400, "invalid_query");
        var rows = await db.CrewCompetenceRequirements.AsNoTracking().Where(r => r.VesselId == vessel)
            .OrderBy(r => r.PositionId).ThenBy(r => r.RequirementType).ThenBy(r => r.Reference).Take(500).ToArrayAsync(ct);
        var codes = await db.CrewPositions.AsNoTracking().Where(p => p.VesselId == vessel).ToDictionaryAsync(p => p.Id, p => p.Code, ct);
        var types = await TrainingTypeEndpoints.Refs(db, rows.Select(r => r.TrainingTypeId), ct);
        var waiting = (await ReadinessEasing.Requirements(db, vessel, ct)).Select(r => r.Id).ToHashSet();
        await Audit(h, "CrewCompetenceRead", "Success", vessel);
        return Results.Ok(new CrewCompetenceMatrix(vessel, rows.Select(r => RequirementDto(r, codes.GetValueOrDefault(r.PositionId), types) with { Waiting = waiting.Contains(r.Id) }).ToArray(),
            CompetenceWrite(actor, vessel), CrewRequirementTypes.All, ["OPERATOR_DECLARED_MATRIX_NOT_APPROVED_CATALOG", "TRAINING_COMPLETION_IS_NOT_COMPETENCE"]));
    }

    private static Task<IResult> SaveRequirement(Guid vessel, HttpContext h, PoseidonDbContext db) =>
        Command<CrewCompetenceRequirementCommand>(h, db, "CrewCompetenceCommand", "CrewCompetenceRequirementSave", vessel, a => CompetenceWrite(a, vessel), new { },
            c => c.Id != Guid.Empty && c.PositionId != Guid.Empty && CrewRequirementTypes.All.Contains(c.RequirementType) && Text(c.Reference, 200, true) && c.Reference.Trim() == c.Reference &&
                c.ValidityMonths is null or (>= 1 and <= 240) && Code(c.VesselTypeScope, 100) && Code(c.CargoScope, 100) &&
                Code(c.RequiredLevel, 100) && Code(c.RenewalRule, 200) && Code(c.RegulatoryReference, 200) && Code(c.CompanyStandardReference, 200) && Code(c.Owner, 100) && Text(c.Notes, 2000, false) &&
                !(c.EffectiveFrom != null && c.EffectiveTo != null && c.EffectiveTo < c.EffectiveFrom) &&
                CrewCompetenceStorage.RequirementStatuses.Contains(c.Status) && c.CompetenceLinkId != c.Id && c.FamiliarizationLinkId != c.Id &&
                c.CompetenceLinkId != Guid.Empty && c.FamiliarizationLinkId != Guid.Empty &&
                (c.TrainingTypeId == null || c.TrainingTypeId != Guid.Empty && TrainingTypePolicy.AppliesTo(c.RequirementType)),
            async (actor, command) => {
                var ct = h.RequestAborted; const string audit = "CrewCompetenceCommand";
                if (!await db.CrewPositions.AnyAsync(p => p.VesselId == vessel && p.Id == command.PositionId, ct)) return new(await Fail(h, audit, 404, "resource_not_found"));
                foreach (var (link, type, field) in new[] { (command.CompetenceLinkId, CrewRequirementTypes.Competence, "competenceLinkId"), (command.FamiliarizationLinkId, CrewRequirementTypes.Familiarization, "familiarizationLinkId") })
                    if (link is { } linked && !await db.CrewCompetenceRequirements.AnyAsync(r => r.VesselId == vessel && r.Id == linked && r.RequirementType == type, ct))
                        return new(await Fail(h, audit, 400, "linked_resource_unavailable", field));
                var row = await db.CrewCompetenceRequirements.SingleOrDefaultAsync(r => r.Id == command.Id, ct);
                if (row == null && command.ExpectedVersion != null || row != null && (row.VesselId != vessel || row.Version != command.ExpectedVersion))
                    return new(await Fail(h, audit, 409, "version_conflict"));
                if (row != null && (row.PositionId != command.PositionId || row.RequirementType != command.RequirementType))
                    return new(await Fail(h, audit, 400, "invalid_request"));
                // MD-03: a chosen catalog type must be this tenant's and Active (a row keeps the type it already carries, also when
                // deactivated); the Reference is then the type's code. Without a type the Reference stays free text (review required).
                var reference = command.Reference;
                // QA MD-03 #5: a save without trainingTypeId keeps the row's type while the reference is still that type's code.
                var typeId = command.TrainingTypeId;
                if (typeId == null && row?.TrainingTypeId is { } current)
                    typeId = TrainingTypePolicy.RetainedLink(null, current,
                        await db.TrainingTypes.AsNoTracking().Where(t => t.Id == current).Select(t => t.Code).SingleOrDefaultAsync(ct), command.Reference);
                if (typeId is { } chosen)
                {
                    var (type, rejection) = await TrainingTypeEndpoints.Choose(db, chosen, row?.TrainingTypeId, ct);
                    if (rejection == TrainingTypePolicy.InactiveSelection) return new(await Fail(h, audit, 409, TrainingTypePolicy.InactiveSelection, "trainingTypeId"));
                    if (rejection != null) return new(await Fail(h, audit, 400, "linked_resource_unavailable", "trainingTypeId"));
                    if (!TrainingTypePolicy.CodeMatches(command.Reference, type!.Code)) return new(await Fail(h, audit, 400, "validation_failed", "reference"));
                    reference = type.Code;
                }
                if (row == null) {
                    row = new() { TenantId = actor.TenantId, Id = command.Id, VesselId = vessel, PositionId = command.PositionId, RequirementType = command.RequirementType };
                    db.CrewCompetenceRequirements.Add(row);
                } else row.Revision = checked(row.Revision + 1);
                var before = row.Revision > 1 ? ReadinessEasing.Requirement(row) : null;
                row.Reference = reference; row.TrainingTypeId = typeId; row.Mandatory = command.Mandatory; row.ValidityMonths = command.ValidityMonths;
                row.VesselTypeScope = command.VesselTypeScope; row.CargoScope = command.CargoScope; row.CompetenceLinkId = command.CompetenceLinkId;
                row.FamiliarizationLinkId = command.FamiliarizationLinkId; row.RequiredLevel = command.RequiredLevel; row.RenewalRule = command.RenewalRule;
                row.RegulatoryReference = command.RegulatoryReference; row.CompanyStandardReference = command.CompanyStandardReference; row.Owner = command.Owner;
                row.EffectiveFrom = command.EffectiveFrom; row.EffectiveTo = command.EffectiveTo; row.Notes = command.Notes; row.Status = command.Status; row.Provenance = "UserDeclaredUnverified";
                row.ActorId = actor.Id; row.SavedAt = Now(h);
                // Retired, weakened or narrowed by one person: the earlier requirement counts until a second person confirms.
                if (before != null && ReadinessEasingPolicy.RequirementEases(before, ReadinessEasing.Requirement(row))) await ReadinessEasing.Note(db, ReadinessEasingPolicy.Requirement, vessel, row.Id, before, actor.Id, row.SavedAt, ct);
                await db.SaveChangesAsync(ct);
                return new(null, row.Id, row.Revision, row.Version);
            });

    private static async Task<IResult> Competence(Guid vessel, Guid assignment, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        var ct = h.RequestAborted; var actor = Actor(h);
        if (!CompetenceRead(actor)) return await Fail(h, "CrewCompetenceRead", 403, "permission_denied");
        if (!await InScope(db, actor!, vessel, ct)) return await Fail(h, "CrewCompetenceRead", 404, "resource_not_found");
        if (!Window(h, [], out var window, out _) || !window.Valid) return await Fail(h, "CrewCompetenceRead", 400, "evaluation_window_invalid");
        var owner = await db.CrewAssignments.AsNoTracking().SingleOrDefaultAsync(a => a.VesselId == vessel && a.Id == assignment, ct);
        if (owner == null) return await Fail(h, "CrewCompetenceRead", 404, "resource_not_found");
        var evaluator = h.RequestServices.GetRequiredService<CrewEligibilityEvaluator>();
        var evaluation = await evaluator.CoreAsync(owner, window, Now(h), ct);
        var records = await db.CrewCompetenceRecords.AsNoTracking().Where(r => r.VesselId == vessel && r.AssignmentId == assignment).OrderBy(r => r.RequirementId).ThenBy(r => r.Id).Take(200).ToArrayAsync(ct);
        var ids = records.Select(r => r.Id).ToArray();
        var signOffs = (await db.CrewCompetenceSignOffs.AsNoTracking().Where(s => s.VesselId == vessel && ids.Contains(s.RecordId)).ToArrayAsync(ct))
            .GroupBy(s => s.RecordId).ToDictionary(g => g.Key, g => g.OrderByDescending(s => s.Sequence).First());
        var now = Now(h);
        var authorities = CompetenceAssess(actor) ? CrewAuthorityResolver.Resolve(Settings(h), actor, vessel, CrewAuthorityResolver.CompetenceAssessment, now) : [];
        var recorders = await Recorders(db, ids, ct); var assessors = await AccountNames(h, db, actor!, signOffs.Values.Select(s => s.ActorId), ct); var evidence = await EvidenceLabels(db, actor!, vessel, records, ct);
        var dtos = records.Select(r => {
            var s = signOffs.GetValueOrDefault(r.Id);
            var current = s != null && s.RecordRevision == r.Revision && CrewAuthorityResolver.StillValid(Settings(h), r.TenantId, s.ActorId, s.AuthorityId, s.RoleId, CrewAuthorityResolver.CompetenceAssessment, vessel, now);
            return new CrewCompetenceRecordDto(r.Id, r.RequirementId, r.Kind, r.CompletedOn, r.ValidUntil, r.Reference, r.Provenance, r.Revision, r.Version, r.SavedAt,
                r.ActorId == actor!.Id || recorders.Contains((r.Id, actor.Id)), s == null ? null : new(s.Id, s.RecordRevision, s.Sequence, s.Outcome, s.ActorId, s.RoleId, s.Duty, s.SavedAt, current),
                r.CurrentLevel, r.AssessmentMethod, r.ObjectiveEvidence, r.DevelopmentAction, r.Notes, r.EvidenceId is { } document ? new(r.EvidenceKind!, document, r.EvidenceRevision!.Value) : null, evidence.GetValueOrDefault(r.Id),
                s == null ? null : assessors.GetValueOrDefault(s.ActorId));
        }).ToArray();
        var requirements = await db.CrewCompetenceRequirements.AsNoTracking().Where(r => r.VesselId == vessel && r.PositionId == owner.PositionId).OrderBy(r => r.Reference).ThenBy(r => r.Id).Take(500)
            .Select(r => new CrewRequirementOption(r.Id, r.PositionId, r.RequirementType, r.Reference)).ToArrayAsync(ct);
        await Audit(h, "CrewCompetenceRead", "Success", assignment);
        return Results.Ok(new CrewCompetenceView(vessel, assignment, owner.PositionId, window, dtos, evaluation, CrewAuthorityResolver.Dto(authorities),
            CompetenceWrite(actor, vessel), authorities.Length > 0 && HumanMembership.Is(h, actor!) && !await IsPerson(db, actor!.Id, owner.PersonId, ct), CrewCompetenceKinds.All,
            ["TRAINING_COMPLETION_IS_NOT_COMPETENCE", "SIGN_OFF_IS_A_HUMAN_RECORD", "RECORDER_NEVER_SIGNS_OFF", "ADVISORY_ONLY"], requirements, CompetenceWrite(actor, vessel) ? await EvidenceOptions(db, actor!, vessel, ct) : []));
    }

    private static Task<IResult> SaveRecord(Guid vessel, Guid assignment, HttpContext h, PoseidonDbContext db) =>
        Command<CrewCompetenceRecordCommand>(h, db, "CrewCompetenceCommand", "CrewCompetenceRecordSave", vessel, a => CompetenceWrite(a, vessel), new { assignment },
            c => c.Id != Guid.Empty && c.RequirementId != Guid.Empty && CrewCompetenceKinds.All.Contains(c.Kind) && Text(c.Reference, 200, false) &&
                Code(c.CurrentLevel, 100) && (c.AssessmentMethod == null || CompetenceDefinitionPolicy.EvidenceTypes.Contains(c.AssessmentMethod)) && Text(c.ObjectiveEvidence, 4000, false) &&
                Text(c.DevelopmentAction, 2000, false) && Text(c.Notes, 2000, false) && (c.Evidence == null || CrewCompetenceStorage.EvidenceKinds.Contains(c.Evidence.Kind) && c.Evidence.Id != Guid.Empty && c.Evidence.Revision > 0) &&
                !(c.CompletedOn != null && c.ValidUntil != null && c.ValidUntil < c.CompletedOn) &&
                !(c.CompletedOn > DateOnly.FromDateTime(Now(h).UtcDateTime)),
            async (actor, command) => {
                var ct = h.RequestAborted; const string audit = "CrewCompetenceCommand";
                var owner = await db.CrewAssignments.AsNoTracking().SingleOrDefaultAsync(a => a.VesselId == vessel && a.Id == assignment, ct);
                if (owner == null) return new(await Fail(h, audit, 404, "resource_not_found"));
                var requirement = await db.CrewCompetenceRequirements.AsNoTracking().SingleOrDefaultAsync(r => r.VesselId == vessel && r.Id == command.RequirementId && r.Status == "ACTIVE", ct);
                if (requirement == null || requirement.PositionId != owner.PositionId) return new(await Fail(h, audit, 400, "competence_requirement_unavailable"));
                // Credential-backed requirements are satisfied only by credentials (DEV-048). Training
                // completion may support a competence requirement but never satisfies it.
                var allowed = CrewCompetenceKinds.For(requirement.RequirementType);
                if (allowed == "" || command.Kind != allowed && !(requirement.RequirementType == CrewRequirementTypes.Competence && command.Kind == CrewCompetenceKinds.TrainingCompletion))
                    return new(await Fail(h, audit, 400, "validation_failed"));
                var row = await db.CrewCompetenceRecords.SingleOrDefaultAsync(r => r.Id == command.Id, ct);
                if (row == null && command.ExpectedVersion != null || row != null && (row.VesselId != vessel || row.AssignmentId != assignment || row.Version != command.ExpectedVersion))
                    return new(await Fail(h, audit, 409, "version_conflict"));
                if (row != null && (row.RequirementId != command.RequirementId || row.Kind != command.Kind)) return new(await Fail(h, audit, 400, "invalid_request"));
                // A new or changed link must be readable for the person who sets it; an unchanged one stays as it was saved.
                if (command.Evidence is { } link && (row == null || row.EvidenceKind != link.Kind || row.EvidenceId != link.Id || row.EvidenceRevision != link.Revision) &&
                    !await EvidenceReadable(db, actor, vessel, link, ct)) return new(await Fail(h, audit, 422, "linked_resource_unavailable", "evidence"));
                if (row == null) {
                    row = new() { TenantId = actor.TenantId, Id = command.Id, VesselId = vessel, AssignmentId = assignment, PersonId = owner.PersonId,
                        RequirementId = command.RequirementId, Kind = command.Kind };
                    db.CrewCompetenceRecords.Add(row);
                } else row.Revision = checked(row.Revision + 1);
                row.CompletedOn = command.CompletedOn; row.ValidUntil = command.ValidUntil; row.Reference = command.Reference;
                row.CurrentLevel = command.CurrentLevel; row.AssessmentMethod = command.AssessmentMethod; row.ObjectiveEvidence = command.ObjectiveEvidence; row.DevelopmentAction = command.DevelopmentAction;
                row.Notes = command.Notes; row.EvidenceKind = command.Evidence?.Kind; row.EvidenceId = command.Evidence?.Id; row.EvidenceRevision = command.Evidence?.Revision;
                row.Provenance = "UserDeclaredUnverified"; row.ActorId = actor.Id; row.SavedAt = Now(h);
                await db.SaveChangesAsync(ct);
                return new(null, row.Id, row.Revision, row.Version);
            });

    private static Task<IResult> SignOff(Guid vessel, Guid assignment, Guid record, HttpContext h, PoseidonDbContext db) =>
        Command<CrewCompetenceSignOffCommand>(h, db, "CrewCompetenceCommand", "CrewCompetenceSignOff", vessel, CompetenceAssess, new { assignment, record },
            c => c.RecordRevision > 0 && c.ExpectedSequence >= 0 && c.AuthorityId != Guid.Empty && CrewCompetenceStorage.SignOffOutcomes.Contains(c.Outcome) && Text(c.Rationale, 2000, true),
            async (actor, command) => {
                var ct = h.RequestAborted; const string audit = "CrewCompetenceCommand"; var now = Now(h);
                var row = await db.CrewCompetenceRecords.AsNoTracking().SingleOrDefaultAsync(r => r.VesselId == vessel && r.AssignmentId == assignment && r.Id == record, ct);
                if (row == null) return new(await Fail(h, audit, 404, "resource_not_found"));
                if (row.Revision != command.RecordRevision) return new(await Fail(h, audit, 409, "version_conflict"));
                var grant = CrewAuthorityResolver.Resolve(Settings(h), actor, vessel, CrewAuthorityResolver.CompetenceAssessment, now).SingleOrDefault(g => g.Id == command.AuthorityId);
                if (grant == null) return new(await Fail(h, audit, 403, "human_authority_required"));
                // Nobody who saved any version of this record signs it off, and nobody signs off a record about themselves.
                if (!HumanMembership.Is(h, actor)) return new(await Fail(h, audit, 403, "permission_denied"));
                // NP-02 QA5: symmetric; every recorder account must be resolved to a person as well (PersonAccounts.Distinct).
                var distinct = await PersonAccounts.Distinct(db, actor.Id, [row.ActorId, .. (await Recorders(db, [record], ct)).Select(r => (Guid?)r.Actor)], ct);
                if (distinct == PersonAccounts.SamePerson || await IsPerson(db, actor.Id, row.PersonId, ct)) return new(await Fail(h, audit, 403, "separation_of_duties"));
                if (distinct != null) return new(await Fail(h, audit, 409, distinct));
                // The document that the record relies on must still be there for a confirmation; "not confirmed" always stays possible.
                if (command.Outcome == "CONFIRMED" && row.EvidenceId is { } document && !await EvidenceUsable(db, vessel, new(row.EvidenceKind!, document, row.EvidenceRevision!.Value), ct))
                    return new(await Fail(h, audit, 422, "linked_resource_unavailable", "evidence"));
                var sequence = await db.CrewCompetenceSignOffs.Where(s => s.VesselId == vessel && s.RecordId == record).MaxAsync(s => (long?)s.Sequence, ct) ?? 0;
                if (sequence != command.ExpectedSequence) return new(await Fail(h, audit, 409, "version_conflict"));
                var signOff = new CrewCompetenceSignOff { TenantId = actor.TenantId, Id = Guid.NewGuid(), VesselId = vessel, RecordId = record, RecordRevision = row.Revision,
                    Sequence = sequence + 1, Outcome = command.Outcome, ActorId = actor.Id, RoleId = grant.RoleId, AuthorityId = grant.Id, Duty = grant.Duty,
                    AuthorityHash = CrewAuthorityResolver.Hash(grant, actor), Rationale = command.Rationale, SavedAt = now };
                db.CrewCompetenceSignOffs.Add(signOff);
                await db.SaveChangesAsync(ct);
                return new(null, signOff.Id, signOff.Sequence, 0);
            });

    // ---- DEV-050: advisory Safe Manning evaluation and the human decision record ----
    private static SafeManningDecisionDto DecisionDto(CrewSafeManningDecision d) => new(d.Id, d.Sequence, d.Decision, d.EvaluationState, d.EvaluationHash,
        d.WindowFrom, d.WindowTo, d.ActorId, d.RoleId, d.Duty, d.SavedAt,
        (JsonSerializer.Deserialize<ManningReviewAcknowledgement[]>(d.AcknowledgementsJson, Json) ?? []).Select(a => a.ReasonCode).ToArray(),
        JsonSerializer.Deserialize<ManningDispensation[]>(d.DispensationsJson, Json) ?? []);
    private static readonly string[] ManningRules = ["SOLAS_V_14_MSMD_ISSUED_BY_FLAG_ADMINISTRATION", "A_1047_27_MANNED_ACCORDING_TO_MSMD",
        "STCW_ART_VIII_DISPENSATION_ONLY_BY_ADMINISTRATION", "NOT_ELIGIBLE_ACCEPTANCE_REQUIRES_DISPENSATION_RECORD", "REVIEW_REQUIRED_ACCEPTANCE_REQUIRES_PER_REASON_ACKNOWLEDGEMENT",
        "MASTER_CHIEF_ENGINEER_DISPENSATION_ONLY_FORCE_MAJEURE", "CREWING_DIFFICULTY_IS_NOT_A_GROUND", "DISPENSATION_LINK_IS_NOT_VERIFICATION"];
    private static async Task<ManningEvidenceOption[]> EvidenceOptions(PoseidonDbContext db, TrustedActor actor, Guid vessel, CancellationToken ct)
    {
        var options = new List<ManningEvidenceOption>();
        if (ControlEvidenceEndpoints.Read(actor))
            options.AddRange((await OperationEquipmentCommands.Visible(db, actor, db.ControlEvidenceRevisions.AsNoTracking()).Where(r => r.VesselId == vessel && r.Kind == "Evidence" &&
                    db.ControlEvidenceHeads.Any(x => x.VesselId == r.VesselId && x.Kind == r.Kind && x.Id == r.Id && x.Revision == r.Revision && x.WithdrawnAt == null))
                .OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id).Take(50).Select(r => new { r.Id, r.Revision, r.Lifecycle, r.ContentJson }).ToArrayAsync(ct))
                .Select(r => new ManningEvidenceOption("EVIDENCE", r.Id, r.Revision, EvidenceText(r.ContentJson, r.Lifecycle, r.Revision))));
        var isps = ControlledDocumentEndpoints.Isps(actor); // DEV-114: ISPS-sensitive documents stay hidden without document.isps.read.
        if (ControlledDocumentEndpoints.CanReadDocuments(actor))
            options.AddRange((await db.ControlledDocuments.AsNoTracking().Where(d => d.VesselId == vessel && d.CurrentRevision != null && d.DisposalState == "NONE" && (!d.IspsRestricted || isps))
                .OrderBy(d => d.Code).Take(50).Select(d => new { d.Id, d.Code, d.Title, Revision = d.CurrentRevision!.Value }).ToArrayAsync(ct))
                .Select(d => new ManningEvidenceOption("CONTROLLED_DOCUMENT", d.Id, d.Revision, DocumentText(d.Code, d.Title, d.Revision))));
        return options.ToArray();
    }
    private static string EvidenceText(string content, string lifecycle, long revision) =>
        ReferenceText.Join(ReferenceText.Short(JsonSerializer.Deserialize<ControlEvidenceContent>(content, JsonSerializerOptions.Web)?.Title), lifecycle + " r" + revision);
    private static string DocumentText(string code, string title, long revision) => ReferenceText.Join(code, ReferenceText.Short(title), "r" + revision);
    // The pinned dispensation document must exist at the exact revision and be readable now.
    private static async Task<bool> EvidenceReadable(PoseidonDbContext db, TrustedActor actor, Guid vessel, CompetenceEvidenceLink d, CancellationToken ct) => d.Kind switch {
        "EVIDENCE" => ControlEvidenceEndpoints.Read(actor) && await NotWithdrawn(db, vessel, d.Id, ct) && await OperationEquipmentCommands.Visible(db, actor, db.ControlEvidenceRevisions.AsNoTracking())
            .AnyAsync(r => r.VesselId == vessel && r.Kind == "Evidence" && r.Id == d.Id && r.Revision == d.Revision, ct),
        "CONTROLLED_DOCUMENT" => ControlledDocumentEndpoints.CanReadDocuments(actor) &&
            await db.ControlledDocuments.AsNoTracking().AnyAsync(x => x.VesselId == vessel && x.Id == d.Id && x.DisposalState == "NONE" && (!x.IspsRestricted || ControlledDocumentEndpoints.Isps(actor)), ct) &&
            await db.ControlledDocumentRevisions.AsNoTracking().AnyAsync(r => r.VesselId == vessel && r.DocumentId == d.Id && r.Revision == d.Revision, ct),
        _ => false
    };
    private static Task<bool> NotWithdrawn(PoseidonDbContext db, Guid vessel, Guid id, CancellationToken ct) => db.ControlEvidenceHeads.AsNoTracking().AnyAsync(x => x.VesselId == vessel && x.Kind == "Evidence" && x.Id == id && x.WithdrawnAt == null, ct);
    // The same link at the final step: it needs the record, not the reading right of the person who decides. A newer revision is accepted.
    private static async Task<bool> EvidenceUsable(PoseidonDbContext db, Guid vessel, CompetenceEvidenceLink d, CancellationToken ct) => d.Kind == "EVIDENCE"
        ? await NotWithdrawn(db, vessel, d.Id, ct) && await db.ControlEvidenceRevisions.AsNoTracking().AnyAsync(r => r.VesselId == vessel && r.Kind == "Evidence" && r.Id == d.Id && r.Revision == d.Revision, ct)
        : await db.ControlledDocuments.AsNoTracking().AnyAsync(x => x.VesselId == vessel && x.Id == d.Id && x.DisposalState == "NONE" && x.CurrentRevision != null, ct) &&
            await db.ControlledDocumentRevisions.AsNoTracking().AnyAsync(r => r.VesselId == vessel && r.DocumentId == d.Id && r.Revision == d.Revision, ct);
    // Names of linked documents only for readers of the owning module; everyone else sees that a link exists.
    internal static async Task<Dictionary<Guid, string>> EvidenceLabels(PoseidonDbContext db, TrustedActor actor, Guid vessel, IEnumerable<CrewCompetenceRecord> records, CancellationToken ct)
    {
        var linked = records.Where(r => r.EvidenceId != null).ToArray(); var labels = new Dictionary<Guid, string>(); if (linked.Length == 0) return labels;
        var ids = linked.Select(r => r.EvidenceId!.Value).Distinct().ToArray();
        var evidence = ControlEvidenceEndpoints.Read(actor) ? await OperationEquipmentCommands.Visible(db, actor, db.ControlEvidenceRevisions.AsNoTracking()).Where(r => r.VesselId == vessel && r.Kind == "Evidence" && ids.Contains(r.Id))
            .Select(r => new { r.Id, r.Revision, r.Lifecycle, r.ContentJson }).ToArrayAsync(ct) : [];
        var isps = ControlledDocumentEndpoints.Isps(actor);
        var documents = ControlledDocumentEndpoints.CanReadDocuments(actor) ? await db.ControlledDocuments.AsNoTracking().Where(d => d.VesselId == vessel && ids.Contains(d.Id) && (!d.IspsRestricted || isps))
            .Select(d => new { d.Id, d.Code, d.Title }).ToArrayAsync(ct) : [];
        foreach (var r in linked)
            if ((r.EvidenceKind == "EVIDENCE" ? evidence.Where(e => e.Id == r.EvidenceId && e.Revision == r.EvidenceRevision).Select(e => EvidenceText(e.ContentJson, e.Lifecycle, e.Revision)).FirstOrDefault() : documents.Where(d => d.Id == r.EvidenceId).Select(d => DocumentText(d.Code, d.Title, r.EvidenceRevision ?? 0)).FirstOrDefault()) is { } label)
                labels[r.Id] = label;
        return labels;
    }
    // Every account that saved a version of these records, from the command receipts.
    internal static async Task<HashSet<(Guid Record, Guid Actor)>> Recorders(PoseidonDbContext db, Guid[] records, CancellationToken ct) =>
        [.. (await db.CommandReceipts.AsNoTracking().Where(r => r.Action == "CrewCompetenceRecordSave" && records.Contains(r.ResourceId)).Select(r => new { r.ResourceId, r.ActorId }).Distinct().ToArrayAsync(ct)).Select(r => (r.ResourceId, r.ActorId))];
    // Every approved link of the account counts, also an ended one: an account that once was this person stays this person for separation of duties.
    private static Task<bool> IsPerson(PoseidonDbContext db, Guid account, Guid person, CancellationToken ct) => db.HrPersonAccounts.AsNoTracking().AnyAsync(l => l.ApprovedBy != null && l.AccountId == account && l.PersonId == person, ct);
    // Which person an account belongs to is personnel data, and the name of that person follows the crew identity policy.
    internal static async Task<Dictionary<Guid, string>> AccountNames(HttpContext h, PoseidonDbContext db, TrustedActor actor, IEnumerable<Guid> accounts, CancellationToken ct)
    {
        var ids = accounts.Distinct().ToArray(); if (ids.Length == 0 || !actor.Permissions.Contains("hr.employment.read") || !CrewRead(actor)) return [];
        var links = (await db.HrPersonAccounts.AsNoTracking().Where(l => l.State == "Active" && ids.Contains(l.AccountId)).Select(l => new { l.AccountId, l.PersonId }).ToArrayAsync(ct))
            .GroupBy(l => l.AccountId).Where(g => g.Select(l => l.PersonId).Distinct().Count() == 1).ToDictionary(g => g.Key, g => g.First().PersonId);
        var names = await CrewPlanningEndpoints.Names(h, db, actor, links.Values, ct);
        return links.Where(l => names.GetValueOrDefault(l.Value)?.DisplayName != null).ToDictionary(l => l.Key, l => names[l.Value].DisplayName!);
    }

    private static async Task<IResult> Evaluate(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        var ct = h.RequestAborted; var actor = Actor(h);
        if (!ManningRead(actor)) return await Fail(h, "SafeManningRead", 403, "permission_denied");
        if (!await InScope(db, actor!, vessel, ct)) return await Fail(h, "SafeManningRead", 404, "resource_not_found");
        if (!Window(h, [], out var window, out _) || !window.Valid) return await Fail(h, "SafeManningRead", 400, "evaluation_window_invalid");
        var evaluation = await h.RequestServices.GetRequiredService<ICrewEligibilityEvaluator>().EvaluateVesselAsync(actor!, vessel, window, ct);
        var latest = await db.CrewSafeManningDecisions.AsNoTracking().Where(d => d.VesselId == vessel).OrderByDescending(d => d.Sequence).FirstOrDefaultAsync(ct);
        var authorities = ManningDecide(actor) ? CrewAuthorityResolver.Resolve(Settings(h), actor, vessel, CrewAuthorityResolver.SafeManningDecision, Now(h)) : [];
        await Audit(h, "SafeManningRead", "Success", vessel);
        var evidence = authorities.Length > 0 && evaluation.State == CrewEligibilityStates.NotEligible ? await EvidenceOptions(db, actor!, vessel, ct) : [];
        // Names and position texts for the people and posts of this evaluation; they are no part of the evaluation and its hash.
        var crew = await CrewPlanningEndpoints.Members(h, db, actor!, vessel, window, ct);
        var positions = await db.CrewPositions.AsNoTracking().Where(p => p.VesselId == vessel).OrderBy(p => p.Code).Take(200).Select(p => new CrewPositionOption(p.Id, p.Code, p.Rank)).ToArrayAsync(ct);
        var msmd = evaluation.MsmdId is { } document && evaluation.MsmdRevision is { } revision && OperationEquipmentCommands.Read(actor!)
            ? await OperationEquipmentCommands.Visible(db, actor!, db.ControlEvidenceRevisions.AsNoTracking()).Where(r => r.VesselId == vessel && r.Kind == "Evidence" && r.Id == document && r.Revision == revision).Select(r => r.ContentJson).SingleOrDefaultAsync(ct) is { } text &&
              JsonSerializer.Deserialize<ControlEvidenceContent>(text, RegulatoryQualificationEndpoints.Json) is { Msmd: { } m } content ? new MsmdDocumentDto(document, revision, m.DocumentReference, m.IssuerReference, m.WatchPattern, content.ValidFrom, content.ValidUntil) : null : null;
        return Results.Ok(new SafeManningView(evaluation, CrewAuthorityResolver.Dto(authorities), authorities.Length > 0, latest?.Sequence ?? 0,
            latest == null ? null : DecisionDto(latest), CrewCompetenceStorage.Decisions, SafeManningDecisionPolicy.ReviewReasonCodes(evaluation),
            SafeManningDecisionPolicy.NotEligibleMembers(evaluation).Select(m => new ManningDispensationMember(m.AssignmentId, m.PositionId)).ToArray(),
            evidence, SafeManningDecisionPolicy.Posts, ManningRules, [.. crew.Members.Select(m => new CrewManningMemberDto(m.AssignmentId, m.DisplayName, m.NameState, m.PositionCode, m.Rank, m.Presence))], positions, msmd));
    }

    private static async Task<IResult> Decisions(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        var ct = h.RequestAborted; var actor = Actor(h);
        if (!ManningRead(actor)) return await Fail(h, "SafeManningRead", 403, "permission_denied");
        if (!await InScope(db, actor!, vessel, ct)) return await Fail(h, "SafeManningRead", 404, "resource_not_found");
        if (h.Request.Query.Any(q => q.Key != "offset") || !Window(h, ["offset"], out _, out var offset)) return await Fail(h, "SafeManningRead", 400, "invalid_query");
        var rows = await db.CrewSafeManningDecisions.AsNoTracking().Where(d => d.VesselId == vessel).OrderByDescending(d => d.Sequence).Skip(offset).Take(26).ToArrayAsync(ct);
        await Audit(h, "SafeManningRead", "Success", vessel);
        return Results.Ok(new SafeManningDecisionPage(rows.Take(25).Select(DecisionDto).ToArray(), offset, rows.Length > 25));
    }

    private static Task<IResult> RecordDecision(Guid vessel, HttpContext h, PoseidonDbContext db) =>
        Command<SafeManningDecisionCommand>(h, db, "SafeManningCommand", "SafeManningDecisionRecord", vessel, ManningDecide, new { },
            c => new CrewEligibilityWindow(c.From, c.To).Valid && c.EvaluationHash is { Length: 64 } && c.EvaluationHash.All(char.IsAsciiHexDigit) &&
                c.ExpectedSequence >= 0 && c.AuthorityId != Guid.Empty && CrewCompetenceStorage.Decisions.Contains(c.Decision) && Text(c.Rationale, 2000, true) &&
                (c.Acknowledgements?.Length ?? 0) <= 64 && (c.Dispensations?.Length ?? 0) <= 64 &&
                (c.Acknowledgements ?? []).All(a => a != null && a.ReasonCode != null && Code(a.ReasonCode, 64)) && (c.Dispensations ?? []).All(d => d != null && d.Post != null && d.EvidenceKind != null),
            async (actor, command) => {
                var ct = h.RequestAborted; const string audit = "SafeManningCommand"; var now = Now(h);
                var grant = CrewAuthorityResolver.Resolve(Settings(h), actor, vessel, CrewAuthorityResolver.SafeManningDecision, now).SingleOrDefault(g => g.Id == command.AuthorityId);
                if (grant == null) return new(await Fail(h, audit, 403, "human_authority_required"));
                // The decision is taken against the exact advisory outcome the human saw.
                var window = new CrewEligibilityWindow(command.From, command.To);
                var evaluation = await h.RequestServices.GetRequiredService<ICrewEligibilityEvaluator>().EvaluateVesselAsync(actor, vessel, window, ct);
                if (!string.Equals(evaluation.Hash, command.EvaluationHash, StringComparison.OrdinalIgnoreCase)) return new(await Fail(h, audit, 409, "evaluation_stale"));
                var sequence = await db.CrewSafeManningDecisions.Where(d => d.VesselId == vessel).MaxAsync(d => (long?)d.Sequence, ct) ?? 0;
                if (sequence != command.ExpectedSequence) return new(await Fail(h, audit, 409, "version_conflict"));
                // SOLAS V/14 + A.1047(27) + STCW Art. VIII: NOT_ELIGIBLE needs a linked flag-Administration
                // dispensation per negative; REVIEW_REQUIRED needs a per-reason onboard acknowledgement.
                ManningReviewAcknowledgement[] acknowledgements = command.Acknowledgements ?? [];
                ManningDispensation[] dispensations = command.Dispensations ?? [];
                var positionIds = dispensations.Select(d => d.PositionId).Distinct().ToArray();
                var positionText = (await db.CrewPositions.AsNoTracking().Where(p => p.VesselId == vessel && positionIds.Contains(p.Id)).ToArrayAsync(ct))
                    .ToDictionary(p => p.Id, p => string.Join(' ', new[] { p.Code, p.Rank, p.Capacity }.Where(x => x != null)));
                var refusal = SafeManningDecisionPolicy.Refusal(evaluation, command.Decision, acknowledgements, dispensations, id => positionText.GetValueOrDefault(id));
                if (refusal == "validation_failed") return new(await Fail(h, audit, 400, "validation_failed"));
                if (refusal != null) return new(await Fail(h, audit, 422, refusal));
                foreach (var dispensation in dispensations)
                    if (!await EvidenceReadable(db, actor, vessel, new(dispensation.EvidenceKind, dispensation.EvidenceId, dispensation.EvidenceRevision), ct)) return new(await Fail(h, audit, 422, SafeManningDecisionPolicy.DispensationRequired));
                var row = new CrewSafeManningDecision { TenantId = actor.TenantId, Id = Guid.NewGuid(), VesselId = vessel, Sequence = sequence + 1, Decision = command.Decision,
                    EvaluationState = evaluation.State, EvaluationHash = evaluation.Hash, WindowFrom = command.From, WindowTo = command.To, ActorId = actor.Id,
                    RoleId = grant.RoleId, AuthorityId = grant.Id, Duty = grant.Duty, AuthorityHash = CrewAuthorityResolver.Hash(grant, actor),
                    Rationale = command.Rationale, SavedAt = now, AcknowledgementCount = acknowledgements.Length, DispensationCount = dispensations.Length,
                    AcknowledgementsJson = JsonSerializer.Serialize(acknowledgements.OrderBy(a => a.ReasonCode, StringComparer.Ordinal), Json),
                    DispensationsJson = JsonSerializer.Serialize(dispensations.OrderBy(d => d.AssignmentId), Json) };
                db.CrewSafeManningDecisions.Add(row);
                await db.SaveChangesAsync(ct);
                return new(null, row.Id, row.Sequence, 0);
            });
}
