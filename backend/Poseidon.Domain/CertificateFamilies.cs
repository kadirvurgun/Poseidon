namespace Poseidon.Domain;

// SCREENS-COMPLIANCE-2 (13.05 screens 70, 71, 73, 98, 116 and 119). Places a certificate in a code screen only by the words
// of its declared name, type and regulatory basis. A certificate without such a word stays in the register; the place in a
// list is neither a verified certificate type nor a statement that the vessel needs it.
public static class CertificateFamilies
{
    // Whole words, in English and Turkish, without diacritics. Names used by several instruments ("Document of Compliance") are left out.
    private static readonly Dictionary<string, string[]> Words = new()
    {
        ["ism_certificates"] = ["ISM", "SAFETY MANAGEMENT", "EMNIYET YONETIMI", "EMNIYETLI YONETIM"],
        ["mlc_certificates"] = ["MLC", "MARITIME LABOUR", "MARITIME LABOR", "DENIZCILIK CALISMA"],
        ["security_certificates"] = ["ISPS", "ISSC", "SHIP SECURITY"],
        ["ballast_certificates"] = ["BWM", "BWMC", "BALLAST WATER", "BALAST SUYU"],
        ["loadline_certificates"] = ["LOAD LINE", "LOAD LINES", "LOADLINE", "YUKLEME SINIRI"],
        ["marpol_certificates"] = ["MARPOL", "IOPP", "IAPP", "ISPP", "EIAPP", "IEEC", "OIL POLLUTION", "AIR POLLUTION", "SEWAGE POLLUTION", "PETROL KIRLILIGI", "HAVA KIRLILIGI", "PIS SU KIRLILIGI"],
    };

    public static bool Known(string section) => Words.ContainsKey(section);
    public static bool Matches(string section, params string?[] declared) => declared.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => VesselTypeWorkspaces.Normalize(x!))
        .Any(text => Words[section].Any(word => text.Contains(" " + word + " ", StringComparison.Ordinal)));
}
