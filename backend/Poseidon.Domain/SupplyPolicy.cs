using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Poseidon.Domain;

// NP-12 purchasing and stock: the pure rules of quantities, money, suppliers, stock locations and the stock ledger.
// Quantities, prices and rates cross the API as plain decimal text ("12.5"), never as a floating point number.
public static partial class SupplyAmounts
{
    public const int QuantityScale = 3, PriceScale = 4, RateScale = 8, TotalScale = 7;
    private static bool Read(string? text, Regex shape, out decimal value)
    {
        value = 0;
        return text != null && shape.IsMatch(text) && decimal.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    }
    public static bool Quantity(string? text, out decimal value) => Read(text, QuantityShape(), out value);
    public static bool Positive(string? text, out decimal value) => Quantity(text, out value) && value > 0;
    // An adjustment says with its sign whether stock is added or taken away; nothing to change is no adjustment.
    public static bool Signed(string? text, out decimal value) => Read(text, SignedShape(), out value) && value != 0;
    public static bool Price(string? text, out decimal value) => Read(text, PriceShape(), out value);
    public static bool Limit(string? text, out decimal value) => Read(text, LimitShape(), out value) && value > 0;
    public static bool Rate(string? text, out decimal value) => Read(text, RateShape(), out value) && value > 0;
    public static bool Percent(string? text, out decimal value) => Read(text, PercentShape(), out value) && value <= 100;
    public static string Text(decimal value) => value.ToString("0.############", CultureInfo.InvariantCulture);
    public static string? Text(decimal? value) => value is { } v ? Text(v) : null;

    [GeneratedRegex(@"^[0-9]{1,7}(\.[0-9]{1,3})?\z", RegexOptions.CultureInvariant)] private static partial Regex QuantityShape();
    [GeneratedRegex(@"^-?[0-9]{1,7}(\.[0-9]{1,3})?\z", RegexOptions.CultureInvariant)] private static partial Regex SignedShape();
    [GeneratedRegex(@"^[0-9]{1,9}(\.[0-9]{1,4})?\z", RegexOptions.CultureInvariant)] private static partial Regex PriceShape();
    [GeneratedRegex(@"^[0-9]{1,15}(\.[0-9]{1,4})?\z", RegexOptions.CultureInvariant)] private static partial Regex LimitShape();
    [GeneratedRegex(@"^[0-9]{1,9}(\.[0-9]{1,8})?\z", RegexOptions.CultureInvariant)] private static partial Regex RateShape();
    [GeneratedRegex(@"^[0-9]{1,3}(\.[0-9]{1,2})?\z", RegexOptions.CultureInvariant)] private static partial Regex PercentShape();
}

// ISO 4217 alphabetic codes in use for trade. Funds, test and metal codes are no currency of a quotation and are left out.
public static class IsoCurrency
{
    public static readonly string[] Codes = ("AED AFN ALL AMD AOA ARS AUD AWG AZN BAM BBD BDT BHD BIF BMD BND BOB BRL BSD BTN BWP BYN BZD CAD CDF CHF CLP CNY COP CRC CUP CVE CZK DJF DKK DOP DZD " +
        "EGP ERN ETB EUR FJD FKP GBP GEL GHS GIP GMD GNF GTQ GYD HKD HNL HTG HUF IDR ILS INR IQD IRR ISK JMD JOD JPY KES KGS KHR KMF KPW KRW KWD KYD KZT LAK LBP LKR LRD LSL LYD MAD MDL MGA MKD MMK MNT " +
        "MOP MRU MUR MVR MWK MXN MYR MZN NAD NGN NIO NOK NPR NZD OMR PAB PEN PGK PHP PKR PLN PYG QAR RON RSD RUB RWF SAR SBD SCR SDG SEK SGD SHP SLE SOS SRD SSP STN SVC SYP SZL THB TJS TMT TND TOP TRY " +
        "TTD TWD TZS UAH UGX USD UYU UZS VES VND VUV WST XAF XCD XCG XOF XPF YER ZAR ZMW ZWG").Split(' ');
    private static readonly FrozenSet<string> Known = Codes.ToFrozenSet(StringComparer.Ordinal);
    public static bool IsCode(string? code) => code != null && Known.Contains(code);
    // ISO 4217 minor units that are not two digits.
    private static readonly FrozenSet<string> Whole = "BIF CLP DJF GNF ISK JPY KMF KRW PYG RWF UGX VND VUV XAF XOF XPF".Split(' ').ToFrozenSet(StringComparer.Ordinal),
        Thousandths = "BHD IQD JOD KWD LYD OMR TND".Split(' ').ToFrozenSet(StringComparer.Ordinal);
    public static int MinorUnits(string code) => Whole.Contains(code) ? 0 : Thousandths.Contains(code) ? 3 : 2;
}

