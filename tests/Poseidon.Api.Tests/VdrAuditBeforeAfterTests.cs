using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// CI run 50709554682 (commit 092bbaca) gate regression: AUDIT_BEFORE_AFTER_UNPROVEN on VDR rows without a revision column
// (source package, derived copy, case link, timeline entry, test task, annual test) and on a decided review without its
// before revision. Rows are checked through the unchanged CriticalWriteCoverageCapture.BeforeAfter rule.
// Projection-only EF tracking: no connection, no SaveChanges, no persisted rows.
[Trait("Requirement", "PS-VDR-AN-01-G18")]
public sealed class VdrAuditBeforeAfterTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Vessel = Guid.NewGuid();
    private static readonly HashSet<(string, Guid, Guid?)> NoCommittedVersion = [];

    private static PoseidonDbContext Db()
    {
        var options = new DbContextOptionsBuilder<PoseidonDbContext>();
        options.UseNpgsql(_ => { });
        return new PoseidonDbContext(options.Options, Tenant, new("synthetic-projection", "System", "synthetic-projection"));
    }

    // Mirrors the audited SaveChanges row construction for a non-receipt entry.
    private static (AuditEvent Row, Dictionary<string, JsonElement> Fields) Row(EntityEntry entry, string command)
    {
        var type = typeof(PoseidonDbContext).Assembly.GetType("Poseidon.Persistence.AuditMetadata", throwOnError: true)!;
        var projection = type.GetMethod("From", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [entry, null, new AuditCommandContext(command, "HUMAN_REVIEW_WORKFLOW"), true])!;
        T? Get<T>(string name) => (T?)type.GetProperty(name)!.GetValue(projection);
        var row = new AuditEvent
        {
            Id = Guid.NewGuid(), TenantId = Tenant, ActorId = "synthetic", ActorType = "User", Action = entry.State.ToString(),
            EntityType = entry.Metadata.ClrType.Name, EntityId = "synthetic", CorrelationId = "synthetic-vdr-correlation",
            ResourceId = Get<Guid?>("ResourceId"), VesselId = Get<Guid?>("VesselId"),
            BeforeVersion = entry.State == EntityState.Modified && entry.Metadata.FindProperty("Version") != null ? (uint?)entry.Property("Version").OriginalValue : null,
            BeforeRevision = Get<long?>("BeforeRevision"), AfterRevision = Get<long?>("AfterRevision"), ChangeSummary = Get<string>("Summary")
        };
        using var summary = JsonDocument.Parse(row.ChangeSummary!);
        return (row, summary.RootElement.EnumerateArray().ToDictionary(x => x.GetProperty("field").GetString()!, x => x.Clone(), StringComparer.Ordinal));
    }

    private static void Proven(EntityEntry entry, string command, long? before, long after)
    {
        var (row, fields) = Row(entry, command);
        Assert.Equal((before, (long?)after), (row.BeforeRevision, row.AfterRevision));
        Assert.True(CriticalWriteCoverageCapture.BeforeAfter(row, NoCommittedVersion, fields));
        Assert.DoesNotContain("FICTIONAL", row.ChangeSummary);
    }

    [Fact]
    public void Insert_only_vdr_rows_carry_step_one()
    {
        using var db = Db();
        Proven(db.Add(new VdrCaseLink { TenantId = Tenant, VesselId = Vessel, Id = Guid.NewGuid(), CaseId = Guid.NewGuid(), Reason = "FICTIONAL reason" }), "VdrPackageRegister", null, 1);
        Proven(db.Add(new VdrTimelineEntry { TenantId = Tenant, VesselId = Vessel, Id = Guid.NewGuid(), CaseId = Guid.NewGuid(), Source = VdrPolicy.TugLog, TimeQuality = VdrPolicy.Approximate }), "VdrEntryRecord", null, 1);
        Proven(db.Add(new VdrAnnualTest { TenantId = Tenant, VesselId = Vessel, Id = Guid.NewGuid(), Result = VdrPolicy.TestFailed }), "VdrTestRecord", null, 1);
        Proven(db.Add(new VdrSourcePackage { TenantId = Tenant, VesselId = Vessel, Id = Guid.NewGuid(), State = VdrPolicy.Verifying, LocalRef = "FICTIONAL-ref" }), "VdrPackageRegister", null, 2);
        Proven(db.Add(new VdrDerivedCopy { TenantId = Tenant, VesselId = Vessel, Id = Guid.NewGuid(), State = "OPEN" }), "VdrCopyCreate", null, 1);
        Proven(db.Add(new VdrTestTask { TenantId = Tenant, VesselId = Vessel, Id = Guid.NewGuid(), Period = "2026" }), "VdrTestTaskOpen", null, 1);
    }

    [Theory]
    [InlineData(VdrPolicy.ReadyForReview, 4L)]
    [InlineData(VdrPolicy.Quarantined, 3L)]
    public void A_checked_package_moves_forward_from_verifying(string to, long step)
    {
        using var db = Db();
        var package = new VdrSourcePackage { TenantId = Tenant, VesselId = Vessel, Id = Guid.NewGuid(), State = VdrPolicy.Verifying, Version = 5 };
        var entry = db.Attach(package); package.State = to; package.ScanResult = "CLEAN";
        db.ChangeTracker.DetectChanges();
        Proven(entry, "VdrPackageCheck", 2, step);
    }

    [Fact]
    public void A_copy_keeps_its_step_while_chunks_arrive_and_advances_when_sealed()
    {
        using var db = Db();
        var copy = new VdrDerivedCopy { TenantId = Tenant, VesselId = Vessel, Id = Guid.NewGuid(), State = "OPEN", Version = 3 };
        var entry = db.Attach(copy); copy.SampleCount += 4; copy.ChunkCount += 1;
        db.ChangeTracker.DetectChanges();
        Proven(entry, "VdrCopyChunk", 1, 1);
        entry.State = EntityState.Unchanged; entry.OriginalValues.SetValues(entry.CurrentValues);
        copy.State = "SEALED"; db.ChangeTracker.DetectChanges();
        Proven(entry, "VdrCopySeal", 1, 2);
    }

    [Fact]
    public void A_closed_test_task_and_a_decided_review_carry_their_before_step()
    {
        using var db = Db();
        var task = new VdrTestTask { TenantId = Tenant, VesselId = Vessel, Id = Guid.NewGuid(), Period = "2026", Version = 2 };
        var taskEntry = db.Attach(task); task.State = "DONE"; task.ClosedByTestId = Guid.NewGuid();
        var review = new VdrReview { TenantId = Tenant, VesselId = Vessel, Id = Guid.NewGuid(), Revision = 2, State = VdrPolicy.ReviewSubmitted, Version = 9 };
        var reviewEntry = db.Attach(review); review.State = VdrPolicy.ReviewVerified; review.ReviewerId = Guid.NewGuid();
        db.ChangeTracker.DetectChanges();
        Proven(taskEntry, "VdrTestRecord", 1, 2);
        Proven(reviewEntry, "VdrReviewDecide", 2, 2);
    }

    // PS-VDR-AN-01-G22 phases 2-3: the company setting carries its revision; an intake its review step.
    [Fact]
    public void A_vdr_setting_and_an_automatic_intake_carry_before_and_after()
    {
        using var db = Db();
        Proven(db.Add(new VdrSetting { TenantId = Tenant, Id = Guid.NewGuid(), Revision = 3, ContentJson = "{}", Hash = new string('a', 64), ProposalReason = "FICTIONAL reason" }), "VdrSettingPropose", null, 3);
        var setting = new VdrSetting { TenantId = Tenant, Id = Guid.NewGuid(), Revision = 4, ContentJson = "{}", Hash = new string('b', 64), ProposalReason = "FICTIONAL reason", Version = 2 };
        var settingEntry = db.Attach(setting); setting.State = OfflinePolicySettingsPolicy.Approved; setting.DecidedBy = Guid.NewGuid(); setting.DecisionReason = "FICTIONAL decision";
        Proven(db.Add(new VdrIntake { TenantId = Tenant, VesselId = Vessel, Id = Guid.NewGuid(), State = VdrPolicy.IntakeUnreviewed, Sha256 = new string('c', 64), DeclaredSha256 = new string('c', 64), LocalRef = "FICTIONAL-ref" }), "VdrIntake", null, 1);
        var intake = new VdrIntake { TenantId = Tenant, VesselId = Vessel, Id = Guid.NewGuid(), State = VdrPolicy.IntakeUnreviewed, Sha256 = new string('d', 64), DeclaredSha256 = new string('d', 64), LocalRef = "FICTIONAL-ref", Version = 4 };
        var intakeEntry = db.Attach(intake); intake.State = VdrPolicy.IntakeRejected; intake.DecidedBy = Guid.NewGuid(); intake.DecisionNote = "FICTIONAL note";
        db.ChangeTracker.DetectChanges();
        Proven(settingEntry, "VdrSettingDecide", 4, 4);
        Proven(intakeEntry, "VdrIntakeDecide", 1, 3);
    }
}
