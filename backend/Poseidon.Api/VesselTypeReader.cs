using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// SCREENS-READONLY-A: the recorded ship type of each visible vessel. State: DECLARED, NOT_RECORDED, UNKNOWN, WITHHELD or
// UNREADABLE. The type is free text of the declared regulatory profile; no approved type catalog version exists.
internal sealed record VesselTypeRow(MetricVessel Vessel, string State, string? Value, DateTimeOffset? SavedAt, string[] Types)
{
    public bool Tug => Vessel.Kind == VesselKind.Tug;
    public bool Recorded => Tug || State == CommandDashboards.Declared;
}

internal static class VesselTypeReader
{
    internal static bool Owns(string section) => section is "vessel_types" or "vessel_types_other" or "vessel_types_missing";

    internal static async Task<VesselTypeRow[]> Load(PoseidonDbContext db, TrustedActor actor, MetricVessel[] vessels, CancellationToken ct)
    {
        var ids = vessels.Select(v => v.Id).ToArray();
        // The file rule of the profile: a draft bound to a construction record needs file access.
        var files = actor.Permissions.Contains("file.read");
        var drafts = await db.RegulatoryDrafts.AsNoTracking().Where(d => ids.Contains(d.VesselId))
            .Select(d => new { d.VesselId, d.SavedAt, Content = files || d.ConstructionFileId == null ? d.ContentJson : null }).ToDictionaryAsync(d => d.VesselId, ct);
        return vessels.Select(v => {
            var draft = drafts.GetValueOrDefault(v.Id);
            var (state, value) = draft == null ? ("NOT_RECORDED", null) : draft.Content == null ? ("WITHHELD", null) : Declared(draft.Content);
            return new VesselTypeRow(v, state, value, draft?.SavedAt, VesselTypeWorkspaces.Match(v.Kind == VesselKind.Tug, value));
        }).ToArray();
    }
    private static (string State, string? Value) Declared(string json)
    {
        try
        {
            var type = RegulatoryDraftStorage.Deserialize(json).ShipType;
            return type.State == "Known" && !string.IsNullOrWhiteSpace(type.Value) ? (CommandDashboards.Declared, type.Value.Trim()) : (type.State == "Unknown" ? "UNKNOWN" : "NOT_RECORDED", null);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException or InvalidDataException or FormatException) { return ("UNREADABLE", null); }
    }

    // A vessel without a matched type may belong to the type workspace: every count read for the matched vessels is a lower bound.
    internal static List<CommandSectionDto> LowerBounds(List<CommandSectionDto> sections, VesselTypeRow[] types) => types.All(t => t.Types.Length > 0) ? sections :
        sections.Select(s => s.Total != null && !Owns(s.Key) ? s with { Partial = true } : s).ToList();

    // screenType null: every recorded type. A type count is a lower bound while some vessel has no recorded type or a type
    // that no workspace recognises, because that vessel may belong here.
    internal static CommandSectionDto Section(CommandSectionDefinition d, VesselTypeRow[] types, string? screenType)
    {
        bool missing = types.Any(t => !t.Recorded), other = types.Any(t => t.Recorded && t.Types.Length == 0);
        var read = types.Count(t => t.Recorded);
        if (d.Key != "vessel_types_missing" && read == 0) return CommandDashboardReader.Empty(d, CommandDashboards.NotCollected, "SOURCE_NOT_COLLECTED", types.Length);
        var rows = types.Where(t => d.Key switch {
                "vessel_types" => t.Recorded && (screenType == null || t.Types.Contains(screenType)),
                "vessel_types_other" => t.Recorded && t.Types.Length == 0,
                _ => !t.Recorded
            }).Select(t => new CommandRow(d.Key, "VesselType", t.Vessel.Id, t.Vessel.Id, null, t.Value, t.Tug ? "TUG" : t.State, null, null, t.SavedAt,
                !t.Recorded ? [] : t.Types.Length == 0 ? [CommandDashboards.TypeNotMatched] : t.Types.Where(x => x != VesselTypeWorkspaces.Tug).Select(x => "TYPE_" + x).ToArray(), $"/app/fleet/{t.Vessel.Id}")).ToArray();
        return new(d.Key, d.Group, d.Kind, CommandDashboards.Available, null, d.Key == "vessel_types_missing" ? types.Length : read, types.Length, rows.Length,
            d.Key != "vessel_types_missing" && (missing || screenType != null && d.Key == "vessel_types" && other), rows.Take(CommandDashboards.MaxRows).ToArray());
    }
}
