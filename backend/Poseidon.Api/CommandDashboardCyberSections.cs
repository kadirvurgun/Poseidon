using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// SCREENS-CYBER sections (63.06 section 18). Codes, names and states only: no threat text, system name of a case or evidence title
// reaches a shared list.
internal sealed partial class CommandDashboardReader
{
    // A confidential report changes neither a row nor a count here, and not even the difference between "none" and "not collected".
    private IQueryable<SafetyEvent> SharedCyberEvents => SafetyWorkEndpoints.SharedEvents(db).Where(e => all.Contains(e.VesselId) && e.State != SafetyEventPolicy.Closed && e.Category == "CYBER");

    private Task<CommandSectionDto> CyberEvents(CommandSectionDefinition d) => Rows(d, all, SafetyWorkEndpoints.SharedEvents(db).Where(e => all.Contains(e.VesselId)).Select(e => e.VesselId),
        SharedCyberEvents.OrderBy(e => e.SubmittedAt).ThenBy(e => e.Id).Select(e => new { e.Id, e.VesselId, e.EventNo, e.Category, e.State, e.Severity, e.SubmittedAt }),
        e => new(d.Key, "SafetyEvent", e.Id, e.VesselId, e.EventNo, e.Category, e.State, e.Severity, null, e.SubmittedAt, [], SafetyHref(e.VesselId, e.Id)));

    private Task<CommandSectionDto> CyberActions(CommandSectionDefinition d) => Rows(d, all, SafetyWorkEndpoints.SharedEvents(db).Where(e => all.Contains(e.VesselId)).Select(e => e.VesselId),
        db.SafetyActions.AsNoTracking().Where(a => a.State == "OPEN").Join(SharedCyberEvents, a => new { a.VesselId, Id = a.EventId }, e => new { e.VesselId, e.Id },
            (a, e) => new { a.Id, a.VesselId, a.EventId, e.EventNo, a.Title, a.State, a.DueDate, a.CreatedAt }).OrderBy(x => x.DueDate).ThenBy(x => x.CreatedAt).ThenBy(x => x.Id),
        x => new(d.Key, "SafetyAction", x.Id, x.VesselId, x.EventNo, x.Title, x.State, null, x.DueDate, x.CreatedAt, CommandDashboards.DueReasons(x.DueDate, today), SafetyHref(x.VesselId, x.EventId)));

    private Task<CommandSectionDto> CyberAssets(CommandSectionDefinition d, bool company)
    {
        var rows = db.CyberAssets.AsNoTracking().Where(a => company ? a.CompanyId != null : a.VesselId != null && all.Contains(a.VesselId.Value));
        return Rows(d, company ? [] : all, rows.Select(a => a.VesselId ?? a.Id), rows.Where(a => a.State == CyberAssetPolicy.Declared).OrderBy(a => a.SavedAt).ThenBy(a => a.Id)
                .Select(a => new { a.Id, a.VesselId, a.Code, a.Name, a.State, a.ItOt, a.Criticality, a.SavedAt }),
            a => new(d.Key, "CyberAsset", a.Id, a.VesselId, a.Code, a.Name, a.State, null, null, a.SavedAt, CyberAssetPolicy.Classified(a.ItOt, a.Criticality) ? [] : ["ASSET_NOT_CLASSIFIED"],
                company ? "/app/cyber-readiness-dashboard" : $"/app/cyber-control?vessel={a.VesselId}"));
    }

    private Task<CommandSectionDto> CyberControls(CommandSectionDefinition d, bool review)
    {
        var rows = db.CyberControls.AsNoTracking().Where(c => all.Contains(c.VesselId));
        return Rows(d, all, rows.Select(c => c.VesselId), rows.Where(c => review ? c.State == CyberControlPolicy.InReview : c.State != CyberControlPolicy.Retired).OrderBy(c => c.SavedAt).ThenBy(c => c.Id)
                .Select(c => new { c.Id, c.VesselId, c.Code, c.Title, c.State, c.SavedAt }),
            c => new(d.Key, "CyberControl", c.Id, c.VesselId, c.Code, c.Title, c.State, null, null, c.SavedAt, [], $"/app/cyber-control?vessel={c.VesselId}"));
    }

    private Task<CommandSectionDto> CyberCases(CommandSectionDefinition d)
    {
        var rows = db.CyberIncidents.AsNoTracking().Where(c => all.Contains(c.VesselId));
        return Rows(d, all, rows.Select(c => c.VesselId), rows.Where(c => c.State != CyberIncidentPolicy.Closed).OrderBy(c => c.SavedAt).ThenBy(c => c.Id).Select(c => new { c.Id, c.VesselId, c.CaseNo, c.State, c.SavedAt }),
            c => new(d.Key, "CyberIncident", c.Id, c.VesselId, c.CaseNo, null, c.State, null, null, c.SavedAt, [], $"/app/cyber-incident?vessel={c.VesselId}"));
    }

