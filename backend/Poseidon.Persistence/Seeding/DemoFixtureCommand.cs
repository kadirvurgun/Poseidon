using Microsoft.EntityFrameworkCore;

namespace Poseidon.Persistence.Seeding;

// USER-GUIDE-01 UG-2 (D4/D5): explicit DbMigrator command that loads the opt-in FICTIONAL demo
// fixtures into an already seeded Development/Test database, so documentation screenshots show a
// populated but undecided workspace. Never startup, never an HTTP endpoint, never Production.
// It only composes existing add-missing administrative fixtures (TugDemoFixtures: towage plan DRAFT,
// briefing DRAFT, tug daily log DRAFT; AccountMembershipFixtures: one grant-less fictional member;
// CompanyRuleFixtures: one unapproved example draft per company rule kind; HrRuleFixtures: HR setting DRAFTS; WorkflowFixtures: calendar and approver mapping DRAFTS;
// VesselProfileFixtures: FICTIONAL unverified particulars; UatMasterDataFixtures: Active synthetic operator and Draft master data; incomplete defect, work order, critical spare and certificate drafts). No readiness GO, release, execution, acknowledgement, review,
// verification, signature, credential or receipt is seeded; every gate stays UNKNOWN/UNVERIFIED.
// Writes go through the audited SaveChanges path of an administrative-import context, inside one
// transaction; a second run adds nothing and operator edits are preserved.
public static class DemoFixtureCommand
{
    public const string Flag = "--demo-fixtures";

    /// <summary>Exact environment allow-list; any other value (including different casing) is rejected.</summary>
    public static void EnsureAllowed(string environment) => EnsureAllowed(environment, uatSwitch: null);

    /// <summary>Development/Test, or Staging with the explicit synthetic UAT switch (SyntheticSeedPolicy); never Production.</summary>
    public static void EnsureAllowed(string environment, string? uatSwitch) =>
        SyntheticSeedPolicy.EnsureAllowed(environment, uatSwitch, "Synthetic demo fixtures");

