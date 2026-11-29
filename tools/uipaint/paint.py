#!/usr/bin/env python3
"""Paints Hanul's UI kit: nine-slice panels, buttons, chips and key caps plus a sheet of 9x9 icons.

Everything is drawn at the game's native pixel scale (640x360), so corners are stepped pixel curves and no piece
is ever smoothed. The palette lives in PALETTE below and mirrors client/src/Ui/UiPalette.cs. The output is
client/assets/ui/hanul/<piece>.png, icons.png and kit.json (margins, shadow and icon cells), which the client's
UiKit reads. Re-run after changing this file and commit the PNGs:

    python3 tools/uipaint/paint.py --out client/assets/ui/hanul
"""

from __future__ import annotations

import argparse
import json
import math
from pathlib import Path

from PIL import Image

HERE = Path(__file__).resolve().parent


def hexa(value: str, alpha: int = 255) -> tuple[int, int, int, int]:
    value = value.lstrip("#")
    return (int(value[0:2], 16), int(value[2:4], 16), int(value[4:6], 16), alpha)


# Ink-and-lantern palette: deep plum-navy panels, warm cream text, gold trim, jade and vermilion accents.
PALETTE = {
    "void": "#0d0b14",
    "ink": "#1a1726",
    "panel": "#252036",
    "panel_hi": "#3a3352",
    "card": "#2f2944",
    "card_hi": "#463e63",
    "line": "#574d78",
    "well": "#141120",
    "cream": "#f6ecd6",
    "cream_lo": "#cdbf9f",
    "gold": "#f0c45a",
    "gold_hi": "#ffe59a",
    "gold_lo": "#a8782c",
    "jade": "#62c59c",
    "vermilion": "#e2574c",
    "sky": "#79b6e8",
    "plum": "#c27bd6",
    "leaf": "#8fcf5e",
    "rice": "#fff7e6",
    "steel": "#b9c3d6",
    "steel_lo": "#6f7a92",
    "wood": "#9a6a3c",
    "red_lo": "#8f2f2a",
}


def col(name: str, alpha: int = 255) -> tuple[int, int, int, int]:
    return hexa(PALETTE[name], alpha)


def insets(radius: int) -> list[int]:
    """Columns to skip on each corner row, giving a stepped circle (r=4 -> 4,2,1,1)."""
    return [radius - math.floor(math.sqrt(radius * radius - (radius - i) ** 2)) for i in range(radius)]


def mask(width: int, height: int, radius: int) -> list[list[bool]]:
    cut = insets(radius)
    rows = []
    for y in range(height):
        skip = 0
        if y < radius:
            skip = cut[y]
        elif y >= height - radius:
            skip = cut[height - 1 - y]
        rows.append([skip <= x < width - skip for x in range(width)])
    return rows


def edge(m: list[list[bool]], x: int, y: int) -> bool:
    h, w = len(m), len(m[0])
    if not m[y][x]:
        return False
    for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
        nx, ny = x + dx, y + dy
        if nx < 0 or ny < 0 or nx >= w or ny >= h or not m[ny][nx]:
            return True
    return False


