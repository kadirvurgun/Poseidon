namespace Poseidon.Domain;

// UXF-04 (21.12.2026 PO feedback "Marka ve görünüm"): the tenant's logo. A small raster image is kept with the branding row, never a file path,
// URL or SVG (an SVG can carry script). The kind is read from the bytes themselves, never from a name or a declared type; the size in pixels is
// read from the image header and must lie inside the limits below. The shell draws the logo 32 px high in the top bar (the brand area is at
// most 200 px wide), so a horizontal logo of 240×64 px and a square icon of 64×64 px stay sharp on a 2× screen.
public static class TenantLogoPolicy
{
    public const int MaxBytes = 128 * 1024, MinPixels = 16, MaxWidth = 1024, MaxHeight = 512;
    public const string Png = "image/png", Jpeg = "image/jpeg";
    public static readonly string[] Types = [Png, Jpeg];
    public const int RecommendedWideWidth = 240, RecommendedWideHeight = 64, RecommendedSquare = 64;

    public sealed record Info(string Type, int Width, int Height);

    // Null: not a PNG or JPEG, a damaged header, or a size outside the limits. The error code says which.
    public static string? Error(byte[]? data, out Info? info)
    {
        info = null;
        if (data == null || data.Length == 0) return "logo_empty";
        if (data.Length > MaxBytes) return "logo_too_large";
        info = Read(data);
        if (info == null) return "logo_unsupported_type";
        if (info.Width < MinPixels || info.Height < MinPixels || info.Width > MaxWidth || info.Height > MaxHeight) { info = null; return "logo_dimensions"; }
        return null;
    }

    public static Info? Read(byte[] d)
    {
        // PNG: signature, then the IHDR chunk with width and height as big-endian 32-bit numbers.
        if (d.Length >= 24 && d[0] == 0x89 && d[1] == 0x50 && d[2] == 0x4E && d[3] == 0x47 && d[4] == 0x0D && d[5] == 0x0A && d[6] == 0x1A && d[7] == 0x0A &&
            d[12] == (byte)'I' && d[13] == (byte)'H' && d[14] == (byte)'D' && d[15] == (byte)'R')
        {
            long w = (long)d[16] << 24 | (long)d[17] << 16 | (long)d[18] << 8 | d[19], h = (long)d[20] << 24 | (long)d[21] << 16 | (long)d[22] << 8 | d[23];
            return w is > 0 and <= int.MaxValue && h is > 0 and <= int.MaxValue ? new(Png, (int)w, (int)h) : null;
        }
        // JPEG: SOI, then segments until a start-of-frame marker (C0..CF without C4, C8, CC) that holds height and width.
        if (d.Length >= 4 && d[0] == 0xFF && d[1] == 0xD8)
        {
            var i = 2;
            while (i + 3 < d.Length)
            {
                if (d[i] != 0xFF) return null;
                var marker = d[i + 1];
                if (marker == 0xFF) { i++; continue; }
                if (marker is 0xD8 or 0x01 || marker is >= 0xD0 and <= 0xD7) { i += 2; continue; }
                if (marker is 0xD9 or 0xDA) return null;
                var length = d[i + 2] << 8 | d[i + 3];
                if (length < 2 || i + 2 + length > d.Length) return null;
                if (marker is >= 0xC0 and <= 0xCF && marker is not (0xC4 or 0xC8 or 0xCC))
                {
                    if (length < 7) return null;
                    int h = d[i + 5] << 8 | d[i + 6], w = d[i + 7] << 8 | d[i + 8];
                    return w > 0 && h > 0 ? new(Jpeg, w, h) : null;
                }
                i += 2 + length;
            }
        }
        return null;
    }
}
