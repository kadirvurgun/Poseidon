using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// IDENTITY-LOCAL-01 WP-D. Identity administration of one tenant: the job title catalog (ünvan), organisational profile labels of an
// account (position = HR position catalog, job title, company), the "user permission link" view (where each effective permission of
// an account comes from) and the tenant identity policy under maker-checker (52.02 Rev3 "Parola ve MFA": author != approver).
public sealed record JobTitleDto(Guid Id, string Code, string Name, string Status, DateTimeOffset CreatedAt, uint Version);
public sealed record JobTitleListDto(JobTitleDto[] Items, bool CanManage);
public sealed record AccessBundleDto(string Code, string[] Permissions);
public sealed record AccessRoleDto(Guid RoleId, string Code, string Name, string[] Permissions);
public sealed record AccessGroupDto(Guid GroupId, string Code, string Name, string Status, AccessRoleDto[] Roles, string[] Permissions, string[] Grants);
// Source: AdminProvisioned (grant ∪ roles ∪ groups) | Configuration (operator entry; roles and groups do not apply) | None.
public sealed record AccountAccessDto(Guid AccountId, Guid? MembershipId, string Source, string? Status, AccessBundleDto[] Bundles, string[] IndividualPermissions,
    string[] GrantPermissions, AccessRoleDto[] Roles, AccessGroupDto[] Groups, string[] Effective, string[] DecisionAuthorities);
public sealed record IdentityPolicyRevisionDto(int Revision, string State, IdentityPolicySettings Settings, string Reason, Guid AuthorId, DateTimeOffset CreatedAt,
    Guid? DecidedBy, DateTimeOffset? DecidedAt, uint Version);