def box(
    width: int,
    height: int,
    radius: int,
    fill: tuple,
    outline: tuple | None,
    highlight: tuple | None = None,
    shade: tuple | None = None,
    bevel: int = 0,
    bevel_color: tuple | None = None,
    shadow: int = 0,
    accent: tuple | None = None,
    border: tuple | None = None,
) -> Image.Image:
    """One rounded piece. bevel = darker lip at the bottom (buttons), shadow = soft drop below the outline."""
    img = Image.new("RGBA", (width, height + shadow), (0, 0, 0, 0))
    px = img.load()
    body_h = height
    m = mask(width, body_h, radius)
    if shadow:
        sm = mask(width, body_h, radius)
        for y in range(body_h):
            for x in range(width):
                if sm[y][x]:
                    px[x, y + shadow] = (0, 0, 0, 70)
    for y in range(body_h):
        for x in range(width):
            if not m[y][x]:
                continue
            px[x, y] = fill
    if bevel and bevel_color:
        for y in range(body_h - bevel - 1, body_h):
            for x in range(width):
                if m[y][x]:
                    px[x, y] = bevel_color
    if highlight:
        # The first lit row inside the outline, and a fainter second one.
        for x in range(width):
            for y in range(body_h):
                if m[y][x] and not edge(m, x, y):
                    px[x, y] = highlight
                    break
    if shade:
        for x in range(width):
            for y in range(body_h - bevel - 2 if bevel else body_h - 1, 0, -1):
                if m[y][x] and not edge(m, x, y):
                    px[x, y] = shade
                    break
    if accent:
        # A gold rule two pixels under the top edge: the header strip of a titled panel.
        cut = insets(radius)
        for x in range(radius + 1, width - radius - 1):
            px[x, 2] = accent
        del cut
    if border:
        # An inner trim one pixel inside the outline (selected cards, hovered buttons).
        inner = [[m[y][x] and not edge(m, x, y) for x in range(width)] for y in range(body_h)]
        for y in range(body_h):
            for x in range(width):
                if edge(inner, x, y):
                    px[x, y] = border
    if outline:
        for y in range(body_h):
            for x in range(width):
                if edge(m, x, y):
                    px[x, y] = outline
    return img


def corner_knots(img: Image.Image, color: tuple, radius: int) -> None:
    """Little gold knots at the four corners, the one ornament that makes a panel read as Hanul."""
    px = img.load()
    w = img.width
    h = img.height
    for cx, cy in ((radius + 1, radius + 1), (w - radius - 2, radius + 1)):
        for dx, dy in ((0, 0), (1, 0), (-1, 0), (0, 1), (0, -1)):
            px[cx + dx, cy + dy] = color if (dx, dy) != (0, 0) else col("gold_hi")
    del h


PIECES: dict[str, dict] = {}


def piece(name: str, img: Image.Image, margin: tuple[int, int, int, int], content: tuple[int, int, int, int], shadow: int = 0) -> None:
    PIECES[name] = {"image": img, "margin": margin, "content": content, "shadow": shadow}


