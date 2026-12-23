using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OfflinePolicyProposeCommand([property: JsonRequired] Guid Id, uint? ExpectedApprovedVersion,
    [property: JsonRequired] OfflinePolicySettingContent Content, [property: JsonRequired] string Reason)
{ public override string ToString() => nameof(OfflinePolicyProposeCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OfflinePolicyDecisionCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string ContentHash,
    [property: JsonRequired] string Decision, [property: JsonRequired] string Reason)
{ public override string ToString() => nameof(OfflinePolicyDecisionCommand); }

/// <summary>One module row of the admin grid. Operator* is the operator configuration this tenant can see (upper bound, never the scopes);
/// Effective* is what an enrollment gets now: closed (false/null) when either side is closed.</summary>
/// OperatorAllowCompletionRequest/EffectiveAllowCompletionRequest: work-order completion requests (OFF-07), null for every other module.
public sealed record OfflinePolicyModuleDto(string Module, bool OperatorAvailable, int? OperatorLeaseSeconds, int? OperatorQuota, int MaxLeaseSeconds,
    int? MinQuota, int? MaxQuota, OfflineModuleSetting? Approved, bool EffectiveEnabled, int? EffectiveLeaseSeconds, int? EffectiveQuota, string Source,
    bool? OperatorAllowCompletionRequest, bool? EffectiveAllowCompletionRequest);
/// <summary>One setting revision. The proposer and the decider are shown only as "me / another person" (no identity is projected).
/// ContentState UNREADABLE (Content null): the stored content cannot be read; it enables nothing and cannot be decided (409).</summary>
public sealed record OfflinePolicyRevisionDto(Guid Id, long Revision, uint Version, string State, string ContentState, OfflinePolicySettingContent? Content, string Hash,
    string ProposalReason, DateTimeOffset ProposedAt, bool ProposedByMe, DateTimeOffset? DecidedAt, string? DecisionReason, bool DecidedByMe,
    DateTimeOffset? SupersededAt, string Provenance, bool CanApprove, bool CanReject, bool CanWithdraw, string? ApproveBlockedReason);
public sealed record OfflinePolicySettingsDto(OfflinePolicyModuleDto[] Modules, OfflinePolicyRevisionDto? Approved, OfflinePolicyRevisionDto? Pending,
    OfflinePolicyRevisionDto[] History, bool CanPropose, bool CanApprove, DateTimeOffset ServerTime);

// OFF-09 (RAD-001/002 gap OFF-09): offline policies as a customer setting under Altyapı. sync.policy.draft proposes a complete module table
// with a reason; a DIFFERENT person with sync.policy.approve approves or rejects the exact reviewed hash (403 separation_of_duties for the
// proposer); the proposer may withdraw. Every write goes through RiskCommands (CSRF, Idempotency-Key receipt, SERIALIZABLE, audited
// SaveChanges, fresh-rights fence). The approved revision restricts the operator policies (OfflineTenantPolicy); it never widens them.
public static class OfflinePolicySettingEndpoints
{
    private const string Read = "OfflinePolicySettingRead", Command = "OfflinePolicySettingCommand";
    private const int HistoryLimit = 20;
    internal const string Readable = "READABLE", Unreadable = "UNREADABLE", UnreadableCode = "offline_policy_setting_unreadable";

    internal static bool CanRead(TrustedActor? a) => ParameterEndpoints.Can(a, OfflinePolicySettingsPolicy.ReadPermission);
    private static bool CanDraft(HttpContext h, TrustedActor? a) => ParameterEndpoints.CanWrite(a, OfflinePolicySettingsPolicy.DraftPermission) && CertificateRenewalEndpoints.Human(h, a!);
    private static bool CanApprove(HttpContext h, TrustedActor? a) => ParameterEndpoints.CanWrite(a, OfflinePolicySettingsPolicy.ApprovePermission) && CertificateRenewalEndpoints.Human(h, a!);

    public static void MapOfflinePolicySettings(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/offline-policy-settings").RequireAuthorization("DirectoryRead");
        g.MapGet("", (HttpContext h, PoseidonDbContext db) => List(h, db)).WithName("OfflinePolicySettingsRead").Produces<OfflinePolicySettingsDto>()
            .WithSummary("Offline modules with the operator upper bound, the approved tenant setting, the effective value and the pending proposal (sync.policy.read).");
        g.MapPost("", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<OfflinePolicyProposeCommand>(h, db, "OfflinePolicyPropose", Command, false, null, null,
                (a, _) => CanDraft(h, a), c => c.Id, Propose, Fresh(h)))
            .WithName("OfflinePolicyPropose").Accepts<OfflinePolicyProposeCommand>("application/json").Produces<OfflinePolicyRevisionDto>()
            .WithSummary("Propose a complete offline module table with a reason (sync.policy.draft). One open proposal per tenant (409 pending_change_exists). Enables nothing until a different person approves it.");
        g.MapPost("/{id:guid}/decision", (Guid id, HttpContext h, PoseidonDbContext db) =>
            {
                // Per decision rights (QA fix): APPROVE/REJECT need sync.policy.approve, WITHDRAW needs sync.policy.draft. Before the body is
                // parsed either right admits the request; once the decision is known the commit fence re-checks exactly its right.
                string? decision = null;
                return RiskCommands.Run<OfflinePolicyDecisionCommand>(h, db, "OfflinePolicyDecide", Command, false, id, null,
                    (a, _) => DecisionAllowed(h, a, decision), _ => id, c => { decision = c.Command.Decision; return Decide(h, c); }, Fresh(h));
            })
            .WithName("OfflinePolicyDecide").Accepts<OfflinePolicyDecisionCommand>("application/json").Produces<OfflinePolicyRevisionDto>()
            .WithSummary("APPROVE or REJECT by a person other than the proposer (sync.policy.approve; 403 separation_of_duties), or WITHDRAW by the proposer. contentHash must be the reviewed hash (409 version_conflict). Approval changes every offline policy fingerprint of the tenant: enrollments renew.");
    }

    internal static bool DecisionAllowed(HttpContext h, TrustedActor? a, string? decision) => decision switch
    {
        null => CanApprove(h, a) || CanDraft(h, a),
        OfflinePolicySettingsPolicy.Withdraw => CanDraft(h, a),
        OfflinePolicySettingsPolicy.Approve or OfflinePolicySettingsPolicy.Reject => CanApprove(h, a),
        _ => false,
    };

    // A stored content that cannot be read is UNREADABLE: shown as such (never a 500) and never decidable (409, audited code).
    private static OfflinePolicySettingContent? Content(OfflinePolicySetting r) => OfflineTenantPolicySource.Read(r.ContentJson);

    private static async Task<RiskOutcome> Propose(RiskContext<OfflinePolicyProposeCommand> c)
    {
        var cmd = c.Command;
        if (cmd.Id == Guid.Empty) return RiskOutcome.Fail(400, "invalid_request");
        var errors = OfflinePolicySettingsPolicy.Errors(cmd.Content);
        if (!RiskPolicy.Reason(cmd.Reason)) errors["reason"] = ["invalid_reason"];
        if (errors.Count > 0) return RiskOutcome.Invalid(errors);
        var approved = await c.Db.OfflinePolicySettings.AsNoTracking().SingleOrDefaultAsync(r => r.State == OfflinePolicySettingsPolicy.Approved, c.Ct);
        // The proposer saw this approved revision (or none): a newer approval in between is a conflict, never silently overwritten.
        if (approved?.Version != cmd.ExpectedApprovedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (await c.Db.OfflinePolicySettings.AnyAsync(r => r.State == OfflinePolicySettingsPolicy.Proposed, c.Ct)) return RiskOutcome.Fail(409, "pending_change_exists");
        if (await c.Db.OfflinePolicySettings.AnyAsync(r => r.Id == cmd.Id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        var revision = (await c.Db.OfflinePolicySettings.MaxAsync(r => (long?)r.Revision, c.Ct) ?? 0) + 1;
        var content = OfflinePolicySettingsPolicy.Canonical(cmd.Content);
        var row = new OfflinePolicySetting { TenantId = c.Actor.TenantId, Id = cmd.Id, Revision = revision, State = OfflinePolicySettingsPolicy.Proposed,
            ContentJson = JsonSerializer.Serialize(content, RiskCommands.Json), Hash = OfflinePolicySettingsPolicy.Hash(cmd.Id, revision, content),
            ProposedBy = c.Actor.Id, ProposedAt = c.Now, ProposalReason = cmd.Reason, Provenance = "UserDeclaredUnverified" };
        c.Db.OfflinePolicySettings.Add(row);
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }

    private static async Task<RiskOutcome> Decide(HttpContext h, RiskContext<OfflinePolicyDecisionCommand> c)
    {
        var cmd = c.Command; var row = await c.Db.OfflinePolicySettings.SingleOrDefaultAsync(r => r.Id == c.RouteId, c.Ct);
        if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (row.Version != cmd.ExpectedVersion || row.Hash != cmd.ContentHash) return RiskOutcome.Fail(409, "version_conflict");
        if (Content(row) is not { } content) return RiskOutcome.Fail(409, UnreadableCode);
        if (OfflinePolicySettingsPolicy.Decide(row.State, cmd.Decision, cmd.Reason, c.Actor.Id, row.ProposedBy, CanApprove(h, c.Actor), CanDraft(h, c.Actor)) is { } failure)
            return RiskOutcome.Fail(failure switch { "invalid_request" => 400, "separation_of_duties" or "permission_denied" => 403, _ => 409 }, failure);
        if (cmd.Decision == OfflinePolicySettingsPolicy.Approve)
        {
            // Defense in depth: content that no longer validates is never approved.
            if (OfflinePolicySettingsPolicy.Errors(content).Count > 0) return RiskOutcome.Fail(409, "invalid_state");
            var before = await c.Db.OfflinePolicySettings.SingleOrDefaultAsync(r => r.State == OfflinePolicySettingsPolicy.Approved, c.Ct);
            if (before != null)
            {
                before.State = OfflinePolicySettingsPolicy.Superseded; before.SupersededAt = c.Now;
                await c.Db.SaveChangesAsync(c.Ct);
            }
        }
        row.State = OfflinePolicySettingsPolicy.After(cmd.Decision); row.DecidedBy = c.Actor.Id; row.DecidedAt = c.Now; row.DecisionReason = cmd.Reason;
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }

    private static OfflinePolicyRevisionDto Dto(HttpContext h, TrustedActor a, OfflinePolicySetting r)
    {
        var approve = CanApprove(h, a); var draft = CanDraft(h, a); const string probe = "reason-probe";
        string? Check(string decision) => OfflinePolicySettingsPolicy.Decide(r.State, decision, probe, a.Id, r.ProposedBy, approve, draft);
        var approveFailure = r.State == OfflinePolicySettingsPolicy.Proposed ? Check(OfflinePolicySettingsPolicy.Approve) : null;
        var content = Content(r);
        return new(r.Id, r.Revision, r.Version, r.State, content == null ? Unreadable : Readable, content, r.Hash, r.ProposalReason, r.ProposedAt, r.ProposedBy == a.Id, r.DecidedAt, r.DecisionReason,
            r.DecidedBy == a.Id, r.SupersededAt, r.Provenance, approveFailure == null && content != null && r.State == OfflinePolicySettingsPolicy.Proposed,
            Check(OfflinePolicySettingsPolicy.Reject) == null && content != null, Check(OfflinePolicySettingsPolicy.Withdraw) == null && content != null,
            content == null && r.State == OfflinePolicySettingsPolicy.Proposed ? UnreadableCode : approveFailure);
    }

    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> Fresh(HttpContext h) => async (db, a, _, id, ct) =>
        await db.OfflinePolicySettings.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, ct) is { } row ? Dto(h, a, row) : null;

    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (!RiskCommands.Query(h, false, out _)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h);
        if (!CanRead(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        var ct = h.RequestAborted; var now = RiskCommands.Now(h);
        var rows = await db.OfflinePolicySettings.AsNoTracking().OrderByDescending(r => r.Revision).Take(HistoryLimit).ToArrayAsync(ct);
        var approvedRow = rows.FirstOrDefault(r => r.State == OfflinePolicySettingsPolicy.Approved)
            ?? await db.OfflinePolicySettings.AsNoTracking().SingleOrDefaultAsync(r => r.State == OfflinePolicySettingsPolicy.Approved, ct);
        var pendingRow = rows.FirstOrDefault(r => r.State == OfflinePolicySettingsPolicy.Proposed)
            ?? await db.OfflinePolicySettings.AsNoTracking().SingleOrDefaultAsync(r => r.State == OfflinePolicySettingsPolicy.Proposed, ct);
        var source = h.RequestServices.GetRequiredService<OfflineTenantPolicySource>();
        var modules = OfflinePolicySettingsPolicy.Modules.Select(m =>
        {
            var op = OfflineOperatorView.For(h.RequestServices, m.Key, a.TenantId, now);
            var rule = source.Rule(a.TenantId, m.Key);
            var row = approvedRow == null ? null : OfflineTenantPolicySource.Read(approvedRow.ContentJson)?.Modules.SingleOrDefault(x => x.Module == m.Key);
            var enabled = op.Available && rule.Enabled;
            return new OfflinePolicyModuleDto(m.Key, op.Available, op.LeaseSeconds, op.Quota, m.MaxLeaseSeconds, m.MinQuota, m.MaxQuota, row, enabled,
                enabled ? OfflinePolicySettingsPolicy.EffectiveLease(op.Available, op.LeaseSeconds ?? 0, rule) : null,
                enabled && op.Quota is { } q ? OfflinePolicySettingsPolicy.Restrict(q, rule.Quota) : null,
                rule.HasTenantSetting ? "TENANT_SETTING" : "OPERATOR", op.AllowCompletionRequest,
                op.AllowCompletionRequest is { } allow ? enabled && OfflinePolicySettingsPolicy.RestrictCompletion(allow, rule.AllowCompletionRequest) : null);
        }).ToArray();
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(new OfflinePolicySettingsDto(modules, approvedRow == null ? null : Dto(h, a, approvedRow), pendingRow == null ? null : Dto(h, a, pendingRow),
            [.. rows.Select(r => Dto(h, a, r))], CanDraft(h, a), CanApprove(h, a), now), RiskCommands.Json);
    }
}

// What the operator configuration offers this tenant now, per catalog module (upper bound of the tenant setting). Scopes are never projected.
internal sealed record OfflineOperatorModule(bool Available, int? LeaseSeconds, int? Quota, bool? AllowCompletionRequest = null);
internal static class OfflineOperatorView
{
    private static bool Window(DateTimeOffset from, DateTimeOffset to, DateTimeOffset now) => from <= now && now < to;
    private static OfflineOperatorModule Closed => new(false, null, null);
    private static OfflineOperatorModule ClosedWorkOrder => new(false, null, null, false);

    internal static OfflineOperatorModule For(IServiceProvider s, string module, Guid tenant, DateTimeOffset now)
    {
        switch (module)
        {
            case OfflinePolicySettingsPolicy.CrewWatch:
            {
                var p = s.GetRequiredService<OfflineApplicationPolicy>();
                return p.Configured && Window(p.NotBefore, p.ExpiresAt, now) && p.Scopes.Any(x => x.TenantId == tenant) ? new(true, p.LeaseSeconds, p.MaxRecords) : Closed;
            }
            case OfflinePolicySettingsPolicy.TugPlan:
            {
                var p = s.GetRequiredService<TugPlanningPolicy>();
                return p.Offline.Configured && p.Current(now) && p.Scopes.Any(x => x.TenantId == tenant) ? new(true, p.Offline.LeaseSeconds, null) : Closed;
            }
            case OfflinePolicySettingsPolicy.DailyLogs:
            {
                var open = s.GetRequiredService<DailyOfflineSettings>().Policies.Where(p => p != null && p.Configured && Window(p.NotBefore, p.ExpiresAt, now) &&
                    p.Scopes.Any(x => x.TenantId == tenant)).ToArray();
                return open.Length > 0 ? new(true, open.Min(p => p.LeaseSeconds), open.Min(p => p.MaxRecords)) : Closed;
            }
            case OfflinePolicySettingsPolicy.WorkOrder:
            {
                var p = s.GetRequiredService<WorkOrderOfflineSettings>().Policy;
                return p is { Configured: true } && Window(p.NotBefore, p.ExpiresAt, now) && p.Scopes.Any(x => x.TenantId == tenant)
                    ? new(true, p.LeaseSeconds, p.MaxRecords, p.AllowCompletionRequest) : ClosedWorkOrder;
            }
            case OfflinePolicySettingsPolicy.CertificateRenewal:
            {
                var p = s.GetRequiredService<CertificateRenewalOfflineSettings>().Policy;
                return p is { Configured: true } && Window(p.NotBefore, p.ExpiresAt, now) && p.Scopes.Any(x => x.TenantId == tenant) ? new(true, p.LeaseSeconds, p.MaxRecords) : Closed;
            }
            case OfflinePolicySettingsPolicy.SafetyEvent:
            {
                var p = s.GetRequiredService<SafetyEventOfflineSettings>().Policy;
                return p is { Configured: true } && Window(p.NotBefore, p.ExpiresAt, now) && p.Scopes.Any(x => x.TenantId == tenant) ? new(true, p.LeaseSeconds, p.MaxRecords) : Closed;
            }
            case OfflinePolicySettingsPolicy.PermitToWork:
            {
                var p = s.GetRequiredService<PermitToWorkOfflineSettings>().Policy;
                return p is { Configured: true } && Window(p.NotBefore, p.ExpiresAt, now) && p.Scopes.Any(x => x.TenantId == tenant) ? new(true, p.LeaseSeconds, p.MaxRecords) : Closed;
            }
            case OfflinePolicySettingsPolicy.RiskAssessment:
            {
                var p = s.GetRequiredService<RiskAssessmentOfflineSettings>().Policy;
                return p is { Configured: true } && Window(p.NotBefore, p.ExpiresAt, now) && p.Scopes.Any(x => x.TenantId == tenant) ? new(true, p.LeaseSeconds, p.MaxRecords) : Closed;
            }
            case OfflinePolicySettingsPolicy.TugOperations:
            {
                var p = s.GetRequiredService<TugOperationsOfflineSettings>().Current;
                return p != null ? new(true, p.LeaseSeconds, p.MaxActiveSnapshots) : Closed;
            }
            // Code policies (OFF-03/OFF-04): always offered, validity fixed in code; the tenant may close them or shorten the validity.
            case OfflinePolicySettingsPolicy.CertificateSnapshot: return new(true, (int)CrewCertificateOfflineSnapshotPolicy.Lifetime.TotalSeconds, null);
            case OfflinePolicySettingsPolicy.DocumentShelf: return new(true, (int)ControlledDocumentOfflineSnapshotPolicy.Validity.TotalSeconds, null);
            default: return Closed;
        }
    }
}
