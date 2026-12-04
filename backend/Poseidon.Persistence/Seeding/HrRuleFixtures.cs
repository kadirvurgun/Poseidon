using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// OPEN-HR opt-in demo fixture (DemoFixtureCommand only): FICTIONAL company settings as drafts, so that a second account can check and
// approve them. Every amount is an example without any legal meaning. No approval and no calculated value is seeded; operator edits are kept.
internal static class HrRuleFixtures
{
    internal static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Company> companies, CancellationToken ct)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null) throw new UnauthorizedAccessException("Synthetic HR settings require an administrative audited transaction.");
        var actor = db.AuditActorId;
        foreach (var company in companies)
        {
            var leaveType = HrFixtures.Id(company.Id, "leave-type-ledger");
            if (await db.HrLeaveTypes.FindAsync([company.TenantId, leaveType], ct) == null)
                db.HrLeaveTypes.Add(new() { TenantId = company.TenantId, Id = leaveType, LegalEntityId = company.Id, Code = "SYN-ANNUAL", Name = "FICTIONAL annual leave", BalanceMode = "CompanyLedger",
                    CreatedBy = actor, CreatedAt = HrFixtures.SyntheticStart });
            async Task Rule(string kind, string code, string name, string content)
            {
                var id = HrFixtures.Id(company.Id, "rule-" + kind);
                if (await db.HrRuleSets.FindAsync([company.TenantId, id], ct) == null)
                    db.HrRuleSets.Add(new() { TenantId = company.TenantId, Id = id, SeriesId = id, LegalEntityId = company.Id, Kind = kind, Code = code, Name = name, Content = content,
                        EffectiveFrom = DateOnly.FromDateTime(HrFixtures.SyntheticStart.DateTime), Authors = [actor], CreatedBy = actor, CreatedAt = HrFixtures.SyntheticStart });
            }
            await Rule("LeaveEntitlement", "SYN-ANNUAL", "FICTIONAL sample - replace with the company's own rule", HrRulePolicy.Write(new HrLeaveRuleContent(leaveType, null, null, null, "EmploymentYear", "PeriodStart", false, "Limited", 2400,
                [new(0, 0), new(1, 4800), new(5, 7200)])));
            await Rule("TransitionChecklist", "SYN-LEAVING", "FICTIONAL sample - replace with the company's own rule", HrRulePolicy.Write(new HrChecklistContent("Exit",
                [new("FICTIONAL step: work handed over", "Handover", true), new("FICTIONAL step: access rights reviewed", "Access", true), new("FICTIONAL step: equipment returned", "Equipment", false)])));
            await Rule("WorkTime", "SYN-WORK-TIME", "FICTIONAL sample - replace with the company's own rule", HrRulePolicy.Write(new HrWorkTimeContent(720, 3000, 660, 540, 2700, 360, 30, [])));
        }
    }
}
