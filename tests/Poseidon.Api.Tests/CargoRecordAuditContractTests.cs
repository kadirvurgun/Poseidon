using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// SCREENS-CARGO critical writes: each row of the six S1 operations must pass the unchanged CriticalWriteCoverageCapture.BeforeAfter rule.
// Projection-only EF tracking; the real observation needs the HTTP tests in CargoRecordTests (PostgreSQL).
[Trait("Requirement", "SCREENS-CARGO")]
public sealed class CargoRecordAuditContractTests
{
    private static readonly Guid Tenant = Guid.NewGuid(), Vessel = Guid.NewGuid(), Record = Guid.NewGuid();

    private static void Check(object entity, string command, Action<object>? change = null)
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
            CorrelationId = "synthetic-cargo-correlation", ResourceId = get<Guid?>("ResourceId"), VesselId = get<Guid?>("VesselId"), BeforeVersion = change == null ? null : (uint?)entry.Property("Version").OriginalValue,
            BeforeRevision = get<long?>("BeforeRevision"), AfterRevision = get<long?>("AfterRevision"), ChangeSummary = get<string>("Summary")
        };
        using var summary = JsonDocument.Parse(row.ChangeSummary!);
        var fields = summary.RootElement.EnumerateArray().ToDictionary(x => x.GetProperty("field").GetString()!, x => x.Clone(), StringComparer.Ordinal);
        Assert.Equal((Vessel, Record), (row.VesselId, row.ResourceId)); Assert.Equal("Vessel", fields["ScopeKind"].GetProperty("after").GetString());
        Assert.DoesNotContain("FICTIONAL", row.ChangeSummary, StringComparison.Ordinal);
        Assert.True(CriticalWriteCoverageCapture.BeforeAfter(row, new HashSet<(string, Guid, Guid?)>(), fields), $"{command} {row.EntityType}");
    }

    [Theory]
    [InlineData("CargoCaseSave", "DRAFT", "SAVE")]
    [InlineData("CargoCaseState", "SUBMITTED", "SUBMIT")]
    [InlineData("CargoRetractionReview", "RETRACTED", "ACCEPT_RETRACTION")]
    [InlineData("CargoClassificationReview", "SUBMITTED", "REVIEW_CLASSIFICATION")]
    [InlineData("CargoObservationRecord", "SUBMITTED", "OBSERVE")]
    [InlineData("CargoObservationReview", "SUBMITTED", "REVIEW_OBSERVATION")]
    public void Head_and_history_rows_prove_before_and_after(string command, string state, string action)
    {
        CargoCase head() => new() { TenantId = Tenant, VesselId = Vessel, Id = Record, Code = "FICTIONAL-C1", Name = "FICTIONAL", Revision = 2, Version = 17 };
        Check(head(), command); Check(head(), command, x => { var c = (CargoCase)x; c.State = state; c.Revision = 3; });
        Check(new CargoCaseRevision { TenantId = Tenant, VesselId = Vessel, CaseId = Record, Revision = 3, State = state, Action = action, ContentJson = "{\"cargoName\":\"FICTIONAL\"}", Reason = "FICTIONAL reason", ActorId = Guid.NewGuid() }, command);
    }

    [Fact]
    public void Observation_and_review_rows_withhold_their_text()
    {
        Check(new CargoObservation { TenantId = Tenant, VesselId = Vessel, Id = Guid.NewGuid(), CaseId = Record, VersionNo = 1, Revision = 3, Description = "FICTIONAL description", ActorId = Guid.NewGuid() }, "CargoObservationRecord");
        Check(new CargoReview { TenantId = Tenant, VesselId = Vessel, CaseId = Record, VersionNo = 1, Revision = 3, Result = CargoClassificationPolicy.Rejected, Reason = "FICTIONAL reason", ActorId = Guid.NewGuid() }, "CargoClassificationReview");
        Check(new CargoReview { TenantId = Tenant, VesselId = Vessel, CaseId = Record, VersionNo = 1, Revision = 3, Result = CargoClassificationPolicy.Verified, Reason = "FICTIONAL reason", ActorId = Guid.NewGuid(), RuleId = Guid.NewGuid(), RuleRevision = 2, AnswersJson = "[{\"note\":\"FICTIONAL note\"}]" }, "CargoClassificationReview");
        Check(new CargoReview { TenantId = Tenant, VesselId = Vessel, CaseId = Record, VersionNo = 1, Revision = 3, ObservationId = Guid.NewGuid(), Result = CargoObservationPolicy.Fail, Reason = "FICTIONAL reason", ActorId = Guid.NewGuid() }, "CargoObservationReview");
    }
}
