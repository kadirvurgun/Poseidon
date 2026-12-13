using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// SCREENS-COMPLIANCE-2: certificate, renewal, survey preparation and audit pack lists. The owning readers keep their file,
// vessel and appointment rules. A declared date, a word in a name or a prepared checklist is never a validity statement.
internal sealed partial class CommandDashboardReader
{
    private const int MaxSurveyRows = 100;

    // Current, not superseded certificates with their declared fields and the recorded human assertion, earliest expiry first.
    // The approved list against the certificates of each vessel it names. A record matches an entry when its declared type or document name is the
    // code or the name of the entry. Only a certificate that is available, not expired and verified by a person counts.
    private async Task<CommandSectionDto> RequiredCertificates(CommandSectionDefinition d)
    {
        var rule = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.Certificates, ct);
        if (rule == null) return Empty(d, CommandDashboards.NotConfigured, RequirementCoverage.ListNotApproved);
        var source = await metrics.CertificateRows(all); var items = CompanyRuleEndpoints.Content(rule).Items;
        static bool Matches(RuleItem i, VesselCertificateContent c) => new[] { c.Metadata.Declaration.CertificateTypeReference, c.DocumentName }.Any(n => RequirementCoverage.Same(n, i.Key) || RequirementCoverage.Same(n, i.Text));
        var found = source.Values.OfType<VesselCertificateRows>().SelectMany(r => r.Rows).Where(r => { var c = CertificateReader.Content(r.Revision); return items.Any(i => Matches(i, c)); }).ToArray();
        var records = (await CertificateAssertions.Decorate(http, db, actor, found.Select(r => CertificateReader.Dto(r.Revision, actor, today)).ToArray(), ct)).Zip(found).ToArray();
        // No certificate at all was recorded for a vessel: nothing is withheld there.
        bool Hidden(Guid vessel) => source.TryGetValue(vessel, out var rows) && rows is not { Hidden: false };
        var entries = vessels.SelectMany(v => items.Where(i => RequirementCoverage.Applies(i.Area, v.Kind == VesselKind.Tug)).Select(i => {
            var own = records.Where(r => r.Second.Revision.VesselId == v.Id && Matches(i, r.First.Content)).ToArray();
            var state = RequirementCoverage.State(own.Select(r => RequirementCoverage.Certificate(r.Second.Calendar, r.First.Content.Availability, StandardReportEndpoints.Verification(r.First.Verification))), Hidden(v.Id));
            var shown = own.FirstOrDefault().Second;
            return state == null ? null : new CommandRow(d.Key, "RequiredCertificate", v.Id, v.Id, i.Key, i.Text, state, null, shown?.Revision.ExpiryDate, shown?.Revision.SavedAt, [],
                $"/app/certificate-command-center/{v.Id}" + (shown == null ? "" : $"?id={shown.Revision.CertificateId}"));
        })).ToArray();
        return Covered(d, rule, all.Count(v => !Hidden(v)), entries, all.Any(Hidden));
    }

    private async Task<CommandSectionDto> CertificateList(CommandSectionDefinition d, Func<VesselCertificateContent, bool> matches)
    {
        var source = await metrics.CertificateRows(all);
        if (source.Count == 0) return Empty(d, CommandDashboards.NotCollected, "SOURCE_NOT_COLLECTED", all.Length);
        var readable = source.Values.OfType<VesselCertificateRows>().ToArray();
        if (readable.Length == 0) return Empty(d, CommandDashboards.Unavailable, "SOURCE_UNREADABLE", all.Length);
        if (readable.All(r => r.Hidden && r.Rows.Length == 0)) return Empty(d, CommandDashboards.Unavailable, "SOURCE_WITHHELD", all.Length);
        var found = readable.SelectMany(r => r.Rows).Where(r => matches(CertificateReader.Content(r.Revision)))
            .OrderBy(r => r.Revision.ExpiryDate ?? DateOnly.MaxValue).ThenBy(r => r.Revision.CertificateId).ToArray();
        // Only the displayed rows need the assertion projection.
        var records = await CertificateAssertions.Decorate(http, db, actor, found.Take(CommandDashboards.MaxRows).Select(r => CertificateReader.Dto(r.Revision, actor, today)).ToArray(), ct);
        var rows = records.Select(r => {
            var (content, declaration) = (r.Content, r.Content.Metadata.Declaration);
            string? Value(string key) => key switch
            {
                "verification" => StandardReportEndpoints.Verification(r.Verification),
                "certificate_number" => declaration.CertificateNumber,
                "issuer" => declaration.Issuer,
                "issue_date" => Day(declaration.IssueDate),
                "regulatory_basis" => content.RegulatoryBasis,
                "declared_flag" => content.DeclaredFlag,
                "availability" => content.Availability,
                "survey_window_start" => Day(content.SurveyWindowStart),
                "survey_window_end" => content.SurveyWindowEnd,
                _ => null
            };
            var (facts, shortened) = Facts(true, Value, ["verification", "certificate_number", "issuer", "issue_date", "regulatory_basis", "declared_flag", "availability", "survey_window_start", "survey_window_end"]);
            string[] dates = declaration.ExpiryDate == null ? [CommandDashboards.DateNotRecorded] : CommandDashboards.DueReasons(declaration.ExpiryDate, today);
            string[] file = content.Document == null ? [CommandDashboards.CertificateFileNotLinked] : [];
            return new CommandRow(d.Key, "Certificate", r.Id, r.VesselId, null, content.DocumentName ?? declaration.CertificateTypeReference, r.Calendar.State, null, declaration.ExpiryDate, r.SavedAt,
                [.. dates, .. file, .. shortened], r.Href) { Facts = facts };
        }).ToArray();
        return new(d.Key, d.Group, d.Kind, CommandDashboards.Available, null, readable.Length, all.Length, found.Length, readable.Length < source.Count || readable.Any(r => r.Hidden), rows);
    }
    private static string? Day(DateOnly? value) => value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    // Certificate names for rows that point to a certificate; a name the caller may not read is left out.
    private async Task<Dictionary<Guid, string?>> CertificateNames()
    {
        var source = await metrics.CertificateRows(all);
        return source.Values.OfType<VesselCertificateRows>().SelectMany(r => r.Rows).ToDictionary(r => r.Revision.CertificateId, r => {
            var content = CertificateReader.Content(r.Revision);
            return content.DocumentName ?? content.Metadata.Declaration.CertificateTypeReference;
        });
    }

    // Renewals whose recorded workflow state is neither completed, cancelled nor rejected. Read per vessel with the owner's rule.
    private async Task<CommandSectionDto> Renewals(CommandSectionDefinition d)
    {
        var recorded = await db.CertificateRenewals.AsNoTracking().Where(r => all.Contains(r.VesselId)).GroupBy(r => r.VesselId).Select(g => new { g.Key, Count = g.Count() }).ToArrayAsync(ct);
        if (recorded.Length == 0) return Empty(d, CommandDashboards.NotCollected, "SOURCE_NOT_COLLECTED", all.Length);
        var names = await CertificateNames();
        var rows = new List<CommandRow>();
        var visible = 0;
        foreach (var vessel in recorded.Select(r => r.Key))
            foreach (var r in await CertificateRenewalEndpoints.Visible(db, actor, vessel).ToArrayAsync(ct))
            {
                visible++;
                if (r.State is CertificateRenewalWorkflow.Completed or CertificateRenewalWorkflow.Cancelled or CertificateRenewalWorkflow.Rejected) continue;
                CertificateRenewalContent? content = null;
                try { content = CertificateRenewalEndpoints.Content(r); }
                catch (Exception e) when (e is JsonException or InvalidDataException) { }
                rows.Add(new(d.Key, "CertificateRenewal", r.RenewalId, r.VesselId, null, names.GetValueOrDefault(r.CertificateId), r.State, null, content?.DueDate, r.SavedAt,
                    content == null ? [CommandDashboards.FieldsUnreadable] : content.DueDate == null ? [CommandDashboards.DateNotRecorded] : CommandDashboards.DueReasons(content.DueDate, today),
                    $"/app/renewal-workflow/{r.VesselId}?id={r.RenewalId}"));
            }
        if (visible == 0) return Empty(d, CommandDashboards.Unavailable, "SOURCE_WITHHELD", all.Length);
        return InMemory(d, recorded.Length, all.Length, [.. rows.OrderBy(r => r.DueDate ?? DateOnly.MaxValue).ThenBy(r => r.At).ThenBy(r => r.SourceId)], visible < recorded.Sum(r => r.Count));
    }

    // The advisory preparation state of the owning projection; its best state still waits for a human confirmation.
    private async Task<CommandSectionDto> Checklists(CommandSectionDefinition d)
    {
        var recorded = await db.PreSurveyChecklists.AsNoTracking().Where(r => all.Contains(r.VesselId)).GroupBy(r => r.VesselId).Select(g => new { g.Key, Count = g.Count() }).ToArrayAsync(ct);
        if (recorded.Length == 0) return Empty(d, CommandDashboards.NotCollected, "SOURCE_NOT_COLLECTED", all.Length);
        var names = await CertificateNames();
        var rows = new List<CommandRow>();
        try
        {
            foreach (var vessel in recorded.Select(r => r.Key))
            {
                var source = await PreSurveyChecklistEndpoints.Visible(db, actor, vessel).OrderByDescending(r => r.SavedAt).ThenBy(r => r.ChecklistId).Take(MaxSurveyRows).ToArrayAsync(ct);
                rows.AddRange((await PreSurveyChecklistEndpoints.Project(db, actor, vessel, source, _ => true, today, http)).Select(x => new CommandRow(d.Key, "PreSurveyChecklist", x.Id, x.VesselId,
                    x.SurveyType, names.GetValueOrDefault(x.CertificateId), x.Readiness.State, null, null, x.SavedAt, x.Plan.PlannedStart == null ? [CommandDashboards.DateNotRecorded] : [],
                    $"/app/pre-survey-checklist/{x.VesselId}?id={x.Id}") { Facts = x.Plan.PlannedStart is { } start ? [new("planned_start", Day(start)!)] : [] }));
            }
        }
        catch (Exception e) when (e is JsonException or InvalidDataException) { return Empty(d, CommandDashboards.Unavailable, "SOURCE_UNREADABLE", all.Length); }
        if (rows.Count == 0) return Empty(d, CommandDashboards.Unavailable, "SOURCE_WITHHELD", all.Length);
        return InMemory(d, recorded.Length, all.Length, [.. rows.OrderByDescending(r => r.At).ThenBy(r => r.SourceId)], rows.Count < recorded.Sum(r => r.Count));
    }

    // The list rule of GET /audit-ready/packs: without a current human trace appointment for the vessel there is no pack metadata.
    private async Task<CommandSectionDto> AuditPacks(CommandSectionDefinition d)
    {
        if (selected is not { } vessel) return Empty(d, CommandDashboards.NeedsVessel, "VESSEL_REQUIRED");
        if (AuditReadyEndpoints.Readers(http.RequestServices.GetRequiredService<FederationSettings>().Appointees(), actor, vessel, now).Length == 0)
            return Empty(d, CommandDashboards.Unavailable, "SOURCE_WITHHELD", all.Length);
        var packs = db.AuditPackManifests.AsNoTracking().Where(x => x.VesselId == vessel);
        return await Rows(d, all, packs.Select(x => x.VesselId), packs.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
                .Select(x => new { x.Id, x.VesselId, x.AsOf, x.ItemCount, x.UnavailableChains, x.Truncated, x.CreatedAt }),
            x => new(d.Key, "AuditPack", x.Id, x.VesselId, Short(x.Id), null, CommandDashboards.Compiled, null, null, x.CreatedAt,
                x.Truncated || x.UnavailableChains > 0 ? [CommandDashboards.PackIncomplete] : [], $"/app/audit-ready/{x.VesselId}")
            {
                Facts = [new("as_of", x.AsOf.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)), new("item_count", x.ItemCount.ToString(CultureInfo.InvariantCulture))]
            });
    }
}
