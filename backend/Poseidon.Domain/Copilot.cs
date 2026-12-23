namespace Poseidon.Domain;

// 17.01 §32: questions about records the asking person may read. The answer service is replaceable; the server finds the records, checks every quotation
// and builds every link. An answer is a suggestion: it is stored nowhere and can never be evidence, a decision or an approval.
public static class CopilotPolicy
{
    public const string ReadPermission = "ai.copilot.read";
    // No group has a list of health data, personal crew data or safety reports. DOCUMENTS can hold ISPS-restricted documents; the server takes them out for everybody.
    // PO6-A: TASKS are the work queues of the command center (reviews, approvals and requests waiting for a person) without safety reports.
    public const string Documents = "DOCUMENTS", Certificates = "CERTIFICATES", Maintenance = "MAINTENANCE", Voyages = "VOYAGES", Cargo = "CARGO", Learning = "LEARNING", Tasks = "TASKS";
    public static readonly string[] Groups = [Documents, Certificates, Maintenance, Voyages, Cargo, Learning, Tasks];
    // PO6-A (PO UAT 23.12.2026): a closed code (REVIEW_REQUIRED, NOT_RECORDED) reaches the model as plain words, so a reply never shows the raw code.
    // Only a whole upper-case code is changed; a reference, a title or free text stays as recorded. UNKNOWN stays "unknown".
    private static readonly System.Text.RegularExpressions.Regex Code = new("^[A-Z][A-Z0-9]*(?:_[A-Z0-9]+)*$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    // closed: a field that holds only codes (state, kind, severity, reason); there a single upper-case word is a code too. A free fact value is
    // changed only when it is a compound code with an underscore, so a recorded name such as SOLAS or a port code stays as written.
    public static string Plain(string value, bool closed = true) => Code.IsMatch(value) && value.Any(char.IsLetter) && (closed || value.Contains('_')) ? value.Replace('_', ' ').ToLowerInvariant() : value;
    public const string Anthropic = "ANTHROPIC", TestExtract = "TEST_EXTRACT";
    public static readonly string[] Providers = [Anthropic, TestExtract];
    // The current Claude 5 family: the catalogue of ANTHROPIC when the operator names none. TEST_EXTRACT is built in and has no model.
    // 23.12.2026: Sonnet 5.6 and Opus 5.6 added (platform models overview); the 5.5 models stay, so that an operator setting or an approved rule that names one keeps working.
    public static readonly string[] AnthropicModels = ["claude-haiku-5-5", "claude-sonnet-5-5", "claude-opus-5-5", "claude-sonnet-5-6", "claude-opus-5-6"];
    // Every model of the family accepts the effort setting and uses adaptive thinking by default: the model decides per request whether to think and how much
    // (platform docs, thinking configuration 23.12.2026; Haiku 5.5 can also turn thinking off). Effort steers that; a model the operator added outside the family may refuse it.
    public static bool TakesEffort(string? model) => model != null && AnthropicModels.Contains(model);
    public const int MaxModel = 128, MaxModels = 20;
    // Why a model answers: the approved rule chose it, the rule chose none, or the rule chose one that is no longer in the catalogue.
    public const string FromRule = "RULE", ServerDefault = "SERVER_DEFAULT", RuleModelUnavailable = "RULE_MODEL_UNAVAILABLE";
    public static readonly string[] ModelSources = [FromRule, ServerDefault, RuleModelUnavailable];
    public static bool ValidModel(string? model) => model is { Length: > 0 and <= MaxModel } && model.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_');
    public static bool ValidCatalogue(IReadOnlyCollection<string?> models) => models.Count is > 0 and <= MaxModels && models.All(ValidModel) && models.Distinct(StringComparer.Ordinal).Count() == models.Count;
    // Never another service: a service without models gets none, and a model outside the catalogue is replaced by the server default of the same service.
    public static (string? Model, string? Source) Effective(string? provider, IReadOnlyCollection<string> catalogue, string serverDefault, string? ruleModel) =>
        provider != Anthropic ? (null, null) : ruleModel == null ? (serverDefault, ServerDefault) : catalogue.Contains(ruleModel) ? (ruleModel, FromRule) : (serverDefault, RuleModelUnavailable);
    // The audit names the model with a closed code; a model the operator added outside the family is OPERATOR_DEFINED, a service without models BUILT_IN.
    public static string ModelCode(string? model) => model == null ? "MODEL_BUILT_IN" : AnthropicModels.Contains(model) ? "MODEL_" + model.ToUpperInvariant().Replace('-', '_').Replace('.', '_') : "MODEL_OPERATOR_DEFINED";
    public static readonly string[] ModelCodes = [ModelCode(null), .. AnthropicModels.Select(ModelCode), ModelCode("operator-defined")];
    public const string Answer = "ANSWER", Abstain = "ABSTAIN", Blocked = "BLOCKED";
    public static readonly string[] Statuses = [Answer, Abstain, Blocked];
    public const int MaxQuestion = 2000, MaxRecords = 40, MaxRecordText = 1500, MaxClaims = 40, MaxClaim = 4000;

    public sealed record Record(string Group, string Kind, Guid Id, Guid? VesselId, string Title, string Text, DateTimeOffset? RecordedAt, string Href);
    // Record is a position in the list of records the server sent; Text is what the service says it read there.
    public sealed record Quote(int Record, string Text);
    // A service returns its text in pieces that can end in the middle of a sentence. Whole paragraphs become claims.
    public sealed record Part(string Text, Quote[] Quotes);
    public sealed record Claim(string Text, Quote[] Quotes);
    // What a service was given is written down with closed codes before it is sent.
    public static string Sent(string provider, string group) => provider + "_" + group;
    public static readonly string[] SentCodes = [.. Providers.SelectMany(p => Groups.Select(g => Sent(p, g)))];
    // Never cuts a character that needs two units in half.
    public static string Cut(string text, int max) => text.Length <= max ? text : text[..(char.IsHighSurrogate(text[max - 1]) ? max - 1 : max)];

    public static string[] Words(string question) => [.. question.ToLowerInvariant().Split([.. question.Where(c => !char.IsLetterOrDigit(c)).Distinct()], StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 3).Distinct(StringComparer.Ordinal).Take(40)];
    public static int Score(Record r, IReadOnlyCollection<string> words)
    {
        string title = r.Title.ToLowerInvariant(), text = r.Text.ToLowerInvariant();
        return words.Sum(w => (title.Contains(w, StringComparison.Ordinal) ? 2 : 0) + (text.Contains(w, StringComparison.Ordinal) ? 1 : 0));
    }
    // Only records that share a word with the question, the best first. Without any match the newest ones, so that a question in other words still has sources.
    public static Record[] Rank(IEnumerable<Record> records, string question)
    {
        var words = Words(question); var scored = records.Select(r => (Record: r, Score: Score(r, words))).ToArray(); var matched = scored.Any(x => x.Score > 0);
        return [.. scored.Where(x => !matched || x.Score > 0).OrderByDescending(x => x.Score).ThenByDescending(x => x.Record.RecordedAt).ThenBy(x => x.Record.Id).Select(x => x.Record).Take(MaxRecords)];
    }

    // 17.01: a statement without a source is no answer. An answer is shown whole or not at all, because a missing sentence or line can turn the rest into the
    // opposite. It is shown only when every sentence has a quotation that really stands in the record. Omitted: a part had a source, but another one had none.
    public static (string Status, Claim[] Claims, bool Omitted) Check(IReadOnlyCollection<Part> parts, IReadOnlyList<Record> records)
    {
        var text = string.Concat(parts.Select(p => p.Text)); var spans = new List<(int Start, int End, Quote[] Quotes)>(); var at = 0;
        foreach (var p in parts)
        {
            spans.Add((at, at + p.Text.Length, [.. p.Quotes.Select(q => q with { Text = q.Text.Trim() }).Where(q => q.Text.Length > 0 && q.Record >= 0 && q.Record < records.Count && records[q.Record].Text.Contains(q.Text, StringComparison.Ordinal))]));
            at += p.Text.Length;
        }
        bool told(int start, int end) => text[start..end].Any(char.IsLetterOrDigit);
        var claims = new List<Claim>(); var omitted = false;
        foreach (var (start, end) in Split(text, 0, text.Length, paragraphs: true).Where(x => told(x.Start, x.End)))
        {
            var quotes = new List<Quote>(); var shown = start; var cited = end - start <= MaxClaim && claims.Count < MaxClaims;
            foreach (var (from, to) in Split(text, start, end, paragraphs: false).Where(x => told(x.Start, x.End)))
            {
                Quote[] own = [.. spans.Where(s => Math.Max(s.Start, from) < Math.Min(s.End, to) && told(Math.Max(s.Start, from), Math.Min(s.End, to))).SelectMany(s => s.Quotes)];
                // The next number of a list says nothing itself: it needs no source and is not shown. Any other number can be an answer ("12.") and needs one.
                if (own.Length == 0 && from == start && to < end && told(to, end) && text[from..to].Trim() == FormattableString.Invariant($"{claims.Count + 1}.")) { shown = to; continue; }
                cited &= own.Length > 0; quotes.AddRange(own);
            }
            if (cited) claims.Add(new(text[shown..end].Trim(), [.. quotes.Distinct()])); else omitted = true;
        }
        return omitted || claims.Count == 0 ? (Abstain, [], omitted && spans.Any(s => s.Quotes.Length > 0)) : (Answer, [.. claims], false);
    }
    // After the service worked: the answer stays only while every record it quotes is still readable and reads exactly as it was sent, also its state and its dates.
    public static (string Status, Claim[] Claims, bool Omitted) StillTrue((string Status, Claim[] Claims, bool Omitted) answer, IReadOnlyList<Record> sent, IEnumerable<Record> now)
    {
        var current = now.Select(r => (r.Kind, r.Id, r.Title, r.Text)).ToHashSet();
        return answer.Claims.SelectMany(c => c.Quotes).Select(q => sent[q.Record]).All(r => current.Contains((r.Kind, r.Id, r.Title, r.Text))) ? answer : (Abstain, [], true);
    }
    // The quotations that really stand in a record sent, by position, without repeats. A conversational answer keeps its text also without any.
    public static int[] Cited(IEnumerable<Quote> quotes, IReadOnlyList<Record> records) =>
        [.. quotes.Where(q => q.Record >= 0 && q.Record < records.Count && q.Text.Trim() is { Length: > 0 } t && records[q.Record].Text.Contains(t, StringComparison.Ordinal)).Select(q => q.Record).Distinct().Order()];
    // A sentence ends at its mark. A mark inside a number or an abbreviation can split too early; that only leaves more out, never less.
    private static IEnumerable<(int Start, int End)> Split(string text, int start, int end, bool paragraphs)
    {
        var from = start;
        for (var i = start; i < end; i++)
            if (paragraphs ? text[i] == '\n' : "。！？".Contains(text[i]) || ".!?؟।…".Contains(text[i]) && (i + 1 == end || char.IsWhiteSpace(text[i + 1]) || char.IsUpper(text[i + 1]) || "\"'”’»)]".Contains(text[i + 1]))) { yield return (from, i + 1); from = i + 1; }
        if (from < end) yield return (from, end);
    }
}

// UXF-01 (PO 21.12.2026): a conversation of one person with the assistant, in the side panel of every page. The browser keeps the turns of its session and sends the
// recent ones with each message; the server stores none of them. Readable records are context for the model, not a gate: the answer is shown also when it cites
// none, and every quotation that really stands in a record becomes a link. The answer is still a suggestion and never a decision, an approval or evidence.
public static class CopilotChat
{
    public const string User = "user", Assistant = "assistant";
    public const int MaxTurns = 20, MaxTurnText = 8000, MaxConversation = 40000, MaxRecords = 20, MaxReply = 16000;
    // ANSWER: a whole answer. INCOMPLETE: the length limit cut it. BLOCKED: the service declined or stopped. EMPTY: the service said nothing (the test service without a matching record).
    public const string Answer = "ANSWER", Incomplete = "INCOMPLETE", Blocked = "BLOCKED", Empty = "EMPTY";
    public static readonly string[] Statuses = [Answer, Incomplete, Blocked, Empty];
    // Without an approved company rule the assistant reads these groups. None of them holds health data, personal crew data or safety reports, and ISPS
    // documents are taken out for everybody; a person still reads only the lists the own rights open.
    public static readonly string[] DefaultGroups = CopilotPolicy.Groups;
    public sealed record Turn(string Role, string Text);

