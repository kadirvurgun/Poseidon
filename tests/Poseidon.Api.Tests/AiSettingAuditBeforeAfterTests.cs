using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// PR #82 CI gate regression (run 50946437916, commit 171ee29b): AiSettingsSave left three AUDIT_BEFORE_AFTER_UNPROVEN rows because
// TenantAiSetting carried only the database row version. The application revision (1 on the first save, +1 later) now stands on both
// sides of every row. Projection-only EF tracking through the unchanged CriticalWriteCoverageCapture.BeforeAfter rule: no connection opens.
[Trait("Requirement", "UXF-02")]
public sealed class AiSettingAuditBeforeAfterTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly DateTimeOffset T0 = new(2026, 12, 22, 0, 0, 0, TimeSpan.Zero);

    private static PoseidonDbContext Db()
    {
        var options = new DbContextOptionsBuilder<PoseidonDbContext>();
        options.UseNpgsql(_ => { });
        return new PoseidonDbContext(options.Options, Tenant, new("synthetic-projection", "System", "synthetic-projection"));
    }

    private static (AuditEvent Row, Dictionary<string, JsonElement> Fields) Row(EntityEntry entry, string command = "AiSettingsSave")
    {
        var type = typeof(PoseidonDbContext).Assembly.GetType("Poseidon.Persistence.AuditMetadata", throwOnError: true)!;
        var projection = type.GetMethod("From", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [entry, null, new AuditCommandContext(command, "PREPARATION_COMMAND"), true])!;
        T? Get<T>(string name) => (T?)type.GetProperty(name)!.GetValue(projection);
        var row = new AuditEvent
        {
            Id = Guid.NewGuid(), TenantId = Tenant, ActorId = "synthetic", ActorType = "User", Action = entry.State.ToString(),
            EntityType = entry.Metadata.ClrType.Name, EntityId = "synthetic", CorrelationId = "synthetic-ai-setting-correlation",
            ResourceId = Get<Guid?>("ResourceId"), VesselId = Get<Guid?>("VesselId"),
            BeforeVersion = entry.State == EntityState.Modified && entry.Metadata.FindProperty("Version") != null ? (uint?)entry.Property("Version").OriginalValue : null,
            BeforeRevision = Get<long?>("BeforeRevision"), AfterRevision = Get<long?>("AfterRevision"), ChangeSummary = Get<string>("Summary")
        };
        using var summary = JsonDocument.Parse(row.ChangeSummary!);
        return (row, summary.RootElement.EnumerateArray().ToDictionary(x => x.GetProperty("field").GetString()!, x => x.Clone(), StringComparer.Ordinal));
    }

    private static bool Proven(EntityEntry entry, string command = "AiSettingsSave") { var (row, fields) = Row(entry, command); return CriticalWriteCoverageCapture.BeforeAfter(row, new HashSet<(string, Guid, Guid?)>(), fields); }

    [Fact]
    public void The_first_save_and_every_later_switch_change_prove_before_and_after()
    {
        using var db = Db();
        var first = db.Entry(new TenantAiSetting { TenantId = Tenant, TranslationEnabled = false, ChatEnabled = false, UpdatedBy = Guid.NewGuid(), UpdatedAt = T0, Revision = 1 });
        first.State = EntityState.Added;
        Assert.True(Proven(first));
        Assert.Equal((null, 1L), (Row(first).Row.BeforeRevision, Row(first).Row.AfterRevision));

        var stored = new TenantAiSetting { TenantId = Guid.NewGuid(), TranslationEnabled = false, ChatEnabled = false, UpdatedBy = Guid.NewGuid(), UpdatedAt = T0, Revision = 1, Version = 7 };
        var entry = db.Attach(stored);
        stored.TranslationEnabled = true; stored.Revision = 2; entry.DetectChanges();
        Assert.Equal(EntityState.Modified, entry.State);
        var (row, fields) = Row(entry);
        Assert.Equal((1L, 2L), (row.BeforeRevision, row.AfterRevision));
        Assert.Equal(("false", "true"), (fields["TranslationEnabled"].GetProperty("before").GetString(), fields["TranslationEnabled"].GetProperty("after").GetString()));
        Assert.True(Proven(entry));
    }

    // Run 50980723817 (commit f0d0d1a2): the Deleted row of DeleteIntegrationProfile had no after revision. It now carries its last revision on both sides.
    [Fact]
    public void A_deleted_integration_profile_keeps_its_last_revision_on_both_sides()
    {
        using var db = Db();
        var profile = new IntegrationProfile { TenantId = Tenant, Id = Guid.NewGuid(), CompanyId = Guid.NewGuid(), Name = "FICTIONAL webhook", ConnectorType = Poseidon.Domain.IntegrationProfilePolicy.Webhook,
            Direction = Poseidon.Domain.IntegrationProfilePolicy.Outbound, Status = Poseidon.Domain.IntegrationProfilePolicy.Disabled, Revision = 3, CreatedAt = T0, UpdatedAt = T0 };
        var entry = db.Attach(profile); entry.State = EntityState.Deleted;
        var (row, _) = Row(entry, "DeleteIntegrationProfile");
        Assert.Equal(("Deleted", 3L, 3L), (row.Action, row.BeforeRevision, row.AfterRevision));
        Assert.True(Proven(entry, "DeleteIntegrationProfile"));
    }
}