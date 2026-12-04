namespace Poseidon.Domain;

// 17.01 §32: questions about records the asking person may read. The answer service is replaceable; the server finds the records, checks every quotation
// and builds every link. An answer is a suggestion: it is stored nowhere and can never be evidence, a decision or an approval.
public static class CopilotPolicy
{
    public const string ReadPermission = "ai.copilot.read";
    // No group has a list of health data, personal crew data or safety reports. DOCUMENTS can hold ISPS-restricted documents; the server takes them out for everybody.
    public const string Documents = "DOCUMENTS", Certificates = "CERTIFICATES", Maintenance = "MAINTENANCE", Voyages = "VOYAGES", Cargo = "CARGO", Learning = "LEARNING";
    public static readonly string[] Groups = [Documents, Certificates, Maintenance, Voyages, Cargo, Learning];
    public const string Anthropic = "ANTHROPIC", TestExtract = "TEST_EXTRACT";
    public static readonly string[] Providers = [Anthropic, TestExtract];
    public const string Answer = "ANSWER", Abstain = "ABSTAIN", Blocked = "BLOCKED";
    public static readonly string[] Statuses = [Answer, Abstain, Blocked];
    public const int MaxQuestion = 2000, MaxRecords = 40, MaxRecordText = 1500, MaxClaims = 40, MaxClaim = 4000;

    public sealed record Record(string Group, string Kind, Guid Id, Guid? VesselId, string Title, string Text, DateTimeOffset? RecordedAt, string Href);
    // Record is a position in the list of records the server sent; Text is what the service says it read there.
    public sealed record Quote(int Record, string Text);
    // A service returns its text in pieces that can end in the middle of a sentence. Only whole paragraphs become claims.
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

    // 17.01: a statement without a source is no answer. A paragraph is kept or left out as a whole, because half of a sentence can say the opposite. It is kept
    // only when every sentence in it has a quotation that really stands in the record. The reader is told when something was left out.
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
            var quotes = new List<Quote>(); var cited = end - start <= MaxClaim && claims.Count < MaxClaims;
            foreach (var (from, to) in Split(text, start, end, paragraphs: false).Where(x => told(x.Start, x.End)))
            {
                Quote[] own = [.. spans.Where(s => Math.Max(s.Start, from) < Math.Min(s.End, to) && told(Math.Max(s.Start, from), Math.Min(s.End, to))).SelectMany(s => s.Quotes)];
                cited &= own.Length > 0; quotes.AddRange(own);
            }
            if (cited) claims.Add(new(text[start..end].Trim(), [.. quotes.Distinct()])); else omitted = true;
        }
        return (claims.Count == 0 ? Abstain : Answer, [.. claims], omitted);
    }
    // After the service worked: a paragraph stays only while every record it quotes is still readable and still says the quoted words.
    public static (string Status, Claim[] Claims, bool Omitted) StillTrue((string Status, Claim[] Claims, bool Omitted) answer, IReadOnlyList<Record> sent, IEnumerable<Record> now)
    {
        var current = now.GroupBy(r => (r.Kind, r.Id)).ToDictionary(g => g.Key, g => g.First().Text);
        Claim[] kept = [.. answer.Claims.Where(c => c.Quotes.All(q => current.TryGetValue((sent[q.Record].Kind, sent[q.Record].Id), out var text) && text.Contains(q.Text, StringComparison.Ordinal)))];
        return kept.Length == answer.Claims.Length ? answer : (kept.Length == 0 ? Abstain : Answer, kept, true);
    }
    // A sentence ends at its mark. A mark inside a number or an abbreviation can split too early; that only leaves more out, never less.
    private static IEnumerable<(int Start, int End)> Split(string text, int start, int end, bool paragraphs)
    {
        var from = start;
        for (var i = start; i < end; i++)
            if (paragraphs ? text[i] == '\n' : "。！？".Contains(text[i]) || ".!?؟।…".Contains(text[i]) && (i + 1 == end || char.IsWhiteSpace(text[i + 1]) || char.IsUpper(text[i + 1]) || "\"'”’»)]".Contains(text[i + 1]))) { yield return (from, i + 1); from = i + 1; }
        if (from < end) yield return (from, end);
    }
}
