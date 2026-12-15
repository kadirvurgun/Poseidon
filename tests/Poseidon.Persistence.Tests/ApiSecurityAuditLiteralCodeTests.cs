using System.Text.RegularExpressions;
using Xunit;

namespace Poseidon.Persistence.Tests;

// Every security event append is checked by SecurityEventCodes.Allows; an unregistered
// (action, result) pair throws at runtime, turning the intended response (for example the
// WorkspaceRead 503 context_unavailable) into an audit-store failure. This guards every
// direct literal pair written by the API layer.
[Trait("Category", "Unit")]
public sealed partial class ApiSecurityAuditLiteralCodeTests
{
    [Fact]
    public void Workspace_context_unavailable_audit_result_is_registered() =>
        Assert.True(SecurityEventCodes.Allows("WorkspaceRead", "Unavailable"));

    [Fact]
    public void Every_literal_action_result_pair_written_by_the_api_is_registered()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "Poseidon.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var scanned = 0;
        var unregistered = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root.FullName, "backend", "Poseidon.Api"), "*.cs"))
        {
            foreach (Match match in LiteralPair().Matches(File.ReadAllText(file)))
            {
                scanned++;
                var action = match.Groups["action"].Value;
                var result = match.Groups["result"].Value;
                if (!SecurityEventCodes.Allows(action, result)) unregistered.Add($"{Path.GetFileName(file)}: {action}/{result}");
            }
        }
        Assert.True(scanned > 100, $"Scanner matched only {scanned} literal pairs.");
        Assert.Empty(unregistered);
    }

    // A refused business command is audited with its own code before the problem is returned (HrEndpoints.Run and the
    // same pipelines). CI run 47216404673: unregistered hr_department_* codes turned 409 answers into audit failures.
    [Fact]
    public void Every_literal_command_refusal_code_is_registered()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "Poseidon.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var codes = Directory.EnumerateFiles(Path.Combine(root.FullName, "backend", "Poseidon.Api"), "*.cs")
            .SelectMany(file => Refusal().Matches(File.ReadAllText(file)))
            .SelectMany(match => match.Groups["code"].Captures.Select(c => c.Value)).Distinct().Order().ToArray();
        Assert.True(codes.Length > 20, $"Scanner matched only {codes.Length} refusal codes.");
        Assert.Contains("hr_department_cycle", codes);
        Assert.All(codes, code => Assert.True(SecurityEventCodes.Results.Contains(code), $"Unregistered refusal code: {code}"));
    }

    // QA 13.12.2026 (MD-01): a local `Fail(status, "code")` helper that audits the code turned an unregistered
    // duplicate_imo 409 into a 503. Scan endpoint files whose local Fail helper writes the security audit.
    [Fact]
    public void Every_code_passed_to_an_audited_local_fail_helper_is_registered()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "Poseidon.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var unregistered = new List<string>();
        var scanned = 0;
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root.FullName, "backend", "Poseidon.Api"), "*.cs"))
        {
            var text = File.ReadAllText(file);
            if (!AuditedLocalFail().IsMatch(text)) continue;
            foreach (Match match in LocalFailCall().Matches(text))
            {
                scanned++;
                if (!SecurityEventCodes.Results.Contains(match.Groups["code"].Value)) unregistered.Add($"{Path.GetFileName(file)}: {match.Groups["code"].Value}");
            }
        }
        Assert.True(scanned > 5, $"Scanner matched only {scanned} local Fail calls.");
        Assert.Empty(unregistered);
    }

    [GeneratedRegex("""Task<IResult> Fail\(int \w+, string (?<p>\w+)[^)]*\)\s*\{\s*await [\w.]+\.(?:Try)?WriteAsync\([^;]*\k<p>""")]
    private static partial Regex AuditedLocalFail();

    [GeneratedRegex("""(?<![\w.])Fail\(\s*\d{3}\s*,\s*"(?<code>[a-z]+(?:_[a-z]+)*)(?=")""")]
    private static partial Regex LocalFailCall();

    // The endpoint passes these codes on through a variable, so the API scan above cannot see them.
    [Fact]
    public void Every_refusal_code_returned_by_a_domain_policy_is_registered()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "Poseidon.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var codes = new HashSet<(string Method, string Code)>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root.FullName, "backend", "Poseidon.Domain"), "*.cs"))
            foreach (Match method in PolicyRefusal().Matches(File.ReadAllText(file).ReplaceLineEndings("\n")))
                foreach (Match code in ReturnedCode().Matches(method.Groups["body"].Value))
                    codes.Add(($"{Path.GetFileName(file)}: {method.Groups["name"].Value}", code.Groups["code"].Value));
        Assert.True(codes.Count > 20, $"Scanner matched only {codes.Count} policy refusal codes.");
        Assert.Contains(codes, c => c.Code == "hr_department_parent_inactive");
        Assert.Contains(codes, c => c.Code == "hr_effective_in_future");
        Assert.All(codes, c => Assert.True(SecurityEventCodes.Results.Contains(c.Code), $"Unregistered refusal code: {c.Method}/{c.Code}"));
    }

    // Block body up to the closing brace at member indentation, or an expression body up to its semicolon.
    [GeneratedRegex("""public static string\?? (?<name>\w*(?:Rejection|Refusal|Failure))\((?<body>[^{;]*?(?:=>[^;]*;|\n    \{.*?\n    \}))""", RegexOptions.Singleline)]
    private static partial Regex PolicyRefusal();

    [GeneratedRegex("""(?:return|\?|:|=>)\s*"(?<code>[a-z]+(?:_[a-z]+)+)["]""")]
    private static partial Regex ReturnedCode();

    [GeneratedRegex(""""Outcome\.Fail\(\s*\d+\s*,\s*(?:[^;"]*\?\s*)?"(?<code>[a-z_]+)"(?:\s*:\s*"(?<code>[a-z_]+)")?"""")]
    private static partial Regex Refusal();

    [GeneratedRegex(""""\.(?:Try)?WriteAsync\(\s*\w+\s*,\s*"(?<action>\w+)"\s*,\s*"(?<result>\w+)"""")]
    private static partial Regex LiteralPair();
}
