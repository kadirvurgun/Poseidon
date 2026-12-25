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
    [InlineData("1 0 obj << /Type /Catalog /OpenAction << /S /GoTo /D [2 0 R /Fit] /Next 5 0 R >> >> endobj\n5 0 obj << /S /Named /N /Print >> endobj")]
    [InlineData("1 0 obj << /Type /Catalog /OpenAction << /S /Named /N /Print >> >> endobj")]
    [InlineData("1 0 obj << /Type /Page /AA << /O << /S /URI /URI (javascript:app.alert\\(1\\)) >> >> >> endobj")]
    [InlineData("1 0 obj << /Type /Annot /Subtype /Link /A << /S /URI /URI < 6A617661736372697074 3A 78 > >> >> endobj")]
    [InlineData("1 0 obj << /Type /Page /AA << /O << /S /GoTo /D [2 0 R /Fit] /Next 6 0 R >> >> >> endobj\n6 0 obj << /S /Named /N /NextPage >> endobj")]
    [InlineData("1 0 obj << /Type /Page /AA << /O << /S /Movie /T (clip) >> >> >> endobj")]
    [InlineData("1 0 obj << /Type /Page /AA 8 0 R >> endobj\n8 0 obj [1 2] endobj")]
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

    // QA M2: a complete, structurally valid file (header with a binary comment, page tree, content stream, cross-reference table
    // with real offsets, trailer) built the way office exporters write it. Objects are the bodies after "n 0 obj".
    private static byte[] RealisticPdf(string[] objects, string trailerExtra = "")
    {
        var output = new List<byte>(Ascii("%PDF-1.7\n%"));
        output.AddRange([0xE2, 0xE3, 0xCF, 0xD3, 0x0A]);
        var offsets = new List<int>();
        for (var k = 0; k < objects.Length; k++)
        {
            offsets.Add(output.Count);
            output.AddRange(Ascii($"{k + 1} 0 obj\n{objects[k]}\nendobj\n"));
        }
        var xref = output.Count;
        var table = new StringBuilder($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets) table.Append(offset.ToString("D10", System.Globalization.CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        output.AddRange(Ascii(table + $"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R /Info 6 0 R{trailerExtra} >>\nstartxref\n{xref}\n%%EOF\n"));
        return [.. output];
    }

    private const string Page = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595.32 841.92] /Resources << /Font << /F1 5 0 R >> /ProcSet [/PDF /Text] >> /Contents 4 0 R /Group << /Type /Group /S /Transparency /CS /DeviceRGB >> /Tabs /S /StructParents 0 >>";
    private const string Content = "<< /Length 44 >>\nstream\nBT /F1 12 Tf 72 769 Td (FICTIONAL ship) Tj ET\nendstream";
    private const string Font = "<< /Type /Font /Subtype /TrueType /BaseFont /ABCDEF+Calibri /FirstChar 32 /LastChar 32 /Widths [226] /Encoding /WinAnsiEncoding >>";
    private const string Info = "<< /Producer (FICTIONAL office suite) /Title (Synthetic certificate) /CreationDate (D:20261225120000+03'00') >>";

    [Fact]
    public void A_word_or_libreoffice_style_open_action_that_only_goes_to_the_first_page_is_accepted()
    {
        // Inline GoTo action dictionary (Microsoft Word "Save as PDF" with "open at page 1"), a bare destination array
        // (LibreOffice), and an indirect GoTo action (Acrobat "Initial view") are page destinations, not active content.
        foreach (var openAction in new[] { "<< /S /GoTo /D [3 0 R /XYZ 0 841.92 0] >>", "[3 0 R /XYZ null null 0]", "7 0 R" })
        {
            var pdf = RealisticPdf([
                $"<< /Type /Catalog /Pages 2 0 R /Lang (en-GB) /MarkInfo << /Marked true >> /ViewerPreferences << /DisplayDocTitle true >> /OpenAction {openAction} >>",
                "<< /Type /Pages /Count 1 /Kids [3 0 R] >>", Page, Content, Font, Info, "<< /S /GoTo /D [3 0 R /Fit] >>"]);
            Assert.Null(PdfActiveContentPolicy.Inspect(pdf));
        }
    }

    [Fact]
    public void Passive_additional_actions_are_accepted_and_a_form_field_formatting_script_is_refused()
    {
        string[] Form(string fieldActions, bool script = false) => [
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [7 0 R] /DA (/Helv 0 Tf 0 g) >> >>",
            "<< /Type /Pages /Count 1 /Kids [3 0 R] >>", Page, Content, Font, Info,
            $"<< /Type /Annot /Subtype /Widget /FT /Tx /T (Amount) /Rect [72 700 272 720] /P 3 0 R /F 4 /AA {fieldActions} >>",
            script ? "<< /S /JavaScript /JS (AFNumber_Format\\(2, 0, 0, 0, \"\", true\\);) >>" : "<< /S /Named /N /NextPage >>",
            "<< /S /ResetForm /Fields [7 0 R] >>"];
        // A form-generated certificate whose field actions only reset the form or move to a page.
        Assert.Null(PdfActiveContentPolicy.Inspect(RealisticPdf(Form("<< /Fo 9 0 R /Bl << /S /Named /N /FirstPage >> /K 8 0 R >>"))));
        Assert.Null(PdfActiveContentPolicy.Inspect(RealisticPdf(Form("<< /U << /S /URI /URI (https://registry.example.invalid/verify) >> >>"))));
        // Acrobat's number-format keystroke/format script is JavaScript: refused, also when only referenced from /AA.
        Assert.Equal(PdfActiveContentPolicy.ActiveContent, PdfActiveContentPolicy.Inspect(RealisticPdf(Form("<< /F 8 0 R /K 8 0 R >>", script: true))));
        // An /AA whose action cannot be resolved is not assumed to be harmless.
        Assert.Equal(PdfActiveContentPolicy.ActiveContent, PdfActiveContentPolicy.Inspect(RealisticPdf(Form("<< /F 42 0 R >>"))));
    }

    [Fact]
    public async Task An_encrypted_pdf_is_screened_when_its_syntax_is_readable_and_otherwise_gets_its_own_code()
    {
        const string Encrypt = "<< /Filter /Standard /V 2 /R 3 /Length 128 /O <6F776E657270617373776F72646F776E657270617373776F72646F776E6572> /U <75736572706173737764757365727061737377647573657270617373776475> /P -1340 >>";
        string[] Objects(string catalog, params string[] more) => [catalog, "<< /Type /Pages /Count 1 /Kids [3 0 R] >>", Page,
            "<< /Length 44 >>\nstream\n" + new string('Q', 44) + "\nendstream", Font, Info, Encrypt, .. more];
        const string Trailer = " /Encrypt 7 0 R /ID [<0123456789ABCDEF0123456789ABCDEF> <0123456789ABCDEF0123456789ABCDEF>]";
        // Owner-password protection only (print/copy restrictions), no object streams: names and dictionaries are plain, so it is screened and accepted.
        Assert.Null(PdfActiveContentPolicy.Inspect(RealisticPdf(Objects("<< /Type /Catalog /Pages 2 0 R >>"), Trailer)));
        // Encryption never hides a name: script in such a file is still refused as active content.
        Assert.Equal(PdfActiveContentPolicy.ActiveContent, PdfActiveContentPolicy.Inspect(RealisticPdf(Objects("<< /Type /Catalog /Pages 2 0 R /Names << /JavaScript 8 0 R >> >>"), Trailer)));
        // An encrypted object stream (ciphertext, not zlib) cannot be read without the key: pdf_encrypted, never acceptance or "damaged".
        var encryptedObjectStream = RealisticPdf(Objects("<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /ObjStm /N 1 /First 5 /Filter /FlateDecode /Length 64 >>\nstream\n" + new string('Z', 64) + "\nendstream"), Trailer);
        Assert.Equal(PdfActiveContentPolicy.Encrypted, PdfActiveContentPolicy.Inspect(encryptedObjectStream));
        // A URI in an additional action of an encrypted file is ciphertext: it cannot be checked for a script address.
        Assert.Equal(PdfActiveContentPolicy.Encrypted, PdfActiveContentPolicy.Inspect(RealisticPdf(
            Objects("<< /Type /Catalog /Pages 2 0 R /AA << /WC << /S /URI /URI (ciphertext) >> >> >>"), Trailer)));
        // The upload path reports it with its own code, so the person is asked for an unprotected copy instead of a retry.
        using var stream = new MemoryStream(encryptedObjectStream);
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => DocumentBinaryPolicy.ValidateAsync(stream, "application/pdf", 10, TestContext.Current.CancellationToken));
        Assert.Equal(DocumentBinaryPolicy.PdfEncrypted, error.Message);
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

    // QA minor 5: a phone photo keeps its rotation. Only the Orientation tag survives, as a minimal big-endian EXIF segment;
    // the camera make, the GPS pointer and everything else are gone. The default orientation (1) needs no segment at all.
    [Fact]
    public void Stripping_keeps_only_the_exif_orientation_of_a_rotated_photo()
    {
        static byte[] Camera(byte orientation) => App1([.. "Exif\0\0"u8, (byte)'I', (byte)'I', 42, 0, 8, 0, 0, 0, 3, 0,
            0x0F, 0x01, 2, 0, 4, 0, 0, 0, (byte)'A', (byte)'b', (byte)'c', 0,
            0x12, 0x01, 3, 0, 1, 0, 0, 0, orientation, 0, 0, 0,
            0x25, 0x88, 4, 0, 1, 0, 0, 0, 50, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
        byte[] orientationOnly = [0xFF, 0xE1, 0x00, 0x22, .. "Exif\0\0"u8, (byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8, 0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, 6, 0, 0, 0, 0, 0, 0];
        Assert.True(DocumentBinaryPolicy.ReadJpeg(Jpeg(10, 20, Camera(6)), 10_000)!.Location);
        var stripped = DocumentBinaryPolicy.StripJpegMetadata(Jpeg(10, 20, Camera(6)))!;
        Assert.Equal(Jpeg(10, 20, orientationOnly), stripped);
        Assert.False(DocumentBinaryPolicy.ReadJpeg(stripped, 10_000)!.Location);
        Assert.DoesNotContain((byte)'A', stripped.Skip(4).Take(40));
        Assert.Equal(Jpeg(10, 20), DocumentBinaryPolicy.StripJpegMetadata(Jpeg(10, 20, Camera(1))));
        // An out-of-range value is not an orientation: nothing is kept.
        Assert.Equal(Jpeg(10, 20), DocumentBinaryPolicy.StripJpegMetadata(Jpeg(10, 20, Camera(9))));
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
