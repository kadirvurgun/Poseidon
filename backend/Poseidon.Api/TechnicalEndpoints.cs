using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EquipmentCommand(Guid Id, uint? BaseVersion, Guid? ParentId, string? Code, string? Name,
    string Level, string? SystemFamily, string? EquipmentType, string? Criticality, string? Maker,
    string? Model, string? SerialNumber, string? Location, DateOnly? CommissionDate, Guid? ResponsibleRoleId, string? Notes,
    // Null leaves the stored facts as they are (imports and older clients); an empty object clears them.
    AssetDetails? Details = null,
    // MD-03: the tenant catalog equipment type (Tanımlamalar › Ekipman tipleri). A new choice must be an Active type of the tenant; the
    // type the record already carries is kept even when deactivated. Null (imports, older clients) keeps the current link only while the
    // EquipmentType text still names that type; otherwise the record is unlinked (review required), never silently re-typed.
    Guid? EquipmentTypeId = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MaintenanceCommand(Guid Id, uint? BaseVersion, Guid AssetId, Guid? JobId,
    Guid? OwnerRoleId, MaintenanceInputs Inputs, DateTimeOffset ReferenceAt);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MaintenanceJobCommand(Guid Id, string Code, string Title);
public sealed record TechnicalSaved(Guid Id, long Revision, uint Version, bool Replayed);
// Roles: the names of the role references, so that a responsible role is never shown as an id.
public sealed record OwnerRoleName(Guid Id, string Code);
public sealed record EquipmentSnapshot(Asset[] Items, bool Complete, bool CanWrite, bool CanReadHistory, OwnerRoleName[]? Roles = null);
public sealed record EquipmentHistoryRow(long Revision, DateTimeOffset SavedAt, Asset Asset);
public sealed record MaintenanceRow(Guid Id, Guid AssetId, Guid? JobId, Guid? OwnerRoleId, uint Version, long Revision,
    string Status, string Provenance, MaintenanceInputs Inputs, MaintenanceDue Due, DateTimeOffset ReferenceAt, DateTimeOffset SavedAt, long AssetRevision, string ObservationState = "NotRequested", DateTimeOffset? ObservationAssessedAt = null,
    MaintenancePostponementSummary? Postponement = null, string AssetCriticality = "UNKNOWN", MaintenanceConfirmationDue? Confirmation = null);
// An edit took a due state away. Due says the earlier state until a second person confirms; Proposed is what the plan says now.
public sealed record MaintenanceConfirmationDue(long FromRevision, long DueRevision, bool Critical, MaintenanceDue Proposed, bool CanConfirm);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MaintenancePlanConfirmCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Reason);
public sealed record MaintenancePage(MaintenanceRow[] Items, bool CanWrite, bool CanReadHistory);
public sealed record MaintenanceJobRow(Guid Id, string Code, string Title, string Provenance);
public sealed record TechnicalReferences(MaintenanceJobRow[] Jobs, Guid[] Owners, string Policy);
public sealed record MaintenanceHistoryRow(long Revision, Guid AssetId, long AssetRevision, Guid? JobId, Guid? OwnerRoleId,
    DateTimeOffset ReferenceAt, DateTimeOffset SavedAt, string Provenance, MaintenanceInputs Inputs, MaintenanceDue Due);

