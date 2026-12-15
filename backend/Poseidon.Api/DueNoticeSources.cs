using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// NP-03. One record that falls due, as its own module holds it now. It carries no title, number or person: a reminder never needs them.
// DueDate null: the module has no usable date, so the record needs review.
internal sealed record DueRecord(string Source, Guid Id, string? Detail, Guid? VesselId, DateOnly? DueDate, string Route);

// The only place that knows where due dates come from and who may read such a record. It reads through the tenant filter and changes nothing.
internal static class DueNoticeSources
{
    // A temporary change is in place (or may be put in place) in these states; once it was taken back its expiry concerns nobody.
    private static readonly string[] OpenChanges = [MocPolicy.Approved, MocPolicy.Implementing, MocPolicy.Verifying, MocPolicy.Verified, MocPolicy.Closed, MocPolicy.RollbackPending, MocPolicy.RollbackAuthorized];

    // vessel: only the records of one vessel (the check before a message is sent). A retired vessel has no open due date.
    internal static async Task<DueRecord[]> Load(PoseidonDbContext db, string source, DateOnly today, Guid? vessel, CancellationToken ct)
    {
        var vessels = db.Vessels.AsNoTracking().Where(v => v.Status == VesselRegistryPolicy.Active && (vessel == null || v.Id == vessel)).Select(v => v.Id);
        switch (source)
        {
            case DueNoticePolicy.VesselCertificate:
                // The current revision of every certificate that no renewal replaced.
                var certificates = await db.VesselCertificates.AsNoTracking().Where(c => vessels.Contains(c.VesselId) && !db.CertificateSupersessions.Any(s => s.VesselId == c.VesselId && s.CertificateId == c.Id))
                    .Join(db.VesselCertificateRevisions.AsNoTracking(), c => new { c.VesselId, CertificateId = c.Id, c.Revision }, r => new { r.VesselId, r.CertificateId, r.Revision }, (c, r) => new { c.VesselId, c.Id, r.ExpiryDate })
                    .OrderBy(x => x.Id).ToArrayAsync(ct);
                return [.. certificates.Select(x => new DueRecord(source, x.Id, null, x.VesselId, x.ExpiryDate, $"/app/certificate-command-center/{x.VesselId:D}?id={x.Id:D}"))];
            case DueNoticePolicy.CrewCertificate:
                var credentials = await db.Credentials.AsNoTracking().Where(c => vessels.Contains(c.VesselId) &&
                        db.CrewAssignments.Any(a => a.Id == c.AssignmentId && a.VesselId == c.VesselId && a.PersonId == c.PersonId && (a.To == null || a.To >= today)))
                    .Select(c => new { c.Id, c.VesselId, c.AssignmentId, c.PersonId, c.CertificateTypeReference, c.ExpiryDate, c.EndorsementRequired, c.EndorsementExpiry }).OrderBy(c => c.Id).ToArrayAsync(ct);
                // A later certificate of the same type of the same person is the renewal of the earlier one.
                var latest = credentials.Where(c => c.CertificateTypeReference != null && c.ExpiryDate != null).GroupBy(c => (c.VesselId, c.PersonId, c.CertificateTypeReference)).ToDictionary(g => g.Key, g => g.Max(c => c.ExpiryDate));
                return [.. credentials.Where(c => c.CertificateTypeReference == null || c.ExpiryDate == null || c.ExpiryDate == latest[(c.VesselId, c.PersonId, c.CertificateTypeReference)])
                    .Select(c =>
                    {
                        var (due, detail) = DueNoticePolicy.CrewDue(c.ExpiryDate, c.EndorsementRequired, c.EndorsementExpiry);
                        return new DueRecord(source, c.Id, detail, c.VesselId, due, $"/app/crew-roster/{c.VesselId:D}/crew-profile/{c.AssignmentId:D}");
                    })];
            case DueNoticePolicy.Drill:
                var rule = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.Drills, ct);
                var intervals = rule == null ? [] : CompanyRuleEndpoints.Content(rule).Items.Where(i => i.Area != null && i.IntervalDays != null).ToDictionary(i => i.Area!, i => i.IntervalDays!.Value);
                var ships = await vessels.Order().ToArrayAsync(ct);
                // Only a reviewed, completed drill has DrilledOn (SafetyRecordPolicy.Counts).
                var last = (await db.SafetyRecords.AsNoTracking().Where(r => vessels.Contains(r.VesselId) && r.Kind == SafetyRecordPolicy.Drill && r.Scenario != null && r.DrilledOn != null)
                    .GroupBy(r => new { r.VesselId, r.Scenario }).Select(g => new { g.Key.VesselId, g.Key.Scenario, On = g.Max(r => r.DrilledOn) }).ToArrayAsync(ct)).ToDictionary(x => (x.VesselId, x.Scenario!), x => x.On);
                return [.. ships.SelectMany(v =>
                {
                    var route = $"/app/emergency-readiness/{v:D}";
                    // Never drilled: no due date can be calculated, so it needs review. Scenarios without an interval: one item per ship says that the company has not set them.
                    var due = intervals.Where(i => SafetyRecordPolicy.Scenarios.Contains(i.Key)).Select(i => new DueRecord(source, v, i.Key, v, SafetyRecordPolicy.Due(last.GetValueOrDefault((v, i.Key)), i.Value, today).Date, route));
                    return SafetyRecordPolicy.Scenarios.All(intervals.ContainsKey) ? due : due.Append(new(source, v, DueNoticePolicy.IntervalNotSet, v, null, route));
                })];
            case DueNoticePolicy.TrainingItem:
                var open = HrTrainingPlanPolicy.OpenStates;
                var items = await db.HrTrainingPlanItems.AsNoTracking().Where(i => open.Contains(i.State) && (i.VesselId == null && vessel == null || i.VesselId != null && vessels.Contains(i.VesselId.Value)))
                    .Select(i => new { i.Id, i.VesselId, i.DueDate }).OrderBy(i => i.Id).ToArrayAsync(ct);
                return [.. items.Select(i => new DueRecord(source, i.Id, null, i.VesselId, i.DueDate, "/app/training-plan"))];
            case DueNoticePolicy.TemporaryMoc:
                var changes = await db.MocRecords.AsNoTracking().Where(m => vessels.Contains(m.VesselId) && OpenChanges.Contains(m.State)).Select(m => new { m.Id, m.VesselId, m.ContentJson }).OrderBy(m => m.Id).ToArrayAsync(ct);
                return [.. changes.Select(m => (m, c: MocEndpoints.Content(m.ContentJson))).Where(x => x.c.Temporary == true)
                    .Select(x => new DueRecord(source, x.m.Id, null, x.m.VesselId, x.c.ExpiryAt is { } at ? DateOnly.FromDateTime(at.UtcDateTime) : null, $"/app/management-of-change/{x.m.VesselId:D}?id={x.m.Id:D}"))];
            default: throw new ArgumentOutOfRangeException(nameof(source));
        }
    }

    // The reading right of the module the record belongs to; the vessel is checked separately.
    internal static bool MayRead(TrustedActor a, string source, Guid? vessel) => a.CanRead && source switch
    {
        DueNoticePolicy.VesselCertificate => CertificateReader.Read(a),
        DueNoticePolicy.CrewCertificate => vessel is { } v && CredentialEndpoints.Permitted(a, v, false),
        DueNoticePolicy.Drill => SafetyRecordEndpoints.Reads(a, SafetyRecordPolicy.Drill),
        DueNoticePolicy.TrainingItem => HrEndpoints.ShowsTrainingPlan(a),
        DueNoticePolicy.TemporaryMoc => MocEndpoints.CanRead(a),
        _ => false
    };
    // Exactly what the module itself would show this person now.
    internal static async Task<bool> MayRead(PoseidonDbContext db, TrustedActor a, DueRecord r, CancellationToken ct)
    {
        if (!MayRead(a, r.Source, r.VesselId)) return false;
        if (r.VesselId is not { } vessel) return true;
        // A certificate with a file is shown only to people who may read the file.
        if (r.Source == DueNoticePolicy.VesselCertificate) return await CertificateReader.Visible(db, a, vessel).AnyAsync(x => x.CertificateId == r.Id, ct);
        return await a.Scope(db.Vessels.AsNoTracking()).AnyAsync(v => v.Id == vessel, ct);
    }
}

