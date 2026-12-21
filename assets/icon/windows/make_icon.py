#!/usr/bin/env python3
"""Gera capsula.ico e capsula-1024.png. Requer Pillow."""

from functools import partial
from pathlib import Path

from PIL import Image, ImageDraw, ImageOps


OUTPUT = Path(__file__).resolve().parent
SIZES = (16, 20, 24, 32, 40, 48, 64, 96, 128, 256)


def draw_rounded_box(icon, bounds, radius, top, bottom=None):
    scale = icon.width / 64
    left, upper, right, lower = (round(value * scale) for value in bounds)
    width, height = right - left, lower - upper
    mask = Image.new("L", (width, height))
    ImageDraw.Draw(mask).rounded_rectangle(
        (0, 0, width - 1, height - 1), radius=round(radius * scale), fill=255,
    )
    if bottom is None:
        layer = Image.new("RGBA", mask.size, top)
    else:
        ramp = Image.linear_gradient("L").resize(mask.size, Image.Resampling.BILINEAR)
        layer = ImageOps.colorize(ramp, top, bottom).convert("RGBA")
    layer.putalpha(mask)
    icon.alpha_composite(layer, (left, upper))


def render_capsule(size: int) -> Image.Image:
    canvas_size = max(4 * size, 128)
    icon = Image.new("RGBA", (canvas_size, canvas_size))
    rounded_box = partial(draw_rounded_box, icon)

    # O formato horizontal reproduz a pílula exibida no desktop.
    if size <= 24:
        rounded_box((2, 13, 62, 51), 19, "#8a8bb6")
        rounded_box((5, 16, 59, 48), 16, "#182439")
        points = [(12, 37), (23, 30), (33, 36), (51, 25)]
        line_width = 6.5
    else:
        rounded_box((2, 13, 62, 51), 19, "#aeaedb", "#5b668d")
        rounded_box((4, 15, 60, 49), 17, "#2b3b54", "#141e31")
        points = [(12, 37), (18, 37), (25, 29), (34, 36), (45, 25), (52, 25)]
        line_width = 5

    scale = canvas_size / 64
    width = round(line_width * scale)
    radius = width / 2
    trace = [(x * scale, y * scale) for x, y in points]
    draw = ImageDraw.Draw(icon)
    mint = "#8bf6c4"
    draw.line(trace, width=width, fill=mint)
    for x, y in trace:
        draw.ellipse((x - radius, y - radius, x + radius, y + radius), fill=mint)

    return icon.resize((size, size), Image.Resampling.LANCZOS)


def main() -> None:
    frames = {size: render_capsule(size) for size in SIZES}
    frames[256].save(
        OUTPUT / "capsula.ico",
        sizes=[(size, size) for size in SIZES],
        append_images=[frames[size] for size in SIZES if size != 256],
    )
    render_capsule(1024).save(OUTPUT / "capsula-1024.png", optimize=True)


if __name__ == "__main__":
    main()
