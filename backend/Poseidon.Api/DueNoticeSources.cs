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
    internal static async Task<DueRecord[]> Load(PoseidonDbContext db, string source, CompanyDay day, Guid? vessel, CancellationToken ct)
    {
        var today = day.Today;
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
                // The other vessels of the same person are read as well, because a renewal may be recorded on any of them.
                var active = db.Vessels.AsNoTracking().Where(v => v.Status == VesselRegistryPolicy.Active).Select(v => v.Id);
                var credentials = await db.Credentials.AsNoTracking().Where(c => active.Contains(c.VesselId) && (vessel == null || db.Credentials.Any(o => o.VesselId == vessel && o.PersonId == c.PersonId)) &&
                        db.CrewAssignments.Any(a => a.Id == c.AssignmentId && a.VesselId == c.VesselId && a.PersonId == c.PersonId && (a.To == null || a.To >= today)))
                    .Select(c => new { c.Id, c.VesselId, c.AssignmentId, c.PersonId, c.CertificateTypeReference, c.ExpiryDate, c.EndorsementRequired, c.EndorsementExpiry }).OrderBy(c => c.Id).ToArrayAsync(ct);
                // A later certificate of the same type of the same person is the renewal of the earlier one.
                var latest = credentials.Where(c => c.CertificateTypeReference != null && c.ExpiryDate != null).GroupBy(c => (c.PersonId, c.CertificateTypeReference)).ToDictionary(g => g.Key, g => g.Max(c => c.ExpiryDate));
                return [.. credentials.Where(c => (vessel == null || c.VesselId == vessel) && (c.CertificateTypeReference == null || c.ExpiryDate == null || c.ExpiryDate == latest[(c.PersonId, c.CertificateTypeReference)]))
                    .Select(c =>
                    {
                        var (due, detail) = DueNoticePolicy.CrewDue(c.ExpiryDate, c.EndorsementRequired, c.EndorsementExpiry);
                        return new DueRecord(source, c.Id, detail, c.VesselId, due, $"/app/crew-roster/{c.VesselId:D}/crew-profile/{c.AssignmentId:D}");
                    })];
            case DueNoticePolicy.Drill:
                var rule = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.Drills, ct);
                var ships = await vessels.Order().ToArrayAsync(ct);
                // An approved rule that cannot be read gives no interval: every ship needs review.
                if (rule != null && Read(() => CompanyRuleEndpoints.Content(rule)) == null) return [.. ships.Select(v => new DueRecord(source, v, DueNoticePolicy.Unreadable, v, null, $"/app/emergency-readiness/{v:D}"))];
                var intervals = rule == null ? [] : CompanyRuleEndpoints.Content(rule).Items.Where(i => i.Area != null && i.IntervalDays != null).ToDictionary(i => i.Area!, i => i.IntervalDays!.Value);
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
                // One text that cannot be read does not hide the others; whether it is temporary is unknown, so it needs review.
                return [.. changes.Select(m => (m, c: Read(() => MocEndpoints.Content(m.ContentJson)))).Where(x => x.c is null or { Temporary: true })
                    .Select(x => new DueRecord(source, x.m.Id, x.c == null ? DueNoticePolicy.Unreadable : null, x.m.VesselId, x.c?.ExpiryAt is { } at ? day.On(at) : null, $"/app/management-of-change/{x.m.VesselId:D}?id={x.m.Id:D}"))];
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
    // A stored text of the company, or null when it cannot be read.
    internal static T? Read<T>(Func<T> content) where T : class
    {
        try { return content(); } catch (Exception e) when (e is System.Text.Json.JsonException or InvalidDataException or NotSupportedException or FormatException) { return null; }
    }
}

// Exactly what the module itself would show a person now, for the records of one check, one list or one message. Every person costs one read of the
// vessels and one of the certificates, however many records there are.
internal sealed class DueNoticeReader(PoseidonDbContext db, IEnumerable<Guid> records)
{
    private readonly Guid[] ids = [.. records.Distinct()];
    private readonly Dictionary<Guid, HashSet<Guid>> vessels = [], certificates = [];

    internal Task<bool> MayRead(TrustedActor a, DueRecord r, CancellationToken ct) => MayRead(a, r.Source, r.Id, r.VesselId, ct);
    internal async Task<bool> MayRead(TrustedActor a, string source, Guid record, Guid? vessel, CancellationToken ct)
    {
        if (!DueNoticeSources.MayRead(a, source, vessel)) return false;
        if (vessel is not { } v) return true;
        if (!vessels.TryGetValue(a.Id, out var scope)) vessels[a.Id] = scope = [.. await a.Scope(db.Vessels.AsNoTracking()).Select(x => x.Id).ToArrayAsync(ct)];
        if (!scope.Contains(v)) return false;
        if (source != DueNoticePolicy.VesselCertificate) return true;
        // A certificate with a file is shown only to people who may read the file.
        if (!certificates.TryGetValue(a.Id, out var visible))
            certificates[a.Id] = visible = [.. await CertificateReader.VisibleIn(db, a, [.. scope]).Where(x => ids.Contains(x.CertificateId)).Select(x => x.CertificateId).Distinct().ToArrayAsync(ct)];
        return visible.Contains(record);
    }
}

