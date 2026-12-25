using System.IO.Compression;
using System.Text;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// SEC-HARDEN-FILES: content checks of uploaded bytes. PDF active content (F07-03), JPEG pixel bound and location metadata
// (F07-02) and the actual inflated size of a spreadsheet import (F07-05). Synthetic bytes only.
[Trait("Requirement", "SEC-HARDEN-FILES")]
public sealed class FileContentHardeningTests
{
    private static byte[] Ascii(string s) => Encoding.ASCII.GetBytes(s);

    private static byte[] Pdf(string body) => Ascii("%PDF-1.7\n" + body + "\ntrailer << /Root 1 0 R >>\n%%EOF\n");

    [Fact]
    public void A_plain_pdf_without_active_content_is_accepted()
    {
        Assert.Null(PdfActiveContentPolicy.Inspect(Pdf("1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n2 0 obj << /Type /Pages /Kids [] /Count 0 >> endobj")));
        Assert.Null(PdfActiveContentPolicy.Inspect(Pdf("1 0 obj << /Type /Catalog /OpenAction [3 0 R /Fit] >> endobj")));
    }

    [Theory]
    [InlineData("1 0 obj << /Type /Catalog /Names << /JavaScript 4 0 R >> >> endobj")]
    [InlineData("1 0 obj << /S /JavaScript /JS (app.alert\\(1\\)) >> endobj")]
    [InlineData("1 0 obj << /S /J#61vaScript >> endobj")]
    [InlineData("1 0 obj << /S /Launch /F (cmd.exe) >> endobj")]
    [InlineData("1 0 obj << /Type /Filespec /EF << /F 5 0 R >> /Type /EmbeddedFile >> endobj")]
    [InlineData("1 0 obj << /Names << /EmbeddedFiles 6 0 R >> >> endobj")]
    [InlineData("1 0 obj << /Type /Page /AA << /O 7 0 R >> >> endobj")]
    [InlineData("1 0 obj << /S /SubmitForm /F (https://invalid.example) >> endobj")]
    [InlineData("1 0 obj << /Type /Catalog /OpenAction << /S /GoTo /D [2 0 R /Fit] >> >> endobj")]
    [InlineData("1 0 obj << /Type /Catalog /OpenAction 3 0 R >> endobj\n3 0 obj << /S /GoTo >> endobj")]
    [InlineData("1 0 obj << /Type /Catalog /OpenAction 9 0 R >> endobj")]
    public void Active_content_or_an_unverifiable_open_action_is_refused(string body) =>
        Assert.Equal("pdf_active_content", PdfActiveContentPolicy.Inspect(Pdf(body)));

    [Fact]
    public void An_open_action_reference_to_a_destination_array_is_accepted()
    {
        Assert.Null(PdfActiveContentPolicy.Inspect(Pdf("1 0 obj << /Type /Catalog /OpenAction 3 0 R >> endobj\n3 0 obj [2 0 R /Fit] endobj")));
    }

    [Fact]
    public void Names_inside_strings_comments_and_stream_data_are_data()
    {
        var body = "1 0 obj << /Title (/JavaScript in a title) /Subject <2F4A53> >> endobj\n% /Launch in a comment\n" +
            "2 0 obj << /Length 18 >> stream\n/JS /Launch binary\nendstream endobj";
        Assert.Null(PdfActiveContentPolicy.Inspect(Pdf(body)));
    }

    [Fact]
    public void Active_content_hidden_in_a_compressed_object_stream_is_found()
    {
        var inner = Ascii("5 0 << /S /JavaScript /JS (x) >>");
        using var packed = new MemoryStream();
        using (var z = new ZLibStream(packed, CompressionLevel.Optimal, true)) z.Write(inner);
        var data = packed.ToArray();
        var head = Ascii("%PDF-1.7\n4 0 obj << /Type /ObjStm /N 1 /First 4 /Filter /FlateDecode /Length " + data.Length + " >> stream\n");
        var tail = Ascii("\nendstream endobj\ntrailer << /Root 1 0 R >>\n%%EOF\n");
        Assert.Equal("pdf_active_content", PdfActiveContentPolicy.Inspect([.. head, .. data, .. tail]));
        // A filter the policy cannot open is not assumed to be clean.
        Assert.NotNull(PdfActiveContentPolicy.Inspect(Pdf("4 0 obj << /Type /ObjStm /N 1 /First 4 /Filter /LZWDecode /Length 4 >> stream\nabcd\nendstream endobj")));
    }

