using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// UX-OPS-REMOVE: a cancellation is written once. The database is unreachable on purpose: the refusal happens before any SQL.
[Trait("Category", "Unit")]
[Trait("Requirement", "UX-OPS-REMOVE")]
public sealed class RecordCancellationGuardTests
{
    private static readonly Guid Tenant = Guid.Parse("00000000-0000-4000-8000-0000000b2001");
    private static PoseidonDbContext Context() => new(
        SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "System", "request"));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_saved_cancellation_is_neither_changed_nor_removed(bool remove)
    {
        using var db = Context();
        var row = new RecordCancellation { TenantId = Tenant, VesselId = Guid.NewGuid(), Module = RecordCancellationPolicy.Noon, RecordId = Guid.NewGuid(), RecordRevision = 1, RecordVersion = 1, Reason = "FICTIONAL reason" };
        db.Attach(row); if (remove) db.Remove(row); else row.Reason = "changed";
        Assert.Contains("immutable", Assert.Throws<InvalidOperationException>(() => db.SaveChanges()).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_module_has_a_place_in_the_check_of_the_table()
    {
        using var db = Context();
        var sql = db.Database.GenerateCreateScript(); var start = sql.IndexOf("CK_RecordCancellation_Values", StringComparison.Ordinal); Assert.True(start > 0);
        var check = sql.Substring(start, 400); Assert.All(RecordCancellationPolicy.Modules, m => Assert.Contains($"'{m}'", check, StringComparison.Ordinal));
    }
}
