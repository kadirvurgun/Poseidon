using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// NP-14 payroll (user decision 15.12.2026): wage scales, monthly accounts (MLC Std A2.2.2), crew expense claims and allotments (Std A2.2.3-4).
// Its own schema; no ledger, journal, tax or social security table (ErpBoundaryArchitectureTests). The HR entities stay free of money fields.
public interface IPayrollHead : ITenantEntity
{
    Guid Id { get; }
    long Revision { get; set; }
    string State { get; set; }
}
// One version of the wage scale of a vessel (or of the company when VesselId is null). Approving a version supersedes the approved one before it.
public sealed class WageScale : IPayrollHead
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid SeriesId { get; set; }
    public int VersionNo { get; set; } = 1;
    public Guid? VesselId { get; set; }
    public string Title { get; set; } = "";
    public string Currency { get; set; } = "";
    public string? ProRataBasis { get; set; }
    public string? Notes { get; set; }
    public string State { get; set; } = PayrollPolicy.Draft;
    // SyntheticUnverified: the FICTIONAL demo draft; never submitted or approved until a person saves it (which makes it UserDeclaredUnverified).
    public string Provenance { get; set; } = "UserDeclaredUnverified";
    public string AuthorsJson { get; set; } = "[]";
    public Guid CreatedBy { get; set; }
    public Guid? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}
public sealed class WageScaleLine : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid ScaleId { get; set; }
    public int LineNo { get; set; }
    public string Rank { get; set; } = "";
    public string Component { get; set; } = "";
    public decimal MonthlyAmount { get; set; }
}
// The monthly account of one seafarer on one vessel. The scale, contract and days aboard it was computed from are kept with it; Gross, the totals
// and Net are null while anything is UNKNOWN (UnknownJson says why).
public sealed class PayrollStatement : IPayrollHead
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid VesselId { get; set; }
    public Guid PersonId { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public string? Currency { get; set; }
    public Guid? ScaleId { get; set; }
    public int? DaysOnBoard { get; set; }
    public int DaysInMonth { get; set; }
    public decimal? Gross { get; set; }
    public decimal? Earnings { get; set; }
    public decimal? Deductions { get; set; }
    public decimal? Reimbursed { get; set; }
    public decimal? Net { get; set; }
    public string UnknownJson { get; set; } = "[]";
    public string Fingerprint { get; set; } = "";
    public string? Notes { get; set; }
    public string State { get; set; } = PayrollPolicy.Draft;
    public string AuthorsJson { get; set; } = "[]";
    public Guid CreatedBy { get; set; }
    public Guid? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}
// One line of a monthly account. Amount is in the statement currency (null: no recorded rate); Original and OriginalCurrency are what was entered,
// RateId / Rate / RateOn / RateSource the recorded exchange rate used (MLC Std A2.2.2).
public sealed class PayrollStatementLine : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid StatementId { get; set; }
    public int LineNo { get; set; }
    public string Kind { get; set; } = "";
    public string Source { get; set; } = "";
    public string Description { get; set; } = "";
    public decimal? Amount { get; set; }
    public decimal Original { get; set; }
    public string OriginalCurrency { get; set; } = "";
    public Guid? RateId { get; set; }
    public decimal? Rate { get; set; }
    public DateOnly? RateOn { get; set; }
    public string? RateSource { get; set; }
    // Scale lines: the contract and the days paid; expense lines: the claim; allotment lines: the instruction.
    public Guid? ContractId { get; set; }
    public int? Days { get; set; }
    public Guid? ExpenseClaimId { get; set; }
    public Guid? AllotmentId { get; set; }
}
// A crew expense with its receipts (files of the same vessel from the secure upload). Approved by another person than its writers and the claimant;
// SETTLED once an approved monthly account paid it back.
public sealed class ExpenseClaim : IPayrollHead
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid VesselId { get; set; }
    public Guid PersonId { get; set; }
    public DateOnly SpentOn { get; set; }
    public string Category { get; set; } = "";
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "";
    public string ReceiptFileIdsJson { get; set; } = "[]";
    public string State { get; set; } = PayrollPolicy.Draft;
    public string AuthorsJson { get; set; } = "[]";
    public Guid CreatedBy { get; set; }
    public Guid? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public Guid? SettledStatementId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}
