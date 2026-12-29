using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence;

public sealed class TugOwner : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
}
public sealed class TugJob : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid VesselId { get; set; }
    public required string JobNumber { get; set; }
    public string? RequestSource { get; set; }
    public string? CustomerRef { get; set; }
    public string? AssistedVessel { get; set; }
    public string? AssistedVesselImo { get; set; }
    public string? JobType { get; set; }
    public DateTimeOffset? RequestedStart { get; set; }
    public DateTimeOffset? RequestedEnd { get; set; }
    public string? OperationArea { get; set; }
    public string? PickupPoint { get; set; }
    public string? DestinationPoint { get; set; }
    public decimal? RequiredBollardPull { get; set; }
    public int? RequiredTugCount { get; set; }
    public string? SpecialRequirements { get; set; }
    public string? Priority { get; set; }
    public Guid? RequestOwner { get; set; }
    public string? Notes { get; set; }
    public string SourceVersion { get; set; } = TugRequestPolicy.SourceVersion;
    public string Status { get; set; } = "Draft";
    public string Provenance { get; set; } = "UserDeclaredUnverified";
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    // DEV-081 lifecycle (60.02 §5). Cancel reason is narrative and never copied to audit summaries.
    public DateTimeOffset? SubmittedAt { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public string? CancelReason { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public TugRequestInputs Inputs() => new(CustomerRef, AssistedVessel, AssistedVesselImo, JobType, RequestedStart, RequestedEnd,
        OperationArea, PickupPoint, DestinationPoint, RequiredBollardPull?.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture),
        RequiredTugCount, SpecialRequirements, Priority, RequestOwner, Notes, RequestSource);
    public void Apply(TugRequestInputs x, DateTimeOffset savedAt) {
        SourceVersion = TugRequestPolicy.SourceVersion; RequestSource = x.RequestSource; CustomerRef = x.CustomerRef; AssistedVessel = x.AssistedVessel; AssistedVesselImo = x.AssistedVesselImo;
        JobType = x.JobType; RequestedStart = TugRequestPolicy.StoragePrecision(x.RequestedStart); RequestedEnd = TugRequestPolicy.StoragePrecision(x.RequestedEnd); OperationArea = x.OperationArea;
        PickupPoint = x.PickupPoint; DestinationPoint = x.DestinationPoint; TugRequestPolicy.TryBp(x.RequiredBollardPull, out var bp);
        RequiredBollardPull = bp; RequiredTugCount = x.RequiredTugCount; SpecialRequirements = x.SpecialRequirements;
        Priority = x.Priority; RequestOwner = x.RequestOwner; Notes = x.Notes; SavedAt = savedAt;
    }
    public TugJobRevision Snapshot(Guid? actor = null) => new() { ActorId = actor, TenantId = TenantId, VesselId = VesselId, JobId = Id, Revision = Revision,
        JobNumber = JobNumber, SourceVersion = SourceVersion, ContentJson = JsonSerializer.Serialize(Inputs()), Provenance = Provenance, SavedAt = SavedAt, JobState = Status, CancelReason = CancelReason };
}
public sealed class TugJobRevision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid JobId { get; set; }
    public long Revision { get; set; }
    public required string JobNumber { get; set; }
    public string SourceVersion { get; set; } = TugRequestPolicy.SourceVersion;
    public required string ContentJson { get; set; }
    public required string Provenance { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public string JobState { get; set; } = TugJobLifecycle.Draft;
    // Immutable copy of the cancellation narrative; never copied into audit summaries.
    public string? CancelReason { get; set; }
    // Who saved this revision. Null for revisions from before this was recorded; their writers are read from the command receipts.
    public Guid? ActorId { get; set; }
}

// UAT-QA-016: the one-time renumbering of jobs that still carried a GUID number, written by the migration that did it
// (system action, append-only). It keeps which old number became which new one, so printed or exported old numbers stay traceable.
// It is the explicit equivalent audit of that controlled migration step: ReassignedBy names the system actor ("system:migration"),
// CorrelationId the migration, Reason the cause and JobStatus the state the job had (closed and cancelled jobs are renumbered too).
public sealed class TugJobNumberReassignment : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid JobId { get; set; }
    public required string OldNumber { get; set; }
    public required string NewNumber { get; set; }
    public required string Reason { get; set; }
    public required string JobStatus { get; set; }
    public required string ReassignedBy { get; set; }
    public required string CorrelationId { get; set; }
    public DateTimeOffset ReassignedAt { get; set; }
}

// Append-only steps of closing a job: the request with the answers to the company rule, then CLOSE, RETURN or WITHDRAW.
public sealed class TugJobClosure : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public Guid JobId { get; set; }
    public long Sequence { get; set; }
    public long JobRevision { get; set; }
    public string Action { get; set; } = TugJobClosurePolicy.Request;
    public string? Outcome { get; set; }
    public string? Note { get; set; }
    public string? Reason { get; set; }
    public Guid RuleId { get; set; }
    public long RuleRevision { get; set; }
    public string AnswersJson { get; set; } = "[]";
    // The executions the request was written about (id, revision, state).
    public string ExecutionsJson { get; set; } = "[]";
    public string AuthorsJson { get; set; } = "[]";
    public Guid ActorId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}

// Read adapter for actual controlled assignment observations. No assignment/dispatch writer
// or fabricated fixtures: policy/authorized human decision integration remains a separate gate.
public sealed class TugAssignment : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid VesselId { get; set; } // request's context
    public Guid JobId { get; set; }
    public Guid TugId { get; set; }
    public long JobRevision { get; set; }
    public required string DecisionReference { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}