// Source: default (no approved revision: LocalIdentityPolicy.Defaults) | approved.
public sealed record IdentityPolicyViewDto(string Source, int? EffectiveRevision, IdentityPolicySettings Effective, IdentityPolicyRevisionDto? Draft,
    IdentityPolicyRevisionDto[] History, bool CanDraft, bool CanEditDraft, bool CanDecide, string? DecisionBlockedReason, string[] SettingNames);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record JobTitleCreateCommand(string? Code, string? Name);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record JobTitleUpdateCommand(long? ExpectedVersion, string? Name, string? Status);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AccountProfileAdminCommand(long? ExpectedVersion, string? DisplayName, Guid? PositionId, Guid? JobTitleId, Guid? CompanyId);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record IdentityPolicyDraftCommand(long? ExpectedVersion, JsonElement? Settings, string? Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record IdentityPolicyDecisionCommand(long? ExpectedVersion, int? Revision);

public static class IdentityAdministrationEndpoints
{
    private const string AdminAudit = "IdentityAdministration";
    private const string PolicyAudit = "IdentityPolicy";

    internal static bool CanReadAccounts(TrustedActor a) => IdentityCommands.Reads(a, "identity.account.read", "identity.account.manage", "membership.read", "membership.manage");
    internal static bool CanManageAccounts(TrustedActor a) => IdentityCommands.Manages(a, "identity.account.manage");
    internal static bool CanReadTitles(TrustedActor a) => IdentityCommands.Reads(a, "identity.account.read", "identity.title.manage", "identity.account.manage");
    internal static bool CanManageTitles(TrustedActor a) => IdentityCommands.Manages(a, "identity.title.manage");
    internal static bool CanReadPolicy(TrustedActor a) => IdentityCommands.Reads(a, "identity.policy.read", "identity.policy.manage", "identity.policy.approve");
    internal static bool CanDraftPolicy(TrustedActor a) => IdentityCommands.Manages(a, "identity.policy.manage");
    internal static bool CanDecidePolicy(TrustedActor a) => IdentityCommands.Manages(a, "identity.policy.approve");

    // Menu predicate: any identity read or manage permission with tenant-wide scope.
    internal static bool ShowsIdentityAdministration(TrustedActor a) => IdentityCommands.Reads(a, "identity.account.read", "identity.account.manage",
        "identity.group.read", "identity.group.manage", "identity.title.manage", "identity.policy.read", "identity.policy.manage", "identity.policy.approve",
        "identity.session.manage", "identity.provider.manage", "identity.impersonate");

    public static void MapIdentityAdministration(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/identity/job-titles", ListTitles).RequireAuthorization("DirectoryRead").WithName("ListJobTitles")
            .WithSummary("Job title catalog (ünvan) of the caller's tenant, retired rows included. identity.account.read or identity.title.manage, tenant-wide.")
            .Produces<JobTitleListDto>().Produces(401).ProducesProblem(403).Produces(503);
        IdentityCommands.RouteCommand(app.MapPost("/api/v1/identity/job-titles", (Delegate)(CreateTitle)), "JobTitleCreate",
            "Adds a job title (identity.title.manage). code ^[A-Z][A-Z0-9_-]{1,39}$ is unique and immutable (409 duplicate_code); name 1-120. Idempotency-Key required.");
        IdentityCommands.RouteCommand(app.MapDelete("/api/v1/identity/job-titles/{id:guid}", DeleteTitle).Accepts<DefinitionDeleteCommand>("application/json").Produces<DeletedRecordDto>(), "JobTitleDelete",
            "Deletes a job title no account carries (identity.title.manage, expectedVersion); a used title answers 409 resource_in_use and is retired instead.");
        app.MapPut("/api/v1/identity/job-titles/{id:guid}", UpdateTitle).WithName("JobTitleUpdate").RequireAuthorization("DirectoryRead")
            .WithSummary("JobTitleUpdate").WithDescription("Renames or retires/reactivates a job title (identity.title.manage); expectedVersion required. A title that accounts carry is retired, not deleted.")
            .ProducesProblem(400).Produces(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).Produces(503);
        app.MapGet("/api/v1/identity/accounts/{accountId:guid}/profile", ReadProfile).RequireAuthorization("DirectoryRead").WithName("GetIdentityAccountProfile")
            .WithSummary("Profile of an account of the caller's tenant (identity.account.read or membership.read, tenant-wide). The sign-in address is never returned.")
            .Produces<AccountProfileDto>().Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);
        app.MapPut("/api/v1/identity/accounts/{accountId:guid}/profile", SaveProfile).WithName("IdentityAccountProfileSave").RequireAuthorization("DirectoryRead")
            .WithSummary("IdentityAccountProfileSave").WithDescription("Sets display name, position (active HR position of the tenant), job title (active) and company of an account (identity.account.manage). Labels grant no permission. expectedVersion required once a profile exists.")
            .ProducesProblem(400).Produces(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).Produces(503);
        app.MapGet("/api/v1/identity/accounts/{accountId:guid}/access", ReadAccess).RequireAuthorization("DirectoryRead").WithName("GetIdentityAccountAccess")
            .WithSummary("Where every effective permission of an account comes from: grant bundles, individual permissions, tenant roles, groups -> roles and groups -> permissions (display only; every command checks its own permission).")
            .Produces<AccountAccessDto>().Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);
        app.MapGet("/api/v1/identity/policy", ReadPolicy).RequireAuthorization("DirectoryRead").WithName("GetIdentityPolicy")
            .WithSummary("Effective tenant identity policy (latest approved revision, otherwise the secure defaults with source=default), the open draft and the history. identity.policy.read.")
            .Produces<IdentityPolicyViewDto>().Produces(401).ProducesProblem(403).Produces(503);
        IdentityCommands.RouteCommand(app.MapPost("/api/v1/identity/policy/draft", (Delegate)(SaveDraft)), "IdentityPolicyDraftSave",
            "Opens or (its author only) updates the one open identity policy draft (identity.policy.manage). settings must contain every IdentityPolicySettings field and pass the closed floors (400 validation_failed); reason 1-1000. Another author's open draft => 409 pending_change_exists. A draft changes nothing until approved.");
        IdentityCommands.RouteCommand(app.MapPost("/api/v1/identity/policy/draft/approve", (Delegate)((HttpContext h) => Decide(h, approve: true))), "IdentityPolicyApprove",
            "Approves the open draft (identity.policy.approve, a person, not its author: 403 separation_of_duties, unless the effective policy enables SystemAdministratorSelfApproval and the caller holds the system administrator profile). The previous approved revision becomes Superseded; the new policy applies to the next sign-in/password change.");
        IdentityCommands.RouteCommand(app.MapPost("/api/v1/identity/policy/draft/reject", (Delegate)((HttpContext h) => Decide(h, approve: false))), "IdentityPolicyReject",
            "Rejects the open draft (identity.policy.approve, a person, not its author). The effective policy is unchanged.");
    }

    // ---- Job titles ---------------------------------------------------------------------------------------------------------
    private static JobTitleDto TitleDto(JobTitle t) => new(t.Id, t.Code, t.Name, t.Status, t.CreatedAt, t.Version);

    private static async Task<object?> TitleView(IdentityCommands.Ctx ctx, Guid id) =>
        await ctx.Db.JobTitles.AsNoTracking().Where(t => t.Id == id).Select(t => TitleDto(t)).SingleOrDefaultAsync(ctx.Ct);

    private static async Task<IResult> ListTitles(HttpContext h, PoseidonDbContext db, SecurityAudit audit)
    {
        var actor = IdentityCommands.Actor(h)!;
        if (!CanReadTitles(actor)) { await audit.WriteAsync(h, AdminAudit, "permission_denied"); return IdentityCommands.Problem(h, 403, "permission_denied"); }
        var items = await db.JobTitles.AsNoTracking().OrderBy(t => t.Status).ThenBy(t => t.Name).Take(500).ToArrayAsync(h.RequestAborted);
        await audit.WriteAsync(h, AdminAudit, "Success");
        return Results.Ok(new JobTitleListDto([.. items.Select(TitleDto)], CanManageTitles(actor)));
    }

    private static Task<IResult> CreateTitle(HttpContext h) =>
        IdentityCommands.RunAsync<JobTitleCreateCommand>(h, AdminAudit, "IdentityJobTitleCreate", CanManageTitles, null, null, async (ctx, c) =>
        {
            var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
            if (!LocalIdentityPolicy.IsCatalogCode(c.Code)) errors["code"] = ["invalid"];
            if (!UserGroupPolicy.ValidName(c.Name)) errors["name"] = ["invalid"];
            if (errors.Count > 0) return IdentityCommands.Outcome.Invalid(errors);
            if (await ctx.Db.JobTitles.AnyAsync(t => t.Code == c.Code, ctx.Ct)) return IdentityCommands.Outcome.Refuse(409, "duplicate_code");
            if (await ctx.Db.JobTitles.CountAsync(ctx.Ct) >= 500) return IdentityCommands.Outcome.Refuse(409, "record_limit_reached");
            var title = new JobTitle { TenantId = ctx.Actor.TenantId, Id = Guid.NewGuid(), Code = c.Code!, Name = c.Name!, Status = UserGroupStorage.Active,
                CreatedBy = ctx.Actor.Id.ToString("D"), CreatedAt = ctx.Now };
            ctx.Db.JobTitles.Add(title);
            return IdentityCommands.Outcome.Done(title.Id);
        }, TitleView);

    private static Task<IResult> UpdateTitle(Guid id, HttpContext h) =>
        IdentityCommands.RunAsync<JobTitleUpdateCommand>(h, AdminAudit, "IdentityJobTitleUpdate", CanManageTitles, id, null, async (ctx, c) =>
        {
            var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
            if (!UserGroupPolicy.ValidName(c.Name)) errors["name"] = ["invalid"];
            if (!UserGroupPolicy.ValidStatus(c.Status)) errors["status"] = ["invalid"];
            if (c.ExpectedVersion == null) errors["expectedVersion"] = ["required"];
            if (errors.Count > 0) return IdentityCommands.Outcome.Invalid(errors);
            var title = await ctx.Db.JobTitles.SingleOrDefaultAsync(t => t.Id == id, ctx.Ct);
            if (title == null) return IdentityCommands.Outcome.Refuse(404, "resource_not_found");
            if (!IdentityCommands.Expect(ctx.Db, title, c.ExpectedVersion)) return IdentityCommands.Outcome.Refuse(409, "version_conflict");
            title.Name = c.Name!; title.Status = c.Status!;
            return IdentityCommands.Outcome.Done(title.Id);
        }, TitleView);

    // DEF-GRID-20261215: an unused row is really deleted; a used one answers 409 resource_in_use and is retired instead.
    private static Task<IResult> DeleteTitle(Guid id, HttpContext h) =>
        IdentityCommands.RunAsync<DefinitionDeleteCommand>(h, AdminAudit, "IdentityJobTitleDelete", CanManageTitles, id, null, async (ctx, c) =>
        {
            if (c.ExpectedVersion == null) return IdentityCommands.Outcome.Invalid(new() { ["expectedVersion"] = ["required"] });
            var row = await ctx.Db.JobTitles.SingleOrDefaultAsync(x => x.Id == id, ctx.Ct);
            if (row == null) return IdentityCommands.Outcome.Refuse(404, "resource_not_found");
            if (!IdentityCommands.Expect(ctx.Db, row, c.ExpectedVersion)) return IdentityCommands.Outcome.Refuse(409, "version_conflict");
            if (await ctx.Db.AccountProfiles.AnyAsync(p => p.JobTitleId == id, ctx.Ct)) return IdentityCommands.Outcome.Refuse(409, "resource_in_use");
            ctx.Db.JobTitles.Remove(row);
            return IdentityCommands.Outcome.Done(id);
        }, IdentityCommands.Deleted);

    // ---- Account profile (administrator) -----------------------------------------------------------------------------------
    private static async Task<IResult> ReadProfile(Guid accountId, HttpContext h, PoseidonDbContext db, SecurityAudit audit)
    {
        var actor = IdentityCommands.Actor(h)!;
        if (!CanReadAccounts(actor)) { await audit.WriteAsync(h, AdminAudit, "permission_denied", resourceId: accountId); return IdentityCommands.Problem(h, 403, "permission_denied"); }
        if (!await db.UserAccounts.AsNoTracking().AnyAsync(a => a.Id == accountId, h.RequestAborted))
        { await audit.WriteAsync(h, AdminAudit, "resource_not_found", resourceId: accountId); return IdentityCommands.Problem(h, 404, "resource_not_found"); }
        await audit.WriteAsync(h, AdminAudit, "Success", resourceId: accountId);
        return Results.Ok(await AccountProfileEndpoints.View(db, accountId, includeLogin: false, h.RequestAborted));
    }

    private static Task<IResult> SaveProfile(Guid accountId, HttpContext h) =>
        IdentityCommands.RunAsync<AccountProfileAdminCommand>(h, AdminAudit, "IdentityAccountProfile", CanManageAccounts, accountId, null, async (ctx, c) =>
        {
            var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
            if (!AccountProfilePolicy.ValidDisplayName(c.DisplayName)) errors["displayName"] = ["invalid"];
            if (c.PositionId is { } p && !await ctx.Db.HrPositionDefinitions.AnyAsync(x => x.Id == p && x.State == HrPositionCatalogPolicy.Active, ctx.Ct))
                errors["positionId"] = ["unavailable"];
            if (c.JobTitleId is { } t && !await ctx.Db.JobTitles.AnyAsync(x => x.Id == t && x.Status == UserGroupStorage.Active, ctx.Ct))
                errors["jobTitleId"] = ["unavailable"];
            if (c.CompanyId is { } co && !await ctx.Db.Companies.AnyAsync(x => x.Id == co, ctx.Ct)) errors["companyId"] = ["unavailable"];
            if (errors.Count > 0) return IdentityCommands.Outcome.Invalid(errors);
            if (!await ctx.Db.UserAccounts.AnyAsync(a => a.Id == accountId, ctx.Ct)) return IdentityCommands.Outcome.Refuse(404, "resource_not_found");
            var profile = await ctx.Db.AccountProfiles.SingleOrDefaultAsync(x => x.AccountId == accountId, ctx.Ct);
            if (profile == null)
            {
                profile = new AccountProfile { TenantId = ctx.Actor.TenantId, AccountId = accountId, UpdatedBy = ctx.Actor.Id.ToString("D"), UpdatedAt = ctx.Now };
                ctx.Db.AccountProfiles.Add(profile);
            }
            else if (!IdentityCommands.Expect(ctx.Db, profile, c.ExpectedVersion)) return IdentityCommands.Outcome.Refuse(409, "version_conflict");
            profile.DisplayName = c.DisplayName; profile.PositionId = c.PositionId; profile.JobTitleId = c.JobTitleId; profile.CompanyId = c.CompanyId;
            profile.UpdatedBy = ctx.Actor.Id.ToString("D"); profile.UpdatedAt = ctx.Now;
            return IdentityCommands.Outcome.Done(accountId);
        }, async (ctx, id) => await AccountProfileEndpoints.View(ctx.Db, id, includeLogin: false, ctx.Ct));

    // ---- User permission link ----------------------------------------------------------------------------------------------
    private static async Task<IResult> ReadAccess(Guid accountId, HttpContext h, PoseidonDbContext db, FederationSettings settings, SecurityAudit audit)
    {
        var actor = IdentityCommands.Actor(h)!;
        if (!CanReadAccounts(actor) && !UserGroupEndpoints.CanReadGroups(actor))
        { await audit.WriteAsync(h, AdminAudit, "permission_denied", resourceId: accountId); return IdentityCommands.Problem(h, 403, "permission_denied"); }
        var view = await Access(db, settings, actor.TenantId, accountId, h.RequestAborted);
        if (view == null) { await audit.WriteAsync(h, AdminAudit, "resource_not_found", resourceId: accountId); return IdentityCommands.Problem(h, 404, "resource_not_found"); }
        await audit.WriteAsync(h, AdminAudit, "Success", resourceId: accountId);
        return Results.Ok(view);
    }

    internal static async Task<AccountAccessDto?> Access(PoseidonDbContext db, FederationSettings settings, Guid tenant, Guid accountId, CancellationToken ct)
    {
        var account = await db.UserAccounts.AsNoTracking().Where(a => a.Id == accountId).Select(a => new { a.Id, a.Issuer, a.Subject }).SingleOrDefaultAsync(ct);
        var config = settings.Memberships.Where(m => m.TenantId == tenant && m.ActorId == accountId).ToArray();
        if (account == null && config.Length == 0) return null;
        var membership = await db.AccountMemberships.AsNoTracking().Where(m => m.AccountId == accountId).Take(2).ToArrayAsync(ct);
        var shadowed = account != null && settings.Memberships.Any(m => m.Issuer == account.Issuer && m.Subject == account.Subject);
        if (config.Length == 1 && (account == null || shadowed))
        {
            var granted = ActorResolver.ConfiguredPermissions(config[0]);
            return new(accountId, membership.Length == 1 ? membership[0].Id : null, "Configuration", membership.Length == 1 ? membership[0].Status : null,
                [], [], [.. granted.Order(StringComparer.Ordinal)], [], [], [.. granted.Order(StringComparer.Ordinal)],
                [.. granted.Where(MembershipRoleBundles.IsDecisionAuthority).Order(StringComparer.Ordinal)]);
        }
        if (membership.Length != 1 || membership[0].Source != ProvisionedGrants.Source)
            return new(accountId, membership.Length == 1 ? membership[0].Id : null, "None", membership.Length == 1 ? membership[0].Status : null, [], [], [], [], [], [], []);
        var m = membership[0];
        var grant = (await ProvisionedGrants.LoadAsync(db, [m.Id], ct)).GetValueOrDefault(m.Id);
        var roleRows = await db.TenantRoleAssignments.AsNoTracking().Where(a => a.MembershipId == m.Id && a.Status == TenantRolePolicy.AssignmentActive)
            .Join(db.TenantRoles.AsNoTracking(), a => a.RoleId, r => r.Id, (a, r) => new { r.Id, r.Code, r.Name }).OrderBy(r => r.Code).ToArrayAsync(ct);
        var rolePermissions = await TenantRoleStorage.PublishedPermissionsAsync(db, roleRows.Select(r => r.Id).ToArray(), ct);
        var roles = roleRows.Select(r => new AccessRoleDto(r.Id, r.Code, r.Name, ActorResolver.TrustedPermissions(rolePermissions.GetValueOrDefault(r.Id)))).ToArray();
        var groups = (await UserGroupStorage.ForMembershipAsync(db, m.Id, ct)).Select(g => new AccessGroupDto(g.GroupId, g.Code, g.Name, g.Status,
            [.. g.Roles.Select(r => new AccessRoleDto(r.RoleId, r.Code, r.Name, ActorResolver.TrustedPermissions(r.Permissions)))],
            ActorResolver.TrustedPermissions(g.Permissions), ActorResolver.TrustedPermissions(g.Grants))).ToArray();
        var grantPermissions = grant == null ? [] : ActorResolver.GrantPermissions(grant);
        // Same union as MembershipStateReader + ActorResolver.Provisioned (grant ∪ tenant roles ∪ active groups).
        var effective = ActorResolver.TrustedPermissions([.. grantPermissions, .. roles.SelectMany(r => r.Permissions), .. groups.SelectMany(g => g.Grants)])
            .Order(StringComparer.Ordinal).ToArray();
        var bundles = (grant?.Bundles ?? []).Select(code => new AccessBundleDto(code, MembershipRoleBundles.Find(code)?.Expand(ActorResolver.KnownPermissions) ?? [])).ToArray();
        return new(accountId, m.Id, ProvisionedGrants.Source, m.Status, bundles, grant?.IndividualPermissions ?? [], [.. grantPermissions.Order(StringComparer.Ordinal)],
            roles, groups, effective, [.. grantPermissions.Where(MembershipRoleBundles.IsDecisionAuthority).Order(StringComparer.Ordinal)]);
    }

    // ---- Identity policy (maker-checker) -----------------------------------------------------------------------------------
    private static Guid Id(string? value) => Guid.TryParse(value, out var id) ? id : Guid.Empty;

    private static IdentityPolicyRevisionDto RevisionDto(IdentityPolicyRevision r) => new(r.Revision, r.State, r.ToSettings(), r.Reason, Id(r.AuthorId), r.CreatedAt,
        r.DecidedBy == null ? null : Id(r.DecidedBy), r.DecidedAt, r.Version);

    internal static async Task<IdentityPolicyViewDto> PolicyView(HttpContext h, PoseidonDbContext db, TrustedActor actor, CancellationToken ct)
    {
        var history = await db.IdentityPolicyRevisions.AsNoTracking().OrderByDescending(r => r.Revision).Take(100).ToArrayAsync(ct);
        var approved = history.FirstOrDefault(r => r.State == "Approved");
        var draft = history.FirstOrDefault(r => r.State == "Draft");
        var self = draft != null && draft.AuthorId == actor.Id.ToString("D") && await SystemAdministration.SelfApprovalAsync(h, db, actor, ct);
        var blocked = !CanDecidePolicy(actor) ? "not_approver" : draft == null ? "resource_not_found"
            : IdentityPolicyWorkflow.DecisionRefusal(draft.AuthorId, actor.Id.ToString("D"), self) ?? (HumanMembership.Is(h, actor) ? null : "human_actor_required");
        return new(approved == null ? "default" : "approved", approved?.Revision, approved?.ToSettings() ?? SystemAdministration.Defaults(h),
            draft == null ? null : RevisionDto(draft), [.. history.Where(r => r.State != "Draft").Select(RevisionDto)],
            CanDraftPolicy(actor) && (draft == null || draft.AuthorId == actor.Id.ToString("D")),
            draft != null && CanDraftPolicy(actor) && draft.AuthorId == actor.Id.ToString("D"), blocked == null, blocked, IdentityPolicyWorkflow.SettingNames);
    }

    private static async Task<IResult> ReadPolicy(HttpContext h, PoseidonDbContext db, SecurityAudit audit)
    {
        var actor = IdentityCommands.Actor(h)!;
        if (!CanReadPolicy(actor)) { await audit.WriteAsync(h, PolicyAudit, "permission_denied"); return IdentityCommands.Problem(h, 403, "permission_denied"); }
        var view = await PolicyView(h, db, actor, h.RequestAborted);
        await audit.WriteAsync(h, PolicyAudit, "Success");
        return Results.Ok(view);
    }

    // The full settings object: every field present exactly once (case-insensitive web names), nothing silently defaulted.
    internal static IdentityPolicySettings? FullSettings(JsonElement? element)
    {
        if (element is not { ValueKind: JsonValueKind.Object } value) return null;
        var names = value.EnumerateObject().Select(p => p.Name).ToArray();
        if (names.Length != IdentityPolicyWorkflow.SettingNames.Length ||
            !IdentityPolicyWorkflow.SettingNames.All(n => names.Count(x => string.Equals(x, n, StringComparison.OrdinalIgnoreCase)) == 1)) return null;
        try { return value.Deserialize<IdentityPolicySettings>(IdentityCommands.Json); }
        catch (JsonException) { return null; }
    }

    private static Task<IResult> SaveDraft(HttpContext h) =>
        IdentityCommands.RunAsync<IdentityPolicyDraftCommand>(h, PolicyAudit, "IdentityPolicyDraft", CanDraftPolicy, null, null, async (ctx, c) =>
        {
            var settings = FullSettings(c.Settings);
            var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
            if (settings == null) errors["settings"] = ["required"];
            else if (LocalIdentityPolicy.ValidateSettings(settings) is { Length: > 0 } invalid) errors["settings"] = invalid;
            if (!IdentityPolicyWorkflow.ValidReason(c.Reason)) errors["reason"] = [c.Reason == null ? "required" : "invalid"];
            if (errors.Count > 0) return IdentityCommands.Outcome.Invalid(errors);
            var author = ctx.Actor.Id.ToString("D");
            var draft = await ctx.Db.IdentityPolicyRevisions.SingleOrDefaultAsync(r => r.State == "Draft", ctx.Ct);
            if (draft != null)
            {
                if (draft.AuthorId != author) return IdentityCommands.Outcome.Refuse(409, IdentityPolicyWorkflow.DraftExists);
                if (!IdentityCommands.Expect(ctx.Db, draft, c.ExpectedVersion)) return IdentityCommands.Outcome.Refuse(409, "version_conflict");
                draft.Apply(settings!); draft.Reason = c.Reason!;
                return IdentityCommands.Outcome.Done(ctx.Actor.TenantId);
            }
            var next = (await ctx.Db.IdentityPolicyRevisions.MaxAsync(r => (int?)r.Revision, ctx.Ct) ?? 0) + 1;
            var revision = new IdentityPolicyRevision { TenantId = ctx.Actor.TenantId, Revision = next, State = "Draft", MfaMode = settings!.MfaMode,
                Reason = c.Reason!, AuthorId = author, CreatedAt = ctx.Now };
            revision.Apply(settings);
            ctx.Db.IdentityPolicyRevisions.Add(revision);
            return IdentityCommands.Outcome.Done(ctx.Actor.TenantId);
        }, async (ctx, _) => await PolicyView(ctx.Http, ctx.Db, ctx.Actor, ctx.Ct));

    private static Task<IResult> Decide(HttpContext h, bool approve) =>
        IdentityCommands.RunAsync<IdentityPolicyDecisionCommand>(h, PolicyAudit, approve ? "IdentityPolicyApprove" : "IdentityPolicyReject", CanDecidePolicy, null, null, async (ctx, c) =>
        {
            if (c.Revision == null || c.ExpectedVersion == null)
                return IdentityCommands.Outcome.Invalid(new() { [c.Revision == null ? "revision" : "expectedVersion"] = ["required"] });
            var draft = await ctx.Db.IdentityPolicyRevisions.SingleOrDefaultAsync(r => r.State == "Draft", ctx.Ct);
            if (draft == null || draft.Revision != c.Revision) return IdentityCommands.Outcome.Refuse(404, "resource_not_found");
            var decider = ctx.Actor.Id.ToString("D");
            // SYSADMIN-02: the tenant may let its system administrator decide its own draft (SystemAdministratorSelfApproval).
            var self = draft.AuthorId == decider && await SystemAdministration.SelfApprovalAsync(ctx.Http, ctx.Db, ctx.Actor, ctx.Ct);
            if (IdentityPolicyWorkflow.DecisionRefusal(draft.AuthorId, decider, self) is { } refusal) return IdentityCommands.Outcome.Refuse(403, refusal);
            if (!HumanMembership.Is(ctx.Http, ctx.Actor)) return IdentityCommands.Outcome.Refuse(403, "human_actor_required");
            if (!IdentityCommands.Expect(ctx.Db, draft, c.ExpectedVersion)) return IdentityCommands.Outcome.Refuse(409, "version_conflict");
            if (approve)
            {
                // The floors are re-checked at approval: a revision outside them is never effective.
                if (LocalIdentityPolicy.ValidateSettings(draft.ToSettings()) is { Length: > 0 } invalid) return IdentityCommands.Outcome.Invalid(new() { ["settings"] = invalid });
                foreach (var previous in await ctx.Db.IdentityPolicyRevisions.Where(r => r.State == "Approved").ToArrayAsync(ctx.Ct)) previous.State = "Superseded";
            }
            draft.State = approve ? "Approved" : "Rejected"; draft.DecidedBy = decider; draft.DecidedAt = ctx.Now; draft.SelfApproved = self;
            if (self) SystemAdministration.MarkSelfApproved(ctx.Http);
            return IdentityCommands.Outcome.Done(ctx.Actor.TenantId);
        }, async (ctx, _) => await PolicyView(ctx.Http, ctx.Db, ctx.Actor, ctx.Ct));
}
