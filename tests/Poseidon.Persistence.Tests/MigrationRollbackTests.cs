using System.Reflection;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Xunit;

namespace Poseidon.Persistence.Tests;

public sealed class MigrationRollbackTests
{
    // A rollback that drops a foreign key its own Up never created removes it from another module for good.
    [Fact]
    public void A_rollback_drops_only_foreign_keys_of_its_own_migration()
    {
        var foreign = new List<string>();
        foreach (var type in typeof(PoseidonDbContext).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(Migration)) && !t.IsAbstract))
        {
            var migration = (Migration)Activator.CreateInstance(type)!; migration.ActiveProvider = "Npgsql.EntityFrameworkCore.PostgreSQL";
            var own = migration.UpOperations.OfType<AddForeignKeyOperation>().Concat(migration.UpOperations.OfType<CreateTableOperation>().SelectMany(t => t.ForeignKeys))
                .Select(k => (k.Schema, k.Table, k.Name)).ToHashSet();
            IReadOnlyList<MigrationOperation> down;
            // A few protected migrations refuse a rollback on purpose.
            try { down = migration.DownOperations; } catch (NotSupportedException) { continue; }
            foreign.AddRange(down.OfType<DropForeignKeyOperation>().Where(k => !own.Contains((k.Schema, k.Table, k.Name)))
                .Select(k => $"{type.GetCustomAttribute<MigrationAttribute>()!.Id}: {k.Schema}.{k.Table} {k.Name}"));
        }
        Assert.Empty(foreign);
    }

    // FIELDS-WORK QA L6: approved port and supplier lists exist by then. The older rule must not be checked against them, or the rollback stops halfway.
    [Fact]
    public void The_rollback_of_the_company_lists_keeps_their_rows()
    {
        var migration = new Migrations.RecordReferences { ActiveProvider = "Npgsql.EntityFrameworkCore.PostgreSQL" };
        Assert.DoesNotContain(migration.DownOperations, o => o is AddCheckConstraintOperation { Table: "CompanyRules" } or DeleteDataOperation);
        var sql = Assert.Single(migration.DownOperations.OfType<SqlOperation>(), o => o.Sql.Contains("CK_CompanyRule_State", StringComparison.Ordinal)).Sql;
        Assert.EndsWith("NOT VALID;", sql); Assert.DoesNotContain("PORT_LIST", sql);
    }
}