    // Null: the request is refused as a whole. Text is trimmed; turns before the first question are dropped (the browser keeps only the recent ones).
    // The turns alternate and the last one is a question of the person.
    public static Turn[]? Normalize(IReadOnlyList<Turn?>? turns)
    {
        if (turns is not { Count: > 0 and <= MaxTurns }) return null;
        var list = new List<Turn>(turns.Count);
        foreach (var turn in turns)
        {
            if (turn is not { Role: User or Assistant, Text: not null }) return null;
            var text = turn.Text.Trim();
            if (text.Length == 0 || text.Length > (turn.Role == User ? CopilotPolicy.MaxQuestion : MaxTurnText) || text.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'))) return null;
            list.Add(new(turn.Role, text));
        }
        var first = list.FindIndex(t => t.Role == User); if (first < 0) return null; list.RemoveRange(0, first);
        if (list[^1].Role != User || list.Sum(t => t.Text.Length) > MaxConversation) return null;
        for (var i = 1; i < list.Count; i++) if (list[i].Role == list[i - 1].Role) return null;
        return [.. list];
    }
    // What the records are ranked with: the last question and the one before it, so that a short follow-up ("and the second one?") keeps its subject.
    public static string Subject(IReadOnlyList<Turn> turns) => string.Join('\n', turns.Where(t => t.Role == User).TakeLast(2).Select(t => t.Text));
    // A reply the length limit stopped before any text (the thinking of the model shares the limit) is INCOMPLETE, never EMPTY: EMPTY tells the person that no record matched.
    // PO6-A: the waiting work (TASKS) always reaches the conversation, up to MaxTasks and the longest waiting first, so a question in any language about
    // what waits for approval is not answered from other records only. The other records are ranked by the question as before. Only these few
    // short rows of lists the person may open are added; each send is audited per group (CopilotSend).
    public const int MaxTasks = 8;
    public static CopilotPolicy.Record[] Pick(IReadOnlyCollection<CopilotPolicy.Record> found, string subject)
    {
        var tasks = found.Where(r => r.Group == CopilotPolicy.Tasks).OrderBy(r => r.RecordedAt ?? DateTimeOffset.MaxValue).ThenBy(r => r.Id).Take(MaxTasks).ToArray();
        return [.. CopilotPolicy.Rank(found.Where(r => r.Group != CopilotPolicy.Tasks), subject).Take(MaxRecords - tasks.Length), .. tasks];
    }
    public static string Status(bool blocked, bool cut, string text) => blocked ? Blocked : cut ? Incomplete : text.Trim().Length == 0 ? Empty : Answer;
}
