using System.Security.Cryptography;
using System.Text;

namespace Poseidon.Persistence.Seeding;

// PLAN-1511-5201 synthetic HR fixture. Idempotent by deterministic ids; it adds only missing rows and never
// rewrites operator edits. No real person/company data, no verified person, no active employment, no approved
// assignment and no actual (fiilî) fact is seeded. Roles stay Unverified; legal entities stay incomplete Drafts.
internal static class HrFixtures
{
    internal static readonly DateTimeOffset SyntheticStart = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    internal static Guid Id(Guid scope, string kind) =>
        new(SHA256.HashData(scope.ToByteArray().Concat(Encoding.UTF8.GetBytes("SYNTHETIC-HR-5201-" + kind)).ToArray()).AsSpan(0, 16));

    internal static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Company> companies, IEnumerable<Vessel> vessels, CancellationToken ct)
    {
        var actor = db.AuditActorId;
        foreach (var company in companies)
        {
            var identifier = Id(company.Id, "identifier");
            if (await db.LegalEntityIdentifiers.FindAsync([company.TenantId, identifier], ct) == null)
                db.LegalEntityIdentifiers.Add(new() { TenantId = company.TenantId, Id = identifier, LegalEntityId = company.Id, Type = "Other",
                    Issuer = "SYNTHETIC-FIXTURE", Value = "SYN-" + company.Id.ToString("N")[..12].ToUpperInvariant(), SourceKind = "Synthetic",
                    SourceRef = "synthetic-demo/hr-5201-v1", CreatedBy = actor, CreatedAt = SyntheticStart });
            var employer = Id(company.Id, "employer-role");
            if (await db.LegalEntityRoles.FindAsync([company.TenantId, employer], ct) == null)
                db.LegalEntityRoles.Add(new() { TenantId = company.TenantId, Id = employer, LegalEntityId = company.Id, Role = "Employer",
                    EffectiveFrom = SyntheticStart, SourceKind = "Synthetic", SourceRef = "synthetic-demo/hr-5201-v1", CreatedBy = actor, CreatedAt = SyntheticStart });
            // One incomplete draft unit; no active department and no approval is ever seeded.
            var department = Id(company.Id, "department");
            if (await db.HrDepartments.FindAsync([company.TenantId, department], ct) == null)
                db.HrDepartments.Add(new() { TenantId = company.TenantId, Id = department, LegalEntityId = company.Id, Code = "SYN-OPS",
                    Name = "Synthetic operations", CreatedBy = actor, PreparedBy = actor, Authors = [actor], CreatedAt = SyntheticStart });
            // One draft leave type without a balance; no entitlement, approval or balance entry is ever seeded.
            var leaveType = Id(company.Id, "leave-type");
            if (await db.HrLeaveTypes.FindAsync([company.TenantId, leaveType], ct) == null)
                db.HrLeaveTypes.Add(new() { TenantId = company.TenantId, Id = leaveType, LegalEntityId = company.Id, Code = "SYN-LEAVE",
                    Name = "Synthetic leave", BalanceMode = "None", CreatedBy = actor, CreatedAt = SyntheticStart });
            // One draft contract type without a follow-up period; nothing is approved and no period is assumed.
            var contractType = Id(company.Id, "contract-type");
            if (await db.HrContractTypes.FindAsync([company.TenantId, contractType], ct) == null)
                db.HrContractTypes.Add(new() { TenantId = company.TenantId, Id = contractType, LegalEntityId = company.Id, Code = "SYN-CONTRACT",
                    Name = "Synthetic contract", CreatedBy = actor, CreatedAt = SyntheticStart });
            // One draft shift template. No approval, roster, assigned person or attendance is ever seeded.
            var shiftTemplate = Id(company.Id, "shift-template");
            if (await db.HrShiftTemplates.FindAsync([company.TenantId, shiftTemplate], ct) == null)
                db.HrShiftTemplates.Add(new() { TenantId = company.TenantId, Id = shiftTemplate, SeriesId = shiftTemplate, LegalEntityId = company.Id, Code = "SYN-SHIFT",
                    Name = "Synthetic office shift", WorkCategory = "Other", StartTime = new(8, 0), EndTime = new(16, 0), RequiredCount = 1, Authors = [actor], CreatedBy = actor, CreatedAt = SyntheticStart });
        }
        foreach (var vessel in vessels)
        {
            // CrewFixtures seeds one synthetic Person per vessel with Person.Id == Vessel.Id (the single person master).
            var employment = Id(vessel.Id, "employment");
            if (await db.Employments.FindAsync([vessel.TenantId, employment], ct) == null)
                db.Employments.Add(new() { TenantId = vessel.TenantId, Id = employment, PersonId = vessel.Id, LegalEntityId = vessel.CompanyId,
                    EmployeeNo = "SYN-" + vessel.Code, EmploymentType = "Employee", StartAt = SyntheticStart, State = "Draft",
                    CreatedBy = actor, CreatedAt = SyntheticStart });
            var assignment = Id(vessel.Id, "assignment");
            if (await db.HrAssignments.FindAsync([vessel.TenantId, assignment], ct) == null)
                db.HrAssignments.Add(new() { TenantId = vessel.TenantId, Id = assignment, EmploymentId = employment, PersonId = vessel.Id,
                    LegalEntityId = vessel.CompanyId, Kind = "Vessel", VesselId = vessel.Id, PlannedFrom = SyntheticStart.AddMonths(1),
                    PlannedTo = SyntheticStart.AddMonths(4), PlannedZoneId = "UTC", State = "Planned", PlannedBy = actor, PlannedAt = SyntheticStart });
            // An unsubmitted draft plan only. No actual absence is ever seeded.
            var leave = Id(vessel.Id, "leave-request");
            if (await db.HrLeaveRequests.FindAsync([vessel.TenantId, leave], ct) == null)
                db.HrLeaveRequests.Add(new() { TenantId = vessel.TenantId, Id = leave, EmploymentId = employment, PersonId = vessel.Id, LegalEntityId = vessel.CompanyId,
                    LeaveTypeId = Id(vessel.CompanyId, "leave-type"), FromAt = SyntheticStart.AddMonths(5), ToAt = SyntheticStart.AddMonths(5).AddDays(7), ZoneId = "UTC",
                    CreatedBy = actor, PreparedBy = actor, Authors = [actor], CreatedAt = SyntheticStart });
            // An unsubmitted draft without a document. No verified evidence, approved contract, exit plan or transfer is ever seeded.
            var contract = Id(vessel.Id, "contract");
            if (await db.HrContracts.FindAsync([vessel.TenantId, contract], ct) == null)
                db.HrContracts.Add(new() { TenantId = vessel.TenantId, Id = contract, EmploymentId = employment, PersonId = vessel.Id, LegalEntityId = vessel.CompanyId,
                    ContractTypeId = Id(vessel.CompanyId, "contract-type"), Kind = "Initial", Code = "SYN-" + vessel.Code, Rank = "Primary", ValidFrom = DateOnly.FromDateTime(SyntheticStart.DateTime),
                    ZoneId = "UTC", Authors = [actor], CreatedBy = actor, CreatedAt = SyntheticStart });
        }
    }
}