internal static class TugStorage
{
    internal static void Configure(ModelBuilder model) {
        model.Entity<TugOwner>(b => {
            b.ToTable("Owners", "tug"); b.HasKey(x => new { x.TenantId, x.VesselId, x.Id });
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<TugJob>(b => {
            b.ToTable("Jobs", "tug", t => {
                t.HasCheckConstraint("CK_TugJob_State", "\"Status\" IN ('Draft', 'Submitted', 'Cancelled', 'Closed') AND (\"Status\" = 'Closed') = (\"ClosedAt\" IS NOT NULL) AND (\"Status\" <> 'Submitted' OR \"SubmittedAt\" IS NOT NULL) AND (\"Status\" <> 'Cancelled' OR \"CancelledAt\" IS NOT NULL AND \"CancelReason\" IS NOT NULL)");
                t.HasCheckConstraint("CK_TugJob_Window", "\"RequestedEnd\" IS NULL OR \"RequestedStart\" IS NULL OR \"RequestedEnd\" >= \"RequestedStart\"");
                t.HasCheckConstraint("CK_TugJob_Count", "\"RequiredTugCount\" IS NULL OR \"RequiredTugCount\" BETWEEN 1 AND 1000");
                t.HasCheckConstraint("CK_TugJob_BP", "\"RequiredBollardPull\" IS NULL OR \"RequiredBollardPull\" >= 0");
            });
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasAlternateKey(x => new { x.TenantId, x.VesselId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.JobNumber }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.RequestedStart });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.Status, x.RequestedStart });
            b.Property(x => x.CancelReason).HasMaxLength(TugJobLifecycle.ReasonMax);
            b.Property(x => x.JobNumber).HasMaxLength(40); b.Property(x => x.RequiredBollardPull).HasPrecision(10, 2);
            b.Property(x => x.Version).IsRowVersion();
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<TugOwner>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.RequestOwner }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<TugJobNumberReassignment>(b => {
            b.ToTable("JobNumberReassignments", "tug"); b.HasKey(x => new { x.TenantId, x.JobId });
            b.Property(x => x.OldNumber).HasMaxLength(40); b.Property(x => x.NewNumber).HasMaxLength(40); b.Property(x => x.Reason).HasMaxLength(120);
            b.Property(x => x.JobStatus).HasMaxLength(20); b.Property(x => x.ReassignedBy).HasMaxLength(80); b.Property(x => x.CorrelationId).HasMaxLength(150);
            b.HasIndex(x => new { x.TenantId, x.OldNumber }).IsUnique();
            b.HasOne<TugJob>().WithMany().HasForeignKey(x => new { x.TenantId, x.JobId }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<TugJobRevision>(b => {
            b.ToTable("JobRevisions", "tug", t => t.HasCheckConstraint("CK_TugJobRevision_State", "\"JobState\" IN ('Draft', 'Submitted', 'Cancelled', 'Closed')"));
            b.Property(x => x.JobState).HasMaxLength(20).HasDefaultValue(TugJobLifecycle.Draft); b.Property(x => x.CancelReason).HasMaxLength(TugJobLifecycle.ReasonMax); b.HasKey(x => new { x.TenantId, x.VesselId, x.JobId, x.Revision });
            b.Property(x => x.JobNumber).HasMaxLength(40); b.Property(x => x.ContentJson).HasColumnType("jsonb");
            b.HasOne<TugJob>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.JobId })
                .HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<TugJobClosure>(b => {
            b.ToTable("JobClosures", "tug", t => t.HasCheckConstraint("CK_TugJobClosure_State", "\"Sequence\" > 0 AND \"JobRevision\" > 0 AND \"RuleRevision\" > 0 AND \"Action\" IN ('REQUEST', 'CLOSE', 'RETURN', 'WITHDRAW') AND " +
                "(\"Action\" = 'REQUEST') = (\"Outcome\" IS NOT NULL) AND (\"Action\" = 'REQUEST') = (\"Note\" IS NOT NULL) AND (\"Action\" <> 'REQUEST') = (\"Reason\" IS NOT NULL) AND (\"Outcome\" IS NULL OR \"Outcome\" IN ('COMPLETED', 'ABORTED')) AND " +
                "\"ActorId\" <> '00000000-0000-0000-0000-000000000000'::uuid AND (\"Action\" NOT IN ('CLOSE', 'RETURN') OR position(\"ActorId\"::text in \"AuthorsJson\") = 0)"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasIndex(x => new { x.TenantId, x.VesselId, x.JobId, x.Sequence }).IsUnique();
            b.Property(x => x.Action).HasMaxLength(10); b.Property(x => x.Outcome).HasMaxLength(10); b.Property(x => x.Note).HasMaxLength(TugJobClosurePolicy.NoteMax); b.Property(x => x.Reason).HasMaxLength(1000);
            b.Property(x => x.AnswersJson).HasColumnType("text"); b.Property(x => x.ExecutionsJson).HasColumnType("text"); b.Property(x => x.AuthorsJson).HasColumnType("text");
            b.HasOne<TugJobRevision>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.JobId, x.JobRevision }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CompanyRule>().WithMany().HasForeignKey(x => new { x.TenantId, x.RuleId }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<TugAssignment>(b => {
            b.ToTable("Assignments", "tug"); b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.JobId, x.TugId }).IsUnique();
            b.Property(x => x.DecisionReference).HasMaxLength(200);
            b.HasOne<TugJobRevision>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.JobId, x.JobRevision }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.TugId }).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
