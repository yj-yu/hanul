#!/usr/bin/env python3
"""Cuts generated sprite sheets into game pieces and packs them into the atlases the client reads.

A Higgsfield "sheet" generation is one transparent picture holding a grid of separate objects (buildings, map
landmarks, item icons). sheets.json says, per atlas, which generated sheets feed it, the grid of each sheet, the
piece name in every cell and the pixel box each piece must fit. For every cell the script crops the object by its
alpha, shrinks it into the box with premultiplied box sampling, snaps alpha to on/off (no soft edges), reduces it to a
small palette, optionally adds a one-pixel dark outline, sets it on the box's feet line and packs the atlas plus
its JSON in the schema the consuming scene expects.

Usage:  python3 tools/higgsfield/sheet.py --atlas manor          # from kept sources in library/sheets/src
        python3 tools/higgsfield/sheet.py --atlas manor --fetch jobs/<file>.json   # download sheets first
"""
from __future__ import annotations

import argparse
import json
import pathlib
import urllib.request

import numpy as np
from PIL import Image

HERE = pathlib.Path(__file__).resolve().parent
SRC = HERE / "library" / "sheets" / "src"


def keep_import(png: pathlib.Path) -> None:
    """The client reads assets with FileAccess, so every shipped PNG needs a "keep" .import beside it (CI checks)."""
    marker = png.with_name(png.name + ".import")
    if not marker.exists():
        marker.write_text('[remap]\n\nimporter="keep"\n', encoding="utf-8")


def shrink(piece: Image.Image, w: int, h: int, stretch: bool) -> Image.Image:
    a = np.asarray(piece.convert("RGBA")).astype(float) / 255.0
    rgb, alpha = a[..., :3] * a[..., 3:4], a[..., 3]
    bw, bh = piece.size
    if stretch:
        tw, th = w, h
    else:
        scale = min(w / bw, h / bh)
        tw, th = max(1, round(bw * scale)), max(1, round(bh * scale))
    pre = Image.fromarray((np.dstack([rgb, alpha]) * 255).round().astype(np.uint8), "RGBA")
    small = np.asarray(pre.resize((tw, th), Image.Resampling.BOX)).astype(float) / 255.0
    al = small[..., 3]
    col = np.where(al[..., None] > 0, small[..., :3] / np.maximum(al[..., None], 1e-6), 0)
    out = np.dstack([np.clip(col, 0, 1) * 255, np.where(al >= 0.5, 255, 0)]).round().astype(np.uint8)
    return Image.fromarray(out, "RGBA")


def quantise(sprite: Image.Image, colours: int) -> Image.Image:
    a = np.asarray(sprite)
    mask = a[..., 3] > 0
    if not mask.any():
        return sprite
    rgb = Image.fromarray(a[..., :3])
    q = np.asarray(rgb.quantize(colors=colours, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE).convert("RGB"))
    out = a.copy()
    out[..., :3] = np.where(mask[..., None], q, 0)
    return Image.fromarray(out, "RGBA")


def outline(sprite: Image.Image, colour=(28, 20, 24)) -> Image.Image:
    a = np.asarray(sprite).copy()
    solid = a[..., 3] > 0
    grown = solid.copy()
    grown[1:, :] |= solid[:-1, :]
    grown[:-1, :] |= solid[1:, :]
    grown[:, 1:] |= solid[:, :-1]
    grown[:, :-1] |= solid[:, 1:]
    edge = grown & ~solid
    a[edge] = (*colour, 255)
    return Image.fromarray(a, "RGBA")


