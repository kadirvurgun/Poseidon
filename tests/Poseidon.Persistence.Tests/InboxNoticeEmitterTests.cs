using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// UAT4-NOTIFY: the shared decision hook derives notices from tracked state changes only; recipients come from the stored
// record, never the actor; nothing is derived or kept when the save does not happen. No database is reached.
[Trait("Category", "Unit")]
[Trait("Requirement", "UAT4-NOTIFY")]
public sealed class InboxNoticeEmitterTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static PoseidonDbContext Context(Guid actor) =>
        new(SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_notice_test;Username=unused"), Tenant, new ActorContext(actor.ToString("D"), "User", "request"));
    private static string Authors(params Guid[] ids) => JsonSerializer.Serialize(ids.Order().ToArray());
    private static async Task<List<InboxNotice>> Derive(PoseidonDbContext db, Guid actor)
    {
        db.ChangeTracker.DetectChanges();
        return await InboxNoticeEmitter.Derive(db, db.ChangeTracker.Entries().ToList(), actor.ToString("D"), true, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_permit_return_tells_every_author_except_the_decider_with_kind_state_and_link_only()
    {
        var approver = Guid.NewGuid(); var writer = Guid.NewGuid(); var submitter = Guid.NewGuid(); var vessel = Guid.NewGuid();
        using var db = Context(approver);
        var permit = new WorkPermit { TenantId = Tenant, VesselId = vessel, Id = Guid.NewGuid(), State = PermitToWorkPolicy.Submitted, Revision = 3, AuthorsJson = Authors(writer, submitter), ActorId = submitter };
        db.Attach(permit); permit.State = PermitToWorkPolicy.Returned; permit.Revision = 4; permit.ActorId = approver;
        var notices = await Derive(db, approver);
        Assert.Equal(new[] { writer, submitter }.Order(), notices.Select(n => n.RecipientId).Order());
        Assert.All(notices, n =>
        {
            Assert.Equal(WorkflowNoticePolicy.Returned, n.Topic); Assert.Equal(WorkflowNoticePolicy.WorkPermit, n.RecordKind);
            Assert.Equal(permit.Id, n.RecordId); Assert.Equal(vessel, n.VesselId); Assert.Equal("RETURNED", n.RecordState);
            Assert.Equal($"/app/ptw-center?vessel={vessel:D}&permit={permit.Id:D}", n.Route); Assert.Null(n.ReadAt); Assert.Equal(Tenant, n.TenantId);
        });
        Assert.Equal(2, notices.Select(n => n.DedupeKey).Distinct().Count());
    }

    [Fact]
    public async Task A_preparer_withdrawing_their_own_record_and_a_draft_save_tell_nobody()
    {
        var author = Guid.NewGuid(); var other = Guid.NewGuid();
        using var db = Context(author);
        var roster = new HrShiftRoster { TenantId = Tenant, Id = Guid.NewGuid(), ZoneId = "Europe/Istanbul", CreatedBy = author.ToString("D"), State = "InReview", Authors = [author.ToString("D"), other.ToString("D")] };
        var draft = new WorkPermit { TenantId = Tenant, VesselId = Guid.NewGuid(), Id = Guid.NewGuid(), State = PermitToWorkPolicy.Draft, AuthorsJson = Authors(other) };
        db.AttachRange(roster, draft); roster.State = "Draft"; draft.State = PermitToWorkPolicy.Submitted;
        Assert.Empty(await Derive(db, author));
    }

    [Fact]
    public async Task A_confidential_safety_report_never_names_its_reporter_in_a_notice()
    {
        var reviewer = Guid.NewGuid(); var reporter = Guid.NewGuid();
        using var db = Context(reviewer);
        var named = new SafetyEvent { TenantId = Tenant, VesselId = Guid.NewGuid(), Id = Guid.NewGuid(), State = SafetyEventPolicy.Submitted, ReportingMode = SafetyEventPolicy.Named, ReportedBy = reporter };
        var confidential = new SafetyEvent { TenantId = Tenant, VesselId = Guid.NewGuid(), Id = Guid.NewGuid(), State = SafetyEventPolicy.Submitted, ReportingMode = SafetyEventPolicy.Confidential, ReportedBy = reporter };
        db.AttachRange(named, confidential); named.State = SafetyEventPolicy.Returned; confidential.State = SafetyEventPolicy.Returned;
        var notice = Assert.Single(await Derive(db, reviewer));
        Assert.Equal(named.Id, notice.RecordId); Assert.Equal(reporter, notice.RecipientId);
    }

    [Fact]
    public async Task A_new_workflow_task_tells_its_assignee_but_never_the_person_who_assigned_it_to_themselves()
    {
        var actor = Guid.NewGuid(); var assignee = Guid.NewGuid(); var vessel = Guid.NewGuid(); var instance = Guid.NewGuid();
        using var db = Context(actor);
        db.Attach(new WorkflowInstance { TenantId = Tenant, Id = instance, VesselId = vessel, SubjectType = "PERMIT_TO_WORK" });
        db.WorkflowTasks.Add(new WorkflowTask { TenantId = Tenant, Id = Guid.NewGuid(), InstanceId = instance, NodeId = "n1", AssigneeId = assignee, State = WorkflowRuntime.Open });
        db.WorkflowTasks.Add(new WorkflowTask { TenantId = Tenant, Id = Guid.NewGuid(), InstanceId = instance, NodeId = "n2", AssigneeId = actor, State = WorkflowRuntime.Open });
        var notice = Assert.Single(await Derive(db, actor));
        Assert.Equal((assignee, WorkflowNoticePolicy.Assigned, WorkflowNoticePolicy.WorkflowTask, vessel), (notice.RecipientId, notice.Topic, notice.RecordKind, notice.VesselId));
        Assert.Equal($"/app/workflow-engine?run={instance:D}", notice.Route);
    }

    [Fact]
    public async Task A_named_reward_reviewer_is_told_once_per_assignment()
    {
        var manager = Guid.NewGuid(); var reviewer = Guid.NewGuid();
        using var db = Context(manager);
        var review = new RewardReview { TenantId = Tenant, Id = Guid.NewGuid(), Revision = 1 };
        db.Attach(review); review.ReviewerId = reviewer; review.AssignmentState = "ASSIGNED"; review.Revision = 2;
        var notice = Assert.Single(await Derive(db, manager));
        Assert.Equal((reviewer, WorkflowNoticePolicy.RewardReview), (notice.RecipientId, notice.RecordKind));
        Assert.Equal($"/app/reward-and-incentive?tab=reviews&id={review.Id:D}", notice.Route);
    }

    [Fact]
    public void A_failed_save_keeps_no_notice_and_a_notice_only_records_its_first_read()
    {
        var approver = Guid.NewGuid(); var writer = Guid.NewGuid();
        using (var db = Context(approver))
        {
            var permit = new WorkPermit { TenantId = Tenant, VesselId = Guid.NewGuid(), Id = Guid.NewGuid(), State = PermitToWorkPolicy.Submitted, AuthorsJson = Authors(writer) };
            db.Attach(permit); permit.State = PermitToWorkPolicy.Rejected;
            Assert.ThrowsAny<Exception>(() => db.SaveChanges());
            Assert.Empty(db.ChangeTracker.Entries<InboxNotice>());
        }
        InboxNotice Notice() => new() { TenantId = Tenant, Id = Guid.NewGuid(), RecipientId = writer, Topic = WorkflowNoticePolicy.Approved, RecordKind = WorkflowNoticePolicy.WorkPermit,
            RecordId = Guid.NewGuid(), RecordState = "ISSUED", Route = "/app/ptw-center", DedupeKey = Guid.NewGuid().ToString("N"), CreatedAt = DateTimeOffset.UnixEpoch };
        void Refused(Action<PoseidonDbContext, InboxNotice> change)
        {
            using var db = Context(writer); var n = Notice(); db.Attach(n); change(db, n);
            Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        }
        Refused((_, n) => n.RecipientId = approver);
        Refused((_, n) => n.Route = "/app/other");
        Refused((db, n) => db.Entry(n).State = EntityState.Deleted);
        Refused((db, n) => { n.ReadAt = DateTimeOffset.UnixEpoch; db.Entry(n).Property(x => x.ReadAt).OriginalValue = DateTimeOffset.UnixEpoch.AddDays(-1); });
        // A new notice may not arrive already read or with an outside link.
        using var added = Context(writer);
        var outside = Notice(); outside.Route = "https://example.invalid/app/"; added.InboxNotices.Add(outside);
        Assert.Throws<InvalidOperationException>(() => added.SaveChanges());
    }
}
