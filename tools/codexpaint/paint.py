"""Cut the painted codex vignettes (one or two pictures per lore category) into a pixel atlas for the codex.

The sources are two packed Higgsfield sheets of 16 framed vignettes (tools/codexpaint/src/a.webp, b.webp; the job ids
are in src/manifest.json). Sheet b is a clean 4x4 grid; sheet a's top row holds three wider frames, so every picture is
named by its box. Each box is shrunk past its gold frame, centre-cropped to 4:3, scaled to W x H, sharpened and snapped
to a small palette; the client draws the frame itself.

    python3 tools/codexpaint/paint.py --out client/assets/codex
"""

from __future__ import annotations

import argparse
import json
import pathlib

from PIL import Image, ImageEnhance, ImageFilter

HERE = pathlib.Path(__file__).resolve().parent
W, H = 128, 96
COLOURS = 40
INSET = 9

_B = [(12, 248), (266, 502), (520, 756), (775, 1010)]
_BY = [(12, 248), (265, 500), (518, 755), (772, 1008)]


def b(row: int, col: int) -> tuple[str, tuple[int, int, int, int]]:
    return "b", (_B[col][0], _BY[row][0], _B[col][1], _BY[row][1])


# picture name -> (sheet, box). Names are "<category>_<n>"; the codex picks among a category's by entry.
PICTURES: dict[str, tuple[str, tuple[int, int, int, int]]] = {
    "myth_1": ("a", (22, 20, 320, 242)),
    "myth_2": b(0, 0),
    "folktale_1": ("a", (360, 20, 662, 242)),
    "folktale_2": b(0, 1),
    "figure_1": ("a", (703, 20, 1004, 242)),
    "figure_2": b(0, 2),
    "legend_1": b(0, 3),
    "era_1": ("a", (18, 270, 242, 494)),
    "era_2": b(1, 0),
    "dynasty_1": ("a", (270, 270, 500, 494)),
    "dynasty_2": b(1, 1),
    "place_1": ("a", (527, 270, 754, 494)),
    "place_2": b(1, 2),
    "realm_1": ("a", (780, 270, 1006, 494)),
    "realm_2": b(1, 3),
    "history_1": ("a", (18, 520, 242, 742)),
    "history_2": b(2, 0),
    "people_1": ("a", (270, 520, 500, 742)),
    "people_2": b(2, 1),
    "world_1": ("a", (527, 520, 754, 742)),
    "world_2": b(2, 2),
    "prophecy_1": ("a", (783, 520, 1006, 742)),
    "prophecy_2": b(2, 3),
    "mystery_1": ("a", (18, 770, 242, 996)),
    "mystery_2": b(3, 0),
    "mystery_3": b(3, 1),
    "mystery_4": b(3, 2),
    "mystery_5": b(3, 3),
    "chronicle_1": ("a", (270, 770, 500, 996)),
    "tales_1": ("a", (787, 770, 1006, 996)),
}


def cut(sheet: Image.Image, box: tuple[int, int, int, int]) -> Image.Image:
    x0, y0, x1, y1 = box
    x0, y0, x1, y1 = x0 + INSET, y0 + INSET, x1 - INSET, y1 - INSET
    w, h = x1 - x0, y1 - y0
    # Centre-crop to the vignette's 4:3.
    if w / h > W / H:
        nw = round(h * W / H)
        x0 += (w - nw) // 2
        x1 = x0 + nw
    else:
        nh = round(w * H / W)
        y0 += (h - nh) // 2
        y1 = y0 + nh
    pic = sheet.crop((x0, y0, x1, y1)).resize((W, H), Image.LANCZOS)
    pic = pic.filter(ImageFilter.UnsharpMask(radius=1.2, percent=90, threshold=2))
    pic = ImageEnhance.Contrast(pic).enhance(1.08)
    pic = ImageEnhance.Color(pic).enhance(1.1)
    return pic.quantize(COLOURS, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE).convert("RGBA")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--out", type=pathlib.Path, required=True)
    args = parser.parse_args()
    sheets = {name: Image.open(HERE / "src" / f"{name}.webp").convert("RGB") for name in ("a", "b")}
    columns = 6
    rows = (len(PICTURES) + columns - 1) // columns
    atlas = Image.new("RGBA", (columns * W, rows * H), (0, 0, 0, 0))
    pieces: dict[str, list[int]] = {}
    for i, (name, (sheet, box)) in enumerate(PICTURES.items()):
        x, y = i % columns * W, i // columns * H
        atlas.paste(cut(sheets[sheet], box), (x, y))
        pieces[name] = [x, y, W, H]
    args.out.mkdir(parents=True, exist_ok=True)
    atlas.save(args.out / "codex.png", optimize=True)
    (args.out / "codex.json").write_text(json.dumps({"version": 1, "source": "tools/codexpaint/paint.py", "pieces": pieces}, indent=1) + "\n")
    print(f"{len(pieces)} vignettes -> {args.out / 'codex.png'}")


if __name__ == "__main__":
    main()
