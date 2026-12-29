using System.Text.RegularExpressions;
using Xunit;

namespace Poseidon.Api.Tests;

// Source guard, not a database test. A cancelled record keeps its row, its state and its revisions, so a reader that forgets the cancellation counts it
// as live work or as evidence. Every read of these records or of their revisions either excludes the cancelled ones with .Kept(db) or is counted here
// with the reason why it may see them. A new reader changes the count of its file and has to take that decision.
[Trait("Requirement", "UX-OPS-REMOVE")]
public sealed class RecordCancellationReaderGuardTests
{
    private static readonly Regex Read = new(@"\.(?:WorkOrders|Defects|DailyOperations|WatchHandovers|ShipOperations|Downtimes|WorkOrderRevisions|DefectRevisions|DailyOperationRevisions|WatchHandoverRevisions|ShipOperationRevisions|DowntimeRevisions)(?=\s*\.|\s*;|\s*\)|\s*\?|\s*:)(?!\s*\.\s*Add\()", RegexOptions.Compiled);
    private static readonly Regex Decided = new(@"\G\s*(?:\.\s*AsNoTracking\(\)\s*)?\.\s*Kept\(", RegexOptions.Compiled);
    // Own: the module itself (its record, its history, its marked list, its receipts and its writes, which the audited SaveChanges refuses on a cancelled record).
    // Label: the name of a record that another read has already chosen. Pin: an exact old revision shown as history; whether it is current is decided with the cancellation.
    private const string Own = "own module", Label = "label only", Pin = "pinned history; the current flag excludes cancelled records", Refused = "cancellation is refused once this state exists";
    private static readonly Dictionary<string, (int Reads, string Why)> Allowed = new(StringComparer.Ordinal)
    {
        ["CommandDashboardReader.cs"] = (2, Label),
        ["DailyEngineReferenceEndpoints.cs"] = (2, Own),
        ["DailyEngineReferenceReader.cs"] = (2, Label),
        ["DailyFleetList.cs"] = (1, Own),
        ["DailyOfflineEndpoints.cs"] = (4, Own),
        ["DailyOperationOriginReader.cs"] = (5, Pin),
        ["DailyOperationsEndpoints.cs"] = (3, Own),
        ["DailyOperationsWriter.cs"] = (1, Own),
        ["DailyReferenceEndpoints.cs"] = (2, "the references of one log, and revisions of the noon reports already chosen with Kept"),
        ["DailyReferenceReaders.cs"] = (3, Pin),
        ["DailyReviewEndpoints.cs"] = (2, Own),
        ["DefectEndpoints.cs"] = (8, Own),
        ["DefectLifecycleEndpoints.cs"] = (3, Own),
        ["DefectWriter.cs"] = (2, "own module; the defect number check also sees cancelled defects, whose number stays taken (the unique index includes them)"),
        ["DowntimeOriginReader.cs"] = (13, Pin),
        ["DowntimeWriter.cs"] = (1, Own),
        ["MaintenanceCurrentReader.cs"] = (1, "verified or closed work on a plan: a work order that was released is never cancelled"),
        ["OperationFleetLists.cs"] = (5, "the module lists: a cancelled row is shown and marked"),
        ["OperationalDowntimeEndpoints.cs"] = (8, Own),
        ["OperationalDowntimeLifecycle.cs"] = (4, Own),
        ["PilotProgramRecords.cs"] = (2, "the pilot gate keeps counting an unassessed defect, also a cancelled one: an unknown does not disappear"),
        ["PreSurveyChecklistEndpoints.cs"] = (1, Pin),
        ["RecordCancellationEndpoints.cs"] = (18, Own),
        ["RecordReferenceReaders.cs"] = (4, Pin),
        ["SafetyInsightEndpoints.cs"] = (1, Refused),
        ["SafetyRecordReferenceReaders.cs"] = (3, Pin),
        ["SafetyWorkEndpoints.cs"] = (1, Refused),
        ["ShipOperationsEndpoints.cs"] = (10, "own module; one read counts the cancelled entries that the ledger leaves out"),
        ["ShipOperationsSofFinalization.cs"] = (3, Own),
        ["ShipOperationsWriter.cs"] = (1, Own),
        ["TechnicalScreenEndpoints.cs"] = (4, Refused),
        ["TugRecordEndpoints.cs"] = (2, Label),
        ["WatchHandoverEndpoints.cs"] = (9, Own),
        ["WorkOrderEndpoints.cs"] = (8, Own),
        ["WorkOrderExecutionEndpoints.cs"] = (5, Own),
        ["WorkOrderOfflineEndpoints.cs"] = (2, Refused),
        ["WorkOrderWriter.cs"] = (1, Own),
        // RAD-007-S2: whether the id of the new declaration is already taken; a cancelled defect keeps its id, so it must be seen.
        ["PhotoDefectEndpoints.cs"] = (1, "whether the id of the declaration a photo draft creates is taken, by any defect, also a cancelled one"),
        ["WorkflowSources.cs"] = (2, "the review of one log that the list chose with Kept; a review of a cancelled log is refused on save"),
    };

    [Fact]
    public void Every_reader_of_a_cancellable_record_decides_about_cancelled_ones()
    {
        var found = Sources().Select(s => (s.Name, Reads: Undecided(s.Text).Select(i => s.Text.AsSpan(0, i).Count('\n') + 1).ToArray())).Where(s => s.Reads.Length > 0).ToDictionary(s => s.Name, s => s.Reads);
        Assert.NotEmpty(found);
        var wrong = found.Where(f => Allowed.GetValueOrDefault(f.Key).Reads != f.Value.Length).Select(f => $"{f.Key}: {f.Value.Length} reads without .Kept(db), {Allowed.GetValueOrDefault(f.Key).Reads} decided; lines {string.Join(", ", f.Value)}")
            .Concat(Allowed.Keys.Except(found.Keys).Select(name => name + ": no such read any more")).ToArray();
        Assert.True(wrong.Length == 0, "A cancelled record is no evidence, no open work and no total. Use .Kept(db), or count the read here with its reason:\n" + string.Join("\n", wrong));
        Assert.All(Allowed.Values, a => Assert.False(string.IsNullOrWhiteSpace(a.Why)));
    }

    [Fact]
    public void The_guard_sees_a_reader_that_skips_the_decision()
    {
        Assert.Single(Undecided("var n = await db.Defects.AsNoTracking().CountAsync(ct);"));
        Assert.Single(Undecided("var n = await db.WatchHandovers.AnyAsync(ct);"));
        Assert.Empty(Undecided("var n = await db.Defects.AsNoTracking().Kept(db).CountAsync(ct);"));
        Assert.Empty(Undecided("db.DefectRevisions.Add(new());"));
    }

    private static IEnumerable<int> Undecided(string text) => Read.Matches(text).Where(m => !Decided.IsMatch(text, m.Index + m.Length)).Select(m => m.Index);
    private static IEnumerable<(string Name, string Text)> Sources()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "Directory.Packages.props"))) root = root.Parent;
        Assert.NotNull(root);
        return Directory.EnumerateFiles(Path.Combine(root!.FullName, "backend", "Poseidon.Api"), "*.cs").Select(p => (Path.GetFileName(p), File.ReadAllText(p)));
    }
}
