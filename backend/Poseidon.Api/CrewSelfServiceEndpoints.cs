using System.Security.Cryptography;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// ---- NP-06 crew self-service DTOs ----
public sealed record SelfPersonalDto(string NameState, string? FullName, string? EmployeeNo, string DetailState, string? Nationality, DateOnly? DateOfBirth, DateOnly? PassportExpiry,
    DateOnly? SeamanBookExpiry, DateOnly? MedicalExpiry, string? PreferredLanguage, string? ContactPhone, string? Email, string? EmergencyContact);
public sealed record SelfCredentialDto(Guid Id, string? CertificateType, DateOnly? IssueDate, DateOnly? ExpiryDate, string Verification, string Expiry, int? DaysLeft);
public sealed record SelfCredentialDraftDto(Guid Id, string CertificateType, string? CertificateNumber, string? Issuer, DateOnly? IssueDate, DateOnly? ExpiryDate, string State, string Expiry,
    string FileState, string? ReviewReason, DateTimeOffset? ReviewedAt, DateTimeOffset CreatedAt, uint Version, bool CanWithdraw, bool CanUpload);
public sealed record SelfCorrectionRequestDto(Guid Id, string Field, string Requested, string State, string? DecisionNote, DateTimeOffset? DecidedAt, DateTimeOffset CreatedAt, uint Version);
public sealed record SelfRestRecordDto(Guid Id, string VesselCode, DateTimeOffset CoverageStart, DateTimeOffset CoverageEnd, string State, long WorkSeconds, long RestSeconds, long UnknownSeconds);
public sealed record SelfAppraisalDto(Guid Id, Guid VesselId, DateOnly PeriodFrom, DateOnly PeriodTo, string State, string? Acknowledgement);
public sealed record SelfAssignmentDto(Guid Id, string VesselCode, string VesselName, string? PositionCode, string? Rank, DateOnly? From, DateOnly? To, string Status);
public sealed record SelfRotationDto(Guid Id, string VesselCode, string PlanningReason, DateOnly? PlannedReliefOn, DateOnly? ProposedFrom, DateOnly? ProposedTo, string State);
public sealed record SelfProfileDto(string LinkState, SelfPersonalDto? Personal, SelfCredentialDto[] Credentials, SelfCredentialDraftDto[] Drafts, SelfCorrectionRequestDto[] Requests,
    SelfRestRecordDto[] Rest, SelfAppraisalDto[] Appraisals, SelfAssignmentDto[] Assignments, SelfRotationDto[] Rotation, bool CanUploadFiles, long MaxBytes, string[] AllowedTypes,
    string[] CorrectionFields, string[] Qualifications);
public sealed record SelfServiceReviewDraftDto(Guid Id, HrPersonLabelDto Person, string CertificateType, string? CertificateNumber, string? Issuer, DateOnly? IssueDate, DateOnly? ExpiryDate,
    string State, string FileState, DateTimeOffset CreatedAt, uint Version, bool CanReview, bool CanOpenFile);
