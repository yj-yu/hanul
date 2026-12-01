"""Run with blender --background --factory-startup --python volcanopeak_forge.py -- <output dir> [--preview]."""

import argparse
from math import cos, pi, sin
from pathlib import Path
import random
import sys

import bpy
from mathutils import Vector


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("output", type=Path)
parser.add_argument("--preview", action="store_true")
args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
OUTPUT = args.output.resolve()
OUTPUT.mkdir(parents=True, exist_ok=True)
RNG = random.Random(44)


def material(name, color, roughness=0.9, metallic=0.0, emission=0.0):
    result = bpy.data.materials.new(name)
    result.diffuse_color = (*color, 1)
    result.use_nodes = True
    shader = result.node_tree.nodes["Principled BSDF"]
    shader.inputs["Base Color"].default_value = (*color, 1)
    shader.inputs["Roughness"].default_value = roughness
    shader.inputs["Metallic"].default_value = metallic
    if emission:
        shader.inputs["Emission Color"].default_value = (*color, 1)
        shader.inputs["Emission Strength"].default_value = emission
    return result


def add_geometry(vertices, faces, at, paint):
    start = len(points)
    points.extend(tuple(Vector(vertex) + Vector(at)) for vertex in vertices)
    sides.extend(tuple(start + i for i in face) for face in faces)
    surface_ids.extend([paint] * len(faces))


def block(at, size, paint, bevel=0):
    x, y, z = (value / 2 for value in size)
    perimeter = ((-x, -y), (x, -y), (x, y), (-x, y))
    bands = ((-z, bevel), (-z + bevel, 0), (z - bevel, 0), (z, bevel)) if bevel else ((-z, 0), (z, 0))
    vertices = [(a - (cut if a > 0 else -cut), b - (cut if b > 0 else -cut), c)
                for c, cut in bands for a, b in perimeter]
    rings = len(bands)
    faces = [(3, 2, 1, 0), tuple(4 * (rings - 1) + i for i in range(4))]
    for ring in range(rings - 1):
        a, b = 4 * ring, 4 * (ring + 1)
        faces.extend((a + i, a + (i + 1) % 4, b + (i + 1) % 4, b + i) for i in range(4))
    add_geometry(vertices, faces, at, paint)


def rod(start, end, radius, paint, segments=5):
    start, end = Vector(start), Vector(end)
    axis = end - start
    rotation = axis.to_track_quat("Z", "Y")
    vertices = [rotation @ Vector((cos(i * 2 * pi / segments) * radius,
                                   sin(i * 2 * pi / segments) * radius, z))
                for z in (0, axis.length) for i in range(segments)]
    faces = [tuple(reversed(range(segments))), tuple(segments + i for i in range(segments))]
    faces.extend((i, (i + 1) % segments, (i + 1) % segments + segments, i + segments)
                 for i in range(segments))
    add_geometry(vertices, faces, start, paint)


def coal(at, size, paint):
    x, y, z = size
    width, depth = (RNG.uniform(0.78, 1.22) for _ in range(2))
    add_geometry(
        ((-x, 0, 0), (0, -y, 0), (x, 0, 0), (0, y, 0),
         (0.35 * x, -0.23 * y, z), (-0.24 * x, 0.3 * y, -z * 0.28)),
        ((0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4),
         (1, 0, 5), (2, 1, 5), (3, 2, 5), (0, 3, 5)),
        (at[0] * width, at[1] * depth, at[2]), paint,
    )


