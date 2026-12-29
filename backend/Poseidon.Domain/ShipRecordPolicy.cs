using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Poseidon.Domain;

// Known carries a value; Unknown carries the reason why nobody knows it. A field that is not in the record was not answered.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ShipFact([property: JsonRequired] string State, string? Value, string? Reason)
{ public override string ToString() => nameof(ShipFact); }
// One tank, or one named amount where no tank exists (a garbage category, a packaged substance). A missing quantity is null, never zero.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ShipAmount(string? TankId, string? Name, string? Quantity, string? Unit, [property: JsonRequired] string Quality)
{ public override string ToString() => nameof(ShipAmount); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ShipRecordContent([property: JsonRequired] Dictionary<string, ShipFact> Fields, [property: JsonRequired] ShipAmount[] Amounts)
{
    public static readonly ShipRecordContent Empty = new([], []);
    public override string ToString() => nameof(ShipRecordContent);
}
// Need: REQUIRED (a value), EXPLAINED (a value, or why it is unknown) or OPTIONAL. When: the field belongs to the record only for these values of another field.
public sealed record ShipRecordField(string Key, string Type, string Need, string[] Options, string? Unit = null, decimal? Min = null, decimal? Max = null, string? WhenField = null, string[]? WhenValues = null);

// 62.02 §4-5 (environmental and ballast books), 62.01 §13-14 (ISPS, load line), 60.01 paragraph:305-307 and 342-345 (operation plan, navigation), 59.03 paragraph:75-118 (welfare, DMLC).
// Every record is a statement of the ship, kept by the company. Nothing here is an approval of a flag State, a class or an authority.
public static class ShipRecordPolicy
{
    public const string OilOne = "OIL_PART_I", OilTwo = "OIL_PART_II", Nls = "NLS", Garbage = "GARBAGE", Ballast = "BWM", Other = "OTHER_ENVIRONMENTAL",
        BallastPlan = "BWM_CONTEXT", Acceptance = "BOOK_ACCEPTANCE", Security = "SECURITY", LoadLine = "LOADLINE", Navigation = "NAVIGATION", Operation = "OPERATION", Welfare = "WELFARE", Dmlc = "DMLC";
    public static readonly string[] Books = [OilOne, OilTwo, Nls, Garbage, Ballast, Other];
    public static readonly string[] Kinds = [.. Books, BallastPlan, Acceptance, Security, LoadLine, Navigation, Operation, Welfare, Dmlc];
    public static bool IsBook(string kind) => Books.Contains(kind);
    public static bool IsWelfare(string kind) => kind is Welfare or Dmlc;

    public const string ReadPermission = "operations.record.read", WritePermission = "operations.record.write", VerifyPermission = "operations.record.verify",
        WelfareReadPermission = "crew.welfare.read", WelfareWritePermission = "crew.welfare.write", WelfareVerifyPermission = "crew.welfare.verify",
        // 62.02 paragraph:290: the company's record of an accepted electronic book is decided with its own right, which no role bundle carries.
        AcceptanceVerifyPermission = "env.book.acceptance.verify";

    public const string Draft = "DRAFT", Submitted = "SUBMITTED", Returned = "RETURNED", Verified = "VERIFIED", Inconclusive = "INCONCLUSIVE", RetractionRequested = "RETRACTION_REQUESTED", Retracted = "RETRACTED", Withdrawn = "WITHDRAWN";
    public static readonly string[] States = [Draft, Submitted, Returned, Verified, Inconclusive, RetractionRequested, Retracted, Withdrawn];
    public const string Save = "SAVE", Submit = "SUBMIT", Recall = "RECALL", Verify = "VERIFY", MarkInconclusive = "INCONCLUSIVE", Return = "RETURN", Correct = "CORRECT", Withdraw = "WITHDRAW",
        Retract = "RETRACT", AcceptRetraction = "ACCEPT_RETRACTION", RejectRetraction = "REJECT_RETRACTION", SignPage = "SIGN_PAGE";
    public static readonly string[] AuthorActions = [Save, Submit, Recall, Correct, Withdraw, Retract], DecisionActions = [Verify, MarkInconclusive, Return, AcceptRetraction, RejectRetraction];
    public static readonly string[] Actions = [.. AuthorActions, .. DecisionActions];
    public static readonly string[] Steps = [.. Actions.Where(a => a != Save), SignPage];
    public static readonly string[] Causes = ["DUPLICATE", "WRONG_VESSEL", "NOT_OCCURRED", "ERRONEOUS_SOURCE"];
    public const string Original = "ORIGINAL", Correction = "CORRECTION", RetractionNotice = "RETRACTION_NOTICE";
    public static readonly string[] EntryKinds = [Original, Correction, RetractionNotice];
    public static bool NeedsReason(string action) => action is MarkInconclusive or Return or Correct or Withdraw or Retract or AcceptRetraction or RejectRetraction;

    // The state after the step; null: the step is not open in this state. Every state except the two ended ones has a step that checks no link.
    public static string? Next(string state, bool accepted, string action) => (state, action) switch
    {
        (Draft or Returned, Submit) => Submitted,
        (Submitted, Recall) => Draft,
        (RetractionRequested, Recall) => Verified,
        (Submitted, Verify) => Verified,
        (Submitted, MarkInconclusive) => Inconclusive,
        (Submitted, Return) => Returned,
        (Verified or Inconclusive, Correct) => Draft,
        // A correction that is given up leaves the verified version in force.
        (Draft or Returned or Inconclusive, Withdraw) => accepted ? Verified : Withdrawn,
        (Verified, Retract) => RetractionRequested,
        (RetractionRequested, AcceptRetraction) => Retracted,
        (RetractionRequested, RejectRetraction) => Verified,
        _ => null
    };
    public static bool Editable(string state) => state is Draft or Returned;

    public const int MaxAmounts = 100, MaxText = 200, MaxNarrative = 4000, MaxReason = 1000, MaxJson = 120_000;
    public const string Measured = "MEASURED", Reported = "REPORTED", Missing = "MISSING", Disputed = "DISPUTED";
    public static readonly string[] Qualities = [Measured, Reported, Missing, Disputed];
    // 62.02 paragraph:154 and 182.
    public const string OtherReported = "OTHER_REPORTED", Circulation = "CIRCULATION_TREATMENT";
    public static readonly string[] BallastOperations = ["UPTAKE", Circulation, "DISCHARGE_TO_SEA", "DISCHARGE_TO_RECEPTION_FACILITY", "EXCEPTIONAL_ACCIDENTAL"];
    private static string[] Operations(string book) => book switch
    {
        // NP-05: Oil Record Book Part I code C 11.1 (weekly retention of the sludge tanks) and C 11.2-11.4 (collection), for the sludge balance per tank.
        OilOne => ["OIL_TRANSFER", "OILY_WATER_DISCHARGE", "SLUDGE_RETENTION", "SLUDGE_COLLECTION", "SLUDGE_DISPOSAL", "BUNKER_RECEIPT", "ACCIDENTAL_RELEASE", OtherReported],
        OilTwo => ["OIL_TRANSFER", "OILY_WATER_DISCHARGE", "ACCIDENTAL_RELEASE", OtherReported],
        Nls => ["NLS_TRANSFER", "NLS_WASH_DISCHARGE", "ACCIDENTAL_RELEASE", OtherReported],
        Garbage => ["GARBAGE_HANDOVER", "GARBAGE_DISCHARGE", "INCINERATION", "ACCIDENTAL_RELEASE", OtherReported],
        Ballast => BallastOperations,
        Other => ["PACKAGED_SUBSTANCE_EVENT", "SEWAGE_DISCHARGE", "FUEL_CHANGEOVER", "EMISSION_OBSERVATION", "ENERGY_OBSERVATION", "ACCIDENTAL_RELEASE", OtherReported],
        _ => []
    };
    public static readonly string[] WelfareCategories = ["ACCOMMODATION", "FOOD", "WATER", "SANITATION", "RECREATION", "COMMUNICATION", "MEDICAL_ACCESS", "SEA", "WAGE_PROOF", "REPATRIATION_PROOF"];
    public static readonly string[] OperationTypes = ["DEPARTURE", "ARRIVAL", "PASSAGE", "ANCHORING", "MOORING", "BUNKERING", "FUEL_TRANSFER", "CARGO", "ENCLOSED_SPACE", "HOT_WORK", "LIFTING", "ELECTRICAL_ISOLATION", "OTHER"];

    private const string Required = "REQUIRED", Explained = "EXPLAINED", Optional = "OPTIONAL";
    public const string Text = "Text", Narrative = "Narrative", Select = "Select", Number = "Number", Instant = "Instant", Date = "Date", Reference = "Reference";
    private static ShipRecordField F(string key, string type, string need = Optional, string[]? options = null, string? unit = null, decimal? min = null, decimal? max = null) => new(key, type, need, options ?? [], unit, min, max);
    private static ShipRecordField If(ShipRecordField f, string field, params string[] values) => f with { WhenField = field, WhenValues = values };
    private static readonly ShipRecordField[] Links = [F("voyage_id", Reference), F("requirement_ref", Reference), F("responsible_role", Reference), F("evidence_ref", Reference), F("notes", Narrative)];
    private static readonly ShipRecordField[] Position = [F("position", Text, Explained), F("position_lat", Number, unit: "deg", min: -90, max: 90), F("position_lon", Number, unit: "deg", min: -180, max: 180)];
    private static ShipRecordField[] Book(string book) => [
        .. book == Other ? [F("annex", Select, Required, ["III", "IV", "VI"])] : Array.Empty<ShipRecordField>(),
        F("operation", Select, Required, Operations(book)), .. book == Ballast ? [] : new[] { If(F("operation_text", Narrative, Required), "operation", OtherReported) },
        // NP-05, ORB Part I C 12.1-12.4: where disposed sludge went (reception facility, another tank, incinerator, other). It decides landed or incinerated in the balance.
        .. book == OilOne ? new[] { If(F("disposal_route", Select, Explained, WasteBalancePolicy.Routes), "operation", "SLUDGE_DISPOSAL") } : [],
        F("start_time", Instant, Required), F("end_time", Instant, Explained), .. Position, F("special_area", Text), F("method", Text, Explained), F("officer", Reference, Explained),
        F("record_code", Reference), F("record_book_no", Text), .. Links];
    private static readonly Dictionary<string, ShipRecordField[]> Schemas = Kinds.ToDictionary(k => k, Build);
    private static ShipRecordField[] Build(string kind) => kind switch
    {
        BallastPlan => [F("bwm_plan", Reference, Required), F("plan_authority", Text, Required), F("standard", Select, Required, ["D_1", "D_2", "EXEMPTION_OTHER"]), If(F("standard_note", Narrative, Required), "standard", "EXEMPTION_OTHER"),
            F("bwms_equipment", Reference), F("bwms_model", Text, Explained), F("type_approval", Reference, Explained), F("effective_from", Date, Required), F("effective_to", Date), F("notes", Narrative)],
        Acceptance => [F("book", Select, Required, Books), F("accepted_by", Text, Required), F("acceptance_document", Reference, Required), F("effective_from", Date, Required), F("effective_to", Date), F("conditions", Narrative, Explained), F("notes", Narrative)],
        Security => [F("reported_at", Instant, Required), F("security_level", Select, Explained, ["1", "2", "3"]), F("level_source", Text, Explained), F("cso", Text, Explained), F("sso", Reference, Explained),
            F("ssp_document", Reference, Explained), F("ssp_version", Text), F("ssp_issuer", Text, Explained), F("last_drill", Date, Explained), F("next_drill", Date), F("dos_ref", Reference), F("incident_ref", Reference),
            F("access_control", Select, Explained, ["SATISFACTORY", "ATTENTION", "RESTRICTED"]), F("restricted_areas", Select, Explained, ["SATISFACTORY", "ATTENTION", "RESTRICTED"]), F("monitoring", Select, Explained, ["READY", "ATTENTION", "UNAVAILABLE"]),
            F("ssas_status", Select, Explained, ["PASS_REPORTED", "FAIL_REPORTED", "NOT_TESTED"]), F("security_action", Narrative), F("evidence_ref", Reference), F("notes", Narrative)],
        LoadLine => [F("observed_at", Instant, Required), F("assignment_document", Reference), F("summer_freeboard", Number, Explained, unit: "mm", min: 0), F("summer_draft", Number, Explained, unit: "m", min: 0),
            F("draft_forward", Number, Explained, unit: "m", min: 0), F("draft_aft", Number, Explained, unit: "m", min: 0), F("water_density", Number, unit: "t/m3", min: 0), F("zone", Text, Explained), F("seasonal_mark", Text, Explained),
            F("seasonal_draft", Number, unit: "m", min: 0), F(ComparisonMethod, Reference),
            F("marks_visible", Select, Explained, ["YES", "ATTENTION", "NO"]), F("closures", Select, Explained, ["EFFECTIVE_REPORTED", "ATTENTION", "RESTRICTED"]), F("freeing_ports", Select, Explained, ["CLEAR", "ATTENTION", "BLOCKED"]),
            F("defect_ref", Reference), F("officer", Reference, Explained), F("evidence_ref", Reference), F("notes", Narrative)],
        Navigation => [F("observed_at", Instant, Required), .. Position, F("oow", Reference, Required), F("lookout", Reference, Explained), F("visibility", Text, Explained), F("weather", Text, Explained), F("speed", Number, Required, unit: "kn", min: 0, max: 100),
            F("safe_speed", Select, Explained, ["APPROPRIATE", "REDUCE", "MASTER_REVIEW"]), F("tss", Text), F("rule_ref", Reference, Required), F("target", Text), F("target_source", Select, options: ["MANUAL", "AIS", "RADAR", "OTHER"]),
            F("bearing", Number, unit: "deg", min: 0, max: 359.999999m), F("range", Number, unit: "nm", min: 0), F("cpa", Number, unit: "nm", min: 0), F("tcpa", Number, unit: "min"), F("collision_risk", Select, Explained, ["NO", "POTENTIAL", "YES"]),
            F("action", Narrative), F("lights_shapes", Select, Explained, ["CORRECT", "ATTENTION", "DEFECT"]), F("sound_signal", Select, Explained, ["READY", "ATTENTION", "UNAVAILABLE"]), F("master_called", Select, Explained, ["YES", "NO"]),
            If(F("master_called_at", Instant, Required), "master_called", "YES"), If(F("master_called_person", Reference, Explained), "master_called", "YES"), If(F("master_not_called_reason", Narrative, Required), "master_called", "NO"),
            F("narrative", Narrative, Required), F("voyage_id", Reference), F("evidence_ref", Reference)],
        Operation => [F("operation_type", Select, Required, OperationTypes), If(F("operation_text", Narrative, Required), "operation_type", "OTHER"), F("operation_location", Text, Required), F("planned_start", Instant, Required), F("planned_end", Instant, Required),
            F("pic", Reference, Required), F("risk_assessment_id", Reference), F("toolbox_id", Text), F("hazards", Narrative, Explained), F("controls", Narrative, Explained), F("weather", Text, Explained),
            F("equipment_readiness", Narrative, Explained), F("crew_readiness", Narrative, Explained), .. Links],
        Welfare => [F("category", Select, Required, WelfareCategories), F("inspected_at", Instant, Required), F("result", Select, Explained, ["PASS", "FAIL", "NOT_APPLICABLE"]),
            If(F("mlc_seafarer", Reference, Required), "category", "SEA", "WAGE_PROOF", "REPATRIATION_PROOF"), If(F("sea_ref", Text, Explained), "category", "SEA"), If(F("sea_start", Date, Explained), "category", "SEA"), If(F("sea_end", Date, Explained), "category", "SEA"),
            If(F("wage_date", Date, Explained), "category", "WAGE_PROOF"), If(F("repatriation", Narrative, Explained), "category", "REPATRIATION_PROOF"), If(F("medical_access", Select, Explained, ["YES", "NO"]), "category", "MEDICAL_ACCESS"),
            F("requirement_ref", Reference), F("responsible_role", Reference), F("evidence_ref", Reference), F("notes", Narrative)],
        Dmlc => [F("part", Select, Required, ["PART_I", "PART_II"]), F("dmlc_ref", Reference, Required), F("issued_by", Text, Required), F("issued_on", Date, Required), F("valid_to", Date), F("requirement_ref", Reference), F("notes", Narrative)],
        _ => Book(kind)
    };
    public static ShipRecordField[] Schema(string kind) => Schemas.TryGetValue(kind, out var s) ? s : [];
    public static bool HasAmounts(string kind) => IsBook(kind);

    private static string? Known(ShipRecordContent c, string key) => c.Fields.GetValueOrDefault(key) is { State: "Known", Value: { } v } ? v : null;
    public static bool Applies(ShipRecordContent c, ShipRecordField f) => f.WhenField == null || f.WhenValues!.Contains(Known(c, f.WhenField));
    private static bool Line(string? s, int max) => !string.IsNullOrWhiteSpace(s) && s.Length <= max && s == s.Trim() && !s.Any(char.IsControl);
    private static bool Lines(string? s, int max) => !string.IsNullOrWhiteSpace(s) && s.Length <= max && s == s.Trim() && !s.Any(ch => char.IsControl(ch) && ch is not ('\n' or '\r' or '\t'));
    public static bool Decimal(string? text, out decimal value)
    {
        value = 0;
        return text != null && Regex.IsMatch(text, @"^-?(0|[1-9][0-9]{0,11})(\.[0-9]{1,6})?\z", RegexOptions.CultureInvariant) && decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
    }
    public static bool Time(string? text, out DateTimeOffset value) => DateTimeOffset.TryParseExact(text, ["yyyy-MM-dd'T'HH:mm:ss'Z'", "yyyy-MM-dd'T'HH:mm'Z'", "yyyy-MM-dd'T'HH:mm:ss.fff'Z'"], CultureInfo.InvariantCulture,
        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out value) && value.Year is >= 1950 and <= 2200;
    public static bool Day(string? text, out DateOnly value) => DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out value) && value.Year is >= 1950 and <= 2200;
    private static bool ValidValue(ShipRecordField f, string? v) => f.Type switch
    {
        Text => Line(v, MaxText), Narrative => Lines(v, MaxNarrative), Select => f.Options.Contains(v), Number => Decimal(v, out var n) && (f.Min == null || n >= f.Min) && (f.Max == null || n <= f.Max),
        Instant => Time(v, out _), Date => Day(v, out _), Reference => DailyReferencePin.TryParse(v, out _), _ => false
    };
    // A draft may have gaps, but what it says has to be readable and must not contradict itself. Returns the fields to check; none: the draft can be kept.
    // UAT QA-005: an environmental, load line or other ship record states at least one Known fact or one amount; see RecordIdentity.
    public static bool Identifies(ShipRecordContent c) => c.Fields.Values.Any(f => f?.State == "Known") || c.Amounts.Length > 0;
    public static string[] Invalid(string kind, ShipRecordContent? c, DateTimeOffset now)
    {
        if (c is not { Fields: not null, Amounts: not null } || !Kinds.Contains(kind)) return ["content"];
        var schema = Schema(kind); var bad = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (key, fact) in c.Fields)
        {
            var field = schema.SingleOrDefault(f => f.Key == key);
            if (field == null) bad.Add("content");
            else if (fact == null || fact.State is not ("Known" or "Unknown") || fact.State == "Known" && (!ValidValue(field, fact.Value) || fact.Reason != null) ||
                fact.State == "Unknown" && (fact.Value != null || fact.Reason != null && !Lines(fact.Reason, MaxReason)) || !Applies(c, field)) bad.Add(key);
        }
        if (bad.Count > 0) return [.. bad];
        void Order(string first, string second)
        {
            var field = schema.SingleOrDefault(f => f.Key == first); if (field == null || Known(c, first) is not { } a || Known(c, second) is not { } b) return;
            if (field.Type == Date ? Day(a, out var d1) && Day(b, out var d2) && d2 < d1 : Time(a, out var t1) && Time(b, out var t2) && t2 < t1) bad.Add(second);
        }
        Order("start_time", "end_time"); Order("planned_start", "planned_end"); Order("effective_from", "effective_to"); Order("sea_start", "sea_end"); Order("last_drill", "next_drill"); Order("issued_on", "valid_to");
        if (c.Fields.ContainsKey("position_lat") != c.Fields.ContainsKey("position_lon")) bad.Add(c.Fields.ContainsKey("position_lat") ? "position_lon" : "position_lat");
        // What happened or was seen lies in the past. Five minutes allow for the clock of another computer.
        foreach (var key in new[] { "start_time", "end_time", "reported_at", "observed_at", "inspected_at", "master_called_at" }) if (Known(c, key) is { } at && Time(at, out var time) && time > now.AddMinutes(5)) bad.Add(key);
        foreach (var key in new[] { "last_drill", "wage_date", "issued_on" }) if (Known(c, key) is { } on && Day(on, out var day) && day > DateOnly.FromDateTime(now.UtcDateTime).AddDays(1)) bad.Add(key);
        if (c.Amounts.Length > (HasAmounts(kind) ? MaxAmounts : 0) || c.Amounts.Any(a => a == null || !Qualities.Contains(a.Quality) || a.TankId != null && !DailyReferencePin.TryParse(a.TankId, out _) || a.TankId != null && a.Name != null ||
                a.Name != null && !Line(a.Name, MaxText) || a.Unit != null && !Line(a.Unit, 24) || kind == Ballast && a.Unit is not (null or "m3") ||
                (a.Quality == Missing ? a.Quantity != null : a.Quantity != null && (!Decimal(a.Quantity, out var q) || q < 0 || kind == Ballast && decimal.Round(q, 3) != q))) ||
            c.Amounts.Where(a => a.TankId != null).GroupBy(a => a.TankId!.Split('@')[0]).Any(g => g.Count() > 1) || c.Amounts.Where(a => a.Name != null).GroupBy(a => a.Name, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1)) bad.Add("amounts");
        return [.. bad];
    }
    // What the submission still needs: a value, or for an explained field the reason why nobody knows it.
    public static string[] Open(string kind, ShipRecordContent c)
    {
        var open = Schema(kind).Where(f => NeedOf(kind, c, f) != Optional && Applies(c, f) && c.Fields.GetValueOrDefault(f.Key) is var fact && fact?.State != "Known" && (NeedOf(kind, c, f) == Required || fact is not { State: "Unknown", Reason: not null })).Select(f => f.Key).ToList();
        if (HasAmounts(kind) && (c.Amounts.Length == 0 || c.Amounts.Any(a => a.TankId == null && a.Name == null || a.Quality != Missing && (a.Quantity == null || a.Unit == null)))) open.Add("amounts");
        return [.. open];
    }
    // 62.02 paragraph:240-271: a book entry is verified only with all facts known; a record with unknown facts can be closed as not conclusive. The other records state what is known and what is not.
    public static string[] Unknowns(string kind, ShipRecordContent c) => !IsBook(kind) ? [] :
        // A disputed quantity is no known quantity (review M2).
        [.. Schema(kind).Where(f => NeedOf(kind, c, f) != Optional && Applies(c, f) && c.Fields.GetValueOrDefault(f.Key)?.State != "Known").Select(f => f.Key), .. c.Amounts.Length == 0 || c.Amounts.Any(a => a.Quantity == null || a.Quality is Missing or Disputed) ? new[] { "amounts" } : []];
    // 62.02 paragraph:689-691: where a discharge or a release took place, the special area is answered (a reported text, or why nobody knows it); it is never assumed.
    public static readonly string[] Discharges = ["OILY_WATER_DISCHARGE", "NLS_WASH_DISCHARGE", "SEWAGE_DISCHARGE", "GARBAGE_DISCHARGE", "DISCHARGE_TO_SEA", "ACCIDENTAL_RELEASE"];
    public static string NeedOf(string kind, ShipRecordContent c, ShipRecordField f) => IsBook(kind) && f.Key == "special_area" && Discharges.Contains(Known(c, "operation")) ? Explained : f.Need;

    // The sum of one unit. Null as soon as a part is missing or disputed, units differ, or the operation moves the same water in a circle.
    public static (string Quantity, string Unit)? Total(string kind, ShipRecordContent c)
    {
        if (!HasAmounts(kind) || c.Amounts.Length == 0 || Known(c, "operation") is null or Circulation) return null;
        decimal sum = 0; var unit = c.Amounts[0].Unit;
        foreach (var a in c.Amounts) { if (a.Unit == null || a.Unit != unit || a.Quality is Missing or Disputed || !Decimal(a.Quantity, out var q)) return null; sum += q; }
        return (sum.ToString("0.######", CultureInfo.InvariantCulture), unit!);
    }
    // Why there is no total: no amounts, the operation is not known, the water only circulates, a part is missing or disputed, or the units differ. Null: there is a total, or the record has no amounts.
    public static string? TotalGap(string kind, ShipRecordContent c)
    {
        if (!HasAmounts(kind) || Total(kind, c) != null) return null;
        if (c.Amounts.Length == 0) return "NO_AMOUNTS";
        if (Known(c, "operation") is not { } operation) return "OPERATION_UNKNOWN";
        if (operation == Circulation) return "CIRCULATION";
        if (c.Amounts.Any(a => a.Quality == Missing || !Decimal(a.Quantity, out _))) return "MISSING_PART";
        return c.Amounts.Any(a => a.Quality == Disputed) ? "DISPUTED_PART" : "MIXED_UNITS";
    }

    // 62.01 paragraph:340-341: the result of this component only. It is no departure release; what is not known stays unknown.
    // A draft read directly above the draft of the recorded mark (the seasonal mark's draft when it is recorded, otherwise the summer draft) is a stop.
    // A draft within it is READY only under the company's approved comparison method (a pinned entry of its approved method list); without one the
    // comparison is not made and the result stays UNKNOWN (62.01 paragraph:2462 NO_APPROVED_METHOD). No mean draft, density or stability is computed.
    public const string ComparisonMethod = "comparison_method";
    // QA re-review 3: the draft of the recorded seasonal mark is the limit. A summer mark compares with the summer draft; any other mark
    // (winter, tropical, fresh water) compares with its own seasonal draft only, so without that draft the result is UNKNOWN, never READY.
    public static bool SummerMark(string? mark) => mark?.Trim().ToUpperInvariant() is "S" or "SUMMER";
    // QA re-review 2: READY also needs the comparison method to be in the valid company list when the record was verified and when it is read.
    // A withdrawn or replaced method leaves the record readable and verifiable, but its result is UNKNOWN.
    public static string? LoadLineResult(string kind, ShipRecordContent c, bool methodCurrent)
    {
        if (kind != LoadLine) return null;
        if (Known(c, "marks_visible") == "NO" || Known(c, "closures") == "RESTRICTED" || Known(c, "freeing_ports") == "BLOCKED") return "NO_GO";
        decimal? Number(string key) => Decimal(Known(c, key), out var value) ? value : null;
        var mark = Known(c, "seasonal_mark");
        var limit = mark == null ? Number("seasonal_draft") ?? Number("summer_draft") : SummerMark(mark) ? Number("summer_draft") : Number("seasonal_draft");
        decimal? forward = Number("draft_forward"), aft = Number("draft_aft");
        if (limit != null && (forward > limit || aft > limit)) return "NO_GO";
        return methodCurrent && Known(c, "marks_visible") == "YES" && Known(c, "closures") == "EFFECTIVE_REPORTED" && Known(c, "freeing_ports") == "CLEAR" && c.Fields.GetValueOrDefault("defect_ref") == null &&
            new[] { "summer_freeboard", "summer_draft", "zone", "seasonal_mark", ComparisonMethod }.All(k => Known(c, k) != null) && limit != null && forward <= limit && aft <= limit ? "READY" : "UNKNOWN";
    }
    // QA re-review 1, 62.02 paragraph:264: while a correction of a verified record is open or its retraction is requested, current use is on HOLD.
    // The result in force is then UNKNOWN; the verified version stays readable as the version in force. A record never verified has no result.
    public static bool OnHold(string state, long? acceptedRevision) => acceptedRevision != null && state is not (Verified or Retracted or Withdrawn);
    public static string? CurrentLoadLineResult(string kind, string state, long? acceptedRevision, ShipRecordContent head, bool methodCurrent) =>
        kind != LoadLine || acceptedRevision == null || state is Retracted or Withdrawn ? null : state == Verified ? LoadLineResult(kind, head, methodCurrent) : "UNKNOWN";

    // The word a list is filtered by: the operation of a book, the subject of a welfare record, the book of an acceptance, the part of a DMLC.
    public static string? Category(string kind, ShipRecordContent c) => Known(c, kind switch { Welfare => "category", Acceptance => "book", Dmlc => "part", Operation => "operation_type", _ => "operation" });
    private static string? TimeField(string kind) => kind switch { Security => "reported_at", LoadLine or Navigation => "observed_at", Operation => "planned_start", Welfare => "inspected_at", Dmlc => "issued_on", BallastPlan or Acceptance => "effective_from", _ => "start_time" };
    public static DateTimeOffset? OccurredAt(string kind, ShipRecordContent c)
    {
        var text = Known(c, TimeField(kind)!);
        return Time(text, out var at) ? at : Day(text, out var day) ? new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) : null;
    }
    public static DateOnly? Until(ShipRecordContent c) => Day(Known(c, "effective_to") ?? Known(c, "valid_to"), out var day) ? day : null;

    // The values the shared link readers need. A person on board is judged for the day of the record; a plan for later is judged for today.
    public static Dictionary<string, DailyValue> Values(string kind, ShipRecordContent c, DateTimeOffset now)
    {
        var values = c.Fields.Where(f => Schema(kind).Any(s => s.Key == f.Key && s.Type == Reference)).ToDictionary(f => f.Key, f => new DailyValue(f.Value.State, f.Value.Value));
        if (OccurredAt(kind, c) is { } at) values["log_date"] = new("Known", (at > now ? now : at).UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        return values;
    }
    public const string TankField = "tank_id";
    public static string[] ReferenceFields(string kind) => [.. Schema(kind).Where(f => f.Type == Reference).Select(f => f.Key), .. HasAmounts(kind) ? new[] { TankField } : []];

    // One chain per vessel and book: every entry names the entry before it, so a changed or removed page is noticed.
    public static string EntryHash(string? previous, string kind, long sequence, string entryKind, Guid record, long revision, string contentHash) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('|', "poseidon.ship-record.entry.v1", previous ?? "-", kind, sequence.ToString(CultureInfo.InvariantCulture), entryKind, record.ToString("D"), revision.ToString(CultureInfo.InvariantCulture), contentHash))));

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { PropertyNameCaseInsensitive = false, MaxDepth = 8, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    public static string Write(ShipRecordContent c) => JsonSerializer.Serialize(new ShipRecordContent(new(c.Fields.OrderBy(f => f.Key, StringComparer.Ordinal).ToDictionary(f => f.Key, f => f.Value)), c.Amounts), Json);
    public static ShipRecordContent Read(string json) => JsonSerializer.Deserialize<ShipRecordContent>(json, Json) ?? throw new InvalidDataException("Invalid ship record.");
}
