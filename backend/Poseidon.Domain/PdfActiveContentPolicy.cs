using System.IO.Compression;
using System.Text;

namespace Poseidon.Domain;

// SEC-HARDEN-FILES (F07-03): screen for PDF active content before a file is accepted. clamd knows signatures only; a PDF can
// carry script (/JavaScript, /JS), launch and remote go-to actions, embedded files, rich media, XFA forms, form submission or
// import and renditions. Such a file is refused. The screen reads the object syntax only: names are decoded (#xx escapes),
// literal and hex strings and comments are skipped as data, stream data is skipped (binary bytes are never read as names) and
// object streams (/Type /ObjStm) are inflated under a fixed budget, because objects inside them are otherwise invisible.
// Whatever cannot be read (an object stream with another filter or decode parameters, a damaged stream, a missing endstream,
// an over-budget inflation) is refused: unknown is never accepted. Nothing is rendered or executed.
//
// QA M2 (25.12.2026), automatic actions are judged by what they do, not by their presence:
// - /OpenAction: a destination array, or an action dictionary /S /GoTo with a /D and no /Next (Word/LibreOffice exports).
// - /AA (page, field and widget additional actions, often formatting): every action in it must be resolvable and of a
//   passive type (GoTo, Named, ResetForm, Hide, SetOCGState, Thread, Trans, URI) with no /Next chain. Script, launch, form
//   submission and import are refused anywhere in the file anyway; a URI whose value is a javascript:/vbscript:/data:
//   address is refused anywhere too.
// - Encryption (/Encrypt in a trailer or cross-reference stream): object syntax stays readable, so the file is screened as
//   usual. Strings and stream data are encrypted, so an object stream (which would need the decryption key) cannot be
//   read and an /AA URI action cannot be checked: then the distinct Encrypted code is returned, never acceptance. The
//   empty-user-password decryption is not implemented (RC4/AESV2/AESV3 key derivation) on purpose.
public static class PdfActiveContentPolicy
{
    public const long MaxInflatedBytes = 16 * 1024 * 1024;
    public const string ActiveContent = "pdf_active_content", Unreadable = "pdf_unreadable", Encrypted = "pdf_encrypted";
    private const int MaxParseDepth = 32, MaxParseTokens = 20_000, MaxReferenceHops = 4;
    private static readonly HashSet<string> Blocked = new(StringComparer.Ordinal)
    {
        "JavaScript", "JS", "Launch", "EmbeddedFile", "EmbeddedFiles", "RichMedia", "XFA", "SubmitForm", "ImportData", "GoToE", "GoToR", "Rendition"
    };
    // Action types an additional action (/AA) may carry: none runs code, sends data or opens another file.
    private static readonly HashSet<string> PassiveActions = new(StringComparer.Ordinal)
    {
        "GoTo", "Named", "ResetForm", "Hide", "SetOCGState", "Thread", "Trans", "URI"
    };
    private static readonly HashSet<string> Filters = new(StringComparer.Ordinal)
    {
        "FlateDecode", "Fl", "ASCIIHexDecode", "AHx", "ASCII85Decode", "A85", "LZWDecode", "LZW", "RunLengthDecode", "RL",
        "CCITTFaxDecode", "CCF", "DCTDecode", "DCT", "JBIG2Decode", "JPXDecode", "Crypt"
    };
    private static readonly string[] ScriptSchemes = ["javascript:", "vbscript:", "data:"];
    private static readonly byte[] EndStream = Encoding.ASCII.GetBytes("endstream");

    private enum Kind { Name, Integer, Other, Literal, Hex, DictOpen, DictClose, ArrayOpen, ArrayClose, Brace }
    private readonly record struct Token(Kind Kind, string Text, int Start, int End);

    // The value positions of the automatic-action keys and every object's start ("n g obj", or an object stream's header).
    private sealed class State(bool inflate)
    {
        public readonly bool Inflate = inflate;
        public string? Reason;
        public long Inflated;
        public bool Encrypted;
        public int ObjectStreams;
        public readonly List<(byte[] Data, int At)> OpenActions = [], AdditionalActions = [];
        public readonly Dictionary<int, List<(byte[] Data, int At)>> Objects = [];
        public void Start(int number, byte[] data, int at) { if (!Objects.TryGetValue(number, out var list)) Objects[number] = list = []; list.Add((data, at)); }
    }

