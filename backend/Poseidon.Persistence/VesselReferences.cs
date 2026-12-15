using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// DEF-GRID-20261215: "is this vessel used anywhere?" for the delete of a vessel entered by mistake. The list of places is read
// from the model, never kept by hand: every foreign key to Vessel and every other vessel id column (some records keep a vessel id
// without a foreign key). A new table is therefore covered the day it is mapped. The append-only audit trail, the security log
// and the command receipts describe what happened to the vessel; they are history, not use, and they stay after the delete.
public static class VesselReferences
{
    private static readonly HashSet<Type> History = [typeof(AuditEvent), typeof(SecurityEvent), typeof(CommandReceipt), typeof(Vessel)];
    private static readonly MethodInfo Probe = typeof(VesselReferences).GetMethod(nameof(Exists), BindingFlags.NonPublic | BindingFlags.Static)!;

    public sealed record Column(Type Entity, string Property, bool Nullable);

    public static IReadOnlyList<Column> Columns(IModel model) =>
        [.. model.GetEntityTypes().Where(e => !e.IsOwned() && !e.HasSharedClrType && e.FindPrimaryKey() != null && !History.Contains(e.ClrType))
            .SelectMany(e => e.GetForeignKeys().Where(f => f.PrincipalEntityType.ClrType == typeof(Vessel))
                .SelectMany(f => f.Properties.Where((_, i) => f.PrincipalKey.Properties[i].Name == nameof(Vessel.Id)))
                .Concat(e.GetProperties().Where(p => p.Name.EndsWith("VesselId", StringComparison.Ordinal)))
                .Where(p => p.ClrType == typeof(Guid) || p.ClrType == typeof(Guid?)).Distinct()
                .Select(p => new Column(e.ClrType, p.Name, p.ClrType == typeof(Guid?))))
            .OrderBy(c => c.Entity.Name, StringComparer.Ordinal).ThenBy(c => c.Property, StringComparer.Ordinal)];

    // Reads under the context's tenant filter; stops at the first use.
    public static async Task<bool> AnyAsync(PoseidonDbContext db, Guid vesselId, CancellationToken ct)
    {
        foreach (var column in Columns(db.Model))
            if (await (Task<bool>)Probe.MakeGenericMethod(column.Entity).Invoke(null, [db, column, vesselId, ct])!) return true;
        return false;
    }

    private static Task<bool> Exists<T>(PoseidonDbContext db, Column column, Guid id, CancellationToken ct) where T : class
    {
        Expression<Func<T, bool>> match = column.Nullable
            ? x => EF.Property<Guid?>(x, column.Property) == id
            : x => EF.Property<Guid>(x, column.Property) == id;
        return db.Set<T>().AsNoTracking().AnyAsync(match, ct);
    }
}