    private Dictionary<Guid, CyberReadinessPolicy.Control[]>? cyberControls;
    // The controls of every visible vessel with the approved version and why its evidence does not count. An item this reader may not open is withheld.
    private async Task<Dictionary<Guid, CyberReadinessPolicy.Control[]>> ReviewedControls()
    {
        if (cyberControls != null) return cyberControls;
        var mayEvidence = DataTrustSignalSource.CanRead(actor);
        var controls = await db.CyberControls.AsNoTracking().Where(c => all.Contains(c.VesselId) && c.State != CyberControlPolicy.Retired)
            .Select(c => new { c.Id, c.VesselId, c.Code, c.State, c.ReviewedRevision }).ToArrayAsync(ct);
        var reviewed = await CyberAccess.Current(db, CyberControlPolicy.Kind, controls.Where(c => c.ReviewedRevision != null).ToDictionary(c => c.Id, c => c.ReviewedRevision!.Value), ct);
        var pins = reviewed.ToDictionary(r => r.Key, r => CyberAccess.Pins(r.Value)); var evidence = !mayEvidence ? [] : pins.Values.SelectMany(p => p).Select(p => p.Id).Distinct().ToArray();
        var visible = new Dictionary<CyberEvidencePin, string>();
        foreach (var vessel in evidence.Length == 0 ? [] : controls.Where(c => pins.GetValueOrDefault(c.Id, []).Length > 0).Select(c => c.VesselId).Distinct().ToArray())
            foreach (var r in await HumanReviewEndpoints.Visible(db, vessel, actor).Where(r => r.Kind == "Evidence" && evidence.Contains(r.Id)).Select(r => new { r.Id, r.Revision, r.ContentJson }).ToArrayAsync(ct)) visible[new(r.Id, r.Revision)] = r.ContentJson;
        var verified = evidence.Length == 0 ? [] : (await db.HumanReviewEvents.AsNoTracking().Where(e => e.Kind == "Verification" && e.State == "VERIFIED" && e.ValidUntil > now && evidence.Contains(e.EvidenceId) &&
                db.HumanReviewHeads.Any(x => x.VesselId == e.VesselId && x.Id == e.Id && x.Revision == e.Revision) &&
                db.ControlEvidenceHeads.Any(x => x.VesselId == e.VesselId && x.Kind == "Evidence" && x.Id == e.EvidenceId && x.Revision == e.EvidenceRevision))
            .Select(e => new { e.EvidenceId, e.EvidenceRevision }).ToArrayAsync(ct)).Select(e => new CyberEvidencePin(e.EvidenceId, e.EvidenceRevision)).ToHashSet();
        string? open(CyberEvidencePin pin) {
            if (!visible.TryGetValue(pin, out var json)) return CyberReadinessPolicy.EvidenceWithheld;
            if (!verified.Contains(pin)) return CyberReadinessPolicy.EvidenceNotVerified;
            try {
                var content = JsonSerializer.Deserialize<ControlEvidenceContent>(json, JsonSerializerOptions.Web)!;
                return DataQualityPolicy.Freshness(content.ObservedAt, content.FreshUntil, now) == SourceFreshness.Current ? null : CyberReadinessPolicy.EvidenceNotCurrent;
            } catch (JsonException) { return CyberReadinessPolicy.EvidenceNotCurrent; }
        }
        return cyberControls = controls.GroupBy(c => c.VesselId).ToDictionary(g => g.Key, g => g.Select(c => new CyberReadinessPolicy.Control(c.Code,
            reviewed.TryGetValue(c.Id, out var r) ? CyberAccess.Content<CyberControlContent>(r) with { EvidenceIds = [.. pins[c.Id].Select(p => p.Id)] } : null,
            c.State != CyberControlPolicy.Approved, !mayEvidence ? CyberReadinessPolicy.EvidenceWithheld : pins.GetValueOrDefault(c.Id, []).Select(open).OfType<string>().Order(StringComparer.Ordinal).LastOrDefault())).ToArray());
    }

