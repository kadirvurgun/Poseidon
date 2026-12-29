using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Poseidon.Domain;

// 54.03 §2 and §4. Op: IN, NOT_IN (ENUM), IS_TRUE, IS_FALSE (BOOLEAN), AT_LEAST, AT_MOST (INTEGER).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowTest([property: JsonRequired] string Field, [property: JsonRequired] string Op, [property: JsonRequired] string[] Values);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowCondition([property: JsonRequired] string Match, [property: JsonRequired] WorkflowTest[] Tests);
// Step: the module's own decision. Step null on an APPROVAL: an additional decision by the named people. Result: END only.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowNode([property: JsonRequired] string Id, [property: JsonRequired] string Kind, string? Label, string? Step, int? People, [property: JsonRequired] Guid[] Named, string? VoteMode, int? Quorum, string? Result);
// Priority and Condition belong to the IF edge of a ROUTE. A smaller number is checked first.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowEdge([property: JsonRequired] string From, [property: JsonRequired] string To, [property: JsonRequired] string Outcome, int? Priority, WorkflowCondition? Condition);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowContent(string? Name, string? Risk, Guid? OwnerId, string? Notes, [property: JsonRequired] WorkflowNode[] Nodes, [property: JsonRequired] WorkflowEdge[] Edges)
{ public override string ToString() => nameof(WorkflowContent); }

// Typed sample input. State: VALUE, NULL or UNREADABLE. Person 0 is the person who submitted; every other number is an invented person.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowSampleValue([property: JsonRequired] string Field, [property: JsonRequired] string State, string? Value);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowSampleCheck([property: JsonRequired] string NodeId, [property: JsonRequired] bool Passed);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowSampleVote([property: JsonRequired] string NodeId, [property: JsonRequired] int Person, [property: JsonRequired] string Vote);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowSample([property: JsonRequired] WorkflowSampleValue[] Values, [property: JsonRequired] WorkflowSampleCheck[] Checks, [property: JsonRequired] WorkflowSampleVote[] Votes);
public sealed record WorkflowTrace(string NodeId, string Kind, string Result);
public sealed record WorkflowRun(string Outcome, string? Code, WorkflowTrace[] Trace);

// 54.03 Rev4 as a controlled text: draft, independent decision, new version, publication, retirement. A published text coordinates people
// (WorkflowRuntime) and never changes a record. The owning modules keep their rules, and a text that leaves one out cannot be approved.
public static partial class WorkflowPolicy
{
    public const string SourceVersion = "54.03-rev4:s2-s11", ReadPermission = "workflow.read", DraftPermission = "workflow.draft", ApprovePermission = "workflow.approve",
        PublishPermission = "workflow.publish", StartPermission = "workflow.start", OperatePermission = "workflow.operate", TaskPermission = "workflow.task.decide";
    public const string Start = "START", Validate = "VALIDATE", Route = "ROUTE", Approval = "APPROVAL", Fork = "FORK", Join = "JOIN", Return = "RETURN", End = "END";
    public const string All = "ALL", Quorum = "QUORUM", Approved = "APPROVED", Rejected = "REJECTED", Returned = "RETURNED", Blocked = "BLOCKED", Waiting = "WAITING";
    public const int MaxNodes = 100, MaxEdges = 300, MaxBytes = 256 * 1024, MaxPeople = 16, MaxTests = 10;
    public static readonly string[] Risks = ["STANDARD", "HIGH", "CRITICAL"];
    // §3: COMMAND and NOTIFY are in the source. The product has no command catalogue and no workflow notification, so a text cannot hold them.
    public static readonly string[] NodeKinds = [Start, Validate, Route, Approval, Fork, Join, Return, End], UnsupportedKinds = ["COMMAND", "NOTIFY"];
    public static readonly string[] Outcomes = ["NEXT", "PASS", "FAIL", "APPROVE", "REJECT", "RETURN", "IF", "ELSE", "BRANCH"];
    public static readonly string[] SampleStates = ["VALUE", "NULL", "UNREADABLE"];
    // §23: what has to exist before a text can be published. Each entry is entered and approved by people of the company on the same screen.
    public static string[] PublishBlockers(bool approvedVersion, bool calendar, bool approvers) =>
        [.. new[] { approvedVersion ? null : "approved_version", calendar ? null : "business_calendar", approvers ? null : "approver_mapping" }.OfType<string>()];
    private static readonly string[] Refusing = ["FAIL", "REJECT", "RETURN"];

