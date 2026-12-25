using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// UXF-10 optional demo fixture (--demo-fixtures only): per tenant two FICTIONAL notification escalation rules so the "Bildirim yükseltme kuralları"
// grid has rows to show. Both are OUT OF FORCE (Active = false) and SyntheticUnverified, which the database refuses to put in force until a person
// edits the rule (the edit makes it that person's declaration). Targets are fixed system role bundles only; no person, no notice, no escalation,
// no acknowledgement is seeded, and the notification engine does not read these rows anyway. Add-missing by deterministic id and name.
public static class NotificationEscalationRuleFixtures
{
    public static readonly (string Key, string Name, string Kind, string Severity, int Minutes, string Bundle)[] Rules =
    [
        ("maintenance-due", "KURGUSAL: vadesi gelen bakım bildirimi başmühendise", NotificationEscalationRulePolicy.MaintenanceDue, NotificationEscalationRulePolicy.Warning, 120, "chief-engineer"),
        ("vessel-certificate", "KURGUSAL: kritik gemi sertifikası bildirimi DPA/HSEQ'ya", DueNoticePolicy.VesselCertificate, NotificationEscalationRulePolicy.Critical, 480, "dpa-hseq"),
    ];

    public static Guid Id(Guid tenant, string key) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.notification-escalation-rule.v1:" + tenant.ToString("D") + ":" + key)).AsSpan(0, 16));

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Tenant> tenants, DateTimeOffset now, CancellationToken ct = default)
    {
        foreach (var tenant in tenants)
        {
            foreach (var r in Rules)
            {
                var id = Id(tenant.Id, r.Key);
                if (await db.NotificationEscalationRules.AnyAsync(x => x.TenantId == tenant.Id && (x.Id == id || x.Name == r.Name), ct)) continue;
                var bundle = MembershipRoleBundles.Find(r.Bundle) ?? throw new InvalidOperationException("Unknown system role bundle in the escalation rule fixture.");
                db.NotificationEscalationRules.Add(new NotificationEscalationRule
                {
                    TenantId = tenant.Id, Id = id, Name = r.Name, SourceKind = r.Kind, MinSeverity = r.Severity, WaitMinutes = r.Minutes,
                    TargetKind = NotificationEscalationRulePolicy.RoleTarget, TargetRoleId = bundle.RoleId, Active = false,
                    Notes = "FICTIONAL example; out of force. The notification engine does not read escalation rule definitions.",
                    CreatedBy = "system:synthetic-demo-fixture", CreatedAt = now, UpdatedAt = now, Provenance = "SyntheticUnverified",
                });
            }
            await db.SaveChangesAsync(ct);
        }
        // Caller commits.
    }
}
