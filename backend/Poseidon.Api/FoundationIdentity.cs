using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Poseidon.Api;

// IDENTITY-LOCAL-01: POSEIDON is its own identity provider; no external OIDC handler is registered any more. The section
// keeps its name ("Authentication:Oidc") so existing operator configuration binds unchanged. Memberships[] are the operator
// bootstrap/break-glass grants; a local sign-in matches them by Issuer "urn:poseidon:local" and Subject = actor id.
// Authority/Issuer/ClientId are legacy keys accepted for configuration compatibility and ignored. ClientSecret(Reference)
// is still read only as server key material for pseudonymous audit references and invitation address fingerprints.
public sealed class FederationSettings
{
    public string? Authority { get; set; }
    public string? Issuer { get; set; }
    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }
    public string? ClientSecretReference { get; set; }
    public Membership[] Memberships { get; set; } = [];
    // IDENTITY-ADOPT follow-up: appointment (duty) data of database-governed people; never an identity source (AppointmentOverlays).
    public AppointmentOverlay[] AppointmentOverlays { get; set; } = [];

    /// <summary>Where appointment readers look for a person's operator appointments: the operator memberships plus the
    /// appointments overlays. Identity, permission, administrator and shadowing rules read <see cref="Memberships"/> only.</summary>
    public Membership[] Appointees() => AppointmentOverlays is not { Length: > 0 } overlays ? Memberships
        : [.. Memberships, .. overlays.Where(o => o != null).Select(o => o.AsAppointee())];

    private ITenantPeopleSource? people;
    // Attached once at start (AddFoundationIdentity); a settings object built without it (unit tests) lists the configuration only.
    internal void Attach(ITenantPeopleSource source) => people = source;

    /// <summary>The people of one tenant (TenantPeople): its operator memberships plus its active, accepted database-managed people
    /// resolved from their current grant (with their appointments overlay). Pickers and re-validation of recorded acts read this.</summary>
    public Membership[] People(Guid tenant) =>
        [.. Memberships.Where(m => m.TenantId == tenant), .. people?.Load(this, tenant) ?? []];
}

// Provisioned by the server operator, never populated from request binding or IdP role claims.
public sealed record Membership(string Issuer, string Subject, Guid ActorId, Guid TenantId, string[] Permissions, bool TenantWideRead = false, bool TenantWideManage = false, VesselGrant[]? VesselGrants = null)
{
    public string[]? RoleReferences { get; set; }
    // Explicit current session scope. It is never inferred from a vessel owner,
    // operator, manager, role name, IdP claim or request selector.
    public Guid? ActiveCompanyId { get; set; }
    // Explicit operator appointments. No inference from administrator/IdP/client role names.
    public string ActorKind { get; set; } = "Unspecified";
    // SYSADMIN-01 (PO request 13.12.2026): installation bootstrap of the built-in system administrator profile. The actor receives
    // every catalog permission of Poseidon.Domain.MembershipRoleBundles.SystemAdministratorPermissions in addition to Permissions. Honoured for a
    // Human ActorKind only: an AI, service or automation identity never receives it. Appointments are still separate entries.
    public bool SystemAdministrator { get; set; }
    // S7 WP-B: vessel-scoped Tug Master/Master/Chief Engineer appointments (TugOperationsAuthority).
    public TugOperationsAuthority[] TugOperationsAuthorities { get; set; } = [];
    public HumanAuthority[] HumanAuthorities { get; set; } = [];
    public DailyReviewAuthority[] DailyReviewAuthorities { get; set; } = [];
    public CertificateAssertionAuthority[] CertificateAssertionAuthorities { get; set; } = [];
    public RegulatoryAuthority[] RegulatoryAuthorities { get; set; } = [];
    public HumanTraceReader[] HumanTraceReaders { get; set; } = [];
    public CrewCatalogAuthority[] CrewCatalogAuthorities { get; set; } = [];
    // S7 WP-A: credential verification, competence sign-off and Safe Manning decision appointments.
    public CrewAuthority[] CrewAuthorities { get; set; } = [];
    // S9 WP-A (DEV-059): vessel-scoped Master appointments for the departure decision (DepartureAuthority).
    public DepartureAuthority[] DepartureAuthorities { get; set; } = [];
    // DEV-101 SOF finalization / DEV-102 downtime review appointments (vessel-scoped duty).
    public ShipOperationsAuthority[] ShipOperationsAuthorities { get; set; } = [];
    // S11 WP-A (DEV-070): vessel-scoped customer data owner appointments for the reconciliation sign-off.
    public DataOwnerAuthority[] DataOwnerAuthorities { get; set; } = [];
    // S11 WP-C (DEV-073/093): regulatory SME reviewer appointments with an operator-recorded qualification reference.
    public RegulatoryReviewerAuthority[] RegulatoryReviewerAuthorities { get; set; } = [];
    // S11 WP-D (DEV-075): tenant pilot Product Owner appointments for the go/no-go decision (PilotGateAuthority).
    public PilotGateAuthority[] PilotGateAuthorities { get; set; } = [];
    // ConfigurationBinder must use property binding. Constructor binding can silently
    // omit an array member whose optional collection is an explicit empty JSON array.
    public Membership() : this("", "", Guid.Empty, Guid.Empty, []) { }
}
public sealed record VesselGrant(Guid VesselId, bool CanEdit = false);
// Server-provisioned crew appointment for one vessel and one scope (CredentialVerification,
// CompetenceAssessment, SafeManningDecision). Never request-bound or inferred from role names.
public sealed record CrewAuthority(Guid Id, Guid VesselId, string Scope, Guid RoleId, string Duty,
    string AppointmentSource, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil);
