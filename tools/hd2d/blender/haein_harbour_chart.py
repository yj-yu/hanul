"""Build the Tide Court's working chart table and its flat 42x22 pixel sprite."""

import argparse
import json
from math import atan2, hypot
from pathlib import Path
import struct
import sys
import zlib

import bpy

sys.path.insert(0, str(Path(__file__).resolve().parent))
from old_tower_ledge import Masonry, stone


PALETTE = {
    "ink": "30292b", "wood": "654a36", "edge": "996d47", "shale": "4f6662",
    "jade": "658778", "sheet": "ccb583", "paper": "e2ce9b", "ocean": "537e83",
    "deep": "3a5768", "shore": "8d9369", "route": "a04e40", "brass": "dbad63",
}


def sculpt(path):
    table = Masonry()
    names = tuple(PALETTE)

    def box(x, y, low, high, width, depth, dye, angle=0):
        table.block(x, y, low, high, width, depth, names.index(dye), angle)

    for x in (-15.5, 15.5):
        for y in (-5.5, 5.5):
            box(x, y, 0, 8.6, 2.0, 2.0, "wood")
        box(x, 0, 3.0, 4.1, 1.25, 10.2, "shale")
    box(0, -5.6, 6.2, 8.5, 34.1, 1.25, "wood")
    box(0, 5.6, 6.2, 8.5, 34.1, 1.25, "wood")
    box(0, -6.3, 6.7, 7.9, 15.9, .35, "jade")
    box(0, -6.53, 6.95, 7.67, 1.0, .3, "brass")
    box(0, 0, 8.35, 9.08, 37.6, 14.5, "edge")
    box(0, 0, 9.06, 9.4, 36.9, 13.6, "wood")
    box(-3.0, 0, 9.42, 9.54, 22.96, 10.0, "sheet", -.045)
    box(-3.1, 0, 9.53, 9.57, 21.56, 9.1, "ocean", -.045)
    peninsula = [(-13.5, -3.5), (-11.1, -3.55), (-10.1, -2.55), (-8.3, -2.3),
                 (-8.4, -0.9), (-6.4, .5), (-7.7, 1.8), (-10.7, 2.0), (-13.5, 3.25)]
    table.lift(peninsula, 9.56, 9.60, names.index("shore"))
    island = [(2.8, 2.5), (4.25, .74), (6.15, 1.25), (7.05, 2.65), (5.55, 3.65), (3.6, 3.43)]
    table.lift(island, 9.56, 9.61, names.index("paper"))
    box(.35, -2.9, 9.58, 9.63, 2.0, .65, "deep", -.2)
    route = [(-7.6, .27), (-4.8, .01), (-2.3, -.6), (.35, -.2), (2.85, .9), (4.55, 2.4)]
    for (x, y), (xx, yy) in zip(route, route[1:]):
        box((x + xx) / 2, (y + yy) / 2, 9.61, 9.68,
            hypot(xx - x, yy - y) * .70, .41, "route", atan2(yy - y, xx - x))
    for x, y in (route[0], route[-1]):
        box(x, y, 9.64, 10.16, .99, .87, "brass")
    box(12.45, 1.2, 9.42, 10.84, 2.65, 6.25, "paper", .19)
    box(12.4, 1.15, 10.65, 11, 2.34, .77, "route", .19)
    box(14.1, -4.35, 9.45, 10.09, 2.7, 1.35, "brass", .12)

    mesh = bpy.data.meshes.new("HarbourChart")
    mesh.from_pydata(table.vertices, [], table.faces)
    mesh.update()
    pigment = mesh.color_attributes.new(name="Pigment", type="FLOAT_COLOR", domain="CORNER")
    colors = [tuple(((v / 255 + .055) / 1.055) ** 2.4 if v > 10 else v / 3294.6 for v in bytes.fromhex(rgb))
              for rgb in PALETTE.values()]
    for polygon, material in zip(mesh.polygons, table.materials, strict=True):
        for index in polygon.loop_indices:
            pigment.data[index].color = (*colors[material], 1)
    base = stone("Chart pigments", (1., 1., 1.), .87)
    nodes = base.node_tree.nodes
    color = nodes.new("ShaderNodeVertexColor")
    color.layer_name = pigment.name
    shader = next(node for node in nodes if node.type == "BSDF_PRINCIPLED")
    base.node_tree.links.new(color.outputs["Color"], shader.inputs["Base Color"])
    mesh.materials.append(base)
    obj = bpy.data.objects.new("Tide Court harbour chart", mesh)
    bpy.context.scene.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    mesh.calc_loop_triangles()
    assert len(mesh.loop_triangles) <= 400
    bpy.ops.export_scene.gltf(filepath=str(path), export_format="GLB", use_selection=True, export_animations=False)
    print(f"{path.name}: {len(mesh.loop_triangles)} triangles, {len(mesh.materials)} surface")


