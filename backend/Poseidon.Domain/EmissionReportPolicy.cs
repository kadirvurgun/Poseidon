using System.Text.Json.Serialization;

namespace Poseidon.Domain;

// NP-05. One fuel report of a vessel: a voyage leg or a port stay with its distance, cargo, EU scope and the fuel burnt by type. It is the one input the
// CII, EEOI, EU ETS and FuelEU figures read. A value nobody knows is Unknown with a reason, never a zero; zero is a value somebody stated.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EmissionValue([property: JsonRequired] string State, decimal? Value, string? Reason)
{ public override string ToString() => nameof(EmissionValue); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EmissionFuelUse([property: JsonRequired] string Fuel, [property: JsonRequired] string State, decimal? Mass, string? Reason)
{ public override string ToString() => nameof(EmissionFuelUse); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EmissionReportContent(DateTimeOffset? StartAt, DateTimeOffset? EndAt, string? Scope, string? ScopeReason, string? FromPort, string? ToPort,
    EmissionValue? Distance, EmissionValue? Cargo, [property: JsonRequired] EmissionFuelUse[] Fuels, [property: JsonRequired] Guid[] Records, string? Note)
{
    public static readonly EmissionReportContent Empty = new(null, null, null, null, null, null, null, null, [], [], null);
    // UAT QA-005: a report names at least its period (start or end) or a port; see RecordIdentity.
    public bool Identifies() => StartAt != null || EndAt != null || RecordIdentity.Text(FromPort) || RecordIdentity.Text(ToPort);
    public override string ToString() => nameof(EmissionReportContent);
}

public static class EmissionReportPolicy
{
    public const string ReadPermission = "operations.record.read", WritePermission = "operations.record.write", VerifyPermission = "operations.record.verify";
    public const string Draft = "DRAFT", Submitted = "SUBMITTED", Verified = "VERIFIED", Returned = "RETURNED", Withdrawn = "WITHDRAWN";
    public static readonly string[] States = [Draft, Submitted, Verified, Returned, Withdrawn];
    public const string Submit = "SUBMIT", Recall = "RECALL", Verify = "VERIFY", Return = "RETURN", Reopen = "REOPEN", Withdraw = "WITHDRAW";
    public static readonly string[] Steps = [Submit, Recall, Verify, Return, Reopen, Withdraw];
    public static readonly string[] Actions = ["CREATE", "SAVE", .. Steps];
    public static readonly string[] AuthorActions = ["CREATE", "SAVE", Submit, Recall];
    public static bool NeedsReason(string step) => step is Return or Reopen or Withdraw;
    // Who takes the step: the writer of the vessel (author steps) or a verifier who never wrote the report.
    public static bool ByVerifier(string step) => step is Verify or Return or Reopen;
    // The reports the figures count. A draft or a returned report is still being written; it leaves a gap in the coverage.
    public static readonly string[] Counted = [Submitted, Verified];

    // MRV voyage categories (Regulation (EU) 2015/757 as amended, Art. 2 and 3; Directive 2003/87/EC Art. 3ga; Regulation (EU) 2023/1805 Art. 2).
    public const string IntraEu = "INTRA_EU_VOYAGE", ExtraEu = "EXTRA_EU_VOYAGE", EuBerth = "EU_BERTH", NonEu = "NON_EU", UnknownScope = "UNKNOWN";
    public static readonly string[] Scopes = [IntraEu, ExtraEu, EuBerth, NonEu, UnknownScope];
    public const string Known = "Known", Unknown = "Unknown";
    public const int MaxFuels = 9, MaxRecords = 20, MaxText = 200, MaxNote = 4000;

    public static string? Next(string state, string step) => (state, step) switch
    {
        (Draft or Returned, Submit) => Submitted,
        (Submitted, Recall) => Draft,
        (Submitted, Verify) => Verified,
        (Submitted, Return) => Returned,
        (Verified, Reopen) => Returned,
        (Draft or Returned, Withdraw) => Withdrawn,
        _ => null
    };
    public static bool Editable(string state) => state is Draft or Returned;

    private static bool Line(string? s, int max) => s is { Length: > 0 } && s.Length <= max && s == s.Trim() && !s.Any(char.IsControl);
    private static bool Lines(string? s, int max) => s is { Length: > 0 } && s.Length <= max && s.Trim().Length > 0 && !s.Any(ch => char.IsControl(ch) && ch is not ('\n' or '\r' or '\t'));
    private static bool Amount(decimal v, decimal max) => v >= 0 && v <= max && decimal.Round(v, 6) == v;
    private static bool ValidValue(EmissionValue? v, decimal max) => v == null || v.State == Known && v.Value is { } x && Amount(x, max) && v.Reason == null ||
        v.State == Unknown && v.Value == null && (v.Reason == null || Lines(v.Reason, 1000));

    // A draft may have gaps; what it says has to be readable. Returns the fields to check.
    public static string[] Invalid(EmissionReportContent? c, DateTimeOffset now)
    {
        if (c is not { Fuels: not null, Records: not null }) return ["content"];
        var bad = new SortedSet<string>(StringComparer.Ordinal);
        if (c.StartAt is { } s && (s.Offset != TimeSpan.Zero || s.Year < 2018 || s > now.AddMinutes(5))) bad.Add("startAt");
        if (c.EndAt is { } e && (e.Offset != TimeSpan.Zero || e.Year < 2018 || e > now.AddMinutes(5) || c.StartAt is { } s2 && e <= s2)) bad.Add("endAt");
        if (c.Scope != null && !Scopes.Contains(c.Scope) || c.ScopeReason != null && (c.Scope != UnknownScope || !Lines(c.ScopeReason, 1000))) bad.Add("scope");
        if (c.FromPort != null && !Line(c.FromPort, MaxText)) bad.Add("fromPort");
        if (c.ToPort != null && !Line(c.ToPort, MaxText)) bad.Add("toPort");
        if (!ValidValue(c.Distance, 100_000m)) bad.Add("distance");
        if (!ValidValue(c.Cargo, 1_000_000m)) bad.Add("cargo");
        if (c.Fuels.Length > MaxFuels || c.Fuels.Any(f => f == null || !EmissionFactorPolicy.Fuels.Contains(f.Fuel) || !ValidValue(new(f.State, f.Mass, f.Reason), 100_000m)) ||
            c.Fuels.Select(f => f?.Fuel).Distinct().Count() != c.Fuels.Length) bad.Add("fuels");
        if (c.Records.Length > MaxRecords || c.Records.Any(r => r == Guid.Empty) || c.Records.Distinct().Count() != c.Records.Length) bad.Add("records");
        if (c.Note != null && !Lines(c.Note, MaxNote)) bad.Add("note");
        return [.. bad];
    }

    // What a submission still needs (POL-DEFAULT-01): a value, or for an unknown value the reason why nobody knows it.
    public static string[] Missing(EmissionReportContent c)
    {
        var missing = new List<string>();
        if (c.StartAt == null) missing.Add("startAt");
        if (c.EndAt == null) missing.Add("endAt");
        if (c.Scope == null || c.Scope == UnknownScope && c.ScopeReason == null) missing.Add("scope");
        if (!Answered(c.Distance)) missing.Add("distance");
        if (!Answered(c.Cargo)) missing.Add("cargo");
        if (c.Fuels.Length == 0 || c.Fuels.Any(f => f.State == Unknown && f.Reason == null)) missing.Add("fuels");
        // A report belongs to one calendar year (UTC): a leg over midnight of 31 December is split by the crew.
        if (c.StartAt is { } s && c.EndAt is { } e && e > new DateTimeOffset(s.Year + 1, 1, 1, 0, 0, 0, TimeSpan.Zero)) missing.Add("year_boundary");
        return [.. missing];
    }
    private static bool Answered(EmissionValue? v) => v is { State: Known } || v is { State: Unknown, Reason: not null };

    // The part of the content the figures read. Unknown stays null.
    public static EmissionLeg Leg(Guid id, string state, EmissionReportContent c) => new(id, state == Verified, c.StartAt!.Value, c.EndAt!.Value, c.Scope == UnknownScope ? null : c.Scope,
        c.Distance?.State == Known ? c.Distance.Value : null, c.Cargo?.State == Known ? c.Cargo.Value : null,
        [.. c.Fuels.Select(f => new EmissionFuelMass(f.Fuel, f.State == Known ? f.Mass : null))]);

    // The counted reports of one year from 1 January 00:00 UTC on: where they leave a gap, and how far they reach without one.
    // QA (NP-05): the uncovered tail counts too. In a finished year a tail up to 31 December is a gap like any other; in the current year the time after
    // the last report up to now is the open TAIL of year-to-date figures (Finished false), and the figures are provisional.
    public sealed record Coverage(DateTimeOffset From, DateTimeOffset? CoveredUntil, bool FullYear, (DateTimeOffset From, DateTimeOffset To)[] Gaps, bool Finished, (DateTimeOffset From, DateTimeOffset To)? Tail);
    public static Coverage Covered(int year, IReadOnlyCollection<EmissionLeg> legs, DateTimeOffset now)
    {
        var from = new DateTimeOffset(year, 1, 1, 0, 0, 0, TimeSpan.Zero); var end = from.AddYears(1); var finished = now >= end; var limit = finished ? end : now;
        var gaps = new List<(DateTimeOffset, DateTimeOffset)>(); var at = from; DateTimeOffset? reached = null;
        foreach (var l in legs.Where(l => l.EndAt > from && l.StartAt < end).OrderBy(l => l.StartAt))
        {
            var start = l.StartAt < from ? from : l.StartAt;
            if (start > at) gaps.Add((at, start));
            if (l.EndAt > at) at = l.EndAt > end ? end : l.EndAt;
            reached = at;
        }
        (DateTimeOffset, DateTimeOffset)? tail = null;
        if (at < limit) { if (finished) gaps.Add((at, end)); else tail = (at, now); }
        return new(from, reached, reached >= end, [.. gaps], finished, tail);
    }
}
