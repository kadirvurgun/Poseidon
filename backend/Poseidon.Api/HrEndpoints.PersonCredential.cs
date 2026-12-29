using System.Security.Cryptography;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// STCW-01 (53.01 §11–12, §24, §26; PO-20261219-01 #1/#4/#5/#10; PO-20261219-02 "Kişi belgesi"). A personnel document is entered once
// on the person and read by every assignment. HR/crewing declare and verify (PO answer); the declarer never verifies; a scanned file is
// required for a decision. POSEIDON never states that the issuing administration considers a document valid.
public sealed record PersonCredentialDto(Guid Id, Guid PersonId, string? TypeCode, string? Number, string? NumberAbsentReason, string? Issuer, string? IssuingCountryCode,
    DateOnly? IssueDate, string? ExpiryKind, DateOnly? ExpiryDate, string? NoExpiryReason, string? Limitations, string? VesselTypeScope, string? StcwReference,
    string? EndorsementNumber, DateOnly? EndorsementExpiry, string? Notes, string State, string AlertState, string Badge, int? DaysLeft, int? Tier, string[] Reasons,
    Guid? EvidenceFileId, Guid? SupersedesCredentialId, Guid? SupersededById, Guid? LegacyCredentialId, string Provenance, long Revision, uint Version,
    DateTimeOffset CreatedAt, DateTimeOffset? SubmittedAt, bool CanEdit, bool CanSubmit, bool CanVerify, bool CanRenew, string[] SubmitBlockers);
public sealed record PersonCredentialSummaryDto(int Total, int Critical, int RenewalDue, int Expired, int ReviewRequired, int Unverified);
public sealed record PersonCredentialListDto(Guid PersonId, HrPersonLabelDto? Person, PersonCredentialDto[] Items, PersonCredentialSummaryDto Summary, DateOnly ReferenceDate,
    bool CanCreate, int[] Tiers, string[] ExpiryKinds, string[] Qualifications);
