"""Build the original quay cargo mesh with Blender and export it as a single glTF mesh."""

import argparse
import math
from pathlib import Path
import sys

import bpy

VERTICES = []
FACES = []
COLORS = []
PALETTE = {
    "oak": "806447",
    "edge": "bc9865",
    "dark": "4a3a2b",
    "rope": "bfaf7d",
    "reed": "a4834c",
    "reed_light": "d0af72",
    "reed_dark": "73593b",
    "canvas": "738272",
}


def linear_rgba(name):
    rgb = bytes.fromhex(PALETTE[name])
    return tuple(((s / 255 + 0.055) / 1.055) ** 2.4 if s > 10 else s / 3294.6 for s in rgb) + (1,)


def face(vertices, color):
    index = len(VERTICES)
    VERTICES.extend(vertices)
    FACES.append(tuple(range(index, len(VERTICES))))
    COLORS.append(color)


def box(x, y, z, width, depth, height, color):
    hx, hy, hz = width / 2, depth / 2, height / 2
    a, b, c, d = [(x - hx, y - hy), (x + hx, y - hy), (x + hx, y + hy), (x - hx, y + hy)]
    points = [(*at, level) for level in (z - hz, z + hz) for at in (a, b, c, d)]
    for side in ((3, 2, 1, 0), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)):
        face([points[i] for i in side], color)


def ring(x, y, z, width, depth, count):
    return [(x + width * math.cos(a), y + depth * math.sin(a), z)
            for a in (index * math.tau / count for index in range(count))]


def skin(a, b, color, alternate=None):
    for i in range(len(a)):
        j = (i + 1) % len(a)
        face((a[i], a[j], b[j], b[i]), alternate if alternate and (i % 3 == 1) else color)


def crate():
    x, y = -1.33, 0.52
    box(x, y, 0.99, 2.62, 2.22, 1.96, "dark")
    for n in range(4):
        z = (n + 0.53) * 0.51
        for end in (-1, 1):
            board = "oak" if (n + end) % 3 else "edge"
            box(x, y + end * 1.127, z, 2.66, 0.11, 0.46, board)
            box(x + end * 1.322, y, z, 0.11, 2.19, 0.46, board)
    for i in range(5):
        box(x + (i - 2) * 0.51, y, 2.065, 0.49, 2.24, 0.12, "oak" if i % 3 else "edge")
    for side in (-1, 1):
        brace = x + side * 0.86
        for end in (-1, 1):
            box(brace, y + end * 1.22, 1.04, 0.24, 0.095, 2.05, "edge")
        box(brace, y, 2.18, 0.24, 2.44, 0.11, "edge")
        rope = brace - side * 0.22
        box(rope, y, 2.16, 0.088, 2.41, 0.10, "rope")
        for end in (-1, 1):
            box(rope, y + end * 1.196, 1.10, 0.096, 0.075, 2.21, "rope")


def basket():
    x, y = 1.25, 0.64
    count = 14
    for i in range(10):
        t, next_t = i / 10, (i + 1) / 10
        low = ring(x, y, 0.06 + t * 2.07, 0.78 + t * 0.37, 0.72 + t * 0.30, count)
        high = ring(x, y, 0.06 + next_t * 2.07, 0.78 + next_t * 0.37, 0.72 + next_t * 0.30, count)
        skin(low, high, "reed" if i % 2 else "reed_light", "reed_dark" if i % 2 else "reed")
    rim = ring(x, y, 2.13, 1.15, 1.02, count)
    cap = ring(x, y, 2.23, 1.19, 1.06, count)
    throat = ring(x, y, 2.25, 0.94, 0.81, count)
    inside = ring(x, y, 1.48, 0.79, 0.70, count)
    skin(rim, cap, "reed_dark", "edge")
    skin(cap, throat, "reed_light")
    skin(throat, inside, "reed_dark")
    face(inside, "dark")
    for position, color in ((-0.45, "canvas"), (0.17, "rope"), (0.64, "reed")):
        box(x + position, y, 1.96, 0.54, 0.95, 0.60, color)


def roll():
    x = 0.37
    profile = [(-1.73, 0.42), (-1.60, 0.55), (1.36, 0.55), (1.51, 0.40)]
    rings = []
    for x_offset, radius in profile:
        rings.append([(x + x_offset, -1.37 + radius * math.cos(a), 0.56 + radius * math.sin(a))
                      for a in (i * math.tau / 14 for i in range(14))])
    face(tuple(reversed(rings[0])), "reed_dark")
    for a, b in zip(rings, rings[1:]):
        skin(a, b, "canvas", "reed")
    face(rings[-1], "oak")
    for position in (-1.08, 1.0):
        low = [(x + position - 0.075, y, z) for _, y, z in rings[1]]
        high = [(x + position + 0.075, y, z) for _, y, z in rings[1]]
        skin([(a, -1.37 + (b + 1.37) * 1.07, 0.56 + (c - 0.56) * 1.07) for a, b, c in low],
             [(a, -1.37 + (b + 1.37) * 1.07, 0.56 + (c - 0.56) * 1.07) for a, b, c in high], "rope")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", type=Path, required=True)
    out = parser.parse_args(sys.argv[sys.argv.index("--") + 1:]).out
    out.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    crate()
    basket()
    roll()
    mesh = bpy.data.meshes.new("Quay Cargo")
    mesh.from_pydata(VERTICES, [], FACES)
    mesh.update()
    obj = bpy.data.objects.new("QuayCargo", mesh)
    bpy.context.scene.collection.objects.link(obj)
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj

    coat = bpy.data.materials.new("Hand-painted timber and wicker")
    coat.use_nodes = True
    shader = next(node for node in coat.node_tree.nodes if node.type == "BSDF_PRINCIPLED")
    shader.inputs["Roughness"].default_value = 0.92
    color_node = coat.node_tree.nodes.new("ShaderNodeVertexColor")
    color_node.layer_name = "Color"
    coat.node_tree.links.new(color_node.outputs["Color"], shader.inputs["Base Color"])
    obj.data.materials.append(coat)
    layer = mesh.color_attributes.new(name="Color", type="FLOAT_COLOR", domain="CORNER")
    for polygon, color_name in zip(mesh.polygons, COLORS):
        rgba = linear_rgba(color_name)
        for i in polygon.loop_indices:
            layer.data[i].color = rgba

    bpy.ops.export_scene.gltf(filepath=str(out), export_format="GLB", use_selection=True,
                              export_cameras=False, export_lights=False, export_yup=True)
    print("QUAY_CARGO", len(mesh.vertices), len(mesh.polygons), obj.dimensions[:])


if __name__ == "__main__":
    main()
