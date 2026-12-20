using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// NP-05. Every refusal comes before any database access.
[Trait("Category", "Unit")]
[Trait("Requirement", "NP-05")]
public sealed class EmissionStorageGuardTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static EmissionFactorSet Set(string state = "DRAFT") => new() { TenantId = Tenant, Id = Guid.NewGuid(), Kind = "FUEL_FACTORS", State = state, Hash = new('A', 64) };
    private static EmissionFactorSetRevision Revision(EmissionFactorSet s, long revision) => new() { TenantId = s.TenantId, SetId = s.Id, Revision = revision, State = s.State, Hash = s.Hash };
    private static EmissionReport Report(string state = "DRAFT") => new() { TenantId = Tenant, VesselId = Guid.NewGuid(), Id = Guid.NewGuid(), State = state, Hash = new('B', 64) };
    private static EmissionReportRevision Revision(EmissionReport r, long revision) => new() { TenantId = r.TenantId, VesselId = r.VesselId, ReportId = r.Id, Revision = revision, State = r.State, Hash = r.Hash };
    private static PoseidonDbContext Db() => new(SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request"));
    private static void Refused(Action<PoseidonDbContext> arrange)
    {
        using var db = Db(); arrange(db);
        Assert.IsType<InvalidOperationException>(Record.Exception(() => db.SaveChanges()));
    }

    [Fact]
    public void An_approved_factor_set_is_never_edited_and_every_change_has_its_revision()
    {
        Refused(db => db.Add(Set())); // no revision
        Refused(db => { var s = Set("APPROVED"); db.Add(s); db.Add(Revision(s, 1)); }); // nothing starts approved
        Refused(db => { var s = Set("APPROVED"); db.Attach(s); s.Revision = 2; s.ContentJson = "{\"changed\":1}"; db.Add(Revision(s, 2)); }); // a new version replaces it
        Refused(db => { var s = Set(); db.Attach(s); s.Revision = 2; s.Kind = "EU_ETS"; db.Add(Revision(s, 2)); }); // another kind
        Refused(db => { var s = Set(); db.Attach(s); s.Revision = 3; db.Add(Revision(s, 3)); }); // a skipped revision
        Refused(db => { var s = Set(); db.Attach(s); db.Remove(s); });
        Refused(db => { var v = Revision(Set(), 1); db.Attach(v); v.Reason = "FICTIONAL changed later"; });
    }

    [Fact]
    public void A_submitted_fuel_report_is_closed_and_keeps_its_vessel()
    {
        Refused(db => db.Add(Report()));
        Refused(db => { var r = Report("VERIFIED"); db.Add(r); db.Add(Revision(r, 1)); });
        Refused(db => { var r = Report("SUBMITTED"); db.Attach(r); r.Revision = 2; r.ContentJson = "{\"changed\":1}"; db.Add(Revision(r, 2)); });
        Refused(db => { var r = Report("VERIFIED"); db.Attach(r); r.Revision = 2; r.State = "DRAFT"; r.ContentJson = "{\"changed\":1}"; db.Add(Revision(r, 2)); });
        Refused(db => { var r = Report(); db.Attach(r); r.Revision = 2; r.VesselId = Guid.NewGuid(); db.Add(Revision(r, 2)); });
        Refused(db => { var r = Report(); db.Attach(r); db.Remove(r); });
        Refused(db => { var v = Revision(Report(), 1); db.Attach(v); db.Remove(v); });
    }
}