// Server-provisioned appointment for one vessel and one lifecycle scope. Never
// request-bound or inferred from an IdP role name, crew list or administrator.
public sealed record ShipOperationsAuthority(Guid Id, Guid VesselId, string Scope, Guid RoleId, string Duty,
    string AppointmentSource, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil);
public sealed record TrustedActor(Guid Id, Guid TenantId, string[] Permissions, bool TenantWideRead, bool TenantWideManage, VesselGrant[] VesselGrants)
{
    public string? RoleContext { get; init; }
    public Guid? ActiveCompanyId { get; init; }
    // IDENTITY-LOCAL-01: the account that started this impersonated (login-as) session; null for a normal session. The
    // impersonated session is read-only (UserSessionGate); audits and the session DTO show who acts behind it.
    public Guid? ImpersonatorId { get; init; }
    // SYSADMIN-01: the actor holds the built-in system administrator profile in this session (operator bootstrap with a Human
    // ActorKind, or the system-admin bundle of its admin-provisioned grant). Never true in an impersonated session. It grants
    // nothing by itself; it only lets SystemAdministration.SelfApproval apply where the tenant opted in.
    public bool SystemAdministrator { get; init; }
    public bool CanReadTug => CanRead && Permissions.Contains("mode.tug") && Permissions.Contains("tug.read");
    public bool CanSeeShip => !Permissions.Contains("mode.tug") || Permissions.Contains("mode.cross");
    public bool CanSeeTug => Permissions.Contains("mode.tug");
    public bool CanAccessKind(Poseidon.Persistence.VesselKind kind) => kind == Poseidon.Persistence.VesselKind.Tug ? CanSeeTug : CanSeeShip;
    public bool CanReadAudit => Permissions.Contains("audit.read") && CanRead;
    public string AuditCapabilities => string.Join(',', Permissions.Order(StringComparer.Ordinal));
    // Explicit tenant-local capability. Vessel-only grants and directory writes confer no catalog authority.
    public bool CanReadRegulatory => CanRead && (TenantWideRead || TenantWideManage) && Permissions.Contains("regulatory.draft.read");
    public bool HasWriteAttribution => RoleContext != null;
    public bool CanWriteRegulatory => HasWriteAttribution && CanReadRegulatory && Permissions.Contains("regulatory.draft.write");
    public bool CanRead => Permissions.Contains("directory.read") && (TenantWideRead || TenantWideManage || VesselGrants.Length > 0);
    public bool CanManage => HasWriteAttribution && CanRead && TenantWideManage && Permissions.Contains("directory.write");
    public bool CanSearch => CanRead && Permissions.Contains("workspace.search");
    public bool CanEditVessel(Guid id) => HasWriteAttribution && CanRead && Permissions.Contains("directory.write") &&
        (TenantWideManage || VesselGrants.Any(g => g.VesselId == id && g.CanEdit));
    public IQueryable<Poseidon.Persistence.Vessel> Scope(IQueryable<Poseidon.Persistence.Vessel> query)
    {
        if (!CanRead) return query.Where(_ => false);
        query = query.Where(v => v.Kind == Poseidon.Persistence.VesselKind.Tug ? CanSeeTug : CanSeeShip);
        if (TenantWideRead || TenantWideManage) return query;
        var ids = VesselGrants.Select(g => g.VesselId).ToArray();
        return query.Where(v => ids.Contains(v.Id));
    }
}

// Operator-provisioned identity binding used by membership revalidation (PLAN-1511-5202).
// Provisioned: USER-ADMIN-01 admin-provisioned database membership (no operator entry); its tenant comes from the
// protected session stamped at login, never from a request value.
public sealed record ConfiguredIdentity(string Issuer, string Subject, Guid ActorId, Guid TenantId, bool Provisioned = false);

