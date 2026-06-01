"""Generates installer/bifrost.ico.
A bold 'B' in a near-white on a deep navy circle; multi-resolution
ICO (16/32/48/64/128/256) so Explorer, the taskbar, and the install
wizard all pick up a crisp version.

Run once from the repo root:
    py installer\bifrost.ico.py
"""
from PIL import Image, ImageDraw, ImageFont
from pathlib import Path
import sys

OUT = Path(__file__).resolve().parent / "bifrost.ico"
BG, FG = (15, 23, 42, 255), (220, 232, 248, 255)   # navy / off-white
SIZES = [256, 128, 64, 48, 32, 16]


def find_font(size: int) -> ImageFont.FreeTypeFont:
    for path in (
        r"C:\Windows\Fonts\segoeuib.ttf",
        r"C:\Windows\Fonts\arialbd.ttf",
        r"C:\Windows\Fonts\seguisb.ttf",
    ):
        try:
            return ImageFont.truetype(path, size)
        except OSError:
            continue
    print("no bold font found; aborting", file=sys.stderr)
    sys.exit(1)


def render(px: int) -> Image.Image:
    img = Image.new("RGBA", (px, px), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    pad = max(1, px // 16)
    d.ellipse((pad, pad, px - pad, px - pad), fill=BG)
    font = find_font(int(px * 0.68))
    text = "B"
    bbox = d.textbbox((0, 0), text, font=font)
    w, h = bbox[2] - bbox[0], bbox[3] - bbox[1]
    x = (px - w) / 2 - bbox[0]
    y = (px - h) / 2 - bbox[1] - max(1, px // 32)
    d.text((x, y), text, fill=FG, font=font)
    return img


frames = [render(s) for s in SIZES]
frames[0].save(OUT, format="ICO", sizes=[(s, s) for s in SIZES])
print(f"wrote {OUT} ({OUT.stat().st_size} bytes, sizes={SIZES})")
