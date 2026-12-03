"""Build the original dry-stone bank segment used by regional battlefields."""

import argparse
from pathlib import Path
from random import Random
import sys

import bpy


PALETTES = (
    ("67695a", "858776", "aeaa92"),
    ("535950", "767d70", "a8aa96"),
    ("6e6759", "8d8170", "b1a28c"),
    ("62675c", "818678", "adac98"),
)
MOSS = "778359"
CORNERS = (
    (-0.5, -0.28), (-0.34, -0.5), (0.30, -0.5), (0.5, -0.29),
    (0.5, 0.27), (0.33, 0.5), (-0.29, 0.5), (-0.5, 0.32),
)


def build_bank(path):
    rng = Random(817)
    vertices, faces, colors = [], [], []

    def face(indices, color):
        faces.append(tuple(indices))
        colors.append(color)

    def stone(left, right, centre, width, base, height, palette, moss=False):
        rings = []
        middle = (left + right) * 0.5
        for level, taper in ((0.0, 0.94), (0.68, 1.0), (1.0, 0.80)):
            ring = []
            for x, y in CORNERS:
                ring.append(len(vertices))
                vertices.append((
                    middle + (right - left) * x * taper + rng.uniform(-0.007, 0.007),
                    centre + width * y * taper + rng.uniform(-0.012, 0.012),
                    base + height * level + rng.uniform(-0.018, 0.018),
                ))
            rings.append(ring)
        face(reversed(rings[0]), palette[0])
        for layer, (lower, upper) in enumerate(zip(rings, rings[1:])):
            for i in range(len(lower)):
                j = (i + 1) % len(lower)
                pigment = palette[1] if layer or i in (1, 2, 3) else palette[0]
                if moss and layer == 1 and i in (2, 3, 4):
                    pigment = MOSS
                face((lower[i], lower[j], upper[j], upper[i]), pigment)
        face(rings[-1], MOSS if moss else palette[2])

    courses = (
        ((-0.49, -0.29, -0.07, 0.15, 0.32, 0.49), -0.04, 0.39, 0.94),
        ((-0.48, -0.32, -0.17, 0.08, 0.27, 0.47), 0.29, 0.38, 0.82),
        ((-0.48, -0.23, 0.04, 0.32, 0.48), 0.61, 0.31, 0.93),
    )
    for layer, (joints, base, rise, depth) in enumerate(courses):
        for index, (left, right) in enumerate(zip(joints, joints[1:])):
            stone(left + 0.004, right - 0.004, rng.uniform(-0.035, 0.035),
                  depth * rng.uniform(0.87, 1.0), base + rng.uniform(-0.035, 0.035),
                  rise * rng.uniform(0.88, 1.17), PALETTES[(index + 3 * layer) % len(PALETTES)],
                  moss=(layer, index) in ((1, 4), (2, 1)))

    mesh = bpy.data.meshes.new("DryStoneBank")
    mesh.from_pydata(vertices, [], faces)
    mesh.update()
    obj = bpy.data.objects.new("DryStoneBank", mesh)
    bpy.context.collection.objects.link(obj)

    material = bpy.data.materials.new("Weathered stones and lichen")
    material.use_nodes = True
    shader = next(node for node in material.node_tree.nodes if node.type == "BSDF_PRINCIPLED")
    material.node_tree.links.new(material.node_tree.nodes.new("ShaderNodeVertexColor").outputs["Color"],
                                 shader.inputs["Base Color"])
    shader.inputs["Roughness"].default_value = 0.97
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


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    bpy.ops.wm.read_factory_settings(use_empty=True)
    build_bank(args.output)


if __name__ == "__main__":
    main()
