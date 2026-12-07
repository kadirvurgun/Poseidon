using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// REWARD-INCENTIVE-20261207 (57.01 Rev3). Schema "reward". Programs and nominations stay the 13.05 recognition records; this storage adds
// what the other two modes need. Narrative text (reasons, evidence references, proof references) is withheld from audit summaries.

// One material revision of a rubric or a catalog item. RootId groups the revisions; a published revision never changes (§17 paragraph:488).
public sealed class RewardDefinition : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid RootId { get; set; }
    public string Kind { get; set; } = RewardPolicy.Rubric;
    public string Code { get; set; } = "";
    public long RevisionNo { get; set; } = 1;
    public string State { get; set; } = RewardPolicy.Draft;
    public string ContentJson { get; set; } = "{}";
    // Everyone who wrote or submitted this revision (sorted GUID JSON). The list only grows.
    public string AuthorsJson { get; set; } = "[]";
    public Guid? PublishedBy { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    public DateTimeOffset? RetiredAt { get; set; }
    public Guid CreatedBy { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

// Reward settings of one recognition program. Editable only while the program is a draft; absent = RECOGNITION_ONLY.
public sealed class RewardProgramSetting : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid ProgramId { get; set; }
    public string Mode { get; set; } = RewardPolicy.RecognitionOnly;
    public string PrivacyMode { get; set; } = "PRIVATE";
    public Guid? RubricRevisionId { get; set; }
    public Guid? BudgetRef { get; set; }
    public decimal? BudgetAmount { get; set; }
    public string? Currency { get; set; }
    public decimal MaxPointsPerDecision { get; set; } = RewardPolicy.DefaultMaxPoints;
    public int AppealDays { get; set; } = RewardPolicy.DefaultAppealDays;
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

// The rubric review of one nomination. A decided review is immutable except that an appeal may supersede it.
public sealed class RewardReview : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid NominationId { get; set; }
    public Guid ProgramId { get; set; }
    public Guid? RubricRevisionId { get; set; }
    public Guid NomineeId { get; set; }
    public Guid NominatorId { get; set; }
    public string FingerprintsJson { get; set; } = "[]";
    public string DuplicateState { get; set; } = "NONE";
    public string AssignmentState { get; set; } = "UNASSIGNED";
    public Guid? ReviewerId { get; set; }
    public string EvidenceState { get; set; } = "UNVERIFIED";
    public long? EvidenceRevision { get; set; }
    public Guid? EvidenceVerifiedBy { get; set; }
    public string State { get; set; } = RewardPolicy.Open;
    public string? Decision { get; set; }
    public string ScoresJson { get; set; } = "[]";
    public decimal? ComputedPoints { get; set; }
    public string? Reason { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

// Append-only points ledger (57.01 §8). The balance is a projection; corrections are reversals linked to their credit.
public sealed class RewardLedgerEntry : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid ProgramId { get; set; }
    public Guid ReviewId { get; set; }
    public Guid RecipientId { get; set; }
    public string EntryType { get; set; } = RewardPolicy.Credit;
    public decimal SignedPoints { get; set; }
    public Guid? OriginalEntryId { get; set; }
    public Guid OperationId { get; set; }
    public string? Reason { get; set; }
    public Guid RecordedBy { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}

// Approved budget of a controlled-award program: available = amount - reserved - committed (§8 paragraph:252). Not money.
public sealed class RewardBudget : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid ProgramId { get; set; }
    public string Currency { get; set; } = "";
    public decimal Amount { get; set; }
    public decimal Reserved { get; set; }
    public decimal Committed { get; set; }
    public uint Version { get; set; }
}

// Finite stock of one published catalog revision.
public sealed class RewardStock : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid CatalogRevisionId { get; set; }
    public int Quantity { get; set; }
    public int Reserved { get; set; }
    public int Committed { get; set; }
    public uint Version { get; set; }
}

public sealed class RewardAward : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid ReviewId { get; set; }
    public Guid ProgramId { get; set; }
    public Guid RecipientId { get; set; }
    public Guid CatalogRevisionId { get; set; }
    public string Kind { get; set; } = "NON_MONETARY";
    public int Quantity { get; set; }
    public decimal UnitValue { get; set; }
    public decimal TotalValue { get; set; }
    public string Currency { get; set; } = "";
    public string State { get; set; } = "REQUESTED";
    public string DeliveryState { get; set; } = "NOT_REQUESTED";
    public Guid RequestedBy { get; set; }
    public Guid? ReservedBy { get; set; }
    public Guid? ApprovedBy { get; set; }
    public Guid? FulfilledBy { get; set; }
    public string? ProofRef { get; set; }
    public DateTimeOffset? ReceivedAt { get; set; }
    public string? ReturnProofRef { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

public sealed class RewardAppeal : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid ReviewId { get; set; }
    public Guid NominationId { get; set; }
    public Guid FiledBy { get; set; }
    public string Reason { get; set; } = "";
    public bool Late { get; set; }
    public string? LateReason { get; set; }
    public DateTimeOffset FiledAt { get; set; }
    public Guid? ReviewerId { get; set; }
    public string State { get; set; } = "OPEN";
    public string? Outcome { get; set; }
    public string? DecisionReason { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

// Append-only history of definitions, settings, reviews, awards and appeals.
public sealed class RewardEvent : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid SubjectId { get; set; }
    public long Revision { get; set; }
    public string SubjectKind { get; set; } = "";
    public string Action { get; set; } = "";
    public string State { get; set; } = "";
    public string? Reason { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}

public static class RewardStorage
{
    public const string Schema = "reward";
    public static readonly string[] SubjectKinds = ["RUBRIC", "CATALOG", "SETTINGS", "REVIEW", "AWARD", "APPEAL"];
    private static string In(IEnumerable<string> values) => string.Join(",", values.Select(v => "'" + v + "'"));

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<RewardDefinition>(b =>
        {
            b.ToTable("RewardDefinitions", Schema, t =>
            {
                t.HasCheckConstraint("CK_RewardDefinition_State", $"\"Kind\" IN ({In(RewardPolicy.DefinitionKinds)}) AND \"State\" IN ({In(RewardPolicy.DefinitionStates)}) AND \"RevisionNo\">0 AND \"Revision\">0");
                // A published revision names its approver, who never wrote or submitted it (RW-33).
                t.HasCheckConstraint("CK_RewardDefinition_Publisher", "\"State\" NOT IN ('PUBLISHED','RETIRED') OR (\"PublishedBy\" IS NOT NULL AND \"PublishedAt\" IS NOT NULL AND NOT (\"AuthorsJson\"::jsonb @> jsonb_build_array(\"PublishedBy\"::text)))");
            });
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.Kind, x.Code, x.RevisionNo }).IsUnique();
            // One working revision per root (409 WORKING_REVISION_EXISTS).
            b.HasIndex(x => new { x.TenantId, x.RootId }).IsUnique().HasFilter("\"State\" IN ('DRAFT','IN_REVIEW')").HasDatabaseName("IX_RewardDefinition_Working");
            b.Property(x => x.Kind).HasMaxLength(16); b.Property(x => x.Code).HasMaxLength(64); b.Property(x => x.State).HasMaxLength(16);
            b.Property(x => x.ContentJson).HasColumnType("text"); b.Property(x => x.AuthorsJson).HasColumnType("text"); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<RewardProgramSetting>(b =>
        {
            b.ToTable("RewardProgramSettings", Schema, t => t.HasCheckConstraint("CK_RewardProgramSetting",
                $"\"Mode\" IN ({In(RewardPolicy.Modes)}) AND \"PrivacyMode\" IN ({In(RewardPolicy.PrivacyModes)}) AND \"MaxPointsPerDecision\">0 AND \"MaxPointsPerDecision\"<=100 AND \"AppealDays\" BETWEEN 1 AND 90 AND \"Revision\">0 AND " +
                "(\"Mode\"='RECOGNITION_ONLY' OR \"RubricRevisionId\" IS NOT NULL) AND " +
                "((\"Mode\"='CONTROLLED_AWARD' AND \"BudgetRef\" IS NOT NULL AND \"BudgetAmount\">0 AND \"Currency\" IS NOT NULL) OR (\"Mode\"<>'CONTROLLED_AWARD' AND \"BudgetRef\" IS NULL AND \"BudgetAmount\" IS NULL AND \"Currency\" IS NULL))"));
            b.HasKey(x => new { x.TenantId, x.ProgramId });
            b.HasOne<RecognitionRecord>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProgramId }).HasConstraintName("FK_RewardProgramSetting_Program").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<RewardDefinition>().WithMany().HasForeignKey(x => new { x.TenantId, x.RubricRevisionId }).HasConstraintName("FK_RewardProgramSetting_Rubric").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Mode).HasMaxLength(24); b.Property(x => x.PrivacyMode).HasMaxLength(24); b.Property(x => x.Currency).HasMaxLength(3);
            b.Property(x => x.BudgetAmount).HasPrecision(18, 2); b.Property(x => x.MaxPointsPerDecision).HasPrecision(5, 2); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<RewardReview>(b =>
        {
            b.ToTable("RewardReviews", Schema, t =>
            {
                t.HasCheckConstraint("CK_RewardReview_State", $"\"State\" IN ({In(RewardPolicy.ReviewStates)}) AND \"AssignmentState\" IN ({In(RewardPolicy.AssignmentStates)}) AND " +
                    $"\"EvidenceState\" IN ({In(RewardPolicy.EvidenceStates)}) AND \"DuplicateState\" IN ({In(RewardPolicy.DuplicateStates)}) AND \"Revision\">0 AND " +
                    "(\"Decision\" IS NULL OR \"Decision\" IN ('APPROVE','REJECT')) AND (\"State\"='OPEN' OR (\"Decision\" IS NOT NULL AND \"DecidedBy\" IS NOT NULL AND \"DecidedAt\" IS NOT NULL)) AND " +
                    "(\"Decision\" IS DISTINCT FROM 'APPROVE' OR \"EvidenceState\"='VERIFIED')");
                // Nobody reviews, verifies or decides a nomination of themselves or one they wrote (RW-02, RW-03).
                t.HasCheckConstraint("CK_RewardReview_Independent", "\"NomineeId\"<>\"NominatorId\" AND (\"ReviewerId\" IS NULL OR (\"ReviewerId\"<>\"NomineeId\" AND \"ReviewerId\"<>\"NominatorId\")) AND " +
                    "(\"EvidenceVerifiedBy\" IS NULL OR (\"EvidenceVerifiedBy\"<>\"NomineeId\" AND \"EvidenceVerifiedBy\"<>\"NominatorId\")) AND (\"DecidedBy\" IS NULL OR \"DecidedBy\"=\"ReviewerId\")");
            });
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasOne<RecognitionRecord>().WithMany().HasForeignKey(x => new { x.TenantId, x.NominationId }).HasConstraintName("FK_RewardReview_Nomination").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<RewardDefinition>().WithMany().HasForeignKey(x => new { x.TenantId, x.RubricRevisionId }).HasConstraintName("FK_RewardReview_Rubric").OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.NominationId }).IsUnique().HasFilter("\"State\"<>'SUPERSEDED'").HasDatabaseName("IX_RewardReview_Active");
            b.HasIndex(x => new { x.TenantId, x.ProgramId });
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.AssignmentState).HasMaxLength(16); b.Property(x => x.EvidenceState).HasMaxLength(16); b.Property(x => x.DuplicateState).HasMaxLength(24);
            b.Property(x => x.Decision).HasMaxLength(16); b.Property(x => x.Reason).HasMaxLength(2000); b.Property(x => x.ComputedPoints).HasPrecision(12, 2);
            b.Property(x => x.ScoresJson).HasColumnType("text"); b.Property(x => x.FingerprintsJson).HasColumnType("text"); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<RewardLedgerEntry>(b =>
        {
            b.ToTable("RewardLedgerEntries", Schema, t => t.HasCheckConstraint("CK_RewardLedgerEntry",
                $"\"EntryType\" IN ({In(RewardPolicy.EntryTypes)}) AND ((\"EntryType\"='CREDIT' AND \"SignedPoints\">0 AND \"OriginalEntryId\" IS NULL) OR " +
                "(\"EntryType\"='REVERSAL' AND \"SignedPoints\"<0 AND \"OriginalEntryId\" IS NOT NULL) OR (\"EntryType\"='ADJUSTMENT' AND \"SignedPoints\"<>0)) AND \"RecordedBy\"<>\"RecipientId\""));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasOne<RewardReview>().WithMany().HasForeignKey(x => new { x.TenantId, x.ReviewId }).HasConstraintName("FK_RewardLedgerEntry_Review").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<RewardLedgerEntry>().WithMany().HasForeignKey(x => new { x.TenantId, x.OriginalEntryId }).HasConstraintName("FK_RewardLedgerEntry_Original").OnDelete(DeleteBehavior.Restrict);
            // Exactly one credit per decision, and an operation never applies twice (57.01 §8 paragraph:251).
            b.HasIndex(x => new { x.TenantId, x.ReviewId }).IsUnique().HasFilter("\"EntryType\"='CREDIT'").HasDatabaseName("IX_RewardLedgerEntry_OneCredit");
            b.HasIndex(x => new { x.TenantId, x.ReviewId, x.RecipientId, x.EntryType, x.OperationId }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.RecipientId });
            b.Property(x => x.EntryType).HasMaxLength(16); b.Property(x => x.SignedPoints).HasPrecision(12, 2); b.Property(x => x.Reason).HasMaxLength(2000);
        });
        model.Entity<RewardBudget>(b =>
        {
            b.ToTable("RewardBudgets", Schema, t => t.HasCheckConstraint("CK_RewardBudget", "\"Amount\">0 AND \"Reserved\">=0 AND \"Committed\">=0 AND \"Reserved\"+\"Committed\"<=\"Amount\""));
            b.HasKey(x => new { x.TenantId, x.ProgramId });
            b.HasOne<RewardProgramSetting>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProgramId }).HasConstraintName("FK_RewardBudget_Settings").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Currency).HasMaxLength(3); b.Property(x => x.Amount).HasPrecision(18, 2); b.Property(x => x.Reserved).HasPrecision(18, 2); b.Property(x => x.Committed).HasPrecision(18, 2);
            b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<RewardStock>(b =>
        {
            b.ToTable("RewardStocks", Schema, t => t.HasCheckConstraint("CK_RewardStock", "\"Quantity\">=0 AND \"Reserved\">=0 AND \"Committed\">=0 AND \"Reserved\"+\"Committed\"<=\"Quantity\""));
            b.HasKey(x => new { x.TenantId, x.CatalogRevisionId });
            b.HasOne<RewardDefinition>().WithMany().HasForeignKey(x => new { x.TenantId, x.CatalogRevisionId }).HasConstraintName("FK_RewardStock_Catalog").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<RewardAward>(b =>
        {
            b.ToTable("RewardAwards", Schema, t =>
            {
                t.HasCheckConstraint("CK_RewardAward_State", $"\"State\" IN ({In(RewardPolicy.AwardStates)}) AND \"DeliveryState\" IN ({In(RewardPolicy.DeliveryStates)}) AND " +
                    $"\"Kind\" IN ({In(RewardPolicy.CatalogKinds)}) AND \"Quantity\">=1 AND \"UnitValue\">=0 AND \"TotalValue\"=\"Quantity\"*\"UnitValue\" AND \"Revision\">0 AND " +
                    "(\"State\" NOT IN ('DELIVERED','RETURNED') OR (\"ProofRef\" IS NOT NULL AND \"ReceivedAt\" IS NOT NULL AND \"FulfilledBy\" IS NOT NULL)) AND (\"State\"<>'RETURNED' OR \"ReturnProofRef\" IS NOT NULL)");
                // The approver is neither the recipient nor the person who reserved; the deliverer is not the recipient (57.01 §14 paragraph:459-461).
                t.HasCheckConstraint("CK_RewardAward_Independent", "(\"ApprovedBy\" IS NULL OR (\"ApprovedBy\"<>\"RecipientId\" AND \"ApprovedBy\"<>\"ReservedBy\")) AND " +
                    "(\"FulfilledBy\" IS NULL OR \"FulfilledBy\"<>\"RecipientId\") AND \"RequestedBy\"<>\"RecipientId\"");
            });
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasOne<RewardReview>().WithMany().HasForeignKey(x => new { x.TenantId, x.ReviewId }).HasConstraintName("FK_RewardAward_Review").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<RewardDefinition>().WithMany().HasForeignKey(x => new { x.TenantId, x.CatalogRevisionId }).HasConstraintName("FK_RewardAward_Catalog").OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.ReviewId, x.RecipientId, x.CatalogRevisionId }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.ProgramId });
            b.Property(x => x.Kind).HasMaxLength(16); b.Property(x => x.State).HasMaxLength(24); b.Property(x => x.DeliveryState).HasMaxLength(32); b.Property(x => x.Currency).HasMaxLength(3);
            b.Property(x => x.UnitValue).HasPrecision(18, 2); b.Property(x => x.TotalValue).HasPrecision(18, 2); b.Property(x => x.ProofRef).HasMaxLength(200); b.Property(x => x.ReturnProofRef).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<RewardAppeal>(b =>
        {
            b.ToTable("RewardAppeals", Schema, t => t.HasCheckConstraint("CK_RewardAppeal", $"\"State\" IN ({In(RewardPolicy.AppealStates)}) AND \"Revision\">0 AND " +
                "(\"ReviewerId\" IS NULL OR \"ReviewerId\"<>\"FiledBy\") AND (\"DecidedBy\" IS NULL OR \"DecidedBy\"=\"ReviewerId\") AND " +
                "((\"State\" IN ('UPHELD','OVERTURNED','REASSESS')) = (\"Outcome\" IS NOT NULL AND \"Outcome\"=\"State\" AND \"DecidedBy\" IS NOT NULL)) AND (NOT \"Late\" OR \"LateReason\" IS NOT NULL)"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasOne<RewardReview>().WithMany().HasForeignKey(x => new { x.TenantId, x.ReviewId }).HasConstraintName("FK_RewardAppeal_Review").OnDelete(DeleteBehavior.Restrict);
            // At most one open appeal per decision (57.01 §14 paragraph:427).
            b.HasIndex(x => new { x.TenantId, x.ReviewId }).IsUnique().HasFilter("\"State\" IN ('OPEN','IN_REVIEW')").HasDatabaseName("IX_RewardAppeal_Open");
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Outcome).HasMaxLength(16); b.Property(x => x.Reason).HasMaxLength(2000); b.Property(x => x.LateReason).HasMaxLength(2000);
            b.Property(x => x.DecisionReason).HasMaxLength(2000); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<RewardEvent>(b =>
        {
            b.ToTable("RewardEvents", Schema, t => t.HasCheckConstraint("CK_RewardEvent", $"\"Revision\">0 AND \"SubjectKind\" IN ({In(SubjectKinds)})"));
            b.HasKey(x => new { x.TenantId, x.SubjectId, x.Revision });
            b.Property(x => x.SubjectKind).HasMaxLength(16); b.Property(x => x.Action).HasMaxLength(24); b.Property(x => x.State).HasMaxLength(24); b.Property(x => x.Reason).HasMaxLength(2000);
        });
    }

    private static readonly Dictionary<Type, string[]> Immutable = new()
    {
        [typeof(RewardDefinition)] = ["TenantId", "Id", "RootId", "Kind", "Code", "RevisionNo", "CreatedBy"],
        [typeof(RewardProgramSetting)] = ["TenantId", "ProgramId"],
        [typeof(RewardReview)] = ["TenantId", "Id", "NominationId", "ProgramId", "RubricRevisionId", "NomineeId", "NominatorId", "FingerprintsJson", "CreatedBy", "CreatedAt"],
        [typeof(RewardBudget)] = ["TenantId", "ProgramId", "Currency", "Amount"],
        [typeof(RewardStock)] = ["TenantId", "CatalogRevisionId", "Quantity"],
        // POSEIDON is no finance product: an award never changes its amount, value, currency or recipient (57.01 §3 paragraph:40).
        [typeof(RewardAward)] = ["TenantId", "Id", "ReviewId", "ProgramId", "RecipientId", "CatalogRevisionId", "Kind", "Quantity", "UnitValue", "TotalValue", "Currency", "RequestedBy", "CreatedAt"],
        [typeof(RewardAppeal)] = ["TenantId", "Id", "ReviewId", "NominationId", "FiledBy", "Reason", "Late", "LateReason", "FiledAt"],
    };

    // Called by PoseidonDbContext before audit projection.
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is RewardLedgerEntry or RewardEvent && e.State != EntityState.Added)) throw new InvalidOperationException("The reward ledger and reward history are append-only.");
        foreach (var e in changes.Where(e => Immutable.ContainsKey(e.Entity.GetType()) && e.State is EntityState.Deleted or EntityState.Modified))
        {
            if (e.State == EntityState.Deleted) throw new InvalidOperationException("Reward records are retained.");
            if (e.Properties.Any(p => p.IsModified && Immutable[e.Entity.GetType()].Contains(p.Metadata.Name) && !Equals(p.OriginalValue, p.CurrentValue)))
                throw new InvalidOperationException("The identity, amount and recipient of a reward record are immutable.");
            T Was<T>(string name) => (T)e.Property(name).OriginalValue!; T Is<T>(string name) => (T)e.Property(name).CurrentValue!;
            if (e.Entity is RewardDefinition)
            {
                static string[] Ids(string json) => JsonSerializer.Deserialize<string[]>(json) ?? [];
                if (Ids(Was<string>("AuthorsJson")).Except(Ids(Is<string>("AuthorsJson"))).Any()) throw new InvalidOperationException("An author of a reward definition cannot be removed.");
                if (Was<string>("ContentJson") != Is<string>("ContentJson") && Was<string>("State") != RewardPolicy.Draft) throw new InvalidOperationException("A submitted or published reward definition is immutable.");
            }
            if (e.Entity is RewardReview && Was<string>("State") != RewardPolicy.Open &&
                (Is<string>("State") != RewardPolicy.Superseded || e.Properties.Any(p => p.IsModified && p.Metadata.Name is not ("State" or "Revision" or "Version") && !Equals(p.OriginalValue, p.CurrentValue))))
                throw new InvalidOperationException("A decided reward review is immutable; an appeal may only supersede it.");
        }
    }
}
