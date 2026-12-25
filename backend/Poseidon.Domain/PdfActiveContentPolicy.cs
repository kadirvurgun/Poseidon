using System.IO.Compression;
using System.Text;

namespace Poseidon.Domain;

// SEC-HARDEN-FILES (F07-03): screen for PDF active content before a file is accepted. clamd knows signatures only; a PDF can
// carry script (/JavaScript, /JS), launch and remote go-to actions, embedded files, rich media, XFA forms, form submission or
// import, renditions and automatic actions (/AA, an /OpenAction that is an action instead of a page destination). Such a file
// is refused. The screen reads the object syntax only: names are decoded (#xx escapes), literal and hex strings and comments
// are skipped, stream data is skipped (binary bytes are never read as names) and object streams (/Type /ObjStm) are inflated
// under a fixed budget, because objects inside them are otherwise invisible. Whatever cannot be read (an object stream with
// another filter or decode parameters, a damaged stream, a missing endstream, an over-budget inflation, an /OpenAction whose
// target cannot be resolved to a destination array) is refused: unknown is never accepted. Nothing is rendered or executed.
public static class PdfActiveContentPolicy
{
    public const long MaxInflatedBytes = 16 * 1024 * 1024;
    public const string ActiveContent = "pdf_active_content", Unreadable = "pdf_unreadable";
    private static readonly HashSet<string> Blocked = new(StringComparer.Ordinal)
    {
        "JavaScript", "JS", "Launch", "EmbeddedFile", "EmbeddedFiles", "RichMedia", "XFA", "SubmitForm", "ImportData", "GoToE", "GoToR", "Rendition", "AA"
    };
    private static readonly HashSet<string> Filters = new(StringComparer.Ordinal)
    {
        "FlateDecode", "Fl", "ASCIIHexDecode", "AHx", "ASCII85Decode", "A85", "LZWDecode", "LZW", "RunLengthDecode", "RL",
        "CCITTFaxDecode", "CCF", "DCTDecode", "DCT", "JBIG2Decode", "JPXDecode", "Crypt"
    };
    private static readonly byte[] EndStream = Encoding.ASCII.GetBytes("endstream");

    private sealed class State
    {
        public string? Reason;
        public long Inflated;
        public readonly List<int> OpenActionTargets = [];
        public readonly Dictionary<int, HashSet<byte>> ObjectStarts = [];
        public void Start(int number, byte first) { if (!ObjectStarts.TryGetValue(number, out var set)) ObjectStarts[number] = set = []; set.Add(first); }
    }

    // Null when no active content was found; otherwise ActiveContent or Unreadable.
    public static string? Inspect(byte[] pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        var state = new State();
        Scan(pdf, state, nested: false);
        if (state.Reason != null) return state.Reason;
        // An automatic open action is allowed only as a page destination (an array), never as an action dictionary.
        foreach (var target in state.OpenActionTargets)
            if (!state.ObjectStarts.TryGetValue(target, out var starts) || starts.Any(b => b != (byte)'[')) return ActiveContent;
        return null;
    }

