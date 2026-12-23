using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// CI run 50812385287 (commit eb9f2f22) gate regression: AUDIT_BEFORE_AFTER_UNPROVEN on WageScaleSave, PurchaseRequisitionSave and PurchaseOrderSave
// (a second save edits or removes earlier lines), CrewAppraisalTrainingPlan and RiskStarterCopy. Every row is run through the unchanged
// CriticalWriteCoverageCapture.BeforeAfter rule. Projection-only EF tracking: no connection opens, no SaveChanges.
[Trait("Requirement", "NP-14")]
[Trait("Requirement", "NP-03")]
public sealed class NozzleLineAuditBeforeAfterTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Vessel = Guid.NewGuid();
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
    private const string Correlation = "synthetic-nozzle-line-correlation";

    private static PoseidonDbContext Db()
    {
        var options = new DbContextOptionsBuilder<PoseidonDbContext>();
        options.UseNpgsql(_ => { });
        return new PoseidonDbContext(options.Options, Tenant, new("synthetic-projection", "System", "synthetic-projection"));
    }

    // Mirrors the audited SaveChanges row construction. No receipt-version proof is offered: each row stands on its own
    // revision or closed binding/state, as the gate requires of a Modified or Deleted business row.
    private static (AuditEvent Row, Dictionary<string, JsonElement> Fields) Row(EntityEntry entry, string command)
    {
        var type = typeof(PoseidonDbContext).Assembly.GetType("Poseidon.Persistence.AuditMetadata", throwOnError: true)!;
        var projection = type.GetMethod("From", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [entry, null, new AuditCommandContext(command, "PREPARATION_COMMAND"), true])!;
        T? Get<T>(string name) => (T?)type.GetProperty(name)!.GetValue(projection);
        var row = new AuditEvent
        {
            Id = Guid.NewGuid(), TenantId = Tenant, ActorId = "synthetic", ActorType = "User", Action = entry.State.ToString(),
            EntityType = entry.Metadata.ClrType.Name, EntityId = "synthetic", CorrelationId = Correlation,
            ResourceId = Get<Guid?>("ResourceId"), VesselId = Get<Guid?>("VesselId"),
            BeforeVersion = entry.State == EntityState.Modified && entry.Metadata.FindProperty("Version") != null ? (uint?)entry.Property("Version").OriginalValue : null,
            BeforeRevision = Get<long?>("BeforeRevision"), AfterRevision = Get<long?>("AfterRevision"), ChangeSummary = Get<string>("Summary")
        };
        Assert.True(row.ChangeSummary!.Length <= 2048);
        Assert.NotNull(row.ResourceId);
        using var summary = JsonDocument.Parse(row.ChangeSummary);
        return (row, summary.RootElement.EnumerateArray().ToDictionary(x => x.GetProperty("field").GetString()!, x => x.Clone(), StringComparer.Ordinal));
    }

    private static bool Proven(EntityEntry entry, string command)
    {
        var (row, fields) = Row(entry, command);
        return CriticalWriteCoverageCapture.BeforeAfter(row, new HashSet<(string, Guid, Guid?)>(), fields);
    }

    private static EntityEntry Added(PoseidonDbContext db, object entity) { var e = db.Entry(entity); e.State = EntityState.Added; return e; }

    [Fact]
    public void An_edited_or_removed_wage_scale_or_purchase_line_keeps_the_owner_binding_on_both_sides()
    {
        using var db = Db();
        var scale = new WageScale { TenantId = Tenant, Id = Guid.NewGuid(), SeriesId = Guid.NewGuid(), VesselId = Vessel, Title = "FICTIONAL", Currency = "USD", SavedAt = T0 };
        db.Attach(scale);
        Assert.True(Proven(Added(db, new WageScaleLine { TenantId = Tenant, ScaleId = scale.Id, LineNo = 1, Rank = "R", Component = "BASIC", MonthlyAmount = 1 }), "WageScaleSave"));
        var edited = db.Attach(new WageScaleLine { TenantId = Tenant, ScaleId = scale.Id, LineNo = 2, Rank = "R", Component = "BASIC", MonthlyAmount = 1 });
        edited.Entity.MonthlyAmount = 2; edited.DetectChanges(); Assert.Equal(EntityState.Modified, edited.State);
        Assert.True(Proven(edited, "WageScaleSave"));
        var removed = db.Attach(new WageScaleLine { TenantId = Tenant, ScaleId = scale.Id, LineNo = 3, Rank = "R", Component = "BASIC", MonthlyAmount = 1 }); removed.State = EntityState.Deleted;
        var (row, fields) = Row(removed, "WageScaleSave");
        Assert.Equal("OwnerReference", fields["Binding"].GetProperty("before").GetString());
        Assert.True(CriticalWriteCoverageCapture.BeforeAfter(row, new HashSet<(string, Guid, Guid?)>(), fields));
        var requisition = new PurchaseRequisition { TenantId = Tenant, Id = Guid.NewGuid(), VesselId = Vessel };
        db.Attach(requisition);
        var line = db.Attach(new PurchaseRequisitionLine { TenantId = Tenant, RequisitionId = requisition.Id, LineNo = 1 }); line.State = EntityState.Deleted;
        Assert.True(Proven(line, "PurchaseRequisitionSave"));
    }

    [Fact]
    public void A_training_plan_link_of_an_appraisal_and_a_starter_copy_are_proven()
    {
        using var db = Db();
        var training = new CrewAppraisalTraining { TenantId = Tenant, VesselId = Vessel, AppraisalId = Guid.NewGuid(), NeedId = Guid.NewGuid(), ItemId = Guid.NewGuid(), ActorId = Guid.NewGuid(), SavedAt = T0 };
        Assert.True(Proven(Added(db, training), "CrewAppraisalTrainingPlan"));
        var gone = db.Attach(new CrewAppraisalTraining { TenantId = Tenant, VesselId = Vessel, AppraisalId = Guid.NewGuid(), NeedId = Guid.NewGuid(), ItemId = Guid.NewGuid(), ActorId = Guid.NewGuid(), SavedAt = T0 });
        gone.State = EntityState.Deleted; Assert.True(Proven(gone, "CrewAppraisalTrainingPlan"));
        var copy = new RiskStarterCopy { TenantId = Tenant, Id = Guid.NewGuid(), StarterCode = RiskStarterCatalog.All.First().Code, StarterVersion = "1", TargetKind = RiskStarterCatalog.Method, TargetId = Guid.NewGuid(), ActorId = Guid.NewGuid() };
        Assert.True(Proven(Added(db, copy), "RiskStarterCopy"));
    }
}
