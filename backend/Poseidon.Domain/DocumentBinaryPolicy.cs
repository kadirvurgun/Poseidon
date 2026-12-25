using System.Buffers.Binary;
using System.Text;

namespace Poseidon.Domain;

// Current 26.02 paragraph201 permits PDF/PNG/JPEG. No type is mandatory and operators can
// select a narrower policy. Limited signatures are type checks, never malware/safety approval.
public static class DocumentBinaryPolicy
{
    // Callers hold at most SecureFileSettings.MaxBytes (5 MiB); this only stops an accidental unbounded read.
    private const long MaxInspectedBytes = 64L * 1024 * 1024;
    // The client-facing refusal code of an encrypted PDF whose content cannot be screened (QA M2); every other refusal stays file_upload_not_accepted.
    public const string PdfEncrypted = "pdf_encrypted";
    public static bool Supported(string mime) => mime is "image/png" or "image/jpeg" or "application/pdf";
    public static bool ValidName(string? name, string? mime) => name is { Length: > 4 and <= 120 } &&
        name.IsNormalized(NormalizationForm.FormC) && name.All(c => char.IsLetterOrDigit(c) || c is ' ' or '.' or '-' or '_') && name.Count(c => c == '.') == 1 &&
        (mime switch { "image/png" => name.EndsWith(".png", StringComparison.OrdinalIgnoreCase),
            "image/jpeg" => name.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase),
            "application/pdf" => name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase), _ => false });

    public static Task ValidateAsync(Stream stream, string mime, long maxPixels, CancellationToken ct) => ValidateAsync(stream, mime, maxPixels, false, ct);

    // refuseLocation: a JPEG that carries a location (EXIF GPS IFD or XMP GPS properties) is refused (crew photos, SEC-HARDEN-FILES F07-02).
    public static async Task ValidateAsync(Stream stream, string mime, long maxPixels, bool refuseLocation, CancellationToken ct)
    {
        if (mime == "image/png") { await SecureFilePolicy.ValidatePngAsync(stream, maxPixels, ct); return; }
        if (!Supported(mime) || stream.Length < 8 || stream.Length > MaxInspectedBytes) throw new InvalidDataException("file_type_invalid");
        var bytes = new byte[stream.Length]; await stream.ReadExactlyAsync(bytes, ct);
        if (mime == "application/pdf") {
            var start = Encoding.ASCII.GetString(bytes, 0, 8);
            if (!start.StartsWith("%PDF-1.", StringComparison.Ordinal) && !start.StartsWith("%PDF-2.", StringComparison.Ordinal)) throw new InvalidDataException("file_type_invalid");
            var tail = (int)Math.Min(1024, bytes.Length);
            if (!Encoding.ASCII.GetString(bytes, bytes.Length - tail, tail).TrimEnd().EndsWith("%%EOF", StringComparison.Ordinal)) throw new InvalidDataException("file_type_invalid");
            // F07-03: script, launch, embedded files, active automatic actions and unreadable object streams are refused, never stored.
            // QA M2: an encrypted PDF whose content cannot be screened has its own code, so the person is told to upload an unprotected copy.
            switch (PdfActiveContentPolicy.Inspect(bytes))
            {
                case null: break;
                case PdfActiveContentPolicy.Encrypted: throw new InvalidDataException(PdfEncrypted);
                default: throw new InvalidDataException("file_active_content");
            }
        } else {
            if (bytes[^2] != 0xff || bytes[^1] != 0xd9) throw new InvalidDataException("file_type_invalid");
            var shape = ReadJpeg(bytes, maxPixels) ?? throw new InvalidDataException("file_type_invalid");
            if (refuseLocation && shape.Location) throw new InvalidDataException("file_location_metadata");
        }
    }

    public sealed record JpegShape(int Width, int Height, bool Location);

    // F07-02: the JPEG marker structure up to the first scan. A frame header (SOFn) must precede the scan and its pixel count
    // must stay within maxPixels (a small file can declare a decompression bomb). Null: not a well-formed JPEG header.
    public static JpegShape? ReadJpeg(ReadOnlySpan<byte> d, long maxPixels)
    {
        if (d.Length < 4 || d[0] != 0xff || d[1] != 0xd8) return null;
        int width = 0, height = 0; var frame = false; var location = false; var i = 2;
        while (i + 1 < d.Length)
        {
            if (d[i] != 0xff) return null;
            var marker = d[i + 1];
            if (marker == 0xff) { i++; continue; }
            if (marker is 0x01 or (>= 0xd0 and <= 0xd7)) { i += 2; continue; }
            if (marker is 0xd8 or 0xd9) return null; // a second image start or the end before any scan
            if (i + 3 >= d.Length) return null;
            var length = d[i + 2] << 8 | d[i + 3];
            if (length < 2 || i + 2 + length > d.Length) return null;
            var segment = d.Slice(i + 4, length - 2);
            if (marker is >= 0xc0 and <= 0xcf && marker is not (0xc4 or 0xc8 or 0xcc))
            {
                if (frame || segment.Length < 6) return null;
                height = segment[1] << 8 | segment[2]; width = segment[3] << 8 | segment[4];
                if (width == 0 || height == 0 || (long)width * height > Math.Max(0, maxPixels)) return null;
                frame = true;
            }
            else if (marker == 0xe1)
            {
                if (segment.StartsWith("Exif\0\0"u8)) location |= ExifLocation(segment[6..]);
                else if (segment.StartsWith("http://ns.adobe.com/xap/1.0/\0"u8))
                    location |= segment.IndexOf("GPSLatitude"u8) >= 0 || segment.IndexOf("GPSLongitude"u8) >= 0;
            }
            else if (marker == 0xda) return frame ? new(width, height, location) : null;
            i += 2 + length;
        }
        return null;
    }

    // A copy of a JPEG without its EXIF/XMP (APP1), IPTC (APP13) and comment segments before the first scan: location, device
    // serial and free text never reach other readers. Image data is unchanged. Null: not a well-formed JPEG header.
    // QA minor 5: a phone camera stores the rotation in the EXIF Orientation tag, not in the pixels. When the first EXIF segment
    // holds a valid non-default orientation (2-8), a minimal EXIF segment with that one tag takes its place, so the photo is not
    // shown rotated; nothing else of the EXIF data is kept.
    public static byte[]? StripJpegMetadata(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ReadOnlySpan<byte> d = bytes;
        var orientationWritten = false;
        if (d.Length < 4 || d[0] != 0xff || d[1] != 0xd8) return null;
        using var output = new MemoryStream(d.Length);
        output.Write(d[..2]);
        var i = 2;
        while (i + 1 < d.Length)
        {
            if (d[i] != 0xff) return null;
            var marker = d[i + 1];
            if (marker == 0xff) { i++; continue; }
            if (marker is 0x01 or (>= 0xd0 and <= 0xd7)) { output.Write(d.Slice(i, 2)); i += 2; continue; }
            if (marker is 0xd8 or 0xd9) return null;
            if (i + 3 >= d.Length) return null;
            var length = d[i + 2] << 8 | d[i + 3];
            if (length < 2 || i + 2 + length > d.Length) return null;
            if (marker == 0xda) { output.Write(d[i..]); return output.ToArray(); }
            if (marker == 0xe1 && !orientationWritten && d.Slice(i + 4, length - 2).StartsWith("Exif\0\0"u8) &&
                ExifOrientation(d.Slice(i + 10, length - 8)) is { } orientation and not 1)
            {
                output.Write(OrientationSegment(orientation));
                orientationWritten = true;
            }
            else if (marker is not (0xe1 or 0xed or 0xfe)) output.Write(d.Slice(i, 2 + length));
            i += 2 + length;
        }
        return null;
    }

    // The Orientation tag (0x0112, SHORT, count 1) of IFD0, when it is 1-8; null for a missing tag or a damaged structure.
    private static int? ExifOrientation(ReadOnlySpan<byte> tiff)
    {
        if (tiff.Length < 8) return null;
        bool little;
        if (tiff[0] == (byte)'I' && tiff[1] == (byte)'I') little = true;
        else if (tiff[0] == (byte)'M' && tiff[1] == (byte)'M') little = false;
        else return null;
        ushort U16(ReadOnlySpan<byte> s) => little ? BinaryPrimitives.ReadUInt16LittleEndian(s) : BinaryPrimitives.ReadUInt16BigEndian(s);
        uint U32(ReadOnlySpan<byte> s) => little ? BinaryPrimitives.ReadUInt32LittleEndian(s) : BinaryPrimitives.ReadUInt32BigEndian(s);
        if (U16(tiff[2..]) != 42) return null;
        var ifd = U32(tiff[4..]);
        if (ifd < 8 || ifd + 2 > tiff.Length) return null;
        var count = U16(tiff[(int)ifd..]);
        if (ifd + 2 + count * 12L > tiff.Length) return null;
        for (var k = 0; k < count; k++)
        {
            var entry = tiff[((int)ifd + 2 + k * 12)..];
            if (U16(entry) != 0x0112) continue;
            if (U16(entry[2..]) != 3 || U32(entry[4..]) != 1) return null;
            var value = U16(entry[8..]);
            return value is >= 1 and <= 8 ? value : null;
        }
        return null;
    }

    // APP1 "Exif\0\0" + a big-endian TIFF header + IFD0 with the one Orientation entry and no next IFD (36 bytes with the marker; length field 34).
    private static byte[] OrientationSegment(int orientation) =>
    [
        0xFF, 0xE1, 0x00, 0x22, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0x00, 0x00,
        (byte)'M', (byte)'M', 0x00, 0x2A, 0x00, 0x00, 0x00, 0x08,
        0x00, 0x01, 0x01, 0x12, 0x00, 0x03, 0x00, 0x00, 0x00, 0x01, 0x00, (byte)orientation, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00,
    ];

    // True when IFD0 of the TIFF structure points to a GPS IFD (tag 0x8825). A damaged structure counts as a possible location.
    private static bool ExifLocation(ReadOnlySpan<byte> tiff)
    {
        if (tiff.Length < 8) return true;
        bool little;
        if (tiff[0] == (byte)'I' && tiff[1] == (byte)'I') little = true;
        else if (tiff[0] == (byte)'M' && tiff[1] == (byte)'M') little = false;
        else return true;
        ushort U16(ReadOnlySpan<byte> s) => little ? BinaryPrimitives.ReadUInt16LittleEndian(s) : BinaryPrimitives.ReadUInt16BigEndian(s);
        uint U32(ReadOnlySpan<byte> s) => little ? BinaryPrimitives.ReadUInt32LittleEndian(s) : BinaryPrimitives.ReadUInt32BigEndian(s);
        if (U16(tiff[2..]) != 42) return true;
        var ifd = U32(tiff[4..]);
        if (ifd < 8 || ifd + 2 > tiff.Length) return true;
        var count = U16(tiff[(int)ifd..]);
        if (ifd + 2 + count * 12L > tiff.Length) return true;
        for (var k = 0; k < count; k++)
            if (U16(tiff[((int)ifd + 2 + k * 12)..]) == 0x8825) return true;
        return false;
    }
}
