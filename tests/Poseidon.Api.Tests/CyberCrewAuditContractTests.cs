using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// OPEN-CYBER-CREW critical writes: each row of the seven new S1 operations must pass the unchanged CriticalWriteCoverageCapture.BeforeAfter rule, and
// no text of a case, a measure or a plan reaches the audit. Projection-only; the real observation needs OpenCyberCrewApiTests (PostgreSQL).
[Trait("Requirement", "OPEN-CYBER-CREW")]
public sealed class CyberCrewAuditContractTests
{
    private static readonly Guid Tenant = Guid.NewGuid(), Vessel = Guid.NewGuid(), Record = Guid.NewGuid();

    private static void Check<T>(T entity, string command, Action<T>? change = null) where T : class
    {
        var options = new DbContextOptionsBuilder<PoseidonDbContext>(); options.UseNpgsql(_ => { });
        using var db = new PoseidonDbContext(options.Options, Tenant, new("synthetic-projection", "System", "synthetic-projection"));
        var entry = db.Entry((object)entity); entry.State = change == null ? EntityState.Added : EntityState.Unchanged;
        if (change != null) { change(entity); entry.DetectChanges(); Assert.Equal(EntityState.Modified, entry.State); }
        var reason = S1SecurityContract.Operations.Single(o => o.OperationId == command).ReasonCode!;
        var type = typeof(PoseidonDbContext).Assembly.GetType("Poseidon.Persistence.AuditMetadata", throwOnError: true)!;
        var projection = type.GetMethod("From", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [entry, null, new AuditCommandContext(command, reason), true])!;
        TValue? get<TValue>(string name) => (TValue?)type.GetProperty(name)!.GetValue(projection);
        var row = new AuditEvent
        {
            Id = Guid.NewGuid(), TenantId = Tenant, ActorId = "synthetic", ActorType = "User", Action = entry.State.ToString(), EntityType = entry.Metadata.ClrType.Name, EntityId = "synthetic",
            CorrelationId = "synthetic-cyber-crew-correlation", ResourceId = get<Guid?>("ResourceId"), VesselId = get<Guid?>("VesselId"), BeforeVersion = change == null ? null : (uint?)entry.Property("Version").OriginalValue,
            BeforeRevision = get<long?>("BeforeRevision"), AfterRevision = get<long?>("AfterRevision"), ChangeSummary = get<string>("Summary")
        };
        using var summary = JsonDocument.Parse(row.ChangeSummary!);
        var fields = summary.RootElement.EnumerateArray().ToDictionary(x => x.GetProperty("field").GetString()!, x => x.Clone(), StringComparer.Ordinal);
        Assert.Equal((Vessel, Record), (row.VesselId, row.ResourceId)); Assert.Equal("Vessel", fields["ScopeKind"].GetProperty("after").GetString());
        Assert.DoesNotContain("FICTIONAL", row.ChangeSummary, StringComparison.Ordinal);
        Assert.True(CriticalWriteCoverageCapture.BeforeAfter(row, new HashSet<(string, Guid, Guid?)>(), fields), $"{command} {row.EntityType}");
    }

    [Fact]
    public void Case_step_rows_prove_before_and_after_and_withhold_their_text()
    {
        Check(new CyberIncident { TenantId = Tenant, VesselId = Vessel, Id = Record, CaseNo = "CYB-1", State = "MONITORING", Revision = 5, Version = 17 }, "CyberIncidentStep", x => { x.State = "CLOSURE_REVIEW"; x.PrivacyImpact = "CONFIRMED"; x.Revision = 6; });
        Check(new CyberRevision { TenantId = Tenant, VesselId = Vessel, Kind = CyberIncidentPolicy.Kind, RecordId = Record, Revision = 6, State = "CLOSURE_REVIEW", Action = "REQUEST_CLOSURE", ContentJson = "{\"summary\":\"FICTIONAL\"}", Reason = "FICTIONAL reason",
            RuleId = Guid.NewGuid(), RuleRevision = 1, AnswersJson = "FICTIONAL", DetailJson = "FICTIONAL", ActorId = Guid.NewGuid() }, "CyberIncidentStep");
    }

    [Fact]
    public void Containment_rows_prove_before_and_after_and_withhold_their_text()
    {
        static CyberContainment row(string state) => new() { TenantId = Tenant, VesselId = Vessel, Id = Record, IncidentId = Guid.NewGuid(), Rationale = "FICTIONAL rationale", State = state, Revision = 1, Version = 17 };
        Check(row("SUBMITTED"), "CyberOtAuthorize", x => { x.OtAuthorizedBy = Guid.NewGuid(); x.OtReason = "FICTIONAL reason"; x.OtAnswersJson = "FICTIONAL"; x.OtRuleId = Guid.NewGuid(); x.Revision = 2; });
        Check(row("AUTHORIZED"), "CyberContainmentEffect", x => { x.State = "CARRIED_OUT"; x.PerformedBy = Guid.NewGuid(); x.EffectState = "OBSERVED"; x.EffectNote = "FICTIONAL note"; x.Revision = 3; });
    }

    [Fact]
    public void Restore_test_rows_prove_before_and_after_and_withhold_their_text()
    {
        static CyberRestoreTest row() => new() { TenantId = Tenant, VesselId = Vessel, Id = Record, AssetId = Guid.NewGuid(), ContentJson = "{\"summary\":\"FICTIONAL\"}", ActorId = Guid.NewGuid(), Revision = 1, Version = 17 };
        Check(row(), "CyberRestoreTestRecord"); Check(row(), "CyberRestoreTestReview", x => { x.State = "VERIFIED"; x.VerifiedBy = Guid.NewGuid(); x.VerifyReason = "FICTIONAL reason"; x.Revision = 2; });
    }

    [Theory]
    [InlineData("CrewRotationPlanApprove", "SUBMITTED", "APPROVED", "APPROVE")]
    [InlineData("CrewRotationPlanApply", "APPROVED", "APPLIED", "APPLY")]
    public void Rotation_rows_prove_before_and_after_and_withhold_their_text(string command, string from, string to, string action)
    {
        Check(new CrewRotationPlan { TenantId = Tenant, VesselId = Vessel, Id = Record, PersonId = Guid.NewGuid(), Notes = "FICTIONAL note", State = from, Revision = 2, Version = 17 }, command, x => { x.State = to; x.StateReason = "FICTIONAL reason"; x.AssignmentId = Guid.NewGuid(); x.Revision = 3; });
        Check(new CrewRotationPlanRevision { TenantId = Tenant, VesselId = Vessel, PlanId = Record, Revision = 3, Action = action, State = to, Notes = "FICTIONAL note", Reason = "FICTIONAL reason", AnswersJson = "FICTIONAL", SourcesJson = "FICTIONAL", ActorId = Guid.NewGuid() }, command);
    }
}
