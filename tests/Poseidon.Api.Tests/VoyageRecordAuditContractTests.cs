using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// SCREENS-VOYAGE critical writes: each row of the seven S1 operations must pass the unchanged CriticalWriteCoverageCapture.BeforeAfter rule.
// Projection-only EF tracking; the real observation needs the HTTP tests in VoyageRecordTests (PostgreSQL).
[Trait("Requirement", "SCREENS-VOYAGE")]
public sealed class VoyageRecordAuditContractTests
{
    private static readonly Guid Tenant = Guid.NewGuid(), Vessel = Guid.NewGuid(), Record = Guid.NewGuid();

    private static string Check(object entity, string command, Action<object>? change = null)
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
            CorrelationId = "synthetic-voyage-correlation", ResourceId = get<Guid?>("ResourceId"), VesselId = get<Guid?>("VesselId"), BeforeVersion = change == null ? null : (uint?)entry.Property("Version").OriginalValue,
            BeforeRevision = get<long?>("BeforeRevision"), AfterRevision = get<long?>("AfterRevision"), ChangeSummary = get<string>("Summary")
        };
        using var summary = JsonDocument.Parse(row.ChangeSummary!);
        var fields = summary.RootElement.EnumerateArray().ToDictionary(x => x.GetProperty("field").GetString()!, x => x.Clone(), StringComparer.Ordinal);
        Assert.Equal(Vessel, row.VesselId); Assert.Equal("Vessel", fields["ScopeKind"].GetProperty("after").GetString());
        Assert.DoesNotContain("FICTIONAL", row.ChangeSummary, StringComparison.Ordinal);
        Assert.True(CriticalWriteCoverageCapture.BeforeAfter(row, new HashSet<(string, Guid, Guid?)>(), fields), $"{command} {row.EntityType}");
        return row.EntityType;
    }

    [Theory]
    [InlineData("WatchHandoverSave", "DRAFT", "SAVE")]
    [InlineData("WatchHandoverState", "ACCEPTED", "ACCEPT")]
    public void Handover_rows_prove_before_and_after(string command, string state, string action)
    {
        WatchHandover head() => new() { TenantId = Tenant, VesselId = Vessel, Id = Record, Revision = 2, Version = 17, State = "OFFERED" };
        Check(head(), command);
        Check(head(), command, x => { var h = (WatchHandover)x; h.State = state; h.Revision = 3; });
        Check(new WatchHandoverRevision { TenantId = Tenant, VesselId = Vessel, HandoverId = Record, Revision = 3, State = state, Action = action, StandingOrders = "FICTIONAL orders", Reason = "FICTIONAL reason", ActorId = Guid.NewGuid() }, command);
    }

    [Theory]
    [InlineData("VoyageSave", "DRAFT", "SAVE")]
    [InlineData("VoyageState", "PLANNED", "PLAN")]
    [InlineData("VoyageActualRecord", "PLANNED", "DEPARTURE")]
    [InlineData("VoyageClose", "CLOSED", "CLOSE")]
    public void Voyage_rows_prove_before_and_after(string command, string state, string action)
    {
        Voyage head() => new() { TenantId = Tenant, VesselId = Vessel, Id = Record, Code = "FICTIONAL-V1", Revision = 2, Version = 17 };
        Check(head(), command);
        Check(head(), command, x => { var v = (Voyage)x; v.State = state; v.Revision = 3; v.ActualDepartureAt = DateTimeOffset.UnixEpoch; });
        Check(new VoyageRevision { TenantId = Tenant, VesselId = Vessel, VoyageId = Record, Revision = 3, State = state, Action = action, Code = "FICTIONAL-V1", FromPort = "FICTIONAL port", ActorId = Guid.NewGuid() }, command);
    }

    [Fact]
    public void Port_call_rows_prove_before_and_after()
    {
        VoyagePortCall head() => new() { TenantId = Tenant, VesselId = Vessel, Id = Guid.NewGuid(), VoyageId = Record, Revision = 1, Version = 17, Sequence = 1, PortListId = Guid.NewGuid(), PortCode = "FIC-NORTH", Terminal = "FICTIONAL terminal" };
        Check(head(), "VoyagePortCallSave"); Check(head(), "VoyagePortCallSave", x => { var p = (VoyagePortCall)x; p.Revision = 2; p.Withdrawn = true; });
        Check(new VoyagePortCallRevision { TenantId = Tenant, VesselId = Vessel, PortCallId = Guid.NewGuid(), VoyageId = Record, Revision = 2, Sequence = 1, PortListId = Guid.NewGuid(), PortCode = "FIC-NORTH", Notes = "FICTIONAL note", Reason = "FICTIONAL reason", ActorId = Guid.NewGuid() }, "VoyagePortCallSave");
    }

    [Fact]
    public void A_closure_row_proves_before_and_after() =>
        Check(new VoyageClosure { TenantId = Tenant, VesselId = Vessel, VoyageId = Record, Revision = 3, RuleId = Guid.NewGuid(), RuleRevision = 1, AnswersJson = "FICTIONAL", ActorId = Guid.NewGuid() }, "VoyageClose");

    [Fact]
    public void Arrival_rows_prove_before_and_after()
    {
        Check(new ArrivalAssessment { TenantId = Tenant, VesselId = Vessel, Id = Guid.NewGuid(), VoyageId = Record, VoyageRevision = 3, Sequence = 1, State = "REVIEW_REQUIRED", Mode = "CURRENT" }, "ArrivalAssessmentRecord");
        foreach (var decision in ArrivalAssessmentPolicy.Decisions)
            Check(new ArrivalDecision { TenantId = Tenant, VesselId = Vessel, Id = Guid.NewGuid(), VoyageId = Record, AssessmentId = Guid.NewGuid(), Sequence = 1, Decision = decision, Duty = "Master", Reason = "FICTIONAL reason" }, "ArrivalDecisionRecord");
    }
}
