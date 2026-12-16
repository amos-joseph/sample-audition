"""Draws the SampleAudition icon (waveform bars on a dark rounded square).

    python3 make_icon.py <out.ico> <preview.png>   Windows: multi-size .ico plus preview PNGs
    python3 make_icon.py --icns <out.icns>         macOS: .icns for the .app bundle
"""
import struct, sys, zlib

SS = 4  # supersampling per axis

def lerp(a, b, t): return a + (b - a) * t
def mix(c1, c2, t): return tuple(lerp(a, b, t) for a, b in zip(c1, c2))
def hexc(h): return tuple(int(h[i:i+2], 16) for i in (1, 3, 5))

BG_TOP, BG_BOTTOM = hexc("#26364A"), hexc("#0E141C")
PLAYED_TOP, PLAYED_BOTTOM = hexc("#B8E2FF"), hexc("#6CB6F5")
REST_TOP, REST_BOTTOM = hexc("#4A8FDB"), hexc("#2F68B0")

def in_round_rect(x, y, x0, y0, x1, y1, r):
    if x < x0 or x > x1 or y < y0 or y > y1: return False
    cx = min(max(x, x0 + r), x1 - r)
    cy = min(max(y, y0 + r), y1 - r)
    return (x - cx) ** 2 + (y - cy) ** 2 <= r * r

def layout(size):
    """Bar heights (fraction of the drawable height) chosen per size so small icons stay legible."""
    if size <= 16:  heights = [0.42, 0.95, 0.62, 0.30]
    elif size <= 32: heights = [0.36, 0.72, 1.0, 0.56, 0.30]
    else:           heights = [0.30, 0.58, 0.92, 0.66, 1.0, 0.50, 0.26]
    radius = size * 0.22
    inset = size * (0.20 if size > 16 else 0.14)
    area_w = size - 2 * inset
    n = len(heights)
    gap_ratio = 0.55 if size > 32 else 0.5
    bar_w = area_w / (n + (n - 1) * gap_ratio)
    gap = bar_w * gap_ratio
    max_h = size - 2 * inset
    played = (n + 1) // 2  # first half drawn "played", like the app's waveform
    bars = []
    for i, h in enumerate(heights):
        x0 = inset + i * (bar_w + gap)
        bh = max(bar_w, h * max_h)
        y0 = size / 2 - bh / 2
        bars.append((x0, y0, x0 + bar_w, y0 + bh, bar_w / 2, i < played))
    return radius, bars

def render(size):
    radius, bars = layout(size)
    rows = []
    for py in range(size):
        row = bytearray()
        for px in range(size):
            acc = [0.0, 0.0, 0.0, 0.0]
            for sy in range(SS):
                for sx in range(SS):
                    x = px + (sx + 0.5) / SS
                    y = py + (sy + 0.5) / SS
                    if not in_round_rect(x, y, 0, 0, size, size, radius):
                        continue
                    t = y / size
                    color = mix(BG_TOP, BG_BOTTOM, t)
                    for (x0, y0, x1, y1, r, played) in bars:
                        if in_round_rect(x, y, x0, y0, x1, y1, r):
                            bt = (y - y0) / max(1e-6, y1 - y0)
                            color = mix(PLAYED_TOP, PLAYED_BOTTOM, bt) if played else mix(REST_TOP, REST_BOTTOM, bt)
                            break
                    acc[0] += color[0]; acc[1] += color[1]; acc[2] += color[2]; acc[3] += 1
            n = SS * SS
            if acc[3] == 0:
                row += bytes((0, 0, 0, 0))
            else:
                # Colors are averaged over covered samples; alpha is the coverage.
                row += bytes((round(acc[0] / acc[3]), round(acc[1] / acc[3]), round(acc[2] / acc[3]), round(255 * acc[3] / n)))
        rows.append(bytes(row))
    return rows

def png(size, rows):
    raw = b"".join(b"\x00" + r for r in rows)
    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)
    return (b"\x89PNG\r\n\x1a\n"
            + chunk(b"IHDR", struct.pack(">IIBBBBB", size, size, 8, 6, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(raw, 9))
            + chunk(b"IEND", b""))

def main(ico_path, preview_path):
    sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
    images = [(s, png(s, render(s))) for s in sizes]
    header = struct.pack("<HHH", 0, 1, len(images))
    offset = 6 + 16 * len(images)
    entries, data = b"", b""
    for s, blob in images:
        dim = 0 if s >= 256 else s
        entries += struct.pack("<BBBBHHII", dim, dim, 0, 0, 1, 32, len(blob), offset + len(data))
        data += blob
    with open(ico_path, "wb") as f:
        f.write(header + entries + data)
    with open(preview_path, "wb") as f:
        f.write(dict(images)[256])
    # Small sizes side by side, scaled up 4x, to check legibility.
    for s in (16, 32, 48):
        rows = render(s)
        big = [b"".join(r[i*4:i*4+4] * 4 for i in range(s)) for r in rows for _ in range(4)]
        with open(preview_path.replace(".png", f"-{s}x4.png"), "wb") as f:
            f.write(png(s * 4, big))

def pad(rows, content, size):
    """Centers a rendered square of side `content` on a transparent `size` canvas."""
    margin = (size - content) // 2
    empty = bytes(4 * size)
    side = bytes(4 * margin)
    tail = bytes(4 * (size - content - margin))
    return [empty] * margin + [side + r + tail for r in rows] + [empty] * (size - content - margin)

def make_icns(icns_path):
    """
    PNG-based icon types, as modern macOS uses. Artwork follows Apple's icon grid: the rounded
    square is 824/1024 of the canvas, so the Dock shows it the same size as other apps.
    """
    types = [(b"icp4", 16), (b"icp5", 32), (b"ic11", 32), (b"icp6", 64), (b"ic12", 64),
             (b"ic07", 128), (b"ic08", 256), (b"ic13", 256), (b"ic09", 512), (b"ic14", 512), (b"ic10", 1024)]
    cache = {}
    for _, size in types:
        if size not in cache:
            content = round(size * 824 / 1024)
            content -= (size - content) % 2  # even margins
            cache[size] = png(size, pad(render(content), content, size))
    body = b"".join(t + struct.pack(">I", 8 + len(cache[size])) + cache[size] for t, size in types)
    with open(icns_path, "wb") as f:
        f.write(b"icns" + struct.pack(">I", 8 + len(body)) + body)

if sys.argv[1] == "--icns":
    make_icns(sys.argv[2])
else:
    main(sys.argv[1], sys.argv[2])
