using System.Globalization;

namespace Poseidon.Domain;

// UAT-QA-016 (29.12.2026): a tug job reads by a short, sequential number per tenant and year ("RMK-2026-0012"), never by a GUID.
// Scope: the tenant (the TugJobs tenant query filter and the unique (TenantId, JobNumber) index); companies of one tenant share it.
// The number is given once at creation inside the serializable save; a concurrent creation that took the same number fails as a
// serialization failure (40001) or on the unique index (23505), is answered 409 version_conflict and is retried by the client with
// the same idempotency key like any other write conflict; the retry takes the next free number.
public static class TugJobNumbers
{
    public const string Prefix = "RMK";

    public static string YearPrefix(int year) => string.Create(CultureInfo.InvariantCulture, $"{Prefix}-{year:0000}-");

    public static string Format(int year, int sequence)
    {
        if (year is < 1 or > 9999) throw new ArgumentOutOfRangeException(nameof(year));
        if (sequence < 1) throw new ArgumentOutOfRangeException(nameof(sequence));
        return string.Create(CultureInfo.InvariantCulture, $"{Prefix}-{year:0000}-{sequence:0000}");
    }

    /// <summary>The sequence of a number of the given year, or null for any other text (an older GUID number, another year).</summary>
    public static int? Sequence(string? number, int year)
    {
        var prefix = YearPrefix(year);
        if (number is null || !number.StartsWith(prefix, StringComparison.Ordinal)) return null;
        var digits = number[prefix.Length..];
        return digits.Length is >= 4 and <= 9 && digits.All(char.IsAsciiDigit) && int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : null;
    }

    /// <summary>The next free number of the year after every number already taken in the tenant.</summary>
    public static string Next(IEnumerable<string> taken, int year) =>
        Format(year, checked(taken.Select(x => Sequence(x, year)).Where(x => x.HasValue).Select(x => x!.Value).DefaultIfEmpty(0).Max() + 1));

    public const int MaxLength = 40;
    private const int ShortCodeMax = MaxLength - 9; // "RMK-SYN-" + code stays at most 39 characters

    /// <summary>The number of the one synthetic seed job of a vessel: "RMK-SYN-&lt;code&gt;". A code too long for the 40 characters is cut to
    /// 22 characters and followed by "-" and the first 9 hex digits of the vessel id, so two long codes with one beginning never meet;
    /// the cut form is always exactly 40 characters and a short form at most 39, so the two forms never meet either. The migration
    /// 20261228225315_TugHumanJobNumbers applies the same rule in SQL.</summary>
    public static string Synthetic(string code, Guid vessel)
    {
        ArgumentException.ThrowIfNullOrEmpty(code);
        return code.Length <= ShortCodeMax ? $"{Prefix}-SYN-{code}" : $"{Prefix}-SYN-{code[..22]}-{vessel.ToString("N")[..9]}";
    }
}
