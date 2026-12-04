"""Build HEAVENSPIRE's timber waiting shelter for the ferry road."""

import argparse
from pathlib import Path
from random import Random
import sys

import bpy
from mathutils import Vector


def build_shelter(path):
    rng = Random(80119)
    points, faces, pigments = [], [], []
    timber = ("5d4330", "75553a", "866246")
    thatch = ("785535", "977343", "a88348", "b39254", "80603a", "a37d48")
    block_faces = ((0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7))

    def solid(corners, color):
        origin = len(points)
        points.extend(corners)
        for i, face in enumerate(block_faces):
            faces.append(tuple(origin + vertex for vertex in face))
            pigments.append(color if isinstance(color, str) else color[i % len(color)])

    def beam(start, end, width, depth, color):
        origin, tip = Vector(start), Vector(end)
        along = (tip - origin).normalized()
        across = along.cross(Vector((0, 0, 1)))
        if across.length_squared < 0.001:
            across = Vector((1, 0, 0))
        across = across.normalized() * (width / 2)
        up = along.cross(across).normalized() * (depth / 2)
        offsets = (-across - up, across - up, across + up, -across + up)
        solid([end + delta for end in (origin, tip) for delta in offsets], color)

    def roof_y(amount):
        return 0.1 + 4.8 * amount

    def roof_z(amount):
        return 11.3 - 1.95 * amount - 1.54 * amount * amount

    for x in (-5.1, 5.1):
        for y in (-2.85, 2.85):
            beam((x, y, -1.15), (x, y, 0.84), 1.40, 1.30, ("646457", "8c8974", "73715f"))
            beam((x, y, 0.18), (x, y, 8.2), 0.70, 0.65, timber)
            beam((x, y, 5.7), (x * 0.72, y, 7.68), 0.40, 0.37, timber)
            beam((x, y, 5.9), (x, y * 0.57, 7.68), 0.36, 0.40, timber)
            for z in (0.87, 1.07, 7.44, 7.62):
                beam((x, y, z), (x, y, z + 0.12), 0.78, 0.74, "b8a07d")

    for y in (-2.85, 2.85):
        beam((-6.25, y, 7.90), (6.25, y, 7.90), 0.66, 0.62, timber)
    for x in (-5.5, -2.7, 0.0, 2.7, 5.5):
        beam((x, -3.20, 7.88), (x, 3.20, 7.88), 0.38, 0.32, "71533d")
        for side in (-1, 1):
            beam((x, side * 3.85, 7.90), (x, 0.05, 10.90), 0.34, 0.36, timber)
    beam((-6.5, 0.04, 10.82), (6.5, 0.04, 10.82), 0.62, 0.58, timber)

    for x in (-3.9, 3.9):
        beam((x, -2.0, 0.20), (x, -2.0, 1.95), 0.46, 0.52, "73553c")
    beam((-4.50, -2.0, 1.91), (4.50, -2.0, 1.91), 1.33, 0.39, ("6a4f36", "a07a4c", "845e41"))
    for x in range(-4, 5):
        beam((x, -2.82, 0.88), (x, -2.82, 3.43), 0.65, 0.20, timber[x % len(timber)])
    beam((-5.0, -2.86, 3.39), (5.0, -2.86, 3.39), 0.33, 0.31, "71543c")

    def sheet(side, left, right, near, far, thickness, pigment, lift=0.0):
        y0, y1 = side * roof_y(near), side * roof_y(far)
        z0, z1 = roof_z(near) + lift, roof_z(far) + lift
        if y0 > y1:
            y0, y1, z0, z1 = y1, y0, z1, z0
        underside = [(left, y0, z0 - thickness), (right, y0, z0 - thickness),
                     (right, y1, z1 - thickness), (left, y1, z1 - thickness)]
        solid(underside + [(x, y, z + thickness) for x, y, z in underside], pigment)

    for side in (-1, 1):
        for row, (near, far) in enumerate(((0.0, 0.37), (0.34, 0.72), (0.68, 1.01))):
            sheet(side, -6.70, 6.70, near, far, 0.24, "735337")
            for i in range(25):
                centre = -6.42 + i * 0.535 + rng.uniform(-0.065, 0.065)
                half = rng.uniform(0.22, 0.34)
                tip = far + rng.uniform(-0.018, 0.039)
                sheet(side, centre - half, centre + half, near + rng.uniform(-0.019, 0.022), tip,
                      0.28 - row * 0.028, (thatch[(i + row) % len(thatch)], rng.choice(thatch)),
                      rng.uniform(0.055, 0.16))
    beam((-6.80, 0.1, 11.30), (6.80, 0.1, 11.30), 0.66, 0.36, ("6c4f32", "a98853", "8c6b44"))

    mesh = bpy.data.meshes.new("FerryPavilion")
    mesh.from_pydata(points, [], faces)
    mesh.update()
    obj = bpy.data.objects.new("FerryPavilion", mesh)
    bpy.context.collection.objects.link(obj)
    material = bpy.data.materials.new("Ferry shelter vertex paint")
    material.use_nodes = True
    nodes = material.node_tree.nodes
    shader = next(node for node in nodes if node.type == "BSDF_PRINCIPLED")
    paint = mesh.color_attributes.new(name="Color", type="FLOAT_COLOR", domain="CORNER")
    vertex_color = nodes.new("ShaderNodeVertexColor")
    vertex_color.layer_name = paint.name
    material.node_tree.links.new(vertex_color.outputs["Color"], shader.inputs["Base Color"])
    shader.inputs["Roughness"].default_value = 0.94
    mesh.materials.append(material)
    for polygon, pigment in zip(mesh.polygons, pigments, strict=True):
        color = tuple(value / 255 for value in bytes.fromhex(pigment))
        for loop in polygon.loop_indices:
            paint.data[loop].color_srgb = (*color, 1.0)
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.gltf(filepath=str(path), export_format="GLB", use_selection=True,
                              export_yup=True, export_animations=False)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    bpy.ops.wm.read_factory_settings(use_empty=True)
    build_shelter(args.output)


if __name__ == "__main__":
    main()