public sealed record SelfServiceReviewRequestDto(Guid Id, HrPersonLabelDto Person, string Field, string Requested, string State, DateTimeOffset CreatedAt, uint Version, bool CanDecide);
public sealed record SelfServiceReviewPageDto(SelfServiceReviewDraftDto[] Drafts, SelfServiceReviewRequestDto[] Requests, bool ReadsDrafts, bool ReadsRequests);
public sealed record SelfServiceFileAccessDto(string Token, DateTimeOffset ExpiresAt);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrewCredentialDraftCreateCommand([property: JsonRequired] Guid Id, [property: JsonRequired] string CertificateType, string? CertificateNumber, string? Issuer,
    DateOnly? IssueDate, DateOnly? ExpiryDate, [property: JsonRequired] string Mime, [property: JsonRequired] long Length, [property: JsonRequired] string Checksum)
{ public override string ToString() => nameof(CrewCredentialDraftCreateCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrewCredentialDraftWithdrawCommand([property: JsonRequired] uint ExpectedVersion);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrewCredentialDraftReviewCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Decision, [property: JsonRequired] string Reason)
{ public override string ToString() => nameof(CrewCredentialDraftReviewCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrewCorrectionRequestCreateCommand([property: JsonRequired] Guid Id, [property: JsonRequired] string Field, [property: JsonRequired] string Requested)
{ public override string ToString() => nameof(CrewCorrectionRequestCreateCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrewCorrectionRequestDecideCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Decision, [property: JsonRequired] string Note)
{ public override string ToString() => nameof(CrewCorrectionRequestDecideCommand); }

// NP-06 (Nozzle parity item 6). The own data of the person behind the signed-in account, by the approved active account link alone; no
// permission is needed and no permission of another module is widened. A refusal is the JSON permission_denied of every other endpoint and
// says nothing about other people. Every read of the own personal data is audited like the HR reads (CrewSelfServiceRead with the person id).
public static class CrewSelfServiceEndpoints
{
    private const string ReadAction = "CrewSelfServiceRead", CommandAction = "CrewSelfServiceCommand", ReviewRead = "CrewSelfServiceReviewRead", ReviewCommand = "CrewSelfServiceReviewCommand";
    internal const string DraftReviewPermission = "crew.credential.verify", RequestReadPermission = "hr.person.read", RequestDecidePermission = "hr.person.write";
    private static readonly string[] Qualifications = ["OWN_RECORDS_ONLY", "DRAFT_IS_NOT_A_VERIFIED_CERTIFICATE", "CORRECTION_IS_A_REQUEST_NOT_AN_EDIT", "UNKNOWN_NEVER_VALID"];
    private static readonly CrewPersonalField[] SelfFields = [CrewPersonalField.Nationality, CrewPersonalField.DateOfBirth, CrewPersonalField.PassportExpiry, CrewPersonalField.SeamanBookExpiry,
        CrewPersonalField.MedicalExpiry, CrewPersonalField.PreferredLanguage, CrewPersonalField.ContactPhone, CrewPersonalField.Email, CrewPersonalField.EmergencyContact];

    public static void MapCrewSelfService(this IEndpointRouteBuilder app)
    {
        var me = app.MapGroup("/api/v1/me").RequireAuthorization();
        me.MapGet("/profile", (HttpContext h, PoseidonDbContext db) => Profile(h, db)).WithName("CrewSelfProfile").Produces<SelfProfileDto>();
        me.MapPost("/credential-drafts", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<CrewCredentialDraftCreateCommand>(h, db, "CrewCredentialDraftCreate", CommandAction, false, null, null,
                (a, _) => HumanMembership.Is(h, a), c => c.Id, c => CreateDraft(c, h), FreshDraft(h))).WithFileRateLimit(FileTransferKind.Upload).WithName("CrewCredentialDraftCreate").Accepts<CrewCredentialDraftCreateCommand>("application/json").Produces<SelfCredentialDraftDto>();
        me.MapPut("/credential-drafts/{id:guid}/bytes", (Guid id, HttpContext h) => Upload(id, h)).WithFileRateLimit(FileTransferKind.Upload).WithName("CrewCredentialDraftUpload")
            .Accepts<byte[]>("image/png", "image/jpeg", "application/pdf").Produces<SelfCredentialDraftDto>().Produces(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).Produces(503);
        me.MapPost("/credential-drafts/{id:guid}/withdraw", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<CrewCredentialDraftWithdrawCommand>(h, db, "CrewCredentialDraftWithdraw", CommandAction, false, id, null,
                (a, _) => HumanMembership.Is(h, a), _ => id, Withdraw, FreshDraft(h))).WithName("CrewCredentialDraftWithdraw").Accepts<CrewCredentialDraftWithdrawCommand>("application/json").Produces<SelfCredentialDraftDto>();
        me.MapPost("/correction-requests", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<CrewCorrectionRequestCreateCommand>(h, db, "CrewCorrectionRequestCreate", CommandAction, false, null, null,
                (a, _) => HumanMembership.Is(h, a), c => c.Id, CreateRequest, FreshRequest)).WithName("CrewCorrectionRequestCreate").Accepts<CrewCorrectionRequestCreateCommand>("application/json").Produces<SelfCorrectionRequestDto>();

        var hr = app.MapGroup("/api/v1/crew-self-service").RequireAuthorization("DirectoryRead");
        hr.MapGet("/reviews", (HttpContext h, PoseidonDbContext db) => Reviews(h, db)).WithName("CrewSelfServiceReviews").Produces<SelfServiceReviewPageDto>();
        hr.MapPost("/credential-drafts/{id:guid}/review", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<CrewCredentialDraftReviewCommand>(h, db, "CrewCredentialDraftReview", ReviewCommand, false, id, null,
                (a, _) => ReviewsDrafts(a) && HumanMembership.Is(h, a), _ => id, c => Review(c, h), FreshReviewDraft(h))).WithName("CrewCredentialDraftReview").Accepts<CrewCredentialDraftReviewCommand>("application/json").Produces<SelfServiceReviewDraftDto>();
        hr.MapPost("/credential-drafts/{id:guid}/file-access", (Guid id, HttpContext h, PoseidonDbContext db) => FileAccess(id, h, db)).WithFileRateLimit(FileTransferKind.Download).WithName("CrewCredentialDraftFileAccess").Produces<SelfServiceFileAccessDto>();
        hr.MapGet("/credential-drafts/{id:guid}/file", (Guid id, HttpContext h, PoseidonDbContext db) => Download(id, h, db)).WithFileRateLimit(FileTransferKind.Download).WithName("CrewCredentialDraftFile")
            .Produces<byte[]>(contentType: "application/octet-stream").Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);
        hr.MapPost("/correction-requests/{id:guid}/decision", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<CrewCorrectionRequestDecideCommand>(h, db, "CrewCorrectionRequestDecide", ReviewCommand, false, id, null,
                (a, _) => DecidesRequests(a) && HumanMembership.Is(h, a), _ => id, Decide, FreshReviewRequest(h))).WithName("CrewCorrectionRequestDecide").Accepts<CrewCorrectionRequestDecideCommand>("application/json").Produces<SelfServiceReviewRequestDto>();
    }

    internal static bool ReadsDrafts(TrustedActor? a) => a?.CanRead == true && a.Permissions.Contains("crew.read") && a.Permissions.Contains(DraftReviewPermission);
    private static bool ReviewsDrafts(TrustedActor? a) => ReadsDrafts(a) && a!.HasWriteAttribution;
    internal static bool ReadsRequests(TrustedActor? a) => a?.CanRead == true && a.Permissions.Contains(RequestReadPermission);
    private static bool DecidesRequests(TrustedActor? a) => ReadsRequests(a) && a!.HasWriteAttribution && a.Permissions.Contains(RequestDecidePermission);
    internal static bool Reviews(TrustedActor? a) => ReadsDrafts(a) || ReadsRequests(a);

    // Active: the persons the account is linked to now (approved, not ended). Ever: also the ones of ended links; they still count as the own person.
    internal sealed record Links(Guid[] Active, Guid[] Ever)
    {
        internal Guid? Own => Active.Length == 1 ? Active[0] : null;
    }
    internal static async Task<Links> LinksOf(PoseidonDbContext db, Guid account, CancellationToken ct)
    {
        var rows = await db.HrPersonAccounts.AsNoTracking().Where(l => l.AccountId == account && l.ApprovedBy != null).Select(l => new { l.PersonId, l.State }).ToArrayAsync(ct);
        return new([.. rows.Where(r => r.State == "Active").Select(r => r.PersonId).Distinct()], [.. rows.Select(r => r.PersonId).Distinct()]);
    }
    // The menu entry: offered to an account with exactly one approved active person link.
    internal static async Task<bool> Linked(PoseidonDbContext db, TrustedActor a, CancellationToken ct) => db.TenantId == a.TenantId && (await LinksOf(db, a.Id, ct)).Own != null;
    internal static async Task<NavigationDto[]> WithProfile(PoseidonDbContext db, TrustedActor a, NavigationDto[] destinations, CancellationToken ct) =>
        destinations.Any(d => d.Key == "my-profile") || !await Linked(db, a, ct) ? destinations : [new("my-profile", "/app/my-profile"), .. destinations];

    private static DateOnly Today(HttpContext h) => DateOnly.FromDateTime(RiskCommands.Now(h).UtcDateTime);
    private static DateOnly? Date(string? value) => DateOnly.TryParseExact(value, "yyyy-MM-dd", out var d) ? d : null;

    // ---- own profile ----
    private static async Task<IResult> Profile(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (h.Request.Query.Count != 0) return await RiskCommands.Fail(h, ReadAction, 400, "invalid_query");
        var a = RiskCommands.Actor(h);
        if (a == null || db.TenantId != a.TenantId) return await RiskCommands.Fail(h, ReadAction, 403, "permission_denied");
        var links = await LinksOf(db, a.Id, ct); var state = CrewSelfServicePolicy.LinkState(links.Active);
        var settings = h.RequestServices.GetRequiredService<SecureFileSettings>(); var ready = SecureFileEndpoints.Ready(h);
        if (links.Own is not { } person)
        {
            // An explanation, nothing else.
            await RiskCommands.Audit(h, ReadAction, "Success");
            return Results.Json(new SelfProfileDto(state, null, [], [], [], [], [], [], [], false, 0, [], [], Qualifications), RiskCommands.Json);
        }
        var today = Today(h);
        var personal = await Personal(h, db, person, ct);
        var credentials = await db.Credentials.AsNoTracking().Where(c => c.PersonId == person).OrderBy(c => c.ExpiryDate).Take(100).ToArrayAsync(ct);
        var credentialIds = credentials.Select(c => c.Id).ToArray();
        var assertions = await db.CrewCredentialAssertions.AsNoTracking().Where(x => credentialIds.Contains(x.CredentialId)).Select(x => new { x.CredentialId, x.CredentialRevision, x.Sequence, x.State }).ToArrayAsync(ct);
        var ownCredentials = credentials.Select(c =>
        {
            var latest = assertions.Where(x => x.CredentialId == c.Id && x.CredentialRevision == c.Revision).OrderByDescending(x => x.Sequence).FirstOrDefault();
            var verified = latest?.State == "Verified";
            return new SelfCredentialDto(c.Id, c.CertificateTypeReference, c.IssueDate, c.ExpiryDate, latest?.State ?? "Unverified", CrewSelfServicePolicy.Expiry(verified, c.ExpiryDate, today),
                CrewSelfServicePolicy.DaysLeft(c.ExpiryDate, today));
        }).ToArray();
        var drafts = await OwnDrafts(db, a, links, person, ready, today, null, ct);
        var requests = await db.CrewCorrectionRequests.AsNoTracking().Where(r => r.PersonId == person).OrderByDescending(r => r.CreatedAt).Take(50).ToArrayAsync(ct);
        var since = RiskCommands.Now(h).AddDays(-60);
        var ledgers = await (from l in db.CrewDutyLedgers.AsNoTracking()
                             join r in db.CrewDutyLedgerRevisions.AsNoTracking() on new { l.TenantId, LedgerId = l.Id, l.Revision } equals new { r.TenantId, r.LedgerId, r.Revision }
                             join v in db.Vessels.AsNoTracking() on l.VesselId equals v.Id
                             where l.PersonId == person && l.CoverageEnd > since
                             orderby l.CoverageStart descending
                             select new { l.Id, v.Code, l.CoverageStart, l.CoverageEnd, l.State, r.SegmentsJson }).Take(60).ToArrayAsync(ct);
        var rest = ledgers.Select(l =>
        {
            var segments = System.Text.Json.JsonSerializer.Deserialize<DutySegment[]>(l.SegmentsJson, CrewComplianceEndpoints.Json) ?? [];
            long Sum(string kind) => segments.Where(s => s.Classification == kind).Sum(s => (long)(s.EndUtc - s.StartUtc).TotalSeconds);
            var total = (long)(l.CoverageEnd - l.CoverageStart).TotalSeconds; var work = Sum(CrewWorkRestPolicy.Work); var restSeconds = Sum(CrewWorkRestPolicy.Rest);
            // Uncovered time is unknown, never rest.
            return new SelfRestRecordDto(l.Id, l.Code, l.CoverageStart, l.CoverageEnd, l.State, work, restSeconds, Math.Max(0, total - work - restSeconds));
        }).ToArray();
        var appraisals = await CrewAppraisalEndpoints.ShownTo(db, a.Id).Where(x => x.PersonId == person).OrderByDescending(x => x.PeriodTo).Take(50)
            .Select(x => new SelfAppraisalDto(x.Id, x.VesselId, x.PeriodFrom, x.PeriodTo, x.State, x.Acknowledgement)).ToArrayAsync(ct);
        var assignments = await (from x in db.CrewAssignments.AsNoTracking()
                                 join v in db.Vessels.AsNoTracking() on x.VesselId equals v.Id
                                 join p in db.CrewPositions.AsNoTracking() on x.PositionId equals p.Id into positions
                                 from p in positions.DefaultIfEmpty()
                                 where x.PersonId == person
                                 orderby x.From descending
                                 select new SelfAssignmentDto(x.Id, v.Code, v.Name, p == null ? null : p.Code, p == null ? null : p.Rank, x.From, x.To, x.Status)).Take(50).ToArrayAsync(ct);
        // Planning drafts stay internal; the person sees the approved and applied plans only, without the planner's notes.
        var rotation = await (from x in db.CrewRotationPlans.AsNoTracking()
                              join v in db.Vessels.AsNoTracking() on x.VesselId equals v.Id
                              where x.PersonId == person && (x.State == CrewRotationPolicy.Approved || x.State == CrewRotationPolicy.Applied)
                              orderby x.ProposedFrom descending
                              select new SelfRotationDto(x.Id, v.Code, x.PlanningReason, x.PlannedReliefOn, x.ProposedFrom, x.ProposedTo, x.State)).Take(20).ToArrayAsync(ct);
        await RiskCommands.Audit(h, ReadAction, "Success", person);
        return Results.Json(new SelfProfileDto(state, personal, ownCredentials, drafts, [.. requests.Select(RequestDto)], rest, appraisals, assignments, rotation,
            ready, ready ? settings.MaxBytes : 0, ready ? settings.AllowedTypes : [], CrewSelfServicePolicy.CorrectionFields, Qualifications), RiskCommands.Json);
    }

    // The own details: the name and a short list of fields; document numbers stay with HR (minimum data). Unreadable storage is Unavailable, never empty.
    private static async Task<SelfPersonalDto> Personal(HttpContext h, PoseidonDbContext db, Guid person, CancellationToken ct)
    {
        var protection = h.RequestServices.GetRequiredService<CrewProfileProtection>();
        var p = await db.Persons.AsNoTracking().SingleAsync(x => x.Id == person, ct);
        string nameState = "Unavailable"; string? name = null, employee = null;
        if (p.IdentityStorageState == "ProtectedV1")
            try { (name, employee) = CrewIdentityStorage.Open(p, protection); nameState = name == null ? "NotRecorded" : "Visible"; }
            catch (CryptographicException) { (name, employee, nameState) = (null, null, "Unavailable"); }
        var stored = await db.CrewPersonalProfiles.AsNoTracking().SingleOrDefaultAsync(x => x.PersonId == person, ct);
        if (stored == null) return new(nameState, name, employee, "NotRecorded", null, null, null, null, null, null, null, null, null);
        if (!protection.Available) return new(nameState, name, employee, "Unavailable", null, null, null, null, null, null, null, null, null);
        try
        {
            var v = SelfFields.ToDictionary(f => f, f => protection.Decrypt(db.TenantId, person, f, stored.Ciphertext(f)));
            return new(nameState, name, employee, "Visible", v[CrewPersonalField.Nationality], Date(v[CrewPersonalField.DateOfBirth]), Date(v[CrewPersonalField.PassportExpiry]),
                Date(v[CrewPersonalField.SeamanBookExpiry]), Date(v[CrewPersonalField.MedicalExpiry]), v[CrewPersonalField.PreferredLanguage], v[CrewPersonalField.ContactPhone],
                v[CrewPersonalField.Email], v[CrewPersonalField.EmergencyContact]);
        }
        catch (CryptographicException) { return new(nameState, name, employee, "Unavailable", null, null, null, null, null, null, null, null, null); }
    }

    private static string FileState(CrewCredentialDraftFile? f) => f == null ? "NotProvided" : f.State;
    private static async Task<SelfCredentialDraftDto[]> OwnDrafts(PoseidonDbContext db, TrustedActor a, Links links, Guid person, bool ready, DateOnly today, Guid? only, CancellationToken ct)
    {
        var rows = await db.CrewCredentialDrafts.AsNoTracking().Where(d => d.PersonId == person && (only == null || d.Id == only)).OrderByDescending(d => d.CreatedAt).Take(50).ToArrayAsync(ct);
        var ids = rows.Select(d => d.Id).ToArray();
        var files = await db.CrewCredentialDraftFiles.AsNoTracking().Where(f => ids.Contains(f.DraftId)).ToDictionaryAsync(f => f.DraftId, ct);
        return [.. rows.Select(d =>
        {
            var own = d.AccountId == a.Id && links.Own == d.PersonId && d.State == CrewSelfServicePolicy.Draft; var file = files.GetValueOrDefault(d.Id);
            return new SelfCredentialDraftDto(d.Id, d.CertificateType, d.CertificateNumber, d.Issuer, d.IssueDate, d.ExpiryDate, d.State,
                CrewSelfServicePolicy.Expiry(d.State == CrewSelfServicePolicy.Verified, d.ExpiryDate, today), FileState(file), d.ReviewReason, d.ReviewedAt, d.CreatedAt, d.Version,
                own, own && ready && file?.State == "Pending");
        })];
    }
    private static SelfCorrectionRequestDto RequestDto(CrewCorrectionRequest r) => new(r.Id, r.Field, r.Requested, r.State, r.DecisionNote, r.DecidedAt, r.CreatedAt, r.Version);

    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> FreshDraft(HttpContext h) => async (db, a, _, id, ct) =>
    {
        var links = await LinksOf(db, a.Id, ct);
        if (links.Own is not { } person) return null;
        return (await OwnDrafts(db, a, links, person, SecureFileEndpoints.Ready(h), DateOnly.FromDateTime(db.Clock.GetUtcNow().UtcDateTime), id, ct)).SingleOrDefault();
    };
    private static async Task<object?> FreshRequest(PoseidonDbContext db, TrustedActor a, Guid? _, Guid id, CancellationToken ct)
    {
        var links = await LinksOf(db, a.Id, ct);
        if (links.Own is not { } person) return null;
        return await db.CrewCorrectionRequests.AsNoTracking().Where(r => r.Id == id && r.PersonId == person).Select(r => RequestDto(r)).SingleOrDefaultAsync(ct);
    }

    // ---- own commands ----
    private static async Task<RiskOutcome> CreateDraft(RiskContext<CrewCredentialDraftCreateCommand> c, HttpContext h)
    {
        var cmd = c.Command; var links = await LinksOf(c.Db, c.Actor.Id, c.Ct);
        if (links.Own is not { } person) return RiskOutcome.Fail(403, "permission_denied");
        if (cmd.Id == Guid.Empty || !CrewSelfServicePolicy.ValidDraft(cmd.CertificateType, cmd.CertificateNumber, cmd.Issuer, cmd.IssueDate, cmd.ExpiryDate)) return RiskOutcome.Fail(400, "invalid_request");
        if (!SecureFileEndpoints.Ready(h)) return RiskOutcome.Fail(503, "file_settings_unavailable");
        var settings = h.RequestServices.GetRequiredService<SecureFileSettings>();
        if (!settings.AllowedTypes.Contains(cmd.Mime) || cmd.Length is <= 0 || cmd.Length > settings.MaxBytes || !SecureFilePolicy.Hash(cmd.Checksum)) return RiskOutcome.Fail(400, "invalid_file_metadata");
        if (await c.Db.CrewCredentialDrafts.AnyAsync(d => d.Id == cmd.Id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        if (await FileTransferGuards.OpenUploadsExceededAsync(h, c.Db, c.Actor.Id, c.Ct)) return RiskOutcome.Fail(429, "file_limit_reached");
        c.Db.CrewCredentialDrafts.Add(new() { TenantId = c.Actor.TenantId, Id = cmd.Id, PersonId = person, AccountId = c.Actor.Id, CertificateType = cmd.CertificateType, CertificateNumber = cmd.CertificateNumber,
            Issuer = cmd.Issuer, IssueDate = cmd.IssueDate, ExpiryDate = cmd.ExpiryDate, CreatedAt = c.Now, SavedAt = c.Now });
        await c.Db.SaveChangesAsync(c.Ct);
        c.Db.CrewCredentialDraftFiles.Add(new() { TenantId = c.Actor.TenantId, Id = Guid.NewGuid(), DraftId = cmd.Id, ActorId = c.Actor.Id, Mime = cmd.Mime, Length = cmd.Length, Checksum = cmd.Checksum.ToUpperInvariant(),
            StorageReference = settings.Adapter == "S3" ? settings.S3.ContextHash() : null, CreatedAt = c.Now });
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(cmd.Id, 1);
    }

    private static async Task<RiskOutcome> Withdraw(RiskContext<CrewCredentialDraftWithdrawCommand> c)
    {
        var links = await LinksOf(c.Db, c.Actor.Id, c.Ct);
        var d = links.Own is { } person ? await c.Db.CrewCredentialDrafts.SingleOrDefaultAsync(x => x.Id == c.RouteId && x.PersonId == person, c.Ct) : null;
        // Another person's draft is not found: nothing is said about it.
        if (d == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (d.Version != c.Command.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        var failure = CrewSelfServicePolicy.Withdraw(d.State, d.AccountId == c.Actor.Id);
        if (failure != null) return RiskOutcome.Fail(failure == "permission_denied" ? 403 : 409, failure);
        d.State = CrewSelfServicePolicy.Withdrawn; d.SavedAt = c.Now; d.Revision++; await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(d.Id, d.Revision);
    }

    private static async Task<RiskOutcome> CreateRequest(RiskContext<CrewCorrectionRequestCreateCommand> c)
    {
        var cmd = c.Command; var links = await LinksOf(c.Db, c.Actor.Id, c.Ct);
        if (links.Own is not { } person) return RiskOutcome.Fail(403, "permission_denied");
        if (cmd.Id == Guid.Empty || !CrewSelfServicePolicy.ValidRequest(cmd.Field, cmd.Requested)) return RiskOutcome.Fail(400, "invalid_request");
        if (await c.Db.CrewCorrectionRequests.AnyAsync(r => r.Id == cmd.Id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        c.Db.CrewCorrectionRequests.Add(new() { TenantId = c.Actor.TenantId, Id = cmd.Id, PersonId = person, AccountId = c.Actor.Id, Field = cmd.Field, Requested = cmd.Requested, CreatedAt = c.Now });
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(cmd.Id, 1);
    }

    private static async Task<IResult> Upload(Guid id, HttpContext h)
    {
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        // The holder is resolved again after the scan and after the store answered: the link must still be the same person.
        async Task<TrustedActor?> Holder(Guid person)
        {
            var a = RiskCommands.Actor(h);
            return a != null && a.HasWriteAttribution && db.TenantId == a.TenantId && HumanMembership.Is(h, a) && (await LinksOf(db, a.Id, ct)).Own == person ? a : null;
        }
        var actor = RiskCommands.Actor(h);
        if (actor == null || !actor.HasWriteAttribution || db.TenantId != actor.TenantId || !HumanMembership.Is(h, actor)) return await RiskCommands.Fail(h, CommandAction, 403, "permission_denied", id);
        try { await h.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(h); }
        catch (AntiforgeryValidationException) { return await RiskCommands.Fail(h, CommandAction, 403, "csrf_invalid", id); }
        var links = await LinksOf(db, actor.Id, ct);
        var draft = links.Own is { } own ? await db.CrewCredentialDrafts.AsNoTracking().SingleOrDefaultAsync(d => d.Id == id && d.PersonId == own && d.AccountId == actor.Id, ct) : null;
        var row = draft == null ? null : await db.CrewCredentialDraftFiles.SingleOrDefaultAsync(f => f.DraftId == id && f.ActorId == actor.Id, ct);
        if (draft == null || row == null) return await RiskCommands.Fail(h, CommandAction, 404, "resource_not_found", id);
        async Task<IResult> Current() { db.ChangeTracker.Clear(); return Results.Json((await OwnDrafts(db, actor, await LinksOf(db, actor.Id, ct), draft.PersonId, SecureFileEndpoints.Ready(h), Today(h), id, ct)).Single(), RiskCommands.Json); }
        if (row.State == "CleanTransport") return await Current();
        if (row.State != "Pending") return await RiskCommands.Fail(h, CommandAction, 409, "file_attempt_frozen", id);
        if (draft.State != CrewSelfServicePolicy.Draft) return await RiskCommands.Fail(h, CommandAction, 409, "invalid_state", id);
        if (!SecureFileEndpoints.Ready(h)) return await RiskCommands.Fail(h, CommandAction, 503, "file_settings_unavailable", id);
        var settings = h.RequestServices.GetRequiredService<SecureFileSettings>(); var pinned = settings.Snapshot();
        var objects = new FileObjects(pinned, new LocalFileObjects(pinned), h.RequestServices.GetRequiredService<IWebHostEnvironment>());
        if (!pinned.AllowedTypes.Contains(row.Mime) || row.Length > pinned.MaxBytes || h.Request.ContentType != row.Mime || h.Request.ContentLength.HasValue && h.Request.ContentLength != row.Length)
            return await RiskCommands.Fail(h, CommandAction, 400, "file_type_or_size_invalid", id);
        bool Same() => SecureFileEndpoints.Ready(h) && settings.Root == pinned.Root && settings.Adapter == pinned.Adapter && settings.ScannerReference == pinned.ScannerReference &&
            settings.ClamdPort == pinned.ClamdPort && settings.RetentionReference == pinned.RetentionReference && objects.Owns(row.StorageReference);
        if (!Same()) return await RiskCommands.Fail(h, CommandAction, 503, "file_settings_unavailable", id);
        var finalizing = false;
        try
        {
            await SecureFileEndpoints.ReceiveAsync(objects, pinned, actor.TenantId, row.Id, row.Mime, row.Length, row.Checksum, h.Request.Body, ct);
            if ((await Holder(draft.PersonId))?.Id != actor.Id) return await RiskCommands.Fail(h, CommandAction, 403, "permission_denied", id);
            if (!Same()) return await RiskCommands.Fail(h, CommandAction, 503, "file_settings_unavailable", id);
            row.State = "Receiving";
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { return await RiskCommands.Fail(h, CommandAction, 409, "file_attempt_conflict", id); }
            finalizing = true;
            var provider = await objects.CommitAsync(actor.TenantId, row.Id, row.Checksum, row.Length, row.Mime, ct);
            if ((await Holder(draft.PersonId))?.Id != actor.Id) return await RiskCommands.Fail(h, CommandAction, 403, "permission_denied", id);
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            if (!await db.CrewCredentialDrafts.AnyAsync(d => d.Id == id && d.State == CrewSelfServicePolicy.Draft, ct)) return await RiskCommands.Fail(h, CommandAction, 409, "invalid_state", id);
            (row.State, row.ProviderVersion, row.ProviderETag, row.RetentionReference, row.ScannerReference, row.ScannedAt) = ("CleanTransport", provider.Version, provider.ETag, pinned.RetentionReference, pinned.ScannerReference, RiskCommands.Now(h));
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            await RiskCommands.Audit(h, CommandAction, "Success", id);
            return await Current();
        }
        catch (FileObjectBusyException) { return await RiskCommands.Fail(h, CommandAction, 409, "file_attempt_conflict", id); }
        catch (Exception e) when (e is IOException or InvalidDataException or System.Net.Sockets.SocketException or OperationCanceledException or DbUpdateException)
        {
            // An unknown outcome keeps the fenced attempt and its private bytes for the audited reconciliation; nothing is deleted here.
            db.ChangeTracker.Clear();
            var (status, code) = SecureFileEndpoints.TransferRefusal(e, finalizing);
            return await RiskCommands.Fail(h, CommandAction, status, code, id);
        }
    }

    // ---- HR review ----
    // A reviewer sees the people of the vessels in the own scope; a tenant-wide reader sees every person.
    // Only ever a subquery of ids (never tracked). It must carry no AsNoTracking: EF Core applies a nested AsNoTracking to the WHOLE query, so the
    // draft or request that Review/Decide load through it would be untracked and their decision silently not saved (only the receipt was).
    private static IQueryable<Guid> Reach(PoseidonDbContext db, TrustedActor a)
    {
        if (a.TenantWideRead || a.TenantWideManage) return db.Persons.Select(p => p.Id);
        var vessels = a.Scope(db.Vessels).Select(v => v.Id);
        return db.CrewAssignments.Where(x => vessels.Contains(x.VesselId)).Select(x => x.PersonId);
    }

    private static async Task<Dictionary<Guid, HrPersonLabelDto>> Labels(HttpContext h, PoseidonDbContext db, TrustedActor a, IEnumerable<Guid> people, CancellationToken ct)
    {
        var ids = people.Distinct().ToArray();
        return (await db.Persons.AsNoTracking().Where(p => ids.Contains(p.Id)).ToArrayAsync(ct)).ToDictionary(p => p.Id, p => HrEndpoints.Label(h, a, p));
    }

    private static async Task<SelfServiceReviewDraftDto[]> ReviewDrafts(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid? only, CancellationToken ct)
    {
        if (!ReadsDrafts(a)) return [];
        var reach = Reach(db, a);
        var rows = await db.CrewCredentialDrafts.AsNoTracking().Where(d => (only == null ? d.State == CrewSelfServicePolicy.Draft : d.Id == only) && reach.Contains(d.PersonId))
            .OrderBy(d => d.CreatedAt).Take(100).ToArrayAsync(ct);
        var ids = rows.Select(d => d.Id).ToArray();
        var files = await db.CrewCredentialDraftFiles.AsNoTracking().Where(f => ids.Contains(f.DraftId)).ToDictionaryAsync(f => f.DraftId, ct);
        var links = await LinksOf(db, a.Id, ct); var labels = await Labels(h, db, a, rows.Select(d => d.PersonId), ct); var ready = SecureFileEndpoints.Ready(h);
        return [.. rows.Select(d =>
        {
            var file = files.GetValueOrDefault(d.Id); var holder = links.Ever.Contains(d.PersonId);
            return new SelfServiceReviewDraftDto(d.Id, labels.GetValueOrDefault(d.PersonId) ?? new(d.PersonId, null, "Unavailable"), d.CertificateType, d.CertificateNumber, d.Issuer, d.IssueDate, d.ExpiryDate,
                d.State, FileState(file), d.CreatedAt, d.Version, ReviewsDrafts(a) && d.State == CrewSelfServicePolicy.Draft && d.Provenance != "SyntheticUnverified" && !holder && links.Own != null, ready && !holder && file?.State == "CleanTransport");
        })];
    }

    private static async Task<SelfServiceReviewRequestDto[]> ReviewRequests(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid? only, CancellationToken ct)
    {
        if (!ReadsRequests(a)) return [];
        var reach = Reach(db, a);
        var rows = await db.CrewCorrectionRequests.AsNoTracking().Where(r => (only == null ? r.State == CrewSelfServicePolicy.Open : r.Id == only) && reach.Contains(r.PersonId))
            .OrderBy(r => r.CreatedAt).Take(100).ToArrayAsync(ct);
        var links = await LinksOf(db, a.Id, ct); var labels = await Labels(h, db, a, rows.Select(r => r.PersonId), ct);
        return [.. rows.Select(r => new SelfServiceReviewRequestDto(r.Id, labels.GetValueOrDefault(r.PersonId) ?? new(r.PersonId, null, "Unavailable"), r.Field, r.Requested, r.State, r.CreatedAt, r.Version,
            DecidesRequests(a) && r.State == CrewSelfServicePolicy.Open && !links.Ever.Contains(r.PersonId) && links.Own != null))];
    }

    private static async Task<IResult> Reviews(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (h.Request.Query.Count != 0) return await RiskCommands.Fail(h, ReviewRead, 400, "invalid_query");
        var a = RiskCommands.Actor(h);
        if (!Reviews(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, ReviewRead, 403, "permission_denied");
        var page = new SelfServiceReviewPageDto(await ReviewDrafts(h, db, a, null, ct), await ReviewRequests(h, db, a, null, ct), ReadsDrafts(a), ReadsRequests(a));
        await RiskCommands.Audit(h, ReviewRead, "Success");
        return Results.Json(page, RiskCommands.Json);
    }

    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> FreshReviewDraft(HttpContext h) => async (db, a, _, id, ct) => (await ReviewDrafts(h, db, a, id, ct)).SingleOrDefault();
    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> FreshReviewRequest(HttpContext h) => async (db, a, _, id, ct) => (await ReviewRequests(h, db, a, id, ct)).SingleOrDefault();

    private static async Task<RiskOutcome> Review(RiskContext<CrewCredentialDraftReviewCommand> c, HttpContext h)
    {
        var cmd = c.Command;
        var reach = Reach(c.Db, c.Actor); var d = await c.Db.CrewCredentialDrafts.SingleOrDefaultAsync(x => x.Id == c.RouteId && reach.Contains(x.PersonId), c.Ct);
        if (d == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (d.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        // A synthetic demonstration draft is never decided: the database keeps it DRAFT or WITHDRAWN.
        if (d.Provenance == "SyntheticUnverified") return RiskOutcome.Fail(409, "invalid_state");
        var links = await LinksOf(c.Db, c.Actor.Id, c.Ct);
        var clean = await c.Db.CrewCredentialDraftFiles.AnyAsync(f => f.DraftId == d.Id && f.State == "CleanTransport", c.Ct);
        var failure = CrewSelfServicePolicy.Review(d.State, cmd.Decision, cmd.Reason, d.PersonId, links.Ever, links.Own != null, clean);
        if (failure != null) return RiskOutcome.Fail(failure switch { "invalid_reason" => 400, "separation_of_duties" => 403, "invalid_state" => 409, _ => 422 }, failure);
        (d.State, d.ReviewedBy, d.ReviewerPersonId, d.ReviewReason, d.ReviewedAt, d.SavedAt) = (cmd.Decision == "VERIFY" ? CrewSelfServicePolicy.Verified : CrewSelfServicePolicy.Rejected, c.Actor.Id, links.Own, cmd.Reason, c.Now, c.Now);
        d.Revision++; await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(d.Id, d.Revision);
    }

    private static async Task<RiskOutcome> Decide(RiskContext<CrewCorrectionRequestDecideCommand> c)
    {
        var cmd = c.Command;
        var reach = Reach(c.Db, c.Actor); var r = await c.Db.CrewCorrectionRequests.SingleOrDefaultAsync(x => x.Id == c.RouteId && reach.Contains(x.PersonId), c.Ct);
        if (r == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (r.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        var links = await LinksOf(c.Db, c.Actor.Id, c.Ct);
        var failure = CrewSelfServicePolicy.Decide(r.State, cmd.Decision, cmd.Note, r.PersonId, links.Ever);
        if (failure != null) return RiskOutcome.Fail(failure switch { "invalid_reason" => 400, "separation_of_duties" => 403, _ => 409 }, failure);
        // SEC-HARDEN-20261225 (06-HR-FIN-03): as for a credential draft, the one who answers is a PERSON (an active link): an unlinked account, for instance a
        // second account of the requester, cannot be told apart from the requester and answers nothing.
        if (links.Own == null) return RiskOutcome.Fail(422, "reviewer_person_required");
        (r.State, r.DecidedBy, r.DecisionNote, r.DecidedAt) = (cmd.Decision, c.Actor.Id, cmd.Note, c.Now); r.Revision++;
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(r.Id, r.Revision);
    }

    // The reviewer opens the document with a short-lived capability bound to the reviewer, the draft and the file; the holder never reviews it.
    private static async Task<CrewCredentialDraftFile?> Openable(PoseidonDbContext db, TrustedActor a, Guid id, CancellationToken ct)
    {
        var links = await LinksOf(db, a.Id, ct);
        var reach = Reach(db, a); var draft = await db.CrewCredentialDrafts.AsNoTracking().SingleOrDefaultAsync(d => d.Id == id && reach.Contains(d.PersonId), ct);
        if (draft == null || links.Ever.Contains(draft.PersonId)) return null;
        return await db.CrewCredentialDraftFiles.AsNoTracking().SingleOrDefaultAsync(f => f.DraftId == id && f.State == "CleanTransport", ct);
    }

    private static async Task<IResult> FileAccess(Guid id, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        var a = RiskCommands.Actor(h);
        if (!ReadsDrafts(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, ReviewCommand, 403, "permission_denied", id);
        try { await h.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(h); }
        catch (AntiforgeryValidationException) { return await RiskCommands.Fail(h, ReviewCommand, 403, "csrf_invalid", id); }
        if (!SecureFileEndpoints.Ready(h)) return await RiskCommands.Fail(h, ReviewCommand, 503, "file_settings_unavailable", id);
        var file = await Openable(db, a, id, h.RequestAborted);
        if (file == null) return await RiskCommands.Fail(h, ReviewCommand, 404, "resource_not_found", id);
        var expires = RiskCommands.Now(h).AddSeconds(h.RequestServices.GetRequiredService<SecureFileSettings>().CapabilitySeconds);
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, "FileAccessIssue", "Success", resourceId: file.Id);
        return Results.Json(new SelfServiceFileAccessDto(h.RequestServices.GetRequiredService<FileCapabilities>().Issue(a.TenantId, a.Id, id, file.Id, 1, expires), expires), RiskCommands.Json);
    }

    private static async Task<IResult> Download(Guid id, HttpContext h, PoseidonDbContext db)
    {
        var (a, ct) = (RiskCommands.Actor(h), h.RequestAborted);
        if (!ReadsDrafts(a) || db.TenantId != a!.TenantId || h.Request.Query.Count != 0) return await RiskCommands.Fail(h, ReviewRead, 403, "permission_denied", id);
        if (!SecureFileEndpoints.Ready(h)) return await RiskCommands.Fail(h, ReviewRead, 503, "file_settings_unavailable", id);
        var row = await Openable(db, a, id, ct);
        if (row == null) return await RiskCommands.Fail(h, ReviewRead, 404, "resource_not_found", id);
        if (h.Request.Headers["X-File-Capability"].Count != 1 || !h.RequestServices.GetRequiredService<FileCapabilities>().Valid(h.Request.Headers["X-File-Capability"], a.TenantId, a.Id, id, row.Id, 1, RiskCommands.Now(h)))
            return await RiskCommands.Fail(h, ReviewRead, 403, "file_capability_invalid", id);
        FileStream? stream = null;
        try
        {
            stream = await h.RequestServices.GetRequiredService<FileObjects>().OpenAsync(new StoredFile { TenantId = row.TenantId, Id = row.Id, Name = "", Checksum = row.Checksum, Length = row.Length, Mime = row.Mime,
                ProviderVersion = row.ProviderVersion, ProviderETag = row.ProviderETag, ProviderReference = row.StorageReference, RetentionReference = row.RetentionReference!, ScannerReference = row.ScannerReference! }, ct);
            if (stream.Length != row.Length || Convert.ToHexString(await SHA256.HashDataAsync(stream, ct)) != row.Checksum) throw new InvalidDataException();
            stream.Position = 0;
            await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, "FileDownload", "Authorized", resourceId: row.Id);
            var name = "certificate" + (row.Mime == "image/png" ? ".png" : row.Mime == "image/jpeg" ? ".jpg" : ".pdf");
            return Results.Stream(stream, row.Mime, name, enableRangeProcessing: false);
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            if (stream != null) await stream.DisposeAsync();
            return await RiskCommands.Fail(h, ReviewRead, 503, "file_bytes_unavailable", id);
        }
        catch { if (stream != null) await stream.DisposeAsync(); throw; }
    }
}
