#!/usr/bin/env python3
"""Generate Windows (.ico + embedded PNGs) and Android launcher icons for SillyMIDI.

Requires Python 3.10+ and Pillow (no numpy).
"""
from __future__ import annotations

import argparse
import collections
import io
import os
import shutil
import struct
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont


REPO_ROOT = Path(__file__).resolve().parents[4]
ASSETS_DIR = REPO_ROOT / "Assets"
ANDROID_RES = REPO_ROOT / "src" / "SillyMIDI.Android" / "Resources"
BG_XML_PATH = ANDROID_RES / "values" / "ic_launcher_background.xml"

ICO_SIZES = (256, 128, 64, 48, 40, 32, 24, 20, 16)
ADAPTIVE_SIZES = {
    "mipmap-mdpi": 108,
    "mipmap-hdpi": 162,
    "mipmap-xhdpi": 216,
    "mipmap-xxhdpi": 324,
    "mipmap-xxxhdpi": 432,
}
LEGACY_SIZES = {
    "mipmap-mdpi": 48,
    "mipmap-hdpi": 72,
    "mipmap-xhdpi": 96,
    "mipmap-xxhdpi": 144,
    "mipmap-xxxhdpi": 192,
}


def clamp(v: float, lo: float = 0.0, hi: float = 1.0) -> float:
    return lo if v < lo else hi if v > hi else v


def parse_hex_color(value: str) -> tuple[int, int, int]:
    h = value.strip().lstrip("#")
    if len(h) != 6:
        raise ValueError(f"Expected #RRGGBB color, got: {value!r}")
    return int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16)


def format_hex_color(rgb: tuple[int, int, int]) -> str:
    return f"#{rgb[0]:02X}{rgb[1]:02X}{rgb[2]:02X}"


def sample_bg_color(src_im: Image.Image) -> tuple[int, int, int]:
    w, h = src_im.size
    px = src_im.load()
    # Sample top-center inside the rounded-rect background margin
    sx, sy = w // 2, max(1, round(h * 0.01))
    r, g, b, a = px[sx, sy]
    if a < 255:
        for fy, fx in ((0.03, 0.5), (0.97, 0.5), (0.5, 0.03), (0.5, 0.97)):
            r, g, b, a = px[round(w * fx), round(h * fy)]
            if a == 255:
                break
    return r, g, b