    // CYP-008: one row for every visible vessel, also without any record. A source this reader may not open is named as withheld and
    // can only leave the result unknown. A positive result needs the approved company list, and it is computed again at every read.
    private async Task<CommandSectionDto> CyberReadiness(CommandSectionDefinition d)
    {
        var mayAssets = CyberAccess.ReadsAssets(actor); var mayControls = CyberAccess.ReadsControls(actor); var mayIncidents = CyberAccess.ReadsIncidents(actor);
        var assets = !mayAssets ? [] : await db.CyberAssets.AsNoTracking().Where(a => a.VesselId != null && all.Contains(a.VesselId.Value) && a.State == CyberAssetPolicy.Declared)
            .Select(a => new { VesselId = a.VesselId!.Value, a.Id, a.ItOt, a.Criticality }).ToArrayAsync(ct);
        var incidents = !mayIncidents ? [] : await db.CyberIncidents.AsNoTracking().Where(i => all.Contains(i.VesselId)).Select(i => new { i.VesselId, i.State, i.SafetyImpact }).ToArrayAsync(ct);
        var controls = !mayControls ? null : await ReviewedControls();
        // Restore tests belong to the controls and carry the same right. The newest test of each system decides; a returned one counts until it was recorded again.
        var tests = !mayControls ? [] : await db.CyberRestoreTests.AsNoTracking().Where(t => all.Contains(t.VesselId) && (t.State == CyberRestorePolicy.Returned ? !db.CyberRestoreTests.Any(n => n.AssetId == t.AssetId && n.RecordedAt > t.RecordedAt) :
            !db.CyberRestoreTests.Any(n => n.AssetId == t.AssetId && n.State != CyberRestorePolicy.Returned && n.CompletedAt > t.CompletedAt))).ToArrayAsync(ct);
        var rule = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.CyberControls, ct); var list = CyberReadinessPolicy.From(rule == null ? null : CompanyRuleEndpoints.Content(rule), rule?.ApprovedAt);
        // Systems that no longer need a restore test and were changed after the list was approved.
        var lowered = !mayAssets || list == null ? [] : await db.CyberAssets.AsNoTracking().Where(a => a.VesselId != null && all.Contains(a.VesselId.Value) && a.SavedAt > list.ApprovedAt && a.Revision > 1 &&
            (a.State != CyberAssetPolicy.Declared || !list.Criticalities.Contains(a.Criticality))).Select(a => a.Id).ToArrayAsync(ct);
        var versions = lowered.Length == 0 ? null : (await db.CyberRevisions.AsNoTracking().Where(r => r.Kind == CyberAssetPolicy.Kind && lowered.Contains(r.RecordId)).ToArrayAsync(ct))
            .ToLookup(r => r.VesselId, r => new CyberReadinessPolicy.AssetVersion(r.RecordId, r.Revision, r.State, CyberAccess.Content<CyberAssetContent>(r).Criticality, r.SavedAt));
        var rows = vessels.Select(v => {
            var result = CyberReadinessPolicy.Assess(
                mayAssets ? assets.Where(a => a.VesselId == v.Id).Select(a => new CyberReadinessPolicy.Asset(a.Id, a.ItOt, a.Criticality)).ToArray() : null, controls == null ? null : controls.GetValueOrDefault(v.Id, []),
                mayIncidents ? incidents.Where(i => i.VesselId == v.Id).Select(i => new CyberReadinessPolicy.Incident(i.State, i.SafetyImpact)).ToArray() : null,
                mayControls ? tests.Where(t => t.VesselId == v.Id).Select(t => new CyberReadinessPolicy.Test(t.AssetId, t.State, CyberRestoreEndpoints.Content(t), t.RecordedAt, t.Id)).ToArray() : null, list, now, versions != null && CyberReadinessPolicy.Dropped(versions[v.Id], list));
            return new CommandRow(d.Key, "CyberReadiness", v.Id, v.Id, null, null, result.Result, null, null, null, result.Reasons, $"/app/cyber-readiness?vessel={v.Id}");
        }).OrderBy(r => r.State switch { CyberReadinessPolicy.Fail => 0, CyberReadinessPolicy.Unknown => 1, _ => 2 }).ThenBy(r => r.SourceId).ToArray();
        return InMemory(d, all.Length, all.Length, rows, !(mayAssets && mayControls && mayIncidents && DataTrustSignalSource.CanRead(actor)));
    }

    // CYP-006: the points of the approved list that no control record of the vessel covers today.
    private async Task<CommandSectionDto> CyberRequirements(CommandSectionDefinition d)
    {
        var rule = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.CyberControls, ct);
        if (rule == null || CyberReadinessPolicy.From(CompanyRuleEndpoints.Content(rule), rule.ApprovedAt) is not { } list) return Empty(d, CommandDashboards.NotConfigured, RequirementCoverage.ListNotApproved);
        var controls = await ReviewedControls(); var names = CompanyRuleEndpoints.Content(rule).Items.ToDictionary(i => i.Key, i => i.Text);
        return Covered(d, rule, all.Length, [.. vessels.SelectMany(v => list.Controls.Select(r => CyberReadinessPolicy.Open(r, controls.GetValueOrDefault(v.Id, []), list, now) is { } open
            ? new CommandRow(d.Key, "RequiredControl", v.Id, v.Id, r.Code, names[r.Code], open, null, null, null, [], $"/app/cyber-control?vessel={v.Id}") : null))], !DataTrustSignalSource.CanRead(actor));
    }
}