    public static async Task RunAsync(string connection, string environment, SeedData seed, CancellationToken ct = default, string? uatSwitch = null)
    {
        EnsureAllowed(environment, uatSwitch);
        seed.Validate();
        await using var db = new PoseidonDbContext(SeedImporter.Options(connection), Guid.Empty,
            new ActorContext("system:synthetic-demo-fixture", "System", Guid.NewGuid().ToString("D"), Source: "SyntheticFixture"),
            administrativeImport: true);
        // Fixtures extend the synthetic seed; they never create tenants or vessels themselves.
        var vesselIds = seed.Vessels.Select(v => v.Id).ToArray();
        if (await db.Vessels.CountAsync(v => vesselIds.Contains(v.Id), ct) != vesselIds.Length)
            throw new InvalidOperationException("Run the synthetic seed import before loading demo fixtures.");
        // B1 QA (13.12.2026): a synthetic vessel retired in UAT takes no new fixture record (RetiredVesselGuard would refuse it and
        // break the deploy); its existing records stay as they are.
        seed = await RetiredVesselGuard.WithoutRetiredVesselsAsync(db, seed, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await TugDemoFixtures.AddMissingAsync(db, seed.Vessels, ct);
        // One FICTIONAL account/membership per tenant on the reserved ".invalid" issuer: no grant,
        // role, vessel scope, delegation, administrator status or credential (AccountMembershipFixtures).
        await AccountMembershipFixtures.AddMissingAsync(db, seed.Tenants, ct);
        // One FICTIONAL complete draft per company rule kind; a person approves it before any step opens (CompanyRuleFixtures).
        await CompanyRuleFixtures.AddMissingAsync(db, seed.Tenants, ct);
        // One FICTIONAL code list draft and one draft of added change-form fields per tenant; a second account publishes them (TenantDefinitionFixtures).
        await TenantDefinitionFixtures.AddMissingAsync(db, seed.Tenants, ct);
        // FICTIONAL company-defined HR settings as drafts; a second account approves them (HrRuleFixtures).
        await HrRuleFixtures.AddMissingAsync(db, seed.Companies, ct);
        // FICTIONAL settings a tester completes and a second account approves: a working calendar and an approver mapping per company.
        await WorkflowFixtures.AddMissingSettingsAsync(db, seed.Companies, ct);
        // FICTIONAL connector and mapping drafts for the fictional partner and for files; a tester completes them and a second account approves.
        await IntegrationFixtures.AddMissingSamplesAsync(db, seed.Companies, ct);
        // UXF-05: three FICTIONAL integration profiles per company (draft / switched off, ".invalid" addresses, invented secret entry names, never enabled).
        await IntegrationProfileFixtures.AddMissingAsync(db, seed.Companies, db.Clock.GetUtcNow(), ct);
        // UXF-10: two FICTIONAL notification escalation rules per tenant (out of force, system role targets, never put in force by the seed).
        await NotificationEscalationRuleFixtures.AddMissingAsync(db, seed.Tenants, db.Clock.GetUtcNow(), ct);
        // One FICTIONAL muster list draft without people per ship; a tester completes it and a second account approves it.
        await SafetyRecordFixtures.AddMissingAsync(db, seed.Vessels, ct);
        // One FICTIONAL unfinished draft of the Master's review per vessel; nothing is submitted or accepted (SmsReviewFixtures).
        await SmsReviewFixtures.AddMissingAsync(db, seed.Vessels, ct);
        // NP-05: PROPOSED emission factor DRAFTS with their source citations per tenant and one FICTIONAL incomplete fuel report DRAFT per vessel; nothing is approved, submitted or verified (EmissionFixtures).
        await EmissionFixtures.AddMissingAsync(db, seed.Tenants, seed.Vessels, ct);
        // One FICTIONAL appraisal template DRAFT per tenant. Nobody is appraised and nothing is approved (CrewAppraisalFixtures).
        await CrewAppraisalFixtures.AddMissingAsync(db, seed.Tenants, ct);
        // NP-06/NP-09: a FICTIONAL certificate draft and correction request per synthetic person, a FICTIONAL starter template draft per tenant (SelfServiceFixtures).
        await SelfServiceFixtures.AddMissingAsync(db, seed.Vessels, ct);
        // U-13: FICTIONAL, unverified vessel particulars (flag, type, GT, class, build date, trading area, cargo) on untouched synthetic profiles.
        await VesselProfileFixtures.AddMissingAsync(db, seed.Vessels, ct);
        // MD-01: FICTIONAL registry particulars (IMO 1000xxx with check digit, MMSI on the unallocated MID 200, FIC call signs) on untouched vessels.
        await VesselRegistryParticularsFixtures.AddMissingAsync(db, seed.Vessels, ct);
        // U-18: one incomplete FICTIONAL record per vessel in the modules the dashboards read (defects, work orders, critical spares,
        // vessel certificates), so an indicator can be read instead of "no record in this module". Nothing is closed, released, verified
        // or given an expiry: an incomplete spare and certificate stay UNKNOWN (review required), never a zero.
        await DefectFixtures.AddMissingAsync(db, seed.Vessels, ct);
        await WorkOrderFixtures.AddMissingAsync(db, seed.Vessels, ct);
        await CriticalSpareFixtures.AddMissingAsync(db, seed.Vessels, ct);
        await VesselCertificateFixtures.AddMissingAsync(db, seed.Vessels, ct);
        // One FICTIONAL incomplete permit-to-work draft per vessel; nothing is submitted, approved or active (PermitToWorkFixtures).
        await PermitToWorkFixtures.AddMissingAsync(db, seed.Vessels, ct);
        // One FICTIONAL incomplete idea draft per company; nobody evaluates a draft (IdeaFixtures).
        await IdeaFixtures.AddMissingAsync(db, seed.Companies, ct);
        // One FICTIONAL catalog position per tenant; with a seeded person one Planned training item and one Open qualification review, never a decision (HrTalentFixtures).
        await HrTalentFixtures.AddMissingAsync(db, seed.Tenants, ct);
        // STCW-01: with a seeded person one FICTIONAL incomplete personnel document draft; never submitted or verified (PersonCredentialFixtures).
        await PersonCredentialFixtures.AddMissingAsync(db, seed.Tenants, ct);
        // One FICTIONAL rubric draft and one FICTIONAL non-monetary catalog draft per tenant; nothing published, credited or awarded (RewardFixtures).
        await RewardFixtures.AddMissingAsync(db, seed.Tenants, ct);
        // UAT5-ACCESS: one FICTIONAL tenant role DRAFT per tenant; synthetic, so it is never published or assigned (TenantRoleFixtures).
        await TenantRoleFixtures.AddMissingAsync(db, seed.Tenants, ct);
        // IDENTITY-LOCAL-01: three example job titles and two FICTIONAL user groups without members or permissions (IdentityOrganizationFixtures).
        await IdentityOrganizationFixtures.AddMissingAsync(db, seed.Tenants, ct);
        // MD-02: two FICTIONAL fleet groups and a starter vessel type catalog per tenant; no vessel is classified (FleetClassificationFixtures).
        await FleetClassificationFixtures.AddMissingAsync(db, seed.Tenants, ct);
        // MD-04: a few FICTIONAL tenant catalog parts (PartCatalogFixtures); nothing stocked, requisitioned or approved.
        await PartCatalogFixtures.AddMissingAsync(db, seed.Tenants, ct);
        // NP-12: FICTIONAL suppliers, stores, an incomplete requisition draft per vessel and an approval limit draft (PurchasingFixtures); no stock, price or approval.
        await PurchasingFixtures.AddMissingAsync(db, seed.Tenants, seed.Vessels, ct);
        // NP-13: a finance settings DRAFT without tolerances or portal lifetime and a budget DRAFT per vessel (FinanceFixtures); no invoice, payment, link or approval.
        await FinanceFixtures.AddMissingAsync(db, seed.Tenants, seed.Vessels, ct);
        // NP-14: a FICTIONAL company wage scale DRAFT without a pro rata basis (PayrollFixtures); no statement, claim, allotment or approval.
        await PayrollFixtures.AddMissingAsync(db, seed.Tenants, ct);
        // MD-03: a few FICTIONAL training types (TrainingTypeFixtures); no approved catalog, no validity, nobody trained.
        await TrainingTypeFixtures.AddMissingAsync(db, seed.Tenants, ct);
        // MD-03: a few FICTIONAL equipment types (EquipmentTypeFixtures); no equipment linked, verified or declared fit for service.
        await EquipmentTypeFixtures.AddMissingAsync(db, seed.Tenants, ct);
        // PO-UAT2 blocker 4: tow equipment per tug (towline, winch, hook, emergency release, FiFi; condition Unknown, nothing verified) and
        // one FICTIONAL incomplete voyage and watch handover draft per ship, so the towage plan and the daily records have something to pick.
        await TowEquipmentFixtures.AddMissingAsync(db, seed.Vessels, ct);
        // NP-02: one FICTIONAL, incomplete and expired forecast per synthetic towage request; it never makes a weather check pass (TugWeatherFixtures).
        await TugWeatherFixtures.AddMissingAsync(db, seed.Vessels, ct);
        await VoyageRecordFixtures.AddMissingAsync(db, seed.Vessels, ct);
        // PO-UAT2 blockers 2 and 4: the synthetic operator completed and Active, Draft people/employments/crew assignments with a Master,
        // an equipment hierarchy per vessel, a planned voyage and a Turkish port-list DRAFT (UatMasterDataFixtures). No approval or verification.
        await UatMasterDataFixtures.AddMissingAsync(db, seed, ct);
        // RAD-005: three FICTIONAL digital infrastructure entries per vessel, none checked, so each stays REVIEW_REQUIRED (DigitalAssetFixtures).
        await DigitalAssetFixtures.AddMissingAsync(db, seed.Vessels, ct);
        // NP-03: one FICTIONAL incomplete reminder rule draft per source and tenant; nothing approved, raised or sent (DueNoticeFixtures).
        await DueNoticeFixtures.AddMissingAsync(db, seed.Tenants, ct);
        // PS-VDR-AN-01: one FICTIONAL incomplete VDR profile per vessel, applicability REVIEW_REQUIRED; no test, task, package or review (VdrFixtures).
        await VdrFixtures.AddMissingAsync(db, seed.Vessels, ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }
}