def components(mask: np.ndarray) -> list[np.ndarray]:
    """Four-connected regions of a boolean mask, as boolean masks, largest first."""
    seen = np.zeros_like(mask)
    found = []
    h, w = mask.shape
    for sy, sx in zip(*np.nonzero(mask)):
        if seen[sy, sx]:
            continue
        region = np.zeros_like(mask)
        stack = [(sy, sx)]
        seen[sy, sx] = True
        while stack:
            y, x = stack.pop()
            region[y, x] = True
            for ny, nx in ((y + 1, x), (y - 1, x), (y, x + 1), (y, x - 1)):
                if 0 <= ny < h and 0 <= nx < w and mask[ny, nx] and not seen[ny, nx]:
                    seen[ny, nx] = True
                    stack.append((ny, nx))
        found.append(region)
    return sorted(found, key=lambda r: -int(r.sum()))


def cut(sheet: Image.Image, cols: int, rows: int, index: int, alpha_min: int = 32) -> Image.Image:
    """Crops one grid cell to its object: drops a hazy backdrop (alpha below alpha_min) and specks far smaller than the object."""
    cw, ch = sheet.width / cols, sheet.height / rows
    c, r = index % cols, index // cols
    cell = sheet.crop((round(c * cw), round(r * ch), round((c + 1) * cw), round((r + 1) * ch)))
    a = np.asarray(cell).copy()
    solid = a[..., 3] >= alpha_min
    parts = components(solid)
    if parts:
        keep = np.zeros_like(solid)
        biggest = int(parts[0].sum())
        for i, part in enumerate(parts):
            # A non-main part on the cell edge is a neighbour's overhang cut in half: drop it.
            edge = part[0].any() or part[-1].any() or part[:, 0].any() or part[:, -1].any()
            if part.sum() >= biggest * 0.02 and (i == 0 or not edge):
                keep |= part
        solid = keep
    a[..., 3] = np.where(solid, np.maximum(a[..., 3], 255 if alpha_min > 32 else 0), 0)
    cell = Image.fromarray(a, "RGBA")
    alpha = solid
    ys, xs = np.nonzero(alpha)
    if len(xs) == 0:
        raise SystemExit(f"empty cell {index}")
    return cell.crop((xs.min(), ys.min(), xs.max() + 1, ys.max() + 1))


def pack(pieces: dict[str, Image.Image], width: int) -> tuple[Image.Image, dict[str, tuple[int, int]]]:
    x = y = row = 1
    spots = {}
    for name, img in sorted(pieces.items(), key=lambda kv: -kv[1].height):
        if x + img.width + 1 > width:
            x, y, row = 1, y + row + 1, 0
        spots[name] = (x, y)
        x += img.width + 1
        row = max(row, img.height)
    atlas = Image.new("RGBA", (width, y + row + 1), (0, 0, 0, 0))
    for name, (px, py) in spots.items():
        atlas.paste(pieces[name], (px, py))
    return atlas, spots