// The calendar day of the company: the time zone of its approved company calendar (workflow settings). Without one, or when the companies of the
// tenant use different zones, days are counted in UTC; the rule screen says which of them it is.
internal sealed record CompanyDay(DateOnly Today, string Zone, string Basis)
{
    // The calendar day of a moment, for a date the module keeps as a moment: the same zone as today.
    internal DateOnly On(DateTimeOffset moment) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, TimeZoneInfo.FindSystemTimeZoneById(Zone)).DateTime);
    internal const string Calendar = "COMPANY_CALENDAR", NoCalendar = "UTC_NO_CALENDAR", SeveralZones = "UTC_SEVERAL_ZONES";
    internal static async Task<CompanyDay> Load(PoseidonDbContext db, DateTimeOffset now, CancellationToken ct)
    {
        var texts = await db.WorkflowSettings.AsNoTracking().Where(s => s.Kind == WorkflowSettingPolicy.Calendar && s.State != IntegrationPolicy.Retired && s.ApprovedRevision != null)
            .Join(db.WorkflowSettingRevisions.AsNoTracking(), s => new { SettingId = s.Id, Revision = s.ApprovedRevision!.Value }, r => new { r.SettingId, r.Revision }, (s, r) => r.ContentJson).ToArrayAsync(ct);
        var zones = texts.Select(t => DueNoticeSources.Read(() => System.Text.Json.JsonSerializer.Deserialize<WorkflowCalendarContent>(t, RiskCommands.Json)!)?.TimeZone).OfType<string>().Where(WorkflowSettingPolicy.Zone).Order(StringComparer.Ordinal)
            .Select(TimeZoneInfo.FindSystemTimeZoneById).ToArray();
        // Two names of one zone (Europe/Istanbul, Turkey) are one zone.
        return zones.Length > 0 && zones.All(zones[0].HasSameRules) ? new(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zones[0]).DateTime), zones[0].Id, Calendar)
            : new(DateOnly.FromDateTime(now.UtcDateTime), "UTC", zones.Length == 0 ? NoCalendar : SeveralZones);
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

// REST-BACKEND-20261224: targets of company escalation rules (NotificationEscalationRule) for due reminders. A target exists when the ROLE is a fixed
// system bundle or a published, not retired operator tenant role of this tenant, or the PERSON is an active membership of this tenant. A person is
// named by a rule when they hold that role (role reference) or are that membership. Whether they may read the record is asked separately (DueNoticeReader).
internal static class DueRuleTargets
{
    internal static async Task<HashSet<Guid>> LiveAsync(PoseidonDbContext db, IReadOnlyCollection<NotificationEscalationRule> rules, CancellationToken ct)
    {
        var roleIds = rules.Where(r => r.TargetRoleId != null).Select(r => r.TargetRoleId!.Value).Distinct().ToArray();
        var personIds = rules.Where(r => r.TargetMembershipId != null).Select(r => r.TargetMembershipId!.Value).Distinct().ToArray();
        var roles = MembershipRoleBundles.All.Select(b => b.RoleId).ToHashSet();
        if (roleIds.Length > 0)
            roles.UnionWith(await db.TenantRoles.AsNoTracking().Where(r => roleIds.Contains(r.Id) && r.PublishedRevision != null && r.RetiredAt == null && r.Provenance == "Operator").Select(r => r.Id).ToArrayAsync(ct));
        var people = personIds.Length == 0 ? [] : (await db.AccountMemberships.AsNoTracking().Where(m => personIds.Contains(m.Id) && m.Status == "Active").Select(m => m.Id).ToArrayAsync(ct)).ToHashSet();
        return [.. rules.Where(r => r.TargetKind == NotificationEscalationRulePolicy.RoleTarget ? r.TargetRoleId is { } role && roles.Contains(role)
            : r.TargetKind == NotificationEscalationRulePolicy.PersonTarget && r.TargetMembershipId is { } person && people.Contains(person)).Select(r => r.Id)];
    }

    internal static bool Names(Guid tenant, NotificationEscalationRule rule, NoticePerson person) =>
        rule.TargetKind == NotificationEscalationRulePolicy.RoleTarget
            ? rule.TargetRoleId is { } role && person.Roles.Contains(role.ToString("D"), StringComparer.OrdinalIgnoreCase)
            : rule.TargetKind == NotificationEscalationRulePolicy.PersonTarget && rule.TargetMembershipId is { } membership && AccountMembershipIds.For(tenant, person.Actor.Id) == membership;
}
