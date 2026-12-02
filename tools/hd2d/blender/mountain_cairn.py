"""Build the mountain pass cairn and matching pixel sprite from the original local source."""

import argparse
import binascii
from math import cos, sin, tau
from pathlib import Path
import struct
import sys
import zlib

import bpy


PALETTE = {
    "0": "282a2c", "1": "46504d", "2": "666e64", "3": "8b9081",
    "4": "999389", "5": "b4ad96", "m": "747d56",
    "r": "683833", "s": "b76652", "t": "df9e69",
}

PIXELS = (
    "........................",
    "............333.........",
    "...........45532........",
    "..........4554432.......",
    "..........3443320.......",
    "...........222210.......",
    "..........454432t.......",
    ".........445543st.......",
    "........3444332ss.......",
    "........322222rsst......",
    ".......14444423rrs......",
    "......4455543m32rs......",
    "......4544333332rr......",
    ".....233333222210sr.....",
    "......1112221210.rs.....",
    ".....34444323210..r.....",
    "....445554433210........",
    "....444333333221........",
    "...34433322222110.......",
    "...32222222111110.......",
    "....111111100000........",
    ".......000000...........",
)


def build_mesh(path):
    vertices, faces, tones = [], [], []

    def face(points, tone):
        first = len(vertices)
        vertices.extend(points)
        faces.append(tuple(range(first, len(vertices))))
        tones.append(tone)

    def stone(x, y, base, width, depth, height, turn, ridge):
        """Three varied octagonal rings shape a worn, flattened piece of slate."""
        rings = []
        wobble = (1.00, 0.86, 1.08, 0.95, 1.01, 0.79, 1.03, 0.89)
        for level, scale in ((0.0, .68), (.37, 1.0), (1.0, .65)):
            ring = []
            for corner, notch in enumerate(wobble):
                angle = corner * tau / 8 + turn
                ring.append((x + cos(angle) * width * scale * notch,
                             y + sin(angle) * depth * scale * notch,
                             base + height * level + sin(angle + turn) * .38 * level))
            rings.append(ring)
        for layer, (lower, upper) in enumerate(zip(rings, rings[1:])):
            for i, current in enumerate(lower):
                j = (i + 1) % 8
                tone = "m" if layer == 1 and i == ridge else ("2" if layer == 0 else "3")
                if i in (1, 2, 3):
                    tone = "1" if layer == 0 else "2"
                face((current, lower[j], upper[j], upper[i]), tone)
        face(rings[-1], "4")

    stone(-.8, 0, .04, 9.1, 6.3, 3.1, .09, 6)
    stone(.7, -.65, 2.65, 6.4, 4.8, 3.5, .38, 5)
    stone(-.2, -.9, 5.7, 6.7, 4.1, 2.55, .14, 6)
    stone(1.3, -.45, 7.89, 4.1, 3.3, 3.05, .47, 7)
    stone(.7, -.53, 10.53, 3.25, 2.5, 2.65, .22, 5)
    stone(1.0, -.15, 12.77, 2.3, 1.85, 2.55, .64, 5)

    # Four folded strips tuck behind a ledge. Duplicate winding keeps both sides visible.
    cloth = (((2.25, -2.45, 11.53), (4.62, -2.4, 11.38), (5.05, -3.69, 8.84), (2.59, -3.74, 8.74)),
             ((2.59, -3.74, 8.74), (5.05, -3.69, 8.84), (5.98, -4.57, 6.56), (3.9, -4.59, 6.21)),
             ((3.9, -4.59, 6.21), (5.98, -4.57, 6.56), (5.82, -4.62, 3.79), (4.63, -4.78, 4.36)),
             ((5.0, -4.64, 4.17), (5.77, -4.69, 3.95), (6.25, -5.28, 2.87), (5.55, -5.35, 3.34)))
    for points, tone in zip(cloth, ("t", "s", "r", "s"), strict=True):
        face(points, tone)
        face(tuple(reversed(points)), tone if tone != "r" else "s")

    mesh = bpy.data.meshes.new("Cairn")
    mesh.from_pydata(vertices, [], faces)
    mesh.update()
    obj = bpy.data.objects.new("MountainCairn", mesh)
    bpy.context.scene.collection.objects.link(obj)
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj

    coat = bpy.data.materials.new("Slate, lichen and faded red cloth")
    coat.use_nodes = True
    nodes = coat.node_tree.nodes
    shader = next(node for node in nodes if node.type == "BSDF_PRINCIPLED")
    shader.inputs["Roughness"].default_value = .94
    pigment = nodes.new("ShaderNodeVertexColor")
    pigment.layer_name = "Color"
    coat.node_tree.links.new(pigment.outputs["Color"], shader.inputs["Base Color"])
    mesh.materials.append(coat)
    colors = mesh.color_attributes.new(name="Color", type="FLOAT_COLOR", domain="CORNER")
    for polygon, tone in zip(mesh.polygons, tones, strict=True):
        rgb = bytes.fromhex(PALETTE[tone])
        linear = tuple(((value / 255 + .055) / 1.055) ** 2.4 if value > 10 else value / 3294.6 for value in rgb)
        for corner in polygon.loop_indices:
            colors.data[corner].color = (*linear, 1)
    bpy.ops.export_scene.gltf(filepath=str(path), export_format="GLB", use_selection=True,
                              export_yup=True, export_animations=False, export_materials="EXPORT")


def build_sprite(path):
    width, height = len(PIXELS[0]), len(PIXELS)
    assert all(len(row) == width for row in PIXELS)
    rgba = {tone: bytes.fromhex(rgb + "ff") for tone, rgb in PALETTE.items()}
    rgba["."] = bytes(4)

    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", binascii.crc32(kind + data))

    pixels = b"".join(b"\x00" + b"".join(rgba[tone] for tone in row) for row in PIXELS)
    header = struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)
    path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header)
                     + chunk(b"IDAT", zlib.compress(pixels, 9)) + chunk(b"IEND", b""))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("out", type=Path)
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    args.out.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    build_mesh(args.out / "mountain-cairn.glb")
    build_sprite(args.out / "mountain-cairn.png")


if __name__ == "__main__":
    main()