def apply_portrait_repairs(atlas_name: str, pieces: dict[str, Image.Image], tags: dict[str, dict]) -> None:
    """Keep approved hand-cropped bust cells across rebuilds of the generated portrait bank."""
    source = HERE / "library" / "portraits" / "repairs" / atlas_name
    manifest = source.with_suffix(".json")
    if not manifest.is_file():
        return

    repair = json.loads(manifest.read_text(encoding="utf-8"))
    with Image.open(source.with_suffix(".png")) as original:
        sheet = original.convert("RGBA")
    width, height = repair["width"], repair["height"]
    for name, cell in repair["pieces"].items():
        if name not in pieces or tags[name] != cell["tags"]:
            raise SystemExit(f"{atlas_name}: portrait identity changed for {name}")
        x, y = cell["x"], cell["y"]
        if pieces[name].size != (width, height) or not (0 <= x <= sheet.width - width and 0 <= y <= sheet.height - height):
            raise SystemExit(f"{atlas_name}: invalid repair of portrait {name}")
        pieces[name] = sheet.crop((x, y, x + width, y + height))


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--atlas", required=True)
    parser.add_argument("--fetch", help="jobs file {jobs:[{name, job_id, url}]} to download sheets first")
    parser.add_argument("--root", default=str(HERE.parent.parent))
    args = parser.parse_args()
    root = pathlib.Path(args.root)
    sheets = json.loads((HERE / "sheets.json").read_text(encoding="utf-8"))
    if args.atlas.startswith("town_") and args.atlas not in sheets["atlases"]:
        # Every culture's town atlas shares one cell order and piece table; only the source sheet differs.
        shared = sheets["town_pieces"]
        culture = args.atlas[len("town_"):]
        spec = {"format": "town", "png": f"client/assets/town/hf/{culture}.png", "json": f"client/assets/town/hf/{culture}.json",
                "colours": 32, "width": 512, "pieces": shared["pieces"],
                "outline": True, "sheets": [{"source": args.atlas, "grid": shared["grid"],
                                             "cells": [None if i in shared["overrides"].get(args.atlas, []) else c
                                                       for i, c in enumerate(shared["cells"])]}]}
    elif args.atlas.startswith("busts_") and args.atlas not in sheets["atlases"]:
        # Painted busts: one 4x2 sheet per culture, every cell fitted into the 64x80 FaceArt bust frame.
        shared = sheets["bust_pieces"]
        spec = {"format": "busts", "png": f"client/assets/portraits/hf/{args.atlas}.png",
                "json": f"client/assets/portraits/hf/{args.atlas}.json", "colours": shared["colours"], "width": 4 * (shared["box"]["w"] + 1) + 1,
                "pieces": {c: dict(shared["box"]) for c in shared["cells"]}, "outline": False,
                "flip": shared.get("flip", False), "top": float(shared.get("top", "1")),
                "sheets": [{"source": args.atlas, "grid": shared["grid"], "cells": shared["cells"]}]}
    elif args.atlas.startswith("bank_"):
        # The portrait bank: a culture's tagged busts, cut from every sheet of the bank request that names it, into
        # one atlas whose JSON keeps each piece's tags for the client to match against a person's genes.
        culture = args.atlas[len("bank_"):]
        shared = sheets["bust_pieces"]
        items = []
        for request in sorted((HERE / "requests").glob("bank-*.json")):
            for item in json.loads(request.read_text(encoding="utf-8"))["items"]:
                kept = any((SRC / f"{item['name']}{ext}").exists() for ext in (".png", ".webp"))
                if item["name"].startswith(f"bank_{culture}_") and kept:
                    items.append(item)
        tags = {c: t for item in items for c, t in item["tags"].items()}
        cultures = {item["culture"] for item in items}
        spec = {"format": "bank", "png": f"client/assets/portraits/hf/bank_{culture}.webp",
                "json": f"client/assets/portraits/hf/bank_{culture}.json", "colours": shared["colours"],
                "width": 8 * (shared["box"]["w"] + 1) + 1, "tags": tags,
                "pieces": {c: dict(shared["box"]) for c in tags}, "outline": False,
                "flip": shared.get("flip", False), "top": float(shared.get("top", "1")),
                "sheets": [{"source": item["name"], "grid": item["grid"], "cells": item["cells"]} for item in items],
                "culture": next(iter(cultures), None), "variants": 5}
    else:
        spec = sheets["atlases"][args.atlas]
    SRC.mkdir(parents=True, exist_ok=True)
    if args.fetch:
        for job in json.loads(pathlib.Path(args.fetch).read_text(encoding="utf-8"))["jobs"]:
            with urllib.request.urlopen(job["url"], timeout=120) as response:
                (SRC / f"{job['name']}.png").write_bytes(response.read())

    pieces, meta = {}, {}
    for sheet in spec["sheets"]:
        source = SRC / f"{sheet['source']}.png"
        if not source.exists():
            source = source.with_suffix(".webp")  # newer sheets are kept as WebP (lossless alpha) to stay small
        picture = Image.open(source).convert("RGBA")
        cols, rows = sheet["grid"]
        for index, name in enumerate(sheet["cells"]):
            if name is None:
                continue
            box = dict(spec["pieces"][name])
            w = box["w"]
            piece = cut(picture, cols, rows, index, sheet.get("alpha_min", 32))
            if spec.get("top", 1) < 1:
                piece = piece.crop((0, 0, piece.width, round(piece.height * spec["top"])))
            if spec.get("flip"):
                piece = piece.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
            if "h" not in box:
                # Width-bound pieces (town structures): the footprint fixes the width, the art decides the height.
                inner = w - 2 if spec.get("outline", True) else w
                box["h"] = round(piece.height * inner / piece.width) + (1 if spec.get("outline", True) else 0)
            h = box["h"]
            inner_w, inner_h = (w - 2, h - 1) if spec.get("outline", True) else (w, h)
            sprite = quantise(shrink(piece, inner_w, inner_h, box.get("stretch", False)), spec.get("colours", 32))
            canvas = Image.new("RGBA", (w, h), (0, 0, 0, 0))
            ox = (w - sprite.width) // 2
            oy = h - sprite.height - (1 if spec.get("outline", True) else 0) if spec.get("anchor", "feet") == "feet" else (h - sprite.height) // 2
            canvas.paste(sprite, (ox, oy))
            if spec.get("outline", True):
                canvas = outline(canvas)
            pieces[name] = canvas
            meta[name] = box

    if spec["format"] == "bank" and spec.get("variants"):
        # Grow the bank by recolouring every painted bust (hair, skin, clothes); each variant carries its own tags.
        import variants  # noqa: PLC0415 (only the bank needs it)

        faces = json.loads((root / "content" / "core" / "sprites" / "faces.json").read_text(encoding="utf-8"))
        style = dict(faces["default"])
        style.update(faces["cultures"].get(spec["culture"], {}))
        hair_hex = json.loads((root / "client" / "assets" / "faces" / "faces.json").read_text(encoding="utf-8"))["colours"]["hair"]
        for name in sorted(list(pieces)):
            for vname, picture, vtags in variants.make(pieces[name], name, spec["tags"][name], style, hair_hex, spec["variants"]):
                pieces[vname] = picture
                meta[vname] = meta[name]
                spec["tags"][vname] = vtags

    if spec["format"] == "bank":
        apply_portrait_repairs(args.atlas, pieces, spec["tags"])

    atlas, spots = pack(pieces, spec.get("width", 512))
    out_png = root / spec["png"]
    out_png.parent.mkdir(parents=True, exist_ok=True)
    if out_png.suffix == ".webp":
        # the bank is large and many-coloured: lossless WebP is a third of the PNG
        atlas.save(out_png, lossless=True, quality=100, method=6)
    else:
        atlas.save(out_png, optimize=True)
    keep_import(out_png)
    fmt = spec["format"]
    entries = {}
    for name in sorted(pieces):
        x, y = spots[name]
        box = meta[name]
        entry = {"x": x, "y": y, "w": box["w"], "h": box["h"]}
        if fmt == "manor":
            entry["rise"] = box.get("rise", 0)
        elif fmt in ("sites", "town", "wilds"):
            entry["feet"] = box["h"]
            entry["door"] = box.get("door", box["w"] // 2)
            if fmt == "town":
                entry["view"] = name.split(":")[1]
        if fmt == "bank":
            entry["tags"] = spec["tags"][name]
        entries[name] = entry
    doc = {"version": 1, "source": "tools/higgsfield/sheet.py", "pieces": entries}
    if fmt == "manor":
        doc = {"tile": 16, "source": "tools/higgsfield/sheet.py", "pieces": entries}
    if fmt == "icons":
        doc["size"] = spec.get("size", 32)
    if fmt == "wilds":
        doc["facesLeft"] = bool(spec.get("facesLeft", False))
    (root / spec["json"]).write_text(json.dumps(doc, indent=1) + "\n", encoding="utf-8")
    print(f"{args.atlas}: {len(pieces)} pieces -> {spec['png']} ({atlas.width}x{atlas.height})")


if __name__ == "__main__":
    main()
