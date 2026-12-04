using System.Text;

namespace Poseidon.Domain;

// SCREENS-READONLY-A (13.05 screens 77-84). Places a vessel in a type workspace only by the words of its recorded ship
// type. No type is inferred from a name, a cargo, a size or a missing value, and a place in a list is neither a verified
// type nor an applicability decision. An empty result means "not matched": the caller must keep that vessel visible.
public static class VesselTypeWorkspaces
{
    public const string Tanker = "TANKER", OilTanker = "OIL_TANKER", ChemicalTanker = "CHEMICAL_TANKER", GasTanker = "GAS_TANKER",
        Bulk = "BULK", Container = "CONTAINER", Tug = "TUG";

    // Whole words of the recorded text, in English and in the Turkish names of 13.05, without diacritics.
    private static readonly string[] GasCarriers = ["GAS CARRIER", "LNG CARRIER", "LPG CARRIER", "GAS TANKER", "LNG TANKER", "LPG TANKER", "GAS TANKERI", "GAZ TANKERI", "GAZI TANKERI", "LNG TANKERI", "LPG TANKERI"];
    private static readonly string[] Tankers = ["TANKER", "TANKERI", "TANKERS"];
    private static readonly string[] OilCargoes = ["OIL", "CRUDE", "PRODUCT", "PRODUCTS", "PETROLEUM", "PETROL", "URUN"];
    private static readonly string[] PetroleumGas = ["PETROLEUM GAS", "PETROLEUM GASES", "PETROL GAZI", "PETROL GAZLARI"];
    private static readonly string[] Negations = ["NOT", "NON", "NO", "DEGIL"];

    // tug: the recorded vessel kind, which is a controlled value of the vessel record.
    public static string[] Match(bool tug, string? declaredType)
    {
        if (tug) return [Tug];
        if (string.IsNullOrWhiteSpace(declaredType)) return [];
        var text = Normalize(declaredType);
        bool Any(params string[] phrases) => phrases.Any(p => text.Contains(" " + p + " ", StringComparison.Ordinal));
        if (Any(Negations)) return [];
        bool gas = Any(GasCarriers), tanker = gas || Any(Tankers);
        // "Petroleum gas" names a gas cargo: its words alone never make an oil tanker.
        var oil = PetroleumGas.Aggregate(text, (value, phrase) => value.Replace(" " + phrase + " ", " ", StringComparison.Ordinal));
        var result = new List<string>();
        if (tanker) result.Add(Tanker);
        if (tanker && OilCargoes.Any(p => oil.Contains(" " + p + " ", StringComparison.Ordinal))) result.Add(OilTanker);
        if (tanker && Any("CHEMICAL", "CHEMICALS", "KIMYASAL")) result.Add(ChemicalTanker);
        if (gas) result.Add(GasTanker);
        if (Any("BULK CARRIER", "BULKER", "ORE CARRIER", "DOKME YUK GEMISI")) result.Add(Bulk);
        if (Any("CONTAINER SHIP", "CONTAINERSHIP", "CONTAINER VESSEL", "CONTAINER CARRIER", "KONTEYNER GEMISI")) result.Add(Container);
        return [.. result];
    }

    // Upper case, Turkish letters to their base letter, every other character to one space, padded for whole-word search.
    internal static string Normalize(string value)
    {
        var text = new StringBuilder(" ");
        foreach (var raw in value.Normalize(NormalizationForm.FormC).ToUpperInvariant())
        {
            var c = raw switch { 'İ' or 'ı' => 'I', 'Ö' => 'O', 'Ü' => 'U', 'Ş' => 'S', 'Ç' => 'C', 'Ğ' => 'G', _ => raw };
            if (char.IsLetterOrDigit(c)) text.Append(c);
            else if (text[^1] != ' ') text.Append(' ');
        }
        return text.Append(' ').ToString();
    }
}
