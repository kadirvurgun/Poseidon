using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Poseidon.Persistence.Seeding;
using Testcontainers.PostgreSql;
using Xunit;

namespace Poseidon.Persistence.Tests;

// USER-GUIDE-01 UG-2 / D5: the screenshot demo command is idempotent, audited and seeds no decision.
[Trait("Category", "Integration")]
public sealed class DemoFixtureCommandPostgresTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer container = new PostgreSqlBuilder("postgres:18.6").Build();
    public async ValueTask InitializeAsync() => await container.StartAsync(TestContext.Current.CancellationToken);
    public async ValueTask DisposeAsync() => await container.DisposeAsync();

    [Fact]
    public async Task Demo_fixture_command_requires_seed_is_idempotent_attributed_and_seeds_no_decision_or_grant()
    {
        var ct = TestContext.Current.CancellationToken;
        var seed = SeedValidationTests.Demo();
        var connection = container.GetConnectionString();
        await using (var migrate = new PoseidonDbContext(SeedImporter.Options(connection), Guid.Empty, ActorContext.SeedImport(), administrativeImport: true))
            await migrate.Database.MigrateAsync(ct);
        // Without the synthetic seed the command refuses instead of inventing vessels.
        await Assert.ThrowsAsync<InvalidOperationException>(() => DemoFixtureCommand.RunAsync(connection, "Development", seed, ct));
        await using (var setup = new PoseidonDbContext(SeedImporter.Options(connection, seed), Guid.Empty, ActorContext.SeedImport(), administrativeImport: true))
            await setup.Database.MigrateAsync(ct);

        await DemoFixtureCommand.RunAsync(connection, "Development", seed, ct);
        await using var first = new PoseidonDbContext(SeedImporter.Options(connection), Guid.Empty, ActorContext.SeedImport(), administrativeImport: true);
        var audits = await first.AuditEvents.CountAsync(a => a.ActorId == "system:synthetic-demo-fixture", ct);
        Assert.True(audits > 0);
        await DemoFixtureCommand.RunAsync(connection, "Test", seed, ct);
        Assert.Equal(audits, await first.AuditEvents.CountAsync(a => a.ActorId == "system:synthetic-demo-fixture", ct));

        var tugs = seed.Vessels.Where(v => v.Kind == VesselKind.Tug).Select(v => v.Id).ToArray();
        Assert.All(await first.TowagePlans.Where(p => tugs.Contains(p.VesselId)).ToArrayAsync(ct), p => Assert.Equal("DRAFT", p.State));
        Assert.All(await first.TowageBriefings.Where(b => tugs.Contains(b.VesselId)).ToArrayAsync(ct), b => Assert.Equal("DRAFT", b.State));
        Assert.Empty(await first.TowageExecutions.Where(x => tugs.Contains(x.VesselId)).ToArrayAsync(ct));
        // NP-02: one FICTIONAL forecast per tug, without all values and outside any future window, so it can never make a weather check pass.
        var weather = await first.TugWeatherRecords.ToArrayAsync(ct); Assert.Equal(tugs.Order(), weather.Select(w => w.VesselId).Order());
        Assert.All(weather, w => { Assert.Equal((Guid.Empty, 1L, (decimal?)null), (w.CreatedBy, w.Revision, w.VisibilityMiles)); Assert.StartsWith("FICTIONAL", w.Source, StringComparison.Ordinal); Assert.True(w.ValidTo < DateTimeOffset.UtcNow); });
        Assert.Equal(weather.Length, await first.TugWeatherRevisions.CountAsync(ct));
        // Second safety QA: the package does not roll back while weather history exists, and nothing has changed after the refusal. Down runs newest first:
        // the NP-14 payroll package, whose FICTIONAL wage scale draft the fixture also seeds, refuses before the weather package is reached; either way nothing changes.
        var refusal = await Assert.ThrowsAnyAsync<Exception>(() => first.GetService<IMigrator>().MigrateAsync("20261214023823_CyberInventoryRuleKind", ct));
        var refused = Assert.IsType<PostgresException>(refusal as PostgresException ?? refusal.InnerException); Assert.Equal("55000", refused.SqlState); Assert.StartsWith("payroll_rollback_refused", refused.MessageText, StringComparison.Ordinal);
        Assert.Equal(weather.Length, await first.TugWeatherRevisions.CountAsync(ct));
        var rules = await first.CompanyRules.ToArrayAsync(ct); Assert.Equal(seed.Tenants.Count() * Poseidon.Domain.CompanyRulePolicy.Kinds.Length, rules.Length);
        // MD-02: FICTIONAL fleet groups and a starter type catalog, all Active; no vessel is classified by the fixture.
        Assert.Equal(seed.Tenants.Count() * FleetClassificationFixtures.Groups.Length, await first.FleetGroups.CountAsync(g => g.Status == "Active", ct));
        Assert.Equal(seed.Tenants.Count() * FleetClassificationFixtures.Types.Length, await first.VesselTypes.CountAsync(t => t.Status == "Active", ct));
        Assert.False(await first.Vessels.AnyAsync(v => v.FleetGroupId != null || v.VesselTypeId != null, ct));
        // MD-04: FICTIONAL catalog parts, all Active.
        Assert.Equal(seed.Tenants.Count() * PartCatalogFixtures.Parts.Length, await first.PartCatalogItems.CountAsync(p => p.Status == "Active", ct));
        // MD-03: FICTIONAL training types, all Active, none with an asserted validity.
        Assert.Equal(seed.Tenants.Count() * TrainingTypeFixtures.Types.Length, await first.TrainingTypes.CountAsync(t => t.Status == "Active" && t.ValidityMonths == null, ct));
        // MD-03: FICTIONAL equipment types, all Active, and no equipment record is linked to them by the fixture.
        Assert.Equal(seed.Tenants.Count() * EquipmentTypeFixtures.Types.Length, await first.EquipmentTypes.CountAsync(t => t.Status == "Active" && t.Code.StartsWith("KURGUSAL-EQT-"), ct));
        Assert.All(rules, r => Assert.Equal(("DRAFT", "SyntheticUnverified", (Guid?)null), (r.State, r.Provenance, r.ApprovedBy)));
        var musters = await first.SafetyRecords.ToArrayAsync(ct); Assert.Equal(seed.Vessels.Count(), musters.Length); Assert.All(musters, m => Assert.Equal(("MUSTER", "DRAFT", 1L), (m.Kind, m.State, m.Revision)));
        // U-13: untouched synthetic profiles get one FICTIONAL, still Synthetic (unverified) revision; a second run adds none.
        var profiles = await first.RegulatoryDrafts.ToArrayAsync(ct);
        Assert.All(profiles, p => Assert.Equal((2L, "Synthetic"), (p.Revision, p.Provenance)));
        Assert.All(profiles, p => { var c = RegulatoryDraftStorage.Deserialize(p.ContentJson); Assert.Equal("Known", c.Imo.State); Assert.Equal("Unknown", c.SourceObservedAt.State);
            Assert.Contains("FICTIONAL", c.Declaration.Value, StringComparison.Ordinal); });
        Assert.Equal(seed.Vessels.Count() * 2, await first.RegulatoryDraftRevisions.CountAsync(ct));
        // U-18: one incomplete record per vessel in the dashboard modules; nothing released, closed or verified.
        Assert.Equal(seed.Vessels.Count(), await first.Defects.CountAsync(d => d.Provenance == "SyntheticUnverified", ct));
        Assert.Equal(seed.Vessels.Count(), await first.WorkOrders.CountAsync(w => w.Provenance == "SyntheticUnverified", ct));
        Assert.Empty(await first.WorkOrderExecutions.ToArrayAsync(ct));
        Assert.Equal(seed.Vessels.Count(), await first.CriticalSpares.CountAsync(ct));
        Assert.Equal(seed.Vessels.Count(), await first.VesselCertificates.CountAsync(ct));
        // STCW-01: at most one FICTIONAL incomplete person document draft per tenant; never submitted, verified or given an expiry.
        var personDocs = await first.PersonCredentials.Where(c => c.Provenance == "SyntheticUnverified").ToArrayAsync(ct);
        Assert.InRange(personDocs.Length, 1, seed.Tenants.Count());
        Assert.All(personDocs, c => { Assert.Equal(Poseidon.Domain.PersonCredentialStates.Draft, c.State); Assert.Null(c.ExpiryDate); Assert.Null(c.EvidenceFileId);
            Assert.Null(c.SubmittedAt); Assert.StartsWith("FICTIONAL", c.TypeCode, StringComparison.Ordinal); });
        Assert.Equal(0, await first.PersonCredentialVerifications.CountAsync(ct));
        var hrRules = await first.HrRuleSets.ToArrayAsync(ct);
        Assert.NotEmpty(hrRules);
        Assert.All(hrRules, r => { Assert.Equal("Draft", r.State); Assert.Null(r.ApprovedBy); Assert.StartsWith("FICTIONAL", r.Name, StringComparison.Ordinal); });
        Assert.Empty(await first.HrLeaveBalanceEntries.ToArrayAsync(ct));
        var memberships = await first.AccountMemberships.Where(m => m.Source == "SyntheticUnverified").ToArrayAsync(ct);
        Assert.Equal(seed.Tenants.Count(), memberships.Length);
        Assert.All(memberships, m => Assert.Equal(0, m.AccessRevision));
        Assert.All(await first.UserAccounts.Where(a => a.Source == "SyntheticUnverified").ToArrayAsync(ct),
            a => Assert.Equal(AccountMembershipFixtures.SyntheticIssuer, a.Issuer));

        // PO-UAT2 blocker 2: the synthetic operators are complete and Active, each step recorded as a field revision with a reason for the state.
        var companies = await first.Companies.ToArrayAsync(ct);
        Assert.All(companies, c => Assert.Equal(("Active", "TR", "Europe/Istanbul", "tr-TR", UatMasterDataFixtures.CompanyEffectiveFrom, 2L),
            (c.LegalEntityStatus, c.CountryCode, c.HrTimeZone, c.BaseLocale, c.EffectiveFrom, c.LegalEntityRevision)));
        Assert.All(companies, c => Assert.StartsWith("KURGUSAL ", c.LegalName, StringComparison.Ordinal));
        var companyRevisions = await first.LegalEntityFieldRevisions.ToArrayAsync(ct);
        Assert.Equal(companies.Length * 6, companyRevisions.Length);
        Assert.All(companyRevisions, r => Assert.Equal(("Synthetic", "system:synthetic-demo-fixture"), (r.SourceKind, r.ActorId)));
        Assert.All(companyRevisions.Where(r => r.Field == "LegalEntityStatus"), r => Assert.Equal(UatMasterDataFixtures.ActivationReason, r.Reason));
        // PO-UAT2 blocker 4: people, employments and crew stay unverified drafts; nobody is activated, verified or approved.
        var ships = seed.Vessels.Count(v => v.Kind == VesselKind.Ship); var tugCount = seed.Vessels.Count(v => v.Kind == VesselKind.Tug);
        var people = ships * UatMasterDataFixtures.ShipCrew.Length + tugCount * UatMasterDataFixtures.TugCrew.Length;
        var seeded = await first.Persons.Where(p => p.PersonType == "Seafarer").ToArrayAsync(ct);
        Assert.Equal(people, seeded.Length);
        Assert.All(seeded, p => Assert.Equal(("Draft", "SyntheticUnverified", (string?)null), (p.MasterState, p.Provenance, p.FullName)));
        var employments = await first.Employments.Where(e => e.EmployeeNo.StartsWith("KRG-")).ToArrayAsync(ct);
        Assert.Equal(people, employments.Length);
        Assert.All(employments, e => Assert.Equal(("Draft", (string?)null), (e.State, e.ActivatedBy)));
        var crew = await first.CrewAssignments.Where(a => a.From == UatMasterDataFixtures.CrewFrom).ToArrayAsync(ct);
        Assert.Equal(people, crew.Length);
        Assert.All(crew, a => Assert.Equal(("Draft", (string?)null), (a.Status, a.AssignmentPolicyVersion)));
        Assert.Equal(seed.Vessels.Count(), await first.CrewPositions.CountAsync(p => p.Code == "MASTER" || p.Code == "TUG_MASTER", ct));
        Assert.All(await first.HrAssignments.Where(a => a.PlannedZoneId == "Europe/Istanbul").ToArrayAsync(ct), a => Assert.Null(a.ApprovedBy));
        var assets = ships * UatMasterDataFixtures.ShipAssets.Length + tugCount * UatMasterDataFixtures.TugAssets.Length;
        var hierarchy = await first.Assets.Where(a => a.Code!.StartsWith("KRG-")).ToArrayAsync(ct);
        Assert.Equal(assets, hierarchy.Length);
        Assert.All(hierarchy, a => Assert.Equal(("SyntheticUnverified", (string?)null), (a.Provenance, a.Criticality)));
        Assert.Equal(tugCount * Poseidon.Domain.TowEquipmentPolicy.Kinds.Length, await first.TowEquipmentItems.CountAsync(ct));
        Assert.All(await first.Voyages.ToArrayAsync(ct), v => Assert.Equal(Poseidon.Domain.VoyagePolicy.Draft, v.State));
        Assert.Equal(ships, await first.Voyages.CountAsync(v => v.Code == UatMasterDataFixtures.VoyageCode, ct));
        var ports = await first.CompanyRules.Where(r => r.Kind == Poseidon.Domain.CompanyRulePolicy.Ports).ToArrayAsync(ct);
        Assert.All(ports, r => { Assert.Equal("DRAFT", r.State); Assert.Null(r.ApprovedAt); Assert.Contains("TRMER", r.ContentJson, StringComparison.Ordinal); });
        // NP-11: one unfinished review draft per vessel and one appraisal template draft per tenant. No step of a person, and nobody is appraised.
        var reviews = await first.SmsReviews.ToArrayAsync(ct); Assert.Equal(seed.Vessels.Count(), reviews.Length); Assert.All(reviews, r => { Assert.Equal("DRAFT", r.State); Assert.Null(r.ReviewedOn); }); Assert.Empty(await first.SmsReviewActions.ToArrayAsync(ct));
        var templates = await first.AppraisalTemplates.ToArrayAsync(ct); Assert.Equal(seed.Tenants.Count(), templates.Length); Assert.All(templates, t => { Assert.Equal("DRAFT", t.State); Assert.Null(t.ApprovedBy); Assert.Contains("FICTIONAL", t.ContentJson, StringComparison.Ordinal); });
        Assert.Empty(await first.CrewAppraisals.ToArrayAsync(ct));
        // NP-06/NP-09: a FICTIONAL draft and request per synthetic person, never reviewed or answered, and a starter template draft per tenant; no matrix.
        var selfDrafts = await first.CrewCredentialDrafts.ToArrayAsync(ct); Assert.NotEmpty(selfDrafts); Assert.All(selfDrafts, d => Assert.Equal(("DRAFT", "SyntheticUnverified", (Guid?)null), (d.State, d.Provenance, d.ReviewedBy)));
        Assert.Empty(await first.CrewCredentialDraftFiles.ToArrayAsync(ct)); Assert.All(await first.CrewCorrectionRequests.ToArrayAsync(ct), r => Assert.Equal(("OPEN", (Guid?)null), (r.State, r.DecidedBy)));
        var starterCopies = await first.RiskStarterCopies.ToArrayAsync(ct); Assert.Equal(seed.Tenants.Count(), starterCopies.Length); Assert.All(starterCopies, x => Assert.Equal("TEMPLATE", x.TargetKind));
    }

    [Fact]
    public async Task Master_data_keeps_an_operator_company_value_and_never_reactivates_an_inactive_company()
    {
        var ct = TestContext.Current.CancellationToken;
        var seed = SeedValidationTests.Demo();
        var connection = container.GetConnectionString();
        await using (var setup = new PoseidonDbContext(SeedImporter.Options(connection, seed), Guid.Empty, ActorContext.SeedImport(), administrativeImport: true))
            await setup.Database.MigrateAsync(ct);
        var (kept, inactive) = (seed.Companies[0], seed.Companies[1]);
        await using (var edit = new PoseidonDbContext(SeedImporter.Options(connection), Guid.Empty, ActorContext.SeedImport(), administrativeImport: true))
        {
            var a = await edit.Companies.SingleAsync(c => c.Id == kept.Id, ct); a.LegalName = "Operator recorded name";
            // Only an active company becomes inactive (Draft -> Active -> Inactive), so it holds every core field (CK_Company_LegalEntityActive).
            // The operator's values differ from the fixture's, so a fixture that touched the company would show.
            var b = await edit.Companies.SingleAsync(c => c.Id == inactive.Id, ct);
            (b.LegalName, b.CountryCode, b.HrTimeZone, b.BaseLocale, b.EffectiveFrom) = ("Operator closed company", "GR", "Europe/Athens", "el-GR", new DateTimeOffset(2021, 1, 1, 0, 0, 0, TimeSpan.Zero));
            b.LegalEntityStatus = "Inactive";
            await edit.SaveChangesAsync(ct);
        }
        await DemoFixtureCommand.RunAsync(connection, "Development", seed, ct);
        await using var read = new PoseidonDbContext(SeedImporter.Options(connection), Guid.Empty, ActorContext.SeedImport(), administrativeImport: true);
        var first = await read.Companies.SingleAsync(c => c.Id == kept.Id, ct);
        Assert.Equal(("Operator recorded name", "Active", "TR"), (first.LegalName, first.LegalEntityStatus, first.CountryCode));
        var second = await read.Companies.SingleAsync(c => c.Id == inactive.Id, ct);
        Assert.Equal(("Inactive", "Operator closed company", "GR", "Europe/Athens", "el-GR"), (second.LegalEntityStatus, second.LegalName, second.CountryCode, second.HrTimeZone, second.BaseLocale));
        Assert.DoesNotContain(await read.LegalEntityFieldRevisions.ToArrayAsync(ct), r => r.LegalEntityId == inactive.Id);
        Assert.DoesNotContain(await read.LegalEntityFieldRevisions.ToArrayAsync(ct), r => r.LegalEntityId == kept.Id && r.Field == "LegalName");
    }
}