// The seafarer's allotment instruction (MLC Std A2.2.4: the seafarer chooses). Requested by the seafarer himself, confirmed or declined by the payroll
// office, ended by the seafarer. A confirmed instruction becomes an ALLOTMENT line of each monthly account it is in force for.
public sealed class Allotment : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid PersonId { get; set; }
    public Guid AccountId { get; set; }
    public string Beneficiary { get; set; } = "";
    public string Relationship { get; set; } = "";
    public string PayeeReference { get; set; } = "";
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "";
    public DateOnly ValidFrom { get; set; }
    public DateOnly? ValidTo { get; set; }
    public string State { get; set; } = PayrollPolicy.Requested;
    public DateTimeOffset RequestedAt { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecisionReason { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}
// One step of a scale, statement, claim or allotment with the content it had. Exactly one subject is set.
public sealed class PayrollEvent : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid? VesselId { get; set; }
    public Guid? ScaleId { get; set; }
    public Guid? StatementId { get; set; }
    public Guid? ExpenseClaimId { get; set; }
    public Guid? AllotmentId { get; set; }
    public long Revision { get; set; }
    public string Action { get; set; } = "";
    public string State { get; set; } = "";
    public string? Reason { get; set; }
    public string ContentJson { get; set; } = "{}";
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}

