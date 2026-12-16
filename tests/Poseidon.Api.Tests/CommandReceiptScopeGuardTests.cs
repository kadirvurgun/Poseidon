using System.Text.RegularExpressions;
using Xunit;

namespace Poseidon.Api.Tests;

// Source guard, not a database test. Every command of the shared path (CrewComplianceEndpoints.Command) writes a CommandReceipt, and the audited
// SaveChanges refuses a receipt whose action PoseidonDbContext.ReceiptVessel does not know: the command then answers 500 on every call.
[Trait("Requirement", "UX-OPS-REMOVE")]
public sealed partial class CommandReceiptScopeGuardTests
{
    [GeneratedRegex("\\bCommand<\\w+>\\(\\s*h,\\s*db,\\s*(?:\"\\w+\"|[\\w.]+),\\s*\"(\\w+)\"")] private static partial Regex Commands();

    [Fact]
    public void Every_receipt_action_of_the_shared_command_has_an_audit_scope()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "Directory.Packages.props"))) root = root.Parent;
        Assert.NotNull(root);
        var context = File.ReadAllText(Path.Combine(root!.FullName, "backend", "Poseidon.Persistence", "PoseidonDbContext.cs"));
        var start = context.IndexOf("ReceiptVessel(CommandReceipt r", StringComparison.Ordinal); Assert.True(start > 0);
        var resolver = context[start..context.IndexOf("};", start, StringComparison.Ordinal)];
        var actions = Directory.EnumerateFiles(Path.Combine(root.FullName, "backend", "Poseidon.Api"), "*.cs")
            .SelectMany(p => Commands().Matches(File.ReadAllText(p)).Select(m => m.Groups[1].Value)).Distinct(StringComparer.Ordinal).ToArray();
        Assert.Contains("RecordCancellation", actions); Assert.Contains("WatchHandoverSave", actions);
        var missing = actions.Where(a => !resolver.Contains($"\"{a}\"", StringComparison.Ordinal)).ToArray();
        Assert.True(missing.Length == 0, "Add these receipt actions to PoseidonDbContext.ReceiptVessel: " + string.Join(", ", missing));
    }
}
