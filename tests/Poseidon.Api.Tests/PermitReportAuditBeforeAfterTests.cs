using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// Wave 10 CI gate regression (run 47585979283, AUDIT_BEFORE_AFTER_UNPROVEN): PermitIsolationRecord left three unproven
// WorkPermitIsolation rows (APPLY, VERIFY, REMOVE) and ReportRunCreate one unproven ReportRun row. Rows are checked through the
// unchanged CriticalWriteCoverageCapture.BeforeAfter rule. Projection-only EF tracking: no connection, no SaveChanges, no persisted rows.
[Trait("Requirement", "PTW-50.01-N19-N39")]
public sealed class PermitReportAuditBeforeAfterTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Vessel = Guid.NewGuid();
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly HashSet<(string, Guid, Guid?)> NoCommittedVersion = [];

    private static PoseidonDbContext Db()
    {
        var options = new DbContextOptionsBuilder<PoseidonDbContext>();
        options.UseNpgsql(_ => { });
        return new PoseidonDbContext(options.Options, Tenant, new("synthetic-projection", "System", "synthetic-projection"));
    }

    // Mirrors the audited SaveChanges row construction for a non-receipt entry.
    private static (AuditEvent Row, Dictionary<string, JsonElement> Fields) Row(EntityEntry entry, string command, string reason)
    {
        var type = typeof(PoseidonDbContext).Assembly.GetType("Poseidon.Persistence.AuditMetadata", throwOnError: true)!;
        var projection = type.GetMethod("From", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [entry, null, new AuditCommandContext(command, reason), true])!;
        T? Get<T>(string name) => (T?)type.GetProperty(name)!.GetValue(projection);
        var row = new AuditEvent
        {
            Id = Guid.NewGuid(), TenantId = Tenant, ActorId = "synthetic", ActorType = "User", Action = entry.State.ToString(),
            EntityType = entry.Metadata.ClrType.Name, EntityId = "synthetic", CorrelationId = "synthetic-wave10-correlation",
            ResourceId = Get<Guid?>("ResourceId"), VesselId = Get<Guid?>("VesselId"),
            BeforeVersion = entry.State == EntityState.Modified && entry.Metadata.FindProperty("Version") != null ? (uint?)entry.Property("Version").OriginalValue : null,
            BeforeRevision = Get<long?>("BeforeRevision"), AfterRevision = Get<long?>("AfterRevision"), ChangeSummary = Get<string>("Summary")
        };
        using var summary = JsonDocument.Parse(row.ChangeSummary!);
        return (row, summary.RootElement.EnumerateArray().ToDictionary(x => x.GetProperty("field").GetString()!, x => x.Clone(), StringComparer.Ordinal));
    }

    private static WorkPermit Permit(long revision) => new()
    {
        TenantId = Tenant, VesselId = Vessel, Id = Guid.NewGuid(), PermitNo = "FICTIONAL-PTW-1", Revision = revision, State = PermitToWorkPolicy.Draft,
        ContentJson = "{}", Hash = new string('a', 64), ActorId = Guid.NewGuid(), SavedAt = T0, Version = 11
    };
    private static WorkPermitIsolation Point(WorkPermit permit, string state) => new()
    {
        TenantId = Tenant, VesselId = Vessel, PermitId = permit.Id, Id = Guid.NewGuid(), Description = "FICTIONAL breaker 3", Method = "FICTIONAL lock 12",
        State = state, AddedBy = Guid.NewGuid(), Version = 7
    };

    [Theory]
    [InlineData(PermitToWorkPolicy.Planned, PermitToWorkPolicy.Applied)]
    [InlineData(PermitToWorkPolicy.Applied, PermitToWorkPolicy.Verified)]
    [InlineData(PermitToWorkPolicy.Verified, PermitToWorkPolicy.Removed)]
    public void A_changed_isolation_point_carries_the_permit_revision_step_of_the_same_command(string from, string to)
    {
        using var db = Db();
        var permit = Permit(4); var point = Point(permit, from);
        db.Attach(permit); var entry = db.Attach(point);
        point.State = to; permit.Revision++;
        db.ChangeTracker.DetectChanges();
        Assert.Equal(EntityState.Modified, entry.State);

        var (row, fields) = Row(entry, "PermitIsolationRecord", "HUMAN_REVIEW_WORKFLOW");
        Assert.Equal((permit.Id, Vessel), (row.ResourceId!.Value, row.VesselId!.Value));
        Assert.Equal((4L, 5L), (row.BeforeRevision!.Value, row.AfterRevision!.Value));
        Assert.Equal((from, to), (fields["State"].GetProperty("before").GetString(), fields["State"].GetProperty("after").GetString()));
        Assert.True(CriticalWriteCoverageCapture.BeforeAfter(row, NoCommittedVersion, fields));
        Assert.DoesNotContain("FICTIONAL", row.ChangeSummary);
    }

    [Fact]
    public void An_added_isolation_point_has_no_before_side_and_the_new_permit_revision()
    {
        using var db = Db();
        var permit = Permit(2); db.Attach(permit); permit.Revision++;
        var entry = db.Entry(Point(permit, PermitToWorkPolicy.Planned)); entry.State = EntityState.Added;
        db.ChangeTracker.DetectChanges();
        var (row, fields) = Row(entry, "PermitIsolationRecord", "HUMAN_REVIEW_WORKFLOW");
        Assert.Null(row.BeforeRevision); Assert.Equal(3L, row.AfterRevision);
        Assert.True(CriticalWriteCoverageCapture.BeforeAfter(row, NoCommittedVersion, fields));
    }

    [Fact]
    public void A_point_change_without_a_permit_revision_step_claims_no_lineage()
    {
        using var db = Db();
        var permit = Permit(4); var point = Point(permit, PermitToWorkPolicy.Planned);
        db.Attach(permit); var entry = db.Attach(point);
        point.State = PermitToWorkPolicy.Applied;
        db.ChangeTracker.DetectChanges();
        var (row, fields) = Row(entry, "PermitIsolationRecord", "HUMAN_REVIEW_WORKFLOW");
        Assert.Null(row.BeforeRevision); Assert.Null(row.AfterRevision);
        Assert.False(CriticalWriteCoverageCapture.BeforeAfter(row, NoCommittedVersion, fields));
    }

    [Theory]
    [InlineData(ReportDesignPolicy.Manual, "ReportRunCreate")]
    [InlineData(ReportDesignPolicy.Scheduled, "ReportDueRunsProduce")]
    public void A_stored_report_run_is_bound_to_its_definition(string trigger, string command)
    {
        using var db = Db();
        var definition = Guid.NewGuid();
        var run = new ReportRun { TenantId = Tenant, Id = Guid.NewGuid(), DefinitionId = definition, RequestedBy = Guid.NewGuid(), Trigger = trigger, ProducedAt = T0, ResultJson = "{\"rows\":[\"FICTIONAL\"]}" };
        var entry = db.Entry(run); entry.State = EntityState.Added;
        var (row, fields) = Row(entry, command, "PREPARATION_COMMAND");
        Assert.Equal(definition, row.ResourceId);
        Assert.Null(row.VesselId);
        Assert.Equal("OwnerReference", fields["Binding"].GetProperty("after").GetString());
        Assert.True(CriticalWriteCoverageCapture.BeforeAfter(row, NoCommittedVersion, fields));
        Assert.DoesNotContain("FICTIONAL", row.ChangeSummary);

        // A retention removal keeps the binding as its before side.
        entry.State = EntityState.Deleted;
        var (removed, removedFields) = Row(entry, command, "PREPARATION_COMMAND");
        Assert.Equal("OwnerReference", removedFields["Binding"].GetProperty("before").GetString());
        Assert.True(CriticalWriteCoverageCapture.BeforeAfter(removed, NoCommittedVersion, removedFields));
    }

    // NP-10: the e-mail delivery of a scheduled run carries its revision step and closed state; the recipient is never in the audit summary.
    [Fact]
    [Trait("Requirement", "NP-10")]
    public void A_report_delivery_carries_its_state_step_and_withholds_the_recipient()
    {
        using var db = Db();
        var delivery = new ReportRunDelivery { TenantId = Tenant, Id = Guid.NewGuid(), RunId = Guid.NewGuid(), OwnerId = Guid.NewGuid(), State = ReportDesignPolicy.DeliveryPending,
            NextAttemptAt = T0, CreatedAt = T0, Revision = 1, Version = 3 };
        var added = db.Entry(delivery); added.State = EntityState.Added;
        var (created, createdFields) = Row(added, "ReportDueRunsProduce", "PREPARATION_COMMAND");
        Assert.Equal((delivery.RunId, (long?)null, 1L), (created.ResourceId!.Value, created.BeforeRevision, created.AfterRevision!.Value));
        Assert.Equal("ValuesWithheld", createdFields["Recipient"].GetProperty("evidence").GetString());
        Assert.True(CriticalWriteCoverageCapture.BeforeAfter(created, NoCommittedVersion, createdFields));

        added.State = EntityState.Detached;
        var entry = db.Attach(delivery);
        delivery.State = ReportDesignPolicy.DeliverySent; delivery.CompletedAt = T0; delivery.NextAttemptAt = null; delivery.Attempts = 1; delivery.Revision++;
        db.ChangeTracker.DetectChanges();
        var (row, fields) = Row(entry, "ReportScheduleDelivery", "PREPARATION_COMMAND");
        Assert.Equal((1L, 2L), (row.BeforeRevision!.Value, row.AfterRevision!.Value));
        Assert.Equal(("PENDING", "SENT"), (fields["State"].GetProperty("before").GetString(), fields["State"].GetProperty("after").GetString()));
        Assert.True(CriticalWriteCoverageCapture.BeforeAfter(row, NoCommittedVersion, fields));
    }

    // NP-10: the report e-mail names the report, the time, the row count and the link, and nothing of the rows.
    [Theory]
    [Trait("Requirement", "NP-10")]
    [InlineData("tr", "POSEIDON zamanlanmış rapor: FICTIONAL rapor", "Satır sayısı: 7")]
    [InlineData("en", "POSEIDON scheduled report: FICTIONAL rapor", "Rows: 7")]
    public void The_report_mail_carries_no_row_and_links_to_the_ready_reports(string language, string subject, string rows)
    {
        var mail = ReportMail.Compose("owner@example.invalid", language, "FICTIONAL rapor\r\nBcc: x@example.invalid", T0, ReportDesignPolicy.Ready, null, 7, "https://poseidon.example.invalid/");
        Assert.StartsWith(subject, mail.Subject);
        Assert.DoesNotContain("\n", mail.Subject);
        Assert.Contains(rows, mail.Body);
        Assert.Contains("https://poseidon.example.invalid/app/scheduled-reports", mail.Body);
        Assert.Contains("2026-12-01 00:00 UTC", mail.Body);
        var refused = ReportMail.Compose("owner@example.invalid", language, null, T0, ReportDesignPolicy.Refused, ReportDesignPolicy.OwnerUnavailable, 0, "https://poseidon.example.invalid");
        Assert.Contains(ReportDesignPolicy.OwnerUnavailable, refused.Body);
    }
}
