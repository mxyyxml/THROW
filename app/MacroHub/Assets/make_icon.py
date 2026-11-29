"""Draws the MacroHub mark: an "M" monogram on a graphite tile whose middle stroke is an amber
"press" chevron. Writes MacroHub.ico (16-256 px) and MacroHub.png. Run: python3 make_icon.py"""
import os
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
S = 1024  # drawn large, downscaled for clean edges

GRAPHITE = (30, 32, 38, 255)
RIM = (66, 70, 80, 255)        # keeps the tile visible on dark taskbars
WHITE = (236, 234, 228, 255)   # warm off-white legs
AMBER = (232, 163, 61, 255)    # the one accent colour of the brand


def mark(size: int = S) -> Image.Image:
    im = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    rim = max(1, round(size * 0.012))
    d.rounded_rectangle([0, 0, size - 1, size - 1], radius=round(size * 0.2), fill=RIM)
    d.rounded_rectangle([rim, rim, size - 1 - rim, size - 1 - rim], radius=round(size * 0.2) - rim, fill=GRAPHITE)
    w = size * 0.12                                   # stroke width
    x0, x1, y0, y1 = size * 0.25, size * 0.75, size * 0.24, size * 0.76
    d.rectangle([x0 - w / 2, y0, x0 + w / 2, y1], fill=WHITE)
    d.rectangle([x1 - w / 2, y0, x1 + w / 2, y1], fill=WHITE)
    tip, thick = size * 0.56, w * 1.25
    d.polygon([(x0 + w / 2, y0), (size / 2, tip), (x1 - w / 2, y0),
               (x1 - w / 2, y0 + thick), (size / 2, tip + thick), (x0 + w / 2, y0 + thick)], fill=AMBER)
    return im


def main():
    big = mark()
    frames = [big.resize((px, px), Image.LANCZOS) for px in (16, 24, 32, 48, 64, 128, 256)]
    frames[-1].save(os.path.join(HERE, "MacroHub.ico"), sizes=[f.size for f in frames], append_images=frames[:-1])
    big.resize((256, 256), Image.LANCZOS).save(os.path.join(HERE, "MacroHub.png"))


if __name__ == "__main__":
    main()
