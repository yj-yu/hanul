"""Build the original bound grain sack used on relief carts."""

import argparse
import math
from pathlib import Path
import sys

import bpy


def build_sack(path):
    sides = 10
    vertices, faces, pigments = [], [], []

    def ring(z, spread, phase=0.0, x=0.0):
        start = len(vertices)
        for index in range(sides):
            turn = index * math.tau / sides + phase
            bulge = 1.0 + 0.063 * math.sin(turn * 3) + 0.039 * math.cos(turn * 5)
            vertices.append((x + math.cos(turn) * 0.48 * spread * bulge,
                             math.sin(turn) * 0.38 * spread * bulge, z))
        return start

    def face(indices, pigment):
        faces.append(tuple(indices))
        pigments.append(pigment)

    def join(lower, upper, palette):
        for index in range(sides):
            next_index = (index + 1) % sides
            face((lower + index, lower + next_index, upper + next_index, upper + index),
                 palette[index % len(palette)])

    body = [
        ring(0.0, 0.68),
        ring(0.12, 0.92),
        ring(0.37, 1.0, x=-0.027),
        ring(0.60, 0.93, x=-0.03),
        ring(0.80, 0.67, x=-0.025),
        ring(0.94, 0.235, x=-0.04),
        ring(1.00, 0.22, x=-0.04),
        ring(1.11, 0.33, phase=0.045, x=-0.05),
    ]
    strata = [
        ("9b7549", "a48152", "a78150"),
        ("b28d58", "b89762", "ad8553", "c4a16b"),
        ("b48d59", "c8a56e", "ba965e", "bb9863"),
        ("c6a36e", "b89559", "c4a16b"),
        ("bc995f", "ccad76", "ad8555"),
        ("765331", "89643b", "866039"),
        ("c4a06a", "baa06a", "b38e59"),
    ]
    face(reversed(range(sides)), "866341")
    for index, colors in enumerate(strata):
        join(body[index], body[index + 1], colors)
    face(range(body[-1], body[-1] + sides), "ae8b55")

    # Folded panels on the neck and two short cord ends sit proud of the cloth.
    for side in (-1, 1):
        first = len(vertices)
        vertices.extend([(-0.01, side * 0.078, 0.975), (0.045, side * 0.09, 0.975),
                         (0.17, side * 0.145, 0.84), (0.132, side * 0.172, 0.84),
                         (0.145, side * 0.147, 0.81), (0.11, side * 0.171, 0.81)])
        face((first, first + 1, first + 2, first + 3), "8a6139")
        face((first + 3, first + 2, first + 4, first + 5), "6d4d33")

    mesh = bpy.data.meshes.new("BoundGrainSackMesh")
    mesh.from_pydata(vertices, [], faces)
    mesh.update()
    colors = mesh.color_attributes.new(name="SackPigment", type="BYTE_COLOR", domain="CORNER")
    for polygon, pigment in zip(mesh.polygons, pigments):
        rgb = tuple(int(pigment[index:index + 2], 16) / 255 for index in (0, 2, 4))
        for loop in polygon.loop_indices:
            colors.data[loop].color_srgb = (*rgb, 1.0)

    material = bpy.data.materials.new("Woven sack")
    material.use_nodes = True
    shader = next(node for node in material.node_tree.nodes if node.type == "BSDF_PRINCIPLED")
    shader.inputs["Roughness"].default_value = 0.94
    color_node = material.node_tree.nodes.new("ShaderNodeVertexColor")
    color_node.layer_name = colors.name
    material.node_tree.links.new(color_node.outputs["Color"], shader.inputs["Base Color"])
    mesh.materials.append(material)
    model = bpy.data.objects.new("BoundGrainSack", mesh)
    bpy.context.collection.objects.link(model)
    for selected in bpy.context.selected_objects:
        selected.select_set(False)
    model.select_set(True)
    bpy.context.view_layer.objects.active = model
    bpy.ops.export_scene.gltf(filepath=str(path), export_format="GLB", use_selection=True)
    mesh.calc_loop_triangles()
    print(f"BoundGrainSack: {len(mesh.loop_triangles)} tris, {path.stat().st_size} bytes")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("output", type=Path)
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    build_sack(args.output)

