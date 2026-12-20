namespace Poseidon.Domain;

// One book record as the balance reads it: the verified version, or the submitted one still waiting for its verification (Verified false).
public sealed record WasteEntry(Guid RecordId, string Kind, string? Operation, string? Route, DateTimeOffset OccurredAt, bool Verified, ShipAmount[] Amounts);
public sealed record WasteQuantity(string State, string? Quantity, string? Unit, string[] Reasons)
{
    public static WasteQuantity Gap(params string[] reasons) => new(EmissionCalculations.Unknown, null, null, [.. reasons.Distinct().Order(StringComparer.Ordinal)]);
}
// The balance of one sludge tank between two retention soundings of the Oil Record Book Part I, code C 11.1.
public sealed record WasteTankBalance(string TankId, WasteQuantity Opening, WasteQuantity Closing, WasteQuantity Landed, WasteQuantity Incinerated, WasteQuantity Transferred,
    WasteQuantity Discharged, WasteQuantity Other, WasteQuantity Generated, bool Verified, Guid[] Records);
// One cell of the environmental performance view: what was generated, landed, incinerated or discharged of a stream in the period, with its records.
public sealed record WasteEpiRow(string Stream, string Measure, WasteQuantity Quantity, bool Verified, Guid[] Records);
public sealed record WasteBalance(DateTimeOffset From, DateTimeOffset To, WasteTankBalance[] Tanks, WasteEpiRow[] Epi, int Pending, WasteSoundingGap[] SoundingGaps);
// QA (NP-05): the tank whose sounding is missing at the start (OPENING) or the end (CLOSING) of the period, so the crew knows which one to record.
public sealed record WasteSoundingGap(string TankId, string[] Missing);

// NP-05. Sludge and waste balance from the record books (62.02 §4-5; MARPOL Annex I Oil Record Book Part I codes C and D, Annex V Garbage Record Book,
// MEPC.277(70)). Nothing is estimated: a quantity that is missing or disputed, a record without a route, mixed units or a tank without a sounding at both
// ends make the figure UNKNOWN. Units are never converted (no density is known), so every figure is in the one unit of its records.
public static class WasteBalancePolicy
{
    public const string Retention = "SLUDGE_RETENTION", Collection = "SLUDGE_COLLECTION", Disposal = "SLUDGE_DISPOSAL", OilyWater = "OILY_WATER_DISCHARGE", Transfer = "OIL_TRANSFER", Accident = "ACCIDENTAL_RELEASE";
    public const string Shore = "RECEPTION_FACILITY", TankTransfer = "TANK_TRANSFER", Incinerator = "INCINERATOR", OtherRoute = "OTHER";
    public static readonly string[] Routes = [Shore, TankTransfer, Incinerator, OtherRoute];
    public const string Generated = "GENERATED", Landed = "LANDED", Incinerated = "INCINERATED", Discharged = "DISCHARGED", Unclassified = "UNCLASSIFIED";
    public static readonly string[] Measures = [Generated, Landed, Incinerated, Discharged, Unclassified];
    public const string OilStream = "OIL_RESIDUE", SewageStream = "SEWAGE", GarbagePrefix = "GARBAGE:";
    private static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

    private static bool Number(ShipAmount a, out decimal q) { q = 0; return a.Quality is not (ShipRecordPolicy.Missing or ShipRecordPolicy.Disputed) && ShipRecordPolicy.Decimal(a.Quantity, out q); }
    private static string Text(decimal v) => v.ToString("0.######", Inv);
    private static string? Tank(ShipAmount a) => a.TankId?.Split('@')[0];

