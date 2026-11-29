"""Draws the MacroHub icon (a central hub with three connected nodes) and writes
MacroHub.ico (16-256 px) and MacroHub.png. Run: python3 make_icon.py"""
import math
import os
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
S = 1024  # draw large, downscale for clean edges


def lerp(a, b, t):
    return tuple(round(a[i] + (b[i] - a[i]) * t) for i in range(3))


def draw(size=S, simple=False):
    img = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    # diagonal violet gradient tile
    top, bottom = (124, 92, 255), (64, 44, 190)
    grad = Image.new("RGBA", (size, size))
    gp = grad.load()
    for y in range(size):
        for x in range(size):
            gp[x, y] = lerp(top, bottom, (x + y) / (2 * size)) + (255,)
    mask = Image.new("L", (size, size), 0)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, size - 1, size - 1], radius=int(size * 0.23), fill=255)
    img.paste(grad, (0, 0), mask)

    d = ImageDraw.Draw(img)
    c = size / 2
    white = (255, 255, 255, 255)
    ring_r, ring_w = size * 0.17, size * (0.075 if simple else 0.06)
    node_r, spoke_w, reach = size * (0.09 if simple else 0.075), size * (0.065 if simple else 0.05), size * 0.33
    for deg in (-90, 30, 150):  # top, lower-right, lower-left
        a = math.radians(deg)
        nx, ny = c + reach * math.cos(a), c + reach * math.sin(a)
        sx, sy = c + ring_r * math.cos(a), c + ring_r * math.sin(a)
        d.line([(sx, sy), (nx, ny)], fill=white, width=int(spoke_w))
        d.ellipse([nx - node_r, ny - node_r, nx + node_r, ny + node_r], fill=white)
    d.ellipse([c - ring_r, c - ring_r, c + ring_r, c + ring_r], outline=white, width=int(ring_w))
    dot = size * 0.06
    d.ellipse([c - dot, c - dot, c + dot, c + dot], fill=white)
    return img


def main():
    big = draw()
    small = draw(simple=True)  # thicker strokes read better at 16-32 px
    frames = []
    for px in (16, 24, 32, 48, 64, 128, 256):
        src = small if px <= 32 else big
        frames.append(src.resize((px, px), Image.LANCZOS))
    frames[-1].save(os.path.join(HERE, "MacroHub.ico"), sizes=[f.size for f in frames], append_images=frames[:-1])
    big.resize((256, 256), Image.LANCZOS).save(os.path.join(HERE, "MacroHub.png"))


if __name__ == "__main__":
    main()