public sealed record PersonCredentialHistoryDto(long Revision, string Action, string State, string ActorId, DateTimeOffset RecordedAt);
public sealed record PersonCredentialVerificationDto(Guid Id, long CredentialRevision, long Sequence, string Decision, string? ReasonCode, string ActorId, DateTimeOffset RecordedAt);
public sealed record PersonCredentialFileDto(Guid Id, string Name, string Mime, long Length, string State, bool Current, DateTimeOffset CreatedAt, uint Version);
public sealed record PersonCredentialDetailDto(PersonCredentialDto Credential, PersonCredentialHistoryDto[] History, PersonCredentialVerificationDto[] Verifications,
    PersonCredentialFileDto[] Files, bool CanUpload, bool CanOpenFiles, bool FilesAvailable, long MaxBytes, string[] AllowedTypes, string[] RejectReasons, string[] VerifyBlockers);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PersonCredentialSaveCommand(uint? ExpectedVersion, string? TypeCode, string? Number, string? NumberAbsentReason, string? Issuer, string? IssuingCountryCode,
    DateOnly? IssueDate, string? ExpiryKind, DateOnly? ExpiryDate, string? NoExpiryReason, string? Limitations, string? VesselTypeScope, string? StcwReference,
    string? EndorsementNumber, DateOnly? EndorsementExpiry, string? Notes)
{
    public PersonCredentialDraft Draft() => new(TypeCode, Number, NumberAbsentReason, Issuer, IssuingCountryCode, IssueDate, ExpiryKind, ExpiryDate, NoExpiryReason,
        Limitations, VesselTypeScope, StcwReference, EndorsementNumber, EndorsementExpiry, Notes);
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PersonCredentialStepCommand(uint? ExpectedVersion, string? Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
// AuthorityId (UAT 23.12): the CredentialVerification appointment under which a Verified decision is given; without it the server takes the one appointment
// the verifier holds now (the lowest id when several). A Verified decision without any current appointment is recorded but never counts as current.
public sealed record PersonCredentialVerifyCommand(uint? ExpectedVersion, long? CredentialRevision, string? Decision, string? ReasonCode, string? Rationale, Guid? EvidenceFileId,
    Guid? AuthorityId = null);

public static partial class HrEndpoints
{
    internal const string CredentialRead = "crew.certificate.read", CredentialWrite = "crew.certificate.write", CredentialVerify = "crew.credential.verify";
    private const string CredentialFileRead = "crew.documents.read";

    private static void MapPersonCredentials(RouteGroupBuilder g)
    {
        g.MapGet("/people/{id:guid}/credentials", (Guid id, HttpContext h) => ListPersonCredentials(id, h)).WithName("HrListPersonCredentials")
            .WithSummary("Personnel documents (STCW, medical, identity, training) of one person; ships and assignments read them from here")
            .Produces<PersonCredentialListDto>().Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);
        g.MapGet("/person-credentials/{id:guid}", (Guid id, HttpContext h) => GetPersonCredential(id, h)).WithName("HrGetPersonCredential")
            .Produces<PersonCredentialDetailDto>().Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);
        Command<PersonCredentialSaveCommand, PersonCredentialDto>(g.MapPost("/people/{id:guid}/credentials", (Guid id, HttpContext h) =>
            Run<PersonCredentialSaveCommand>(h, "PersonCredentialSave", CredentialWrite, id, null, CreateCredential, CredentialRepresentation)), "HrCreatePersonCredential");
        Command<PersonCredentialSaveCommand, PersonCredentialDto>(g.MapPut("/person-credentials/{id:guid}", (Guid id, HttpContext h) =>
            Run<PersonCredentialSaveCommand>(h, "PersonCredentialSave", CredentialWrite, id, null, UpdateCredential, CredentialRepresentation)), "HrUpdatePersonCredential");
        Command<PersonCredentialStepCommand, PersonCredentialDto>(g.MapPost("/person-credentials/{id:guid}/submit", (Guid id, HttpContext h) =>
            Run<PersonCredentialStepCommand>(h, "PersonCredentialSubmit", CredentialWrite, id, null, SubmitCredential, CredentialRepresentation)), "HrSubmitPersonCredential");
        Command<PersonCredentialStepCommand, PersonCredentialDto>(g.MapPost("/person-credentials/{id:guid}/renew", (Guid id, HttpContext h) =>
            Run<PersonCredentialStepCommand>(h, "PersonCredentialRenew", CredentialWrite, id, null, RenewCredential, CredentialRepresentation)), "HrRenewPersonCredential");
        Command<PersonCredentialStepCommand, PersonCredentialDto>(g.MapPost("/person-credentials/{id:guid}/cancel", (Guid id, HttpContext h) =>
            Run<PersonCredentialStepCommand>(h, "PersonCredentialCancel", CredentialWrite, id, null, CancelCredential, CredentialRepresentation)), "HrCancelPersonCredential");
        Command<PersonCredentialVerifyCommand, PersonCredentialDto>(g.MapPost("/person-credentials/{id:guid}/verifications", (Guid id, HttpContext h) =>
            Run<PersonCredentialVerifyCommand>(h, "PersonCredentialVerify", CredentialVerify, id, null, VerifyCredential, CredentialRepresentation)), "HrVerifyPersonCredential");

        Command<HrContractFileStageCommand, PersonCredentialFileDto>(g.MapPost("/person-credentials/{id:guid}/files", (Guid id, HttpContext h) =>
            Run<HrContractFileStageCommand>(h, "PersonCredentialFileStage", CredentialWrite, id, null, StageCredentialFile, CredentialFileRepresentation)).WithFileRateLimit(FileTransferKind.Upload), "HrStagePersonCredentialFile");
        g.MapPut("/person-credentials/{id:guid}/files/{file:guid}/bytes", (Guid id, Guid file, HttpContext h) => UploadCredentialFile(id, file, h)).WithFileRateLimit(FileTransferKind.Upload).WithName("HrUploadPersonCredentialFile")
            .WithSummary("Upload the declared bytes of the scanned document; they are validated and scanned before they are accepted").Accepts<byte[]>("image/png", "image/jpeg", "application/pdf")
            .Produces<PersonCredentialFileDto>().ProducesProblem(400).Produces(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).Produces(503);
        g.MapPost("/person-credentials/{id:guid}/files/{file:guid}/access", (Guid id, Guid file, HttpContext h) => CredentialFileAccess(id, file, h)).WithFileRateLimit(FileTransferKind.Download).WithName("HrIssuePersonCredentialFileAccess")
            .Produces<HrContractFileAccessDto>().Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);
        g.MapGet("/person-credentials/{id:guid}/files/{file:guid}/bytes", (Guid id, Guid file, HttpContext h) => DownloadCredentialFile(id, file, h)).WithFileRateLimit(FileTransferKind.Download).WithName("HrDownloadPersonCredentialFile")
            .Produces<byte[]>(contentType: "application/octet-stream").Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);
    }

    private static DateOnly Today(HttpContext h) => DateOnly.FromDateTime(Clock(h).UtcDateTime);

    // Duplicate review: the same person holds another current record with the same type and normalized number.
    private static bool DuplicateOf(PersonCredential x, IEnumerable<PersonCredential> all) => x.NormalizedNumber != null && x.TypeCode != null &&
        all.Any(o => o.Id != x.Id && o.TypeCode == x.TypeCode && o.NormalizedNumber == x.NormalizedNumber && o.Id != x.SupersedesCredentialId && o.SupersedesCredentialId != x.Id &&
            o.State is not (PersonCredentialStates.Cancelled or PersonCredentialStates.Superseded or PersonCredentialStates.Rejected));

    // Who declared a revision of this record (or of the record it renews) never decides it.
    private static async Task<HashSet<string>> Declarers(PoseidonDbContext db, PersonCredential x, CancellationToken ct)
    {
        var actors = await db.PersonCredentialRevisions.AsNoTracking().Where(r => r.CredentialId == x.Id && r.Action != "Verify").Select(r => r.ActorId).ToListAsync(ct);
        actors.Add(x.CreatedBy); if (x.SubmittedBy != null) actors.Add(x.SubmittedBy);
        return actors.ToHashSet(StringComparer.Ordinal);
    }

    // SEC-HARDEN-20261225 (06-HR-FIN-05): the verifier is another PERSON. Refused: a declarer account; any account ever linked (approved link, ended ones too)
    // to the document's own person (IsOwn rule of leave/placement/contracts); and any account that shares a linked person with a declarer account
    // (PersonAccounts), so a colleague's entry or a second sign-in account does not let anybody verify their own certificate.
    private static async Task<bool> CredentialConflicted(PoseidonDbContext db, Guid account, PersonCredential x, HashSet<string> declarers, CancellationToken ct) =>
        declarers.Contains(account.ToString()) || (await OwnPersons(db, account, ct)).Contains(x.PersonId) ||
        await PersonAccounts.Same(db, account, declarers.Select(d => Guid.TryParse(d, out var g) ? g : (Guid?)null), ct);

    internal static PersonCredentialDto CredentialDto(HttpContext h, TrustedActor? a, PersonCredential x, IReadOnlyCollection<PersonCredential> siblings, DateOnly today, bool declarer = false)
    {
        var duplicate = DuplicateOf(x, siblings);
        var alert = PersonCredentialPolicy.Alert(x.State, x.ExpiryKind, x.ExpiryDate, x.EndorsementExpiry, today, null, duplicate);
        var blockers = PersonCredentialPolicy.SubmitErrors(x.Draft(), today, null, null).Select(e => e.Key + ":" + e.Value[0]).Order(StringComparer.Ordinal).ToArray();
        var writes = a != null && Writes(a, CredentialWrite);
        var verifies = a != null && Decides(h, a, CredentialVerify);
        var supersededBy = siblings.FirstOrDefault(o => o.SupersedesCredentialId == x.Id && o.State is not (PersonCredentialStates.Cancelled or PersonCredentialStates.Rejected))?.Id;
        return new(x.Id, x.PersonId, x.TypeCode, x.Number, x.NumberAbsentReason, x.Issuer, x.IssuingCountryCode, x.IssueDate, x.ExpiryKind, x.ExpiryDate, x.NoExpiryReason,
            x.Limitations, x.VesselTypeScope, x.StcwReference, x.EndorsementNumber, x.EndorsementExpiry, x.Notes, x.State, alert.State, PersonCredentialPolicy.Badge(alert),
            alert.DaysLeft, alert.Tier, alert.Reasons, x.EvidenceFileId, x.SupersedesCredentialId, supersededBy, x.LegacyCredentialId, x.Provenance, x.Revision, x.Version,
            x.CreatedAt, x.SubmittedAt, writes && PersonCredentialStates.Editable.Contains(x.State), writes && PersonCredentialStates.Editable.Contains(x.State) && blockers.Length == 0,
            verifies && x.State == PersonCredentialStates.Submitted && !declarer && x.EvidenceFileId != null,
            writes && x.State is PersonCredentialStates.Verified or PersonCredentialStates.Submitted && supersededBy == null, blockers);
    }

    private static async Task<IResult> ListPersonCredentials(Guid id, HttpContext h)
    {
        h.Response.Headers.CacheControl = "no-store";
        var (actor, denied) = await Reader(h, CredentialRead, id); if (denied != null) return denied;
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        var person = await db.Persons.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (person == null) return await Fail(h, ReadAction, 404, "resource_not_found", id);
        var rows = await db.PersonCredentials.AsNoTracking().Where(x => x.PersonId == id).OrderBy(x => x.TypeCode).ThenByDescending(x => x.IssueDate).ThenBy(x => x.Id).Take(500).ToArrayAsync(ct);
        var today = Today(h);
        // SEC-HARDEN-20261225 (06-HR-FIN-05): the documents of the reader's own person are never offered for verification to that reader.
        var own = (await OwnPersons(db, actor!.Id, ct)).Contains(id);
        var items = rows.Select(x => CredentialDto(h, actor, x, rows, today, own)).ToArray();
        var current = items.Where(x => x.State is not (PersonCredentialStates.Cancelled or PersonCredentialStates.Superseded)).ToArray();
        var summary = new PersonCredentialSummaryDto(current.Length, current.Count(x => x.Badge == "CRITICAL"), current.Count(x => x.Badge == "RENEWAL_DUE"),
            current.Count(x => x.AlertState == PersonCredentialAlertStates.Expired), current.Count(x => x.AlertState is PersonCredentialAlertStates.ReviewRequired or PersonCredentialAlertStates.Blocking),
            current.Count(x => x.State != PersonCredentialStates.Verified));
        return await Found(h, new PersonCredentialListDto(id, Label(h, actor!, person), items, summary, today, Writes(actor!, CredentialWrite),
            PersonCredentialPolicy.DefaultTiers, PersonCredentialExpiryKinds.All,
            ["ENTERED_ONCE_ON_THE_PERSON", "ASSIGNMENTS_READ_ONLY", "DECLARER_NEVER_VERIFIES", "NOT_ADMINISTRATION_STATUS"]), id);
    }

    // A command answers with the record itself (top-level id, as every HR command); the detail with history is read separately.
    private static async Task<object?> CredentialRepresentation(Ctx c, Guid id) => (await CredentialDetail(c.Http, c.Actor, c.Db, id, c.Ct))?.Credential;

    private static async Task<PersonCredentialDetailDto?> CredentialDetail(HttpContext h, TrustedActor a, PoseidonDbContext db, Guid id, CancellationToken ct)
    {
        var x = await db.PersonCredentials.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, ct);
        if (x == null) return null;
        var siblings = await db.PersonCredentials.AsNoTracking().Where(r => r.PersonId == x.PersonId).Take(500).ToArrayAsync(ct);
        var declarers = await Declarers(db, x, ct);
        var declarer = await CredentialConflicted(db, a.Id, x, declarers, ct);
        var history = await db.PersonCredentialRevisions.AsNoTracking().Where(r => r.CredentialId == id).OrderByDescending(r => r.Revision).Take(50)
            .Select(r => new PersonCredentialHistoryDto(r.Revision, r.Action, r.State, r.ActorId, r.RecordedAt)).ToArrayAsync(ct);
        var decisions = await db.PersonCredentialVerifications.AsNoTracking().Where(r => r.CredentialId == id).OrderByDescending(r => r.Sequence).Take(25)
            .Select(r => new PersonCredentialVerificationDto(r.Id, r.CredentialRevision, r.Sequence, r.Decision, r.ReasonCode, r.ActorId, r.RecordedAt)).ToArrayAsync(ct);
        var files = await db.PersonCredentialFiles.AsNoTracking().Where(f => f.CredentialId == id).OrderByDescending(f => f.CreatedAt).ThenBy(f => f.Id).Take(20).ToArrayAsync(ct);
        var (settings, ready) = (h.RequestServices.GetRequiredService<SecureFileSettings>(), SecureFileEndpoints.Ready(h));
        var dto = CredentialDto(h, a, x, siblings, Today(h), declarer);
        var blockers = new List<string>();
        if (x.State != PersonCredentialStates.Submitted) blockers.Add("CREDENTIAL_NOT_SUBMITTED");
        if (x.EvidenceFileId == null) blockers.Add("CREDENTIAL_DOCUMENT_REQUIRED");
        if (declarer) blockers.Add("SEPARATION_OF_DUTIES_DECLARER_CANNOT_VERIFY");
        if (!Decides(h, a, CredentialVerify)) blockers.Add("CREDENTIAL_VERIFY_RIGHT_REQUIRED");
        return new(dto, history, decisions, files.Select(f => new PersonCredentialFileDto(f.Id, CredentialFileName(f.Mime), f.Mime, f.Length, f.State, f.Id == x.EvidenceFileId, f.CreatedAt, f.Version)).ToArray(),
            ready && PersonCredentialStates.Editable.Append(PersonCredentialStates.Submitted).Contains(x.State) && Writes(a, CredentialWrite),
            ready && Allowed(a, CredentialFileRead), ready, ready ? settings.MaxBytes : 0, settings.AllowedTypes, PersonCredentialDecisions.RejectReasons, blockers.ToArray());
    }

    private static async Task<IResult> GetPersonCredential(Guid id, HttpContext h)
    {
        h.Response.Headers.CacheControl = "no-store";
        var (actor, denied) = await Reader(h, CredentialRead, id); if (denied != null) return denied;
        return await Found(h, await CredentialDetail(h, actor!, h.RequestServices.GetRequiredService<PoseidonDbContext>(), id, h.RequestAborted), id);
    }

    private static void CredentialEvent(Ctx c, PersonCredential x, string action, string? reason = null) => c.Db.PersonCredentialRevisions.Add(new()
    {
        TenantId = x.TenantId, CredentialId = x.Id, Revision = x.Revision, Action = action, State = x.State, ActorId = c.ActorId, RecordedAt = c.Now,
        Reason = PersonCredentialPolicy.Clean(reason)
    });

    private static async Task<Outcome> CreateCredential(Ctx c, Guid? personId, Guid? _, PersonCredentialSaveCommand cmd)
    {
        if (cmd.ExpectedVersion != null) return Outcome.Fail(400, "validation_failed", Errors(("expectedVersion", "must_be_null_on_create")));
        if (!await c.Db.Persons.AnyAsync(p => p.Id == personId, c.Ct)) return Outcome.Fail(404, "resource_not_found");
        var errors = PersonCredentialPolicy.DraftErrors(cmd.Draft());
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        var row = new PersonCredential { TenantId = c.Actor.TenantId, Id = Guid.NewGuid(), PersonId = personId!.Value, CreatedBy = c.ActorId, CreatedAt = c.Now };
        row.Capture(cmd.Draft());
        c.Db.PersonCredentials.Add(row);
        CredentialEvent(c, row, "Create");
        return Outcome.Ok(row.Id);
    }

    private static async Task<Outcome> UpdateCredential(Ctx c, Guid? id, Guid? _, PersonCredentialSaveCommand cmd)
    {
        var row = await c.Db.PersonCredentials.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        var errors = PersonCredentialPolicy.DraftErrors(cmd.Draft());
        if (cmd.ExpectedVersion is null) errors["expectedVersion"] = ["required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (!PersonCredentialStates.Editable.Contains(row.State)) return Outcome.Fail(409, "credential_not_editable");
        row.Capture(cmd.Draft());
        // Correcting a rejected record starts a new draft revision; the rejection stays in history.
        (row.State, row.Revision) = (PersonCredentialStates.Draft, checked(row.Revision + 1));
        CredentialEvent(c, row, "Update");
        return Outcome.Ok(row.Id);
    }

    private static async Task<Outcome> SubmitCredential(Ctx c, Guid? id, Guid? _, PersonCredentialStepCommand cmd)
    {
        var row = await c.Db.PersonCredentials.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (row.State != PersonCredentialStates.Draft) return Outcome.Fail(409, "invalid_transition");
        // STCW-02: the type is chosen from the published catalog; its rules (expiry may be absent, endorsement required) apply here.
        var type = row.TypeCode == null ? null : await c.Db.CredentialTypes.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Code == row.TypeCode && x.State == CredentialTypePolicy.Active, c.Ct);
        var errors = PersonCredentialPolicy.SubmitErrors(row.Draft(), Today(c.Http), type?.NoExpiryAllowed, type?.EndorsementRequired);
        if (row.TypeCode != null && type == null) errors.TryAdd("typeCode", ["credential_type_not_published"]);
        if (errors.Count > 0) return Outcome.Fail(422, "credential_incomplete", errors);
        (row.State, row.SubmittedBy, row.SubmittedAt, row.Revision) = (PersonCredentialStates.Submitted, c.ActorId, c.Now, checked(row.Revision + 1));
        CredentialEvent(c, row, "Submit", cmd.Reason);
        return Outcome.Ok(row.Id);
    }

    // A newly issued document is a new record (53.01 §11/§13): type and issuer are copied, number and dates are entered again.
    private static async Task<Outcome> RenewCredential(Ctx c, Guid? id, Guid? _, PersonCredentialStepCommand cmd)
    {
        var old = await c.Db.PersonCredentials.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (old == null) return Outcome.Fail(404, "resource_not_found");
        if (!Cas(c, old, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (old.State is not (PersonCredentialStates.Verified or PersonCredentialStates.Submitted)) return Outcome.Fail(409, "invalid_transition");
        if (await c.Db.PersonCredentials.AnyAsync(x => x.SupersedesCredentialId == old.Id && x.State != PersonCredentialStates.Cancelled && x.State != PersonCredentialStates.Rejected, c.Ct))
            return Outcome.Fail(409, "credential_renewal_open");
        var row = new PersonCredential { TenantId = old.TenantId, Id = Guid.NewGuid(), PersonId = old.PersonId, SupersedesCredentialId = old.Id, CreatedBy = c.ActorId, CreatedAt = c.Now,
            TypeCode = old.TypeCode, Issuer = old.Issuer, IssuingCountryCode = old.IssuingCountryCode, ExpiryKind = old.ExpiryKind, VesselTypeScope = old.VesselTypeScope, StcwReference = old.StcwReference };
        c.Db.PersonCredentials.Add(row);
        CredentialEvent(c, row, "Renew", cmd.Reason);
        return Outcome.Ok(row.Id);
    }

    private static async Task<Outcome> CancelCredential(Ctx c, Guid? id, Guid? _, PersonCredentialStepCommand cmd)
    {
        var row = await c.Db.PersonCredentials.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (!HrSourcePolicy.ValidReason(cmd.Reason, true)) return Outcome.Fail(400, "validation_failed", Errors(("reason", "text_1_500")));
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        // Only a draft is withdrawn; a submitted or verified record stays and is renewed or rejected instead.
        if (!PersonCredentialStates.Editable.Contains(row.State)) return Outcome.Fail(409, "invalid_transition");
        (row.State, row.Revision) = (PersonCredentialStates.Cancelled, checked(row.Revision + 1));
        CredentialEvent(c, row, "Cancel", cmd.Reason);
        return Outcome.Ok(row.Id);
    }

    private static async Task<Outcome> VerifyCredential(Ctx c, Guid? id, Guid? _, PersonCredentialVerifyCommand cmd)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (cmd.Decision == null || !PersonCredentialDecisions.All.Contains(cmd.Decision)) errors["decision"] = ["closed_value"];
        if (cmd.Decision == PersonCredentialDecisions.Rejected && (cmd.ReasonCode == null || !PersonCredentialDecisions.RejectReasons.Contains(cmd.ReasonCode))) errors["reasonCode"] = ["closed_value"];
        if (cmd.Decision != PersonCredentialDecisions.Rejected && cmd.ReasonCode != null) errors["reasonCode"] = ["only_with_rejection"];
        if (!HrSourcePolicy.ValidReason(cmd.Rationale, false)) errors["rationale"] = ["text_1_500"];
        if (cmd.CredentialRevision is not > 0) errors["credentialRevision"] = ["required"];
        if (cmd.EvidenceFileId is not { } evidence || evidence == Guid.Empty) errors["evidenceFileId"] = ["required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        var row = await c.Db.PersonCredentials.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (!Cas(c, row, cmd.ExpectedVersion) || row.Revision != cmd.CredentialRevision) return Outcome.Fail(409, "version_conflict");
        if (row.State != PersonCredentialStates.Submitted) return Outcome.Fail(409, "invalid_transition");
        if (row.EvidenceFileId != cmd.EvidenceFileId || !await c.Db.PersonCredentialFiles.AnyAsync(f => f.Id == cmd.EvidenceFileId && f.CredentialId == row.Id && f.State == "CleanTransport", c.Ct))
            return Outcome.Fail(403, "credential_document_required");
        if (await CredentialConflicted(c.Db, c.Actor.Id, row, await Declarers(c.Db, row, c.Ct), c.Ct)) return Outcome.Fail(403, "separation_of_duties");
        // NP-02 rule on person documents: a Verified decision records the verifier's current CredentialVerification appointment; readiness counts it only
        // while that appointment lasts (PersonCredentialFacts.AuthorizedAsync). A named appointment that the verifier does not hold now is refused.
        CrewAuthority? authority = null;
        if (cmd.Decision == PersonCredentialDecisions.Verified)
        {
            var held = CrewAuthorityResolver.ResolveAnyVessel(c.Http.RequestServices.GetRequiredService<FederationSettings>(), c.Actor, CrewAuthorityResolver.CredentialVerification, c.Now);
            if (cmd.AuthorityId is { } named && (authority = held.SingleOrDefault(g => g.Id == named)) == null) return Outcome.Fail(403, "authority_not_current");
            authority ??= held.OrderBy(g => g.Id).FirstOrDefault();
        }
        else if (cmd.AuthorityId != null) return Outcome.Fail(400, "validation_failed", new() { ["authorityId"] = ["only_with_verified"] });
        var sequence = await c.Db.PersonCredentialVerifications.Where(v => v.CredentialId == row.Id).MaxAsync(v => (long?)v.Sequence, c.Ct) ?? 0;
        c.Db.PersonCredentialVerifications.Add(new() { TenantId = row.TenantId, Id = Guid.NewGuid(), CredentialId = row.Id, CredentialRevision = row.Revision, Sequence = sequence + 1,
            Decision = cmd.Decision!, ReasonCode = cmd.ReasonCode, Rationale = cmd.Rationale!.Trim(), EvidenceFileId = cmd.EvidenceFileId!.Value, ActorId = c.ActorId, RecordedAt = c.Now,
            AuthorityId = authority?.Id, AuthorityRoleId = authority?.RoleId, AuthorityVesselId = authority?.VesselId });
        if (cmd.Decision == PersonCredentialDecisions.Inconclusive) return Outcome.Ok(row.Id);
        (row.State, row.Revision) = (cmd.Decision == PersonCredentialDecisions.Verified ? PersonCredentialStates.Verified : PersonCredentialStates.Rejected, checked(row.Revision + 1));
        CredentialEvent(c, row, "Verify");
        // The renewed document stays usable until its replacement is verified; then it is superseded, never deleted.
        if (row.State == PersonCredentialStates.Verified && row.SupersedesCredentialId is { } previous &&
            await c.Db.PersonCredentials.SingleOrDefaultAsync(x => x.Id == previous && x.PersonId == row.PersonId, c.Ct) is { State: PersonCredentialStates.Verified or PersonCredentialStates.Submitted } old)
        {
            (old.State, old.Revision) = (PersonCredentialStates.Superseded, checked(old.Revision + 1));
            CredentialEvent(c, old, "Supersede");
        }
        return Outcome.Ok(row.Id);
    }

    // ---------- Scanned document ----------
    private static string CredentialFileName(string mime) => "credential" + (mime == "image/png" ? ".png" : mime == "image/jpeg" ? ".jpg" : ".pdf");
    private static readonly string[] FileAcceptingStates = [PersonCredentialStates.Draft, PersonCredentialStates.Rejected, PersonCredentialStates.Submitted];

    private static async Task<object?> CredentialFileRepresentation(Ctx c, Guid id) =>
        await c.Db.PersonCredentialFiles.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, c.Ct) is { } f
            ? new PersonCredentialFileDto(f.Id, CredentialFileName(f.Mime), f.Mime, f.Length, f.State,
                await c.Db.PersonCredentials.AnyAsync(x => x.Id == f.CredentialId && x.EvidenceFileId == f.Id, c.Ct), f.CreatedAt, f.Version) : null;

    private static async Task<Outcome> StageCredentialFile(Ctx c, Guid? id, Guid? _, HrContractFileStageCommand cmd)
    {
        if (!SecureFileEndpoints.Ready(c.Http)) return Outcome.Fail(503, "file_settings_unavailable");
        if (!c.Actor.Permissions.Contains("crew.documents.write")) return Outcome.Fail(403, "permission_denied");
        var settings = c.Http.RequestServices.GetRequiredService<SecureFileSettings>();
        if (cmd.Mime == null || !settings.AllowedTypes.Contains(cmd.Mime) || cmd.Length is not > 0 || cmd.Length > settings.MaxBytes || !SecureFilePolicy.Hash(cmd.Checksum))
            return Outcome.Fail(400, "invalid_file_metadata");
        var state = await c.Db.PersonCredentials.Where(x => x.Id == id).Select(x => x.State).SingleOrDefaultAsync(c.Ct);
        if (state == null) return Outcome.Fail(404, "resource_not_found");
        if (!FileAcceptingStates.Contains(state)) return Outcome.Fail(409, "invalid_transition");
        if (await FileTransferGuards.OpenUploadsExceededAsync(c.Http, c.Db, c.Actor.Id, c.Ct)) return Outcome.Fail(429, "file_limit_reached");
        var row = new PersonCredentialFile { TenantId = c.Actor.TenantId, Id = Guid.NewGuid(), CredentialId = id!.Value, ActorId = c.Actor.Id, Mime = cmd.Mime, Length = cmd.Length.Value,
            Checksum = cmd.Checksum!.ToUpperInvariant(), StorageReference = settings.Adapter == "S3" ? settings.S3.ContextHash() : null, CreatedAt = c.Now };
        c.Db.PersonCredentialFiles.Add(row);
        return Outcome.Ok(row.Id);
    }

    private static async Task<IResult> UploadCredentialFile(Guid id, Guid file, HttpContext h)
    {
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        TrustedActor? Writer() => h.RequestServices.GetRequiredService<ActorResolver>().Resolve(h.User) is { } a && Writes(a, CredentialWrite) && a.Permissions.Contains("crew.documents.write") ? a : null;
        var actor = Writer();
        if (actor == null) return await Fail(h, CommandAction, 403, "permission_denied", file);
        try { await h.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(h); }
        catch (AntiforgeryValidationException) { return await Fail(h, CommandAction, 403, "csrf_invalid", file); }
        var row = await db.PersonCredentialFiles.SingleOrDefaultAsync(x => x.Id == file && x.CredentialId == id && x.ActorId == actor.Id, ct);
        if (row == null) return await Fail(h, CommandAction, 404, "resource_not_found", file);
        async Task<IResult> Current() => Results.Ok(new PersonCredentialFileDto(row.Id, CredentialFileName(row.Mime), row.Mime, row.Length, row.State,
            await db.PersonCredentials.AnyAsync(x => x.Id == id && x.EvidenceFileId == row.Id, ct), row.CreatedAt, row.Version));
        if (row.State == "CleanTransport") return await Current();
        if (row.State != "Pending") return await Fail(h, CommandAction, 409, "file_attempt_frozen", file);
        if (!await db.PersonCredentials.AnyAsync(x => x.Id == id && FileAcceptingStates.Contains(x.State), ct)) return await Fail(h, CommandAction, 409, "invalid_transition", file);
        if (!SecureFileEndpoints.Ready(h)) return await Fail(h, CommandAction, 503, "file_settings_unavailable", file);
        var settings = h.RequestServices.GetRequiredService<SecureFileSettings>(); var pinned = settings.Snapshot();
        var objects = new FileObjects(pinned, new LocalFileObjects(pinned), h.RequestServices.GetRequiredService<IWebHostEnvironment>());
        if (!pinned.AllowedTypes.Contains(row.Mime) || row.Length > pinned.MaxBytes || h.Request.ContentType != row.Mime || h.Request.ContentLength.HasValue && h.Request.ContentLength != row.Length)
            return await Fail(h, CommandAction, 400, "file_type_or_size_invalid", file);
        bool Same() => SecureFileEndpoints.Ready(h) && settings.Root == pinned.Root && settings.Adapter == pinned.Adapter && settings.ScannerReference == pinned.ScannerReference &&
            settings.ClamdPort == pinned.ClamdPort && settings.RetentionReference == pinned.RetentionReference && objects.Owns(row.StorageReference);
        if (!Same()) return await Fail(h, CommandAction, 503, "file_settings_unavailable", file);
        var finalizing = false;
        try
        {
            await SecureFileEndpoints.ReceiveAsync(objects, pinned, actor.TenantId, file, row.Mime, row.Length, row.Checksum, h.Request.Body, ct);
            if (Writer()?.Id != actor.Id) return await Fail(h, CommandAction, 403, "permission_denied", file);
            if (!Same()) return await Fail(h, CommandAction, 503, "file_settings_unavailable", file);
            row.State = "Receiving";
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { return await Fail(h, CommandAction, 409, "file_attempt_conflict", file); }
            finalizing = true;
            var provider = await objects.CommitAsync(actor.TenantId, file, row.Checksum, row.Length, row.Mime, ct);
            if (Writer()?.Id != actor.Id) return await Fail(h, CommandAction, 403, "permission_denied", file);
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var credential = await db.PersonCredentials.SingleAsync(x => x.Id == id, ct);
            if (!FileAcceptingStates.Contains(credential.State)) return await Fail(h, CommandAction, 409, "invalid_transition", file);
            var now = Clock(h);
            (row.State, row.ProviderVersion, row.ProviderETag, row.RetentionReference, row.ScannerReference, row.ScannedAt) = ("CleanTransport", provider.Version, provider.ETag, pinned.RetentionReference, pinned.ScannerReference, now);
            await db.SaveChangesAsync(ct);
            // The uploader of the scan is an author of the record: the four-eyes check counts them as a declarer.
            (credential.EvidenceFileId, credential.Revision) = (file, checked(credential.Revision + 1));
            db.PersonCredentialRevisions.Add(new() { TenantId = credential.TenantId, CredentialId = credential.Id, Revision = credential.Revision,
                Action = "Evidence", State = credential.State, ActorId = actor.Id.ToString(), RecordedAt = now });
            await db.SaveChangesAsync(ct);
            db.CommandReceipts.Add(new() { TenantId = actor.TenantId, ActorId = actor.Id, Key = $"person-credential-file-{file:N}", Action = "PersonCredentialFileAccept", Fingerprint = row.Checksum, ResourceId = file, CommittedAt = now });
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            return await Current();
        }
        catch (FileObjectBusyException) { return await Fail(h, CommandAction, 409, "file_attempt_conflict", file); }
        catch (Exception e) when (e is IOException or InvalidDataException or System.Net.Sockets.SocketException or OperationCanceledException or DbUpdateException)
        {
            db.ChangeTracker.Clear();
            var (status, code) = SecureFileEndpoints.TransferRefusal(e, finalizing);
            return await Fail(h, CommandAction, status, code, file);
        }
    }

    private static Task<PersonCredentialFile?> ReadableCredentialFile(PoseidonDbContext db, Guid id, Guid file, CancellationToken ct) =>
        db.PersonCredentialFiles.AsNoTracking().SingleOrDefaultAsync(x => x.Id == file && x.CredentialId == id && x.State == "CleanTransport", ct);

    private static async Task<IResult> CredentialFileAccess(Guid id, Guid file, HttpContext h)
    {
        var a = h.RequestServices.GetRequiredService<ActorResolver>().Resolve(h.User);
        if (!Allowed(a, CredentialRead) || !Allowed(a, CredentialFileRead)) return await Fail(h, CommandAction, 403, "permission_denied", file);
        try { await h.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(h); }
        catch (AntiforgeryValidationException) { return await Fail(h, CommandAction, 403, "csrf_invalid", file); }
        if (!SecureFileEndpoints.Ready(h)) return await Fail(h, CommandAction, 503, "file_settings_unavailable", file);
        if (await ReadableCredentialFile(h.RequestServices.GetRequiredService<PoseidonDbContext>(), id, file, h.RequestAborted) == null) return await Fail(h, CommandAction, 404, "resource_not_found", file);
        var expires = Clock(h).AddSeconds(h.RequestServices.GetRequiredService<SecureFileSettings>().CapabilitySeconds);
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, "FileAccessIssue", "Success", resourceId: file);
        return Results.Ok(new HrContractFileAccessDto(h.RequestServices.GetRequiredService<FileCapabilities>().Issue(a!.TenantId, a.Id, id, file, 1, expires), expires));
    }

    private static async Task<IResult> DownloadCredentialFile(Guid id, Guid file, HttpContext h)
    {
        TrustedActor? Opener() => h.RequestServices.GetRequiredService<ActorResolver>().Resolve(h.User) is { } x && Allowed(x, CredentialRead) && Allowed(x, CredentialFileRead) ? x : null;
        var (a, ct) = (Opener(), h.RequestAborted);
        if (a == null) return await Fail(h, ReadAction, 403, "permission_denied", file);
        if (!SecureFileEndpoints.Ready(h)) return await Fail(h, ReadAction, 503, "file_settings_unavailable", file);
        var row = await ReadableCredentialFile(h.RequestServices.GetRequiredService<PoseidonDbContext>(), id, file, ct);
        if (row == null) return await Fail(h, ReadAction, 404, "resource_not_found", file);
        if (h.Request.Headers["X-File-Capability"].Count != 1 || !h.RequestServices.GetRequiredService<FileCapabilities>().Valid(h.Request.Headers["X-File-Capability"], a.TenantId, a.Id, id, file, 1, Clock(h)))
            return await Fail(h, ReadAction, 403, "file_capability_invalid", file);
        FileStream? stream = null;
        try
        {
            stream = await h.RequestServices.GetRequiredService<FileObjects>().OpenAsync(new StoredFile { TenantId = row.TenantId, Id = row.Id, Name = "", Checksum = row.Checksum, Length = row.Length, Mime = row.Mime,
                ProviderVersion = row.ProviderVersion, ProviderETag = row.ProviderETag, ProviderReference = row.StorageReference, RetentionReference = row.RetentionReference!, ScannerReference = row.ScannerReference! }, ct);
            if (stream.Length != row.Length || Convert.ToHexString(await SHA256.HashDataAsync(stream, ct)) != row.Checksum) throw new InvalidDataException();
            stream.Position = 0;
            if (Opener()?.Id != a.Id) { await stream.DisposeAsync(); stream = null; return await Fail(h, ReadAction, 403, "permission_denied", file); }
            await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, "FileDownload", "Authorized", resourceId: file);
            return Results.Stream(stream, row.Mime, CredentialFileName(row.Mime), enableRangeProcessing: false);
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            if (stream != null) await stream.DisposeAsync();
            return await Fail(h, ReadAction, 503, "file_bytes_unavailable", file);
        }
        catch { if (stream != null) await stream.DisposeAsync(); throw; }
    }
}
