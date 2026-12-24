using System.Globalization;
using System.Text;

namespace Poseidon.Domain;

// A small, dependency-free PDF 1.4 writer for server-side record exports (NP-04): text lines only, the two standard Type 1 fonts Helvetica and Courier, A4 landscape by default.
// Text outside printable ASCII is written in a plain Latin transliteration, so no font embedding is needed; the CSV copy keeps the exact UTF-8 text.
public static class SimplePdf
{
    public sealed record Line(double X, double Y, double Size, bool Mono, string Text);

    public static string Ascii(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var map = new Dictionary<char, string> { ['ç'] = "c", ['Ç'] = "C", ['ğ'] = "g", ['Ğ'] = "G", ['ı'] = "i", ['İ'] = "I", ['ö'] = "o", ['Ö'] = "O", ['ş'] = "s", ['Ş'] = "S", ['ü'] = "u", ['Ü'] = "U",
            ['ä'] = "a", ['Ä'] = "A", ['é'] = "e", ['è'] = "e", ['É'] = "E", ['á'] = "a", ['í'] = "i", ['ó'] = "o", ['ú'] = "u", ['ñ'] = "n", ['ß'] = "ss", ['–'] = "-", ['—'] = "-", ['’'] = "'", ['·'] = "-" };
        var result = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormC))
            if (c >= ' ' && c <= '~') result.Append(c); else if (map.TryGetValue(c, out var s)) result.Append(s); else if (!char.IsControl(c)) result.Append('?');
        return result.ToString();
    }

    private static string Escape(string text) => Ascii(text).Replace("\\", "\\\\", StringComparison.Ordinal).Replace("(", "\\(", StringComparison.Ordinal).Replace(")", "\\)", StringComparison.Ordinal);

    public static byte[] Document(IReadOnlyList<IReadOnlyList<Line>> pages, double width = 842, double height = 595)
    {
        if (pages.Count == 0) pages = [[]];
        var objects = new List<string>();
        string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
        // 1 catalog, 2 page tree, 3 Helvetica, 4 Courier, then a page and its content per page.
        var kids = string.Join(' ', Enumerable.Range(0, pages.Count).Select(i => $"{5 + i * 2} 0 R"));
        objects.Add("<< /Type /Catalog /Pages 2 0 R >>");
        objects.Add($"<< /Type /Pages /Kids [{kids}] /Count {pages.Count} >>");
        objects.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        objects.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Courier /Encoding /WinAnsiEncoding >>");
        for (var i = 0; i < pages.Count; i++)
        {
            var content = new StringBuilder();
            foreach (var line in pages[i])
                content.Append("BT /").Append(line.Mono ? "F2 " : "F1 ").Append(N(line.Size)).Append(" Tf ").Append(N(line.X)).Append(' ').Append(N(line.Y)).Append(" Td (").Append(Escape(line.Text)).Append(") Tj ET\n");
            var stream = content.ToString();
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {N(width)} {N(height)}] /Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents {6 + i * 2} 0 R >>");
            objects.Add($"<< /Length {Encoding.ASCII.GetByteCount(stream)} >>\nstream\n{stream}endstream");
        }
        var output = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Count; i++) { offsets.Add(Encoding.ASCII.GetByteCount(output.ToString())); output.Append(i + 1).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n"); }
        var xref = Encoding.ASCII.GetByteCount(output.ToString());
        output.Append("xref\n0 ").Append(objects.Count + 1).Append("\n0000000000 65535 f \n");
        foreach (var o in offsets) output.Append(o.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        output.Append("trailer\n<< /Size ").Append(objects.Count + 1).Append(" /Root 1 0 R >>\nstartxref\n").Append(xref).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(output.ToString());
    }
}