def build() -> None:
    S = 24
    # Panels: the windows of every screen.
    p = box(S, S, 4, col("panel", 242), col("void"), highlight=col("panel_hi"), shadow=2)
    piece("panel", p, (6, 6, 6, 6), (8, 8, 8, 8), shadow=2)
    p = box(S, S, 4, col("panel", 242), col("void"), highlight=col("panel_hi"), shadow=2, accent=col("gold"))
    corner_knots(p, col("gold_lo"), 4)
    piece("panel_title", p, (8, 8, 8, 8), (10, 10, 10, 8), shadow=2)
    piece("panel_glass", box(S, S, 4, col("ink", 200), col("void", 220), highlight=col("line", 200)), (6, 6, 6, 6), (6, 5, 6, 5))
    # Cards: rows and tiles inside a panel.
    piece("card", box(16, 16, 3, col("card"), col("void", 200), highlight=col("card_hi")), (4, 4, 4, 4), (4, 3, 4, 3))
    piece("card_selected", box(16, 16, 3, col("card_hi"), col("void"), highlight=col("gold_hi"), border=col("gold")), (4, 4, 4, 4), (4, 3, 4, 3))
    piece("well", box(16, 16, 3, col("well", 235), col("void", 160), highlight=col("void", 200)), (4, 4, 4, 4), (4, 3, 4, 3))
    # Buttons: a chunky lip that disappears when pressed.
    piece("button", box(S, S, 3, col("card"), col("void"), highlight=col("card_hi"), bevel=2, bevel_color=col("ink")), (5, 5, 5, 6), (8, 3, 8, 5))
    piece("button_hover", box(S, S, 3, col("card_hi"), col("void"), highlight=col("gold_hi"), bevel=2, bevel_color=col("ink"), border=col("gold", 200)), (5, 5, 5, 6), (8, 3, 8, 5))
    pressed = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    pressed.paste(box(S, S - 2, 3, col("card"), col("void"), highlight=col("ink")), (0, 2))
    piece("button_pressed", pressed, (5, 6, 5, 5), (8, 5, 8, 3))
    piece("button_disabled", box(S, S, 3, col("panel", 200), col("void", 160), bevel=2, bevel_color=col("ink", 200)), (5, 5, 5, 6), (8, 3, 8, 5))
    piece("button_primary", box(S, S, 3, col("gold"), col("void"), highlight=col("gold_hi"), bevel=2, bevel_color=col("gold_lo")), (5, 5, 5, 6), (8, 3, 8, 5))
    piece("button_primary_hover", box(S, S, 3, col("gold_hi"), col("void"), highlight=col("rice"), bevel=2, bevel_color=col("gold_lo")), (5, 5, 5, 6), (8, 3, 8, 5))
    pp = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    pp.paste(box(S, S - 2, 3, col("gold"), col("void"), highlight=col("gold_lo")), (0, 2))
    piece("button_primary_pressed", pp, (5, 6, 5, 5), (8, 5, 8, 3))
    # Chips and pills: the top bar, tags and toasts.
    piece("chip", box(14, 12, 5, col("ink", 225), col("void", 200), highlight=col("line", 230)), (6, 5, 6, 5), (6, 1, 6, 1))
    piece("chip_gold", box(14, 12, 5, col("gold"), col("void"), highlight=col("gold_hi"), shade=col("gold_lo")), (6, 5, 6, 5), (6, 1, 6, 1))
    piece("chip_red", box(14, 12, 5, col("vermilion"), col("void"), highlight=col("rice", 160), shade=col("red_lo")), (6, 5, 6, 5), (6, 1, 6, 1))
    piece("chip_jade", box(14, 12, 5, col("jade"), col("void"), highlight=col("rice", 160)), (6, 5, 6, 5), (6, 1, 6, 1))
    # A key cap for hints such as [Q] or [Tab].
    piece("keycap", box(12, 12, 2, col("cream"), col("void"), bevel=1, bevel_color=col("cream_lo")), (3, 3, 3, 4), (3, 0, 3, 2))
    # Bars: a dark rounded track; the client fills it with a flat colour.
    piece("bar", box(10, 6, 2, col("well"), col("void")), (3, 2, 3, 2), (1, 1, 1, 1))
    # The tab strip of the court: an idle and an active tab.
    piece("tab", box(16, 14, 3, col("ink", 230), col("void", 200), highlight=col("line")), (4, 4, 4, 4), (6, 1, 6, 1))
    piece("tab_active", box(16, 14, 3, col("gold"), col("void"), highlight=col("gold_hi")), (4, 4, 4, 4), (6, 1, 6, 1))


# 9x9 icons as text grids; letters pick palette colours.
ICON_COLORS = {
    "k": "void", "c": "cream", "C": "cream_lo", "g": "gold", "G": "gold_hi", "o": "gold_lo", "j": "jade", "r": "vermilion",
    "R": "red_lo", "s": "sky", "p": "plum", "l": "leaf", "w": "rice", "t": "steel", "T": "steel_lo", "d": "wood",
}

