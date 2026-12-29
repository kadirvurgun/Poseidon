using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// SEC-HARDENING 25.12.2026 (05-safety-authz): business-rule authorization of operations and HSE decisions.
// A safety decision needs a vessel EDIT grant (not only a readable vessel) and a human membership; tenant-global
// configuration needs tenant-wide manage; a critical maintenance postponement rests only on a risk review tied to
// the request. Unit level (no database); the HTTP paths are covered by SafetyAuthzHardeningApiTests (PostgreSQL, CI).
// AUTHORED; execution DEFERRED to CI.
public sealed class SafetyAuthzHardeningTests
{
    private static readonly Guid Tenant = Guid.NewGuid(), Vessel = Guid.NewGuid();
    private static readonly string[] Permissions = ["directory.read", "directory.write", "hse.risk.read", "hse.risk.approve", "hse.risk.acknowledge",
        "drydock.read", "drydock.write", "drydock.verify", "assurance.inspection.read", "assurance.mapping.write",
        MocPolicy.ReadPermission, MocPolicy.ApprovePermission, MocPolicy.VerifyPermission, PermitToWorkPolicy.ReadPermission, PermitToWorkPolicy.IsolationVerifyPermission];

    private static (HttpContext Http, TrustedActor Actor) Context(string kind, bool edit, bool manage = false)
    {
        var actor = new TrustedActor(Guid.NewGuid(), Tenant, Permissions, true, manage, [new(Vessel, edit)]) { RoleContext = Guid.NewGuid().ToString("D") };
        var settings = new FederationSettings
        {
            Memberships = [new Membership("https://idp.invalid", "fictional-" + Guid.NewGuid().ToString("N"), actor.Id, Tenant, Permissions) { ActorKind = kind }]
        };
        return (new DefaultHttpContext { RequestServices = new ServiceCollection().AddSingleton(settings).BuildServiceProvider() }, actor);
    }

    [Fact]
    [Trait("Requirement", "SEC-HARDENING-G3-F1")]
    public void Risk_approval_needs_a_vessel_edit_grant_and_acknowledgement_a_human()
    {
        var (h, editor) = Context("Human", edit: true);
        Assert.True(RiskAssessmentEndpoints.CanApproveOn(h, editor, Vessel));
        Assert.False(RiskAssessmentEndpoints.CanApproveOn(h, editor, Guid.NewGuid()));
        var (hr, reader) = Context("Human", edit: false);
        Assert.True(RiskAssessmentEndpoints.CanApprove(hr, reader));
        Assert.False(RiskAssessmentEndpoints.CanApproveOn(hr, reader, Vessel));
        // A participant attests on a read grant; only a human does.
        Assert.True(RiskAssessmentEndpoints.CanAcknowledgeAs(hr, reader));
        foreach (var kind in new[] { "AI", "Service", "Unspecified", "human" })
        {
            var (hk, ak) = Context(kind, edit: true);
            Assert.False(RiskAssessmentEndpoints.CanAcknowledgeAs(hk, ak), kind);
            Assert.False(RiskAssessmentEndpoints.CanApproveOn(hk, ak, Vessel), kind);
        }
    }

    [Fact]
    [Trait("Requirement", "SEC-HARDENING-G2-01")]
    public void Drydock_verification_needs_a_vessel_edit_grant()
    {
        var (_, editor) = Context("Human", edit: true);
        var (_, reader) = Context("Human", edit: false);
        Assert.True(DrydockEndpoints.CanVerify(editor, Vessel));
        Assert.True(DrydockEndpoints.CanVerify(reader));
        Assert.False(DrydockEndpoints.CanVerify(reader, Vessel));
        Assert.False(DrydockEndpoints.CanVerify(editor, Guid.NewGuid()));
    }

    [Fact]
    [Trait("Requirement", "SEC-HARDENING-G2-02")]
    public void Assurance_import_mapping_is_tenant_global_and_needs_tenant_wide_manage()
    {
        Assert.False(AssuranceAccess.MappingWriter(Context("Human", edit: true).Actor));
        Assert.True(AssuranceAccess.MappingWriter(Context("Human", edit: true, manage: true).Actor));
    }

    [Fact]
    [Trait("Requirement", "SEC-HARDENING-HSE-NEW")]
    public void Change_decisions_and_isolation_verification_need_a_vessel_edit_grant()
    {
        var (_, editor) = Context("Human", edit: true);
        var (_, reader) = Context("Human", edit: false);
        var verify = MocPolicy.VerifyActions.First();
        var decide = MocPolicy.Actions.First(x => !MocPolicy.ImplementActions.Contains(x) && !MocPolicy.VerifyActions.Contains(x));
        foreach (var action in new[] { verify, decide })
        {
            Assert.True(MocEndpoints.CanStep(editor, Vessel, action), action);
            Assert.False(MocEndpoints.CanStep(reader, Vessel, action), action);
        }
        Assert.True(MocEndpoints.CanApprove(reader)); // the role alone is still shown in lists; the step needs the edit grant
        Assert.True(PermitToWorkEndpoints.CanVerifyIsolationOn(editor, Vessel));
        Assert.False(PermitToWorkEndpoints.CanVerifyIsolationOn(reader, Vessel));
    }

    [Fact]
    [Trait("Requirement", "SEC-HARDENING-G2-05")]
    public void Postponement_risk_review_must_link_the_request_work_order_or_one_of_its_defects()
    {
        Guid wo = Guid.NewGuid(), defect = Guid.NewGuid();
        Assert.True(MaintenancePostponementEndpoints.RiskTiedToRequest([new("WorkOrder", wo, 1)], wo, []));
        Assert.True(MaintenancePostponementEndpoints.RiskTiedToRequest([new("TugJob", Guid.NewGuid(), 1), new("Defect", defect, 2)], null, [defect]));
        // An unrelated approved assessment never unlocks the request.
        Assert.False(MaintenancePostponementEndpoints.RiskTiedToRequest([new("WorkOrder", Guid.NewGuid(), 1), new("Defect", Guid.NewGuid(), 1)], wo, [defect]));
        Assert.False(MaintenancePostponementEndpoints.RiskTiedToRequest([new("Evidence", wo, 1), new("OperationalEvent", defect, 1)], wo, [defect]));
        // Nothing to tie to: fail closed.
        Assert.False(MaintenancePostponementEndpoints.RiskTiedToRequest([], null, []));
        Assert.False(MaintenancePostponementEndpoints.RiskTiedToRequest([new("WorkOrder", wo, 1)], null, []));
    }
}
