namespace Poseidon.Api.Tests;

// Credentials used by tests are generated at run time and never stored in the repository. The value satisfies the default
// identity policy (12+ characters, upper, lower, digit, symbol; no common word or sequence). Its random part is hexadecimal,
// so it cannot contain a 4+ letter word of a test login or display name outside a-f.
internal static class SyntheticSecret
{
    public static string New() => "Run-" + Guid.NewGuid().ToString("N") + "-Q7";
}