public static class TechnicalEndpoints
{
    public static void MapTechnical(this IEndpointRouteBuilder app)
    {
        // Current screen contract and older normalized-resource names share handlers/storage.
        // Root aliases take explicit ?vessel=UUID; tenant/actor always come from the server.
        app.MapGet("/api/v1/equipment-hierarchy", Equipment).RequireAuthorization("DirectoryRead").WithName("EquipmentCanonicalRead").Produces<EquipmentSnapshot>();
        app.MapPost("/api/v1/equipment-hierarchy", SaveEquipment).RequireAuthorization("DirectoryRead").WithName("EquipmentCanonicalSave").Produces<TechnicalSaved>();
        app.MapGet("/api/v1/assets", Equipment).RequireAuthorization("DirectoryRead").WithName("EquipmentAssetsRead").Produces<EquipmentSnapshot>();
        app.MapPost("/api/v1/assets", SaveEquipment).RequireAuthorization("DirectoryRead").WithName("EquipmentAssetsSave").Produces<TechnicalSaved>();
        app.MapGet("/api/v1/maintenance-plan", Plans).RequireAuthorization("DirectoryRead").WithName("MaintenanceCanonicalRead").Produces<MaintenancePage>();
        app.MapPost("/api/v1/maintenance-plan", SavePlan).RequireAuthorization("DirectoryRead").WithName("MaintenanceCanonicalSave").Produces<TechnicalSaved>();
        app.MapGet("/api/v1/maintenance-plans", Plans).RequireAuthorization("DirectoryRead").WithName("MaintenanceAliasRead").Produces<MaintenancePage>();
        app.MapPost("/api/v1/maintenance-plans", SavePlan).RequireAuthorization("DirectoryRead").WithName("MaintenanceAliasSave").Produces<TechnicalSaved>();
        var assets = app.MapGroup("/api/v1/equipment-hierarchy/{vessel:guid}").RequireAuthorization("DirectoryRead");
        assets.MapGet("", Equipment).WithName("EquipmentRead").Produces<EquipmentSnapshot>();
        assets.MapPost("", SaveEquipment).WithName("EquipmentSave").Produces<TechnicalSaved>();
        assets.MapGet("/{id:guid}/history", EquipmentHistory).WithName("EquipmentHistory").Produces<EquipmentHistoryRow[]>();
        assets.MapGet("/owners", EquipmentOwners).WithName("EquipmentOwners");
        var plans = app.MapGroup("/api/v1/maintenance-plan/{vessel:guid}").RequireAuthorization("DirectoryRead");
        plans.MapGet("", Plans).WithName("MaintenanceRead").Produces<MaintenancePage>();
        plans.MapPost("", SavePlan).WithName("MaintenanceSave").Produces<TechnicalSaved>();
        plans.MapGet("/references", References).WithName("MaintenanceReferences").Produces<TechnicalReferences>();
        // The same right that decides about a postponement: both let due maintenance wait on the word of a second person.
        plans.MapPost("/{id:guid}/confirm", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => PmsCommands.Run<MaintenancePlanConfirmCommand>(h, db, vessel, "MaintenancePlanConfirm", "MaintenancePostponementCommand", id, null,
            (a, v) => MaintenancePostponementEndpoints.CanDecide(a, v), _ => id, Confirm, async (db, a, v, plan, h, _) => (await MaintenanceCurrentReader.Read(v, h, db, a, h.UtcNow(), plan))?.Select(x => Shown(x, a, h)).SingleOrDefault(), humanOnly: true))
            .WithName("MaintenancePlanConfirm").Accepts<MaintenancePlanConfirmCommand>("application/json").Produces<MaintenanceRow>().Produces<PmsFailure>(422);
        plans.MapPost("/jobs", AddJob).WithName("MaintenanceJobSave");
        plans.MapGet("/{id:guid}/history", PlanHistory).WithName("MaintenanceHistory").Produces<MaintenanceHistoryRow[]>();
        // DEV-109 postponement request/decision routes are owned by MaintenancePostponementEndpoints.
        // MD-04: the equipment lifecycle command (Draft → Active ⇄ Inactive) is owned by EquipmentLifecycleEndpoints.
        app.MapEquipmentLifecycle();
    }
    private static TrustedActor Actor(HttpContext h) => h.RequestServices.GetRequiredService<ActorResolver>().Resolve(h.User)!;
    // Shared with the SET-01 setup checklist so its equipment step uses exactly this read gate.
    internal static bool Read(TrustedActor a, string module) => a.CanRead && a.Permissions.Contains(module + ".read") && (module != "maintenance" || a.Permissions.Contains("equipment.read"));
    internal static bool Write(TrustedActor a, Guid vessel, string module) => Read(a, module) && a.HasWriteAttribution &&
        a.Permissions.Contains(module + ".write") && (a.TenantWideManage || a.VesselGrants.Any(g => g.VesselId == vessel && g.CanEdit));
    private static Task<bool> Scope(PoseidonDbContext db, TrustedActor a, Guid vessel, CancellationToken ct) =>
        a.Scope(db.Vessels).AnyAsync(x => x.Id == vessel, ct);
    private static string Action(HttpContext h) => h.Request.Path.Value?.Contains("/imports/", StringComparison.Ordinal) == true || h.Request.Path.StartsWithSegments("/api/v1/equipment-hierarchy") || h.Request.Path.StartsWithSegments("/api/v1/assets")
        ? h.Request.Method == "GET" ? "EquipmentRead" : "EquipmentSave"
        : h.Request.Method == "GET" ? "MaintenanceRead" : "MaintenanceSave";
    private static async Task<IResult> Fail(HttpContext h, int status, string code, string? field = null) {
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, Action(h), code);
        h.Items["TechnicalActionObserved"] = true;
        return Results.Json(field == null ? (object)new { code, correlationId = h.TraceIdentifier } : new { code, correlationId = h.TraceIdentifier, errors = new Dictionary<string, string[]> { [field] = [code] } }, statusCode: status);
    }
    private static Task Observe(HttpContext h, Guid vessel, string result = "Success") =>
        h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, Action(h), result, resourceId: vessel);
    private static async Task<IResult?> Gate(HttpContext h, PoseidonDbContext db, Guid vessel, string module, bool write = false) {
        var a = Actor(h);
        if (!Read(a, module) || write && !Write(a, vessel, module)) return await Fail(h, 403, "permission_denied");
        if (!await Scope(db, a, vessel, h.RequestAborted)) return await Fail(h, 404, "resource_not_found");
        if (write) {
            try { await h.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(h); }
            catch (AntiforgeryValidationException) { return await Fail(h, 400, "csrf_invalid"); }
        }
        return null;
    }
    private static async Task<IResult> Equipment(Guid vessel, HttpContext h, PoseidonDbContext db) {
        var failure = await Gate(h, db, vessel, "equipment"); if (failure != null) return failure;
        // Complete snapshot in one statement. Never return a paged forest that silently loses ancestors.
        var rows = await db.Assets.AsNoTracking().Where(x => x.VesselId == vessel).OrderBy(x => x.Code).ThenBy(x => x.Id).ToArrayAsync(h.RequestAborted);
        await Observe(h, vessel);
        return Results.Ok(new EquipmentSnapshot(rows, true, Write(Actor(h), vessel, "equipment"), Actor(h).Permissions.Contains("equipment.history.read"),
            [.. MembershipRoleBundles.All.Select(b => new OwnerRoleName(b.RoleId, b.Code))]));
    }
    private static async Task<IResult> EquipmentHistory(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) {
        var failure = await Gate(h, db, vessel, "equipment"); if (failure != null) return failure;
        if (!Actor(h).Permissions.Contains("equipment.history.read")) return await Fail(h, 403, "permission_denied");
        if (!await db.Assets.AnyAsync(x => x.Id == id && x.VesselId == vessel, h.RequestAborted)) return await Fail(h, 404, "resource_not_found");
        var rows = await db.AssetRevisions.AsNoTracking().Where(x => x.AssetId == id && x.VesselId == vessel).OrderByDescending(x => x.Revision).Take(100).ToArrayAsync(h.RequestAborted);
        await Observe(h, vessel); return Results.Ok(rows.Select(x => new EquipmentHistoryRow(x.Revision, x.SavedAt, JsonSerializer.Deserialize<Asset>(x.ContentJson)!)).ToArray());
    }
    // Eligible role references are computed from server provisioning for this tenant/vessel each time,
    // including replay; no names, subject IDs or credential data leave the server.
    internal static Guid[] EligibleOwners(HttpContext h, Guid vessel) {
        var a = Actor(h);
        return a == null ? [] : EligibleOwners(h.RequestServices.GetRequiredService<FederationSettings>(), a.TenantId, vessel);
    }
    internal static Guid[] EligibleOwners(FederationSettings settings, Guid tenant, Guid vessel) => settings.People(tenant)
            .Where(m => m.ActorId != Guid.Empty && m.Permissions != null && m.Permissions.Contains("maintenance.owner.eligible") &&
                m.Permissions.Contains("directory.read") && (m.TenantWideManage || m.TenantWideRead || (m.VesselGrants ?? []).Any(g => g.VesselId == vessel)))
            .Where(m => ActorResolver.TrustedRoleContext(m.RoleReferences) != null)
            .SelectMany(m => m.RoleReferences!).Select(Guid.Parse).Distinct().Order().ToArray();
    private static async Task EnsureOwner(PoseidonDbContext db, Guid vessel, Guid? role, CancellationToken ct) {
        if (role == null || await db.TechnicalOwners.AnyAsync(x => x.VesselId == vessel && x.Id == role, ct)) return;
        db.TechnicalOwners.Add(new() { TenantId = db.TenantId, VesselId = vessel, Id = role.Value });
    }
    private static async Task<IResult> EquipmentOwners(Guid vessel, HttpContext h, PoseidonDbContext db) {
        var failure = await Gate(h, db, vessel, "equipment"); if (failure != null) return failure;
        await Observe(h, vessel); return Results.Ok(EligibleOwners(h, vessel));
    }
    private static bool Key(HttpContext h, out string key) {
        key = h.Request.Headers["Idempotency-Key"].ToString(); return Guid.TryParseExact(key, "D", out _);
    }
    private static string Fingerprint(Guid vessel, object command) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { vessel, command })));
    private static async Task<IResult?> Replay(PoseidonDbContext db, HttpContext h, Guid vessel, string key, string fingerprint, string action, Guid id) {
        var a = Actor(h);
        var r = await db.CommandReceipts.AsNoTracking().SingleOrDefaultAsync(x => x.ActorId == a.Id && x.Key == key, h.RequestAborted);
        if (r == null) return null;
        if (r.Action != action || r.Fingerprint != fingerprint || r.ResourceId != id) return await Fail(h, 409, "idempotency_key_reused");
        var exists = action == "EquipmentSave" ? await db.Assets.AnyAsync(x => x.Id == id && x.VesselId == vessel, h.RequestAborted)
            : await db.MaintenancePlans.AnyAsync(x => x.Id == id && x.VesselId == vessel, h.RequestAborted);
        if (!exists) return await Fail(h, 404, "resource_not_found");
        await Observe(h, vessel); return Results.Ok(new TechnicalSaved(id, r.RegisterRevision ?? 0, r.RegisterVersion ?? 0, true));
    }
    private static async Task Receipt(PoseidonDbContext db, HttpContext h, string key, string fingerprint, string action, Guid id, long revision, uint version) {
        db.CommandReceipts.Add(new() { TenantId = db.TenantId, ActorId = Actor(h).Id, Key = key, Fingerprint = fingerprint,
            Action = action, ResourceId = id, RegisterRevision = revision, RegisterVersion = version, CommittedAt = h.UtcNow() });
        await db.SaveChangesAsync(h.RequestAborted);
    }
    private static bool Texts(params string?[] values) => values.All(x => x == null || x.Length <= 2000 && !x.Any(char.IsControl));
    internal static bool ValidEquipmentInput(EquipmentCommand command) => command.Id != Guid.Empty && command.ParentId != Guid.Empty &&
        command.Level is "System" or "Equipment" or "Component" && EquipmentCriticality.ValidInput(command.Criticality) && Texts(command.Code, command.Name, command.SystemFamily, command.EquipmentType,
            command.Criticality, command.Maker, command.Model, command.SerialNumber, command.Location, command.Notes) && AssetDetails.Valid(command.Details);
    private static Task<IResult> SaveEquipment(Guid vessel, EquipmentCommand command, HttpContext h, PoseidonDbContext db) => ApplyImport(vessel, command, h, db, false);
    internal static async Task<IResult> ApplyImport(Guid vessel, EquipmentCommand command, HttpContext h, PoseidonDbContext db, bool imported) {
        var failure = await Gate(h, db, vessel, "equipment", true); if (failure != null) return failure;
        if (!ValidEquipmentInput(command)) return await Fail(h, 400, "validation_failed");
        if (command.ResponsibleRoleId != null && !EligibleOwners(h, vessel).Contains(command.ResponsibleRoleId.Value)) return await Fail(h, 403, "permission_denied");
        if (!Key(h, out var key)) return await Fail(h, 400, "invalid_idempotency_key");
        var fingerprint = Fingerprint(vessel, command); var ct = h.RequestAborted;
        await Observe(h, vessel, "Attempted");
        // SSI reads the entire authorized vessel predicate before any edge is changed. Concurrent
        // disjoint A->B / B->A changes cannot both commit; client retries must reload after 409.
        await using var tx = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct) : null;
        try {
            var replay = await Replay(db, h, vessel, key, fingerprint, "EquipmentSave", command.Id); if (replay != null) return replay;
            var rows = await db.Assets.Where(x => x.VesselId == vessel).ToListAsync(ct);
            var asset = rows.SingleOrDefault(x => x.Id == command.Id);
            if (asset == null && command.BaseVersion != null || asset != null && asset.Version != command.BaseVersion) return await Fail(h, 409, "version_conflict");
            if (asset == null) { asset = new() { TenantId = db.TenantId, VesselId = vessel, Id = command.Id }; rows.Add(asset); db.Assets.Add(asset); }
            var nodes = rows.Select(x => new EquipmentHierarchyNode(x.TenantId, x.VesselId, x.Id, x.ParentId)).ToArray();
            var hierarchy = EquipmentHierarchyPolicy.ValidateReparent(db.TenantId, vessel, nodes, command.Id, command.ParentId);
            if (hierarchy != EquipmentHierarchyValidation.Valid)
                return await Fail(h, 400, hierarchy == EquipmentHierarchyValidation.Cycle ? "hierarchy_cycle" : "validation_failed");
            var details = command.Details ?? asset.Details; var links = (details ?? new()).References();
            if (await DailyOperationsEndpoints.References(h).RefusedLink(new(db, Actor(h), vessel, "Asset", h.UtcNow(), links), links, (asset.Details ?? new()).References(), ct) is { } refused) return await Fail(h, 400, "linked_resource_unavailable", refused);
            await EnsureOwner(db, vessel, command.ResponsibleRoleId, ct);
            // MD-03: the catalog type. Read inside the SERIALIZABLE transaction, so a concurrent deactivation or delete of the type conflicts.
            // A text that names another type is refused rather than overwritten; a blank text becomes the type's name. QA M1: re-sending the
            // current link with the record's stored (pre-rename) text is accepted and refreshed to the current name (EquipmentTypePolicy.ResolveLink).
            var link = await EquipmentTypeEndpoints.ResolveLink(db, command.EquipmentTypeId, command.EquipmentType, asset.EquipmentTypeId, asset.EquipmentType, ct);
            if (link.Rejection == EquipmentTypePolicy.InactiveSelection) return await Fail(h, 409, "equipment_type_inactive", "equipmentTypeId");
            if (link.Rejection == EquipmentTypePolicy.UnknownReference) return await Fail(h, 400, "linked_resource_unavailable", "equipmentTypeId");
            if (link.Rejection != null) return await Fail(h, 400, "validation_failed", "equipmentType");
            var (typeText, typeId) = (link.Text, link.Id);
            // MD-04: the save never changes the lifecycle state; activated equipment keeps its identity fields (code, name).
            if (asset.Status != EquipmentLifecyclePolicy.Draft && EquipmentLifecyclePolicy.MissingIdentity(command.Code, command.Name) is [var missing, ..])
                return await Fail(h, 422, "required_fields_missing", missing);
            if (command.BaseVersion != null) asset.Revision = checked(asset.Revision + 1);
            asset.ParentId = command.ParentId; asset.Code = command.Code; asset.Name = command.Name; asset.Level = command.Level;
            asset.SystemFamily = command.SystemFamily; asset.EquipmentType = typeText; asset.EquipmentTypeId = typeId; asset.Criticality = command.Criticality;
            asset.Maker = command.Maker; asset.Model = command.Model; asset.SerialNumber = command.SerialNumber; asset.Location = command.Location;
            asset.CommissionDate = command.CommissionDate; asset.ResponsibleRoleId = command.ResponsibleRoleId; asset.Notes = command.Notes; asset.Details = details;
            asset.Provenance = imported ? "ImportedDeclaredUnverified" : asset.Provenance;
            db.AssetRevisions.Add(asset.Snapshot(h.UtcNow())); await db.SaveChangesAsync(ct);
            await Receipt(db, h, key, fingerprint, "EquipmentSave", asset.Id, asset.Revision, asset.Version);
            if (tx != null) await tx.CommitAsync(ct); return Results.Ok(new TechnicalSaved(asset.Id, asset.Revision, asset.Version, false));
        } catch (Exception e) when (e is DbUpdateException || PostgresFailure.IsSerialization(e)) {
            if (tx != null) await tx.RollbackAsync(ct); return await Fail(h, 409, "version_conflict");
        }
    }
    private static MaintenanceRow Shown(MaintenanceCurrentProjection x, TrustedActor a, HttpContext h) => x.Held is not { } held ? x.Row : x.Row with { Confirmation = x.Row.Confirmation! with {
        CanConfirm = MaintenancePostponementEndpoints.CanDecide(h, a, h.Request.RouteValues.TryGetValue("vessel", out var v) && Guid.TryParse(v?.ToString(), out var routed) ? routed : Guid.TryParse(h.Request.Query["vessel"], out var asked) ? asked : Guid.Empty)
            && MaintenanceDueRemovalPolicy.Confirm(held.Step, new string('x', MaintenanceDueRemovalPolicy.MinReason), a.Id, held.Editors) == null } };
    private static async Task<PmsOutcome> Confirm(PmsContext<MaintenancePlanConfirmCommand> c) {
        var current = (await MaintenanceCurrentReader.Read(c.Vessel, c.Http, c.Db, c.Actor, c.Now, c.RouteId))?.SingleOrDefault();
        if (current == null) return PmsOutcome.Fail(404, "resource_not_found");
        if (current.Row.Version != c.Command.ExpectedVersion) return PmsOutcome.Fail(409, "version_conflict");
        if (MaintenanceDueRemovalPolicy.Confirm(current.Held?.Step, c.Command.Reason, c.Actor.Id, current.Held?.Editors ?? []) is { } failure)
            return PmsOutcome.Fail(failure switch { "separation_of_duties" => 403, "invalid_state" => 409, _ => 422 }, failure);
        c.Db.MaintenancePlanConfirmations.Add(new() { TenantId = c.Actor.TenantId, VesselId = c.Vessel, PlanId = current.Row.Id, Revision = current.Row.Revision, FromRevision = current.Held!.FromRevision, ActorId = c.Actor.Id, Reason = c.Command.Reason.Trim(), RecordedAt = c.Now });
        await c.Db.SaveChangesAsync(c.Ct); return PmsOutcome.Ok(current.Row.Id, current.Row.Revision);
    }
    private static async Task<IResult> Plans(Guid vessel, HttpContext h, PoseidonDbContext db) {
        var failure = await Gate(h, db, vessel, "maintenance"); if (failure != null) return failure;
        var rows = await MaintenanceCurrentReader.Read(vessel, h, db, Actor(h), h.UtcNow());
        if (rows == null) return await Fail(h, 403, "permission_denied");
        await Observe(h, vessel);
        return Results.Ok(new MaintenancePage(rows.Select(x => Shown(x, Actor(h), h)).ToArray(), Write(Actor(h), vessel, "maintenance"), Actor(h).Permissions.Contains("maintenance.history.read")));
    }
    private static async Task<IResult> References(Guid vessel, HttpContext h, PoseidonDbContext db) {
        var failure = await Gate(h, db, vessel, "maintenance"); if (failure != null) return failure;
        var jobs = await db.MaintenanceJobs.AsNoTracking().Where(x => x.VesselId == vessel).Select(x => new MaintenanceJobRow(x.Id, x.Code, x.Title, x.Provenance)).ToArrayAsync(h.RequestAborted);
        await Observe(h, vessel); return Results.Ok(new TechnicalReferences(jobs, EligibleOwners(h, vessel), "DraftDeclarationsOnly;PostponementPolicyUnresolved"));
    }
    private static async Task<IResult> AddJob(Guid vessel, MaintenanceJobCommand command, HttpContext h, PoseidonDbContext db) {
        var failure = await Gate(h, db, vessel, "maintenance", true); if (failure != null) return failure;
        if (command.Id == Guid.Empty || string.IsNullOrWhiteSpace(command.Code) || string.IsNullOrWhiteSpace(command.Title) || !Texts(command.Code, command.Title)) return await Fail(h, 400, "validation_failed");
        var old = await db.MaintenanceJobs.SingleOrDefaultAsync(x => x.Id == command.Id && x.VesselId == vessel, h.RequestAborted);
        if (old != null) {
            if (old.Code != command.Code || old.Title != command.Title) return await Fail(h, 409, "version_conflict");
            await Observe(h, vessel); return Results.Ok(new { old.Id });
        }
        await Observe(h, vessel, "Attempted");
        db.MaintenanceJobs.Add(new() { TenantId = db.TenantId, VesselId = vessel, Id = command.Id, Code = command.Code, Title = command.Title });
        try { await db.SaveChangesAsync(h.RequestAborted); return Results.Ok(new { command.Id }); }
        catch (DbUpdateException) { return await Fail(h, 409, "version_conflict"); }
    }
    private static async Task<IResult> PlanHistory(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) {
        var failure = await Gate(h, db, vessel, "maintenance"); if (failure != null) return failure;
        if (!Actor(h).Permissions.Contains("maintenance.history.read")) return await Fail(h, 403, "permission_denied");
        if (!await db.MaintenancePlans.AnyAsync(x => x.VesselId == vessel && x.Id == id, h.RequestAborted)) return await Fail(h, 404, "resource_not_found");
        var rows = await db.MaintenancePlanRevisions.AsNoTracking().Where(x => x.VesselId == vessel && x.PlanId == id).OrderByDescending(x => x.Revision).Take(100).ToArrayAsync(h.RequestAborted);
        await Observe(h, vessel); return Results.Ok(rows.Select(x => new MaintenanceHistoryRow(x.Revision, x.AssetId, x.AssetRevision, x.JobId, x.OwnerRoleId, x.ReferenceAt, x.SavedAt, x.Provenance,
            JsonSerializer.Deserialize<MaintenanceInputs>(x.ContentJson)!, JsonSerializer.Deserialize<MaintenanceDue>(x.CalculationJson)!)).ToArray());
    }
    private static async Task<IResult> SavePlan(Guid vessel, MaintenanceCommand command, HttpContext h, PoseidonDbContext db) {
        var failure = await Gate(h, db, vessel, "maintenance", true); if (failure != null) return failure;
        if (command.Id == Guid.Empty || command.Inputs == null || command.ReferenceAt == default || command.ReferenceAt > h.UtcNow() ||
            command.Inputs.GetType().GetProperties().Where(p => p.PropertyType == typeof(string)).Any(p => !Texts((string?)p.GetValue(command.Inputs))))
            return await Fail(h, 400, "validation_failed");
        foreach (var number in new[] { command.Inputs.IntervalValue, command.Inputs.LastDoneMeter, command.Inputs.CurrentMeter })
            if (number != null && !MaintenanceCalculation.Number(number, out _)) return await Fail(h, 400, "validation_failed");
        if (command.Inputs.IntervalValue != null && MaintenanceCalculation.Number(command.Inputs.IntervalValue, out var interval) && interval <= 0)
            return await Fail(h, 400, "validation_failed");
        if (command.OwnerRoleId != null && !EligibleOwners(h, vessel).Contains(command.OwnerRoleId.Value)) return await Fail(h, 403, "permission_denied");
        if (!Key(h, out var key)) return await Fail(h, 400, "invalid_idempotency_key");
        var fingerprint = Fingerprint(vessel, command); var ct = h.RequestAborted;
        await Observe(h, vessel, "Attempted");
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        try {
            var replay = await Replay(db, h, vessel, key, fingerprint, "MaintenanceSave", command.Id); if (replay != null) return replay;
            var asset = await db.Assets.SingleOrDefaultAsync(x => x.Id == command.AssetId && x.VesselId == vessel, ct);
            if (asset == null || command.JobId != null && !await db.MaintenanceJobs.AnyAsync(x => x.VesselId == vessel && x.Id == command.JobId, ct)) return await Fail(h, 404, "resource_not_found");
            var plan = await db.MaintenancePlans.SingleOrDefaultAsync(x => x.Id == command.Id && x.VesselId == vessel, ct);
            if (plan == null && command.BaseVersion != null || plan != null && plan.Version != command.BaseVersion) return await Fail(h, 409, "version_conflict");
            await EnsureOwner(db, vessel, command.OwnerRoleId, ct);
            if (plan == null) { plan = new() { TenantId = db.TenantId, Id = command.Id, VesselId = vessel, AssetId = asset.Id }; db.MaintenancePlans.Add(plan); }
            else plan.Revision = checked(plan.Revision + 1);
            plan.AssetId = asset.Id; plan.JobId = command.JobId; plan.OwnerRoleId = command.OwnerRoleId;
            MaintenanceDue? evaluated = null; var inputs = command.Inputs;
            if (inputs.ObservationId != null && inputs.MeasurementPointId != null || inputs.TriggerOn is not (null or "WARNING" or "ALARM")) return await Fail(h, 400, "validation_failed");
            if (inputs.MeasurementPointId != null) {
                if (!await db.MeasurementPoints.AnyAsync(x => x.Id == inputs.MeasurementPointId && x.VesselId == vessel && x.AssetId == asset.Id, ct)) return await Fail(h, 404, "resource_not_found");
                var measured = await MeasurementPointEndpoints.ResolveForPlan(vessel, asset.Id, inputs, db, h.RequestServices.GetRequiredService<MaintenanceObservationSettings>(),
                    command.ReferenceAt.ToUniversalTime(), ct);
                var assessed = measured.Assessment;
                evaluated = assessed.Ready ? MaintenanceCalculation.Evaluate(assessed.Inputs, command.ReferenceAt.ToUniversalTime(), assessed)
                    with { Algorithm = "planning-measurement-v1/" + assessed.PolicyVersion } : new("ReviewRequired", assessed.State, Algorithm: "planning-measurement-v1/" + assessed.PolicyVersion);
            }
            else if (inputs.ObservationId != null) {
                if (!await db.MaintenanceObservations.AnyAsync(x => x.Id == inputs.ObservationId && x.VesselId == vessel && x.AssetId == asset.Id, ct)) return await Fail(h, 404, "resource_not_found");
                var observation = await MaintenanceObservationEndpoints.Resolve(vessel, asset.Id, inputs, h, db);
                inputs = observation.Inputs;
                evaluated = observation.Ready ? MaintenanceCalculation.Evaluate(inputs, command.ReferenceAt.ToUniversalTime(), observation)
                    with { Algorithm = "planning-observation-v1/" + observation.PolicyVersion } : new("ReviewRequired", observation.State, Algorithm: "planning-observation-v1/" + observation.PolicyVersion);
            }
            plan.ObservationId = inputs.ObservationId;
            plan.ContentJson = JsonSerializer.Serialize(inputs);
            db.MaintenancePlanRevisions.Add(plan.Snapshot(command.ReferenceAt.ToUniversalTime(), asset.Revision, h.UtcNow(), evaluated));
            await db.SaveChangesAsync(ct); await Receipt(db, h, key, fingerprint, "MaintenanceSave", plan.Id, plan.Revision, plan.Version);
            await tx.CommitAsync(ct); return Results.Ok(new TechnicalSaved(plan.Id, plan.Revision, plan.Version, false));
        } catch (Exception e) when (e is DbUpdateException || PostgresFailure.IsSerialization(e)) {
            await tx.RollbackAsync(ct); return await Fail(h, 409, "version_conflict");
        }
    }
}
