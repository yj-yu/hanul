"""Build a Tide Court quay staff and its flat projection."""

import argparse
from pathlib import Path
import struct
import sys
import zlib

import bpy


COATS = {
    "k": "29282a", "s": "435b59", "g": "64756d", "w": "4a3c35",
    "b": "694f37", "a": "ae8052", "p": "dec89a", "m": "b99561",
    "r": "a34c39", "j": "426f69",
}


def model(out):
    points, faces, paint = [], [], []

    def face(corners, dye):
        start = len(points)
        points.extend(corners)
        faces.append(tuple(range(start, len(points))))
        paint.append(dye)

    def shape(levels):
        rings = []
        for high, width, depth, dye in levels:
            w, d = width / 2, depth / 2
            cut = min(w, d) * .36
            rings.append(([(x, y, high) for x, y in
                           ((cut-w, -d), (w-cut, -d), (w, cut-d), (w, d-cut),
                            (w-cut, d), (cut-w, d), (-w, d-cut), (-w, cut-d))], dye))
        for (low, dye), (high, _) in zip(rings, rings[1:]):
            for i in range(8):
                j = (i + 1) % 8
                face((low[i], low[j], high[j], high[i]), dye)
        face(*rings[-1])

    shape(((0, 11, 9, "k"), (.7, 11.3, 9.3, "s"), (2.2, 10.7, 8.6, "g"),
           (3.5, 8.0, 6.3, "a"), (4.0, 7.0, 5.0, "w")))
    shape(((3.8, 5.9, 4.2, "b"), (6.0, 5.1, 3.5, "w"),
           (26.8, 5.1, 3.5, "a"), (27.7, 6.2, 4.9, "a")))
    shape(((27.4, 7.1, 5.5, "w"), (28.1, 7.8, 5.8, "a"),
           (29.8, 6.6, 5.1, "m"), (31.3, 2.5, 3.5, "p")))

    def plate(side, width, low, top, dye, offset=0, depth=1.80):
        y = side * depth
        vertices = ((offset-width/2, y, low), (offset+width/2, y, low),
                    (offset+width/2, y, top), (offset-width/2, y, top))
        face(vertices if side < 0 else tuple(reversed(vertices)), dye)

    for side in (-1, 1):
        plate(side, 3.6, 7.1, 25.0, "m")
        plate(side, 2.4, 7.7, 24.5, "p", depth=1.86)
        for tick in range(11):
            high = 8.2 + tick * 1.55
            dye = "j" if tick == 3 else "r" if tick == 7 else "b"
            width = 1.92 if tick in (0, 3, 7, 10) else 1.18
            plate(side, width, high, high + .23, dye, offset=(width - 1.95) / 2, depth=1.92)

    mesh = bpy.data.meshes.new("TideStaff")
    mesh.from_pydata(points, [], faces)
    mesh.update()
    obj = bpy.data.objects.new("HaeinTideStaff", mesh)
    bpy.context.scene.collection.objects.link(obj)
    coat = bpy.data.materials.new("Quay oak, stone, bone and bronze")
    coat.use_nodes = True
    nodes = coat.node_tree.nodes
    shader = next(node for node in nodes if node.type == "BSDF_PRINCIPLED")
    shader.inputs["Roughness"].default_value = .9
    tint = nodes.new("ShaderNodeVertexColor")
    tint.layer_name = "Pigment"
    coat.node_tree.links.new(tint.outputs["Color"], shader.inputs["Base Color"])
    mesh.materials.append(coat)
    colors = mesh.color_attributes.new(name="Pigment", type="FLOAT_COLOR", domain="CORNER")
    for polygon, dye in zip(mesh.polygons, paint, strict=True):
        linear = tuple(((v / 255 + .055) / 1.055) ** 2.4 if v > 10 else v / 3294.6 for v in bytes.fromhex(COATS[dye]))
        for corner in polygon.loop_indices:
            colors.data[corner].color = (*linear, 1)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.export_scene.gltf(filepath=str(out), export_format="GLB", use_selection=True,
                              export_yup=True, export_animations=False, export_materials="EXPORT")


def pixel_sprite(out):
    width, height = 14, 34
    bg = bytes(4)
    ink = {dye: bytes.fromhex(rgb + "ff") for dye, rgb in COATS.items()}
    cells = [[bg for x in range(width)] for y in range(height)]

    def paint(left, right, row, tones):
        for x in range(left, right):
            cells[row][x] = ink[tones[min(x - left, len(tones) - 1)]]

    paint(6, 8, 1, "ma")
    paint(5, 9, 2, "pmaa")
    paint(4, 10, 3, "ampakk")
    paint(3, 11, 4, "wbamabkk")
    paint(4, 10, 5, "kbbabk")
    for row in range(6, 29):
        paint(4, 10, row, "kappwk")
        if row in (24, 19, 11, 7):
            tone = "j" if row == 19 else "r" if row == 11 else "b"
            paint(5, 8, row, tone)
        elif row % 2 == 0 and row < 24:
            paint(5, 7, row, "mb")
    paint(3, 11, 28, "kwbaaaak")
    paint(2, 12, 29, "ksgggggssk")
    paint(1, 13, 30, "ksggggggsskk")
    paint(1, 13, 31, "kksssssssskk")
    paint(2, 12, 32, "k")

    def chunk(kind, body):
        return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body))

    raw = b"".join(b"\x00" + b"".join(row) for row in cells)
    header = struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)
    out.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header) + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("out", type=Path)
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    bpy.ops.wm.read_factory_settings(use_empty=True)
    model(args.out / "haein-tide-staff.glb")
    pixel_sprite(args.out / "haein-tide-staff.png")
