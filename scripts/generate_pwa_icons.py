"""NP-07: raster icons of the installable app, drawn from the POSEIDON mark (frontend/public/favicon.svg) with the colours of the
design tokens (--poseidon-mark-tile / -ink / -hull in frontend/src/design-system.css). Pure standard library, deterministic output.

    py scripts/generate_pwa_icons.py          # writes frontend/public/icons/*.png
    py scripts/generate_pwa_icons.py --check  # exit 1 when a committed icon differs
"""
import re
import struct
import sys
import zlib
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
TOKENS = ROOT / "frontend" / "src" / "design-system.css"
OUT = ROOT / "frontend" / "public" / "icons"


def tokens():
    css = TOKENS.read_text(encoding="utf-8")
    def one(name):
        m = re.search(r"--poseidon-mark-" + name + r":\s*#([0-9A-Fa-f]{6})", css)
        if not m:
            raise SystemExit(f"token --poseidon-mark-{name} missing")
        h = m.group(1)
        return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))
    return one("tile"), one("ink"), one("hull")


def inside(poly, x, y):
    hit = False
    j = len(poly) - 1
    for i in range(len(poly)):
        xi, yi = poly[i]
        xj, yj = poly[j]
        if (yi > y) != (yj > y) and x < (xj - xi) * (y - yi) / (yj - yi) + xi:
            hit = not hit
        j = i
    return hit


STEM = [(18, 11), (34, 11), (34, 39), (27, 39), (27, 48.5), (18, 43)]
HULL = [(14, 51.5), (50, 51.5), (46.8, 56), (17.2, 56)]


def ink(x, y):
    outer = inside(STEM, x, y) or (x >= 34 and (x - 34) ** 2 + (y - 25) ** 2 <= 196)
    hole = (27 <= x <= 33.5 and 19 <= y <= 31) or (x >= 33.5 and (x - 33.5) ** 2 + (y - 25) ** 2 <= 36)
    return outer and not hole


def rounded(x, y, r=14):
    cx = min(max(x, r), 64 - r)
    cy = min(max(y, r), 64 - r)
    return (x - cx) ** 2 + (y - cy) ** 2 <= r * r


def render(size, scale, round_corners):
    tile, white, hull = tokens()
    n = 3  # samples per axis
    rows = []
    for py_ in range(size):
        row = bytearray([0])
        for px in range(size):
            acc = [0, 0, 0, 0]
            for sy in range(n):
                for sx in range(n):
                    # Design units (0..64); the mark is scaled around the centre for the maskable safe zone.
                    u = (px + (sx + 0.5) / n) * 64 / size
                    v = (py_ + (sy + 0.5) / n) * 64 / size
                    if round_corners and not rounded(u, v):
                        continue
                    mu = (u - 32) / scale + 32
                    mv = (v - 32) / scale + 32
                    colour = white if ink(mu, mv) else hull if inside(HULL, mu, mv) else tile
                    acc[0] += colour[0]; acc[1] += colour[1]; acc[2] += colour[2]; acc[3] += 255
            k = n * n
            row += bytes([acc[0] // k, acc[1] // k, acc[2] // k, acc[3] // k]) if acc[3] else bytes(4)
        rows.append(bytes(row))
    raw = b"".join(rows)
    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data) & 0xFFFFFFFF)
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", size, size, 8, 6, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b"")


ICONS = {
    "icon-192.png": (192, 1.0, True),
    "icon-512.png": (512, 1.0, True),
    # Maskable: full bleed, the mark inside the 80 % safe zone.
    "maskable-512.png": (512, 0.78, False),
    # iOS rounds the corners itself.
    "apple-touch-icon.png": (180, 0.9, False),
}


def main():
    check = "--check" in sys.argv
    OUT.mkdir(parents=True, exist_ok=True)
    stale = []
    for name, (size, scale, corners) in ICONS.items():
        data = render(size, scale, corners)
        path = OUT / name
        if check:
            if not path.exists() or path.read_bytes() != data:
                stale.append(name)
        else:
            path.write_bytes(data)
    if stale:
        print("stale icons: " + ", ".join(stale))
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
