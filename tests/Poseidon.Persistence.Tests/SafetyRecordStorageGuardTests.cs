using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// FIELDS-SAFETY. Every refusal comes before any database access.
[Trait("Category", "Unit")]
[Trait("Requirement", "FIELDS-SAFETY")]
public sealed class SafetyRecordStorageGuardTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static PoseidonDbContext Context() => new(SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request"));
    private static SafetyRecord Record(string state = "DRAFT") => new() { TenantId = Tenant, VesselId = Guid.NewGuid(), Id = Guid.NewGuid(), State = state, Hash = new('A', 64) };
    private static SafetyRecordRevision Revision(SafetyRecord r, long revision) => new() { TenantId = r.TenantId, VesselId = r.VesselId, RecordId = r.Id, Revision = revision, State = r.State, Hash = r.Hash };
    private static void Refused(Action<PoseidonDbContext> arrange) { using var db = Context(); arrange(db); Assert.IsType<InvalidOperationException>(Record_(db)); }
    private static Exception Record_(PoseidonDbContext db) => Xunit.Record.Exception(() => db.SaveChanges())!;

    [Fact]
    public void A_record_changes_only_together_with_its_next_revision()
    {
        Refused(db => db.Add(Record())); // no revision
        Refused(db => { var r = Record("APPROVED"); r.VersionNo = 1; db.Add(r); db.Add(Revision(r, 1)); }); // nothing starts approved
        Refused(db => { var r = Record(); db.Attach(r); r.State = "IN_REVIEW"; db.Add(Revision(r, 2)); }); // the number did not grow
        Refused(db => { var r = Record(); db.Attach(r); r.Revision = 2; r.VesselId = Guid.NewGuid(); db.Add(Revision(r, 2)); }); // another vessel
        Refused(db => { var r = Record("IN_REVIEW"); db.Attach(r); r.Revision = 2; r.ContentJson = "{\"changed\":1}"; db.Add(Revision(r, 2)); }); // the content under review
        Refused(db => { var r = Record(); db.Attach(r); db.Remove(r); });
        Refused(db => { var v = Revision(Record(), 1); db.Attach(v); v.Reason = "FICTIONAL changed later"; });
    }

    [Fact]
    public void An_evidence_file_never_changes_its_content_and_never_disappears()
    {
        static SafetyEventFile File(string state) => new() { TenantId = Tenant, VesselId = Guid.NewGuid(), EventId = Guid.NewGuid(), Id = Guid.NewGuid(), Mime = "image/png", Length = 1, Checksum = new('A', 64), State = state };
        void Change(string state, Action<SafetyEventFile> change) => Refused(db => { var f = File(state); db.Attach(f); change(f); });
        Change("CleanTransport", f => f.Checksum = new('B', 64)); Change("Withdrawn", f => f.State = "CleanTransport"); Change("Pending", f => f.State = "CleanTransport"); Change("Pending", f => { f.State = "Receiving"; f.Caption = "FICTIONAL"; });
        Refused(db => { var f = File("CleanTransport"); db.Attach(f); db.Remove(f); });
    }
}
