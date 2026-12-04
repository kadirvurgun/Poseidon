namespace Poseidon.Domain;

// 17.01 §32: questions about records the asking person may read. The answer service is replaceable; the server finds the records, checks every citation
// and builds every link. An answer is a suggestion: it is stored nowhere and can never be evidence, a decision or an approval.
public static class CopilotPolicy
{
    public const string ReadPermission = "ai.copilot.read";
    // Groups without health data, personal crew data, safety reports or security documents; those are never sent to an answer service.
    public const string Documents = "DOCUMENTS", Certificates = "CERTIFICATES", Maintenance = "MAINTENANCE", Voyages = "VOYAGES", Cargo = "CARGO", Learning = "LEARNING";
    public static readonly string[] Groups = [Documents, Certificates, Maintenance, Voyages, Cargo, Learning];
    public const string Anthropic = "ANTHROPIC", TestExtract = "TEST_EXTRACT";
    public static readonly string[] Providers = [Anthropic, TestExtract];
    public const string Answer = "ANSWER", Abstain = "ABSTAIN", Blocked = "BLOCKED";
    public static readonly string[] Statuses = [Answer, Abstain, Blocked];
    public const int MaxQuestion = 2000, MaxRecords = 40, MaxRecordText = 1500, MaxClaims = 40, MaxClaim = 4000;

    public sealed record Record(string Group, string Kind, Guid Id, Guid? VesselId, string Title, string Text, DateTimeOffset? RecordedAt, string Href);
    // Sources are positions in the list of records the server sent. Anything else a service returns is ignored.
    public sealed record Claim(string Text, int[] Sources);

    public static string[] Words(string question) => [.. question.ToLowerInvariant().Split([.. question.Where(c => !char.IsLetterOrDigit(c)).Distinct()], StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 3).Distinct(StringComparer.Ordinal).Take(40)];
    public static int Score(Record r, IReadOnlyCollection<string> words)
    {
        string title = r.Title.ToLowerInvariant(), text = r.Text.ToLowerInvariant();
        return words.Sum(w => (title.Contains(w, StringComparison.Ordinal) ? 2 : 0) + (text.Contains(w, StringComparison.Ordinal) ? 1 : 0));
    }
    // The best matching records first; without a match the newest ones of every group, so that a question in other words still has sources.
    public static Record[] Rank(IEnumerable<Record> records, string question)
    {
        var words = Words(question);
        return [.. records.OrderByDescending(r => Score(r, words)).ThenByDescending(r => r.RecordedAt).ThenBy(r => r.Id).Take(MaxRecords)];
    }
    // 17.01: a statement without a source is no answer. It is left out, and the reader is told so; without any statement that has a source there is no answer.
    public static (string Status, Claim[] Claims, bool Omitted) Check(IReadOnlyCollection<Claim> claims, int records)
    {
        Claim[] told = [.. claims.Select(c => new Claim(c.Text.Trim(), [.. c.Sources.Where(s => s >= 0 && s < records).Distinct().Order()])).Where(c => c.Text.Any(char.IsLetterOrDigit))];
        Claim[] cited = [.. told.Where(c => c.Sources.Length > 0 && c.Text.Length <= MaxClaim).Take(MaxClaims)];
        return cited.Length == 0 ? (Abstain, [], told.Length > 0) : (Answer, cited, cited.Length < told.Length);
    }
}