def build_bmp_dib_payload(im: Image.Image) -> bytes:
    """Build uncompressed 32-bit BGRA BMP/DIB payload with 1-bit AND mask."""
    im = im.convert("RGBA")
    w, h = im.size
    px = im.load()

    and_row_bytes = ((w + 31) // 32) * 4
    xor_size = w * h * 4
    and_size = and_row_bytes * h

    header = struct.pack(
        "<IiiHHIIiiII",
        40,
        w,
        h * 2,
        1,
        32,
        0,
        xor_size + and_size,
        0,
        0,
        0,
        0,
    )

    xor_data = bytearray(xor_size)
    and_data = bytearray(and_size)

    pos = 0
    for row in range(h):
        y = h - 1 - row
        and_row_offset = row * and_row_bytes
        for x in range(w):
            r, g, b, a = px[x, y]
            xor_data[pos] = b
            xor_data[pos + 1] = g
            xor_data[pos + 2] = r
            xor_data[pos + 3] = a
            pos += 4
            if a == 0:
                byte_idx = and_row_offset + (x >> 3)
                bit_idx = 7 - (x & 7)
                and_data[byte_idx] |= 1 << bit_idx

    return header + bytes(xor_data) + bytes(and_data)


def build_png_payload(im: Image.Image) -> bytes:
    buf = io.BytesIO()
    im.convert("RGBA").save(buf, format="PNG", optimize=True)
    return buf.getvalue()


def write_ico(src_im: Image.Image, out_path: Path, sizes=ICO_SIZES) -> None:
    entries = []
    payloads = []
    for sz in sizes:
        resized = src_im.resize((sz, sz), Image.Resampling.LANCZOS)
        payload = build_png_payload(resized) if sz == 256 else build_bmp_dib_payload(resized)
        w_byte = 0 if sz >= 256 else sz
        h_byte = 0 if sz >= 256 else sz
        entries.append((w_byte, h_byte, 0, 0, 1, 32, len(payload)))
        payloads.append(payload)

    count = len(entries)
    header = struct.pack("<HHH", 0, 1, count)
    offset = 6 + count * 16
    dir_bytes = bytearray()
    for w_b, h_b, cc, res, planes, bpp, length in entries:
        dir_bytes += struct.pack("<BBBBHHII", w_b, h_b, cc, res, planes, bpp, length, offset)
        offset += length

    tmp_path = out_path.with_suffix(out_path.suffix + ".tmp")
    with open(tmp_path, "wb") as f:
        f.write(header)
        f.write(dir_bytes)
        for p in payloads:
            f.write(p)
    try:
        os.replace(tmp_path, out_path)
    except OSError as exc:
        if tmp_path.exists():
            tmp_path.unlink(missing_ok=True)
        raise RuntimeError(
            f"Failed to replace {out_path} ({exc}). On Windows, check if COM Surrogate "
            f"(dllhost.exe /Processid:{{AB8902B4-09CA-4BB6-B78D-A8F59079A8D5}}) holds a lock."
        ) from exc


def extract_foreground(src_im: Image.Image, bg_rgb: tuple[int, int, int]) -> Image.Image:
    """Extract clean, halo-free foreground RGBA master via BFS + AA fringe unmixing."""
    im = src_im.convert("RGBA")
    w, h = im.size
    px = im.load()
    br, bg_g, bb = bg_rgb

    def color_dist_bg(r: int, g: int, b: int) -> int:
        return abs(r - br) + abs(g - bg_g) + abs(b - bb)

    is_bg = [[False] * w for _ in range(h)]
    q = collections.deque()
    seeds = [
        (0, 0), (w - 1, 0), (0, h - 1), (w - 1, h - 1),
        (w // 2, 10), (w // 2, h - 10), (10, h // 2), (w - 10, h // 2),
    ]
    for sx, sy in seeds:
        if 0 <= sx < w and 0 <= sy < h and not is_bg[sy][sx]:
            r, g, b, a = px[sx, sy]
            if a < 255 or color_dist_bg(r, g, b) <= 12:
                is_bg[sy][sx] = True
                q.append((sx, sy))

    while q:
        x, y = q.popleft()
        for nx, ny in ((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1)):
            if 0 <= nx < w and 0 <= ny < h and not is_bg[ny][nx]:
                r, g, b, a = px[nx, ny]
                if a < 255 or color_dist_bg(r, g, b) <= 12:
                    is_bg[ny][nx] = True
                    q.append((nx, ny))

    adj_bg = [[False] * w for _ in range(h)]
    for y in range(h):
        for x in range(w):
            if is_bg[y][x]:
                continue
            found = False
            for dy in (-1, 0, 1):
                ny = y + dy
                if 0 <= ny < h:
                    for dx in (-1, 0, 1):
                        nx = x + dx
                        if 0 <= nx < w and is_bg[ny][nx]:
                            found = True
                            break
                if found:
                    break
            adj_bg[y][x] = found

    is_fringe = [[False] * w for _ in range(h)]
    for y in range(h):
        for x in range(w):
            if is_bg[y][x]:
                continue
            near = adj_bg[y][x]
            if not near:
                for dy in (-2, -1, 0, 1, 2):
                    ny = y + dy
                    if 0 <= ny < h:
                        for dx in (-2, -1, 0, 1, 2):
                            nx = x + dx
                            if 0 <= nx < w and is_bg[ny][nx]:
                                near = True
                                break
                    if near:
                        break
            if near:
                is_fringe[y][x] = True

    def is_deep_fg(x: int, y: int) -> bool:
        if is_bg[y][x] or adj_bg[y][x]:
            return False
        r, g, b, a = px[x, y]
        return a == 255 and color_dist_bg(r, g, b) > 120

    out = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    out_px = out.load()
    unmixed_count = 0

    for y in range(h):
        for x in range(w):
            if is_bg[y][x]:
                continue
            r, g, b, a = px[x, y]
            if not is_fringe[y][x]:
                out_px[x, y] = (r, g, b, a)
                continue

            sr = sg = sb = cnt = 0
            for rad in (4, 7):
                for ny in range(max(0, y - rad), min(h, y + rad + 1)):
                    for nx in range(max(0, x - rad), min(w, x + rad + 1)):
                        if is_deep_fg(nx, ny):
                            fr_, fg_, fb_, _ = px[nx, ny]
                            sr += fr_
                            sg += fg_
                            sb += fb_
                            cnt += 1
                if cnt > 0:
                    break

            if cnt == 0:
                out_px[x, y] = (r, g, b, a)
                continue

            fr, fg, fb = sr / cnt, sg / cnt, sb / cnt
            d_c_bg = (r - br) ** 2 + (g - bg_g) ** 2 + (b - bb) ** 2
            d_f_bg = (fr - br) ** 2 + (fg - bg_g) ** 2 + (fb - bb) ** 2
            if d_c_bg >= d_f_bg * 0.96:
                out_px[x, y] = (r, g, b, a)
                continue

            vr, vg, vb = fr - br, fg - bg_g, fb - bb
            denom = vr * vr + vg * vg + vb * vb
            if denom < 1e-6:
                out_px[x, y] = (r, g, b, a)
                continue

            alpha = clamp(((r - br) * vr + (g - bg_g) * vg + (b - bb) * vb) / denom, 0.0, 1.0)
            out_a = round(alpha * 255)
            if out_a > 0:
                out_px[x, y] = (round(fr), round(fg), round(fb), out_a)
            unmixed_count += 1

    print(f"Foreground extracted (unmixed {unmixed_count} AA fringe pixels)")
    return out


def make_monochrome(adaptive_fg_1080: Image.Image) -> Image.Image:
    """Create white monochrome silhouette, punching out saturated accent marks."""
    im = adaptive_fg_1080.convert("RGBA")
    w, h = im.size
    px = im.load()
    out = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    out_px = out.load()

    for y in range(h):
        for x in range(w):
            r, g, b, a = px[x, y]
            if a == 0:
                continue
            sat = max(r, g, b) - min(r, g, b)
            tick = clamp((sat - 50.0) / 32.0, 0.0, 1.0)
            out_a = round(a * (1.0 - tick))
            if out_a > 0:
                out_px[x, y] = (255, 255, 255, out_a)
    return out


def make_circle_mask(size: int, supersample: int = 4) -> Image.Image:
    hi = size * supersample
    mask = Image.new("L", (hi, hi), 0)
    ImageDraw.Draw(mask).ellipse((0, 0, hi - 1, hi - 1), fill=255)
    return mask.resize((size, size), Image.Resampling.LANCZOS)


def make_squircle_mask(size: int, radius: float, supersample: int = 4) -> Image.Image:
    hi = size * supersample
    mask = Image.new("L", (hi, hi), 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, hi - 1, hi - 1), radius=radius * supersample, fill=255)
    return mask.resize((size, size), Image.Resampling.LANCZOS)


def make_checker(w: int, h: int, cell: int = 18) -> Image.Image:
    img = Image.new("RGBA", (w, h), (232, 232, 232, 255))
    draw = ImageDraw.Draw(img)
    for y in range(0, h, cell):
        for x in range(0, w, cell):
            if ((x // cell) + (y // cell)) % 2 == 1:
                draw.rectangle((x, y, x + cell - 1, y + cell - 1), fill=(200, 200, 200, 255))
    return img


def read_ico_frames(ico_path: Path) -> dict[int, Image.Image]:
    data = ico_path.read_bytes()
    res, typ, count = struct.unpack_from("<HHH", data, 0)
    assert (res, typ) == (0, 1), f"Invalid ICO header: {(res, typ)}"
    frames: dict[int, Image.Image] = {}
    for i in range(count):
        wb, hb, _, _, pl, bpp, size, offset = struct.unpack_from("<BBBBHHII", data, 6 + i * 16)
        w, h = wb or 256, hb or 256
        assert (pl, bpp) == (1, 32), f"Unexpected ICO entry #{i}: planes={pl} bpp={bpp}"
        blob = data[offset:offset + size]
        if blob[:4] == b"\x89PNG":
            assert w == 256 and h == 256, f"Expected PNG only for 256x256, got {w}x{h}"
            frames[w] = Image.open(io.BytesIO(blob)).convert("RGBA")
        else:
            bi_size, bi_w, bi_h, bi_pl, bi_bpp, bi_comp, bi_img = struct.unpack_from("<IiiHHII", blob, 0)
            and_row = ((w + 31) // 32) * 4
            assert (bi_size, bi_w, bi_h, bi_pl, bi_bpp, bi_comp, bi_img) == (
                40, w, h * 2, 1, 32, 0, w * h * 4 + and_row * h
            ), f"Invalid BMP header for {w}x{h}"
            im = Image.new("RGBA", (bi_w, h))
            px = im.load()
            pos = 40
            for row in range(h):
                y = h - 1 - row
                for x in range(bi_w):
                    b, g, r, a = blob[pos], blob[pos + 1], blob[pos + 2], blob[pos + 3]
                    px[x, y] = (r, g, b, a)
                    pos += 4
            frames[w] = im
    return frames


def render_preview(
    preview_path: Path,
    ico_path: Path,
    bg_rgba: tuple[int, int, int, int],
    adaptive_fg_432: Image.Image,
    adaptive_mono_432: Image.Image,
) -> None:
    preview_path.parent.mkdir(parents=True, exist_ok=True)
    W, H = 1280, 820
    canvas = Image.new("RGBA", (W, H), (242, 244, 247, 255))
    draw = ImageDraw.Draw(canvas)
    try:
        font = ImageFont.truetype(r"C:\Windows\Fonts\segoeui.ttf", 16)
        font_b = ImageFont.truetype(r"C:\Windows\Fonts\segoeuib.ttf", 18)
    except Exception:
        font = ImageFont.load_default()
        font_b = font

    draw.text((24, 16), "Windows logo.ico Extracted Frames (dark & light strips)", fill=(20, 24, 30, 255), font=font_b)
    draw.rectangle((24, 48, W - 24, 198), fill=(30, 32, 36, 255))
    draw.rectangle((24, 206, W - 24, 356), fill=(255, 255, 255, 255), outline=(210, 214, 220, 255))

    frames = read_ico_frames(ico_path)
    cx = 60
    for sz in (16, 20, 24, 32, 40, 48, 64, 128):
        im = frames[sz]
        canvas.alpha_composite(im, (cx, 48 + (120 - sz) // 2))
        draw.text((cx, 174), f"{sz}px", fill=(220, 224, 230, 255), font=font)
        canvas.alpha_composite(im, (cx, 206 + (120 - sz) // 2))
        draw.text((cx, 332), f"{sz}px", fill=(40, 44, 50, 255), font=font)
        cx += max(sz + 36, 86)

    im256_disp = frames[256].resize((120, 120), Image.Resampling.LANCZOS)
    canvas.alpha_composite(im256_disp, (W - 180, 62))
    draw.text((W - 182, 174), "256px (PNG)", fill=(220, 224, 230, 255), font=font)
    canvas.alpha_composite(im256_disp, (W - 180, 220))
    draw.text((W - 182, 332), "256px (PNG)", fill=(40, 44, 50, 255), font=font)

    draw.text((24, 384), "Android Launcher Icons (xxxhdpi / adaptive / monochrome)", fill=(20, 24, 30, 255), font=font_b)
    y_top, tile = 424, 192

    def place_tile(x: int, img: Image.Image, label: str, sublabel: str = "") -> None:
        canvas.alpha_composite(img, (x, y_top))
        draw.text((x, y_top + tile + 12), label, fill=(20, 24, 30, 255), font=font_b)
        if sublabel:
            draw.text((x, y_top + tile + 36), sublabel, fill=(85, 92, 102, 255), font=font)

    leg = Image.open(ANDROID_RES / "mipmap-xxxhdpi" / "ic_launcher.png").convert("RGBA")
    place_tile(36, leg, "ic_launcher.png", "xxxhdpi 192x192")

    rnd = Image.open(ANDROID_RES / "mipmap-xxxhdpi" / "ic_launcher_round.png").convert("RGBA")
    place_tile(260, rnd, "ic_launcher_round.png", "xxxhdpi 192x192")

    adap_full = Image.new("RGBA", (432, 432), bg_rgba)
    adap_full.alpha_composite(adaptive_fg_432)
    vp = round(432 * 72 / 108)
    pad_vp = (432 - vp) // 2
    adap_vp = adap_full.crop((pad_vp, pad_vp, pad_vp + vp, pad_vp + vp))

    adap_circle = Image.new("RGBA", (vp, vp), (0, 0, 0, 0))
    adap_circle.paste(adap_vp, (0, 0), make_circle_mask(vp))
    place_tile(484, adap_circle.resize((tile, tile), Image.Resampling.LANCZOS), "Adaptive (Circle)", "72dp viewport, 66dp safe")

    adap_sq = Image.new("RGBA", (vp, vp), (0, 0, 0, 0))
    adap_sq.paste(adap_vp, (0, 0), make_squircle_mask(vp, radius=vp * 0.24))
    place_tile(708, adap_sq.resize((tile, tile), Image.Resampling.LANCZOS), "Adaptive (Rounded)", "72dp viewport")

    chk = make_checker(432, 432, cell=18)
    chk.alpha_composite(adaptive_fg_432)
    ov = Image.new("RGBA", (432, 432), (0, 0, 0, 0))
    ov_draw = ImageDraw.Draw(ov)
    safe_d = round(432 * 66 / 108)
    sp = (432 - safe_d) // 2
    ov_draw.ellipse((sp, sp, sp + safe_d, sp + safe_d), outline=(220, 40, 40, 110), width=2)
    ov_draw.rectangle((pad_vp, pad_vp, pad_vp + vp, pad_vp + vp), outline=(30, 120, 220, 110), width=2)
    chk.alpha_composite(ov)
    place_tile(932, chk.resize((tile, tile), Image.Resampling.LANCZOS), "Foreground Only", "Red=66dp, Blue=72dp")

    y_row2 = 684
    mono_vp = adaptive_mono_432.crop((pad_vp, pad_vp, pad_vp + vp, pad_vp + vp))

    mono_tinted = Image.new("RGBA", (vp, vp), (210, 228, 244, 255))
    mono_tinted.paste(Image.new("RGBA", (vp, vp), (20, 62, 92, 255)), (0, 0), mono_vp.getchannel("A"))
    mono_circle = Image.new("RGBA", (vp, vp), (0, 0, 0, 0))
    mono_circle.paste(mono_tinted, (0, 0), make_circle_mask(vp))
    canvas.alpha_composite(mono_circle.resize((112, 112), Image.Resampling.LANCZOS), (36, y_row2))
    draw.text((168, y_row2 + 24), "Monochrome (Light)", fill=(20, 24, 30, 255), font=font_b)
    draw.text((168, y_row2 + 48), "Material You Android 13+", fill=(85, 92, 102, 255), font=font)

    mono_dark = Image.new("RGBA", (vp, vp), (42, 66, 84, 255))
    mono_dark.paste(Image.new("RGBA", (vp, vp), (196, 228, 250, 255)), (0, 0), mono_vp.getchannel("A"))
    mono_circle_d = Image.new("RGBA", (vp, vp), (0, 0, 0, 0))
    mono_circle_d.paste(mono_dark, (0, 0), make_circle_mask(vp))
    canvas.alpha_composite(mono_circle_d.resize((112, 112), Image.Resampling.LANCZOS), (484, y_row2))
    draw.text((616, y_row2 + 24), "Monochrome (Dark)", fill=(20, 24, 30, 255), font=font_b)
    draw.text((616, y_row2 + 48), "Accents punched via alpha", fill=(85, 92, 102, 255), font=font)

    ic32_zoom = frames[32].resize((112, 112), Image.Resampling.NEAREST)
    canvas.alpha_composite(ic32_zoom, (932, y_row2))
    draw.text((1060, y_row2 + 24), "ICO 32px (Nearest)", fill=(20, 24, 30, 255), font=font_b)
    draw.text((1060, y_row2 + 48), "Edge & tick clarity", fill=(85, 92, 102, 255), font=font)

    canvas.convert("RGB").save(preview_path, format="PNG")
    print(f"Saved preview contact sheet: {preview_path}")


def verify_outputs(ico_path: Path) -> None:
    frames = read_ico_frames(ico_path)
    assert list(frames.keys()) == list(ICO_SIZES), f"ICO size mismatch: {list(frames.keys())}"
    for name, exp in (("logo.png", (1000, 1000)), ("logo-256.png", (256, 256)), ("logo-128.png", (128, 128))):
        p = ASSETS_DIR / name
        with Image.open(p) as im:
            assert im.mode == "RGBA", f"{p} mode={im.mode}"
            if name != "logo.png":
                assert im.size == exp, f"{p} size={im.size}"
    for folder, sz in ADAPTIVE_SIZES.items():
        for fn in ("ic_launcher_foreground.png", "ic_launcher_monochrome.png"):
            p = ANDROID_RES / folder / fn
            with Image.open(p) as im:
                assert im.size == (sz, sz) and im.mode == "RGBA", f"{p} size={im.size} mode={im.mode}"
    for folder, sz in LEGACY_SIZES.items():
        for fn in ("ic_launcher.png", "ic_launcher_round.png"):
            p = ANDROID_RES / folder / fn
            with Image.open(p) as im:
                assert im.size == (sz, sz) and im.mode == "RGBA", f"{p} size={im.size} mode={im.mode}"
    print(f"Verified: {ico_path.name} ({len(frames)} frames, {ico_path.stat().st_size} bytes), 3 Assets PNGs, 20 Android mipmap PNGs.")


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Regenerate SillyMIDI Windows and Android icons.")
    parser.add_argument("source", type=Path, help="Path to source square PNG (e.g. 1000x1000 RGBA).")
    parser.add_argument("--bg", help="Background color as #RRGGBB (default: auto-sampled from source).")
    parser.add_argument("--fg-scale", type=float, default=0.576, help="Adaptive foreground scale on 1080px canvas (default: 0.576).")
    parser.add_argument("--round-scale", type=float, default=0.80, help="Legacy round foreground scale (default: 0.80).")
    parser.add_argument("--preview", type=Path, help="Optional output path for visual preview contact sheet PNG.")
    parser.add_argument("--update-bg-xml", action="store_true", help="Write background hex color to ic_launcher_background.xml.")
    args = parser.parse_args(argv)

    src_path = args.source.resolve()
    if not src_path.is_file():
        print(f"Error: source file not found: {src_path}", file=sys.stderr)
        return 1

    src_im = Image.open(src_path).convert("RGBA")
    if src_im.size[0] != src_im.size[1]:
        print(f"Error: source image must be square, got {src_im.size}", file=sys.stderr)
        return 1

    bg_rgb = parse_hex_color(args.bg) if args.bg else sample_bg_color(src_im)
    bg_hex = format_hex_color(bg_rgb)
    bg_rgba = (*bg_rgb, 255)
    print(f"Source: {src_path} ({src_im.size[0]}x{src_im.size[1]}), background: {bg_hex}")

    ASSETS_DIR.mkdir(parents=True, exist_ok=True)
    master_path = ASSETS_DIR / "logo.png"
    if src_path != master_path.resolve():
        shutil.copyfile(src_path, master_path)
    print(f"Master: {master_path} ({master_path.stat().st_size} bytes)")

    for sz in (128, 256):
        out_p = ASSETS_DIR / f"logo-{sz}.png"
        src_im.resize((sz, sz), Image.Resampling.LANCZOS).save(out_p, format="PNG", optimize=True)
        print(f"Wrote {out_p.name} ({out_p.stat().st_size} bytes)")

    ico_path = ASSETS_DIR / "logo.ico"
    write_ico(src_im, ico_path, ICO_SIZES)
    print(f"Wrote {ico_path.name} ({ico_path.stat().st_size} bytes)")

    fg_master = extract_foreground(src_im, bg_rgb)

    adaptive_fg_1080 = Image.new("RGBA", (1080, 1080), (0, 0, 0, 0))
    fg_px = round(1080 * args.fg_scale)
    fg_off = (1080 - fg_px) // 2
    adaptive_fg_1080.alpha_composite(fg_master.resize((fg_px, fg_px), Image.Resampling.LANCZOS), (fg_off, fg_off))
    adaptive_mono_1080 = make_monochrome(adaptive_fg_1080)

    round_size = 1000
    round_bg = Image.new("RGBA", (round_size, round_size), bg_rgba)
    r_px = round(round_size * args.round_scale)
    r_off = (round_size - r_px) // 2
    round_bg.alpha_composite(fg_master.resize((r_px, r_px), Image.Resampling.LANCZOS), (r_off, r_off))
    round_master = Image.new("RGBA", (round_size, round_size), (0, 0, 0, 0))
    round_master.paste(round_bg, (0, 0), make_circle_mask(round_size, supersample=4))

    for folder, sz in ADAPTIVE_SIZES.items():
        d = ANDROID_RES / folder
        d.mkdir(parents=True, exist_ok=True)
        adaptive_fg_1080.resize((sz, sz), Image.Resampling.LANCZOS).save(d / "ic_launcher_foreground.png", format="PNG", optimize=True)
        adaptive_mono_1080.resize((sz, sz), Image.Resampling.LANCZOS).save(d / "ic_launcher_monochrome.png", format="PNG", optimize=True)

    for folder, sz in LEGACY_SIZES.items():
        d = ANDROID_RES / folder
        d.mkdir(parents=True, exist_ok=True)
        src_im.resize((sz, sz), Image.Resampling.LANCZOS).save(d / "ic_launcher.png", format="PNG", optimize=True)
        round_master.resize((sz, sz), Image.Resampling.LANCZOS).save(d / "ic_launcher_round.png", format="PNG", optimize=True)

    if args.update_bg_xml:
        BG_XML_PATH.parent.mkdir(parents=True, exist_ok=True)
        BG_XML_PATH.write_text(
            f'<?xml version="1.0" encoding="utf-8"?>\n'
            f'<resources>\n'
            f'  <color name="ic_launcher_background">{bg_hex}</color>\n'
            f'</resources>\n',
            encoding="utf-8",
        )
        print(f"Updated {BG_XML_PATH.relative_to(REPO_ROOT)} -> {bg_hex}")

    verify_outputs(ico_path)

    if args.preview:
        render_preview(
            args.preview,
            ico_path,
            bg_rgba,
            adaptive_fg_1080.resize((432, 432), Image.Resampling.LANCZOS),
            adaptive_mono_1080.resize((432, 432), Image.Resampling.LANCZOS),
        )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
