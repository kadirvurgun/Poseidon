using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// UAT-QA-016 review items 2 and 6: the renumbering record is tenant filtered like the job it names, points at that job and carries its
// system actor and correlation; it is never written through the application.
[Trait("Category", "Unit")]
[Trait("Requirement", "UAT-QA-016")]
public sealed class TugJobNumberReassignmentModelTests
{
    private static readonly Guid Tenant = Guid.Parse("00000000-0000-4000-8000-0000000a0016");
    private static PoseidonDbContext Context() => new(
        SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request"));

    [Fact]
    public void Reassignments_are_tenant_filtered_point_at_their_job_and_name_the_system_actor()
    {
        using var db = Context(); var model = db.GetService<IDesignTimeModel>().Model;
        var entity = model.FindEntityType(typeof(TugJobNumberReassignment))!;
        Assert.NotEmpty(entity.GetDeclaredQueryFilters());
        var job = Assert.Single(entity.GetForeignKeys());
        Assert.Equal(typeof(TugJob), job.PrincipalEntityType.ClrType);
        Assert.Equal(["TenantId", "JobId"], job.Properties.Select(p => p.Name));
        Assert.Equal(DeleteBehavior.Restrict, job.DeleteBehavior);
        foreach (var name in new[] { "ReassignedBy", "CorrelationId", "JobStatus", "Reason" }) Assert.False(entity.FindProperty(name)!.IsNullable);
    }

    [Fact]
    public void Reassignments_are_written_only_by_the_migration()
    {
        using var db = Context();
        db.TugJobNumberReassignments.Add(new() { TenantId = Tenant, JobId = Guid.NewGuid(), OldNumber = "TUG-FICTIONAL", NewNumber = "RMK-2026-0001",
            Reason = "FICTIONAL", JobStatus = "Draft", ReassignedBy = "system:migration", CorrelationId = "FICTIONAL" });
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
    }
}
