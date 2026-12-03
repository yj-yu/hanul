"""Create the original hand-laid stone well used in battle hamlets."""

import argparse
from math import cos, pi, sin
from pathlib import Path
from random import Random
import sys

import bpy


STONE = (
    ("53564e", "7e8173", "a5a18b"),
    ("5a564b", "827763", "b0a084"),
    ("4b5b54", "74847b", "a2a999"),
    ("5d6156", "858477", "aaa793"),
)
MORTAR = ("484e45", "505749", "626654")
LICHEN = "7a855e"


def build_well(path):
    rng = Random(1171)
    vertices, faces, colors = [], [], []

    def face(indices, pigment):
        faces.append(tuple(indices))
        colors.append(pigment)

    def stone(start, end, outer, inner, low, high, pigments, lichen):
        rings = []
        mid = (start + end) * 0.5
        for altitude, bevel in ((low, 0.016), (low + (high - low) * 0.22, 0.0),
                                (high - (high - low) * 0.17, 0.0), (high, 0.027)):
            ring = []
            for u, edge in ((0.0, 0.73), (0.15, 1.0), (0.51, 1.0), (0.86, 1.0), (1.0, 0.72),
                            (1.0, 0.32), (0.79, 0.0), (0.45, 0.0), (0.15, 0.0), (0.0, 0.32)):
                angle = start + (end - start) * u
                angle += (mid - angle) * bevel * 4
                radius = inner + (outer - inner) * edge + (1 - edge * 2) * bevel
                ring.append(len(vertices))
                vertices.append((cos(angle) * radius, sin(angle) * radius,
                                 altitude + rng.uniform(-0.011, 0.011)))
            rings.append(ring)
        face(reversed(rings[0]), pigments[0])
        for level, (lower, upper) in enumerate(zip(rings, rings[1:])):
            for i in range(len(lower)):
                j = (i + 1) % len(lower)
                pigment = pigments[1] if i < 5 else pigments[0]
                if level == 2:
                    pigment = LICHEN if lichen and i in (0, 1, 2, 3) else pigments[2]
                face((lower[i], lower[j], upper[j], upper[i]), pigment)
        face(rings[-1], LICHEN if lichen else pigments[2])

    def backing_band(segments):
        rings = []
        for z, radius in ((0.024, 0.466), (0.865, 0.466), (0.865, 0.351), (0.024, 0.351)):
            ring = []
            for i in range(segments):
                angle = 2 * pi * i / segments
                ring.append(len(vertices))
                vertices.append((cos(angle) * radius, sin(angle) * radius, z))
            rings.append(ring)
        for layer in range(len(rings)):
            lower, upper = rings[layer], rings[(layer + 1) % len(rings)]
            for i in range(segments):
                j = (i + 1) % segments
                face((lower[i], lower[j], upper[j], upper[i]), MORTAR[min(layer, 2)])

    backing_band(18)
    for row, (count, low, high, radius, throat) in enumerate((
        (11, 0.02, 0.30, 0.490, 0.327),
        (10, 0.29, 0.61, 0.482, 0.332),
        (10, 0.60, 0.89, 0.487, 0.333),
        (9, 0.84, 1.03, 0.525, 0.324),
    )):
        step = 2 * pi / count
        joints = [(i + row * 0.43) * step + rng.uniform(-0.16, 0.16) * step for i in range(count)]
        joints.append(joints[0] + 2 * pi)
        for i in range(count):
            stone(joints[i] + 0.013, joints[i + 1] - 0.013,
                  radius + rng.uniform(-0.013, 0.012), throat + rng.uniform(-0.009, 0.009),
                  low + rng.uniform(-0.025, 0.012), high + rng.uniform(-0.015, 0.017),
                  STONE[(row + i * 3) % len(STONE)], lichen=(row * 3 + i * 7) % 13 < 3)

    mesh = bpy.data.meshes.new("CourtyardStoneWell")
    mesh.from_pydata(vertices, [], faces)
    mesh.update()
    obj = bpy.data.objects.new("CourtyardStoneWell", mesh)
    bpy.context.collection.objects.link(obj)

    material = bpy.data.materials.new("Worn limestone and lichen")
    material.use_nodes = True
    shader = next(node for node in material.node_tree.nodes if node.type == "BSDF_PRINCIPLED")
    material.node_tree.links.new(material.node_tree.nodes.new("ShaderNodeVertexColor").outputs["Color"],
                                 shader.inputs["Base Color"])
    shader.inputs["Roughness"].default_value = 0.98
    obj.data.materials.append(material)
    paint = mesh.color_attributes.new(name="Color", type="FLOAT_COLOR", domain="CORNER")
    for polygon, pigment in zip(mesh.polygons, colors, strict=True):
        rgb = bytes.fromhex(pigment)
        linear = tuple(((value / 255 + 0.055) / 1.055) ** 2.4 if value > 10 else value / 3294.6 for value in rgb)
        for corner in polygon.loop_indices:
            paint.data[corner].color = (*linear, 1.0)

    for selected in bpy.context.selected_objects:
        selected.select_set(False)
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.gltf(filepath=str(path), export_format="GLB", use_selection=True,
                              export_yup=True, export_animations=False, export_materials="EXPORT")
    return obj


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    bpy.ops.wm.read_factory_settings(use_empty=True)
    build_well(args.output)


if __name__ == "__main__":
    main()
