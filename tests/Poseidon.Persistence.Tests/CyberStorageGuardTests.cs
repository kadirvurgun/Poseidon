using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// SCREENS-CYBER: history is append-only, records are never deleted or moved, and closed, authorized and severity values are not storable.
[Trait("Category", "Unit")]
[Trait("Requirement", "SCREENS-CYBER")]
public sealed class CyberStorageGuardTests
{
    private static readonly Guid Tenant = Guid.Parse("00000000-0000-4000-8000-0000000a6301");
    private static PoseidonDbContext Context() => new(
        SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request"));

    [Fact]
    public void Revisions_cannot_be_changed_or_deleted()
    {
        foreach (var state in new[] { EntityState.Modified, EntityState.Deleted }) {
            using var db = Context(); db.Entry(new CyberRevision { TenantId = Tenant, RecordId = Guid.NewGuid(), Revision = 1, State = "DRAFT", Action = "SAVE" }).State = state;
            Assert.Contains("append-only", Assert.Throws<InvalidOperationException>(() => db.SaveChanges()).Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Records_are_not_deleted_moved_or_rewritten()
    {
        void Refused(object row, Action<PoseidonDbContext> change) {
            using var db = Context(); db.Attach(row); change(db); Assert.Contains("immutable", Assert.Throws<InvalidOperationException>(() => db.SaveChanges()).Message, StringComparison.Ordinal);
        }
        foreach (var row in new object[] { new CyberAsset { TenantId = Tenant, Id = Guid.NewGuid() }, new CyberControl { TenantId = Tenant, Id = Guid.NewGuid() }, new CyberIncident { TenantId = Tenant, Id = Guid.NewGuid() },
            new CyberContainment { TenantId = Tenant, Id = Guid.NewGuid() } }) Refused(row, db => db.Entry(row).State = EntityState.Deleted);
        var asset = new CyberAsset { TenantId = Tenant, Id = Guid.NewGuid(), VesselId = Guid.NewGuid() }; Refused(asset, _ => asset.VesselId = null);
        var linked = new CyberIncident { TenantId = Tenant, Id = Guid.NewGuid(), VesselId = Guid.NewGuid(), CaseNo = "FICTIONAL", SafetyEventId = Guid.NewGuid() }; Refused(linked, _ => linked.SafetyEventId = null);
        var proposal = new CyberContainment { TenantId = Tenant, Id = Guid.NewGuid(), VesselId = Guid.NewGuid(), Rationale = "FICTIONAL rationale" }; Refused(proposal, _ => proposal.Rationale = "FICTIONAL other text");
    }

    [Fact]
    public void Model_cannot_store_a_level_without_its_scale_a_closing_without_facts_or_an_approval_without_the_method()
    {
        using var db = Context(); var model = db.GetService<IDesignTimeModel>().Model;
        string checks(Type type) => string.Join(" ", model.FindEntityType(type)!.GetCheckConstraints().Select(c => c.Sql));
        foreach (var rule in new[] { "(\"Severity\"='UNASSESSED')=(\"SeverityRuleId\" IS NULL)", "\"State\" NOT IN ('CLOSURE_REVIEW','CLOSED') OR \"Severity\"<>'UNASSESSED' AND \"SafetyImpact\"<>'UNKNOWN' AND \"PrivacyImpact\" IN ('CONFIRMED','NONE_IDENTIFIED')" })
            Assert.Contains(rule, checks(typeof(CyberIncident)), StringComparison.Ordinal);
        Assert.Contains("\"DecidedBy\" IS DISTINCT FROM \"ProposedBy\"", checks(typeof(CyberContainment)), StringComparison.Ordinal); Assert.Contains("\"RuleId\"", checks(typeof(CyberContainment)), StringComparison.Ordinal); Assert.Contains("\"VerifiedBy\"", checks(typeof(CyberRestoreTest)), StringComparison.Ordinal);
        var revisions = new CrewRotationPlanRevision { TenantId = Tenant, PlanId = Guid.NewGuid(), Revision = 1 }; db.Entry(revisions).State = EntityState.Deleted; Assert.Contains("append-only", Assert.Throws<InvalidOperationException>(() => db.SaveChanges()).Message, StringComparison.Ordinal);
        Assert.Contains("num_nonnulls(\"VesselId\",\"CompanyId\")=1", checks(typeof(CyberAsset)), StringComparison.Ordinal);
        // No column for an address, a credential or a serial number exists in the schema.
        Assert.DoesNotContain(model.GetEntityTypes().Where(e => e.GetSchema() == "cyber").SelectMany(e => e.GetProperties()), p => new[] { "Ip", "Address", "Cidr", "Port", "Password", "Credential", "Token", "Serial" }.Any(x => p.Name.Contains(x, StringComparison.Ordinal)));
    }
}
