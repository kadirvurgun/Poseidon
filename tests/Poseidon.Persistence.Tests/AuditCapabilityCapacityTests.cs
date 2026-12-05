using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace Poseidon.Persistence.Tests;

// PO UAT 05.12.2026 U-02: a role holding the permission catalogue joined 300+ codes into AuditEvents.CapabilityContext and
// PostgreSQL rejected every audited write (22001). Model + migration unit checks; no database connection is opened.
// The real DDL parity (information_schema) is FoundationModelParityTests (Integration, CI).
public sealed class AuditCapabilityCapacityTests
{
    private static PoseidonDbContext Model() => new(new DbContextOptionsBuilder<PoseidonDbContext>()
        .UseNpgsql("Host=unused.invalid;Database=model-only").Options, Guid.Empty, ActorContext.SeedImport(), true);

    [Theory]
    [InlineData(typeof(AuditEvent), nameof(AuditEvent.CapabilityContext))]
    [InlineData(typeof(MembershipGrantRevision), nameof(MembershipGrantRevision.Permissions))]
    [InlineData(typeof(MembershipGrantRevision), nameof(MembershipGrantRevision.IndividualPermissions))]
    public void Joined_permission_lists_are_unbounded_text(Type entity, string property)
    {
        using var db = Model();
        var column = db.GetService<IDesignTimeModel>().Model.FindEntityType(entity)!.FindProperty(property)!;
        Assert.Equal("text", column.GetColumnType());
        Assert.Null(column.GetMaxLength());
    }

    [Fact]
    public void Role_context_bound_still_holds_the_trusted_maximum_of_sixteen_role_ids()
    {
        using var db = Model();
        var max = db.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(AuditEvent))!.FindProperty(nameof(AuditEvent.RoleContext))!.GetMaxLength();
        // ActorResolver.TrustedRoleContext admits 1..16 distinct "D" GUIDs joined with ','.
        Assert.True(max >= 16 * 36 + 15, $"RoleContext {max} cannot hold 16 role references");
    }

    [Fact]
    public void Model_has_no_pending_changes_and_the_widening_migration_is_registered()
    {
        using var db = Model();
        Assert.False(db.Database.HasPendingModelChanges());
        var migrations = db.GetService<IMigrationsAssembly>().Migrations.Keys.ToArray();
        Assert.Contains(migrations, id => id.EndsWith("_AuditCapabilityContextText", StringComparison.Ordinal));
    }

    [Fact]
    public void A_capability_context_far_beyond_the_former_limit_is_accepted_by_the_model()
    {
        using var db = Model();
        var context = string.Join(',', Enumerable.Range(0, 400).Select(i => $"synthetic.permission.{i:D3}"));
        Assert.True(context.Length > 2048);
        var entry = db.Entry(new AuditEvent { ActorId = "synthetic", ActorType = "User", Action = "Added", EntityType = "Synthetic", EntityId = "1", CorrelationId = "c", CapabilityContext = context });
        Assert.Null(entry.Property(x => x.CapabilityContext).Metadata.GetMaxLength());
    }
}
