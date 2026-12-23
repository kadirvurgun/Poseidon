using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// NP-11. Every refusal comes before any database access.
[Trait("Category", "Unit")]
[Trait("Requirement", "NP-11")]
public sealed class SmsReviewStorageGuardTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static SmsReview Review(string state = "DRAFT") => new() { TenantId = Tenant, VesselId = Guid.NewGuid(), Id = Guid.NewGuid(), State = state, Hash = new('A', 64) };
    private static SmsReviewRevision Revision(SmsReview r, long revision) => new() { TenantId = r.TenantId, VesselId = r.VesselId, ReviewId = r.Id, Revision = revision, Edition = r.Edition, State = r.State, Hash = r.Hash };
    private static void Refused(Action<PoseidonDbContext> arrange)
    {
        using var db = new PoseidonDbContext(SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request")); arrange(db);
        Assert.IsType<InvalidOperationException>(Record.Exception(() => db.SaveChanges()));
    }

    [Fact]
    public void A_submitted_review_is_closed_and_every_change_has_its_revision()
    {
        Refused(db => db.Add(Review())); // no revision
        Refused(db => { var r = Review("SUBMITTED"); db.Add(r); db.Add(Revision(r, 1)); }); // nothing starts submitted
        Refused(db => { var r = Review("SUBMITTED"); db.Attach(r); r.Revision = 2; r.ContentJson = "{\"changed\":1}"; db.Add(Revision(r, 2)); }); // the words of the Master
        Refused(db => { var r = Review("ACKNOWLEDGED"); db.Attach(r); r.Revision = 2; r.State = "DRAFT"; r.ContentJson = "{\"changed\":1}"; db.Add(Revision(r, 2)); }); // not even together with the correction
        Refused(db => { var r = Review(); db.Attach(r); r.Revision = 2; r.VesselId = Guid.NewGuid(); db.Add(Revision(r, 2)); }); // another vessel
        Refused(db => { var r = Review(); db.Attach(r); db.Remove(r); });
        Refused(db => { var v = Revision(Review(), 1); db.Attach(v); v.Reason = "FICTIONAL changed later"; });
    }

    [Fact]
    public void An_answer_changes_only_with_its_step()
    {
        static SmsReviewAction Action(string state = "AWAITING") => new() { TenantId = Tenant, VesselId = Guid.NewGuid(), ReviewId = Guid.NewGuid(), Id = Guid.NewGuid(), State = state };
        Refused(db => db.Add(Action())); Refused(db => { var a = Action("ACCEPTED"); db.Add(a); db.Add(new SmsReviewActionStep { TenantId = Tenant, VesselId = a.VesselId, ActionId = a.Id, Revision = 1, State = "ACCEPTED" }); });
        // The step names another owner than the answer.
        Refused(db => { var a = Action(); db.Attach(a); a.Revision = 2; a.State = "ACCEPTED"; a.OwnerId = Guid.NewGuid(); db.Add(new SmsReviewActionStep { TenantId = Tenant, VesselId = a.VesselId, ActionId = a.Id, Revision = 2, Action = "ACCEPT", State = "ACCEPTED", OwnerId = Guid.NewGuid() }); });
        Refused(db => { var s = new SmsReviewActionStep { TenantId = Tenant, VesselId = Guid.NewGuid(), ActionId = Guid.NewGuid(), Revision = 1 }; db.Attach(s); db.Remove(s); });
    }
}
