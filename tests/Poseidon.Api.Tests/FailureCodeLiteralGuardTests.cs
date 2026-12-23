using System.Text.RegularExpressions;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// NP-01/02 safety QA8, finding 3: a find/replace turned the error code "control_retired" into "controlAuthorsretired" (an identifier spliced into a string literal).
// Every literal code an API endpoint answers with through Fail(h, status, "code") is a lower-case snake_case word that the security audit knows.
[Trait("Requirement", "NP-01")]
[Trait("Requirement", "NP-02")]
public sealed class FailureCodeLiteralGuardTests
{
    private static readonly Regex Literal = new(@"Fail\(h, \d{3}, ""(?<code>[^""]+)""", RegexOptions.CultureInvariant);
    private static readonly Regex Snake = new(@"^[a-z0-9]+(_[a-z0-9]+)*$", RegexOptions.CultureInvariant);

    private static string ApiDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Poseidon.slnx"))) dir = dir.Parent;
        return Path.Combine(dir?.FullName ?? throw new DirectoryNotFoundException("Poseidon.slnx"), "backend", "Poseidon.Api");
    }

    [Fact]
    public void Every_literal_failure_code_is_snake_case_and_known_to_the_security_audit()
    {
        var found = Directory.EnumerateFiles(ApiDirectory(), "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .SelectMany(p => Literal.Matches(File.ReadAllText(p)).Select(m => (File: Path.GetFileName(p), Code: m.Groups["code"].Value))).ToArray();
        Assert.NotEmpty(found);
        Assert.Empty(found.Where(f => !Snake.IsMatch(f.Code) || !SecurityEventCodes.Results.Contains(f.Code)).Select(f => $"{f.File}: {f.Code}"));
    }

    [Fact]
    public void A_retired_control_answers_control_retired_at_evidence_verification()
    {
        var text = File.ReadAllText(Path.Combine(ApiDirectory(), "HumanReviewEndpoints.cs"));
        Assert.Contains("if (cmd.State == \"VERIFIED\" && ch.ControlState == \"RETIRED\") return await Fail(h, 409, \"control_retired\");", text);
        Assert.DoesNotContain("controlAuthors\"", text);
        Assert.DoesNotMatch(@"""controlAuthors[a-z_]+""", text);
    }
}
