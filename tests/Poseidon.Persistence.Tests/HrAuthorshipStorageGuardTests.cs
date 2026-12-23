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

    // A confirmed absence that was wrong is returned; nothing else about a decided case changes.
    [Fact]
    public void A_confirmed_absence_can_only_be_returned_and_the_database_refuses_the_end_of_the_own_account_link()
    {
        static string? refusal(string from, string to, string? kind = null)
        {
            var row = new HrShiftCase { TenantId = Tenant, Id = Guid.NewGuid(), RosterId = Guid.NewGuid(), LegalEntityId = Guid.NewGuid(), Kind = "NoShow", AssignmentId = Guid.NewGuid(), EmploymentId = Guid.NewGuid(), PersonId = Guid.NewGuid(),
                ReasonCode = "NotStated", State = from, Authors = ["a"], CreatedBy = "a", CreatedAt = T0, DecidedBy = "b", DecidedAt = T0, Revision = 2 };
            using var db = Context(); db.Attach(row); row.State = to; row.Revision = 3; if (kind != null) row.Kind = kind; return Record.Exception(() => db.SaveChanges())?.Message;
        }
        const string immutable = "Decided shift cases and ended account links are retained and immutable.";
        Assert.NotEqual(immutable, refusal("Confirmed", "Returned")); // only the missing database stops it
        Assert.Equal(immutable, refusal("Confirmed", "Reported")); Assert.Equal(immutable, refusal("Returned", "Confirmed")); Assert.Equal(immutable, refusal("Applied", "Returned")); Assert.Equal(immutable, refusal("Confirmed", "Returned", "Unavailable"));
        using var model = Context(); Assert.Contains("\"EndedBy\" <> \"AccountId\"::text", string.Join(" ", model.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(HrPersonAccount))!.GetCheckConstraints().Select(c => c.Sql)), StringComparison.Ordinal);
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