    [GeneratedRegex(@"\A[a-z][a-z0-9_]{0,39}\z", RegexOptions.CultureInvariant)] private static partial Regex NodeIdPattern();
    [GeneratedRegex(@"\A[A-Z][A-Z0-9_]{2,63}\z", RegexOptions.CultureInvariant)] private static partial Regex CodePattern();
    public static bool Code(string? value) => value != null && CodePattern().IsMatch(value);
    private static bool Has(string[] values, string? value) => value != null && values.Contains(value, StringComparer.Ordinal);
    private static bool Optional(string[] values, string? value) => value == null || Has(values, value);

    // Shape of a draft. null: it may be stored, although it can still be unfinished.
    public static string? Check(WorkflowContent? c, WorkflowSubject subject)
    {
        if (c is not { Nodes: not null, Edges: not null } || c.Nodes.Length > MaxNodes || c.Edges.Length > MaxEdges || c.Name != null && !RiskPolicy.TextShort(c.Name) || !Optional(Risks, c.Risk) || c.OwnerId == Guid.Empty ||
            c.Notes != null && !RiskPolicy.TextLong(c.Notes) || c.Nodes.Any(n => n?.Id == null || !NodeIdPattern().IsMatch(n.Id)) || c.Nodes.Select(n => n.Id).Distinct(StringComparer.Ordinal).Count() != c.Nodes.Length) return "invalid_request";
        if (c.Nodes.Any(n => Has(UnsupportedKinds, n.Kind))) return "workflow_node_unsupported";
        foreach (var n in c.Nodes)
        {
            var extra = n is { Kind: Approval, Step: null };
            if (!Has(NodeKinds, n.Kind) || n.Label != null && !RiskPolicy.TextShort(n.Label) || n.Named == null || n.Named.Length > MaxPeople || n.Named.Contains(Guid.Empty) || n.Named.Distinct().Count() != n.Named.Length ||
                !extra && (n.Named.Length > 0 || n.People != null || n.VoteMode != null || n.Quorum != null) || n.Step != null && (n.Kind != Approval || subject.Steps.All(s => s.Code != n.Step)) ||
                n.People is < 1 or > MaxPeople || n.VoteMode is not (null or All or Quorum) || n.Quorum is < 1 or > MaxPeople || n.Quorum != null && n.VoteMode != Quorum ||
                n.Result != null && (n.Kind != End || n.Result is not (Approved or Rejected))) return "invalid_request";
        }
        var ids = c.Nodes.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var e in c.Edges)
        {
            if (e is not { From: not null, To: not null } || !ids.Contains(e.From) || !ids.Contains(e.To) || !Has(Outcomes, e.Outcome) || e.Priority is < 1 or > 1000 || e.Outcome != "IF" && (e.Priority != null || e.Condition != null)) return "invalid_request";
            if (e.Condition is { } condition && (condition.Match is not ("ALL" or "ANY") || condition.Tests is not { Length: >= 1 and <= MaxTests } || condition.Tests.Any(t => !ValidTest(t, subject)))) return "workflow_condition_invalid";
        }
        return c.Edges.Select(e => (e.From, e.To, e.Outcome)).Distinct().Count() == c.Edges.Length ? null : "invalid_request";
    }
    private static bool Number(string? value, out long number) { number = 0; return value is { Length: <= 12 } && long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number) && number.ToString(CultureInfo.InvariantCulture) == value; }
    private static bool ValidTest(WorkflowTest? t, WorkflowSubject subject) => t?.Values != null && subject.Fields.SingleOrDefault(f => f.Key == t.Field) is { } field && field.Type switch
    {
        WorkflowCatalog.Enum => t.Op is "IN" or "NOT_IN" && t.Values.Length > 0 && t.Values.Distinct(StringComparer.Ordinal).Count() == t.Values.Length && t.Values.All(v => Has(field.Values, v)),
        WorkflowCatalog.Boolean => t.Op is "IS_TRUE" or "IS_FALSE" && t.Values.Length == 0,
        _ => t.Op is "AT_LEAST" or "AT_MOST" && t.Values.Length == 1 && Number(t.Values[0], out _),
    };
    public static IEnumerable<string?> Texts(WorkflowContent c) => [c.Name, c.Notes, .. c.Nodes.Select(n => n.Label)];

    // ---- Graph -------------------------------------------------------------------------
    private sealed class Graph(WorkflowContent c)
    {
        public readonly Dictionary<string, WorkflowNode> Nodes = c.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        private readonly ILookup<string, WorkflowEdge> from = c.Edges.ToLookup(e => e.From, StringComparer.Ordinal);
        public IEnumerable<WorkflowEdge> Out(string id) => from[id];
        public IEnumerable<string> Success(string id) => from[id].Where(e => !Has(Refusing, e.Outcome)).Select(e => e.To);
        public HashSet<string> Walk(string start, Func<string, IEnumerable<string>> next)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal); var open = new Stack<string>([start]);
            while (open.TryPop(out var id)) if (seen.Add(id)) foreach (var to in next(id)) open.Push(to);
            return seen;
        }
        // The nodes of each branch of a FORK, without the JOIN.
        private readonly Dictionary<string, HashSet<string>[]> branches = new(StringComparer.Ordinal);
        public HashSet<string>[] Branches(string fork)
        {
            if (branches.TryGetValue(fork, out var known)) return known;
            return branches[fork] = [.. from[fork].Select(e => Walk(e.To, id => Nodes[id].Kind == Join ? [] : Success(id))).Select(b => { b.RemoveWhere(id => Nodes[id].Kind == Join); return b; })];
        }
        public string[] Joins(string fork) => [.. Branches(fork).SelectMany(b => b.SelectMany(Success)).Where(id => Nodes[id].Kind == Join).Distinct()];
        // What a run can reach when nobody gives the decisions in "without". A JOIN is reached only if every branch reaches it.
        public HashSet<string> Reached(string start, Func<WorkflowNode, bool> without)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal) { start }; bool moved;
            do
            {
                moved = false;
                foreach (var id in seen.ToArray())
                {
                    if (without(Nodes[id])) continue;
                    foreach (var to in Success(id)) if (Nodes[to].Kind != Join && seen.Add(to)) moved = true;
                    if (Nodes[id].Kind != Fork) continue;
                    foreach (var join in Joins(id))
                        if (!seen.Contains(join) && Branches(id).All(b => b.Any(n => seen.Contains(n) && !without(Nodes[n]) && Success(n).Contains(join)))) { seen.Add(join); moved = true; }
                }
            } while (moved);
            return seen;
        }
    }

    // §5: what keeps the steps from being a usable and safe text. Each entry is "code" or "code:node" or "code:module step".
    public static string[] Issues(WorkflowContent c, WorkflowSubject subject)
    {
        var found = new List<string>(); void Add(string code, string? at = null) => found.Add(at == null ? code : code + ":" + at);
        var g = new Graph(c); var starts = c.Nodes.Where(n => n.Kind == Start).ToArray();
        if (starts.Length != 1) { Add("start_count"); return [.. found]; }
        foreach (var n in c.Nodes)
        {
            var edges = g.Out(n.Id).ToArray(); int Count(string outcome) => edges.Count(e => e.Outcome == outcome);
            var step = n is { Kind: Approval, Step: not null } ? subject.Steps.Single(s => s.Code == n.Step) : null;
            // Exactly one way out for every result the step can have. The module's own decision offers the module's results and no other.
            string[] single = n.Kind switch { Start or Join => ["NEXT"], Validate => ["PASS", "FAIL"], Route => ["ELSE"], Approval => step?.Outcomes ?? [WorkflowCatalog.Approve, WorkflowCatalog.Reject], _ => [] };
            string[] many = n.Kind switch { Route => ["IF"], Fork => ["BRANCH"], Approval when step == null => ["RETURN"], _ => [] };
            if (single.Any(o => Count(o) != 1) || edges.Any(e => !Has(single, e.Outcome) && !Has(many, e.Outcome)) || n.Kind == Approval && Count("RETURN") > 1) Add("outcomes", n.Id);
            if (n.Kind == Start && c.Edges.Any(e => e.To == n.Id)) Add("start_incoming", n.Id);
            if (n.Kind == End && n.Result == null) Add("end_result", n.Id);
            if (n.Kind == Route && (Count("IF") == 0 || edges.Where(e => e.Outcome == "IF").Any(e => e.Priority == null || e.Condition == null) || edges.Where(e => e.Outcome == "IF").Select(e => e.Priority).Distinct().Count() != Count("IF"))) Add("route", n.Id);
            if (n is { Kind: Approval, Step: null })
            {
                if (n.People is not { } people || n.VoteMode == null || n.VoteMode == Quorum && !(n.Quorum <= people)) Add("votes", n.Id);
                if (n.VoteMode == Quorum && c.Risk is "HIGH" or "CRITICAL") Add("votes_all", n.Id);
                if (n.Named.Length < (n.People ?? 1)) Add("named_people", n.Id);
            }
            foreach (var e in edges)
            {
                var to = g.Nodes[e.To]; var rejected = to is { Kind: End, Result: Rejected };
                var right = e.Outcome switch { "REJECT" => rejected, "RETURN" => to.Kind == Return, "FAIL" => rejected || to.Kind == Return, _ => !rejected && to.Kind != Return };
                if (!right) Add("edge_target", n.Id);
            }
        }
        var all = g.Walk(starts[0].Id, id => g.Out(id).Select(e => e.To)); foreach (var n in c.Nodes.Where(n => !all.Contains(n.Id))) Add("unreachable", n.Id);
        var cyclic = c.Nodes.Where(n => g.Out(n.Id).Any(e => g.Walk(e.To, id => g.Out(id).Select(x => x.To)).Contains(n.Id))).ToArray(); foreach (var n in cyclic) Add("cycle", n.Id);
        if (found.Count == 0)
        {
            var joined = new HashSet<string>(StringComparer.Ordinal);
            foreach (var fork in c.Nodes.Where(n => n.Kind == Fork))
            {
                var branches = g.Branches(fork.Id); var joins = g.Joins(fork.Id); var inside = branches.SelectMany(b => b).ToHashSet(StringComparer.Ordinal);
                if (branches.Length is < 2 or > 8 || branches.Any(b => b.Count == 0) || inside.Count != branches.Sum(b => b.Count) || joins.Length != 1 || !joined.Add(joins[0]) || inside.Any(id => g.Nodes[id].Kind is Fork or End) ||
                    c.Edges.Any(e => e.From != fork.Id && !inside.Contains(e.From) && (inside.Contains(e.To) || e.To == joins[0]))) Add("fork", fork.Id);
            }
            foreach (var n in c.Nodes.Where(n => n.Kind == Join && !joined.Contains(n.Id))) Add("fork", n.Id);
        }
        // A broken picture answers no question about the module's controls.
        if (found.Count > 0) return [.. found.Distinct()];

        bool Approves(HashSet<string> reached) => reached.Any(id => g.Nodes[id] is { Kind: End, Result: Approved }); var start = starts[0].Id;
        if (!Approves(g.Reached(start, _ => false))) Add("no_approved_end");
        if (Approves(g.Reached(start, n => n.Kind == Approval))) Add("no_human_approval");
        var without = subject.Steps.ToDictionary(s => s.Code, s => g.Reached(start, n => n.Step == s.Code), StringComparer.Ordinal); var forks = c.Nodes.Where(n => n.Kind == Fork).Select(n => g.Branches(n.Id)).ToArray();
        foreach (var s in subject.Steps)
        {
            var own = c.Nodes.Where(n => n.Step == s.Code).ToArray(); if (own.Length == 0) { Add("step_missing", s.Code); continue; }
            if (Approves(without[s.Code])) Add("step_bypassed", s.Code);
            if (own.Any(n => g.Success(n.Id).Any(to => g.Walk(to, g.Success).Any(id => g.Nodes[id].Step == s.Code))) ||
                forks.Any(f => f.Count(b => b.Any(id => g.Nodes[id].Step == s.Code)) > 1)) Add("step_repeated", s.Code);
            if (s.After.Any(first => without[first].Any(id => g.Nodes[id].Step == s.Code))) Add("step_order", s.Code);
        }
        // After its last decision the module has finished the record, so a later extra decision would protect nothing.
        var last = subject.Steps.Where(s => subject.Steps.All(x => !x.After.Contains(s.Code))).ToArray();
        foreach (var n in c.Nodes.Where(n => n is { Kind: Approval, Step: null } && last.All(s => !without[s.Code].Contains(n.Id)))) Add("step_late", n.Id);
        return [.. found.Distinct()];
    }
    public static string[] Missing(WorkflowContent c, WorkflowSubject subject) => [.. new[] { c.Name == null ? "name" : null, c.Risk == null ? "risk" : null, c.OwnerId == null ? "owner" : null }.OfType<string>(), .. Issues(c, subject)];

    // The module's own steps as a first draft. A person adds to it; taking a module step out makes the text impossible to submit.
    public static WorkflowContent Template(WorkflowSubject subject)
    {
        var nodes = new List<WorkflowNode>(); var edges = new List<WorkflowEdge>();
        void Node(string id, string kind, string? step = null, string? result = null) => nodes.Add(new(id, kind, null, step, null, [], null, null, result));
        void Edge(string from, string to, string outcome) => edges.Add(new(from, to, outcome, null, null));
        Node("start", Start); Node("check", Validate); Edge("start", "check", "NEXT"); Edge("check", "back", "FAIL");
        int Level(WorkflowStep s) => s.After.Length == 0 ? 0 : 1 + s.After.Max(a => Level(subject.Steps.Single(x => x.Code == a)));
        (string Id, string Outcome) tail = ("check", "PASS"); string Id(WorkflowStep s) => "step_" + s.Code.ToLowerInvariant();
        void Decision(WorkflowStep s) { Node(Id(s), Approval, s.Code); if (s.Outcomes.Contains("RETURN")) Edge(Id(s), "back", "RETURN"); if (s.Outcomes.Contains("REJECT")) Edge(Id(s), "rejected", "REJECT"); }
        foreach (var level in subject.Steps.GroupBy(Level).OrderBy(l => l.Key))
        {
            if (level.Count() == 1) { Decision(level.Single()); Edge(tail.Id, Id(level.Single()), tail.Outcome); tail = (Id(level.Single()), "APPROVE"); continue; }
            string fork = "fork_" + level.Key, join = "join_" + level.Key; Node(fork, Fork); Edge(tail.Id, fork, tail.Outcome);
            foreach (var s in level) { Decision(s); Edge(fork, Id(s), "BRANCH"); Edge(Id(s), join, "APPROVE"); }
            Node(join, Join); tail = (join, "NEXT");
        }
        Node("approved", End, null, Approved); Edge(tail.Id, "approved", tail.Outcome); Node("back", Return); if (edges.Any(e => e.To == "rejected")) Node("rejected", End, null, Rejected);
        return new(null, null, null, null, [.. nodes], [.. edges]);
    }

    // ---- Simulation --------------------------------------------------------------------
    public static bool ValidSample(WorkflowContent c, WorkflowSubject subject, WorkflowSample? s)
    {
        if (s is not { Values: not null, Checks: not null, Votes: not null } || s.Values.Any(v => v == null) || s.Checks.Any(v => v == null) || s.Votes.Any(v => v == null) || s.Votes.Length > MaxNodes * MaxPeople ||
            s.Values.Select(v => v.Field).Distinct().Count() != s.Values.Length || s.Checks.Select(v => v.NodeId).Distinct().Count() != s.Checks.Length) return false;
        var nodes = c.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        return s.Values.All(v => subject.Fields.SingleOrDefault(f => f.Key == v.Field) is { } field && Has(SampleStates, v.State) && (v.State == "VALUE" ? field.Type switch
            { WorkflowCatalog.Enum => Has(field.Values, v.Value), WorkflowCatalog.Boolean => v.Value is "true" or "false", _ => Number(v.Value, out _) } : v.Value == null)) &&
            s.Checks.All(v => v.NodeId != null && nodes.GetValueOrDefault(v.NodeId)?.Kind == Validate) &&
            s.Votes.All(v => v.NodeId != null && nodes.GetValueOrDefault(v.NodeId)?.Kind == Approval && v.Person is >= 0 and <= 999 && c.Edges.Any(e => e.From == v.NodeId && e.Outcome == v.Vote)) &&
            s.Votes.GroupBy(v => v.NodeId).All(x => x.Count() <= (nodes[x.Key].People ?? 1));
    }
    // null: the condition cannot be answered from the sample. An empty or unreadable value is never counted as "no" (§4).
    private static bool? True(WorkflowTest t, WorkflowSample s)
    {
        if (s.Values.SingleOrDefault(v => v.Field == t.Field) is not { State: "VALUE", Value: { } value }) return null;
        return t.Op switch { "IN" => Has(t.Values, value), "NOT_IN" => !Has(t.Values, value), "IS_TRUE" => value == "true", "IS_FALSE" => value == "false",
            "AT_LEAST" => Number(value, out var a) && Number(t.Values[0], out var b) ? a >= b : null, _ => Number(value, out var x) && Number(t.Values[0], out var y) ? x <= y : null };
    }
    private static bool? True(WorkflowCondition c, WorkflowSample s)
    {
        var results = c.Tests.Select(t => True(t, s)).ToArray(); var decided = c.Match != "ALL";
        return results.Contains(decided) ? decided : results.Contains(null) ? null : !decided;
    }
    // Only for a text without Issues. Invented people and typed values; nothing is stored, sent or started, and no record is read.
    public static WorkflowRun Simulate(WorkflowContent c, WorkflowSample s)
    {
        var g = new Graph(c); var trace = new List<WorkflowTrace>(); var voted = new HashSet<int> { 0 }; var steps = 0;
        (string? Next, string? Stop, string? Code) Step(WorkflowNode n)
        {
            // HARDEN-03-F2: a text without Issues visits every node at most once. A cycle that reached this point is refused, never walked forever.
            if (++steps > c.Nodes.Length) throw new InvalidOperationException("workflow_cycle");
            string To(string outcome) => g.Out(n.Id).Single(e => e.Outcome == outcome).To;
            (string?, string?, string?) Go(string outcome) { trace.Add(new(n.Id, n.Kind, outcome)); return (To(outcome), null, null); }
            (string?, string?, string?) Halt(string stop, string? code = null) { trace.Add(new(n.Id, n.Kind, code ?? stop)); return (null, stop, code); }
            switch (n.Kind)
            {
                case End: return Halt(n.Result!);
                case Return: return Halt(Returned);
                case Validate: return s.Checks.SingleOrDefault(v => v.NodeId == n.Id) is { } check ? Go(check.Passed ? "PASS" : "FAIL") : Halt(Waiting);
                case Route:
                    var ways = g.Out(n.Id).Where(e => e.Outcome == "IF").OrderBy(e => e.Priority).Select(e => (e.To, Result: True(e.Condition!, s))).ToArray();
                    // One unanswered condition stops the run, even when another condition is met (§4).
                    if (ways.Any(w => w.Result == null)) return Halt(Blocked, "CONDITION_UNRESOLVED");
                    if (ways.FirstOrDefault(w => w.Result == true).To is not { } chosen) return Go("ELSE");
                    trace.Add(new(n.Id, n.Kind, "IF")); return (chosen, null, null);
                case Approval:
                    var votes = s.Votes.Where(v => v.NodeId == n.Id).ToArray();
                    // Nobody votes on an own submission or twice in one run, also in different steps.
                    if (votes.Any(v => !voted.Add(v.Person))) return Halt(Blocked, "SEPARATION_OF_DUTIES");
                    if (votes.Any(v => v.Vote == "REJECT")) return Go("REJECT");
                    if (votes.Any(v => v.Vote == "RETURN")) return Go("RETURN");
                    return votes.Length >= (n.VoteMode == Quorum ? n.Quorum : n.People ?? 1) ? Go("APPROVE") : Halt(Waiting);
                case Fork:
                    trace.Add(new(n.Id, n.Kind, "BRANCH")); string? join = null; (string Stop, string? Code)? worst = null;
                    foreach (var branch in g.Out(n.Id).Select(e => e.To))
                    {
                        var (at, stop, code) = Follow(branch, true); join ??= at;
                        if (stop != null && (worst == null || Array.IndexOf(Order, stop) < Array.IndexOf(Order, worst.Value.Stop))) worst = (stop, code);
                    }
                    return worst is { } w ? (null, w.Stop, w.Code) : (join, null, null);
                default: return Go("NEXT");
            }
        }
        (string? At, string? Stop, string? Code) Follow(string id, bool branch)
        {
            while (true)
            {
                if (branch && g.Nodes[id].Kind == Join) return (id, null, null);
                var (next, stop, code) = Step(g.Nodes[id]); if (stop != null) return (null, stop, code);
                id = next!;
            }
        }
        var end = Follow(c.Nodes.Single(n => n.Kind == Start).Id, false);
        return new(end.Stop!, end.Code, [.. trace]);
    }
    // Branches run side by side: a blocked run or one refusal ends it, whatever the other branches still wait for.
    private static readonly string[] Order = [Blocked, Rejected, Returned, Waiting];
}