def paint(path):
    width, height = 42, 22
    cells = [[bytes(4)] * width for _ in range(height)]
    pixels = {key: bytes.fromhex(value + "ff") for key, value in PALETTE.items()}

    def band(x, y, end, dye):
        cells[y][x:end] = [pixels[dye]] * (end - x)

    for y in range(13, 22):
        band(5, y, 9, "wood" if y < 21 else "ink")
        band(33, y, 37, "wood" if y < 21 else "ink")
        if 14 < y < 21:
            band(5, y, 6, "edge")
            band(33, y, 34, "edge")
    band(7, 17, 35, "shale")
    band(8, 18, 34, "ink")
    for y in range(5, 13):
        taper = (12 - y) // 3
        band(2 + taper, y, 40 - taper, "edge" if y == 12 else "wood")
    band(5, 4, 38, "ink")
    band(2, 13, 40, "shale")
    band(3, 14, 39, "jade")
    band(3, 15, 39, "ink")
    band(4, 16, 38, "wood")
    band(17, 14, 24, "edge")
    band(20, 14, 22, "brass")

    band(7, 5, 31, "paper")
    for y, coast in enumerate((13, 15, 13, 11, 12), start=6):
        band(7, y, 31, "sheet")
        band(8, y, 30, "ocean")
        band(8, y, coast, "shore")
        band(coast, y, coast + 1, "paper")
    band(7, 11, 31, "sheet")
    band(23, 7, 26, "shore")
    band(22, 8, 27, "paper")
    band(23, 9, 26, "shore")
    band(13, 9, 15, "brass")
    band(15, 9, 17, "route")
    band(18, 8, 20, "route")
    band(21, 8, 23, "route")
    band(23, 8, 25, "brass")
    # A small compass rose occupies the open water above the island.
    band(27, 6, 28, "paper")
    band(26, 7, 29, "deep")
    band(27, 7, 28, "brass")
    band(27, 8, 28, "paper")
    for y in range(4, 10):
        band(33, y, 37, "paper" if y % 4 else "sheet")
    band(34, 7, 36, "route")
    band(33, 10, 37, "shale")
    band(34, 11, 37, "brass")

    def chunk(kind, content):
        return struct.pack(">I", len(content)) + kind + content + struct.pack(">I", zlib.crc32(kind + content))

    source = b"".join(b"\x00" + b"".join(row) for row in cells)
    header = struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)
    path.write_bytes(b"\x89PNG\r\n\x1A\n" + chunk(b"IHDR", header)
                     + chunk(b"IDAT", zlib.compress(source, 9)) + chunk(b"IEND", b""))
    manifest = {"version": 2, "pieces": {"f_haein_chart": {"x": 0, "y": 0, "w": width, "h": height, "feet": height}}}
    path.with_suffix(".json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("out", type=Path)
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    args.out.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sculpt(args.out / "haein-harbour-chart.glb")
    paint(args.out / "haein-harbour-chart.png")