ICONS: dict[str, list[str]] = {
    "silver": [
        "..kkkkk..",
        ".kGGGGgk.",
        "kGgggggok",
        "kGgkkkgok",
        "kGgkgkgok",
        "kGgkkkgok",
        "kgggggook",
        ".koooook.",
        "..kkkkk..",
    ],
    "food": [
        "...w.w...",
        "..wkwkw..",
        ".kwwwwwk.",
        "kddddddRk",
        "kdwddddRk",
        ".kddddRk.",
        "..kRRRk..",
        "...kkk...",
        ".........",
    ],
    "men": [
        "...kkk...",
        "..kTtTk..",
        ".kTttttk.",
        ".kkkkkkk.",
        "..kcccRk.",
        "..kckckk.",
        "..kccck..",
        ".krrrrrk.",
        "krrrrrrrk",
    ],
    "morale": [
        "kk.......",
        "kgkkkk...",
        "kgrrrrk..",
        "kgrrrrrk.",
        "kgrrrrk..",
        "kgkkkk...",
        "kg.......",
        "kg.......",
        "kk.......",
    ],
    "fatigue": [
        "....k....",
        "...ksk...",
        "..kssk...",
        ".ksswsk..",
        "kssswssk.",
        "kssssssk.",
        "kTsssssk.",
        ".kTTssk..",
        "..kkkk...",
    ],
    "sword": [
        ".......kk",
        "......ktk",
        ".....ktk.",
        "....ktk..",
        "kk.ktk...",
        ".kgtk....",
        "..kgk....",
        ".kdkgk...",
        "kdk..k...",
    ],
    "crown": [
        ".........",
        "k...k...k",
        "kgkkgkkgk",
        "kgGggGggk",
        "kggrgjggk",
        "kgggggggk",
        "kooooooko",
        ".kkkkkkk.",
        ".........",
    ],
    "clock": [
        "..kkkkk..",
        ".kccccck.",
        "kccckccck",
        "kccckccck",
        "kccckkkck",
        "kccccccck",
        "kcccccCck",
        ".kCCCCCk.",
        "..kkkkk..",
    ],
    "castle": [
        "k.k.k.k.k",
        "ktktktktk",
        "kttttttTk",
        "kttkkktTk",
        "kttkdktTk",
        "kttkdktTk",
        "kttkdktTk",
        "kkkkkkkkk",
        ".........",
    ],
    "heart": [
        ".........",
        ".kk...kk.",
        "kwrkkkrrk",
        "krrrrrrRk",
        "krrrrrrRk",
        ".krrrrRk.",
        "..krrRk..",
        "...kRk...",
        "....k....",
    ],
    "bolt": [
        ".....kk..",
        "....kGk..",
        "...kGk...",
        "..kGgkk..",
        ".kgggggk.",
        "..kkgok..",
        "...kok...",
        "...kk....",
        "..k......",
    ],
    "scroll": [
        ".kkkkkkk.",
        "kCcccccCk",
        ".kcCCCck.",
        ".kccccck.",
        ".kcCCCck.",
        ".kccccck.",
        ".kcCCcck.",
        "kCcccccCk",
        ".kkkkkkk.",
    ],
    "star": [
        "....k....",
        "...kGk...",
        "kkkkgkkkk",
        "kGgggggok",
        ".kgggggk.",
        "..kgggk..",
        ".kgokgok.",
        ".kok.kok.",
        ".kk...kk.",
    ],
    "pause": [
        ".........",
        ".kkk.kkk.",
        ".kck.kck.",
        ".kck.kck.",
        ".kck.kck.",
        ".kck.kck.",
        ".kCk.kCk.",
        ".kkk.kkk.",
        ".........",
    ],
    "play": [
        ".kk......",
        ".kckk....",
        ".kccck...",
        ".kcccckk.",
        ".kccccCk.",
        ".kccCkk..",
        ".kcCk....",
        ".kkk.....",
        ".........",
    ],
    "map": [
        ".........",
        "kkk.kkk..",
        "kllkdddkk",
        "kllkdkdsk",
        "kllkdddsk",
        "kllkdddsk",
        "kkkkdkkkk",
        "....kk...",
        ".........",
    ],
    "seal": [
        "..kkkkk..",
        ".krrrrrk.",
        "krrwrwrRk",
        "krrwwwrRk",
        "krrrwrrRk",
        "krrwwwrRk",
        "kRrrrrRRk",
        ".kRRRRRk.",
        "..kkkkk..",
    ],
    "handshake": [
        ".........",
        "kk.....kk",
        "kdkk.kkck",
        "kddkkccck",
        ".kdddccck",
        "..kddcck.",
        "...kdck..",
        "....kk...",
        ".........",
    ],
    "lantern": [
        "...kkk...",
        "..kgggk..",
        ".krrrrrk.",
        ".krGGrrk.",
        ".krGGrrk.",
        ".krrrrrk.",
        "..kgggk..",
        "...kgk...",
        "....k....",
    ],
    "sprout": [
        ".........",
        "..kk.kk..",
        ".kllklllk",
        ".kllkllk.",
        "..kklkk..",
        "....lk...",
        "...kdk...",
        "..kddddk.",
        ".kkkkkkk.",
    ],
    "book": [
        ".........",
        ".kkk.kkk.",
        "kccckccck",
        "kcCckcCck",
        "kccckccck",
        "kcCckcCck",
        "kccckccck",
        ".kkkdkkk.",
        "....k....",
    ],
    "hammer": [
        ".kkkkk...",
        "kttttTk..",
        "kttttTk..",
        ".kkdkk...",
        "...kdk...",
        "...kdk...",
        "...kdk...",
        "...kdk...",
        "....k....",
    ],
    "pagoda": [
        "....k....",
        "...kgk...",
        ".kkkkkkk.",
        "..krrrk..",
        "kkkkkkkkk",
        ".krrrrrk.",
        "kkkkkkkkk",
        ".kdrrrdk.",
        ".kdkkkdk.",
    ],
    "fire": [
        "....r....",
        "...rrk...",
        "..krrrk..",
        ".krrgrrk.",
        ".krggrrk.",
        "krrgGgrrk",
        "krgGGGgrk",
        ".kgggggk.",
        "..kkkkk..",
    ],
    "bell": [
        "....k....",
        "...kgk...",
        "..kgGgk..",
        "..kgGgk..",
        ".kgGggok.",
        ".kgggggk.",
        "kggggggok",
        "kkkkkkkkk",
        "...kgk...",
    ],
    "lamp": [
        "....r....",
        "...rgr...",
        "....k....",
        "..kkkkk..",
        ".kgGGggk.",
        "..kgggk..",
        "...kgk...",
        "..kkkkk..",
        ".........",
    ],
}


