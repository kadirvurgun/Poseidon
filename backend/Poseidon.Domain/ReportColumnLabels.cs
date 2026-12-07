namespace Poseidon.Domain;

// UAT4-XLSX-HEADERS-20261207 (PO UAT: XLSX column headers were technical keys): the header row of a server-built report workbook carries the
// column names the screen shows. Turkish and English only (the request language; every other locale reads English), the same text as the
// client copy "Analytics_tsx_copy.col_*" and "ConfigReports_tsx_copy.rowCount" (ReportColumnLabelsTests keeps them equal). An unknown column
// keeps its key. Header cells go through the same formula neutralisation as data cells (ImportWorkbook.SafeCell).
public static class ReportColumnLabels
{
    public const string Turkish = "tr", English = "en";
    private static readonly IReadOnlyDictionary<string, (string En, string Tr)> Labels = new Dictionary<string, (string, string)>(StringComparer.Ordinal)
    {
        ["vesselCode"] = ("Vessel code", "Gemi kodu"), ["vesselName"] = ("Vessel name", "Gemi adı"), ["company"] = ("Company", "Şirket"),
        ["vesselKind"] = ("Vessel kind", "Gemi türü"), ["imo"] = ("IMO number", "IMO numarası"), ["shipType"] = ("Ship type", "Gemi tipi"), ["flag"] = ("Flag", "Bayrak"),
        ["administrativeState"] = ("Administrative state", "İdari durum"), ["certificate"] = ("Certificate", "Sertifika"),
        ["certificateNumber"] = ("Certificate number", "Sertifika numarası"), ["issueDate"] = ("Issue date", "Düzenleme tarihi"), ["expiryDate"] = ("Expiry date", "Bitiş tarihi"),
        ["dateState"] = ("Date state", "Tarih durumu"), ["verification"] = ("Verification", "Doğrulama"), ["eventNo"] = ("Event number", "Olay numarası"),
        ["action"] = ("Action", "Aksiyon"), ["actionKind"] = ("Action kind", "Aksiyon türü"), ["dueDate"] = ("Due date", "Termin tarihi"), ["dueState"] = ("Due state", "Termin durumu"),
        ["count"] = ("Number of records", "Kayıt sayısı"),
    };
    public static IReadOnlyCollection<string> Known => [.. Labels.Keys];

    public static string Label(string column, string language) =>
        Labels.TryGetValue(column, out var l) ? language == Turkish ? l.Tr : l.En : column;

    // "tr" for a Turkish request (explicit choice first, then the first Accept-Language tag by quality); English otherwise.
    public static string Language(string? explicitLanguage, IEnumerable<(string Tag, double Quality)> accept)
    {
        static bool Tr(string? tag) => tag != null && (tag.Equals("tr", StringComparison.OrdinalIgnoreCase) || tag.StartsWith("tr-", StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(explicitLanguage)) return Tr(explicitLanguage) ? Turkish : English;
        var first = accept.Where(a => a.Quality > 0 && a.Tag != "*").OrderByDescending(a => a.Quality).Select(a => a.Tag).FirstOrDefault();
        return Tr(first) ? Turkish : English;
    }
}
