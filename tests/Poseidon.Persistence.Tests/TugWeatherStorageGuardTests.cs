using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// NP-02: what a person wrote down about the weather stays in the history; every refusal comes before any database access.
[Trait("Category", "Unit")]
[Trait("Requirement", "NP-02")]
public sealed class TugWeatherStorageGuardTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static PoseidonDbContext Context() => new(SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request"));
    private static TugWeatherRecord Record()
    { var r = new TugWeatherRecord { TenantId = Tenant, VesselId = Guid.NewGuid(), Id = Guid.NewGuid(), JobId = Guid.NewGuid(), JobRevision = 1, OperationArea = "FICTIONAL harbour", CreatedBy = Guid.NewGuid() }; r.Apply(TugWeatherFixtures.Example); return r; }

    [Fact]
    public void The_history_is_never_changed_and_a_record_is_never_deleted()
    {
        using (var db = Context()) { var past = Record().Snapshot("CREATE", Guid.NewGuid(), null); db.Attach(past); past.WindKnots = 1; Assert.Contains("immutable", Assert.Throws<InvalidOperationException>(() => db.SaveChanges()).Message, StringComparison.Ordinal); }
        using (var db = Context()) { db.Entry(Record().Snapshot("CREATE", Guid.NewGuid(), null)).State = EntityState.Deleted; Assert.Throws<InvalidOperationException>(() => db.SaveChanges()); }
        using (var db = Context()) { db.Entry(Record()).State = EntityState.Deleted; Assert.Throws<InvalidOperationException>(() => db.SaveChanges()); }
    }

    [Fact]
    public void The_example_is_fictional_valid_and_can_never_pass_a_check()
    {
        var x = TugWeatherFixtures.Example; Assert.Empty(TugWeatherPolicy.Invalid(x, DateTimeOffset.UtcNow)); Assert.StartsWith("FICTIONAL", x.Source, StringComparison.Ordinal);
        Assert.Null(x.VisibilityMiles); Assert.Null(x.CurrentKnots); Assert.True(x.ValidTo < DateTimeOffset.UtcNow);
    }
}
