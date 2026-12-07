#!/usr/bin/env python3
"""Require native 40px direction sheets for the shipped core campaign and battle roster."""
from __future__ import annotations

import argparse
import json
from pathlib import Path
import struct


CELL = 40
POSE_COLUMNS = 20
TRAVEL_COLUMNS = 9
TINT_ROWS = 4
HEADINGS = ("front", "rear")
PNG_HEADER = b"\x89PNG\r\n\x1a\n\x00\x00\x00\x0dIHDR"


def read_json(path: Path) -> dict:
    return json.loads(path.read_text(encoding="utf-8"))


def core_ids(folder: Path) -> list[str]:
    return [read_json(path)["id"] for path in sorted(folder.glob("*.json"))]


def verify(root: Path) -> tuple[int, list[str]]:
    sprites = root / "client" / "assets" / "sprites"
    directional = sprites / "directional40"
    core = root / "content" / "core"
    atlas = read_json(sprites / "atlas.json")
    errors: list[str] = []
    required: dict[str, tuple[int, tuple[int, ...]]] = {}
    if atlas["frameSize"] != CELL:
        errors.append(f"sprite atlas frameSize is {atlas['frameSize']}, expected {CELL}")
    sheets = atlas["sheets"]

    def require_rank(content_key: str) -> None:
        original = sheets.get(content_key)
        if not original:
            errors.append(f"legacy atlas key missing for {content_key}; the runtime uses it to find native art")
            return
        stem = Path(original).stem
        for heading in HEADINGS:
            required[f"{stem}_{heading}.png"] = (POSE_COLUMNS, (TINT_ROWS,))

    for unit in core_ids(core / "units"):
        require_rank(unit)

    for culture in core_ids(core / "cultures"):
        name = culture.split("/")[-1]
        require_rank(f"{culture}#general")
        for heading in HEADINGS:
            for body, gender in (("f", "female"), ("m", "male")):
                required[f"general_{name}_{body}_{heading}.png"] = (POSE_COLUMNS, (TINT_ROWS,))
                required[f"folk_{name}_commoner_{gender}_{heading}.png"] = (POSE_COLUMNS, (TINT_ROWS,))
                required[f"story_{name}_{body}_{heading}.png"] = (TRAVEL_COLUMNS, (1, TINT_ROWS))

    travel_heights: dict[str, int] = {}
    for filename, (columns, rows) in sorted(required.items()):
        path = directional / filename
        if not path.is_file():
            errors.append(f"{filename}: missing native PNG")
            continue
        with path.open("rb") as image:
            header = image.read(24)
        if len(header) != 24 or not header.startswith(PNG_HEADER):
            errors.append(f"{filename}: not a PNG with an IHDR header")
            continue
        width, height = struct.unpack(">II", header[16:])
        if width != columns * CELL or height not in {n * CELL for n in rows}:
            sizes = " or ".join(f"{columns * CELL}x{n * CELL}" for n in rows)
            errors.append(f"{filename}: {width}x{height}, expected {sizes} for {CELL}px cells")
        elif columns == TRAVEL_COLUMNS:
            travel_heights[filename] = height
        sidecar = path.with_suffix(".png.import")
        if not sidecar.is_file() or 'importer="keep"' not in sidecar.read_text(encoding="utf-8"):
            errors.append(f"{filename}: missing keep importer; this PNG would fall back in an export")

    # The client rejects peaceful art when the two headings have different palette rows.
    for front, height in sorted(travel_heights.items()):
        if not front.endswith("_front.png"):
            continue
        rear = front.removesuffix("_front.png") + "_rear.png"
        if rear in travel_heights and travel_heights[rear] != height:
            errors.append(f"{front} / {rear}: matching palette rows required "
                          f"({height // CELL} vs {travel_heights[rear] // CELL}); "
                          "otherwise peaceful travel falls back to battle art")

    return len(required), errors


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=Path(__file__).resolve().parents[2])
    args = parser.parse_args()
    count, errors = verify(args.root)
    for error in errors:
        print(error)
    print(f"Native HD-2D files checked: {count}; errors: {len(errors)}")
    return bool(errors)


if __name__ == "__main__":
    raise SystemExit(main())