public sealed class ActorResolver(FederationSettings settings, IHttpContextAccessor? http = null)
{
    private Membership? Configured(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true) return null;
        var subjects = principal.FindAll("sub").ToArray();
        var issuers = principal.FindAll("iss").ToArray();
        if (subjects.Length != 1 || issuers.Length != 1) return null;
        var matches = settings.Memberships.Where(x => x.Issuer == issuers[0].Value && x.Subject == subjects[0].Value).ToArray();
        return matches.Length != 1 || matches[0].ActorId == Guid.Empty || matches[0].TenantId == Guid.Empty ? null : matches[0];
    }

    public ConfiguredIdentity? ConfiguredIdentityFor(ClaimsPrincipal principal) =>
        Configured(principal) is { } m ? new(m.Issuer, m.Subject, m.ActorId, m.TenantId) : null;

    public const string ProvisionedTenantClaim = "poseidon:tid";
    public const string SessionSourceClaim = "poseidon:src";
    public const string ProvisionedSource = "provisioned";
    // Exactly one validated issuer and subject of any authenticated session (configured, provisioned or invitation).
    public static (string Issuer, string Subject)? AuthenticatedIdentity(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true) return null;
        var subjects = principal.FindAll("sub").ToArray();
        var issuers = principal.FindAll("iss").ToArray();
        return subjects.Length == 1 && issuers.Length == 1 && subjects[0].Value.Length is > 0 and <= 255 && issuers[0].Value.Length is > 0 and <= 1024
            ? (issuers[0].Value, subjects[0].Value) : null;
    }

    // USER-ADMIN-01: an identity without any operator entry whose server-issued session carries the provisioned
    // binding (tenant + actor). An identity present in the operator configuration is always governed by it.
    public ConfiguredIdentity? ProvisionedIdentityFor(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true) return null;
        var subjects = principal.FindAll("sub").ToArray();
        var issuers = principal.FindAll("iss").ToArray();
        var sources = principal.FindAll(SessionSourceClaim).ToArray();
        var tenants = principal.FindAll(ProvisionedTenantClaim).ToArray();
        var actors = principal.FindAll(ClaimTypes.NameIdentifier).ToArray();
        if (subjects.Length != 1 || issuers.Length != 1 || sources.Length != 1 || sources[0].Value != ProvisionedSource || tenants.Length != 1 || actors.Length != 1 ||
            !Guid.TryParseExact(tenants[0].Value, "D", out var tenant) || tenant == Guid.Empty || !Guid.TryParseExact(actors[0].Value, "D", out var actor) || actor == Guid.Empty)
            return null;
        if (settings.Memberships.Any(x => x.Issuer == issuers[0].Value && x.Subject == subjects[0].Value)) return null;
        return new(issuers[0].Value, subjects[0].Value, actor, tenant, Provisioned: true);
    }

    // The identity the session gate revalidates on every request: operator entry first, then provisioned binding.
    public ConfiguredIdentity? SessionIdentityFor(ClaimsPrincipal principal) => ConfiguredIdentityFor(principal) ?? ProvisionedIdentityFor(principal);

    // Actor of an admin-provisioned membership from the gate's current-request snapshot only (no snapshot ⇒ none).
    private TrustedActor? Provisioned(ClaimsPrincipal principal)
    {
        if (ProvisionedIdentityFor(principal) is not { } id) return null;
        if (http?.HttpContext?.Items[MembershipSession.OverlayItem] is not MembershipOverlay { Denied: false, Snapshot: { Grant: { } grant } snapshot } overlay ||
            overlay.Issuer != id.Issuer || overlay.Subject != id.Subject || snapshot.IdentityConflict || snapshot.Status != Poseidon.Domain.MembershipStatus.Active ||
            snapshot.AccountId != id.ActorId || snapshot.TenantId != id.TenantId) return null;
        // UAT5-ACCESS: configured grant ∪ published tenant role grants of the assigned roles (server-read snapshot, trusted allow-list).
        var impersonator = Impersonator(principal);
        return new TrustedActor(id.ActorId, id.TenantId, TrustedPermissions([.. GrantPermissions(grant), .. snapshot.RolePermissions]), grant.TenantWideRead, grant.TenantWideManage,
            grant.VesselGrants.Where(g => g.VesselId != Guid.Empty).ToArray()) { RoleContext = grant.RoleContext, ActiveCompanyId = grant.ActiveCompanyId,
            ImpersonatorId = impersonator, SystemAdministrator = impersonator == null && Poseidon.Domain.MembershipRoleBundles.IsSystemAdministrator(grant.Bundles) };
    }

    // Persisted lifecycle state loaded by MembershipSessionGate for this request. It can only
    // narrow the operator grant: inactive => no actor; scope/role/company must agree.
    private MembershipOverlay? Overlay(Membership m) =>
        http?.HttpContext?.Items[MembershipSession.OverlayItem] is MembershipOverlay o && o.Issuer == m.Issuer && o.Subject == m.Subject ? o : null;
    // Operator-assigned local role references are observations only: never permission grants or IdP labels.
    public static string? TrustedRoleContext(string[]? refs) => refs is { Length: > 0 and <= 16 } &&
        refs.All(x => x != null && x.Length == 36 && Guid.TryParseExact(x, "D", out var id) && id != Guid.Empty) &&
        refs.Distinct(StringComparer.OrdinalIgnoreCase).Count() == refs.Length
        ? string.Join(',', refs.Select(x => Guid.Parse(x).ToString("D")).Order(StringComparer.Ordinal)) : null;
    // Closed allow-list of operator permissions the API understands; unknown values are dropped.
    public static readonly string[] KnownPermissions =
    [
        "import.reconciliation.sign", "regulatory.review.read", "regulatory.review.manage", "regulatory.review.verdict", "pilot.metrics.read", "pilot.metrics.contribute", "uat.read", "uat.record",
        "uat.threshold.record", "uat.attest", "pilot.gate.read", "pilot.gate.support.record", "pilot.gate.decide", "pilot.program.read", "pilot.program.manage", "pilot.program.record",
        "pilot.program.triage", "pilot.program.decide", "tug.execution.verify", "assurance.inspection.read", "assurance.inspection.import", "assurance.import.accept", "assurance.evidence.write", "assurance.finding.link",
        "assurance.mapping.write", "drydock.read", "drydock.write", "drydock.verify", "voice.draft.read", "voice.draft.write", "document.isps.read", "document.restricted.download",
        "document.acknowledge", "departure.readiness.read", "departure.decide", "crew.credential.verify", "crew.competence.read", "crew.competence.write", "crew.competence.assess", "crew.eligibility.read",
        "competence.catalog.edit", "competence.catalog.publish", "crew.work_rest.read", "crew.work_rest.write", "crew.work_rest.verify", "crew.emergency_role.read", "crew.emergency_role.write", "crew.rotation.read", "crew.rotation.write", "crew.rotation.review",
        "operations.voyage.read", "operations.voyage.write", "operations.voyage.close", "operations.record.read", "operations.record.write", "operations.record.verify", "env.book.acceptance.verify", "crew.welfare.read", "crew.welfare.write", "crew.welfare.verify", "operations.watch.read", "operations.watch.prepare", "operations.watch.accept", "operations.arrival.read", "operations.arrival.assess", "operations.arrival.decide",
        "value.dashboard.read", "value.measurement.write", "value.measurement.verify", "ai.copilot.read", "incident.culture.read", "incident.culture.refresh", "incident.learning.read", "incident.learning.update", "incident.learning.approve", "incident.learning.publish", "incident.learning.verify", "cargo.case.read", "cargo.detail.read", "cargo.logistics.read", "cargo.case.write", "cargo.observation.record", "cargo.classification.verify", "cargo.observation.review", "cargo.retraction.verify", "emergency.dangerous_goods_response.read",
        "cyber.asset.read", "cyber.asset.write", "cyber.control.read", "cyber.control.write", "cyber.control.approve", "cyber.incident.read", "cyber.incident.write", "cyber.incident.decide", "cyber.ot.authorize", "crew.rotation.apply", "cyber.readiness.read",
        "crew.safe_manning.read", "crew.safe_manning.decide", "document.publish", "evidence.verify", "record.hold", "record.retention.manage", "record.purge.request", "record.purge.approve",
        "hr.legal_entity.read", "hr.legal_entity.write", "hr.legal_entity.identifier.read", "hr.person.read", "hr.person.write", "hr.person.verify", "hr.employment.read", "hr.employment.write",
        "hr.employment.approve", "hr.organization.read", "hr.organization.write", "hr.organization.approve", "hr.assignment.read", "hr.assignment.write", "hr.assignment.approve", "hr.actual.record",
        "hr.leave.read", "hr.leave.write", "hr.leave.approve", "hr.leave.cancel.approve", "hr.leave.type.write", "hr.leave.type.approve", "hr.leave.balance.write", "hr.leave.balance.approve", "hr.leave.calendar.read",
        "hr.shift.template.read", "hr.shift.template.write", "hr.shift.template.approve", "hr.shift.roster.read", "hr.shift.roster.write", "hr.shift.roster.approve", "hr.shift.attendance.read", "hr.shift.attendance.capture", "hr.shift.attendance.verify", "hr.contract.document.read", "hr.shift.self", "hr.person.account.write", "hr.person.account.approve", "hr.rule.read", "hr.rule.write", "hr.rule.approve", "hr.absence.read", "hr.absence.capture", "hr.absence.verify", "hr.contract.read", "hr.contract.write", "hr.contract.verify", "hr.contract.activate", "hr.contract.type.write", "hr.contract.type.approve",
        "hr.transfer.read", "hr.transfer.write", "hr.transfer.approve", "hr.position.read", "hr.position.write", "training.read", "training.plan", "training.record", "training.verify",
        "hr.qualification.read", "hr.qualification.write", "hr.qualification.decide", "hr.dashboard.read", "config.read", "config.resolve", "config.draft",
        "config.approve", "config.reject", "hse.risk.read", "hse.risk.write", "hse.risk.approve", "hse.risk.acknowledge", "hse.high_risk_work.read", "hse.ptw.read", "hse.ptw.write", "hse.ptw.approve", "hse.ptw.isolation.verify", "hse.ptw.gas.record", "hse.ptw.close", "hse.simops.create", "hse.simops.update", "hse.simops.submit", "hse.simops.revise", "hse.simops.withdraw", "hse.simops.review.approve", "hse.simops.review.return", "hse.simops.review.reject", "hse.emergency.read", "hse.emergency.write", "hse.emergency.approve", "hse.emergency.support", "hse.emergency.dpa.acknowledge", "crew.appraisal.read", "crew.appraisal.write", "crew.appraisal.review", "crew.appraisal.witness", "crew.appraisal.template.write", "crew.appraisal.template.approve", "hse.sms_review.read", "hse.sms_review.write", "hse.sms_review.dpa.respond", "hse.sms_review.verify", "departure.context.write", "departure.context.verify", "hse.moc.read", "hse.moc.write", "hse.moc.review", "hse.moc.approve", "hse.moc.implement", "hse.moc.verify", "governance.read", "governance.attendance.read", "governance.review.write", "governance.review.approve", "recommendation.read", "recommendation.write", "reward.nomination.create", "reward.review.decide", "reward.program.manage", "reward.program.publish", "reward.review.assign", "reward.evidence.verify", "reward.award.reserve", "reward.award.approve", "reward.fulfillment.record", "reward.appeal.assign", "reward.appeal.decide", "improvement.idea.submit", "improvement.idea.decide", "improvement.benefit.write", "integration.connector.read", "integration.connector.write", "integration.connector.approve", "integration.mapping.read", "integration.mapping.write", "integration.mapping.approve", "integration.run.read", "integration.run.activate", "integration.run.start", "integration.run.review", "workflow.read", "workflow.draft", "workflow.approve", "workflow.publish", "workflow.start", "workflow.operate", "workflow.task.decide", "hse.safety_event.read",
        "hse.safety_event.report", "hse.safety_event.triage", "hse.safety_event.identity.read", "hse.safety_event.investigate", "hse.safety_event.review", "hse.safety_action.write", "hse.safety_action.verify", "hse.safety_action.effectiveness",
        "hse.risk_template.read", "hse.risk_template.write", "hse.risk_template.publish", "hse.risk_template.suggest", "hse.risk_method.write", "hse.risk_method.publish", "operations.downtime.read", "operations.downtime.write",
        "workorder.read", "workorder.write", "workorder.release", "workorder.execute", "workorder.verify", "workorder.close", "spare.read", "spare.write",
        "requisition.propose", "requisition.approve", "maintenance.measurement.write", "maintenance.postponement.request", "maintenance.postponement.decide", "maintenance.job.approve", "defect.read", "defect.write", "defect.verify",
        "defect.effectiveness", "defect.close", "service.report.read", "service.report.write", "service.report.verify", "operations.fuel.read", "operations.fuel.write", "operations.port.read",
        "operations.port.write", "operations.port.finalize", "operations.downtime.review", "certificate.verify.record", "certificate.read", "certificate.extract", "certificate.write", "certificate.renewal.write",
        "certificate.renewal.owner", "certificate.renewal.verify", "certificate.renewal.complete", "certificate.survey.plan", "certificate.survey.review", "daily.noon.review", "daily.deck.review", "daily.engine.review",
        "daily.noon.read", "daily.noon.write", "daily.deck.read", "daily.deck.write", "daily.engine.read", "daily.engine.write", "system.health.read", "notification.evaluate",
        "notification.read", "notification.manage", "notification.acknowledge", "notification.preference.write", "crew.catalog.govern", "crew.assessment.read", "regulatory.qualify", "regulatory.facts.attest",
        "human.trace.read", "human.review.read", "human.review.submit", "human.verify", "human.decide", "control.read", "control.write", "control.approve",
        "control.owner.eligible", "evidence.read", "evidence.write", "applicability.read", "applicability.evaluate", "applicability.override.author", "applicability.override.approve", "applicability.override.revoke",
        "rules.write", "rules.review", "import.legacy.convert", "crew.identity.convert", "crew.documents.read", "crew.documents.write", "crew.position.write", "maintenance.observation.write",
        "crew.assignment.declare", "import.read", "import.write", "crew.certificate.read", "crew.certificate.write", "crew.profile.identity.read", "crew.profile.identity.write", "crew.profile.contact.read",
        "crew.profile.contact.write", "crew.profile.medical.read", "crew.profile.medical.write", "crew.profile.employment.read", "crew.profile.employment.write", "mode.tug", "mode.cross", "tug.read",
        "tug.write", "tug.plan.write", "tug.owner.eligible", "tug.job.closure.verify", "crew.read", "crew.write", "crew.identity.read", "crew.identity.write", "crew.history.read",
        "directory.read", "directory.write", "workspace.search", "regulatory.draft.read", "regulatory.draft.write", "audit.read", "file.read", "file.write",
        "equipment.read", "equipment.write", "equipment.history.read", "maintenance.read", "maintenance.write", "maintenance.history.read", "maintenance.owner.eligible", "membership.read",
        "membership.manage", "membership.security.suspend", "reporting.run.export",
        // UAT5-ACCESS: tenant role drafting and the independent four-eyes publication (54.02 Rev4 paragraph 167-169).
        "role.draft", "role.publish",
        // PS-VDR-AN-01 G17: VDR profile, preservation task, package import, timeline, finding draft, verification, DPA figures and exception review.
        "vdr.profile.read", "vdr.profile.edit", "vdr.applicability.assess", "vdr.task.open", "vdr.task.report", "vdr.task.verify", "vdr.package.import", "vdr.timeline.read", "vdr.finding.draft", "vdr.dashboard.read", "vdr.exception.review",
        // PS-VDR-AN-01 G22 phases 2-3: automation setting proposal and the independent approval. Never bundled into a role.
        "vdr.settings.draft", "vdr.settings.approve",
        // IDENTITY-LOCAL-01: built-in identity administration. identity.policy.approve and identity.impersonate are never bundled.
        "identity.account.read", "identity.account.manage", "identity.session.manage", "identity.policy.read", "identity.policy.manage",
        "identity.policy.approve", "identity.provider.manage", "identity.impersonate", "identity.group.read", "identity.group.manage",
        "identity.title.manage", "platform.tenant.read", "platform.tenant.manage",
        // OFF-08 (RAD-002-AC2): shore/office review of every actor's offline material conflicts (value-free list, never a resolution).
        "sync.conflict.review",
        // OFF-09: offline policies as a customer setting: read, propose (draft) and the second person's approval. Never bundled.
        "sync.policy.read", "sync.policy.draft", "sync.policy.approve",
        // NP-12 purchasing and stock. Never bundled: the company gives them with its own roles; the two approvals are decision authorities.
        "purchase.read", "purchase.price.read", "purchase.request", "purchase.request.approve", "purchase.buy", "purchase.order.approve", "supplier.write", "stock.read", "stock.write",
        // NP-13 finance and supplier portal. Never bundled; invoice approval and budget approval are decision authorities.
        "finance.read", "finance.budget.write", "finance.budget.approve", "finance.invoice.write", "finance.invoice.approve", "finance.payment.write", "supplier.portal.manage",
        // NP-14 payroll. Never bundled: wage data has its own rights; the three approvals are decision authorities.
        "payroll.read", "payroll.scale.write", "payroll.scale.approve", "payroll.statement.write", "payroll.statement.approve", "payroll.expense.write", "payroll.expense.approve", "payroll.allotment.manage",
        // RAD-008-S1 remote / semi-autonomous operations: read, person events and interventions, the four-eyes profile and integration ingestion.
        "remoteops.read", "remoteops.write", "remoteops.configure", "remoteops.ingest",
    ];
    private static readonly HashSet<string> Known = new(KnownPermissions, StringComparer.Ordinal);
    public static string[] TrustedPermissions(string[]? permissions) => (permissions ?? []).Where(x => x != null && Known.Contains(x)).Distinct().ToArray();

    // SYSADMIN-01: the system administrator profile resolved against the current catalog, so a permission added by a later build reaches
    // existing system administrators without a new grant revision.
    public static readonly string[] SystemAdministratorPermissions = Poseidon.Domain.MembershipRoleBundles.SystemAdministratorPermissions(KnownPermissions);

    // Effective permissions of an admin-provisioned grant: the stored snapshot plus the current system administrator expansion.
    public static string[] GrantPermissions(ProvisionedGrant grant) => TrustedPermissions(Poseidon.Domain.MembershipRoleBundles.IsSystemAdministrator(grant.Bundles)
        ? [.. grant.Permissions, .. SystemAdministratorPermissions] : grant.Permissions);

    // Operator bootstrap: the system administrator switch counts for a Human ActorKind only.
    public static bool ConfiguredSystemAdministrator(Membership m) => m.SystemAdministrator && string.Equals(m.ActorKind, "Human", StringComparison.Ordinal);

    public static string[] ConfiguredPermissions(Membership m) =>
        TrustedPermissions(ConfiguredSystemAdministrator(m) ? [.. m.Permissions ?? [], .. SystemAdministratorPermissions] : m.Permissions);
    public TrustedActor? Resolve(ClaimsPrincipal principal)
    {
        if (Configured(principal) is not { } m) return Provisioned(principal);
        var overlay = Overlay(m);
        if (overlay is { Denied: true } || overlay?.Snapshot is { } inactive && (inactive.IdentityConflict || inactive.Status != Poseidon.Domain.MembershipStatus.Active)) return null;
        var persisted = overlay?.Snapshot;
        var roleContext = TrustedRoleContext(m.RoleReferences);
        var company = m.ActiveCompanyId is { } configuredCompany && configuredCompany != Guid.Empty ? configuredCompany : (Guid?)null;
        var grants = (m.VesselGrants ?? []).Where(g => g.VesselId != Guid.Empty).ToArray();
        if (persisted != null)
        {
            grants = grants.Where(g => persisted.VesselGrants.Any(p => p.VesselId == g.VesselId))
                .Select(g => g with { CanEdit = g.CanEdit && persisted.VesselGrants.Any(p => p.VesselId == g.VesselId && p.CanEdit) }).ToArray();
            if (roleContext != persisted.RoleContext) roleContext = null;
            if (company != persisted.ActiveCompanyId) company = null;
        }
        var impersonator = Impersonator(principal);
        return new TrustedActor(m.ActorId, m.TenantId, ConfiguredPermissions(m),
            m.TenantWideRead, m.TenantWideManage, grants) {
                RoleContext = roleContext,
                ActiveCompanyId = company,
                ImpersonatorId = impersonator,
                SystemAdministrator = impersonator == null && ConfiguredSystemAdministrator(m)
            };
    }

    // Server-stamped impersonation claim (SessionIssuer); exactly one value or none.
    public static Guid? Impersonator(ClaimsPrincipal principal)
    {
        var values = principal.FindAll(LocalIdentityClaims.Impersonator).ToArray();
        return values.Length == 1 && Guid.TryParseExact(values[0].Value, "D", out var id) && id != Guid.Empty ? id : null;
    }
}

