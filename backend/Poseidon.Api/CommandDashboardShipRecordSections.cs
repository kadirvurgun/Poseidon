using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// SHIP-RECORD-BOOKS: the record books, security, load line, navigation, operation plan, welfare and DMLC records of a ship.
// A row carries the record kind, its code and its state only. No content text, no person and no link name is shown here;
// the record is opened on its own screen under its own read rule. Security records follow the ISPS wall of
// ShipRecordEndpoints.Reads: without it the section is omitted, so neither a row nor a count can be seen.
internal sealed partial class CommandDashboardReader
{
    internal static string[]? ShipRecordKinds(string section) => section switch
    {
        "operation_plan" => [ShipRecordPolicy.Operation],
        "navigation_observation" => [ShipRecordPolicy.Navigation],
        "environmental_record_book" => [ShipRecordPolicy.OilOne, ShipRecordPolicy.OilTwo, ShipRecordPolicy.Nls, ShipRecordPolicy.Garbage, ShipRecordPolicy.Other],
        "ballast_records" => [ShipRecordPolicy.Ballast, ShipRecordPolicy.BallastPlan],
        "loadline_measurement" => [ShipRecordPolicy.LoadLine],
        "security_records" => [ShipRecordPolicy.Security],
        "dmlc_records" => [ShipRecordPolicy.Dmlc],
        "employment_agreements" or "wage_repatriation" or "medical_access" or "welfare_inspections" => [ShipRecordPolicy.Welfare],
        _ => null
    };

    // Each kind of a section is read under its own rule; a section opens only when every kind in it may be read.
    internal static bool CanReadShipRecords(TrustedActor a, string section) => ShipRecordKinds(section) is { } kinds && kinds.All(k => ShipRecordEndpoints.Reads(a, k));

    // The welfare categories split the welfare records over the MLC lists. A record without a recorded category stays visible as an inspection.
    private static readonly string[] AgreementCategories = ["SEA"], WageCategories = ["WAGE_PROOF", "REPATRIATION_PROOF"], MedicalCategories = ["MEDICAL_ACCESS"];
    private static readonly string[] OtherWelfare = [.. AgreementCategories, .. WageCategories, .. MedicalCategories];

    private async Task<CommandSectionDto> ShipRecords(CommandSectionDefinition d)
    {
        var kinds = ShipRecordKinds(d.Key)!;
        var ships = d.Key is "operation_plan" or "navigation_observation" ? Ships : all;
        var source = db.ShipRecords.AsNoTracking().Where(r => ships.Contains(r.VesselId) && kinds.Contains(r.Kind));
        var shown = (d.Key switch
        {
            "employment_agreements" => source.Where(r => r.Category != null && AgreementCategories.Contains(r.Category)),
            "wage_repatriation" => source.Where(r => r.Category != null && WageCategories.Contains(r.Category)),
            "medical_access" => source.Where(r => r.Category != null && MedicalCategories.Contains(r.Category)),
            "welfare_inspections" => source.Where(r => r.Category == null || !OtherWelfare.Contains(r.Category)),
            _ => source
        }).Where(r => r.State != ShipRecordPolicy.Withdrawn);
        var withContent = d.Key == "loadline_measurement";
        var ordered = shown.OrderByDescending(r => r.OccurredAt ?? r.SavedAt).ThenBy(r => r.Id);
        // The method of a verified load line is checked against the company list before the rows are mapped. The verified rows among the
        // first rows shown are always among the first verified rows in the same order.
        var methods = new Dictionary<Guid, bool>();
        if (withContent)
        {
            var verified = await ordered.Where(r => r.State == ShipRecordPolicy.Verified && r.AcceptedRevision != null).Take(CommandDashboards.MaxRows)
                .Select(r => new { r.Id, r.Kind, r.State, r.AcceptedRevision, r.ContentJson }).ToArrayAsync(ct);
            try { methods = await ShipRecordEndpoints.MethodsCurrent(db, verified.Select(r => (r.Id, r.Kind, r.State, r.AcceptedRevision, r.ContentJson)), ct); }
            catch (Exception e) when (e is System.Text.Json.JsonException or InvalidDataException) { }
        }
        return await Rows(d, ships, source.Select(r => r.VesselId),
            ordered.Select(r => new { r.Id, r.VesselId, r.Kind, r.Category, r.State, r.AcceptedRevision, r.OccurredAt, r.SavedAt, Content = withContent ? r.ContentJson : null }),
            r => new(d.Key, "ShipRecord", r.Id, r.VesselId, null, r.Kind, r.State, null, null, r.OccurredAt ?? r.SavedAt, [], $"/app/{d.ListKey}?vessel={r.VesselId}")
            {
                Facts = ShipFacts(r.Kind, r.Category, r.State, r.AcceptedRevision, r.Content, methods.GetValueOrDefault(r.Id), r.OccurredAt)
            });
    }

    private static CommandRowFact[] ShipFacts(string kind, string? category, string state, long? accepted, string? content, bool methodCurrent, DateTimeOffset? occurred)
    {
        var facts = new List<CommandRowFact> { new("record_kind", kind) };
        if (category != null) facts.Add(new("record_code", category));
        facts.AddRange(Times(("occurred_at", occurred)));
        // The same result in force as the record screen: READY, NO_GO or UNKNOWN for a verified record, UNKNOWN while a correction is open or a
        // retraction is requested (current use on hold), none for a record never verified. A record that cannot be read is UNKNOWN, never READY.
        if (kind == ShipRecordPolicy.LoadLine && content != null)
        {
            ShipRecordContent? parsed = null;
            try { parsed = ShipRecordPolicy.Read(content); } catch (Exception e) when (e is System.Text.Json.JsonException or InvalidDataException) { }
            var result = parsed == null ? accepted != null && state is not (ShipRecordPolicy.Retracted or ShipRecordPolicy.Withdrawn) ? "UNKNOWN" : null
                : ShipRecordPolicy.CurrentLoadLineResult(kind, state, accepted, parsed, methodCurrent);
            if (result != null) facts.Add(new("loadline_result", result));
        }
        return facts.ToArray();
    }
}
