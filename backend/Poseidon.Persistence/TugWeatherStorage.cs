using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// NP-02. What a named source said about the weather at one place in one period. Null = the source did not give the value; it is never read as zero.
public abstract class TugWeatherValues
{
    // The revision of the request and its operation area when this was written (60.02 paragraph 173). A record for another revision or area does not count.
    public long JobRevision { get; set; }
    public string? OperationArea { get; set; }
    public string Kind { get; set; } = TugWeatherPolicy.Forecast;
    public string Source { get; set; } = "";
    public DateTimeOffset IssuedAt { get; set; }
    public DateTimeOffset ValidFrom { get; set; }
    public DateTimeOffset ValidTo { get; set; }
    public string Location { get; set; } = "";
    public decimal? WindKnots { get; set; }
    public decimal? GustKnots { get; set; }
    public decimal? WaveMetres { get; set; }
    public decimal? VisibilityMiles { get; set; }
    public decimal? CurrentKnots { get; set; }
    public string? Notes { get; set; }
    public TugWeatherInputs Inputs() => new(Kind, Source, IssuedAt, ValidFrom, ValidTo, Location, WindKnots, GustKnots, WaveMetres, VisibilityMiles, CurrentKnots, Notes);
    public void Apply(TugWeatherInputs x)
    {
        Kind = x.Kind; Source = x.Source; Location = x.Location; Notes = x.Notes; WindKnots = x.WindKnots; GustKnots = x.GustKnots; WaveMetres = x.WaveMetres; VisibilityMiles = x.VisibilityMiles; CurrentKnots = x.CurrentKnots;
        // Whole minutes are entered; PostgreSQL stores UTC instants.
        IssuedAt = x.IssuedAt.ToUniversalTime(); ValidFrom = x.ValidFrom.ToUniversalTime(); ValidTo = x.ValidTo.ToUniversalTime();
    }
}
// Mutable head (xmin) of one record for one towage request; every state of it stays in the append-only revisions.
public sealed class TugWeatherRecord : TugWeatherValues, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public Guid JobId { get; set; }
    public string State { get; set; } = TugWeatherPolicy.Draft;
    public long Revision { get; set; } = 1;
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public uint Version { get; set; }
    public TugWeatherRevision Snapshot(string action, Guid actor, string? reason, bool removesAdverse = false)
    {
        var r = new TugWeatherRevision { TenantId = TenantId, VesselId = VesselId, RecordId = Id, Revision = Revision, State = State, Action = action, ActorId = actor, Reason = reason, SavedAt = SavedAt, RemovesAdverse = removesAdverse };
        r.Apply(Inputs()); r.JobRevision = JobRevision; r.OperationArea = OperationArea; return r;
    }
}
public sealed class TugWeatherRevision : TugWeatherValues, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid RecordId { get; set; }
    public long Revision { get; set; }
    public string State { get; set; } = TugWeatherPolicy.Draft;
    public string Action { get; set; } = "CREATE";
    public Guid ActorId { get; set; }
    public string? Reason { get; set; }
    // This step takes back, or helps to take back, a statement about weather beyond the limits or weather that nobody can judge. Who did it does not give the GO for that job.
    public bool RemovesAdverse { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}