def icon_sheet(scale_cells: int = 10) -> tuple[Image.Image, dict]:
    names = list(ICONS)
    cols = 8
    rows = (len(names) + cols - 1) // cols
    sheet = Image.new("RGBA", (cols * scale_cells, rows * scale_cells), (0, 0, 0, 0))
    px = sheet.load()
    cells = {}
    for i, name in enumerate(names):
        grid = ICONS[name]
        assert len(grid) == 9 and all(len(r) == 9 for r in grid), name
        ox, oy = (i % cols) * scale_cells, (i // cols) * scale_cells
        for y, row in enumerate(grid):
            for x, ch in enumerate(row):
                if ch == "." or ch not in ICON_COLORS:
                    continue
                px[ox + x, oy + y] = col(ICON_COLORS[ch])
        cells[name] = [ox, oy, 9, 9]
    return sheet, cells


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--out", default="client/assets/ui/hanul")
    args = parser.parse_args()
    out = Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    build()
    kit = {"pieces": {}, "palette": PALETTE}
    for name, data in PIECES.items():
        data["image"].save(out / f"{name}.png")
        kit["pieces"][name] = {"margin": data["margin"], "content": data["content"], "shadow": data["shadow"]}
    sheet, cells = icon_sheet()
    sheet.save(out / "icons.png")
    kit["icons"] = cells
    (out / "kit.json").write_text(json.dumps(kit, indent=1, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"painted {len(PIECES)} pieces and {len(cells)} icons into {out}")


if __name__ == "__main__":
    main()
