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
        // NP-10 standard report columns.
        ["job"] = ("Job", "İş"), ["dueMeter"] = ("Due meter reading", "Termin sayaç değeri"), ["criticality"] = ("Criticality", "Kritiklik"),
        ["postponement"] = ("Postponement", "Erteleme"), ["observation"] = ("Meter observation", "Sayaç gözlemi"), ["assignmentFrom"] = ("Assignment start", "Görev başlangıcı"),
        ["assignmentTo"] = ("Assignment end", "Görev bitişi"), ["endorsementExpiry"] = ("Endorsement expiry", "Onay belgesi bitişi"), ["training"] = ("Training", "Eğitim"),
        ["requirement"] = ("Requirement", "Gereklilik"), ["plannedDate"] = ("Planned date", "Planlanan tarih"), ["state"] = ("State", "Durum"),
        ["completedOn"] = ("Completed on", "Tamamlanma tarihi"), ["jobNumber"] = ("Job number", "İş numarası"), ["jobType"] = ("Job type", "İş türü"),
        ["startedAt"] = ("Start", "Başlangıç"), ["endedAt"] = ("End", "Bitiş"), ["durationMinutes"] = ("Duration (min)", "Süre (dk)"),
        ["downtimeType"] = ("Downtime type", "Duruş türü"), ["declaredMinutes"] = ("Declared duration (min)", "Beyan edilen süre (dk)"), ["lossOfHire"] = ("Loss of hire", "Kira kaybı"),
        ["closureState"] = ("Closure state", "Kapanış durumu"), ["reviewNo"] = ("Review number", "Gözden geçirme numarası"), ["kind"] = ("Kind", "Tür"),
        ["periodFrom"] = ("Period start", "Dönem başlangıcı"), ["periodTo"] = ("Period end", "Dönem bitişi"), ["meetings"] = ("Meetings", "Toplantılar"),
        ["decisions"] = ("Decisions", "Kararlar"), ["commitments"] = ("Commitments", "Taahhütler"),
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
