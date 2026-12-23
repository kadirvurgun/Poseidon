using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// OPEN-KNOWLEDGE: published results and card steps are never rewritten; a measurement changes once, by its review.
[Trait("Category", "Unit")]
[Trait("Requirement", "OPEN-KNOWLEDGE")]
public sealed class KnowledgeStorageGuardTests
{
    private static readonly Guid Tenant = Guid.Parse("00000000-0000-4000-8000-0000000a6311");
    private static void Refused<T>(T row, Action<T, PoseidonDbContext> change, string text) where T : class
    {
        using var db = new PoseidonDbContext(SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request"));
        db.Attach(row); change(row, db); Assert.Contains(text, Assert.Throws<InvalidOperationException>(() => db.SaveChanges()).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Published_measures_and_card_steps_are_immutable()
    {
        Refused(new SafetyCultureSnapshot { TenantId = Tenant, Id = Guid.NewGuid(), RuleId = Guid.NewGuid() }, (s, _) => s.Submissions = 12, "immutable");
        Refused(new SafetyCultureSnapshot { TenantId = Tenant, Id = Guid.NewGuid(), RuleId = Guid.NewGuid() }, (s, db) => db.Remove(s), "immutable");
        Refused(new LearningCardStep { TenantId = Tenant, CardId = Guid.NewGuid(), Revision = 1, Action = "SAVE", State = LearningCardPolicy.Draft }, (s, _) => s.Reason = "FICTIONAL", "immutable");
    }

    [Fact]
    public void A_submitted_card_keeps_its_text_and_every_change_appends_one_revision()
    {
        static LearningCard card(string state) => new() { TenantId = Tenant, Id = Guid.NewGuid(), Title = "FICTIONAL", Lesson = "FICTIONAL", State = state, Revision = 2 };
        Refused(card(LearningCardPolicy.Published), (c, _) => { c.Lesson = "FICTIONAL other"; c.Revision = 3; }, "keeps its text");
        Refused(card(LearningCardPolicy.Draft), (c, _) => c.Lesson = "FICTIONAL other", "append one revision"); Refused(card(LearningCardPolicy.Draft), (c, db) => db.Remove(c), "append one revision");
    }

    [Fact]
    public void A_measurement_is_reviewed_once_can_only_be_replaced_afterwards_and_keeps_its_numbers()
    {
        static ValueMeasurement row(string state) => new() { TenantId = Tenant, Id = Guid.NewGuid(), Measure = "TASK_SUCCESS", Reference = "FICTIONAL", RuleId = Guid.NewGuid(), State = state };
        Refused(row(CustomerValuePolicy.Recorded), (m, _) => m.Value = 99, "immutable"); Refused(row(CustomerValuePolicy.Confirmed), (m, _) => m.State = CustomerValuePolicy.Rejected, "immutable");
        Refused(row(CustomerValuePolicy.Recorded), (m, db) => db.Remove(m), "immutable"); Refused(row(CustomerValuePolicy.Recorded), (m, _) => m.State = CustomerValuePolicy.Replaced, "immutable");
        Refused(row(CustomerValuePolicy.Confirmed), (m, _) => { m.State = CustomerValuePolicy.Replaced; m.Value = 99; }, "immutable"); Refused(row(CustomerValuePolicy.Replaced), (m, _) => m.State = CustomerValuePolicy.Confirmed, "immutable");
    }
}