    [Fact]
    public async Task Upload_validation_refuses_a_pdf_with_active_content()
    {
        using var pdf = new MemoryStream(Pdf("1 0 obj << /OpenAction << /S /JavaScript /JS (x) >> >> endobj"));
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => DocumentBinaryPolicy.ValidateAsync(pdf, "application/pdf", 10, TestContext.Current.CancellationToken));
        Assert.Equal("file_active_content", error.Message);
    }

    // SOI, an optional segment block, a baseline frame of width x height, a scan header, one data byte and EOI.
    internal static byte[] Jpeg(int width, int height, params byte[][] segments)
    {
        var bytes = new List<byte> { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x02 };
        foreach (var s in segments) bytes.AddRange(s);
        bytes.AddRange([0xFF, 0xC0, 0x00, 0x0B, 0x08, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, 0x01, 0x01, 0x11, 0x00]);
        bytes.AddRange([0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01, 0x00, 0x00, 0x3F, 0x00, 0x00, 0xFF, 0xD9]);
        return [.. bytes];
    }

    private static byte[] App1(byte[] payload) => [0xFF, 0xE1, (byte)((payload.Length + 2) >> 8), (byte)(payload.Length + 2), .. payload];

    // A little-endian TIFF block whose IFD0 has one entry with the given tag.
    internal static byte[] Exif(ushort tag) =>
        App1([.. "Exif\0\0"u8, (byte)'I', (byte)'I', 42, 0, 8, 0, 0, 0, 1, 0, (byte)tag, (byte)(tag >> 8), 4, 0, 1, 0, 0, 0, 26, 0, 0, 0, 0, 0, 0, 0]);

    [Fact]
    public async Task A_jpeg_declaring_more_pixels_than_the_limit_or_no_frame_is_refused()
    {
        var ct = TestContext.Current.CancellationToken;
        using (var ok = new MemoryStream(Jpeg(100, 100))) await DocumentBinaryPolicy.ValidateAsync(ok, "image/jpeg", 10_000, ct);
        using (var bomb = new MemoryStream(Jpeg(60000, 60000))) await Assert.ThrowsAsync<InvalidDataException>(() => DocumentBinaryPolicy.ValidateAsync(bomb, "image/jpeg", 40_000_000, ct));
        Assert.Null(DocumentBinaryPolicy.ReadJpeg(Jpeg(101, 100), 10_000));
        Assert.Null(DocumentBinaryPolicy.ReadJpeg([0xFF, 0xD8, 0xFF, 0xDA, 0x00, 0x02, 0x00, 0xFF, 0xD9], 10_000));
        Assert.Null(DocumentBinaryPolicy.ReadJpeg([0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x40, 0xFF, 0xD9], 10_000));
    }

    [Fact]
    public async Task Gps_metadata_is_detected_and_refused_only_where_location_is_refused()
    {
        var ct = TestContext.Current.CancellationToken;
        var gps = Jpeg(10, 10, Exif(0x8825));
        Assert.True(DocumentBinaryPolicy.ReadJpeg(gps, 10_000)!.Location);
        Assert.False(DocumentBinaryPolicy.ReadJpeg(Jpeg(10, 10, Exif(0x010F)), 10_000)!.Location);
        Assert.True(DocumentBinaryPolicy.ReadJpeg(Jpeg(10, 10, App1([.. "http://ns.adobe.com/xap/1.0/\0"u8, .. "<x exif:GPSLatitude='1'/>"u8])), 10_000)!.Location);
        // A damaged EXIF structure may hide a location: it counts as one.
        Assert.True(DocumentBinaryPolicy.ReadJpeg(Jpeg(10, 10, App1([.. "Exif\0\0"u8, 1, 2, 3])), 10_000)!.Location);
        using (var document = new MemoryStream(gps)) await DocumentBinaryPolicy.ValidateAsync(document, "image/jpeg", 10_000, ct);
        using var photo = new MemoryStream(gps);
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => DocumentBinaryPolicy.ValidateAsync(photo, "image/jpeg", 10_000, true, ct));
        Assert.Equal("file_location_metadata", error.Message);
    }

    [Fact]
    public void Stripping_removes_exif_and_comments_and_keeps_the_image()
    {
        var comment = new byte[] { 0xFF, 0xFE, 0x00, 0x06, (byte)'s', (byte)'e', (byte)'r', (byte)'1' };
        var stripped = DocumentBinaryPolicy.StripJpegMetadata(Jpeg(10, 20, Exif(0x8825), comment))!;
        var shape = DocumentBinaryPolicy.ReadJpeg(stripped, 10_000)!;
        Assert.False(shape.Location); Assert.Equal((10, 20), (shape.Width, shape.Height));
        Assert.Equal(Jpeg(10, 20), stripped);
        Assert.Null(DocumentBinaryPolicy.StripJpegMetadata([0x89, 0x50, 0x4E, 0x47]));
    }

    [Fact]
    public void A_workbook_part_that_inflates_beyond_its_declared_size_is_refused()
    {
        using var memory = new MemoryStream(); memory.Write(ImportWorkbook.Template(["key"]));
        const string name = "xl/pad.rels";
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Update, true))
        {
            using var writer = new StreamWriter(zip.CreateEntry(name, CompressionLevel.SmallestSize).Open(), new UTF8Encoding(false));
            writer.Write("<Relationships>"); writer.Write(new string(' ', ImportWorkbook.MaxExpandedBytes + 1024)); writer.Write("</Relationships>");
        }
        var bytes = memory.ToArray();
        Assert.True(bytes.Length <= ImportWorkbook.MaxBytes);
        Assert.Equal(2, DeclareSize(bytes, name, 128));
        Assert.Throws<ImportInputException>(() => ImportWorkbook.Parse(bytes));
    }

    // Rewrites the uncompressed size of an entry in its local header and its central directory record; returns the records changed.
    private static int DeclareSize(byte[] zip, string name, uint size)
    {
        var target = Encoding.ASCII.GetBytes(name); var changed = 0;
        for (var i = 0; i + 46 < zip.Length; i++)
        {
            if (zip[i] != 0x50 || zip[i + 1] != 0x4B) continue;
            int sizeAt, nameAt, nameLength;
            if (zip[i + 2] == 3 && zip[i + 3] == 4) { sizeAt = i + 22; nameLength = BitConverter.ToUInt16(zip, i + 26); nameAt = i + 30; }
            else if (zip[i + 2] == 1 && zip[i + 3] == 2) { sizeAt = i + 24; nameLength = BitConverter.ToUInt16(zip, i + 28); nameAt = i + 46; }
            else continue;
            if (nameLength != target.Length || nameAt + nameLength > zip.Length || !zip.AsSpan(nameAt, nameLength).SequenceEqual(target)) continue;
            BitConverter.TryWriteBytes(zip.AsSpan(sizeAt, 4), size); changed++;
        }
        return changed;
    }
}
