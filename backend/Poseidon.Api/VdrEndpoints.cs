using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// PS-VDR-AN-01 Phase 1 commands (G20). Every route is vessel-scoped (?vesselId=), runs the shared NATIVE-COMMAND-1 transport (CSRF, Idempotency-Key
// receipt, strict JSON, one SERIALIZABLE transaction, attributed audit) and is refused by default (G17). A case is a safety event / near miss that
// the actor may read; a confidential or anonymous case (RESTRICTED) also needs a safety event team right. Nothing here commands the device.
public static partial class VdrEndpoints
{
    internal const string Read = "VdrRead", Command = "VdrCommand";
    internal static bool Has(TrustedActor? a, string permission) => a?.CanRead == true && a.Permissions.Contains(permission);
    private static bool Writer(TrustedActor? a, string permission) => a?.HasWriteAttribution == true && Has(a, permission);
    private static bool AnyCaseRight(TrustedActor? a) => VdrPolicy.Permissions.Any(p => Has(a, p));
    /// <summary>Workspace destination predicate: any VDR right opens the page; every read still checks its own right.</summary>
    internal static bool Readable(TrustedActor? a) => AnyCaseRight(a) || Has(a, VdrPolicy.SettingDraftPermission) || Has(a, VdrPolicy.SettingApprovePermission);