    // The sum of amounts of one unit; UNKNOWN as soon as one is missing or disputed or the units differ. No amounts: a known zero without a unit.
    public static WasteQuantity Sum(IEnumerable<ShipAmount> amounts)
    {
        var all = amounts.ToArray(); if (all.Length == 0) return new(EmissionCalculations.Known, "0", null, []);
        var reasons = new List<string>(); decimal sum = 0;
        foreach (var a in all) if (Number(a, out var q)) sum += q; else reasons.Add(a.Quality == ShipRecordPolicy.Disputed ? "DISPUTED_PART" : "MISSING_PART");
        if (all.Select(a => a.Unit).Distinct().Count() > 1 || all.Any(a => a.Unit == null)) reasons.Add("MIXED_UNITS");
        return reasons.Count > 0 ? WasteQuantity.Gap([.. reasons]) : new(EmissionCalculations.Known, Text(sum), all[0].Unit, []);
    }
    private static WasteQuantity Combine(WasteQuantity[] parts, decimal[] signs)
    {
        var reasons = parts.SelectMany(p => p.Reasons).ToList();
        if (parts.Select(p => p.Unit).OfType<string>().Distinct().Count() > 1) reasons.Add("MIXED_UNITS");
        if (reasons.Count > 0) return WasteQuantity.Gap([.. reasons]);
        decimal sum = 0; for (var i = 0; i < parts.Length; i++) sum += decimal.Parse(parts[i].Quantity!, Inv) * signs[i];
        return new(EmissionCalculations.Known, Text(sum), parts.Select(p => p.Unit).FirstOrDefault(u => u != null), []);
    }