// An amount never travels without its currency and two currencies are never added to each other.
public readonly record struct Money(decimal Amount, string Currency)
{
    public static Money operator +(Money left, Money right) => left.Currency == right.Currency ? new(left.Amount + right.Amount, left.Currency)
        : throw new InvalidOperationException("Amounts of different currencies are never added.");
    // The one rounding rule: quantity times unit price of a line is rounded to the minor unit of its currency, half away from zero. A total adds the
    // rounded lines, and an amount that was converted is rounded once after the conversion. A unit price itself is never rounded.
    public Money Rounded() => new(decimal.Round(Amount, IsoCurrency.MinorUnits(Currency), MidpointRounding.AwayFromZero), Currency);
    // One total per currency, in the order of the code.
    public static Money[] Totals(IEnumerable<Money> amounts) =>
        [.. amounts.GroupBy(m => m.Currency, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Aggregate((a, b) => a + b))];
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SupplierContact([property: JsonRequired] string Name, string? Role, string? Email, string? Phone)
{ public override string ToString() => nameof(SupplierContact); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SupplierContent([property: JsonRequired] string Code, [property: JsonRequired] string Name, string? Currency,
    [property: JsonRequired] string[] Categories, [property: JsonRequired] SupplierContact[] Contacts, string? Notes)
{ public override string ToString() => nameof(SupplierContent); }

public static partial class SupplierPolicy
{
    public const string Active = "Active", Inactive = "Inactive";
    public static readonly string[] Statuses = [Active, Inactive];
    public const string WritePermission = "supplier.write";
    public const int MaxCategories = 10, MaxContacts = 20;
    public static bool IsCode(string? code) => code != null && CodeShape().IsMatch(code);
    private static bool Short(string? value, int max) => value == null || value.Length <= max && RiskPolicy.TextShort(value);

    public static Dictionary<string, string[]> Validate(SupplierContent s)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (!IsCode(s.Code)) errors["code"] = ["invalid_code"];
        if (!RiskPolicy.TextShort(s.Name)) errors["name"] = ["required"];
        if (s.Currency != null && !IsoCurrency.IsCode(s.Currency)) errors["currency"] = ["invalid_currency"];
        if (s.Categories is not { Length: <= MaxCategories } || s.Categories.Any(x => x == null || !Short(x, 60)) || s.Categories.Distinct(StringComparer.OrdinalIgnoreCase).Count() != s.Categories.Length)
            errors["categories"] = ["invalid"];
        if (s.Notes != null && (s.Notes.Length > 1000 || !RiskPolicy.TextLong(s.Notes))) errors["notes"] = ["invalid"];
        if (s.Contacts is not { Length: <= MaxContacts }) errors["contacts"] = ["invalid"];
        else for (var i = 0; i < s.Contacts.Length; i++)
            if (s.Contacts[i] is not { } c || !RiskPolicy.TextShort(c.Name) || !Short(c.Role, 120) || !Short(c.Phone, 60) || c.Email != null && (c.Email.Length > 200 || !MailShape().IsMatch(c.Email)))
                errors[$"contacts[{i}]"] = ["invalid"];
        return errors;
    }
    // A supplier that is not used any more stops being offered; its orders and quotations keep naming it.
    public static string? StatusRefusal(string current, string? next, string? reason) => !Statuses.Contains(next) ? "invalid_request" :
        current == next ? "status_unchanged" : next == Inactive && !RiskPolicy.Reason(reason) ? "invalid_reason" : null;

    // The company list (SUPPLIER_LIST) holds free codes; one that does not fit the typed master is reported, never changed silently.
    public sealed record ListEntry(string Code, string Name);
    public static (ListEntry[] Add, string[] Known, string[] Refused) FromList(IEnumerable<RuleItem> items, IReadOnlySet<string> existing)
    {
        var add = new List<ListEntry>(); var known = new List<string>(); var refused = new List<string>();
        foreach (var item in items)
        {
            var code = item.Key.Trim().ToUpperInvariant();
            if (!IsCode(code) || !RiskPolicy.TextShort(item.Text) || add.Any(a => a.Code == code)) refused.Add(item.Key);
            else if (existing.Contains(code)) known.Add(item.Key);
            else add.Add(new(code, item.Text!.Trim()));
        }
        return ([.. add], [.. known], [.. refused]);
    }
    [GeneratedRegex(@"^[A-Z0-9][A-Z0-9_.-]{0,39}\z", RegexOptions.CultureInvariant)] private static partial Regex CodeShape();
    [GeneratedRegex(@"^[^\s@]+@[^\s@]+\.[^\s@]+\z", RegexOptions.CultureInvariant)] private static partial Regex MailShape();
}

public static class StockPolicy
{
    public const string ReadPermission = "stock.read", WritePermission = "stock.write";
    public const int MaxDepth = 6;
    public const string Receipt = "RECEIPT", Issue = "ISSUE", Transfer = "TRANSFER", TransferOut = "TRANSFER_OUT", TransferIn = "TRANSFER_IN", Adjustment = "ADJUSTMENT", Stocktake = "STOCKTAKE";
    public static readonly string[] MovementKinds = [Receipt, Issue, TransferOut, TransferIn, Adjustment, Stocktake];
    // What a person posts. Goods come in only through the receipt of an order; stock that was there before is counted.
    public static readonly string[] PostedKinds = [Issue, Transfer, Adjustment, Stocktake];
    public const string NoMovement = "NO_MOVEMENT", NotConfigured = "NOT_CONFIGURED", BelowMinimum = "BELOW_MINIMUM", AboveMaximum = "ABOVE_MAXIMUM", Within = "WITHIN_LIMITS";

    public sealed record Posting(decimal Delta, string? Refusal)
    { public static Posting No(string code) => new(0, code); }

    // balance null: nothing was ever recorded for this item here. That is unknown, so nothing can be taken from it.
    public static Posting Post(string kind, string? quantity, decimal? balance, string? reason)
    {
        if (reason != null && !RiskPolicy.Reason(reason)) return Posting.No("invalid_reason");
        decimal value;
        switch (kind)
        {
            case Issue or Transfer:
                if (!SupplyAmounts.Positive(quantity, out value)) return Posting.No("invalid_quantity");
                return balance is { } held && held >= value ? new(-value, null) : Posting.No("negative_stock");
            case Adjustment:
                if (!SupplyAmounts.Signed(quantity, out value)) return Posting.No("invalid_quantity");
                if (reason == null) return Posting.No("reason_required");
                return (balance ?? 0) + value < 0 ? Posting.No("negative_stock") : new(value, null);
            case Stocktake:
                if (!SupplyAmounts.Quantity(quantity, out value)) return Posting.No("invalid_quantity");
                // The first count opens the ledger; a later difference is explained.
                return balance is { } expected && expected != value && reason == null ? Posting.No("reason_required") : new(value - (balance ?? 0), null);
            default: return Posting.No("invalid_movement");
        }
    }
    public static string State(decimal? balance, decimal? minimum, decimal? maximum) => balance == null ? NoMovement :
        minimum == null && maximum == null ? NotConfigured : minimum is { } low && balance < low ? BelowMinimum : maximum is { } high && balance > high ? AboveMaximum : Within;

    public static Dictionary<string, string[]> Levels(string? minimum, string? maximum, out decimal? low, out decimal? high)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal); low = high = null;
        if (minimum != null) { if (SupplyAmounts.Quantity(minimum, out var v)) low = v; else errors["minimum"] = ["invalid_quantity"]; }
        if (maximum != null) { if (SupplyAmounts.Quantity(maximum, out var v)) high = v; else errors["maximum"] = ["invalid_quantity"]; }
        if (low != null && high != null && high < low) errors["maximum"] = ["maximum_below_minimum"];
        return errors;
    }

    public sealed record LocationNode(Guid Id, Guid? ParentId, Guid? VesselId, bool Active);
    // A location stays on its own vessel (or ashore), never under itself and never deeper than the limit.
    public static string? LocationRefusal(Guid id, Guid? vessel, Guid? parent, IReadOnlyDictionary<Guid, LocationNode> all)
    {
        if (parent is not { } first) return null;
        if (!all.TryGetValue(first, out var node) || node.VesselId != vessel) return "location_parent_unavailable";
        if (!node.Active) return "location_inactive";
        var above = 1;
        for (LocationNode? at = node; at != null; at = at.ParentId is { } up ? all.GetValueOrDefault(up) : null)
        {
            if (at.Id == id) return "location_cycle";
            if (++above > MaxDepth) return "location_too_deep";
        }
        return above + Height(id, all, 0) - 1 > MaxDepth ? "location_too_deep" : null;
    }
    private static int Height(Guid id, IReadOnlyDictionary<Guid, LocationNode> all, int guard) => guard > MaxDepth ? guard : 1 + all.Values.Where(n => n.ParentId == id).Select(n => Height(n.Id, all, guard + 1)).DefaultIfEmpty(0).Max();
}
