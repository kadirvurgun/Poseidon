using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// Departments and leave requests keep every author of the draft. No database is contacted: the guard throws before a connection.
[Trait("Category", "Unit")]
[Trait("Requirement", "PLAN-1511-5201")]
public sealed class HrAuthorshipStorageGuardTests
{
    private static readonly Guid Tenant = Guid.Parse("00000000-0000-4000-8000-0000000a6001");
    private static readonly DateTimeOffset T0 = new(2026, 12, 4, 8, 0, 0, TimeSpan.Zero);
    private static PoseidonDbContext Context() => new(
        SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request"));

    public static TheoryData<object> Drafts => [
        new HrDepartment { TenantId = Tenant, Id = Guid.NewGuid(), LegalEntityId = Guid.NewGuid(), Code = "FICTIONAL", Name = "FICTIONAL", CreatedBy = "a", PreparedBy = "b", Authors = ["a", "b"], CreatedAt = T0 },
        new HrLeaveRequest { TenantId = Tenant, Id = Guid.NewGuid(), EmploymentId = Guid.NewGuid(), PersonId = Guid.NewGuid(), LegalEntityId = Guid.NewGuid(), LeaveTypeId = Guid.NewGuid(), FromAt = T0, ToAt = T0.AddDays(1),
            ZoneId = "UTC", CreatedBy = "a", PreparedBy = "b", Authors = ["a", "b"], CreatedAt = T0 }];

    [Theory]
    [MemberData(nameof(Drafts), DisableDiscoveryEnumeration = true)]
    public void An_author_never_leaves_the_record(object row)
    {
        using var db = Context(); db.Attach(row); db.Entry(row).Property("Authors").CurrentValue = new[] { "a", "c" };
        Assert.Contains("immutable", Assert.Throws<InvalidOperationException>(() => db.SaveChanges()).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_database_refuses_a_decision_by_any_author()
    {
        using var db = Context(); var model = db.GetService<IDesignTimeModel>().Model;
        string checks(Type type) => string.Join(" ", model.FindEntityType(type)!.GetCheckConstraints().Select(c => c.Sql));
        Assert.Contains("\"ApprovedBy\" <> ALL (\"Authors\")", checks(typeof(HrDepartment)), StringComparison.Ordinal);
        Assert.Contains("\"DecidedBy\" <> ALL (\"Authors\")", checks(typeof(HrLeaveRequest)), StringComparison.Ordinal);
        foreach (var type in new[] { typeof(HrDepartment), typeof(HrLeaveRequest) }) Assert.Contains("\"CreatedBy\" = ANY (\"Authors\") AND \"PreparedBy\" = ANY (\"Authors\")", checks(type), StringComparison.Ordinal);
    }
}