    public static WasteBalance Balance(IReadOnlyCollection<WasteEntry> entries, DateTimeOffset from, DateTimeOffset to, int pending)
    {
        var inPeriod = entries.Where(e => e.OccurredAt > from && e.OccurredAt <= to).ToArray();
        var oil = inPeriod.Where(e => e.Kind == ShipRecordPolicy.OilOne).ToArray();
        // ---- Tanks of Part I.
        var tanks = new List<WasteTankBalance>();
        var tankIds = entries.Where(e => e.Kind == ShipRecordPolicy.OilOne && e.Operation is Retention or Collection or Disposal or OilyWater or Transfer)
            .SelectMany(e => e.Amounts).Select(Tank).OfType<string>().Distinct().Order(StringComparer.Ordinal).ToArray();
        foreach (var tank in tankIds)
        {
            WasteQuantity Sounding(DateTimeOffset at)
            {
                var last = entries.Where(e => e.Kind == ShipRecordPolicy.OilOne && e.Operation == Retention && e.OccurredAt <= at && e.Amounts.Any(a => Tank(a) == tank)).MaxBy(e => e.OccurredAt);
                return last == null ? WasteQuantity.Gap("NO_RETENTION_RECORD") : Sum(last.Amounts.Where(a => Tank(a) == tank));
            }
            IEnumerable<ShipAmount> Of(Func<WasteEntry, bool> which) => oil.Where(which).SelectMany(e => e.Amounts.Where(a => Tank(a) == tank));
            var opening = Sounding(from); var closing = Sounding(to);
            var landed = Sum(Of(e => e.Operation == Disposal && e.Route == Shore)); var burnt = Sum(Of(e => e.Operation == Disposal && e.Route == Incinerator));
            var moved = Sum(Of(e => e.Operation == Disposal && e.Route == TankTransfer)); var discharged = Sum(Of(e => e.Operation is OilyWater or Accident));
            var other = Sum(Of(e => e.Operation == Disposal && e.Route is null or OtherRoute));
            // Generated = closing − opening + everything that left the tank. Collections into the tank are part of what was generated.
            var generated = Combine([closing, opening, landed, burnt, moved, discharged, other], [1, -1, 1, 1, 1, 1, 1]);
            if (Of(e => e.Operation == Transfer).Any()) generated = WasteQuantity.Gap([.. generated.Reasons, "TRANSFER_DIRECTION_UNKNOWN"]);
            if (Of(e => e.Operation == Disposal && e.Route is null or OtherRoute).Any()) generated = WasteQuantity.Gap([.. generated.Reasons, "ROUTE_UNKNOWN"]);
            var used = oil.Where(e => e.Amounts.Any(a => Tank(a) == tank)).ToArray();
            tanks.Add(new(tank, opening, closing, landed, burnt, moved, discharged, other, generated, used.All(e => e.Verified), [.. used.Select(e => e.RecordId).Distinct()]));
        }
        // ---- Environmental performance view.
        var epi = new List<WasteEpiRow>();
        void Cell(string stream, string measure, WasteEntry[] records, Func<WasteEntry, IEnumerable<ShipAmount>> amounts) =>
            epi.Add(new(stream, measure, Sum(records.SelectMany(amounts)), records.All(e => e.Verified), [.. records.Select(e => e.RecordId).Distinct()]));
        // A transfer between two tanks leaves one and fills the other; the vessel total counts it once as generated.
        var vesselGenerated = tanks.Count == 0 ? WasteQuantity.Gap("NO_RETENTION_RECORD")
            : Combine([.. tanks.Select(t => t.Generated), .. tanks.Select(t => t.Transferred)], [.. tanks.Select(_ => 1m), .. tanks.Select(_ => -1m)]);
        epi.Add(new(OilStream, Generated, vesselGenerated, tanks.All(t => t.Verified), [.. tanks.SelectMany(t => t.Records).Distinct()]));
        Cell(OilStream, Landed, [.. oil.Where(e => e.Operation == Disposal && e.Route == Shore)], e => e.Amounts);
        Cell(OilStream, Incinerated, [.. oil.Where(e => e.Operation == Disposal && e.Route == Incinerator)], e => e.Amounts);
        Cell(OilStream, Discharged, [.. inPeriod.Where(e => e.Kind is ShipRecordPolicy.OilOne or ShipRecordPolicy.OilTwo && e.Operation is OilyWater or Accident)], e => e.Amounts);
        Cell(OilStream, Unclassified, [.. oil.Where(e => e.Operation == Disposal && e.Route is null or OtherRoute)], e => e.Amounts);
        var garbage = inPeriod.Where(e => e.Kind == ShipRecordPolicy.Garbage).ToArray();
        foreach (var category in garbage.SelectMany(e => e.Amounts).Select(a => (a.Name ?? "UNNAMED").ToUpperInvariant()).Distinct().Order(StringComparer.Ordinal))
        {
            var stream = GarbagePrefix + category; IEnumerable<ShipAmount> Named(WasteEntry e) => e.Amounts.Where(a => (a.Name ?? "UNNAMED").ToUpperInvariant() == category);
            var with = garbage.Where(e => Named(e).Any()).ToArray();
            // MEPC.277(70) records what leaves the ship, not what is produced on board.
            epi.Add(new(stream, Generated, WasteQuantity.Gap("NO_RETENTION_RECORDS"), false, []));
            Cell(stream, Landed, [.. with.Where(e => e.Operation == "GARBAGE_HANDOVER")], Named);
            Cell(stream, Incinerated, [.. with.Where(e => e.Operation == "INCINERATION")], Named);
            Cell(stream, Discharged, [.. with.Where(e => e.Operation is "GARBAGE_DISCHARGE" or Accident)], Named);
        }
        Cell(SewageStream, Discharged, [.. inPeriod.Where(e => e.Kind == ShipRecordPolicy.Other && e.Operation == "SEWAGE_DISCHARGE")], e => e.Amounts);
        WasteSoundingGap[] soundings = [.. tanks.Select(t => new WasteSoundingGap(t.TankId, [.. new[] { ("OPENING", t.Opening), ("CLOSING", t.Closing) }.Where(x => x.Item2.Reasons.Contains("NO_RETENTION_RECORD")).Select(x => x.Item1)]))
            .Where(g => g.Missing.Length > 0)];
        return new(from, to, [.. tanks], [.. epi], pending, soundings);
    }
}
