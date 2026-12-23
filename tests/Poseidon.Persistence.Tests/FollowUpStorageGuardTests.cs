using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// 17.01 s34 and 57.01: history, decisions, identity and authorship are immutable in the audited SaveChanges path before any database access.
[Trait("Category", "Unit")]
[Trait("Requirement", "SCREENS-REMAINING-B")]
public sealed class FollowUpStorageGuardTests
{
    private const string Authors = "[\"11111111-1111-4111-8111-111111111111\"]";
    private static readonly Guid Tenant = Guid.Parse("00000000-0000-4000-8000-00000000f0b0");
    private static PoseidonDbContext Context() => new(
        SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request"));
    private static void Refused(object row, Action change)
    {
        using var db = Context();
        db.Attach(row); change(); Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear(); db.Attach(row); db.Remove(row); Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        Assert.Empty(db.ChangeTracker.Entries<AuditEvent>());
    }
    private static RecommendationReview Review() => new() { TenantId = Tenant, VesselId = Guid.NewGuid(), Id = Guid.NewGuid(), Title = "FICTIONAL", Text = "FICTIONAL text", Domain = "SAFETY", Revision = 2, AuthorsJson = Authors };
    private static RecognitionRecord Record(string state = "DRAFT") => new() { TenantId = Tenant, CompanyId = Guid.NewGuid(), Id = Guid.NewGuid(), Code = "FICTIONAL", Revision = 2, State = state, AuthorsJson = Authors };

    [Fact]
    public void History_and_decisions_cannot_be_rewritten_or_deleted()
    {
        var follow = new RecommendationEvent { TenantId = Tenant, VesselId = Guid.NewGuid(), ReviewId = Guid.NewGuid(), Revision = 1, ReasonCode = "CREATE" }; Refused(follow, () => follow.Reason = "tampered");
        var entry = new RecognitionEvent { TenantId = Tenant, RecordId = Guid.NewGuid(), Revision = 1, ReasonCode = "CREATE" }; Refused(entry, () => entry.ContentJson = "{\"tampered\":true}");
        var decision = new RecognitionDecision { TenantId = Tenant, RecordId = Guid.NewGuid(), Revision = 2, Decision = "REJECT" }; Refused(decision, () => decision.Decision = "APPROVE");
    }

    [Fact]
    public void The_written_recommendation_its_source_and_its_authors_never_change()
    {
        var silent = Review(); Refused(silent, () => silent.State = "CLOSED");
        foreach (var change in new Action<RecommendationReview>[] { r => r.Text = "other text", r => r.Title = "other", r => r.AuthorsJson = "[]", r => r.SourceRevision = 9, r => r.VesselId = Guid.NewGuid() })
        { var r = Review(); Refused(r, () => { r.Revision = 3; change(r); }); }
    }

    [Fact]
    public void A_recognition_record_keeps_its_people_and_its_text_changes_only_in_an_open_draft()
    {
        var skipped = Record(); Refused(skipped, () => skipped.Revision = 4);
        var other = Record(); Refused(other, () => { other.Revision = 3; other.NomineeId = Guid.NewGuid(); });
        var forgotten = Record(); Refused(forgotten, () => { forgotten.Revision = 3; forgotten.AuthorsJson = "[]"; });
        foreach (var state in new[] { "IN_REVIEW", "PUBLISHED", "APPROVED", "REJECTED", "CLOSED", "WITHDRAWN" }) { var text = Record(state); Refused(text, () => { text.Revision = 3; text.ContentJson = "{\"name\":\"FICTIONAL\"}"; }); }
    }

    [Fact]
    public void The_database_refuses_an_author_or_a_nominee_as_the_deciding_person()
    {
        using var db = Context(); var model = db.GetService<IDesignTimeModel>().Model;
        string Checks<T>() => string.Join("\n", model.FindEntityType(typeof(T))!.GetCheckConstraints().Select(c => c.Sql));
        Assert.Contains("NOT (\"AuthorsJson\"::jsonb @> jsonb_build_array(\"OwnerId\"::text))", Checks<RecommendationReview>()); Assert.Contains("\"State\"<>'CLOSED' OR \"ActorId\"=\"OwnerId\"", Checks<RecommendationReview>());
        foreach (var sql in new[] { Checks<RecognitionRecord>(), Checks<RecognitionDecision>() }) { Assert.Contains("NOT (\"AuthorsJson\"::jsonb @> jsonb_build_array(\"ActorId\"::text))", sql); Assert.Contains("\"NomineeId\"<>\"ActorId\"", sql); }
        // Recognition only: no column can hold points, money, a score or a safety event.
        foreach (var type in new[] { typeof(RecognitionRecord), typeof(RecognitionEvent), typeof(RecognitionDecision) })
            Assert.DoesNotContain(model.FindEntityType(type)!.GetProperties(), p => new[] { "Point", "Amount", "Score", "Budget", "Safety", "Rank" }.Any(w => p.Name.Contains(w, StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public async Task Fixture_refuses_a_normal_tenant_context()
    {
        using var db = Context();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => FollowUpFixtures.AddMissingAsync(db, [], [], TestContext.Current.CancellationToken));
    }
}