    private static bool Space(byte b) => b is 0 or 9 or 10 or 12 or 13 or 32;
    private static bool Delimiter(byte b) => b is (byte)'(' or (byte)')' or (byte)'<' or (byte)'>' or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)'/' or (byte)'%';
    private static bool Integer(string? token) => token is { Length: > 0 and <= 9 } && token.All(char.IsAsciiDigit);
    private static int Hex(byte b) => b switch { >= (byte)'0' and <= (byte)'9' => b - '0', >= (byte)'a' and <= (byte)'f' => b - 'a' + 10, >= (byte)'A' and <= (byte)'F' => b - 'A' + 10, _ => -1 };
    private static int SkipSpace(byte[] d, int i) { while (i < d.Length && Space(d[i])) i++; return i; }

    private static void Scan(byte[] d, State state, bool nested)
    {
        // A tiny token window: the two previous tokens find "n g obj" and "n g R"; dictionary names and integers since the
        // last "obj" describe the stream that follows it.
        string? previous = null, beforePrevious = null, lastName = null;
        var names = new HashSet<string>(StringComparer.Ordinal); var integers = new Dictionary<string, int>(StringComparer.Ordinal);
        var openAction = 0; // 0 none, 1 expecting the value, 2 saw an object number, 3 saw object and generation numbers
        var openActionNumber = 0;
        var i = 0;
        while (i < d.Length && state.Reason == null)
        {
            var b = d[i];
            if (Space(b)) { i++; continue; }
            if (b == (byte)'%') { while (i < d.Length && d[i] is not (10 or 13)) i++; continue; }
            string token;
            if (b == (byte)'(')
            {
                var depth = 0;
                for (; i < d.Length; i++)
                {
                    if (d[i] == (byte)'\\') { i++; continue; }
                    if (d[i] == (byte)'(') depth++;
                    else if (d[i] == (byte)')' && --depth == 0) { i++; break; }
                }
                token = "(string)";
            }
            else if (b == (byte)'<' && i + 1 < d.Length && d[i + 1] == (byte)'<') { i += 2; token = "<<"; }
            else if (b == (byte)'>' && i + 1 < d.Length && d[i + 1] == (byte)'>') { i += 2; token = ">>"; }
            else if (b == (byte)'<') { while (i < d.Length && d[i] != (byte)'>') i++; i++; token = "<hex>"; }
            else if (b is (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)'>' or (byte)')') { i++; token = ((char)b).ToString(); }
            else if (b == (byte)'/')
            {
                var name = new StringBuilder(); i++;
                while (i < d.Length && !Space(d[i]) && !Delimiter(d[i]))
                {
                    if (d[i] == (byte)'#' && i + 2 < d.Length && Hex(d[i + 1]) >= 0 && Hex(d[i + 2]) >= 0) { name.Append((char)(Hex(d[i + 1]) * 16 + Hex(d[i + 2]))); i += 3; }
                    else name.Append((char)d[i++]);
                }
                token = "/" + name;
            }
            else
            {
                var start = i;
                while (i < d.Length && !Space(d[i]) && !Delimiter(d[i])) i++;
                token = Encoding.Latin1.GetString(d, start, i - start);
            }

            // Open action value: a destination array is accepted; an inline dictionary is refused; a reference is resolved later.
            if (openAction == 1) { if (token == "[") openAction = 0; else if (Integer(token)) { openAction = 2; openActionNumber = int.Parse(token, System.Globalization.CultureInfo.InvariantCulture); } else { state.Reason = ActiveContent; break; } }
            else if (openAction == 2) { if (Integer(token)) openAction = 3; else { state.Reason = ActiveContent; break; } }
            else if (openAction == 3) { if (token == "R") { state.OpenActionTargets.Add(openActionNumber); openAction = 0; } else { state.Reason = ActiveContent; break; } }

            if (token[0] == '/')
            {
                var name = token[1..];
                if (Blocked.Contains(name)) { state.Reason = ActiveContent; break; }
                if (name == "OpenAction") openAction = 1;
                names.Add(name); lastName = name;
            }
            else
            {
                if (lastName is "First" or "N" && Integer(token)) integers[lastName] = int.Parse(token, System.Globalization.CultureInfo.InvariantCulture);
                lastName = null;
                if (token == "obj" && Integer(previous) && Integer(beforePrevious))
                {
                    var first = SkipSpace(d, i);
                    if (first < d.Length) state.Start(int.Parse(beforePrevious!, System.Globalization.CultureInfo.InvariantCulture), d[first]);
                    names.Clear(); integers.Clear();
                }
                else if (token == "stream")
                {
                    // Inflated object streams never contain streams of their own.
                    if (nested) { state.Reason = Unreadable; break; }
                    if (i < d.Length && d[i] == 13) i++;
                    if (i < d.Length && d[i] == 10) i++;
                    var end = d.AsSpan(i).IndexOf(EndStream);
                    if (end < 0) { state.Reason = Unreadable; break; }
                    if (names.Contains("ObjStm")) ObjectStream(d.AsSpan(i, end).ToArray(), names, integers, state); // trailing EOL bytes are ignored by the inflater
                    i += end + EndStream.Length;
                    names.Clear(); integers.Clear();
                }
            }
            beforePrevious = previous; previous = token;
        }
        if (state.Reason == null && openAction != 0) state.Reason = ActiveContent;
    }

    private static void ObjectStream(byte[] data, HashSet<string> names, Dictionary<string, int> integers, State state)
    {
        var filters = names.Where(Filters.Contains).ToArray();
        byte[] content;
        if (filters.Length == 0 && !names.Contains("DecodeParms") && !names.Contains("DP")) content = data;
        else if (filters.Length == 1 && filters[0] is "FlateDecode" or "Fl" && !names.Contains("DecodeParms") && !names.Contains("DP"))
        {
            try
            {
                using var input = new ZLibStream(new MemoryStream(data, false), CompressionMode.Decompress);
                using var output = new MemoryStream();
                var buffer = new byte[65536]; int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    state.Inflated += read;
                    if (state.Inflated > MaxInflatedBytes) { state.Reason = Unreadable; return; }
                    output.Write(buffer, 0, read);
                }
                content = output.ToArray();
            }
            catch (InvalidDataException) { state.Reason = Unreadable; return; }
        }
        else { state.Reason = Unreadable; return; }
        if (!integers.TryGetValue("First", out var firstOffset) || !integers.TryGetValue("N", out var count) || firstOffset > content.Length || count is < 0 or > 100_000) { state.Reason = Unreadable; return; }
        // Header: N pairs of object number and offset (relative to /First), so open action targets inside it can be resolved.
        var header = Encoding.Latin1.GetString(content, 0, firstOffset).Split((char[])[' ', '\r', '\n', '\t', '\f', '\0'], StringSplitOptions.RemoveEmptyEntries);
        if (header.Length < count * 2) { state.Reason = Unreadable; return; }
        for (var k = 0; k < count; k++)
        {
            if (!int.TryParse(header[2 * k], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number) ||
                !int.TryParse(header[2 * k + 1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var offset) ||
                firstOffset + (long)offset >= content.Length) { state.Reason = Unreadable; return; }
            var at = SkipSpace(content, firstOffset + offset);
            if (at < content.Length) state.Start(number, content[at]);
        }
        Scan(content, state, nested: true);
    }
}