public static class FoundationIdentity
{
    private static bool TrustedPermissionsContain(string[] permissions, string permission) => ActorResolver.TrustedPermissions(permissions).Contains(permission);

    public const string Cookie = "poseidon-session";
    public static string LocalReturn(string? value) => value != null && value.StartsWith("/app", StringComparison.Ordinal) &&
        (value.Length == 4 || value[4] is '/' or '?' or '#') && value.Length <= 512 &&
        !value.Contains('%') && !value.Contains('\\') && !value.Split('?', '#')[0].Split('/').Any(x => x is "." or "..") &&
        !value.Any(char.IsControl) ? value : "/app";

    // USER-ADMIN-02 acceptance page (the e-mailed link opens it); IDENTITY-LOCAL-01 accepts by setting a password there.
    public const string InvitationPage = "/app/accept-invitation";
    public const string SignInPage = "/app/sign-in";

    // U-03 (PO UAT 05.12.2026, B-02/B-18): a working user was signed out every ~5 minutes because the session cookie
    // expired with the ID token (Keycloak access/ID token lifespan 300 s). The ID token only proves the sign-in moment;
    // the application session is this cookie: 30 minutes idle (sliding, renewed by use) and at most 10 hours in total,
    // after which a new IdP sign-in is required. Every request still revalidates membership (MembershipSessionGate).
    public static readonly TimeSpan SessionIdleTimeout = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan SessionAbsoluteLifetime = TimeSpan.FromHours(10);
    public const string SessionStartedClaim = "poseidon_session_started";

