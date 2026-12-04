using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// OPEN-KNOWLEDGE critical writes: each row of the five S1 operations must pass the unchanged CriticalWriteCoverageCapture.BeforeAfter rule, and no
// text of a card or a measurement reaches the audit. Projection-only; the real observation needs OpenKnowledgeApiTests (PostgreSQL).
[Trait("Requirement", "OPEN-KNOWLEDGE")]
public sealed class KnowledgeAuditContractTests
{
    private static readonly Guid Tenant = Guid.NewGuid(), Record = Guid.NewGuid();

    private static void Check<T>(T entity, string command, Action<T>? change = null) where T : class
    {
        var options = new DbContextOptionsBuilder<PoseidonDbContext>(); options.UseNpgsql(_ => { });
        using var db = new PoseidonDbContext(options.Options, Tenant, new("synthetic-projection", "System", "synthetic-projection"));
        var entry = db.Entry((object)entity); entry.State = change == null ? EntityState.Added : EntityState.Unchanged;
        if (change != null) { change(entity); entry.DetectChanges(); Assert.Equal(EntityState.Modified, entry.State); }
        var reason = S1SecurityContract.Operations.Single(o => o.OperationId == command).ReasonCode!;
        var type = typeof(PoseidonDbContext).Assembly.GetType("Poseidon.Persistence.AuditMetadata", throwOnError: true)!;
        var projection = type.GetMethod("From", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [entry, null, new AuditCommandContext(command, reason), true])!;
        TValue? get<TValue>(string name) => (TValue?)type.GetProperty(name)!.GetValue(projection);
        var row = new AuditEvent
        {
            Id = Guid.NewGuid(), TenantId = Tenant, ActorId = "synthetic", ActorType = "User", Action = entry.State.ToString(), EntityType = entry.Metadata.ClrType.Name, EntityId = "synthetic",
            CorrelationId = "synthetic-knowledge-correlation", ResourceId = get<Guid?>("ResourceId"), VesselId = get<Guid?>("VesselId"), BeforeVersion = change == null ? null : (uint?)entry.Property("Version").OriginalValue,
            BeforeRevision = get<long?>("BeforeRevision"), AfterRevision = get<long?>("AfterRevision"), ChangeSummary = get<string>("Summary")
        };
        using var summary = JsonDocument.Parse(row.ChangeSummary!);
        var fields = summary.RootElement.EnumerateArray().ToDictionary(x => x.GetProperty("field").GetString()!, x => x.Clone(), StringComparer.Ordinal);
        Assert.Equal((null, Record), (row.VesselId, row.ResourceId)); Assert.Equal("Tenant", fields["ScopeKind"].GetProperty("after").GetString());
        Assert.DoesNotContain("FICTIONAL", row.ChangeSummary, StringComparison.Ordinal);
        Assert.True(CriticalWriteCoverageCapture.BeforeAfter(row, new HashSet<(string, Guid, Guid?)>(), fields), $"{command} {row.EntityType}");
    }

    [Fact]
    public void Card_rows_prove_before_and_after_and_withhold_their_text()
    {
        static LearningCard card(string state) => new() { TenantId = Tenant, Id = Record, Title = "FICTIONAL title", Lesson = "FICTIONAL lesson", State = state, Revision = 2, Version = 17 };
        Check(card(LearningCardPolicy.Draft), "LearningCardSave"); Check(card(LearningCardPolicy.Draft), "LearningCardSave", c => { c.Lesson = "FICTIONAL other lesson"; c.Revision = 3; });
        Check(card(LearningCardPolicy.Draft), "LearningCardStepRecord", c => { c.State = LearningCardPolicy.Submitted; c.Revision = 3; });
        foreach (var (command, action) in new[] { ("LearningCardSave", "SAVE"), ("LearningCardStepRecord", "SUBMIT") })
            Check(new LearningCardStep { TenantId = Tenant, CardId = Record, Revision = 3, Action = action, State = LearningCardPolicy.Draft, ContentJson = "{\"lesson\":\"FICTIONAL\"}", Reason = "FICTIONAL reason", ActorId = Guid.NewGuid() }, command);
        Check(new LearningCardStep { TenantId = Tenant, CardId = Record, Revision = 3, Action = "PLAN_FOLLOW_UP", State = LearningCardPolicy.Published, Reason = "FICTIONAL reason", FollowUpDue = new(2027, 1, 5), ActorId = Guid.NewGuid() }, "LearningCardStepRecord");
    }

    [Fact]
    public void Measure_rows_prove_before_and_after_and_withhold_their_text()
    {
        Check(new SafetyCultureSnapshot { TenantId = Tenant, Id = Record, PeriodStart = new(2026, 11, 1), PeriodEnd = new(2026, 12, 1), RuleId = Guid.NewGuid(), RuleRevision = 1, ActorId = Guid.NewGuid() }, "SafetyCultureRefresh");
        static ValueMeasurement row() => new() { TenantId = Tenant, Id = Record, Measure = "TASK_SUCCESS", Mode = "SHIP", Phase = "BASELINE", RawJson = "{\"part\":6,\"total\":10}", Value = 60, Sample = 10, Reference = "FICTIONAL list", Note = "FICTIONAL note", RuleId = Guid.NewGuid(), RuleRevision = 1, ActorId = Guid.NewGuid(), Version = 17 };
        Check(row(), "ValueMeasurementRecord");
        Check(row(), "ValueMeasurementReview", m => { m.State = CustomerValuePolicy.Confirmed; m.ReviewedBy = Guid.NewGuid(); m.ReviewedAt = DateTimeOffset.UnixEpoch; m.ReviewReason = "FICTIONAL reason"; });
        // The value that a confirmed replacement takes out of the comparison is written by the same review.
        var confirmed = row(); confirmed.State = CustomerValuePolicy.Confirmed; confirmed.ReviewedBy = Guid.NewGuid(); confirmed.ReviewedAt = DateTimeOffset.UnixEpoch; confirmed.ReviewReason = "FICTIONAL reason";
        Check(confirmed, "ValueMeasurementReview", m => m.State = CustomerValuePolicy.Replaced);
        var successor = row(); successor.Replaces = Guid.NewGuid(); successor.ReplaceReason = "FICTIONAL reason of the replacement"; Check(successor, "ValueMeasurementRecord");
    }
}
