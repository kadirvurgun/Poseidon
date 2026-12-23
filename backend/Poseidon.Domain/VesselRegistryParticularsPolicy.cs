namespace Poseidon.Domain;

// MD-01 registry particulars: the identity and tonnage values the customer records on its own vessel definition
// (Tanımlamalar › Gemiler ve römorkörler). Every value is optional (POL-DEFAULT-01): an incomplete definition is allowed and
// a missing value stays null (unknown), never 0 or "N/A". These are declared master data, not verified evidence; the
// regulatory profile draft stays the applicability source and the tug profile measurement stays the planning source, so
// nothing here feeds a compliance, safety or planning decision. Format and range rules only; no value is inferred.
public static class VesselRegistryParticularsPolicy
{
    public const int PortLimit = 100;
    public const int CallSignMin = 2, CallSignMax = 12;
    public const int EarliestBuildYear = 1850;
    // A newbuilding may be registered before delivery; the build year may lie at most this far ahead.
    public const int BuildYearLookAhead = 5;
    public const decimal TonnageLimit = 1_000_000m;
    public const decimal BollardPullLimit = 1_000m;

    /// <summary>IMO ship identification number: 7 digits; the weighted sum of the first six (weights 7..2) mod 10 equals the seventh.</summary>
    public static bool IsImoNumber(string? value)
    {
        if (value is not { Length: 7 } || value.Any(c => !char.IsAsciiDigit(c))) return false;
        var sum = 0;
        for (var i = 0; i < 6; i++) sum += (value[i] - '0') * (7 - i);
        return sum % 10 == value[6] - '0';
    }

    /// <summary>Trims and drops an optional leading "IMO" (as printed on certificates); does not repair digits.</summary>
    public static string? NormalizeImo(string? value)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        if (text.StartsWith("IMO", StringComparison.OrdinalIgnoreCase)) text = text[3..].TrimStart();
        return text;
    }

    /// <summary>MMSI: exactly nine ASCII digits (ITU-R M.585). The MID is not checked against an allocation table.</summary>
    public static bool IsMmsi(string? value) => value is { Length: 9 } && value.All(char.IsAsciiDigit);

    /// <summary>Call sign: upper-case ASCII letters and digits only, 2–12 characters, at least one letter.</summary>
    public static bool IsCallSign(string? value) => value is { Length: >= CallSignMin and <= CallSignMax } &&
        value.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c)) && value.Any(char.IsAsciiLetterUpper);

    public static string? NormalizeText(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    public static string? NormalizeCallSign(string? value) => NormalizeText(value)?.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();

    /// <summary>Validates a whole-record replacement. Codes are stable problem field codes (400 validation_failed).</summary>
    public static Dictionary<string, string[]> Validate(VesselRegistryParticularsInput input, bool tug, int currentYear)
    {
        var errors = new Dictionary<string, string[]>();
        var imo = NormalizeImo(input.ImoNumber);
        if (imo != null)
        {
            if (imo.Length != 7 || imo.Any(c => !char.IsAsciiDigit(c))) errors["imoNumber"] = ["seven_digits_required"];
            else if (!IsImoNumber(imo)) errors["imoNumber"] = ["invalid_check_digit"];
        }
        var mmsi = NormalizeText(input.Mmsi);
        if (mmsi != null && !IsMmsi(mmsi)) errors["mmsi"] = ["nine_digits_required"];
        var callSign = NormalizeCallSign(input.CallSign);
        if (callSign != null && !IsCallSign(callSign)) errors["callSign"] = ["invalid_call_sign"];
        Amount(errors, "grossTonnage", input.GrossTonnage, TonnageLimit);
        Amount(errors, "netTonnage", input.NetTonnage, TonnageLimit);
        Amount(errors, "deadweight", input.Deadweight, TonnageLimit);
        Amount(errors, "bollardPullTonnes", input.BollardPullTonnes, BollardPullLimit);
        // Net tonnage is derived from the enclosed cargo/passenger spaces and never exceeds gross tonnage (ITC 1969).
        if (!errors.ContainsKey("netTonnage") && !errors.ContainsKey("grossTonnage") && input.NetTonnage is { } nt && input.GrossTonnage is { } gt && nt > gt)
            errors["netTonnage"] = ["exceeds_gross_tonnage"];
        if (input.BuildYear is { } year && (year < EarliestBuildYear || year > currentYear + BuildYearLookAhead)) errors["buildYear"] = ["out_of_range"];
        // Whitespace only clears the port (stored as null).
        if (input.PortOfRegistry is { } port && (port.Trim().Length > PortLimit || port.Trim().Any(char.IsControl)))
            errors["portOfRegistry"] = ["invalid_length_or_control"];
        // Bollard pull is a towing capability: a ship definition does not carry it.
        if (!tug && input.BollardPullTonnes != null && !errors.ContainsKey("bollardPullTonnes")) errors["bollardPullTonnes"] = ["tug_only"];
        if (input.ExpectedVersion is null or 0) errors["expectedVersion"] = ["required_version"];
        return errors;
    }

    private static void Amount(Dictionary<string, string[]> errors, string field, decimal? value, decimal limit)
    {
        if (value is not { } amount) return;
        // Zero is not a tonnage: an unknown value is sent as null, never as 0.
        if (amount <= 0 || amount > limit) errors[field] = ["out_of_range"];
        else if (decimal.Round(amount, 2) != amount) errors[field] = ["too_many_decimals"];
    }

    /// <summary>The stored form of an accepted input (call it after Validate returned no errors).</summary>
    public static VesselRegistryParticularsInput Normalize(VesselRegistryParticularsInput input) => input with
    {
        ImoNumber = NormalizeImo(input.ImoNumber), Mmsi = NormalizeText(input.Mmsi), CallSign = NormalizeCallSign(input.CallSign),
        PortOfRegistry = NormalizeText(input.PortOfRegistry)
    };
}

public sealed record VesselRegistryParticularsInput(string? ImoNumber, string? Mmsi, string? CallSign, decimal? GrossTonnage, decimal? NetTonnage,
    decimal? Deadweight, int? BuildYear, string? PortOfRegistry, decimal? BollardPullTonnes, uint? ExpectedVersion);