internal static class TugWeatherStorage
{
    private static readonly string[] Fixed = ["TenantId", "VesselId", "Id", "JobId", "CreatedBy", "CreatedAt"],
        // What was written down; only a correction changes it.
        Content = ["JobRevision", "OperationArea", "Kind", "Source", "IssuedAt", "ValidFrom", "ValidTo", "Location", "WindKnots", "GustKnots", "WaveMetres", "VisibilityMiles", "CurrentKnots", "Notes"];

    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is TugWeatherRevision && e.State != EntityState.Added)) throw new InvalidOperationException("The history of a weather record is immutable.");
        foreach (var e in changes.Where(e => e.Entity is TugWeatherRecord))
        {
            var row = (TugWeatherRecord)e.Entity;
            if (e.State == EntityState.Deleted || e.State == EntityState.Added && (row.Revision != 1 || row.State != TugWeatherPolicy.Draft) ||
                e.State == EntityState.Modified && (e.Properties.Any(p => p.IsModified && Fixed.Contains(p.Metadata.Name)) || row.Revision != (long)e.Property("Revision").OriginalValue! + 1 || (string)e.Property("State").OriginalValue! == TugWeatherPolicy.Withdrawn))
                throw new InvalidOperationException("A weather record keeps its identity and grows by one revision until it is withdrawn.");
            if (!changes.Any(c => c.State == EntityState.Added && c.Entity is TugWeatherRevision r && r.RecordId == row.Id && r.TenantId == row.TenantId && r.Revision == row.Revision && r.State == row.State && r.Inputs() == row.Inputs() && r.JobRevision == row.JobRevision && r.OperationArea == row.OperationArea && (r.Action is "CREATE" or "CORRECT" || e.State == EntityState.Modified && !e.Properties.Any(p => p.IsModified && Content.Contains(p.Metadata.Name)))))
                throw new InvalidOperationException("Every change of a weather record needs its revision.");
        }
    }

    private static string In(string column, IEnumerable<string> values) => $"\"{column}\" IN ({string.Join(',', values.Select(v => $"'{v}'"))})";
    private static string Range(string column, decimal max) => $"(\"{column}\" IS NULL OR \"{column}\" BETWEEN 0 AND {max.ToString(System.Globalization.CultureInfo.InvariantCulture)})";
    // Nobody has measured the future: an observation ends when it was reported. A gust is never lower than the wind.
    private static readonly string Values = "\"Revision\" > 0 AND \"JobRevision\" > 0 AND " + In("Kind", TugWeatherPolicy.Kinds) + " AND " + In("State", TugWeatherPolicy.States) + " AND \"ValidTo\" > \"ValidFrom\" AND (\"Kind\" <> 'OBSERVATION' OR \"ValidTo\" <= \"IssuedAt\") AND " +
        Range("WindKnots", TugWeatherPolicy.MaxKnots) + " AND " + Range("GustKnots", TugWeatherPolicy.MaxKnots) + " AND " + Range("WaveMetres", TugWeatherPolicy.MaxMetres) + " AND " + Range("VisibilityMiles", TugWeatherPolicy.MaxMiles) + " AND " +
        Range("CurrentKnots", TugWeatherPolicy.MaxKnots) + " AND (\"GustKnots\" IS NULL OR \"WindKnots\" IS NULL OR \"GustKnots\" >= \"WindKnots\")";
    private static void Columns<T>(EntityTypeBuilder<T> b) where T : TugWeatherValues
    {
        b.Property(x => x.Kind).HasMaxLength(16); b.Property(x => x.OperationArea).HasMaxLength(4000); b.Property(x => x.Source).HasMaxLength(TugWeatherPolicy.SourceMax); b.Property(x => x.Location).HasMaxLength(TugWeatherPolicy.LocationMax); b.Property(x => x.Notes).HasMaxLength(TugWeatherPolicy.NotesMax);
        b.Property(x => x.WindKnots).HasPrecision(6, 2); b.Property(x => x.GustKnots).HasPrecision(6, 2); b.Property(x => x.WaveMetres).HasPrecision(6, 2); b.Property(x => x.VisibilityMiles).HasPrecision(6, 2); b.Property(x => x.CurrentKnots).HasPrecision(6, 2);
    }

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<TugWeatherRecord>(b => {
            b.ToTable("WeatherRecords", "tug", t => t.HasCheckConstraint("CK_TugWeatherRecord_Values", Values));
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasAlternateKey(x => new { x.TenantId, x.VesselId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.JobId, x.ValidFrom });
            b.HasOne<TugJob>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.JobId }).HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).HasConstraintName("FK_TugWeatherRecords_Job").OnDelete(DeleteBehavior.Restrict);
            Columns(b); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<TugWeatherRevision>(b => {
            b.ToTable("WeatherRevisions", "tug", t => {
                t.HasCheckConstraint("CK_TugWeatherRevision_Values", Values);
                t.HasCheckConstraint("CK_TugWeatherRevision_Action", In("Action", TugWeatherPolicy.Actions) + " AND (\"Revision\" = 1) = (\"Action\" = 'CREATE') AND \"State\" = CASE \"Action\" WHEN 'VERIFY' THEN 'VERIFIED' WHEN 'RETURN' THEN 'RETURNED' WHEN 'WITHDRAW' THEN 'WITHDRAWN' WHEN 'REQUEST_WITHDRAWAL' THEN \"State\" WHEN 'REFUSE_WITHDRAWAL' THEN \"State\" ELSE 'DRAFT' END AND (\"State\" <> 'WITHDRAWN' OR \"Action\" = 'WITHDRAW') AND (NOT \"RemovesAdverse\" OR \"Action\" IN ('CORRECT','VERIFY','REQUEST_WITHDRAWAL','WITHDRAW')) AND (\"Action\" = 'CREATE' OR char_length(\"Reason\") >= 10)");
            });
            b.HasKey(x => new { x.TenantId, x.RecordId, x.Revision });
            b.HasOne<TugWeatherRecord>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.RecordId }).HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).HasConstraintName("FK_TugWeatherRevisions_Record").OnDelete(DeleteBehavior.Restrict);
            Columns(b); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Action).HasMaxLength(24); b.Property(x => x.Reason).HasMaxLength(1000);
        });
    }
}
