using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// PO-UAT2 (07.12.2026) blockers 2 and 4: FICTIONAL master data for the synthetic demo tenant, loaded by --demo-fixtures
// (Development/Test, and the documented UAT exception in infra/uat/deploy.sh). Add-missing and idempotent by deterministic ids.
//
// What is seeded, and why it is not a decision:
// * The synthetic operator company is completed and set Active through the same steps as HrEndpoints.UpdateLegalEntity and
//   HrEndpoints.LegalEntityStatus: one field revision per filled core field (source kind Synthetic, FICTIONAL source reference),
//   then a LegalEntityStatus revision with a reason. Company activation is master data with a single declaring actor in the product
//   (no four-eyes step); it is not a safety decision, an approval of a person or a verification of evidence. Only an untouched value
//   (null) is filled, and only a Draft company that ends up complete is activated: an operator's value or state is never changed.
// * People: Seafarer persons declared by the synthetic actor and left Draft (a tester verifies them: HrPersonPolicy.VerifyRejection
//   bars the declaring actor, so any human tester may verify). No name is seeded: names are protected identity values that only the
//   API can encrypt (CrewIdentityStorage), so the person shows as "name unavailable" until a tester records one.
// * Employments on the operator company stay Draft and HR vessel assignments stay Planned: activation and approval are the testers'.
// * Crew positions and Draft crew assignments per vessel (Master included). No status beyond Draft, no policy lineage.
// * Equipment hierarchy per vessel (System > Equipment > Component), criticality unassessed (null = UNKNOWN), Draft, SyntheticUnverified.
// * Voyages: one Draft voyage per ship with declared port names; nothing departed, arrived or closed.
// * The untouched FICTIONAL port-list DRAFT example becomes a draft of Turkish ports with UN/LOCODE codes. It stays a DRAFT:
//   a person approves it on the company rules tab. A changed, approved or withdrawn port list is never touched.
// Nothing here is a verified evidence, a signed safety decision, an approval or a credential.
public static class UatMasterDataFixtures
{
    public const string SourceRef = "synthetic-demo/po-uat2-master-data-v1";
    public static readonly DateTimeOffset CompanyEffectiveFrom = new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);
    public static readonly DateTimeOffset EmploymentStart = new(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);
    public static readonly DateOnly CrewFrom = new(2026, 12, 1);
    public const string CountryCode = "TR", HrTimeZone = "Europe/Istanbul", BaseLocale = "tr-TR";
    public const string ActivationReason = "KURGUSAL UAT sirketi: sentetik demo verisi, gercek bir sirket degildir";

    public static Guid Id(Guid scope, string slot) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.po-uat2.v1:" + scope.ToString("D") + ":" + slot)).AsSpan(0, 16));

    public static string LegalName(Company company) => "KURGUSAL " + company.Name + " Denizcilik A.S.";

    public sealed record CrewSlot(string Slot, string Code, string Rank, string Department, string EmployeeNo);
    public static readonly CrewSlot[] ShipCrew = [
        new("master", "MASTER", "Master", "Deck", "01"), new("chief-officer", "CHIEF_OFFICER", "Chief Officer", "Deck", "02"),
        new("chief-engineer", "CHIEF_ENGINEER", "Chief Engineer", "Engine", "03"), new("second-engineer", "SECOND_ENGINEER", "Second Engineer", "Engine", "04"),
        new("able-seafarer", "ABLE_SEAFARER_DECK", "Able Seafarer Deck", "Deck", "05")];
    public static readonly CrewSlot[] TugCrew = [
        new("tug-master", "TUG_MASTER", "Master", "Deck", "01"), new("tug-engineer", "TUG_ENGINEER", "Chief Engineer", "Engine", "02"),
        new("deckhand", "DECKHAND", "Able Seafarer Deck", "Deck", "03")];

    public sealed record AssetSlot(string Slot, string? Parent, string Level, string Code, string Name, string? Family, string? Type, string? Location);
    public static readonly AssetSlot[] ShipAssets = [
        new("propulsion", null, "System", "KRG-PROP", "Ana tahrik sistemi (KURGUSAL)", "Propulsion", null, "Makine dairesi"),
        new("main-engine", "propulsion", "Equipment", "KRG-ME-01", "Ana makine (KURGUSAL)", "Propulsion", "Main engine", "Makine dairesi"),
        new("turbocharger", "main-engine", "Component", "KRG-ME-01-TC", "Ana makine turbosarji (KURGUSAL)", "Propulsion", "Turbocharger", "Makine dairesi"),
        new("power", null, "System", "KRG-POWER", "Elektrik uretim sistemi (KURGUSAL)", "Power generation", null, "Makine dairesi"),
        new("generator-1", "power", "Equipment", "KRG-DG-01", "Dizel jenerator 1 (KURGUSAL)", "Power generation", "Diesel generator", "Makine dairesi"),
        new("generator-2", "power", "Equipment", "KRG-DG-02", "Dizel jenerator 2 (KURGUSAL)", "Power generation", "Diesel generator", "Makine dairesi"),
        new("emergency-generator", "power", "Equipment", "KRG-EDG-01", "Acil durum jeneratoru (KURGUSAL)", "Power generation", "Emergency generator", "Acil jenerator dairesi"),
        new("steering", null, "System", "KRG-STEER", "Dumen sistemi (KURGUSAL)", "Steering", null, "Dumen dairesi"),
        new("steering-gear", "steering", "Equipment", "KRG-SG-01", "Dumen makinesi (KURGUSAL)", "Steering", "Steering gear", "Dumen dairesi"),
        new("life-saving", null, "System", "KRG-LSA", "Can kurtarma sistemi (KURGUSAL)", "Life-saving appliances", null, "Filika guvertesi"),
        new("lifeboat-1", "life-saving", "Equipment", "KRG-LB-01", "Filika 1 (KURGUSAL)", "Life-saving appliances", "Lifeboat", "Filika guvertesi iskele"),
        new("lifeboat-davit-1", "lifeboat-1", "Component", "KRG-LB-01-DV", "Filika 1 maca (KURGUSAL)", "Life-saving appliances", "Davit", "Filika guvertesi iskele"),
        new("fire-fighting", null, "System", "KRG-FFS", "Yangin sondurme sistemi (KURGUSAL)", "Fire fighting", null, "Makine dairesi"),
        new("emergency-fire-pump", "fire-fighting", "Equipment", "KRG-EFP-01", "Acil yangin pompasi (KURGUSAL)", "Fire fighting", "Emergency fire pump", "Kic pik"),
        new("fuel-tank-1", null, "Equipment", "KRG-TK-FO-01", "Yakit tanki 1 (KURGUSAL)", "Tanks", "Fuel oil tank", "Cift dip")];
    public static readonly AssetSlot[] TugAssets = [
        new("propulsion", null, "System", "KRG-PROP", "Ana tahrik sistemi (KURGUSAL)", "Propulsion", null, "Makine dairesi"),
        new("main-engine-ps", "propulsion", "Equipment", "KRG-ME-PS", "Ana makine iskele (KURGUSAL)", "Propulsion", "Main engine", "Makine dairesi"),
        new("main-engine-sb", "propulsion", "Equipment", "KRG-ME-SB", "Ana makine sancak (KURGUSAL)", "Propulsion", "Main engine", "Makine dairesi"),
        new("thruster-ps", "propulsion", "Equipment", "KRG-AZ-PS", "Azimut iticisi iskele (KURGUSAL)", "Propulsion", "Azimuth thruster", "Kic"),
        new("thruster-sb", "propulsion", "Equipment", "KRG-AZ-SB", "Azimut iticisi sancak (KURGUSAL)", "Propulsion", "Azimuth thruster", "Kic"),
        new("towing", null, "System", "KRG-TOW", "Cekme donanimi (KURGUSAL)", "Towing", null, "Bas ve kic guverte"),
        new("towing-winch", "towing", "Equipment", "KRG-TW-01", "Cekme vinci (KURGUSAL)", "Towing", "Towing winch", "Bas guverte"),
        new("tow-hook", "towing", "Equipment", "KRG-TH-01", "Cekme kancasi (KURGUSAL)", "Towing", "Tow hook", "Kic guverte"),
        new("tow-hook-release", "tow-hook", "Component", "KRG-TH-01-REL", "Cekme kancasi acil birakma (KURGUSAL)", "Towing", "Emergency release", "Kic guverte"),
        new("power", null, "System", "KRG-POWER", "Elektrik uretim sistemi (KURGUSAL)", "Power generation", null, "Makine dairesi"),
        new("generator-1", "power", "Equipment", "KRG-DG-01", "Dizel jenerator 1 (KURGUSAL)", "Power generation", "Diesel generator", "Makine dairesi"),
        new("fifi", null, "System", "KRG-FIFI", "Harici yangin sondurme (FiFi) (KURGUSAL)", "Fire fighting", null, "Ust guverte"),
        new("fifi-pump", "fifi", "Equipment", "KRG-FIFI-P1", "FiFi pompasi (KURGUSAL)", "Fire fighting", "Fire pump", "Makine dairesi"),
        new("life-saving", null, "System", "KRG-LSA", "Can kurtarma sistemi (KURGUSAL)", "Life-saving appliances", null, "Ust guverte"),
        new("liferaft-1", "life-saving", "Equipment", "KRG-LR-01", "Can sali 1 (KURGUSAL)", "Life-saving appliances", "Liferaft", "Ust guverte")];

    // Turkish ports with their UN/LOCODE (UNECE code list). The list is a DRAFT for testing; the company approves its own list.
    public static readonly (string Code, string Name)[] Ports = [
        ("TRIST", "Istanbul"), ("TRMER", "Mersin"), ("TRIZM", "Izmir"), ("TRIZT", "Izmit (Kocaeli)"), ("TRALI", "Aliaga")];
    public const string VoyageCode = "KURGUSAL-SFR-001";

    public static CompanyRuleContent PortListDraft() => CompanyRuleContent.Empty with {
        Title = "KURGUSAL test liman listesi (Turkiye)",
        Basis = "FICTIONAL example for testing. Codes follow UN/LOCODE; the company checks and approves its own list.",
        Items = [.. Ports.Select(p => new RuleItem(p.Code, p.Name + " (" + p.Code + ")", null, null, null))] };

    public static async Task AddMissingAsync(PoseidonDbContext db, SeedData seed, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null)
            throw new UnauthorizedAccessException("Synthetic master data requires an administrative audited transaction.");
        var now = db.Clock.GetUtcNow();
        foreach (var company in seed.Companies) await CompleteCompanyAsync(db, company, now, ct);
        foreach (var vessel in seed.Vessels)
        {
            await AddAssetsAsync(db, vessel, now, ct);
            await AddCrewAsync(db, vessel, now, ct);
            if (vessel.Kind == VesselKind.Ship) await AddVoyageAsync(db, vessel, now, ct);
        }
        foreach (var tenant in seed.Tenants) await UpgradePortListAsync(db, tenant, now, ct);
        await db.SaveChangesAsync(ct);
        // Caller commits.
    }

    /// <summary>The core fields still to fill (only null ones), in the order the API records them.</summary>
    public static (string Field, string Value)[] MissingCompanyFields(Company c) => new (string Field, string? Before, string Value)[] {
        ("LegalName", c.LegalName, LegalName(c)), ("CountryCode", c.CountryCode, CountryCode), ("HrTimeZone", c.HrTimeZone, HrTimeZone),
        ("BaseLocale", c.BaseLocale, BaseLocale),
        ("EffectiveFrom", c.EffectiveFrom?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture), CompanyEffectiveFrom.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture))
    }.Where(x => x.Before is null).Select(x => (x.Field, x.Value)).ToArray();

    internal static async Task CompleteCompanyAsync(PoseidonDbContext db, Company seedCompany, DateTimeOffset now, CancellationToken ct)
    {
        var company = await db.Companies.FindAsync([seedCompany.TenantId, seedCompany.Id], ct);
        // Only a Draft legal entity is completed; Active or Inactive is the operator's state.
        if (company is null || company.LegalEntityStatus != "Draft") return;
        var actor = db.AuditActorId;
        var missing = MissingCompanyFields(company);
        if (missing.Length > 0)
        {
            if (HrLegalEntityPolicy.Validate(company.LegalName ?? LegalName(company), company.CountryCode ?? CountryCode, company.HrTimeZone ?? HrTimeZone,
                    company.BaseLocale ?? BaseLocale, company.EffectiveFrom ?? CompanyEffectiveFrom, company.EffectiveTo).Count > 0)
                return;   // an operator value that does not validate together with ours: leave the draft to a person
            company.LegalEntityRevision = checked(company.LegalEntityRevision + 1);
            foreach (var (field, value) in missing)
                db.LegalEntityFieldRevisions.Add(new() { TenantId = company.TenantId, LegalEntityId = company.Id, Revision = company.LegalEntityRevision,
                    Field = field, Value = value, SourceKind = "Synthetic", SourceRef = SourceRef, ActorId = actor, RecordedAt = now });
            company.LegalName ??= LegalName(company); company.CountryCode ??= CountryCode; company.HrTimeZone ??= HrTimeZone;
            company.BaseLocale ??= BaseLocale; company.EffectiveFrom ??= CompanyEffectiveFrom;
        }
        if (HrLegalEntityPolicy.MissingForActivation(company.LegalName, company.CountryCode, company.HrTimeZone, company.BaseLocale, company.EffectiveFrom).Length > 0
            || !HrLegalEntityPolicy.CanTransition(company.LegalEntityStatus, "Active")) return;
        company.LegalEntityRevision = checked(company.LegalEntityRevision + 1);
        db.LegalEntityFieldRevisions.Add(new() { TenantId = company.TenantId, LegalEntityId = company.Id, Revision = company.LegalEntityRevision,
            Field = "LegalEntityStatus", Value = "Active", SourceKind = "Synthetic", SourceRef = SourceRef, Reason = ActivationReason, ActorId = actor, RecordedAt = now });
        company.LegalEntityStatus = "Active";
    }

    internal static async Task AddAssetsAsync(PoseidonDbContext db, Vessel vessel, DateTimeOffset now, CancellationToken ct)
    {
        foreach (var slot in vessel.Kind == VesselKind.Tug ? TugAssets : ShipAssets)
        {
            var id = Id(vessel.Id, "asset/" + slot.Slot);
            if (await db.Assets.FindAsync([vessel.TenantId, id], ct) != null) continue;
            var asset = new Asset { TenantId = vessel.TenantId, VesselId = vessel.Id, Id = id, ParentId = slot.Parent == null ? null : Id(vessel.Id, "asset/" + slot.Parent),
                Code = slot.Code, Name = slot.Name, Level = slot.Level, SystemFamily = slot.Family, EquipmentType = slot.Type, Location = slot.Location,
                Notes = "KURGUSAL UAT ekipmani; marka, model, seri no ve kritiklik bilinmiyor.", Provenance = "SyntheticUnverified" };
            db.Assets.Add(asset); db.AssetRevisions.Add(asset.Snapshot(now));
        }
    }

    internal static async Task AddCrewAsync(PoseidonDbContext db, Vessel vessel, DateTimeOffset now, CancellationToken ct)
    {
        var actor = db.AuditActorId;
        foreach (var slot in vessel.Kind == VesselKind.Tug ? TugCrew : ShipCrew)
        {
            var person = Id(vessel.Id, "person/" + slot.Slot);
            if (await db.Persons.FindAsync([vessel.TenantId, person], ct) == null)
            {
                db.Persons.Add(new() { TenantId = vessel.TenantId, Id = person, Provenance = "SyntheticUnverified", PersonType = "Seafarer", MasterRevision = 1 });
                db.PersonFieldRevisions.Add(new() { TenantId = vessel.TenantId, PersonId = person, Revision = 1, Field = "PersonType", Value = "Seafarer",
                    SourceKind = "Synthetic", SourceRef = SourceRef, ActorId = actor, RecordedAt = now });
            }
            var position = Id(vessel.Id, "position/" + slot.Slot);
            if (await db.CrewPositions.FindAsync([vessel.TenantId, position], ct) == null)
                db.CrewPositions.Add(new() { TenantId = vessel.TenantId, Id = position, VesselId = vessel.Id, Code = slot.Code, Rank = slot.Rank,
                    Department = slot.Department, Provenance = "SyntheticUnverified" });
            var crew = Id(vessel.Id, "crew-assignment/" + slot.Slot);
            if (await db.CrewAssignments.FindAsync([vessel.TenantId, crew], ct) == null)
            {
                var draft = new CrewAssignment { TenantId = vessel.TenantId, Id = crew, VesselId = vessel.Id, PersonId = person, PositionId = position,
                    From = CrewFrom, Provenance = "SyntheticUnverified" };
                db.CrewAssignments.Add(draft); db.CrewAssignmentRevisions.Add(draft.Snapshot(now));
            }
            var employment = Id(vessel.Id, "employment/" + slot.Slot);
            if (await db.Employments.FindAsync([vessel.TenantId, employment], ct) == null)
                db.Employments.Add(new() { TenantId = vessel.TenantId, Id = employment, PersonId = person, LegalEntityId = vessel.CompanyId,
                    EmployeeNo = EmployeeNo(vessel, slot), EmploymentType = "Employee", StartAt = EmploymentStart, State = "Draft", CreatedBy = actor, CreatedAt = now });
            var assignment = Id(vessel.Id, "hr-assignment/" + slot.Slot);
            if (await db.HrAssignments.FindAsync([vessel.TenantId, assignment], ct) == null)
                db.HrAssignments.Add(new() { TenantId = vessel.TenantId, Id = assignment, EmploymentId = employment, PersonId = person, LegalEntityId = vessel.CompanyId,
                    Kind = "Vessel", VesselId = vessel.Id, PlannedFrom = new DateTimeOffset(CrewFrom.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
                    PlannedTo = new DateTimeOffset(CrewFrom.AddMonths(4).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero), PlannedZoneId = HrTimeZone,
                    State = "Planned", PlannedBy = actor, PlannedAt = now });
        }
    }

    public static string EmployeeNo(Vessel vessel, CrewSlot slot) => "KRG-" + vessel.Code + "-" + slot.EmployeeNo;

    internal static async Task AddVoyageAsync(PoseidonDbContext db, Vessel vessel, DateTimeOffset now, CancellationToken ct)
    {
        var id = Id(vessel.Id, "voyage");
        if (await db.Voyages.AnyAsync(v => v.TenantId == vessel.TenantId && (v.Id == id || v.VesselId == vessel.Id && v.Code == VoyageCode), ct)) return;
        const string from = "Mersin (TRMER)", to = "Istanbul (TRIST)";
        var departure = new DateTimeOffset(2026, 12, 15, 6, 0, 0, TimeSpan.Zero); var arrival = departure.AddDays(3);
        const string notes = "KURGUSAL UAT seferi; gercek bir sefer degildir.";
        db.Voyages.Add(new() { TenantId = vessel.TenantId, Id = id, VesselId = vessel.Id, Code = VoyageCode, FromPort = from, ToPort = to,
            PlannedDepartureAt = departure, PlannedArrivalAt = arrival, Notes = notes, SavedAt = now });
        db.VoyageRevisions.Add(new() { TenantId = vessel.TenantId, VoyageId = id, VesselId = vessel.Id, Revision = 1, Code = VoyageCode, FromPort = from, ToPort = to,
            PlannedDepartureAt = departure, PlannedArrivalAt = arrival, Notes = notes, SavedAt = now });
    }

    internal static async Task UpgradePortListAsync(PoseidonDbContext db, Tenant tenant, DateTimeOffset now, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(PortListDraft(), CompanyRuleFixtures.JsonOptions);
        if (!CompanyRulePolicy.ValidDraft(CompanyRulePolicy.Ports, PortListDraft())) throw new InvalidOperationException("Synthetic rule schema unavailable.");
        var id = CompanyRuleFixtures.RuleId(tenant.Id, CompanyRulePolicy.Ports);
        var rule = await db.CompanyRules.FindAsync([tenant.Id, id], ct);
        // Only the untouched example draft: same id, never saved by a person, never approved or ended, still the old example.
        if (rule == null || rule.Kind != CompanyRulePolicy.Ports || rule.State != CompanyRulePolicy.Draft || rule.Provenance != "SyntheticUnverified" ||
            rule.ApprovedAt != null || rule.EndedAt != null || rule.AuthorsJson != "[]" || rule.ContentJson == json) return;
        if (rule.ContentJson != JsonSerializer.Serialize(CompanyRuleFixtures.Example(CompanyRulePolicy.Ports), CompanyRuleFixtures.JsonOptions)) return;
        rule.ContentJson = json;
        rule.Hash = CompanyRuleFixtures.SyntheticHash(tenant.Id, CompanyRulePolicy.Ports, json);
        rule.SavedAt = now;
    }
}
