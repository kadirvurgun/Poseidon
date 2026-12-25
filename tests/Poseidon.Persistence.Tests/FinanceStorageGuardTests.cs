using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Poseidon.Domain;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// NP-13: payments and finance history are append-only, heads are kept, a portal link is only revoked and a portal submission is decided once.
[Trait("Category", "Unit")]
[Trait("Requirement", "NP-13")]
public sealed class FinanceStorageGuardTests
{
    private static readonly Guid Tenant = Guid.Parse("00000000-0000-4000-8000-0000000a1301");
    private static PoseidonDbContext Context() => new(
        SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request"));

    [Fact]
    public void Payments_and_history_are_never_changed_and_heads_are_never_deleted()
    {
        object[] history = [new Payment { TenantId = Tenant, Id = Guid.NewGuid() }, new FinanceEvent { TenantId = Tenant, Id = Guid.NewGuid() }];
        foreach (var row in history) foreach (var state in new[] { EntityState.Modified, EntityState.Deleted }) { using var db = Context(); db.Entry(row).State = state; Assert.Throws<InvalidOperationException>(() => db.SaveChanges()); }
        object[] heads = [new Budget { TenantId = Tenant, Id = Guid.NewGuid() }, new Invoice { TenantId = Tenant, Id = Guid.NewGuid() }, new FinanceSettingSet { TenantId = Tenant, Id = Guid.NewGuid() },
            new SupplierPortalLink { TenantId = Tenant, Id = Guid.NewGuid() }, new SupplierPortalSubmission { TenantId = Tenant, Id = Guid.NewGuid() }];
        foreach (var row in heads) { using var db = Context(); db.Entry(row).State = EntityState.Deleted; Assert.Throws<InvalidOperationException>(() => db.SaveChanges()); }
    }

    [Fact]
    public void An_invoice_moves_one_revision_at_a_time_and_keeps_its_vessel_kind_and_number()
    {
        foreach (var change in new Action<Invoice>[] { i => i.Total = 5, i => { i.Revision = 3; }, i => { i.Revision = 2; i.VesselId = Guid.NewGuid(); }, i => { i.Revision = 2; i.Kind = FinancePolicy.Sales; }, i => { i.Revision = 2; i.Number = 9; } })
        {
            using var db = Context(); var row = new Invoice { TenantId = Tenant, Id = Guid.NewGuid(), Number = 1, Revision = 1 }; db.Attach(row); change(row);
            Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        }
    }

    [Fact]
    public void A_portal_link_is_revoked_once_and_its_hash_and_supplier_never_change()
    {
        foreach (var change in new Action<SupplierPortalLink>[] { l => { l.Revision = 2; l.TokenHash = new string('b', 64); }, l => { l.Revision = 2; l.ExpiresAt = l.ExpiresAt.AddDays(30); }, l => { l.Revision = 2; l.SupplierId = Guid.NewGuid(); } })
        {
            using var db = Context(); var row = new SupplierPortalLink { TenantId = Tenant, Id = Guid.NewGuid(), TokenHash = new string('a', 64), ExpiresAt = DateTimeOffset.UtcNow.AddDays(1), Revision = 1 }; db.Attach(row); change(row);
            Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        }
        using var again = Context(); var revoked = new SupplierPortalLink { TenantId = Tenant, Id = Guid.NewGuid(), TokenHash = new string('a', 64), Revision = 2, RevokedAt = DateTimeOffset.UtcNow, RevokedBy = Guid.NewGuid(), RevokeReason = "FICTIONAL reason" };
        again.Attach(revoked); revoked.Revision = 3; revoked.RevokeReason = "FICTIONAL other reason"; Assert.Throws<InvalidOperationException>(() => again.SaveChanges());
    }

    [Fact]
    public void A_portal_submission_keeps_what_the_supplier_sent_and_is_decided_once()
    {
        using (var db = Context())
        {
            var row = new SupplierPortalSubmission { TenantId = Tenant, Id = Guid.NewGuid(), Kind = FinancePolicy.Quote, ContentJson = "{}", Revision = 1 }; db.Attach(row);
            row.Revision = 2; row.ContentJson = "{\"reference\":\"changed\"}"; Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        }
        using var decided = Context(); var done = new SupplierPortalSubmission { TenantId = Tenant, Id = Guid.NewGuid(), Kind = FinancePolicy.Quote, State = FinancePolicy.Declined, Revision = 2 }; decided.Attach(done);
        done.Revision = 3; done.State = FinancePolicy.Accepted; Assert.Throws<InvalidOperationException>(() => decided.SaveChanges());
    }

    [Fact]
    public void Every_finance_table_has_the_tenant_filter_and_no_amount_is_floating_point()
    {
        using var db = Context(); var model = db.GetService<IDesignTimeModel>().Model; var tables = model.GetEntityTypes().Where(e => e.GetSchema() == FinanceStorage.Schema).ToArray();
        Assert.Equal(9, tables.Length); Assert.All(tables, t => Assert.NotEmpty(t.GetDeclaredQueryFilters()));
        Assert.DoesNotContain(tables.SelectMany(t => t.GetProperties()), p => p.ClrType == typeof(double) || p.ClrType == typeof(float));
        // Only the hash of a portal secret is a column; there is no token column.
        Assert.DoesNotContain(model.FindEntityType(typeof(SupplierPortalLink))!.GetProperties(), p => p.Name == "Token");
        Assert.Contains("TokenHash", string.Join(" ", model.FindEntityType(typeof(SupplierPortalLink))!.GetCheckConstraints().Select(c => c.Sql)), StringComparison.Ordinal);
    }

    [Fact]
    public void Rolling_the_migration_back_is_refused_while_any_finance_record_exists()
    {
        var first = Assert.IsType<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation>(new Migrations.FinanceAndSupplierPortal { ActiveProvider = "Npgsql.EntityFrameworkCore.PostgreSQL" }.DownOperations[0]).Sql;
        Assert.Contains("finance_rollback_refused", first, StringComparison.Ordinal);
        foreach (var table in new[] { "Budgets", "Invoices", "Payments", "FinanceSettingSets", "SupplierPortalLinks", "SupplierPortalSubmissions" }) Assert.Contains($"finance.\"{table}\"", first, StringComparison.Ordinal);
        var up = string.Join("\n", new Migrations.FinanceAndSupplierPortal { ActiveProvider = "Npgsql.EntityFrameworkCore.PostgreSQL" }.UpOperations.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation>().Select(o => o.Sql));
        Assert.Contains("\"Payments_Immutable\"", up, StringComparison.Ordinal); Assert.Contains("\"FinanceEvents_Immutable\"", up, StringComparison.Ordinal);
    }
}