internal sealed record NoticePerson(TrustedActor Actor, string[] Roles)
{
    // Roles are role bundle codes; PERMISSION_HOLDER is everybody who may read the record.
    internal bool Holds(string role) => role == DueNoticePolicy.PermissionHolder ||
        MembershipRoleBundles.All.SingleOrDefault(b => b.Code == role) is { } bundle && Roles.Contains(bundle.RoleId.ToString("D"), StringComparer.OrdinalIgnoreCase);
}

// The people of the company as they are now. FederationSettings.People is the one list of people; what the database holds against a person of the
// operator configuration (suspension, withdrawn vessels, another role context) is applied here the way ActorResolver applies it to a session.
internal static class NoticePeople
{
    internal static async Task<NoticePerson[]> Load(FederationSettings settings, PoseidonDbContext db, CancellationToken ct)
    {
        var people = settings.People(db.TenantId).Where(m => m.ActorKind == "Human" && m.ActorId != Guid.Empty && ActorResolver.TrustedRoleContext(m.RoleReferences) != null)
            .GroupBy(m => m.ActorId).Where(g => g.Count() == 1).Select(g => g.Single()).ToArray();
        var ids = people.Select(m => m.ActorId).ToArray();
        var memberships = (await db.AccountMemberships.AsNoTracking().Where(m => ids.Contains(m.AccountId)).ToArrayAsync(ct)).ToLookup(m => m.AccountId);
        var held = memberships.SelectMany(m => m).Select(m => m.Id).ToArray();
        var vessels = (await db.Set<AccountMembershipVesselGrant>().AsNoTracking().Where(g => held.Contains(g.MembershipId)).ToArrayAsync(ct)).ToLookup(g => g.MembershipId, g => g.VesselId);
        var result = new List<NoticePerson>(people.Length);
        foreach (var m in people)
        {
            var rows = memberships[m.ActorId].ToArray(); var role = ActorResolver.TrustedRoleContext(m.RoleReferences); var grants = m.VesselGrants ?? [];
            if (rows.Length > 1 || rows.Any(r => r.Status != "Active")) continue;
            // A person managed on the screen already comes from the current grant.
            if (rows.SingleOrDefault() is { } row && row.Source != ProvisionedGrants.Source)
            {
                if (row.RoleContext != role) continue;
                grants = [.. grants.Where(g => vessels[row.Id].Contains(g.VesselId))];
            }
            result.Add(new(new(m.ActorId, m.TenantId, ActorResolver.ConfiguredPermissions(m), m.TenantWideRead, m.TenantWideManage, grants) { RoleContext = role, ActiveCompanyId = m.ActiveCompanyId }, m.RoleReferences!));
        }
        return [.. result.OrderBy(p => p.Actor.Id)];
    }
}
