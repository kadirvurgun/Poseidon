namespace Poseidon.Domain;

// RAD-006 (PO 10.12.2026, L47–L50): IMO-number based vessel identity history. Name, flag, registered owner, operator (and the
// radio identities MMSI / call sign) of a ship change over its life while the IMO number stays; a name or flag change can hide
// a sanctions history. The customer records each change as an append-only, effective-dated entry on its vessel definition.
// Entries are DECLARED master data: never verified evidence, never a sanctions screening result and never an input to a
// compliance, safety or planning decision. A wrong entry is not edited or deleted: a correcting entry supersedes it (both kept).
// No external sanctions/registry source is connected: screening needs an authorized provider configured by the customer
// (RAD-006 "yetkili harici veri kaynakları"); until then the screen states that no screening was performed.
public static class VesselIdentityHistoryPolicy
{
    public const string Name = "Name", Flag = "Flag", RegisteredOwner = "RegisteredOwner", Operator = "Operator", Mmsi = "Mmsi", CallSign = "CallSign";
    public static readonly string[] Attributes = [Name, Flag, RegisteredOwner, Operator, Mmsi, CallSign];
    public const int ValueLimit = 200, SourceLimit = 300, NoteLimit = 1000;
    public static readonly DateOnly EarliestEffective = new(1850, 1, 1);
    public const int PageLimit = 100;

    public static string? NormalizeText(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Normalizes a value for its attribute: flag is an upper-case ISO 3166-1 alpha-2 code, call sign upper-case without spaces.</summary>
    public static string? NormalizeValue(string attribute, string? value)
    {
        var text = NormalizeText(value);
        if (text == null) return null;
        return attribute switch
        {
            Flag => text.ToUpperInvariant(),
            CallSign => VesselRegistryParticularsPolicy.NormalizeCallSign(text),
            _ => text,
        };
    }

    /// <summary>Validates one new entry. Field codes are stable (400 validation_failed). The value is never inferred.</summary>
    public static Dictionary<string, string[]> Validate(VesselIdentityEntryInput input, DateOnly today)
    {
        var errors = new Dictionary<string, string[]>();
        if (input.Attribute is not { } attribute || !Attributes.Contains(attribute, StringComparer.Ordinal))
        {
            errors["attribute"] = ["unknown_attribute"];
            attribute = "";
        }
        var value = NormalizeValue(attribute, input.Value);
        if (value == null) errors["value"] = ["required"];
        else if (value.Length > ValueLimit || value.Any(char.IsControl)) errors["value"] = ["invalid_length_or_control"];
        else if (attribute == Flag && (value.Length != 2 || !value.All(char.IsAsciiLetterUpper))) errors["value"] = ["iso_country_code_required"];
        else if (attribute == Mmsi && !VesselRegistryParticularsPolicy.IsMmsi(value)) errors["value"] = ["nine_digits_required"];
        else if (attribute == CallSign && !VesselRegistryParticularsPolicy.IsCallSign(value)) errors["value"] = ["invalid_call_sign"];
        // The date the change took effect (e.g. registry change); unknown is not allowed: the history is ordered by it.
        if (input.EffectiveFrom is not { } from) errors["effectiveFrom"] = ["required"];
        else if (from < EarliestEffective || from > today) errors["effectiveFrom"] = ["out_of_range"];
        if (input.SourceReference is { } source && (source.Trim().Length > SourceLimit || source.Any(char.IsControl)))
            errors["sourceReference"] = ["invalid_length_or_control"];
        if (input.Note is { } note && (note.Trim().Length > NoteLimit || note.Any(c => char.IsControl(c) && c is not '\n' and not '\r' and not '\t')))
            errors["note"] = ["invalid_length_or_control"];
        // A correction must say why: the superseded entry stays visible and the reason is what an auditor reads.
        if (input.SupersedesId != null && NormalizeText(input.Note) == null) errors["note"] = ["correction_reason_required"];
        return errors;
    }

    /// <summary>The current value per attribute: the latest effective, not superseded entry (ties: latest recorded). Unknown attributes are absent.</summary>
    public static IReadOnlyDictionary<string, VesselIdentityEntryView> Current(IEnumerable<VesselIdentityEntryView> entries)
    {
        var list = entries.ToList();
        var superseded = list.Where(e => e.SupersedesId != null).Select(e => e.SupersedesId!.Value).ToHashSet();
        return list.Where(e => !superseded.Contains(e.Id))
            .GroupBy(e => e.Attribute, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(e => e.EffectiveFrom).ThenByDescending(e => e.RecordedAt).ThenByDescending(e => e.Id).First(), StringComparer.Ordinal);
    }
}

public sealed record VesselIdentityEntryInput(string? Attribute, string? Value, DateOnly? EffectiveFrom, string? SourceReference, string? Note, Guid? SupersedesId);

public sealed record VesselIdentityEntryView(Guid Id, string Attribute, string Value, DateOnly EffectiveFrom, DateTimeOffset RecordedAt, Guid? SupersedesId);
