using System.Text.RegularExpressions;
using Xunit;

namespace Poseidon.Persistence.Tests;

// The receipt of a technical command is audited with its operation name. An unregistered name throws inside SaveChanges, so the
// command answers 500 (diagnostic run 47400371277, maintenance jobs).
[Trait("Category", "Unit")]
public sealed partial class TechnicalRecordOperationTests
{
    [Fact]
    public void Every_operation_of_the_technical_command_pipeline_is_registered_for_the_audit()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "Poseidon.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var operations = Directory.EnumerateFiles(Path.Combine(root.FullName, "backend", "Poseidon.Api"), "*.cs")
            .SelectMany(file => Operation().Matches(File.ReadAllText(file)).Select(m => m.Groups["name"].Value)).Distinct(StringComparer.Ordinal).ToArray();
        Assert.Contains("MaintenanceJobDecision", operations); Assert.Contains("ServiceReportCreate", operations);
        var list = Registered().Match(File.ReadAllText(Path.Combine(root.FullName, "backend", "Poseidon.Persistence", "AuditMetadata.cs"))); Assert.True(list.Success);
        var registered = Name().Matches(list.Groups["list"].Value).Select(m => m.Groups["name"].Value).ToArray(); Assert.Contains("ServiceReportCreate", registered);
        Assert.Empty(operations.Except(registered, StringComparer.Ordinal));
    }

    [GeneratedRegex("""TechnicalRecordCommands\.Run(?:<\w+>)?\(\s*\w+\s*,\s*\w+\s*,\s*"(?<name>\w+)"(?=\s*,)""")]
    private static partial Regex Operation();
    [GeneratedRegex("""TechnicalRecordOperations = \[(?<list>[^\]]+)\]""")]
    private static partial Regex Registered();
    [GeneratedRegex("(?<name>[A-Z][A-Za-z]+)")]
    private static partial Regex Name();
}
