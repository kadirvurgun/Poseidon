using System.Text.RegularExpressions;
using Xunit;

namespace Poseidon.Persistence.Tests;

// A refusal is audited with its code as the result. A code that is missing in SecurityEventCodes.Results makes the audit fail, and the person
// gets 503 instead of the reason (FIELDS-WORK QA H1: equipment_differs_from_plan was registered as an action).
[Trait("Category", "Unit")]
public sealed partial class RefusalCodeTests
{
    [Fact]
    public void Every_refusal_code_written_in_the_api_is_a_registered_result()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "Poseidon.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var codes = Directory.EnumerateFiles(Path.Combine(root.FullName, "backend", "Poseidon.Api"), "*.cs").SelectMany(file => Refusal().Matches(File.ReadAllText(file)).Select(m => m.Groups["code"].Value)).ToHashSet(StringComparer.Ordinal);
        // One code of each form: a writer, a technical command and an endpoint.
        foreach (var known in new[] { "equipment_differs_from_plan", "job_differs_from_plan", "code_already_used", "sof_record_incomplete" }) Assert.Contains(known, codes);
        Assert.Empty(codes.Except(SecurityEventCodes.Results, StringComparer.Ordinal)); Assert.DoesNotContain("equipment_differs_from_plan", SecurityEventCodes.Actions);
    }

    [GeneratedRegex("""(?:new\(null,|\.Fail\(|Fail\(h,\s*(?:[\w.]+,\s*)?)\s*\d{3},\s*"(?<code>[a-z_]+)["]""")]
    private static partial Regex Refusal();
}
