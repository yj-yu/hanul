"""Fit KayKit meshes to Hanul's ground-anchored HD-2D props."""

import argparse
from pathlib import Path


def convert(source: Path, target: Path) -> None:
    vertices = []
    faces = []
    for line in source.read_text(encoding="utf-8").splitlines():
        kind, *values = line.split() or ("",)
        if kind == "v":
            vertices.append(tuple(map(float, values)))
        elif kind == "f":
            faces.append([int(value.split("/")[0]) for value in values])

    low = [min(axis) for axis in zip(*vertices)]
    high = [max(axis) for axis in zip(*vertices)]
    center = [(low[0] + high[0]) / 2, low[1], (low[2] + high[2]) / 2]
    extent = [end - start for start, end in zip(low, high)]
    rows = ["# KayKit Medieval Hexagon Pack, CC0 1.0", f"o {target.stem}", "s off"]
    for vertex in vertices:
        values = [(value - origin) / scale for value, origin, scale in zip(vertex, center, extent)]
        rows.append("v " + " ".join(f"{value:.6f}" for value in values))
    for face in faces:
        for i in range(1, len(face) - 1):
            rows.append(f"f {face[0]} {face[i]} {face[i + 1]}")
    target.write_text("\n".join(rows) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path, help="KayKit's Assets/obj/decoration/nature directory")
    parser.add_argument("output", type=Path)
    parser.add_argument("--market-source", type=Path, help="KayKit's Assets/obj/decoration/props directory")
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    convert(args.source / "rock_single_B.obj", args.output / "battlefield-slate.obj")
    convert(args.source / "rock_single_E.obj", args.output / "battlefield-boulder.obj")
    convert(args.source / "tree_single_A_cut.obj", args.output / "kaykit-stump.obj")
    convert(args.source / "waterplant_A.obj", args.output / "kaykit-shore-leaves.obj")
    convert(args.source / "waterplant_B.obj", args.output / "kaykit-shore-fan.obj")
    convert(args.source / "waterlily_A.obj", args.output / "kaykit-lily-pad.obj")
    convert(args.source / "waterlily_B.obj", args.output / "kaykit-lily-cluster.obj")
    convert(args.source / "hill_single_B.obj", args.output / "kaykit-round-ridge.obj")
    convert(args.source / "hill_single_C.obj", args.output / "kaykit-split-ridge.obj")
    if args.market_source:
        convert(args.market_source / "crate_A_big.obj", args.output / "kaykit-market-crate.obj")
        convert(args.market_source / "crate_open.obj", args.output / "kaykit-market-basket.obj")
        convert(args.market_source / "barrel.obj", args.output / "kaykit-market-barrel.obj")