    // Null when no active content was found; otherwise ActiveContent, Unreadable or Encrypted.
    public static string? Inspect(byte[] pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        // The first pass reads the top-level syntax only: it finds /Encrypt (the trailer is at the end) before any object stream
        // is opened, so ciphertext is never inflated and read as if it were the objects a reader sees.
        var probe = new State(inflate: false);
        Scan(pdf, probe, nested: false);
        if (probe.Reason != null) return probe.Reason;
        if (probe.Encrypted) return probe.ObjectStreams > 0 ? Encrypted : Verify(probe);
        if (probe.ObjectStreams == 0) return Verify(probe);
        var state = new State(inflate: true);
        Scan(pdf, state, nested: false);
        return state.Reason ?? Verify(state);
    }

    private static bool Space(byte b) => b is 0 or 9 or 10 or 12 or 13 or 32;
    private static bool Delimiter(byte b) => b is (byte)'(' or (byte)')' or (byte)'<' or (byte)'>' or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)'/' or (byte)'%';
    private static bool IsInteger(string? token) => token is { Length: > 0 and <= 9 } && token.All(char.IsAsciiDigit);
    private static int Hex(byte b) => b switch { >= (byte)'0' and <= (byte)'9' => b - '0', >= (byte)'a' and <= (byte)'f' => b - 'a' + 10, >= (byte)'A' and <= (byte)'F' => b - 'A' + 10, _ => -1 };
    private static int SkipSpace(byte[] d, int i) { while (i < d.Length && Space(d[i])) i++; return i; }
    private static int Int(string s) => int.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

    // The next token from i (spaces and comments skipped); null at the end of the data.
    private static Token? Next(byte[] d, ref int i)
    {
        while (i < d.Length)
        {
            if (Space(d[i])) { i++; continue; }
            if (d[i] == (byte)'%') { while (i < d.Length && d[i] is not (10 or 13)) i++; continue; }
            break;
        }
        if (i >= d.Length) return null;
        var start = i; var b = d[i];
        if (b == (byte)'(')
        {
            var depth = 0;
            for (; i < d.Length; i++)
            {
                if (d[i] == (byte)'\\') { i++; continue; }
                if (d[i] == (byte)'(') depth++;
                else if (d[i] == (byte)')' && --depth == 0) { i++; break; }
            }
            return new(Kind.Literal, "(string)", start, Math.Min(i, d.Length));
        }
        if (b == (byte)'<' && i + 1 < d.Length && d[i + 1] == (byte)'<') { i += 2; return new(Kind.DictOpen, "<<", start, i); }
        if (b == (byte)'>' && i + 1 < d.Length && d[i + 1] == (byte)'>') { i += 2; return new(Kind.DictClose, ">>", start, i); }
        if (b == (byte)'<') { while (i < d.Length && d[i] != (byte)'>') i++; i = Math.Min(i + 1, d.Length); return new(Kind.Hex, "<hex>", start, i); }
        if (b == (byte)'[') { i++; return new(Kind.ArrayOpen, "[", start, i); }
        if (b == (byte)']') { i++; return new(Kind.ArrayClose, "]", start, i); }
        if (b is (byte)'{' or (byte)'}' or (byte)'>' or (byte)')') { i++; return new(Kind.Brace, ((char)b).ToString(), start, i); }
        if (b == (byte)'/')
        {
            var name = new StringBuilder(); i++;
            while (i < d.Length && !Space(d[i]) && !Delimiter(d[i]))
            {
                if (d[i] == (byte)'#' && i + 2 < d.Length && Hex(d[i + 1]) >= 0 && Hex(d[i + 2]) >= 0) { name.Append((char)(Hex(d[i + 1]) * 16 + Hex(d[i + 2]))); i += 3; }
                else name.Append((char)d[i++]);
            }
            return new(Kind.Name, name.ToString(), start, i);
        }
        while (i < d.Length && !Space(d[i]) && !Delimiter(d[i])) i++;
        var text = Encoding.Latin1.GetString(d, start, i - start);
        return new(IsInteger(text) ? Kind.Integer : Kind.Other, text, start, i);
    }

    // The bytes of a literal or hex string token (escapes and octal codes decoded).
    private static byte[] StringBytes(byte[] d, Token t)
    {
        var output = new List<byte>();
        if (t.Kind == Kind.Hex)
        {
            var high = -1;
            for (var k = t.Start + 1; k < t.End - 1; k++)
            {
                var v = Hex(d[k]); if (v < 0) continue;
                if (high < 0) high = v; else { output.Add((byte)(high * 16 + v)); high = -1; }
            }
            if (high >= 0) output.Add((byte)(high * 16));
            return [.. output];
        }
        for (var k = t.Start + 1; k < t.End - 1; k++)
        {
            if (d[k] != (byte)'\\') { output.Add(d[k]); continue; }
            if (++k >= t.End - 1) break;
            var c = d[k];
            if (c is >= (byte)'0' and <= (byte)'7')
            {
                var v = c - '0';
                for (var n = 0; n < 2 && k + 1 < t.End - 1 && d[k + 1] is >= (byte)'0' and <= (byte)'7'; n++) v = v * 8 + (d[++k] - '0');
                output.Add((byte)v);
            }
            else if (c is 10 or 13) { if (c == 13 && k + 1 < t.End - 1 && d[k + 1] == 10) k++; }
            else output.Add(c switch { (byte)'n' => 10, (byte)'r' => 13, (byte)'t' => 9, (byte)'b' => 8, (byte)'f' => 12, _ => c });
        }
        return [.. output];
    }

    // A URI that runs script when followed. Leading spaces and control characters are ignored, as browsers ignore them.
    private static bool ScriptUri(byte[] value)
    {
        var text = Encoding.Latin1.GetString(value).TrimStart((char[])[.. Enumerable.Range(0, 33).Select(c => (char)c)]);
        var compact = new string(text.Where(c => c is not ('\t' or '\n' or '\r')).ToArray());
        return ScriptSchemes.Any(s => compact.StartsWith(s, StringComparison.OrdinalIgnoreCase));
    }

    private static void Scan(byte[] d, State state, bool nested)
    {
        // A tiny token window: the two previous tokens find "n g obj"; dictionary names and integers since the last "obj"
        // describe the stream that follows it.
        string? previous = null, beforePrevious = null, lastName = null;
        var names = new HashSet<string>(StringComparer.Ordinal); var integers = new Dictionary<string, int>(StringComparer.Ordinal);
        var i = 0;
        while (state.Reason == null && Next(d, ref i) is { } token)
        {
            if (token.Kind == Kind.Name)
            {
                var name = token.Text;
                if (Blocked.Contains(name)) { state.Reason = ActiveContent; break; }
                if (name == "OpenAction") state.OpenActions.Add((d, i));
                else if (name == "AA") state.AdditionalActions.Add((d, i));
                else if (name == "Encrypt") state.Encrypted = true;
                names.Add(name); lastName = name;
            }
            else
            {
                if (token.Kind is Kind.Literal or Kind.Hex && lastName == "URI" && !state.Encrypted && ScriptUri(StringBytes(d, token))) { state.Reason = ActiveContent; break; }
                if (lastName is "First" or "N" && token.Kind == Kind.Integer) integers[lastName] = Int(token.Text);
                lastName = null;
                if (token.Text == "obj" && IsInteger(previous) && IsInteger(beforePrevious))
                {
                    state.Start(Int(beforePrevious!), d, i);
                    names.Clear(); integers.Clear();
                }
                else if (token.Text == "stream")
                {
                    // Inflated object streams never contain streams of their own.
                    if (nested) { state.Reason = Unreadable; break; }
                    if (i < d.Length && d[i] == 13) i++;
                    if (i < d.Length && d[i] == 10) i++;
                    var end = d.AsSpan(i).IndexOf(EndStream);
                    if (end < 0) { state.Reason = Unreadable; break; }
                    if (names.Contains("ObjStm"))
                    {
                        state.ObjectStreams++;
                        if (state.Inflate) ObjectStream(d.AsSpan(i, end).ToArray(), names, integers, state); // trailing EOL bytes are ignored by the inflater
                    }
                    i += end + EndStream.Length;
                    names.Clear(); integers.Clear();
                }
            }
            beforePrevious = previous; previous = token.Kind == Kind.Name ? "/" + token.Text : token.Text;
        }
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
        // Header: N pairs of object number and offset (relative to /First), so automatic-action targets inside it can be resolved.
        var header = Encoding.Latin1.GetString(content, 0, firstOffset).Split((char[])[' ', '\r', '\n', '\t', '\f', '\0'], StringSplitOptions.RemoveEmptyEntries);
        if (header.Length < count * 2) { state.Reason = Unreadable; return; }
        for (var k = 0; k < count; k++)
        {
            if (!int.TryParse(header[2 * k], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number) ||
                !int.TryParse(header[2 * k + 1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var offset) ||
                firstOffset + (long)offset >= content.Length) { state.Reason = Unreadable; return; }
            state.Start(number, content, firstOffset + offset);
        }
        Scan(content, state, nested: true);
    }

    // ---- Automatic actions ----
    private abstract record Value;
    private sealed record Dict(Dictionary<string, Value> Entries) : Value;
    private sealed record Arr(List<Value> Items) : Value;
    private sealed record Ref(int Number) : Value;
    private sealed record NameValue(string Name) : Value;
    private sealed record Atom : Value;

    // A bounded parse of one object value. Null: not a well-formed value (a duplicate dictionary key counts as malformed,
    // because readers disagree on which one wins).
    private static Value? Parse(byte[] d, ref int i, int depth, ref int budget)
    {
        if (depth > MaxParseDepth || --budget < 0 || Next(d, ref i) is not { } t) return null;
        switch (t.Kind)
        {
            case Kind.DictOpen:
                var entries = new Dictionary<string, Value>(StringComparer.Ordinal);
                while (true)
                {
                    var at = i;
                    if (--budget < 0 || Next(d, ref i) is not { } key) return null;
                    if (key.Kind == Kind.DictClose) return new Dict(entries);
                    if (key.Kind != Kind.Name) { i = at; return null; }
                    if (Parse(d, ref i, depth + 1, ref budget) is not { } value || !entries.TryAdd(key.Text, value)) return null;
                }
            case Kind.ArrayOpen:
                var items = new List<Value>();
                while (true)
                {
                    var at = i;
                    if (--budget < 0 || Next(d, ref i) is not { } peek) return null;
                    if (peek.Kind == Kind.ArrayClose) return new Arr(items);
                    i = at;
                    if (Parse(d, ref i, depth + 1, ref budget) is not { } item) return null;
                    items.Add(item);
                }
            case Kind.Integer:
                var after = i;
                if (Next(d, ref after) is { Kind: Kind.Integer } && Next(d, ref after) is { Text: "R" }) { i = after; return new Ref(Int(t.Text)); }
                return new Atom();
            case Kind.Name: return new NameValue(t.Text);
            case Kind.DictClose or Kind.ArrayClose: return null;
            default: return new Atom();
        }
    }

    private static Value? ParseAt(byte[] d, int at) { var i = at; var budget = MaxParseTokens; return Parse(d, ref i, 0, ref budget); }

    // Every value an indirect reference can stand for (each definition of the object, incremental updates included); an
    // unresolvable reference yields nothing, which the callers treat as unverifiable.
    private static List<Value> Resolve(State state, Value? value, int hops = MaxReferenceHops)
    {
        if (value is not Ref r) return value == null ? [] : [value];
        if (hops == 0 || !state.Objects.TryGetValue(r.Number, out var places)) return [];
        var all = new List<Value>();
        foreach (var (data, at) in places)
        {
            var resolved = Resolve(state, ParseAt(data, at), hops - 1);
            if (resolved.Count == 0) return [];
            all.AddRange(resolved);
        }
        return all;
    }

    private static string? ActionType(Dict action) => action.Entries.TryGetValue("S", out var s) && s is NameValue n ? n.Name : null;

    private static string? Verify(State state)
    {
        foreach (var (data, at) in state.OpenActions)
        {
            var targets = Resolve(state, ParseAt(data, at));
            if (targets.Count == 0) return ActiveContent;
            foreach (var target in targets)
                if (!(target is Arr || target is Dict a && ActionType(a) == "GoTo" && a.Entries.ContainsKey("D") && !a.Entries.ContainsKey("Next"))) return ActiveContent;
        }
        foreach (var (data, at) in state.AdditionalActions)
        {
            var holders = Resolve(state, ParseAt(data, at));
            if (holders.Count == 0) return ActiveContent;
            foreach (var holder in holders)
            {
                if (holder is not Dict triggers) return ActiveContent;
                foreach (var trigger in triggers.Entries.Values)
                {
                    var actions = Resolve(state, trigger);
                    if (actions.Count == 0) return ActiveContent;
                    foreach (var action in actions)
                    {
                        if (action is not Dict a || ActionType(a) is not { } type || !PassiveActions.Contains(type) || a.Entries.ContainsKey("Next")) return ActiveContent;
                        // The URI string of an encrypted file is ciphertext: it cannot be checked for a script address.
                        if (type == "URI" && state.Encrypted) return Encrypted;
                    }
                }
            }
        }
        return null;
    }
}