    public static Claim SessionStarted(DateTimeOffset now) =>
        new(SessionStartedClaim, now.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture), ClaimValueTypes.Integer64);

    /// <summary>True when the session passed its absolute lifetime. A provisioned/configured session without a start claim
    /// was issued before this rule and is treated as expired, so no session outlives the cap.</summary>
    public static bool SessionPastAbsoluteLifetime(ClaimsPrincipal principal, DateTimeOffset now)
    {
        var values = principal.FindAll(SessionStartedClaim).ToArray();
        if (values.Length != 1 || !long.TryParse(values[0].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var seconds))
            return true;
        var started = DateTimeOffset.FromUnixTimeSeconds(seconds);
        return started > now.AddMinutes(1) || now - started >= SessionAbsoluteLifetime;
    }

    public static void AddFoundationIdentity(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        FictionalAppointments.Refuse(configuration, environment);
        var settings = configuration.GetSection("Authentication:Oidc").Get<FederationSettings>(o => o.ErrorOnUnknownConfiguration = true) ?? new();
        settings.ClientSecret = OperatorSecretReferences.Oidc(settings, environment);
        AppointmentOverlays.Refuse(settings);
        settings.Attach(new TenantPeopleSource(configuration, environment, new HttpContextAccessor()));
        services.AddSingleton(settings);
        services.AddSingleton<ActorResolver>();
        services.AddSingleton<MembershipStateReader>();
        services.AddSingleton<ProvisionedIdentityLocator>();
        services.AddSingleton(new InvitationIdentityReference(settings.ClientSecret));
        services.AddSingleton(new InvitationAddressFingerprint(settings.ClientSecret));
        services.AddScoped<ICurrentMembershipResolver, CurrentMembershipResolver>();
        // IDENTITY-LOCAL-01 shared core.
        services.AddSingleton<IdentityDatabase>();
        services.AddSingleton<IdentitySecrets>();
        services.AddScoped<SessionIssuer>();
        services.AddSingleton<PlatformTenancy>();
        services.AddSingleton<Poseidon.Security.PasswordHashing>();
        services.AddSingleton<LocalAccountAuthority>();
        services.AddSingleton<LocalPasswords>();
        // SEC-HARDENING-20261225 (old AUTH-M01): bounded audit writes for unattributed (anonymous) security events.
        var anonymousAudit = configuration.GetSection("SecurityAudit:Anonymous").Get<AnonymousAuditSettings>(o => o.ErrorOnUnknownConfiguration = true) ?? new();
        _ = anonymousAudit.PerNetwork; _ = anonymousAudit.Global; // out-of-range values stop startup instead of being clamped silently
        services.AddSingleton(sp => AnonymousAuditThrottle.From(anonymousAudit, environment, sp.GetRequiredService<TimeProvider>()));
        services.AddAntiforgery(o =>
        {
            o.HeaderName = "X-CSRF-TOKEN";
            o.Cookie.Name = "__Host-poseidon-csrf";
            o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            o.Cookie.SameSite = SameSiteMode.Strict;
        });
        services.AddAuthentication(o =>
        {
            o.DefaultAuthenticateScheme = Cookie;
            o.DefaultSignInScheme = Cookie;
            o.DefaultChallengeScheme = Cookie; // APIs return 401; sign-in is the POSEIDON sign-in page (/app/sign-in).
        }).AddCookie(Cookie, o =>
        {
            o.Cookie.Name = "__Host-poseidon-session";
            o.Cookie.HttpOnly = true;
            o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            o.Cookie.SameSite = SameSiteMode.Lax;
            o.ExpireTimeSpan = SessionIdleTimeout;
            o.SlidingExpiration = true; // U-03: renewed while in use; an idle tab still ends after 30 minutes.
            o.Events = new CookieAuthenticationEvents
            {
                OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; },
                OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; },
                OnValidatePrincipal = c =>
                {
                    // A provisioned session is revalidated by MembershipSessionGate against the database on every request and
                    // its server session row by UserSessionGate (IDENTITY-LOCAL-01).
                    var actors = c.HttpContext.RequestServices.GetRequiredService<ActorResolver>();
                    if (actors.Resolve(c.Principal!) == null && actors.ProvisionedIdentityFor(c.Principal!) == null ||
                        SessionPastAbsoluteLifetime(c.Principal!, c.HttpContext.UtcNow()))
                        c.RejectPrincipal();
                    return Task.CompletedTask;
                }
            };
        });
        // NP-08: the public read API key scheme, used only by the PublicApiRead policy (never a default scheme, never a session).
        services.AddAuthentication().AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, PublicApiKeyAuthenticationHandler>(PublicApiAuthentication.Scheme, _ => { });
        services.AddAuthorizationBuilder().AddPolicy("AuditRead", policy => policy.RequireAuthenticatedUser()
            .RequireAssertion(c => c.Resource is HttpContext http && http.RequestServices.GetRequiredService<ActorResolver>()
                .Resolve(c.User)?.CanReadAudit == true)).AddPolicy("RegulatoryDraftRead", policy => policy.RequireAuthenticatedUser()
            .RequireAssertion(c => c.Resource is HttpContext http && http.RequestServices.GetRequiredService<ActorResolver>()
                .Resolve(c.User)?.CanReadRegulatory == true))
            .AddPolicy("DirectoryRead", policy => policy.RequireAuthenticatedUser()
            .RequireAssertion(c => c.Resource is HttpContext http && http.RequestServices.GetRequiredService<ActorResolver>()
                .Resolve(c.User)?.CanRead == true))
            .AddPolicy(PublicApiAuthentication.Policy, policy => policy.AddAuthenticationSchemes(PublicApiAuthentication.Scheme).RequireAuthenticatedUser()
                .RequireClaim(PublicApiAuthentication.KeyClaim))
            .AddPolicy("DirectoryWrite", policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(c => c.Resource is HttpContext http && http.RequestServices.GetRequiredService<ActorResolver>()
                    .Resolve(c.User)?.Permissions.Contains("directory.write") == true));
    }
}
