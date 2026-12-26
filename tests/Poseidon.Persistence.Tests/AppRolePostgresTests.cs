using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Poseidon.Persistence.Seeding;
using Testcontainers.PostgreSql;
using Xunit;

namespace Poseidon.Persistence.Tests;

// INF-01 (security hardening 25.12.2026): infra/uat/app-role.sql, applied exactly as 'manage.py db-roles' applies it (SCRAM
// verifier in place of the placeholder), gives the API login poseidon_app what the audited write path needs and nothing more:
// no DDL, no TRUNCATE, append-only audit tables, no trigger switch-off, no server programs, no other database.
[Trait("Category", "Integration")]
public sealed class AppRolePostgresTests : IAsyncLifetime
{
    private const string AppRoleSecret = "synthetic-test-only-app-role-password-0001";
    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:18.6").WithDatabase("poseidon").Build();
    private SeedData seed = null!;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await postgres.StartAsync(Ct);
        seed = SeedValidationTests.Demo();
        await using (var setup = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString(), seed),
            Guid.Empty, ActorContext.SeedImport(), administrativeImport: true))
            await setup.Database.MigrateAsync(Ct);
        await ApplyRoleScript();
    }

    public async ValueTask DisposeAsync() => await postgres.DisposeAsync();

    private static string RoleScript(string password)
    {
        var template = File.ReadAllText(Path.Combine(RepositoryRoot.Find(), "infra", "uat", "app-role.sql"));
        Assert.Equal(1, CountOf(template, "__POSEIDON_APP_VERIFIER__"));
        return template.Replace("__POSEIDON_APP_VERIFIER__", ScramVerifier(password), StringComparison.Ordinal);
    }

    private static int CountOf(string text, string part) => (text.Length - text.Replace(part, "", StringComparison.Ordinal).Length) / part.Length;

    // RFC 5802/7677, the same computation as manage.py scram_verifier.
    private static string ScramVerifier(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var salted = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, 4096, HashAlgorithmName.SHA256, 32);
        var stored = SHA256.HashData(HMACSHA256.HashData(salted, Encoding.ASCII.GetBytes("Client Key")));
        var server = HMACSHA256.HashData(salted, Encoding.ASCII.GetBytes("Server Key"));
        return $"SCRAM-SHA-256$4096:{Convert.ToBase64String(salt)}${Convert.ToBase64String(stored)}:{Convert.ToBase64String(server)}";
    }

    private async Task ApplyRoleScript()
    {
        await using var admin = new NpgsqlConnection(postgres.GetConnectionString());
        await admin.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(RoleScript(AppRoleSecret), admin);
        await command.ExecuteNonQueryAsync(Ct);
    }

    private string AppConnection(string? database = null)
    {
        var builder = new NpgsqlConnectionStringBuilder(postgres.GetConnectionString()) { Username = "poseidon_app", Pooling = false };
        var pw = AppRoleSecret; builder.Password = pw;
        if (database is not null) builder.Database = database;
        return builder.ConnectionString;
    }

    private async Task<long> AdminScalar(string sql)
    {
        await using var admin = new NpgsqlConnection(postgres.GetConnectionString());
        await admin.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, admin);
        return Convert.ToInt64(await command.ExecuteScalarAsync(Ct));
    }

    private async Task<string> RefusedAsApp(string sql)
    {
        await using var app = new NpgsqlConnection(AppConnection());
        await app.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, app);
        var refused = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(Ct));
        return refused.SqlState;
    }

    [Fact]
    public async Task The_api_role_has_no_cluster_power_and_no_other_database()
    {
        Assert.Equal(1, await AdminScalar(
            "SELECT count(*) FROM pg_roles WHERE rolname = 'poseidon_app' AND rolcanlogin AND NOT rolsuper AND NOT rolcreatedb " +
            "AND NOT rolcreaterole AND NOT rolreplication AND NOT rolbypassrls AND NOT rolinherit"));
        Assert.Equal(0, await AdminScalar(
            "SELECT count(*) FROM pg_auth_members m JOIN pg_roles u ON u.oid = m.member WHERE u.rolname = 'poseidon_app'"));
        Assert.Equal(0, await AdminScalar("SELECT count(*) FROM pg_class c JOIN pg_roles r ON r.oid = c.relowner WHERE r.rolname = 'poseidon_app'"));
        await using var other = new NpgsqlConnection(AppConnection("postgres"));
        var refused = await Assert.ThrowsAsync<PostgresException>(() => other.OpenAsync(Ct));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
    }

    [Fact]
    public async Task Table_rights_are_dml_only_and_audit_tables_are_append_only()
    {
        const string Tables = "FROM pg_tables WHERE schemaname NOT IN ('pg_catalog', 'information_schema')";
        const string Rel = "format('%I.%I', schemaname, tablename)";
        Assert.True(await AdminScalar($"SELECT count(*) {Tables} AND schemaname = 'audit'") >= 2);
        Assert.Equal(0, await AdminScalar(
            $"SELECT count(*) {Tables} AND (has_table_privilege('poseidon_app', {Rel}, 'TRUNCATE') OR has_table_privilege('poseidon_app', {Rel}, 'REFERENCES') " +
            $"OR has_table_privilege('poseidon_app', {Rel}, 'TRIGGER'))"));
        Assert.Equal(0, await AdminScalar(
            $"SELECT count(*) {Tables} AND schemaname <> 'audit' AND tablename <> '__EFMigrationsHistory' AND NOT (" +
            $"has_table_privilege('poseidon_app', {Rel}, 'SELECT') AND has_table_privilege('poseidon_app', {Rel}, 'INSERT') AND " +
            $"has_table_privilege('poseidon_app', {Rel}, 'UPDATE') AND has_table_privilege('poseidon_app', {Rel}, 'DELETE'))"));
        Assert.Equal(0, await AdminScalar(
            $"SELECT count(*) {Tables} AND (schemaname = 'audit' OR tablename = '__EFMigrationsHistory') AND (" +
            $"has_table_privilege('poseidon_app', {Rel}, 'UPDATE') OR has_table_privilege('poseidon_app', {Rel}, 'DELETE'))"));
        Assert.Equal(0, await AdminScalar(
            $"SELECT count(*) {Tables} AND schemaname = 'audit' AND NOT (has_table_privilege('poseidon_app', {Rel}, 'SELECT') " +
            $"AND has_table_privilege('poseidon_app', {Rel}, 'INSERT'))"));
        Assert.Equal(0, await AdminScalar(
            "SELECT count(*) FROM pg_namespace WHERE nspname NOT IN ('pg_catalog', 'information_schema') AND nspname NOT LIKE 'pg\\_%' " +
            "AND has_schema_privilege('poseidon_app', nspname, 'CREATE')"));
    }

    [Fact]
    public async Task A_compromised_api_connection_cannot_rewrite_audit_change_schema_or_run_programs()
    {
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await RefusedAsApp("UPDATE audit.\"AuditEvents\" SET \"ActorId\" = \"ActorId\" WHERE false"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await RefusedAsApp("DELETE FROM audit.\"SecurityEvents\" WHERE false"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await RefusedAsApp("TRUNCATE audit.\"AuditEvents\""));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await RefusedAsApp("ALTER TABLE audit.\"AuditEvents\" DISABLE TRIGGER ALL"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await RefusedAsApp("CREATE TABLE core.\"Intruder\" (id int)"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await RefusedAsApp("CREATE SCHEMA intruder"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await RefusedAsApp("COPY (SELECT 1) TO PROGRAM 'true'"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await RefusedAsApp("SELECT pg_read_file('postgresql.conf')"));
        await using (var admin = new NpgsqlConnection(postgres.GetConnectionString()))
        {
            await admin.OpenAsync(Ct);
            await using var find = new NpgsqlCommand("SELECT schemaname FROM pg_tables WHERE tablename = '__EFMigrationsHistory'", admin);
            var history = (string)(await find.ExecuteScalarAsync(Ct))!;
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege,
                await RefusedAsApp($"INSERT INTO \"{history}\".\"__EFMigrationsHistory\" VALUES ('x', 'y')"));
        }
    }

    // QA (25.12.2026) gap: the rate-limit store is the one allow-listed raw SQL writer (RATE-LIMIT-01). Its upsert and its bounded
    // DELETE ... FOR UPDATE SKIP LOCKED cleanup must work under poseidon_app, or every limited route would fall back to the
    // in-process counters on UAT.
    [Fact]
    public async Task The_rate_limit_store_counts_and_cleans_up_under_the_api_role()
    {
        await using var source = new RateLimitDataSource(NpgsqlDataSource.Create(AppConnection()));
        var store = new PostgresRateLimitStore(source, commandTimeoutSeconds: 10);
        var policy = new RateLimitPolicy("app-role-test", 5, TimeSpan.FromMinutes(1));
        var partition = new string('a', 64);
        var (first, remaining) = await store.IncrementAsync(policy, partition, Ct);
        var (second, _) = await store.IncrementAsync(policy, partition, Ct);
        Assert.Equal(1, first);
        Assert.Equal(2, second);
        Assert.InRange(remaining, TimeSpan.Zero, policy.Window);
        // An expired counter (written by the bootstrap login, as an old window would be) is removed by the API role's cleanup.
        Assert.Equal(1, await AdminScalar(
            "WITH i AS (INSERT INTO ratelimit.\"RateLimitCounters\" (\"Policy\", \"PartitionHash\", \"WindowIndex\", \"Count\", \"ExpiresAt\") " +
            $"VALUES ('app-role-test', '{new string('b', 64)}', 1, 1, now() - interval '1 hour') RETURNING 1) SELECT count(*) FROM i"));
        Assert.Equal(1, await store.DeleteExpiredAsync(100, Ct));
        Assert.Equal(1, await AdminScalar("SELECT count(*) FROM ratelimit.\"RateLimitCounters\" WHERE \"Policy\" = 'app-role-test'"));
    }

    [Fact]
    public async Task The_audited_write_path_works_under_the_api_role_and_the_script_is_idempotent()
    {
        await ApplyRoleScript();   // a second deploy: same rights, no error
        var vessel = seed.Vessels.First(x => x.TenantId == seed.Tenants[0].Id);
        var correlation = Guid.NewGuid().ToString("N");
        var actor = Guid.NewGuid();
        await using (var db = new PoseidonDbContext(SeedImporter.Options(AppConnection()), seed.Tenants[0].Id,
            new(actor.ToString(), "User", correlation, "directory.read,directory.write", "WebCommand", Guid.NewGuid().ToString("D"),
                new("MaintenanceObservationRevoke", "PREPARATION_COMMAND"))))
        {
            db.MaintenanceObservationRevocations.Add(new() { TenantId = db.TenantId, ObservationId = vessel.Id, RecordedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync(Ct);
            Assert.Equal(1, await db.AuditEvents.CountAsync(x => x.CorrelationId == correlation, Ct));
        }
    }
}