    public static void MapVdr(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/vdr").RequireAuthorization("DirectoryRead");
        // E01 device profile and annual test
        g.MapGet("/fleet", (HttpContext h, PoseidonDbContext db) => Fleet(h, db)).WithName("VdrFleetRead").Produces<VdrFleetDto>();
        g.MapGet("/device", (HttpContext h, PoseidonDbContext db) => DeviceView(h, db)).WithName("VdrDeviceRead").Produces<VdrDeviceViewDto>();
        g.MapPost("/device", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<VdrDeviceCommand>(h, db, "VdrDeviceSave", Command, true, null, null,
            (a, _) => Writer(a, VdrPolicy.ProfileEdit), _ => DeviceKey(h), SaveDevice, FreshDevice(h))).WithName("VdrDeviceSave").Accepts<VdrDeviceCommand>("application/json").Produces<VdrDeviceViewDto>();
        g.MapPost("/device/applicability", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<VdrApplicabilityCommand>(h, db, "VdrApplicabilityAssess", Command, true, null, null,
            (a, _) => Writer(a, VdrPolicy.ApplicabilityAssess) && CertificateRenewalEndpoints.Human(h, a!), _ => DeviceKey(h), Assess, FreshDevice(h)))
            .WithName("VdrApplicabilityAssess").Accepts<VdrApplicabilityCommand>("application/json").Produces<VdrDeviceViewDto>();
        g.MapPost("/device/test-tasks", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<VdrTestTaskCommand>(h, db, "VdrTestTaskOpen", Command, true, null, null,
            (a, _) => Writer(a, VdrPolicy.ProfileEdit), c => c.Id, OpenTestTask, FreshDevice(h))).WithName("VdrTestTaskOpen").Accepts<VdrTestTaskCommand>("application/json").Produces<VdrDeviceViewDto>();
        g.MapPost("/device/tests", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<VdrTestCommand>(h, db, "VdrTestRecord", Command, true, null, null,
            (a, _) => Writer(a, VdrPolicy.ProfileEdit), c => c.Id, RecordTest, FreshDevice(h))).WithName("VdrTestRecord").Accepts<VdrTestCommand>("application/json").Produces<VdrDeviceViewDto>();
        // Cases (E02-E05)
        g.MapGet("/cases", (HttpContext h, PoseidonDbContext db) => Cases(h, db)).WithName("VdrCaseList").Produces<VdrCaseListDto>();
        g.MapGet("/cases/{caseId:guid}", (Guid caseId, HttpContext h, PoseidonDbContext db) => CaseRead(h, db, caseId)).WithName("VdrCaseRead").Produces<VdrCaseDto>();
        g.MapPost("/cases/{caseId:guid}/tasks", (Guid caseId, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<VdrTaskOpenCommand>(h, db, "VdrTaskOpen", Command, true, caseId, null,
            (a, _) => Writer(a, VdrPolicy.TaskOpen), c => c.Id, OpenTask, FreshCase(h, caseId))).WithName("VdrTaskOpen").Accepts<VdrTaskOpenCommand>("application/json").Produces<VdrCaseDto>();
        g.MapPost("/tasks/{taskId:guid}/statements", (Guid taskId, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<VdrStatementCommand>(h, db, "VdrTaskStatement", Command, true, taskId, null,
            (a, _) => Writer(a, VdrPolicy.TaskReport) || Writer(a, VdrPolicy.TaskOpen) || Writer(a, VdrPolicy.TaskVerify) || Writer(a, VdrPolicy.ExceptionReviewPermission), c => c.Id, c => Statement(c, CertificateRenewalEndpoints.Human(h, c.Actor)), FreshTaskCase(h, taskId)))
            .WithName("VdrTaskStatement").Accepts<VdrStatementCommand>("application/json").Produces<VdrCaseDto>().Produces<RiskFailure>(422);
        g.MapPost("/cases/{caseId:guid}/packages", (Guid caseId, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<VdrPackageCommand>(h, db, "VdrPackageRegister", Command, true, caseId, null,
            (a, _) => Writer(a, VdrPolicy.PackageImport), c => c.Id, RegisterPackage, FreshCase(h, caseId))).WithName("VdrPackageRegister").Accepts<VdrPackageCommand>("application/json").Produces<VdrCaseDto>();
        g.MapPost("/cases/{caseId:guid}/package-checks", (Guid caseId, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<VdrPackageCheckCommand>(h, db, "VdrPackageCheck", Command, true, caseId, null,
            (a, _) => Writer(a, VdrPolicy.PackageImport), c => c.PackageId, CheckPackage, FreshCase(h, caseId))).WithName("VdrPackageCheck").Accepts<VdrPackageCheckCommand>("application/json").Produces<VdrCaseDto>();
        g.MapPost("/packages/{packageId:guid}/copies", (Guid packageId, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<VdrCopyCommand>(h, db, "VdrCopyCreate", Command, true, packageId, null,
            (a, _) => Writer(a, VdrPolicy.PackageImport), c => c.Id, CreateCopy, FreshCopy)).WithName("VdrCopyCreate").Accepts<VdrCopyCommand>("application/json").Produces<VdrCopyDto>().Produces<RiskFailure>(422);
        g.MapPost("/copies/{copyId:guid}/chunks", (Guid copyId, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<VdrChunkCommand>(h, db, "VdrCopyChunk", Command, true, copyId, null,
            (a, _) => Writer(a, VdrPolicy.PackageImport), _ => copyId, Chunk, FreshCopy)).WithName("VdrCopyChunk").Accepts<VdrChunkCommand>("application/json").Produces<VdrCopyDto>();
        g.MapPost("/copies/{copyId:guid}/seal", (Guid copyId, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<VdrSealCommand>(h, db, "VdrCopySeal", Command, true, copyId, null,
            (a, _) => Writer(a, VdrPolicy.PackageImport), _ => copyId, Seal, FreshCopy)).WithName("VdrCopySeal").Accepts<VdrSealCommand>("application/json").Produces<VdrCopyDto>().Produces<RiskFailure>(422);
        g.MapPost("/cases/{caseId:guid}/entries", (Guid caseId, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<VdrEntryCommand>(h, db, "VdrEntryRecord", Command, true, caseId, null,
            (a, _) => Writer(a, VdrPolicy.FindingDraft) || Writer(a, VdrPolicy.TaskReport), c => c.Id, Entry, FreshCase(h, caseId))).WithName("VdrEntryRecord").Accepts<VdrEntryCommand>("application/json").Produces<VdrCaseDto>();
        g.MapPost("/cases/{caseId:guid}/tug-links", (Guid caseId, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<VdrLinkCommand>(h, db, "VdrTugLink", Command, true, caseId, null,
            (a, _) => Writer(a, VdrPolicy.FindingDraft), c => c.Id, LinkTug, FreshCase(h, caseId))).WithName("VdrTugLink").Accepts<VdrLinkCommand>("application/json").Produces<VdrCaseDto>();
        g.MapGet("/timeline", (HttpContext h, PoseidonDbContext db) => Timeline(h, db)).WithName("VdrTimelineRead").Produces<VdrTimelineDto>();
        g.MapPost("/cases/{caseId:guid}/reviews", (Guid caseId, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<VdrReviewCommand>(h, db, "VdrReviewSave", Command, true, caseId, null,
            (a, _) => Writer(a, VdrPolicy.FindingDraft), c => c.Id, SaveReview, FreshCase(h, caseId))).WithName("VdrReviewSave").Accepts<VdrReviewCommand>("application/json").Produces<VdrCaseDto>();
        g.MapPost("/reviews/{reviewId:guid}/decision", (Guid reviewId, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<VdrReviewDecisionCommand>(h, db, "VdrReviewDecide", Command, true, reviewId, null,
            (a, _) => (Writer(a, VdrPolicy.FindingDraft) || Writer(a, VdrPolicy.TaskVerify)) && CertificateRenewalEndpoints.Human(h, a!), _ => reviewId, DecideReview, FreshReviewCase(h, reviewId)))
            .WithName("VdrReviewDecide").Accepts<VdrReviewDecisionCommand>("application/json").Produces<VdrCaseDto>();
        // E07
        g.MapGet("/dashboard", (HttpContext h, PoseidonDbContext db) => Dashboard(h, db)).WithName("VdrDashboardRead").Produces<VdrDashboardDto>();
        // Phases 2-3 (G22 setting, automatic intake, AI summary).
        MapVdrAutomation(g);
    }

    // The device of a vessel has one stable id derived from nothing the client sends: the receipt resource is the vessel route itself.
    private static Guid? DeviceKey(HttpContext h) => Guid.TryParseExact(h.Request.Query["vesselId"], "D", out var v) ? v : null;
    private static DateOnly Today(DateTimeOffset now) => DateOnly.FromDateTime(now.UtcDateTime.AddHours(14));
    internal static string Hash(object value) => RegisterStorage.Hash(JsonSerializer.Serialize(value, RiskCommands.Json));

    // ---- case access -------------------------------------------------------------------------------------------------------
    internal static bool Restricted(SafetyEvent e) => e.ReportingMode != SafetyEventPolicy.Named;
    internal static async Task<SafetyEvent?> CaseOf(PoseidonDbContext db, TrustedActor a, Guid vessel, Guid caseId, CancellationToken ct)
    {
        var e = await db.SafetyEvents.AsNoTracking().SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == caseId, ct);
        if (e == null || !AnyCaseRight(a)) return null;
        var mine = await SafetyEventReader.IsReporter(db, e, a.Id, ct);
        if (!SafetyEventReader.Visible(a, e, mine)) return null;
        // RESTRICTED file: the event read right is not enough (G18 "Korumalı olaylar").
        if (Restricted(e) && !SafetyEventAccess.Team(a)) return null;
        return e;
    }

    // ---- E01 ---------------------------------------------------------------------------------------------------------------
    private static async Task<RiskOutcome> SaveDevice(RiskContext<VdrDeviceCommand> c)
    {
        var x = c.Command;
        if (!VdrPolicy.In(x.DeviceStatus, VdrPolicy.DeviceStatuses) || !VdrPolicy.ValidChannelSupport(x.Channels) || !VdrPolicy.Optional(x.StatusReason, VdrPolicy.MaxText) ||
            !VdrPolicy.Optional(x.Manufacturer, VdrPolicy.MaxName) || !VdrPolicy.Optional(x.Model, VdrPolicy.MaxName) || !VdrPolicy.Optional(x.SerialNo, 100) ||
            !VdrPolicy.Optional(x.FileProfile, VdrPolicy.MaxName) || !VdrPolicy.Optional(x.ProfileVersion, 100) || !VdrPolicy.Optional(x.MaintenancePlanRef, VdrPolicy.MaxRef) ||
            x.StatusSourceDate > Today(c.Now) || x.InstalledOn > Today(c.Now) || x.EquipmentId == Guid.Empty) return RiskOutcome.Fail(400, "invalid_request");
        // An absent device carries no make or model: "no device" with a serial number is a contradiction, not a draft.
        if (x.DeviceStatus is VdrPolicy.NoDevice && (x.Manufacturer ?? x.Model ?? x.SerialNo) != null) return RiskOutcome.Fail(400, "invalid_request");
        var vessel = c.Vessel!.Value;
        var row = await c.Db.VdrDevices.SingleOrDefaultAsync(d => d.VesselId == vessel, c.Ct);
        if (row == null ? x.ExpectedVersion != null : row.Version != x.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (row == null) { row = new() { TenantId = c.Actor.TenantId, VesselId = vessel, Id = Guid.NewGuid(), Revision = 0 }; c.Db.VdrDevices.Add(row); }
        row.Revision += 1; row.DeviceStatus = x.DeviceStatus; row.StatusReason = Trim(x.StatusReason); row.StatusSourceDate = x.StatusSourceDate; row.EquipmentId = x.EquipmentId;
        row.Manufacturer = Trim(x.Manufacturer); row.Model = Trim(x.Model); row.SerialNo = Trim(x.SerialNo); row.InstalledOn = x.InstalledOn; row.FileProfile = Trim(x.FileProfile);
        row.ProfileVersion = Trim(x.ProfileVersion); row.ChannelsJson = JsonSerializer.Serialize(x.Channels.OrderBy(i => i.Channel, StringComparer.Ordinal).ToArray(), RiskCommands.Json);
        row.MaintenancePlanRef = Trim(x.MaintenancePlanRef); row.SavedBy = c.Actor.Id; row.SavedAt = c.Now; row.Provenance = "UserDeclaredUnverified";
        AddRevision(c.Db, row, "SAVE", c.Actor.Id, c.Now);
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(vessel, row.Revision);
    }
    private static string? Trim(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
    private static void AddRevision(PoseidonDbContext db, VdrDevice d, string reason, Guid actor, DateTimeOffset now)
    {
        var content = JsonSerializer.Serialize(new { d.DeviceStatus, d.StatusReason, d.StatusSourceDate, d.EquipmentId, d.Manufacturer, d.Model, d.SerialNo, d.InstalledOn, d.FileProfile, d.ProfileVersion,
            d.ChannelsJson, d.MaintenancePlanRef, d.Applicability, d.ApplicabilityBasis, d.ExemptionRef, d.ApplicabilityBy, d.ApplicabilityAt }, RiskCommands.Json);
        db.VdrDeviceRevisions.Add(new() { TenantId = d.TenantId, VesselId = d.VesselId, DeviceId = d.Id, Revision = d.Revision, ReasonCode = reason, ContentJson = content,
            Hash = RegisterStorage.Hash(content), ActorId = actor, SavedAt = now });
    }

    private static async Task<RiskOutcome> Assess(RiskContext<VdrApplicabilityCommand> c)
    {
        var x = c.Command; var row = await c.Db.VdrDevices.SingleOrDefaultAsync(d => d.VesselId == c.Vessel!.Value, c.Ct);
        if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (row.Version != x.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (VdrPolicy.ApplicabilityRefusal(x.State, x.Basis, Trim(x.ExemptionRef)) is { } refusal) return RiskOutcome.Fail(refusal == "invalid_request" ? 400 : 422, refusal);
        // The person who described the device does not also decide its applicability (G22 maker/checker spirit; 54.02 separation of duties).
        if (x.State != VdrPolicy.ReviewRequired && (row.SavedBy == c.Actor.Id ||
            await c.Db.VdrDeviceRevisions.AnyAsync(v => v.DeviceId == row.Id && v.ReasonCode != "APPLICABILITY" && v.ActorId == c.Actor.Id, c.Ct))) return RiskOutcome.Fail(403, "separation_of_duties");
        row.Revision += 1; row.Applicability = x.State; row.ApplicabilityBasis = Trim(x.Basis); row.ExemptionRef = Trim(x.ExemptionRef);
        row.ApplicabilityBy = x.State == VdrPolicy.ReviewRequired && x.Basis == null ? null : c.Actor.Id; row.ApplicabilityAt = row.ApplicabilityBy == null ? null : c.Now;
        AddRevision(c.Db, row, "APPLICABILITY", c.Actor.Id, c.Now);
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(c.Vessel!.Value, row.Revision);
    }

    private static async Task<RiskOutcome> OpenTestTask(RiskContext<VdrTestTaskCommand> c)
    {
        var x = c.Command; if (x.Id == Guid.Empty || !VdrPolicy.Text(x.Period, 1, 32)) return RiskOutcome.Fail(400, "invalid_request");
        var device = await c.Db.VdrDevices.AsNoTracking().SingleOrDefaultAsync(d => d.VesselId == c.Vessel!.Value, c.Ct);
        if (device == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (device.DeviceStatus is not (VdrPolicy.Vdr or VdrPolicy.SVdr)) return RiskOutcome.Fail(422, "device_not_present");
        // One open task per device and control period (G02, T10).
        if (await c.Db.VdrTestTasks.AnyAsync(t => t.DeviceId == device.Id && t.State == "OPEN", c.Ct)) return RiskOutcome.Fail(409, "test_task_open");
        c.Db.VdrTestTasks.Add(new() { TenantId = c.Actor.TenantId, VesselId = device.VesselId, Id = x.Id, DeviceId = device.Id, Period = x.Period.Trim(), DueOn = x.DueOn, CreatedBy = c.Actor.Id, CreatedAt = c.Now });
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(device.VesselId, 1);
    }

    private static async Task<RiskOutcome> RecordTest(RiskContext<VdrTestCommand> c)
    {
        var x = c.Command; if (x.Id == Guid.Empty) return RiskOutcome.Fail(400, "invalid_request");
        var device = await c.Db.VdrDevices.AsNoTracking().SingleOrDefaultAsync(d => d.VesselId == c.Vessel!.Value, c.Ct);
        if (device == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (device.DeviceStatus is not (VdrPolicy.Vdr or VdrPolicy.SVdr)) return RiskOutcome.Fail(422, "device_not_present");
        if (VdrPolicy.TestRefusal(x.TestedOn, Today(c.Now), x.Result, x.Organisation, Trim(x.CertificateNo), Trim(x.EvidenceRef), Trim(x.ValidityBasis)) is { } refusal)
            return RiskOutcome.Fail(refusal == "invalid_request" ? 400 : 422, refusal);
        c.Db.VdrAnnualTests.Add(new() { TenantId = c.Actor.TenantId, VesselId = device.VesselId, Id = x.Id, DeviceId = device.Id, TestedOn = x.TestedOn, Result = x.Result,
            Organisation = Trim(x.Organisation), CertificateNo = Trim(x.CertificateNo), EvidenceRef = Trim(x.EvidenceRef), ValidityBasis = Trim(x.ValidityBasis), ActorId = c.Actor.Id, SavedAt = c.Now });
        await c.Db.SaveChangesAsync(c.Ct);
        // The open task of the period is done by this test; a failed test still closes it and asks for technical review instead.
        if (await c.Db.VdrTestTasks.SingleOrDefaultAsync(t => t.DeviceId == device.Id && t.State == "OPEN", c.Ct) is { } task) { task.State = "DONE"; task.ClosedByTestId = x.Id; await c.Db.SaveChangesAsync(c.Ct); }
        return RiskOutcome.Ok(device.VesselId, 1);
    }

    // ---- E02 ---------------------------------------------------------------------------------------------------------------
    private static async Task<RiskOutcome> OpenTask(RiskContext<VdrTaskOpenCommand> c)
    {
        var x = c.Command; var vessel = c.Vessel!.Value;
        if (x.Id == Guid.Empty || x.DeviceId == Guid.Empty || x.AssigneeId == Guid.Empty || !VdrPolicy.Text(x.Reason, VdrPolicy.MinReason, VdrPolicy.MaxText) || !VdrPolicy.Optional(x.PolicyRef, VdrPolicy.MaxRef))
            return RiskOutcome.Fail(400, "invalid_request");
        if (await CaseOf(c.Db, c.Actor, vessel, c.RouteId!.Value, c.Ct) == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (x.DeviceId is { } device && !await c.Db.VdrDevices.AnyAsync(d => d.VesselId == vessel && d.Id == device, c.Ct)) return RiskOutcome.Fail(404, "resource_not_found");
        var key = x.DeviceId ?? Guid.Empty;
        var earlier = await c.Db.VdrPreservationTasks.AsNoTracking().Where(t => t.CaseId == c.RouteId && t.SourceKey == key).OrderByDescending(t => t.AttemptNo).ToArrayAsync(c.Ct);
        if (earlier.Any(t => VdrPolicy.IsOpen(t.State))) return RiskOutcome.Fail(409, "task_open");
        // A device decided later is reconciled with the task that had none (G19 PreservationTask): no second open task for the same case.
        if (await c.Db.VdrPreservationTasks.AnyAsync(t => t.CaseId == c.RouteId && (key == Guid.Empty || t.SourceKey == Guid.Empty) && VdrPolicy.OpenTaskStates.Contains(t.State), c.Ct))
            return RiskOutcome.Fail(409, "task_open");
        var previous = earlier.FirstOrDefault();
        // With a matching company rule the task waits for confirmation; without one the master first assesses (G03). No legal period is invented.
        c.Db.VdrPreservationTasks.Add(new() { TenantId = c.Actor.TenantId, VesselId = vessel, Id = x.Id, CaseId = c.RouteId!.Value, DeviceId = x.DeviceId, SourceKey = key,
            State = x.PolicyRef == null ? VdrPolicy.Assessment : VdrPolicy.Awaiting, PolicyRef = Trim(x.PolicyRef), AssigneeId = x.AssigneeId, DueAt = x.DueAt,
            AttemptNo = (previous?.AttemptNo ?? 0) + 1, PreviousTaskId = previous?.Id, OpenReason = x.Reason.Trim(), OpenedBy = c.Actor.Id, OpenedAt = c.Now });
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(x.Id, 1);
    }

    private static async Task<RiskOutcome> Statement(RiskContext<VdrStatementCommand> c, bool human)
    {
        var x = c.Command; var vessel = c.Vessel!.Value;
        if (x.Id == Guid.Empty || !VdrPolicy.In(x.Kind, VdrPolicy.StatementKinds)) return RiskOutcome.Fail(400, "invalid_request");
        var task = await c.Db.VdrPreservationTasks.SingleOrDefaultAsync(t => t.VesselId == vessel && t.Id == c.RouteId, c.Ct);
        if (task == null || await CaseOf(c.Db, c.Actor, vessel, task.CaseId, c.Ct) == null) return RiskOutcome.Fail(404, "resource_not_found");
        // The right of each statement kind (G17): the master/officer reports, an independent verifier verifies, the DPA reviews an exception.
        var right = x.Kind switch
        {
            VdrPolicy.Verify or VdrPolicy.Return => Writer(c.Actor, VdrPolicy.TaskVerify),
            VdrPolicy.ExceptionReview => Writer(c.Actor, VdrPolicy.ExceptionReviewPermission),
            VdrPolicy.ConfirmNeed => Writer(c.Actor, VdrPolicy.TaskOpen),
            _ => Writer(c.Actor, VdrPolicy.TaskReport)
        };
        if (!right) return RiskOutcome.Fail(403, "permission_denied");
        // Verifying, returning and reviewing an exception are a person's decisions, never an automated or impersonated actor's.
        if (x.Kind is VdrPolicy.Verify or VdrPolicy.Return or VdrPolicy.ExceptionReview && !human) return RiskOutcome.Fail(403, "permission_denied");
        if (task.Revision != x.ExpectedRevision) return RiskOutcome.Fail(409, "version_conflict");
        string? source = null; DateTimeOffset? utc = null;
        if (x.OccurredAt != null && (!VdrPolicy.ParseSourceTime(x.OccurredAt, out utc, out _) || utc == null || utc > c.Now.AddMinutes(5))) return RiskOutcome.Fail(400, "occurred_at_invalid");
        if (x.OccurredAt != null) source = x.OccurredAt;
        if (x.Method != null && !VdrPolicy.In(x.Method, VdrPolicy.Methods) || !VdrPolicy.Optional(x.EvidenceRef, VdrPolicy.MaxRef) || !VdrPolicy.Optional(x.Reason, VdrPolicy.MaxText) ||
            !VdrPolicy.Optional(x.AlternativeSource, VdrPolicy.MaxText)) return RiskOutcome.Fail(400, "invalid_request");
        var missing = new List<string>();
        if (x.Kind == VdrPolicy.Report) { if (source == null) missing.Add("occurred_at"); if (x.Method == null) missing.Add("method"); if (string.IsNullOrWhiteSpace(x.EvidenceRef)) missing.Add("evidence_ref"); }
        if (x.Kind is VdrPolicy.Return or VdrPolicy.DeclareNotPreserved or VdrPolicy.DeclareNotApplicable or VdrPolicy.ExceptionReview && !VdrPolicy.Text(x.Reason, VdrPolicy.MinReason, VdrPolicy.MaxText)) missing.Add("reason");
        if (x.Kind == VdrPolicy.DeclareNotPreserved && string.IsNullOrWhiteSpace(x.AlternativeSource)) missing.Add("alternative_source");
        if (missing.Count > 0) return RiskOutcome.Fail(422, "statement_incomplete", [.. missing]);
        // NOT_APPLICABLE: the device is confirmed absent by an authorised person; the device obligation itself stays open in E01 (G03 table).
        // A task opened without a device checks the vessel's profile: UNKNOWN or no profile never becomes "not applicable".
        if (x.Kind == VdrPolicy.DeclareNotApplicable && !await c.Db.VdrDevices.AnyAsync(d => d.VesselId == vessel && (task.DeviceId == null || d.Id == task.DeviceId) && d.DeviceStatus == VdrPolicy.NoDevice, c.Ct))
            return RiskOutcome.Fail(422, "device_present");
        var pending = task.PendingReportId is { } pid ? await c.Db.VdrTaskStatements.AsNoTracking().SingleAsync(s => s.Id == pid, c.Ct) : null;
        var hasEvidence = x.Kind == VdrPolicy.Verify ? pending?.EvidenceRef != null : !string.IsNullOrWhiteSpace(x.EvidenceRef);
        var (next, refusal) = VdrPolicy.Transition(task.State, x.Kind, c.Actor.Id, task.PendingReporterId, hasEvidence);
        if (refusal != null) return RiskOutcome.Fail(refusal switch { "separation_of_duties" => 403, "invalid_request" => 400, "evidence_required" => 422, _ => 409 }, refusal);
        if (x.Kind == VdrPolicy.ExceptionReview && task.ExceptionReviewed) return RiskOutcome.Fail(409, "invalid_state");
        if (x.Kind == VdrPolicy.ExceptionReview && await c.Db.VdrTaskStatements.AnyAsync(s => s.TaskId == task.Id && s.ToState == VdrPolicy.NotPreserved && s.Kind == VdrPolicy.DeclareNotPreserved && s.ActorId == c.Actor.Id, c.Ct))
            return RiskOutcome.Fail(403, "separation_of_duties");
        var seq = await c.Db.VdrTaskStatements.Where(s => s.TaskId == task.Id).Select(s => (long?)s.Seq).MaxAsync(c.Ct) ?? 0;
        c.Db.VdrTaskStatements.Add(new() { TenantId = c.Actor.TenantId, VesselId = vessel, Id = x.Id, TaskId = task.Id, Seq = seq + 1, Kind = x.Kind, FromState = task.State, ToState = next!,
            OccurredAtSource = source, OccurredAtUtc = utc, Method = x.Method, EvidenceRef = Trim(x.EvidenceRef), Reason = Trim(x.Reason), AlternativeSource = Trim(x.AlternativeSource),
            CorrectsId = x.Kind is VdrPolicy.Verify or VdrPolicy.Return ? pending?.Id : null, ActorId = c.Actor.Id, SavedAt = c.Now });
        task.State = next!; task.Revision += 1;
        if (x.Kind == VdrPolicy.Report) { task.PendingReportId = x.Id; task.PendingReporterId = c.Actor.Id; }
        else if (next != VdrPolicy.Reported) { task.PendingReportId = null; task.PendingReporterId = null; }
        if (x.Kind == VdrPolicy.ExceptionReview) task.ExceptionReviewed = true;
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(x.Id, task.Revision);
    }

    // ---- E03 ---------------------------------------------------------------------------------------------------------------
    private static async Task<RiskOutcome> RegisterPackage(RiskContext<VdrPackageCommand> c)
    {
        var x = c.Command; var vessel = c.Vessel!.Value;
        if (x.Id == Guid.Empty || !VdrPolicy.Sha256(x.Sha256) || x.SourceSha256 != null && !VdrPolicy.Sha256(x.SourceSha256) || x.ByteCount <= 0 || !VdrPolicy.In(x.ContentClass, VdrPolicy.ContentClasses) ||
            !VdrPolicy.Text(x.Format, 1, 64) || !VdrPolicy.Optional(x.SourceVersion, 100) || !VdrPolicy.In(x.ScanResult, VdrPolicy.ScanResults) || !VdrPolicy.Text(x.LocalRef, 1, VdrPolicy.MaxRef) ||
            !VdrPolicy.Text(x.Reason, VdrPolicy.MinReason, VdrPolicy.MaxText)) return RiskOutcome.Fail(400, "invalid_request");
        if (x.ByteCount > VdrPolicy.MaxPackageBytes) return RiskOutcome.Fail(422, "package_too_large");
        DateTimeOffset? from = null, to = null;
        if (x.RangeFrom != null && !VdrPolicy.ParseSourceTime(x.RangeFrom, out from, out _) || x.RangeTo != null && !VdrPolicy.ParseSourceTime(x.RangeTo, out to, out _) || from > to) return RiskOutcome.Fail(400, "invalid_request");
        if (await CaseOf(c.Db, c.Actor, vessel, c.RouteId!.Value, c.Ct) == null) return RiskOutcome.Fail(404, "resource_not_found");
        // The package and the device must be the same vessel's (G05 step 1: conflicting vessel and device stops the import).
        if (!await c.Db.VdrDevices.AnyAsync(d => d.VesselId == vessel && d.Id == x.DeviceId && (d.DeviceStatus == VdrPolicy.Vdr || d.DeviceStatus == VdrPolicy.SVdr), c.Ct)) return RiskOutcome.Fail(422, "device_mismatch");
        var sha = x.Sha256.ToLowerInvariant(); var source = x.SourceSha256?.ToLowerInvariant();
        var existing = await c.Db.VdrSourcePackages.AsNoTracking().SingleOrDefaultAsync(p => p.DeviceId == x.DeviceId && p.Sha256 == sha, c.Ct);
        var packageId = existing?.Id ?? x.Id;
        if (existing == null)
        {
            var (state, basis, error) = VdrPolicy.Receive(sha, source, x.ScanResult, x.Format);
            c.Db.VdrSourcePackages.Add(new() { TenantId = c.Actor.TenantId, VesselId = vessel, Id = x.Id, DeviceId = x.DeviceId, Sha256 = sha, SourceSha256 = source, HashBasis = basis,
                ByteCount = x.ByteCount, ContentClass = x.ContentClass, Format = x.Format.Trim(), SourceVersion = Trim(x.SourceVersion), RangeFrom = x.RangeFrom, RangeTo = x.RangeTo,
                ScanResult = x.ScanResult, State = state, ErrorCode = error, LocalRef = x.LocalRef.Trim(), ReceivedBy = c.Actor.Id, ReceivedAt = c.Now });
        }
        else if (existing.State == VdrPolicy.Quarantined || source != null && source != sha) return RiskOutcome.Fail(409, "package_conflict");
        // The same bytes are one package; another authorised case only adds a link (G06). The answer never says which other case uses it.
        if (!await c.Db.VdrCaseLinks.AnyAsync(l => l.CaseId == c.RouteId && l.Kind == "PACKAGE" && l.TargetId == packageId, c.Ct))
            c.Db.VdrCaseLinks.Add(new() { TenantId = c.Actor.TenantId, VesselId = vessel, Id = Guid.NewGuid(), CaseId = c.RouteId!.Value, Kind = "PACKAGE", TargetId = packageId, Reason = x.Reason.Trim(), LinkedBy = c.Actor.Id, LinkedAt = c.Now });
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(packageId, 1);
    }

    // G05 steps 2-3 after receipt: the malware scan result and the content classification are recorded once by an authorised person;
    // a package still QUEUED/VERIFYING gets its scan outcome, an UNKNOWN content class its class. Nothing else of a package ever changes.
    private static async Task<RiskOutcome> CheckPackage(RiskContext<VdrPackageCheckCommand> c)
    {
        var x = c.Command; var vessel = c.Vessel!.Value;
        if (x.PackageId == Guid.Empty || x.ScanResult == null && x.ContentClass == null || x.ScanResult != null && !VdrPolicy.In(x.ScanResult, VdrPolicy.ScanResults) ||
            x.ContentClass != null && x.ContentClass is not (VdrPolicy.Audio or VdrPolicy.NoAudio)) return RiskOutcome.Fail(400, "invalid_request");
        if (await CaseOf(c.Db, c.Actor, vessel, c.RouteId!.Value, c.Ct) == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (!await c.Db.VdrCaseLinks.AnyAsync(l => l.CaseId == c.RouteId && l.Kind == "PACKAGE" && l.TargetId == x.PackageId, c.Ct)) return RiskOutcome.Fail(404, "resource_not_found");
        var p = await c.Db.VdrSourcePackages.SingleOrDefaultAsync(k => k.VesselId == vessel && k.Id == x.PackageId, c.Ct);
        if (p == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (x.ScanResult != null)
        {
            if (p.State is not (VdrPolicy.Queued or VdrPolicy.Verifying) || x.ScanResult == "NOT_SCANNED") return RiskOutcome.Fail(409, "invalid_state");
            var (state, _, error) = VdrPolicy.Receive(p.Sha256, p.SourceSha256, x.ScanResult, p.Format);
            p.ScanResult = x.ScanResult; p.State = state; p.ErrorCode = error;
        }
        if (x.ContentClass != null)
        {
            if (p.ContentClass != VdrPolicy.UnknownContent || p.State == VdrPolicy.Quarantined) return RiskOutcome.Fail(409, "invalid_state");
            p.ContentClass = x.ContentClass;
        }
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(p.Id, 1);
    }

    private static async Task<RiskOutcome> CreateCopy(RiskContext<VdrCopyCommand> c)
    {
        var x = c.Command; var vessel = c.Vessel!.Value;
        if (x.Id == Guid.Empty || !VdrPolicy.Text(x.MappingRevision, 1, 100) || x.Channels == null || !VdrPolicy.Optional(x.ConsentRef, VdrPolicy.MaxRef)) return RiskOutcome.Fail(400, "invalid_request");
        var package = await c.Db.VdrSourcePackages.AsNoTracking().SingleOrDefaultAsync(p => p.VesselId == vessel && p.Id == c.RouteId, c.Ct);
        if (package == null || !await PackageVisible(c.Db, c.Actor, vessel, package.Id, c.Ct)) return RiskOutcome.Fail(404, "resource_not_found");
        // The mapping must be an approved mapping of the package format (G05 step 4): MappingRevision starts with the format code.
        if (!x.MappingRevision.StartsWith(package.Format + "/", StringComparison.Ordinal)) return RiskOutcome.Fail(422, "profile_mismatch");
        if (VdrPolicy.CopyRefusal(package.State, package.ContentClass, x.ConsentRef, x.Channels) is { } refusal) return RiskOutcome.Fail(refusal == "invalid_request" ? 400 : 422, refusal);
        // Phase 2: a package from an automatic intake is copied by hand only after a person accepted the intake for review (never unreviewed or rejected).
        if (await c.Db.VdrIntakes.AnyAsync(i => i.PackageId == package.Id && i.State != VdrPolicy.IntakeReviewed, c.Ct)) return RiskOutcome.Fail(422, "intake_not_reviewed");
        if (await c.Db.VdrDerivedCopies.AnyAsync(k => k.PackageId == package.Id && k.MappingRevision == x.MappingRevision, c.Ct)) return RiskOutcome.Fail(409, "copy_exists");
        // The device must declare each channel present or at least unverified; an ABSENT channel is never filled in.
        var device = await c.Db.VdrDevices.AsNoTracking().SingleAsync(d => d.Id == package.DeviceId, c.Ct);
        var absent = Channels(device).Where(i => i.Support == VdrPolicy.ChannelAbsent).Select(i => i.Channel).ToHashSet();
        if (x.Channels.Any(absent.Contains)) return RiskOutcome.Fail(422, "channel_absent_on_device", [.. x.Channels.Where(absent.Contains)]);
        c.Db.VdrDerivedCopies.Add(new() { TenantId = c.Actor.TenantId, VesselId = vessel, Id = x.Id, PackageId = package.Id, MappingRevision = x.MappingRevision.Trim(),
            ChannelsJson = JsonSerializer.Serialize(x.Channels.Order(StringComparer.Ordinal).ToArray(), RiskCommands.Json), ConsentRef = x.ConsentRef.Trim(), CreatedBy = c.Actor.Id, CreatedAt = c.Now });
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(x.Id, 1);
    }
    internal static VdrPolicy.ChannelSupportItem[] Channels(VdrDevice d) => JsonSerializer.Deserialize<VdrPolicy.ChannelSupportItem[]>(d.ChannelsJson, RiskCommands.Json) ?? [];
    internal static async Task<bool> PackageVisible(PoseidonDbContext db, TrustedActor a, Guid vessel, Guid package, CancellationToken ct)
    {
        foreach (var caseId in await db.VdrCaseLinks.AsNoTracking().Where(l => l.VesselId == vessel && l.Kind == "PACKAGE" && l.TargetId == package).Select(l => l.CaseId).ToArrayAsync(ct))
            if (await CaseOf(db, a, vessel, caseId, ct) != null) return true;
        return false;
    }

    private static async Task<RiskOutcome> Chunk(RiskContext<VdrChunkCommand> c)
    {
        var x = c.Command; var vessel = c.Vessel!.Value;
        if (x.ChunkNo is < 1 or > VdrPolicy.MaxChunks || x.Samples == null || x.Samples.Length is 0 or > VdrPolicy.MaxSamplesPerChunk) return RiskOutcome.Fail(400, "invalid_request");
        var copy = await c.Db.VdrDerivedCopies.SingleOrDefaultAsync(k => k.VesselId == vessel && k.Id == c.RouteId, c.Ct);
        if (copy == null || !await PackageVisible(c.Db, c.Actor, vessel, copy.PackageId, c.Ct)) return RiskOutcome.Fail(404, "resource_not_found");
        var hash = Hash(x.Samples);
        // A resent chunk is the same chunk: only missing chunks are asked for again (G13 "Aktarım kesildi").
        if (await c.Db.VdrCopyChunks.AsNoTracking().SingleOrDefaultAsync(k => k.CopyId == copy.Id && k.ChunkNo == x.ChunkNo, c.Ct) is { } known)
            return known.Hash == hash ? RiskOutcome.Ok(copy.Id, copy.ChunkCount) : RiskOutcome.Fail(409, "chunk_conflict");
        if (copy.State != "OPEN") return RiskOutcome.Fail(409, "copy_sealed");
        var allowed = JsonSerializer.Deserialize<string[]>(copy.ChannelsJson, RiskCommands.Json) ?? [];
        var rows = new List<VdrTimelineSample>(); var unmapped = 0;
        foreach (var s in x.Samples)
        {
            if (s == null || s.Seq <= 0 || !VdrPolicy.In(s.Quality, VdrPolicy.Qualities) || !VdrPolicy.Optional(s.Text, 200) || !VdrPolicy.Optional(s.Unit, 16)) return RiskOutcome.Fail(400, "invalid_request");
            // An unknown or not-allowed channel is counted and not converted (T15); it never becomes another channel.
            if (!allowed.Contains(s.Channel, StringComparer.Ordinal)) { unmapped++; continue; }
            if (!VdrPolicy.ParseSourceTime(s.SourceTime, out var utc, out var offset)) return RiskOutcome.Fail(400, "invalid_request");
            var quality = VdrPolicy.SampleQuality(s.Channel, s.Value, s.Text, s.Quality);
            var empty = quality is VdrPolicy.Missing or VdrPolicy.Undefined;
            rows.Add(new() { TenantId = c.Actor.TenantId, VesselId = vessel, CopyId = copy.Id, Channel = s.Channel, Seq = s.Seq, SourceTime = s.SourceTime, OffsetMinutes = offset, Utc = utc,
                ValueNumber = empty ? null : s.Value, ValueText = empty ? null : Trim(s.Text), Unit = Trim(s.Unit), Quality = quality });
        }
        if (rows.Select(r => (r.Channel, r.Seq)).Distinct().Count() != rows.Count) return RiskOutcome.Fail(400, "invalid_request");
        // A (channel, seq) already sent in another chunk is a key conflict (23505 -> 409) of the shared transport.
        c.Db.VdrTimelineSamples.AddRange(rows);
        c.Db.VdrCopyChunks.Add(new() { TenantId = c.Actor.TenantId, VesselId = vessel, CopyId = copy.Id, ChunkNo = x.ChunkNo, Hash = hash, Count = rows.Count, Unmapped = unmapped, ReceivedAt = c.Now });
        copy.ChunkCount += 1; copy.SampleCount += rows.Count; copy.UnmappedCount += unmapped;
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(copy.Id, copy.ChunkCount);
    }

    private static async Task<RiskOutcome> Seal(RiskContext<VdrSealCommand> c)
    {
        var x = c.Command; var vessel = c.Vessel!.Value;
        var copy = await c.Db.VdrDerivedCopies.SingleOrDefaultAsync(k => k.VesselId == vessel && k.Id == c.RouteId, c.Ct);
        if (copy == null || !await PackageVisible(c.Db, c.Actor, vessel, copy.PackageId, c.Ct)) return RiskOutcome.Fail(404, "resource_not_found");
        if (copy.Version != x.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (copy.State != "OPEN") return RiskOutcome.Fail(409, "copy_sealed");
        // Never shown complete before every chunk is in (G13): the declared count must equal 1..n without a hole.
        var chunks = await c.Db.VdrCopyChunks.AsNoTracking().Where(k => k.CopyId == copy.Id).OrderBy(k => k.ChunkNo).ToArrayAsync(c.Ct);
        var missing = Enumerable.Range(1, Math.Max(x.ChunkCount, 0)).Except(chunks.Select(k => k.ChunkNo)).ToArray();
        if (x.ChunkCount < 1 || missing.Length > 0 || chunks.Length != x.ChunkCount) return RiskOutcome.Fail(422, "chunks_missing", [.. missing.Select(n => n.ToString(CultureInfo.InvariantCulture))]);
        copy.State = "SEALED"; copy.SealedAt = c.Now; copy.ContentHash = Hash(new { copy.PackageId, copy.MappingRevision, chunks = chunks.Select(k => k.Hash).ToArray() });
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(copy.Id, copy.ChunkCount);
    }

    // ---- E04 ---------------------------------------------------------------------------------------------------------------
    private static async Task<RiskOutcome> LinkTug(RiskContext<VdrLinkCommand> c)
    {
        var x = c.Command; var vessel = c.Vessel!.Value;
        if (x.Id == Guid.Empty || x.TugJobId == Guid.Empty || !VdrPolicy.Text(x.Reason, VdrPolicy.MinReason, VdrPolicy.MaxText)) return RiskOutcome.Fail(400, "invalid_request");
        if (await CaseOf(c.Db, c.Actor, vessel, c.RouteId!.Value, c.Ct) == null) return RiskOutcome.Fail(404, "resource_not_found");
        // The job must be readable by the actor in its own (tug) vessel scope; an outside company's id grants nothing (G19 CaseSourceLink).
        var scope = c.Actor.Scope(c.Db.Vessels.AsNoTracking()).Select(v => v.Id);
        if (!c.Actor.CanReadTug || !await c.Db.TugJobs.AsNoTracking().AnyAsync(j => j.Id == x.TugJobId && scope.Contains(j.VesselId), c.Ct)) return RiskOutcome.Fail(404, "resource_not_found");
        if (await c.Db.VdrCaseLinks.AnyAsync(l => l.CaseId == c.RouteId && l.Kind == "TUG_JOB" && l.TargetId == x.TugJobId, c.Ct)) return RiskOutcome.Fail(409, "link_exists");
        c.Db.VdrCaseLinks.Add(new() { TenantId = c.Actor.TenantId, VesselId = vessel, Id = x.Id, CaseId = c.RouteId!.Value, Kind = "TUG_JOB", TargetId = x.TugJobId, Reason = x.Reason.Trim(), LinkedBy = c.Actor.Id, LinkedAt = c.Now });
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(x.Id, 1);
    }

    private static async Task<RiskOutcome> Entry(RiskContext<VdrEntryCommand> c)
    {
        var x = c.Command; var vessel = c.Vessel!.Value;
        if (x.Id == Guid.Empty || !VdrPolicy.Text(x.Observation, 1, 1000) || !VdrPolicy.Optional(x.Unit, 16) || !VdrPolicy.Optional(x.EvidenceRef, VdrPolicy.MaxRef)) return RiskOutcome.Fail(400, "invalid_request");
        if (VdrPolicy.EntryRefusal(x.Source, x.SourceTime, x.TimeQuality, x.TugJobId) is { } refusal) return RiskOutcome.Fail(refusal == "invalid_request" ? 400 : 422, refusal);
        // A master statement is written by the reporting side; the other sources by the investigator.
        if (!(x.Source is VdrPolicy.MasterStatement or VdrPolicy.WitnessStatement ? Writer(c.Actor, VdrPolicy.TaskReport) || Writer(c.Actor, VdrPolicy.FindingDraft) : Writer(c.Actor, VdrPolicy.FindingDraft)))
            return RiskOutcome.Fail(403, "permission_denied");
        DateTimeOffset? utc = null; int? offset = null;
        if (x.SourceTime != null && !VdrPolicy.ParseSourceTime(x.SourceTime, out utc, out offset)) return RiskOutcome.Fail(400, "invalid_request");
        if (await CaseOf(c.Db, c.Actor, vessel, c.RouteId!.Value, c.Ct) == null) return RiskOutcome.Fail(404, "resource_not_found");
        // A tug record joins the case only through an explicit job link, never by time alone (T14).
        if (x.TugJobId is { } job && !await c.Db.VdrCaseLinks.AnyAsync(l => l.CaseId == c.RouteId && l.Kind == "TUG_JOB" && l.TargetId == job, c.Ct)) return RiskOutcome.Fail(422, "tug_job_not_linked");
        c.Db.VdrTimelineEntries.Add(new() { TenantId = c.Actor.TenantId, VesselId = vessel, Id = x.Id, CaseId = c.RouteId!.Value, Source = x.Source, TugJobId = x.TugJobId, SourceTime = x.SourceTime,
            OffsetMinutes = offset, Utc = utc, TimeQuality = x.TimeQuality, Observation = x.Observation.Trim(), ValueNumber = x.Value, Unit = Trim(x.Unit), EvidenceRef = Trim(x.EvidenceRef), ActorId = c.Actor.Id, SavedAt = c.Now });
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(x.Id, 1);
    }

    // ---- E05 ---------------------------------------------------------------------------------------------------------------
    private static async Task<RiskOutcome> SaveReview(RiskContext<VdrReviewCommand> c)
    {
        var x = c.Command; var vessel = c.Vessel!.Value;
        if (x.Id == Guid.Empty || x.CopyIds == null || x.CopyIds.Length > 50 || x.CopyIds.Distinct().Count() != x.CopyIds.Length || x.TimeRules == null || x.TimeRules.Length > 50 ||
            x.TimeRules.Any(r => r == null || r.CopyId == Guid.Empty || Math.Abs(r.CorrectionSeconds) > 86400 || !VdrPolicy.Text(r.Basis, VdrPolicy.MinReason, 1000)) ||
            x.TimeRules.Select(r => r.CopyId).Distinct().Count() != x.TimeRules.Length || x.Gaps == null || x.Gaps.Length > 50 || x.Gaps.Any(g => !VdrPolicy.Text(g, 1, 1000)) ||
            !VdrPolicy.Text(x.Observations, 1, 20000) || !VdrPolicy.Optional(x.Limitations, VdrPolicy.MaxText)) return RiskOutcome.Fail(400, "invalid_request");
        if (await CaseOf(c.Db, c.Actor, vessel, c.RouteId!.Value, c.Ct) == null) return RiskOutcome.Fail(404, "resource_not_found");
        // Only sealed copies of packages linked to this case can be cited; a correction names a cited copy.
        var linked = c.Db.VdrCaseLinks.Where(l => l.CaseId == c.RouteId && l.Kind == "PACKAGE").Select(l => l.TargetId);
        var sealedIds = await c.Db.VdrDerivedCopies.AsNoTracking().Where(k => k.VesselId == vessel && linked.Contains(k.PackageId) && k.State == "SEALED").Select(k => k.Id).ToArrayAsync(c.Ct);
        // Phase 2: an automatic intake is citable only after a person accepted it for review (never while unreviewed, never when rejected).
        var intakeStates = await IntakeStates(c.Db, sealedIds, c.Ct);
        sealedIds = [.. sealedIds.Where(id => !intakeStates.TryGetValue(id, out var state) || state == VdrPolicy.IntakeReviewed)];
        if (x.CopyIds.Any(id => !sealedIds.Contains(id)) || x.TimeRules.Any(r => !x.CopyIds.Contains(r.CopyId))) return RiskOutcome.Fail(422, "source_not_citable");
        var row = await c.Db.VdrReviews.SingleOrDefaultAsync(r => r.Id == x.Id, c.Ct);
        if (row == null)
        {
            if (x.ExpectedVersion != null) return RiskOutcome.Fail(409, "version_conflict");
            var last = await c.Db.VdrReviews.AsNoTracking().Where(r => r.CaseId == c.RouteId).OrderByDescending(r => r.Revision).FirstOrDefaultAsync(c.Ct);
            // One working version at a time: a new version starts only after the last one was decided (the decision stays with its version).
            if (last != null && last.State is VdrPolicy.ReviewDraft or VdrPolicy.ReviewSubmitted) return RiskOutcome.Fail(409, "review_open");
            row = new() { TenantId = c.Actor.TenantId, VesselId = vessel, Id = x.Id, CaseId = c.RouteId!.Value, Revision = (last?.Revision ?? 0) + 1, PreviousId = last?.Id, AuthorId = c.Actor.Id, CreatedAt = c.Now };
            c.Db.VdrReviews.Add(row);
        }
        else
        {
            if (row.CaseId != c.RouteId || row.VesselId != vessel || row.Version != x.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
            if (row.State != VdrPolicy.ReviewDraft) return RiskOutcome.Fail(409, "invalid_state");
            if (row.AuthorId != c.Actor.Id) return RiskOutcome.Fail(403, "permission_denied");
        }
        row.SourcesJson = JsonSerializer.Serialize(x.CopyIds.Order().ToArray(), RiskCommands.Json);
        row.TimeRuleJson = JsonSerializer.Serialize(x.TimeRules.OrderBy(r => r.CopyId).ToArray(), RiskCommands.Json);
        row.GapsJson = JsonSerializer.Serialize(x.Gaps, RiskCommands.Json); row.Observations = x.Observations.Trim(); row.Limitations = Trim(x.Limitations);
        var hashes = await c.Db.VdrDerivedCopies.AsNoTracking().Where(k => x.CopyIds.Contains(k.Id)).OrderBy(k => k.Id).Select(k => k.ContentHash).ToArrayAsync(c.Ct);
        row.Hash = Hash(new { row.CaseId, row.Revision, row.SourcesJson, hashes, row.TimeRuleJson, row.GapsJson, row.Observations, row.Limitations });
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }

    private static async Task<RiskOutcome> DecideReview(RiskContext<VdrReviewDecisionCommand> c)
    {
        var x = c.Command; var vessel = c.Vessel!.Value;
        var row = await c.Db.VdrReviews.SingleOrDefaultAsync(r => r.VesselId == vessel && r.Id == c.RouteId, c.Ct);
        if (row == null || await CaseOf(c.Db, c.Actor, vessel, row.CaseId, c.Ct) == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (row.Version != x.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        // Submitting is the researcher's; verifying or returning needs the verifier right and the event review approval right (G17).
        if (x.Decision == "SUBMIT" ? !Writer(c.Actor, VdrPolicy.FindingDraft) : !(Writer(c.Actor, VdrPolicy.TaskVerify) && SafetyEventAccess.Reviewer(c.Actor))) return RiskOutcome.Fail(403, "permission_denied");
        if (VdrPolicy.ReviewDecisionRefusal(row.State, x.Decision, c.Actor.Id, row.AuthorId, x.Reason) is { } refusal)
            return RiskOutcome.Fail(refusal switch { "separation_of_duties" => 403, "invalid_request" => 400, _ => 409 }, refusal);
        if (x.Decision == "SUBMIT") { row.State = VdrPolicy.ReviewSubmitted; row.SubmittedAt = c.Now; }
        else { row.State = x.Decision == "VERIFY" ? VdrPolicy.ReviewVerified : VdrPolicy.ReviewReturned; row.ReviewerId = c.Actor.Id; row.DecidedAt = c.Now; row.DecisionReason = x.Reason!.Trim(); }
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }
}
