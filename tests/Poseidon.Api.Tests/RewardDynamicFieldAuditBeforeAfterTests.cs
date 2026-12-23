using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// CI run 47842647747 (commit 891ebf11) gate regression: AUDIT_BEFORE_AFTER_UNPROVEN on RewardAwardCommand
// (RewardApiTests.cs:204, budget/stock counters changed by reserve/approve/return) and DynamicFieldValuesSave
// (DynamicFieldConditionsApiTests.cs:19, a second save removes the earlier use index rows). Every row is run through the
// unchanged CriticalWriteCoverageCapture.BeforeAfter rule. Projection-only EF tracking: no connection opens, no SaveChanges,
// no persisted audit rows or runtime coverage evidence.
[Trait("Requirement", "REWARD-INCENTIVE-20261207")]
[Trait("Requirement", "HR-PARTIAL-SCREENS-20261207")]
public sealed class RewardDynamicFieldAuditBeforeAfterTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Vessel = Guid.NewGuid();
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
    private const string Correlation = "synthetic-reward-dynamic-correlation";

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

    private static RewardBudget Budget() => new() { TenantId = Tenant, ProgramId = Guid.NewGuid(), Currency = "EUR", Amount = 100, Version = 21 };
    private static RewardStock Stock() => new() { TenantId = Tenant, CatalogRevisionId = Guid.NewGuid(), Quantity = 1, Version = 22 };

    [Fact]
    public void Budget_and_stock_counter_changes_keep_the_owner_binding_as_before_and_withhold_the_amounts()
    {
        using var db = Db();
        Assert.True(Proven(Added(db, Budget()), "RewardAwardCommand"));
        Assert.True(Proven(Added(db, Stock()), "RewardAwardCommand"));
        var budget = Budget(); var stock = Stock();
        var budgetEntry = db.Attach(budget); var stockEntry = db.Attach(stock);
        // reserve, then approve (reserved -> committed); a return keeps the committed amount.
        budget.Reserved = 10; stock.Reserved = 1; budgetEntry.DetectChanges(); stockEntry.DetectChanges();
        Assert.Equal((EntityState.Modified, EntityState.Modified), (budgetEntry.State, stockEntry.State));
        foreach (var entry in new EntityEntry[] { budgetEntry, stockEntry })
        {
            var (row, fields) = Row(entry, "RewardAwardCommand");
            Assert.True(CriticalWriteCoverageCapture.BeforeAfter(row, new HashSet<(string, Guid, Guid?)>(), fields));
            Assert.Equal("OwnerReference", fields["Binding"].GetProperty("before").GetString());
            Assert.Equal("OwnerReference", fields["Binding"].GetProperty("after").GetString());
            Assert.Null(row.BeforeRevision);
            Assert.DoesNotContain("\"10", row.ChangeSummary, StringComparison.Ordinal);
            Assert.DoesNotContain("100", row.ChangeSummary, StringComparison.Ordinal);
        }
        budget.Reserved = 0; budget.Committed = 10; budgetEntry.DetectChanges();
        Assert.True(Proven(budgetEntry, "RewardAwardCommand"));
    }

    [Fact]
    public void Removing_and_re_adding_the_dynamic_field_use_index_is_proven_on_a_second_save()
    {
        using var db = Db();
        DynamicFieldUse Use(string key) => new() { TenantId = Tenant, RecordType = TenantDefinitionPolicy.Moc, RecordId = Guid.NewGuid(), FieldKey = key, VesselId = Vessel };
        Assert.True(Proven(Added(db, Use("fic_condition")), "DynamicFieldValuesSave"));
        var removed = db.Attach(Use("fic_dependent")); removed.State = EntityState.Deleted;
        var (row, fields) = Row(removed, "DynamicFieldValuesSave");
        Assert.Equal("Deleted", row.Action);
        Assert.Equal(Vessel, row.VesselId);
        Assert.Equal("OwnerReference", fields["Binding"].GetProperty("before").GetString());
        Assert.True(CriticalWriteCoverageCapture.BeforeAfter(row, new HashSet<(string, Guid, Guid?)>(), fields));
        Assert.DoesNotContain("fic_dependent", row.ChangeSummary, StringComparison.Ordinal);
        // The value set itself carries its revision on both sides.
        var values = new DynamicFieldValueSet { TenantId = Tenant, RecordType = TenantDefinitionPolicy.Moc, RecordId = Guid.NewGuid(), VesselId = Vessel, ValuesJson = "{\"fic\":\"secret\"}",
            FieldSetRevision = 1, Revision = 1, SavedAt = T0, Version = 31 };
        var entry = db.Attach(values); values.Revision = 2; values.ValuesJson = "{}"; entry.DetectChanges();
        Assert.True(Proven(entry, "DynamicFieldValuesSave"));
    }

    [Fact]
    public void Position_link_training_item_and_reward_draft_rows_added_to_the_http_coverage_are_proven()
    {
        using var db = Db();
        var link = new HrPositionLink { TenantId = Tenant, CrewPositionId = Guid.NewGuid(), VesselId = Vessel, DefinitionId = Guid.NewGuid(), LinkedBy = "synthetic", LinkedAt = T0, Version = 41 };
        Assert.True(Proven(Added(db, link), "HrSavePositionLink"));
        var linkEntry = db.Attach(new HrPositionLink { TenantId = Tenant, CrewPositionId = Guid.NewGuid(), VesselId = Vessel, DefinitionId = Guid.NewGuid(), LinkedBy = "synthetic", LinkedAt = T0, Version = 42 });
        linkEntry.Entity.DefinitionId = Guid.NewGuid(); linkEntry.Entity.Revision = 2; linkEntry.DetectChanges();
        Assert.True(Proven(linkEntry, "HrSavePositionLink"));

        var item = new HrTrainingPlanItem { TenantId = Tenant, Id = Guid.NewGuid(), PersonId = Guid.NewGuid(), Title = "FICTIONAL", CreatedBy = "synthetic", CreatedAt = T0, Version = 51 };
        var itemEntry = db.Attach(item);
        item.Title = "FICTIONAL edited"; item.Revision = 2; itemEntry.DetectChanges();
        Assert.True(Proven(itemEntry, "HrUpdateTrainingPlanItem"));
        itemEntry.OriginalValues.SetValues(itemEntry.CurrentValues);
        item.State = HrTrainingPlanPolicy.Scheduled; item.Revision = 3; itemEntry.DetectChanges();
        Assert.True(Proven(itemEntry, "HrChangeTrainingPlanItemStatus"));
        Assert.True(Proven(Added(db, new HrTrainingPlanEvent { TenantId = Tenant, ItemId = item.Id, Revision = 3, Action = "Schedule", State = HrTrainingPlanPolicy.Scheduled,
            VerificationState = HrTrainingPlanPolicy.NotVerified, ActorId = "synthetic", RecordedAt = T0 }), "HrChangeTrainingPlanItemStatus"));

        foreach (var (kind, command) in new[] { (RewardPolicy.Rubric, "RewardRubricDraftSave"), (RewardPolicy.Catalog, "RewardCatalogDraftSave") })
        {
            var definition = new RewardDefinition { TenantId = Tenant, Id = Guid.NewGuid(), RootId = Guid.NewGuid(), Kind = kind, Code = "FIC-1", SavedAt = T0, Version = 61 };
            var definitionEntry = db.Attach(definition);
            definition.ContentJson = "{\"name\":\"FICTIONAL\"}"; definition.Revision = 2; definitionEntry.DetectChanges();
            Assert.True(Proven(definitionEntry, command));
        }
    }
}
