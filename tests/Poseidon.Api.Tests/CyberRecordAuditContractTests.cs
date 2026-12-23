using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// SCREENS-CYBER critical writes: each row of the eleven S1 operations must pass the unchanged CriticalWriteCoverageCapture.BeforeAfter rule.
// Projection-only EF tracking; the real observation needs the HTTP tests in CyberRecordTests (PostgreSQL).
[Trait("Requirement", "SCREENS-CYBER")]
public sealed class CyberRecordAuditContractTests
{
    private static readonly Guid Tenant = Guid.NewGuid(), Vessel = Guid.NewGuid(), Record = Guid.NewGuid();

    private static void Check(object entity, string command, Action<object>? change = null, bool tenant = false)
    {
        var options = new DbContextOptionsBuilder<PoseidonDbContext>(); options.UseNpgsql(_ => { });
        using var db = new PoseidonDbContext(options.Options, Tenant, new("synthetic-projection", "System", "synthetic-projection"));
        var entry = db.Entry(entity); entry.State = change == null ? EntityState.Added : EntityState.Unchanged;
        if (change != null) { change(entity); entry.DetectChanges(); Assert.Equal(EntityState.Modified, entry.State); }
        var reason = S1SecurityContract.Operations.Single(o => o.OperationId == command).ReasonCode!;
        var type = typeof(PoseidonDbContext).Assembly.GetType("Poseidon.Persistence.AuditMetadata", throwOnError: true)!;
        var projection = type.GetMethod("From", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [entry, null, new AuditCommandContext(command, reason), true])!;
        T? get<T>(string name) => (T?)type.GetProperty(name)!.GetValue(projection);
        var row = new AuditEvent
        {
            Id = Guid.NewGuid(), TenantId = Tenant, ActorId = "synthetic", ActorType = "User", Action = entry.State.ToString(), EntityType = entry.Metadata.ClrType.Name, EntityId = "synthetic",
            CorrelationId = "synthetic-cyber-correlation", ResourceId = get<Guid?>("ResourceId"), VesselId = get<Guid?>("VesselId"), BeforeVersion = change == null ? null : (uint?)entry.Property("Version").OriginalValue,
            BeforeRevision = get<long?>("BeforeRevision"), AfterRevision = get<long?>("AfterRevision"), ChangeSummary = get<string>("Summary")
        };
        using var summary = JsonDocument.Parse(row.ChangeSummary!);
        var fields = summary.RootElement.EnumerateArray().ToDictionary(x => x.GetProperty("field").GetString()!, x => x.Clone(), StringComparer.Ordinal);
        Assert.Equal(tenant ? null : Vessel, row.VesselId); Assert.Equal(tenant ? "Tenant" : "Vessel", fields["ScopeKind"].GetProperty("after").GetString());
        Assert.DoesNotContain("FICTIONAL", row.ChangeSummary, StringComparison.Ordinal);
        Assert.True(CriticalWriteCoverageCapture.BeforeAfter(row, new HashSet<(string, Guid, Guid?)>(), fields), $"{command} {row.EntityType}");
    }
    private static CyberRevision Step(string kind, string state, string action, bool tenant = false) => new() { TenantId = Tenant, VesselId = tenant ? null : Vessel, Kind = kind, RecordId = Record, Revision = 3, State = state, Action = action,
        ContentJson = "{\"name\":\"FICTIONAL\"}", Reason = "FICTIONAL reason", ActorId = Guid.NewGuid() };

    [Theory]
    [InlineData("CyberAssetSave", "DECLARED", "SAVE", false)]
    [InlineData("CyberAssetState", "RETIRED", "RETIRE", false)]
    [InlineData("CyberCompanyAssetSave", "DECLARED", "SAVE", true)]
    [InlineData("CyberCompanyAssetState", "RETIRED", "RETIRE", true)]
    public void Inventory_rows_prove_before_and_after(string command, string state, string action, bool tenant)
    {
        CyberAsset head() => new() { TenantId = Tenant, VesselId = tenant ? null : Vessel, CompanyId = tenant ? Guid.NewGuid() : null, Id = Record, Code = "FICTIONAL-A", Name = "FICTIONAL", Revision = 2, Version = 17 };
        Check(head(), command, tenant: tenant); Check(head(), command, x => { var a = (CyberAsset)x; a.State = state; a.ItOt = "OT"; a.Revision = 3; }, tenant); Check(Step("ASSET", state, action, tenant), command, tenant: tenant);
    }

    [Fact]
    [Trait("Requirement", "RAD-005")]
    public void Inventory_device_class_and_connection_state_are_closed_audit_values()
    {
        CyberAsset head() => new() { TenantId = Tenant, VesselId = Vessel, Id = Record, Code = "FICTIONAL-SW", Name = "FICTIONAL", Revision = 2, Version = 17, DeviceClass = "NETWORK_DEVICE", ConnectionState = "CONNECTED",
            LastVerifiedOn = new DateOnly(2026, 12, 1) };
        Check(head(), "CyberAssetSave");
        Check(head(), "CyberAssetSave", x => { var a = (CyberAsset)x; a.DeviceClass = "SATELLITE_TERMINAL"; a.ConnectionState = null; a.Revision = 3; });
    }

    [Theory]
    [InlineData("CyberControlSave", "DRAFT", "SAVE")]
    [InlineData("CyberControlState", "IN_REVIEW", "SUBMIT")]
    [InlineData("CyberControlReview", "APPROVED", "APPROVE")]
    public void Control_rows_prove_before_and_after(string command, string state, string action)
    {
        CyberControl head() => new() { TenantId = Tenant, VesselId = Vessel, Id = Record, Code = "FICTIONAL-C", Title = "FICTIONAL", Revision = 2, Version = 17 };
        Check(head(), command); Check(head(), command, x => { var c = (CyberControl)x; c.State = state; c.Revision = 3; c.ReviewedRevision = 3; }); Check(Step("CONTROL", state, action), command);
    }

    [Theory]
    [InlineData("CyberIncidentSave", "REPORTED", "CORRECT")]
    [InlineData("CyberIncidentDecision", "TRIAGED", "TRIAGE")]
    [InlineData("CyberContainmentPropose", "CONTAINMENT_COORDINATION", "PROPOSE_CONTAINMENT")]
    public void Case_rows_prove_before_and_after(string command, string state, string action)
    {
        CyberIncident head() => new() { TenantId = Tenant, VesselId = Vessel, Id = Record, CaseNo = "FICTIONAL-1", State = "TRIAGED", Revision = 2, Version = 17 };
        Check(head(), command); Check(head(), command, x => { var c = (CyberIncident)x; c.State = state; c.Revision = 3; }); Check(Step("INCIDENT", state, action), command);
    }

    [Fact]
    public void Containment_rows_prove_before_and_after()
    {
        CyberContainment row() => new() { TenantId = Tenant, VesselId = Vessel, Id = Record, IncidentId = Guid.NewGuid(), Rationale = "FICTIONAL rationale", ProposedBy = Guid.NewGuid(), Version = 17 };
        Check(row(), "CyberContainmentPropose"); Check(row(), "CyberContainmentReview", x => { var c = (CyberContainment)x; c.State = "RETURNED"; c.Revision = 2; c.DecidedBy = Guid.NewGuid(); c.DecisionReason = "FICTIONAL reason"; });
    }
}