public static class PayrollStorage
{
    public const string Schema = "payroll";
    public static readonly string[] EventActions = ["CREATE", "EDIT", "REQUEST", "CONFIRM", "DECLINE", "END", "SETTLE", "RELEASE", .. PayrollPolicy.Actions];
    private static string In(IEnumerable<string> values) => SupplyStorage.In(values);
    private const string NotAuthor = "(\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)";
    private const int Money = 22;
    private const string Decided = "(\"State\" NOT IN ('APPROVED','SUPERSEDED','SETTLED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\" NOT IN ('DRAFT','SUBMITTED') OR \"ApprovedBy\" IS NULL)";

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<WageScale>(b =>
        {
            b.ToTable("WageScales", Schema, t => t.HasCheckConstraint("CK_WageScale_State", "\"Revision\">0 AND \"VersionNo\">0 AND \"State\" IN (" + In(PayrollPolicy.ScaleStates) + ") AND " + SupplyStorage.Currency("Currency") +
                " AND (\"ProRataBasis\" IS NULL OR \"ProRataBasis\" IN (" + In(PayrollPolicy.ProRataBases) + ")) AND (\"State\" IN ('DRAFT','REJECTED','WITHDRAWN') OR \"ProRataBasis\" IS NOT NULL) AND " + Decided +
                " AND (\"Provenance\"='UserDeclaredUnverified' OR \"Provenance\"='SyntheticUnverified' AND \"State\"='DRAFT') AND " + NotAuthor));
            b.HasKey(x => new { x.TenantId, x.Id }); b.Property(x => x.Version).IsRowVersion();
            b.HasIndex(x => new { x.TenantId, x.SeriesId, x.VersionNo }).IsUnique();
            // One approved and one open version per vessel (or the company).
            b.HasIndex([nameof(WageScale.TenantId), nameof(WageScale.VesselId)], "UX_WageScale_Approved").IsUnique().AreNullsDistinct(false).HasFilter("\"State\" = 'APPROVED'");
            b.HasIndex([nameof(WageScale.TenantId), nameof(WageScale.VesselId)], "UX_WageScale_Open").IsUnique().AreNullsDistinct(false).HasFilter("\"State\" IN ('DRAFT','SUBMITTED')");
            SupplyStorage.OfVessel(b, x => new { x.TenantId, x.VesselId }, "FK_WageScale_Vessel");
            b.Property(x => x.Title).HasMaxLength(200); b.Property(x => x.Currency).HasMaxLength(3); b.Property(x => x.ProRataBasis).HasMaxLength(16); b.Property(x => x.Notes).HasMaxLength(2000);
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Provenance).HasMaxLength(32); b.Property(x => x.AuthorsJson).HasColumnType("text");
        });
        model.Entity<WageScaleLine>(b =>
        {
            b.ToTable("WageScaleLines", Schema, t => t.HasCheckConstraint("CK_WageScaleLine_Values", "\"LineNo\">0 AND \"MonthlyAmount\">=0 AND length(btrim(\"Rank\"))>0 AND \"Component\" IN (" + In(PayrollPolicy.Components) + ")"));
            b.HasKey(x => new { x.TenantId, x.ScaleId, x.LineNo }); b.HasIndex(x => new { x.TenantId, x.ScaleId, x.Rank, x.Component }).IsUnique();
            b.HasOne<WageScale>().WithMany().HasForeignKey(x => new { x.TenantId, x.ScaleId }).HasConstraintName("FK_WageScaleLine_Head").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Rank).HasMaxLength(60); b.Property(x => x.Component).HasMaxLength(16); b.Property(x => x.MonthlyAmount).HasPrecision(Money, SupplyAmounts.PriceScale);
        });
        model.Entity<PayrollStatement>(b =>
        {
            b.ToTable("PayrollStatements", Schema, t =>
            {
                t.HasCheckConstraint("CK_PayrollStatement_State", "\"Revision\">0 AND \"Year\" BETWEEN 2000 AND 2100 AND \"Month\" BETWEEN 1 AND 12 AND \"State\" IN (" + In(PayrollPolicy.StatementStates) + ") AND " + Decided + " AND " + NotAuthor +
                    " AND (\"Currency\" IS NULL OR " + SupplyStorage.Currency("Currency") + ") AND \"DaysOnBoard\" BETWEEN 0 AND 31 AND \"DaysInMonth\" BETWEEN 0 AND 31");
                // A submitted or approved account is complete: every total is known and the net is not negative. UNKNOWN is never stored as zero.
                t.HasCheckConstraint("CK_PayrollStatement_Known", "\"State\" NOT IN ('SUBMITTED','APPROVED') OR \"Currency\" IS NOT NULL AND \"ScaleId\" IS NOT NULL AND \"DaysOnBoard\" IS NOT NULL AND \"Gross\" IS NOT NULL AND \"Earnings\" IS NOT NULL AND \"Deductions\" IS NOT NULL AND \"Reimbursed\" IS NOT NULL AND \"Net\">=0 AND \"UnknownJson\"='[]'");
            });
            b.HasKey(x => new { x.TenantId, x.Id }); b.Property(x => x.Version).IsRowVersion();
            b.HasIndex(x => new { x.TenantId, x.PersonId, x.Year, x.Month, x.VesselId }).HasDatabaseName("UX_PayrollStatement_Month").IsUnique().HasFilter("\"State\" IN ('DRAFT','SUBMITTED','APPROVED')");
            SupplyStorage.OfVessel(b, x => new { x.TenantId, x.VesselId }, "FK_PayrollStatement_Vessel");
            b.HasOne<Person>().WithMany().HasForeignKey(x => new { x.TenantId, x.PersonId }).HasPrincipalKey(p => new { p.TenantId, p.Id }).HasConstraintName("FK_PayrollStatement_Person").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<WageScale>().WithMany().HasForeignKey(x => new { x.TenantId, x.ScaleId }).HasConstraintName("FK_PayrollStatement_Scale").OnDelete(DeleteBehavior.Restrict);
            foreach (var p in new[] { nameof(PayrollStatement.Gross), nameof(PayrollStatement.Earnings), nameof(PayrollStatement.Deductions), nameof(PayrollStatement.Reimbursed), nameof(PayrollStatement.Net) })
                b.Property(p).HasPrecision(Money, SupplyAmounts.PriceScale);
            b.Property(x => x.Currency).HasMaxLength(3); b.Property(x => x.UnknownJson).HasColumnType("text"); b.Property(x => x.Fingerprint).HasMaxLength(64); b.Property(x => x.Notes).HasMaxLength(2000);
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.AuthorsJson).HasColumnType("text");
        });
        model.Entity<PayrollStatementLine>(b =>
        {
            b.ToTable("PayrollStatementLines", Schema, t => t.HasCheckConstraint("CK_PayrollStatementLine_Values", "\"LineNo\">0 AND \"Kind\" IN (" + In(PayrollPolicy.LineKinds) + ") AND \"Source\" IN (" + In(PayrollPolicy.LineSources) + ") AND \"Original\">=0 AND (\"Amount\" IS NULL OR \"Amount\">=0) AND " +
                SupplyStorage.Currency("OriginalCurrency") + " AND (\"RateId\" IS NULL)=(\"Rate\" IS NULL) AND (\"RateId\" IS NULL)=(\"RateOn\" IS NULL) AND (\"RateId\" IS NULL)=(\"RateSource\" IS NULL) AND (\"Source\"='EXPENSE')=(\"ExpenseClaimId\" IS NOT NULL) AND (\"Source\"='ALLOTMENT')=(\"AllotmentId\" IS NOT NULL) AND (\"Source\"='SCALE')=(\"ContractId\" IS NOT NULL)"));
            b.HasKey(x => new { x.TenantId, x.StatementId, x.LineNo });
            b.HasOne<PayrollStatement>().WithMany().HasForeignKey(x => new { x.TenantId, x.StatementId }).HasConstraintName("FK_PayrollStatementLine_Head").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ExpenseClaim>().WithMany().HasForeignKey(x => new { x.TenantId, x.ExpenseClaimId }).HasConstraintName("FK_PayrollStatementLine_Claim").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Allotment>().WithMany().HasForeignKey(x => new { x.TenantId, x.AllotmentId }).HasConstraintName("FK_PayrollStatementLine_Allotment").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ExchangeRate>().WithMany().HasForeignKey(x => new { x.TenantId, x.RateId }).HasConstraintName("FK_PayrollStatementLine_Rate").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<HrContract>().WithMany().HasForeignKey(x => new { x.TenantId, x.ContractId }).HasConstraintName("FK_PayrollStatementLine_Contract").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Kind).HasMaxLength(16); b.Property(x => x.Source).HasMaxLength(10); b.Property(x => x.Description).HasMaxLength(200); b.Property(x => x.OriginalCurrency).HasMaxLength(3); b.Property(x => x.RateSource).HasMaxLength(200);
            b.Property(x => x.Amount).HasPrecision(Money, SupplyAmounts.PriceScale); b.Property(x => x.Original).HasPrecision(Money, SupplyAmounts.PriceScale); b.Property(x => x.Rate).HasPrecision(18, SupplyAmounts.RateScale);
        });
        model.Entity<ExpenseClaim>(b =>
        {
            b.ToTable("ExpenseClaims", Schema, t => t.HasCheckConstraint("CK_ExpenseClaim_State", "\"Revision\">0 AND \"State\" IN (" + In(PayrollPolicy.ExpenseStates) + ") AND " + Decided + " AND " + NotAuthor + " AND " + SupplyStorage.Currency("Currency") +
                " AND \"Amount\">0 AND \"Category\" IN (" + In(PayrollPolicy.ExpenseCategories) + ") AND (\"State\"='SETTLED')=(\"SettledStatementId\" IS NOT NULL) AND (\"State\"='DRAFT' OR \"ReceiptFileIdsJson\"<>'[]')"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.Property(x => x.Version).IsRowVersion(); b.HasIndex(x => new { x.TenantId, x.PersonId, x.State });
            SupplyStorage.OfVessel(b, x => new { x.TenantId, x.VesselId }, "FK_ExpenseClaim_Vessel");
            b.HasOne<Person>().WithMany().HasForeignKey(x => new { x.TenantId, x.PersonId }).HasPrincipalKey(p => new { p.TenantId, p.Id }).HasConstraintName("FK_ExpenseClaim_Person").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<PayrollStatement>().WithMany().HasForeignKey(x => new { x.TenantId, x.SettledStatementId }).HasConstraintName("FK_ExpenseClaim_Statement").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Category).HasMaxLength(16); b.Property(x => x.Description).HasMaxLength(200); b.Property(x => x.Amount).HasPrecision(Money, SupplyAmounts.PriceScale); b.Property(x => x.Currency).HasMaxLength(3);
            b.Property(x => x.ReceiptFileIdsJson).HasColumnType("text"); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.AuthorsJson).HasColumnType("text");
        });
        model.Entity<Allotment>(b =>
        {
            b.ToTable("Allotments", Schema, t => t.HasCheckConstraint("CK_Allotment_Values", "\"Revision\">0 AND \"State\" IN (" + In(PayrollPolicy.AllotmentStates) + ") AND \"Amount\">0 AND " + SupplyStorage.Currency("Currency") +
                " AND (\"ValidTo\" IS NULL OR \"ValidTo\">=\"ValidFrom\") AND (\"State\" IN ('ACTIVE','DECLINED') OR \"State\"='ENDED' OR \"DecidedBy\" IS NULL) AND (\"State\" NOT IN ('ACTIVE','DECLINED') OR \"DecidedBy\" IS NOT NULL) AND (\"DecidedBy\" IS NULL)=(\"DecidedAt\" IS NULL)" +
                " AND (\"State\"<>'DECLINED' OR length(\"DecisionReason\")>=10) AND (\"State\"='ENDED')=(\"EndedAt\" IS NOT NULL) AND (\"DecidedBy\" IS NULL OR \"DecidedBy\"<>\"AccountId\")"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.Property(x => x.Version).IsRowVersion(); b.HasIndex(x => new { x.TenantId, x.PersonId, x.State });
            b.HasOne<Person>().WithMany().HasForeignKey(x => new { x.TenantId, x.PersonId }).HasPrincipalKey(p => new { p.TenantId, p.Id }).HasConstraintName("FK_Allotment_Person").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Beneficiary).HasMaxLength(200); b.Property(x => x.Relationship).HasMaxLength(60); b.Property(x => x.PayeeReference).HasMaxLength(60); b.Property(x => x.Amount).HasPrecision(Money, SupplyAmounts.PriceScale);
            b.Property(x => x.Currency).HasMaxLength(3); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.DecisionReason).HasMaxLength(1000);
        });
        // QA NP-14: a receipt is a private file of its claim. Owning it as a person's file keeps it off every generic vessel file route and every
        // attachment that takes ordinary vessel files (PersonId IS NULL); the claim binding says which claim may name it.
        model.Entity<FileStage>(b =>
        {
            b.HasOne<ExpenseClaim>().WithMany().HasForeignKey(x => new { x.TenantId, x.ExpenseClaimId }).HasConstraintName("FK_FileStages_ExpenseClaim").OnDelete(DeleteBehavior.Restrict);
            b.ToTable(t => t.HasCheckConstraint("CK_FileStages_ExpenseReceipt", "(\"ExpenseClaimId\" IS NULL)=(\"PersonalKind\" IS DISTINCT FROM '" + PayrollPolicy.ReceiptKind + "')"));
        });
        model.Entity<PayrollEvent>(b =>
        {
            b.ToTable("PayrollEvents", Schema, t => t.HasCheckConstraint("CK_PayrollEvent_Subject", "\"Revision\">0 AND num_nonnulls(\"ScaleId\",\"StatementId\",\"ExpenseClaimId\",\"AllotmentId\")=1 AND \"Action\" IN (" + In(EventActions) + ")"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasOne<WageScale>().WithMany().HasForeignKey(x => new { x.TenantId, x.ScaleId }).HasConstraintName("FK_PayrollEvent_Scale").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<PayrollStatement>().WithMany().HasForeignKey(x => new { x.TenantId, x.StatementId }).HasConstraintName("FK_PayrollEvent_Statement").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ExpenseClaim>().WithMany().HasForeignKey(x => new { x.TenantId, x.ExpenseClaimId }).HasConstraintName("FK_PayrollEvent_Claim").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Allotment>().WithMany().HasForeignKey(x => new { x.TenantId, x.AllotmentId }).HasConstraintName("FK_PayrollEvent_Allotment").OnDelete(DeleteBehavior.Restrict);
            SupplyStorage.OfVessel(b, x => new { x.TenantId, x.VesselId }, "FK_PayrollEvent_Vessel");
            foreach (var name in new[] { nameof(PayrollEvent.ScaleId), nameof(PayrollEvent.StatementId), nameof(PayrollEvent.ExpenseClaimId), nameof(PayrollEvent.AllotmentId) }) b.HasIndex("TenantId", name, "Revision").IsUnique().HasFilter($"\"{name}\" IS NOT NULL");
            b.Property(x => x.Action).HasMaxLength(16); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Reason).HasMaxLength(1000); b.Property(x => x.ContentJson).HasColumnType("text");
        });
    }

    private static (Type Head, Guid Id) HeadOf(object line) => line switch
    {
        WageScaleLine l => (typeof(WageScale), l.ScaleId), PayrollStatementLine l => (typeof(PayrollStatement), l.StatementId), _ => throw new InvalidOperationException("Unknown payroll line.")
    };
    // Called by PoseidonDbContext before audit projection; rejects history rewrites.
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is PayrollEvent && e.State != EntityState.Added)) throw new InvalidOperationException("Payroll history is immutable.");
        foreach (var e in changes.Where(e => e.Entity is IPayrollHead && e.State != EntityState.Added))
            if (e.State == EntityState.Deleted || !SupplyStorage.Advanced(e) || SupplyStorage.Changed(e, "Id", "VesselId", "PersonId", "SeriesId", "VersionNo", "CreatedBy"))
                throw new InvalidOperationException("The identity of a payroll record is immutable; append one revision.");
        foreach (var e in changes.Where(e => e.Entity is WageScaleLine or PayrollStatementLine))
        {
            var (type, id) = HeadOf(e.Entity); var head = changes.SingleOrDefault(h => h.Entity.GetType() == type && ((IPayrollHead)h.Entity).Id == id);
            if (head == null || head.State == EntityState.Modified && (string)head.Property("State").OriginalValue! != PayrollPolicy.Draft) throw new InvalidOperationException("Payroll lines change only with their draft.");
        }
        // An allotment keeps what the seafarer asked for; only the decision and the end are added.
        foreach (var e in changes.Where(e => e.Entity is Allotment && e.State != EntityState.Added))
            if (e.State == EntityState.Deleted || !SupplyStorage.Advanced(e) || (string)e.Property("State").OriginalValue! is PayrollPolicy.Declined or PayrollPolicy.Ended ||
                e.Properties.Any(p => p.IsModified && p.Metadata.Name is not ("State" or "DecidedBy" or "DecidedAt" or "DecisionReason" or "EndedAt" or "Revision" or "Version")))
                throw new InvalidOperationException("An allotment instruction is decided once and ended once; its content never changes.");
    }
}
