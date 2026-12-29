using Microsoft.EntityFrameworkCore;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;

var environment = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") ?? "Production";
var connection = Environment.GetEnvironmentVariable("POSEIDON_DATABASE")
    ?? throw new InvalidOperationException("Set POSEIDON_DATABASE in the process environment.");
if (args.Length > 0 && args[0] == IdentityCommand.Flag) {
    // IDENTITY-LOCAL-01: operator bootstrap (set-password / create-tenant / platform / adopt-configured); the schema must already be migrated.
    Environment.ExitCode = await IdentityCommand.RunAsync(connection, args);
    return;
}
if (args.Length > 0 && args[0] == HrLinkBootstrapCommand.Flag) {
    // NP-02 safety QA7: a platform operator approves the first person-account links of a tenant; the schema must already be migrated.
    Environment.ExitCode = await HrLinkBootstrapCommand.RunAsync(connection, args, () => Environment.GetEnvironmentVariable("POSEIDON_BOOTSTRAP_REASON"), Console.In, Console.Out);
    return;
}
if (args.Length > 0 && args[0] == "--legacy-crew-browser-fixture") {
    if (args.Length > 2) throw new ArgumentException("Usage: --legacy-crew-browser-fixture [canonical-fixture-uuid]");
    var fixtureBatch = args.Length == 2 ? LegacyCrewBrowserFixture.ParseBatchId(args[1]) : LegacyCrewBrowserFixture.BatchId;
    await LegacyCrewBrowserFixture.AddAsync(connection, environment, SeedData.Load("backend/seed/synthetic-demo.json"), fixtureBatch);
    Console.WriteLine("Disposable synthetic legacy fixture preserved or authored; no checks executed.");
    return;
}
if (args.Length > 0 && args[0] == DemoFixtureCommand.Flag) {
    // USER-GUIDE-01 UG-2: explicit opt-in FICTIONAL demo drafts for screenshots; Development/Test, or Staging with the
    // explicit synthetic UAT switch (SyntheticSeedPolicy, infra/uat/deploy.sh); never Production.
    if (args.Length != 2) throw new ArgumentException("Usage: --demo-fixtures path/to/synthetic-demo.json");
    DemoFixtureCommand.EnsureAllowed(environment, SyntheticSeedPolicy.UatSwitchFromEnvironment());
    await DemoFixtureCommand.RunAsync(connection, environment, SeedData.Load(args[1]), uatSwitch: SyntheticSeedPolicy.UatSwitchFromEnvironment());
    Console.WriteLine("Synthetic demo fixtures added where missing; no decision, verification or signature seeded.");
    return;
}
SeedData? data = null;
if (args.Length != 0)
{
    if (args.Length != 2 || args[0] != "--seed") throw new ArgumentException("Usage: [--seed path/to/synthetic-demo.json]");
    SyntheticSeedPolicy.EnsureAllowed(environment, SyntheticSeedPolicy.UatSwitchFromEnvironment(), "Synthetic demo seed");
    data = SeedData.Load(args[1]);
}
await using var db = new PoseidonDbContext(SeedImporter.Options(connection, data), Guid.Empty, ActorContext.SeedImport(), administrativeImport: true);
await db.Database.MigrateAsync();
Console.WriteLine(data is null ? "Migrations applied; no demo data imported." : "Migrations and synthetic seed import completed.");
// MD-03 remainder: idempotent link of pre-catalog matrix requirements and HR plan items to the same tenant's training type by exact
// code, through the audited SaveChanges path under an explicit system actor. Unmatched rows stay unlinked (review required).
await using (var linkDb = new PoseidonDbContext(SeedImporter.Options(connection), Guid.Empty,
    new ActorContext("system:training-type-link-backfill", "System", Guid.NewGuid().ToString("D"), Source: "Migration"), administrativeImport: true))
{
    // QA MD-03 #2: the migrations are already committed here. A concurrent API write (row version) or a type deleted meanwhile
    // rolls the whole link transaction back and leaves every row unlinked (shown as review required): safe, reported, not a failed
    // migration. The next DbMigrator run retries; nothing is half-linked.
    try
    {
        await using var linkTransaction = await linkDb.Database.BeginTransactionAsync();
        var linked = await TrainingTypeLinkBackfill.RunAsync(linkDb);
        await linkTransaction.CommitAsync();
        Console.WriteLine($"Training type links: {linked.RequirementsLinked} requirement(s) and {linked.PlanItemsLinked} plan item(s) linked; " +
            $"{linked.RequirementsUnmatched} requirement(s) and {linked.PlanItemsUnmatched} plan item(s) left for review.");
    }
    // QA MD-03 equipment #3: any database failure (also a commit/connection NpgsqlException) or a SaveChanges guard refusal.
    catch (Exception error) when (PostgresFailure.IsDatabase(error) || error is InvalidOperationException)
    {
        Console.WriteLine($"Training type links not applied this run ({error.GetType().Name}); rows stay unlinked for review. Rerun DbMigrator to retry.");
    }
}
// STCW-01: vessel-card certificate declarations move to the person (53.01 §11). Idempotent, audited, never fails the migration.
await using (var credentialDb = new PoseidonDbContext(SeedImporter.Options(connection), Guid.Empty,
    new ActorContext(PersonCredentialLegacyBackfill.Actor, "System", Guid.NewGuid().ToString("D"), Source: "Migration"), administrativeImport: true))
{
    try
    {
        await using var credentialTransaction = await credentialDb.Database.BeginTransactionAsync();
        var movedCredentials = await PersonCredentialLegacyBackfill.RunAsync(credentialDb, credentialDb.Clock.GetUtcNow());
        await credentialTransaction.CommitAsync();
        Console.WriteLine($"Person credentials: {movedCredentials.Moved} declaration(s) moved to the person, {movedCredentials.Merged} identical copy(ies) joined, " +
            $"{movedCredentials.Empty} empty declaration(s) not moved.");
    }
    catch (Exception error) when (PostgresFailure.IsDatabase(error) || error is InvalidOperationException)
    {
        Console.WriteLine($"Person credentials not moved this run ({error.GetType().Name}); vessel-card declarations stay readable. Rerun DbMigrator to retry.");
    }
}
// MD-03 equipment types: idempotent link of pre-catalog equipment records and part catalog items (MD-04) to the same tenant's equipment type whose code or name their
// free text names exactly, through the audited SaveChanges path under an explicit system actor. Unmatched records stay unlinked
// (review required); nothing is invented and no text is rewritten. A failure leaves every record unlinked and never fails the migration.
await using (var equipmentLinkDb = new PoseidonDbContext(SeedImporter.Options(connection), Guid.Empty,
    new ActorContext("system:equipment-type-link-backfill", "System", Guid.NewGuid().ToString("D"), Source: "Migration"), administrativeImport: true))
{
    try
    {
        await using var equipmentLinkTransaction = await equipmentLinkDb.Database.BeginTransactionAsync();
        var equipmentLinked = await EquipmentTypeLinkBackfill.RunAsync(equipmentLinkDb);
        await equipmentLinkTransaction.CommitAsync();
        Console.WriteLine($"Equipment type links: {equipmentLinked.Linked} equipment record(s) and {equipmentLinked.PartsLinked} catalog part(s) linked; " +
            $"{equipmentLinked.Unmatched} equipment record(s) and {equipmentLinked.PartsUnmatched} catalog part(s) left for review.");
    }
    // QA MD-03 equipment #3: any database failure (also a commit/connection NpgsqlException) or a SaveChanges guard refusal.
    catch (Exception error) when (PostgresFailure.IsDatabase(error) || error is InvalidOperationException)
    {
        Console.WriteLine($"Equipment type links not applied this run ({error.GetType().Name}); records stay unlinked for review. Rerun DbMigrator to retry.");
    }
}
