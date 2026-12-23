using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// NP-12: what was received, issued, quoted or approved is history; a correction is a new row.
[Trait("Category", "Unit")]
[Trait("Requirement", "NP-12")]
public sealed class PurchasingStorageGuardTests
{
    private static readonly Guid Tenant = Guid.Parse("00000000-0000-4000-8000-0000000a1201");
    private static PoseidonDbContext Context() => new(
        SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request"));

    [Fact]
    public void Movements_events_and_rates_are_never_changed_or_deleted_and_heads_are_never_deleted()
    {
        object[] history = [new StockMovement { TenantId = Tenant, Id = Guid.NewGuid() }, new CriticalSpareStockLink { TenantId = Tenant, SpareId = Guid.NewGuid() }, new PurchaseEvent { TenantId = Tenant, Id = Guid.NewGuid() }, new ExchangeRate { TenantId = Tenant, Id = Guid.NewGuid() }];
        foreach (var row in history) foreach (var state in new[] { EntityState.Modified, EntityState.Deleted }) { using var db = Context(); db.Entry(row).State = state; Assert.Throws<InvalidOperationException>(() => db.SaveChanges()); }
        object[] heads = [new Supplier { TenantId = Tenant, Id = Guid.NewGuid() }, new StockLocation { TenantId = Tenant, Id = Guid.NewGuid() }, new PurchaseRequisition { TenantId = Tenant, Id = Guid.NewGuid() }, new PurchaseOrder { TenantId = Tenant, Id = Guid.NewGuid() }, new PurchaseLimitSet { TenantId = Tenant, Id = Guid.NewGuid() }];
        foreach (var row in heads) { using var db = Context(); db.Entry(row).State = EntityState.Deleted; Assert.Throws<InvalidOperationException>(() => db.SaveChanges()); }
    }

    [Fact]
    public void Every_table_has_the_tenant_filter_and_no_amount_is_floating_point()
    {
        using var db = Context(); var model = db.GetService<IDesignTimeModel>().Model; var tables = model.GetEntityTypes().Where(e => e.GetSchema() == "supply").ToArray();
        Assert.Equal(20, tables.Length); Assert.All(tables, t => Assert.NotEmpty(t.GetDeclaredQueryFilters()));
        Assert.DoesNotContain(tables.SelectMany(t => t.GetProperties()), p => p.ClrType == typeof(double) || p.ClrType == typeof(float));
        Assert.Contains("\"BalanceAfter\"", string.Join(" ", model.FindEntityType(typeof(StockMovement))!.GetCheckConstraints().Select(c => c.Sql)), StringComparison.Ordinal);
    }

    [Fact]
    public void Rolling_the_migration_back_is_refused_while_any_record_exists_also_when_only_rates_do()
    {
        var first = Assert.IsType<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation>(new Migrations.PurchasingAndStock { ActiveProvider = "Npgsql.EntityFrameworkCore.PostgreSQL" }.DownOperations[0]).Sql;
        Assert.Contains("purchasing_rollback_refused", first, StringComparison.Ordinal);
        foreach (var table in new[] { "Suppliers", "StockLocations", "StockLevels", "CriticalSpareStockLinks", "PurchaseRequisitions", "PurchaseRfqs", "PurchaseOrders", "PurchaseLimitSets", "ExchangeRates" }) Assert.Contains($"supply.\"{table}\"", first, StringComparison.Ordinal);
    }
}