def build():
    # The origin is the centre of the entire floor footprint. Front is Blender -Y.
    block((-2.35, 0, 0.58), (15.75, 11.55, 1.16), 0, 0.16)
    block((-2.35, 0.12, 3.72), (15.10, 10.68, 5.20), 0)

    # Staggered facade with recessed seams, each slope reflecting a little kiln light.
    for row, widths in enumerate(((4.7, 5.1, 4.8), (3.6, 5.7, 5.3))):
        x = -9.72
        for index, width in enumerate(widths):
            block((x + width / 2, -5.10, 2.13 + 2.36 * row), (width - 0.14, 0.99, 2.16),
                  1 + (index + row * 2) % 3, 0.18)
            x += width

    # Separate rails leave an actual opening. The lining sits well beneath the lip.
    for side in (-1, 1):
        block((-2.35 + side * 6.73, 0, 7.75), (1.56, 10.75, 3.66), 1 if side < 0 else 2, 0.20)
        block((-2.35, side * 4.57, 7.75), (12.07, 1.62, 3.66), 2 if side < 0 else 3, 0.20 if side < 0 else 0)
        block((-2.35 + side * 7.06, 0, 9.74), (1.05, 11.13, 0.67), 4, 0.11)
        block((-2.35, side * 4.91, 9.74), (13.16, 1.26, 0.67), 4, 0.10)
    block((-2.35, 0, 6.55), (11.95, 7.52, 0.58), 5)
    for row in range(4):
        for col in range(7):
            if (row, col) in ((0, 0), (3, 5), (3, 6)):
                continue
            coal((-7.26 + col * 1.66 + RNG.uniform(-0.22, 0.22),
                  -2.87 + row * 1.78 + RNG.uniform(-0.25, 0.25), 7.13),
                 (RNG.uniform(0.51, 0.87), RNG.uniform(0.56, 0.91), RNG.uniform(0.42, 0.92)),
                 RNG.choices((5, 6, 7, 8), (4, 4, 5, 2))[0])

    # A taller stepped basalt baffle behind the hearth lets the orange mouth read from the room.
    for i in range(3):
        block((-7.24 + i * 4.82, 4.39, 11.24), (4.65, 2.13, 2.39), 1 + i, 0.20)
    block((-2.40, 4.41, 12.91), (14.65, 2.28, 0.96), 2, 0.23)

    # A low skirt protects the side fuel. Contrasting sapwood shows on the cut ends.
    block((7.65, -0.18, 0.48), (4.88, 8.69, 0.96), 9)
    for x, y in ((5.65, -4.12), (9.68, -4.12), (5.65, 3.77), (9.68, 3.77)):
        block((x, y, 1.95), (0.46, 0.46, 3.9), 4)
    for log_x, height, start, end in ((6.39, 1.69, -3.65, 3.63), (8.13, 1.72, -3.40, 3.30),
                                      (7.11, 2.83, -3.78, 3.08), (8.56, 2.79, -2.92, 3.68)):
        rod((log_x, start, height), (log_x - 0.24, end, height + 0.12), 0.69, 9)
        rod((log_x, start - 0.08, height), (log_x, start + 0.01, height), 0.51, 10)

    # Iron tongs lie across the rim rather than merge into the ember cavity.
    rod((3.50, -5.39, 10.25), (-0.67, -2.68, 10.31), 0.20, 4)
    rod((3.72, -5.03, 10.25), (-0.55, -2.21, 10.32), 0.20, 4)
    rod((-0.67, -2.68, 10.31), (-1.09, -2.16, 10.34), 0.16, 4)
    rod((-0.55, -2.21, 10.32), (-1.06, -1.95, 10.34), 0.16, 4)

    mesh = bpy.data.meshes.new("Volcanopeak basalt forge")
    mesh.from_pydata(points, [], sides)
    mesh.update()
    for paint in paints:
        mesh.materials.append(paint)
    for face, material_index in zip(mesh.polygons, surface_ids, strict=True):
        face.material_index = material_index
    obj = bpy.data.objects.new("Volcanopeak forge", mesh)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.export_scene.gltf(filepath=str(OUTPUT / "volcanopeak-forge.glb"), use_selection=True,
                              export_format="GLB")


def aim(obj, target):
    obj.rotation_euler = (Vector(target) - obj.location).to_track_quat("-Z", "Y").to_euler()


def area(name, at, color, power, radius):
    data = bpy.data.lights.new(name, "AREA")
    data.energy, data.color, data.size = power, color, radius
    node = bpy.data.objects.new(name, data)
    bpy.context.collection.objects.link(node)
    node.location = at
    aim(node, (0, 0, 4))


def preview():
    scene = bpy.context.scene
    scene.world = bpy.data.worlds.new("Dark warm ambient")
    scene.world.use_nodes = True
    scene.world.node_tree.nodes["Background"].inputs[0].default_value = (0.17, 0.16, 0.16, 1)
    scene.world.node_tree.nodes["Background"].inputs[1].default_value = 0.3
    bpy.ops.mesh.primitive_plane_add(size=200, location=(0, 0, -0.04))
    bpy.context.object.data.materials.append(material("Preview floor", (0.065, 0.052, 0.044)))
    area("Warm upper left", (-22, -20, 32), (1, 0.83, 0.67), 11200, 23)
    area("Soft cool fill", (15, 13, 24), (0.70, 0.81, 1), 8900, 21)
    area("Bounced ember light", (-2.4, 0, 9.6), (1, 0.27, 0.065), 120, 5)
    camera = bpy.data.objects.new("Room camera", bpy.data.cameras.new("Room camera"))
    bpy.context.collection.objects.link(camera)
    camera.location = (24, -34, 29)
    aim(camera, (0, 0, 5.6))
    camera.data.type, camera.data.ortho_scale = "ORTHO", 34
    scene.camera = camera
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 24
    scene.cycles.use_denoising = True
    scene.render.resolution_x, scene.render.resolution_y = 600, 500
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.filepath = str(OUTPUT / "volcanopeak-forge-preview.png")
    bpy.ops.render.render(write_still=True)


bpy.ops.wm.read_factory_settings(use_empty=True)
paints = [
    material("Mortar basalt", (0.061, 0.055, 0.053)),
    material("Cold basalt", (0.109, 0.099, 0.098)),
    material("Ash basalt", (0.148, 0.131, 0.114)),
    material("Russet basalt", (0.169, 0.127, 0.106)),
    material("Dulled iron", (0.095, 0.089, 0.079), 0.48, 0.7),
    material("Coal and oxide", (0.115, 0.042, 0.019)),
    material("Dull red ember", (0.42, 0.055, 0.011), emission=0.75),
    material("Ochre ember", (0.74, 0.164, 0.019), emission=1.15),
    material("Hot cracked ember", (1.0, 0.405, 0.055), emission=1.8),
    material("Dark fuel bark", (0.116, 0.075, 0.041)),
    material("Split fuel ends", (0.282, 0.174, 0.081)),
]
points, sides, surface_ids = [], [], []
build()
if args.preview:
    preview()
