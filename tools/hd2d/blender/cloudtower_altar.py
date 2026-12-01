"""Run with blender --background --factory-startup --python cloudtower_altar.py -- <output dir>."""

import argparse
from math import cos, sin, tau
from pathlib import Path
import json
import struct
import sys

import bpy
from mathutils import Vector


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("output", type=Path)
args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
ROOT = args.output.resolve()
ROOT.mkdir(parents=True, exist_ok=True)
vertices, faces, materials = [], [], []


def part(points, polygons, material):
    offset = len(vertices)
    vertices.extend(points)
    faces.extend(tuple(i + offset for i in face) for face in polygons)
    materials.extend([material] * len(polygons))


def rings(sections, sides, material, cap_bottom=True, cap_top=True):
    """Build rings ordered counterclockwise from above."""
    points = [point for section in sections for point in section]
    top = len(points) - sides
    polygons = []
    if cap_bottom:
        polygons.append(tuple(range(sides - 1, -1, -1)))
    if cap_top:
        polygons.append(tuple(range(top, top + sides)))
    for ring in range(0, top, sides):
        for i in range(sides):
            j = (i + 1) % sides
            polygons.append((ring + i, ring + j, ring + j + sides, ring + i + sides))
    part(points, polygons, material)


def slab(x, y, levels, material):
    sections = []
    for z, width, depth in levels:
        a, b = width / 2, depth / 2
        sections.append([(x - a, y - b, z), (x + a, y - b, z),
                         (x + a, y + b, z), (x - a, y + b, z)])
    rings(sections, 4, material)


def round_profile(x, y, levels, count, material, cap_top=True):
    sections = [[(x + r * cos(i * tau / count), y + r * sin(i * tau / count), z)
                 for i in range(count)] for z, r in levels]
    rings(sections, count, material, cap_top=cap_top)


def paint(name, rgb, rough, metal=0, emission=0):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = (*rgb, 1)
    mat.use_nodes = True
    node = mat.node_tree.nodes["Principled BSDF"]
    node.inputs["Base Color"].default_value = (*rgb, 1)
    node.inputs["Roughness"].default_value = rough
    node.inputs["Metallic"].default_value = metal
    if emission:
        node.inputs["Emission Color"].default_value = (*rgb, 1)
        node.inputs["Emission Strength"].default_value = emission
    return mat


def build():
    # Blender -Y is the front; glTF converts that to Godot +Z.
    slab(0, 0, [(0, 29, 9.25), (.34, 30.5, 9.8), (1.12, 30.5, 9.8), (1.55, 28.4, 8.75)], 0)
    slab(0, 0, [(1.55, 27.8, 8.5), (2, 27, 8.15), (6.3, 27, 8.15), (6.8, 28.0, 8.65)], 1)
    slab(0, 0, [(6.82, 29.75, 9.02), (7.2, 31, 9.65), (8.25, 31, 9.65), (8.65, 29.8, 8.95)], 2)
    # Recessed dark panel and low-relief framed ends identify the altar at tiny scale.
    slab(0, -4.12, [(2.58, 14.8, .24), (5.82, 14.8, .24)], 0)
    for x in (-10.45, 10.45):
        slab(x, -4.11, [(2.09, 2.25, .35), (2.42, 2.95, .49), (5.82, 2.95, .49), (6.13, 2.3, .35)], 2)
    for x in (-4.5, 0, 4.5):
        part([(x, -4.28, 4.86), (x - 1.28, -4.28, 4.31),
              (x, -4.28, 3.76), (x + 1.28, -4.28, 4.31),
              (x, -4.37, 4.31)], [(1, 2, 4), (2, 3, 4), (3, 0, 4), (0, 1, 4)], 2)
    # An aged bronze offering bowl with a true inset well and green-brown foot.
    round_profile(0, .1, [(8.65, 1.82), (9.02, 1.87), (9.23, 1.47)], 12, 4)
    round_profile(0, .1, [(9.20, 1.48), (9.59, 2.35), (10.53, 3.04),
                           (10.88, 3.23), (10.97, 3.36), (11.18, 3.36),
                           (11.30, 3.21), (11.18, 2.98), (10.35, 2.5),
                           (9.72, 1.65), (9.71, 0.7)], 12, 3)
    for x in (-9.50, 9.50):
        round_profile(x, -0.5, [(8.65, 1.67), (8.85, 1.70), (9.12, 1.22)], 8, 4)
        round_profile(x, -0.5, [(9.12, .68), (12.03, .61), (12.23, .49)], 8, 5)
        round_profile(x, -0.5, [(12.23, .19), (12.62, .40), (13.07, .48),
                                (13.63, .27), (14.45, .014)], 7, 6)

    model = bpy.data.meshes.new("Cloudtower altar mesh")
    model.from_pydata(vertices, [], faces)
    assert not model.validate(), "Invalid procedural altar mesh"
    model.update()
    palette = (
        ("Ink basalt", (.058, .055, .054), .88, 0, 0),
        ("Warm charcoal stone", (.104, .098, .088), .93, 0, 0),
        ("Honed carved stone", (.162, .149, .124), .82, 0, 0),
        ("Old copper-bronze bowl", (.30, .199, .085), .48, .62, 0),
        ("Oxidized bronze fittings", (.095, .148, .092), .58, .46, 0),
        ("Tea-coloured wax", (.59, .434, .232), .76, 0, 0),
        ("Quiet golden flame", (1, .42, .09), .57, 0, 1.25),
    )
    for entry in palette:
        model.materials.append(paint(*entry))
    for face, slot in zip(model.polygons, materials, strict=True):
        face.material_index = slot
    object_ = bpy.data.objects.new("Cloudtower temple offering altar", model)
    bpy.context.collection.objects.link(object_)
    object_.select_set(True)
    bpy.context.view_layer.objects.active = object_
    path = ROOT / "cloudtower-altar.glb"
    bpy.ops.export_scene.gltf(filepath=str(path), use_selection=True, export_format="GLB")
    data = path.read_bytes()
    size = struct.unpack_from("<I", data, 12)[0]
    gltf = json.loads(data[20:20 + size])
    primitives = gltf["meshes"][0]["primitives"]
    acc = gltf["accessors"]
    count = sum(acc[p["indices"]]["count"] // 3 for p in primitives)
    ranges = [acc[p["attributes"]["POSITION"]] for p in primitives]
    low = [min(r["min"][axis] for r in ranges) for axis in range(3)]
    high = [max(r["max"][axis] for r in ranges) for axis in range(3)]
    assert len(gltf["nodes"]) == len(gltf["meshes"]) == 1 and not gltf.get("textures")
    assert count <= 1000 and len(primitives) <= 9 and low[1] == 0
    assert high[0] - low[0] <= 32 and high[2] - low[2] <= 10 and 14 <= high[1] <= 16
    print(f"{count} triangles, {len(primitives)} surfaces; glTF bounds {low} to {high}")


def aim(object_, target):
    object_.rotation_euler = (Vector(target) - object_.location).to_track_quat("-Z", "Y").to_euler()


def area(name, at, tint, energy, size):
    light = bpy.data.lights.new(name, "AREA")
    light.color, light.energy, light.size = tint, energy, size
    node = bpy.data.objects.new(name, light)
    bpy.context.collection.objects.link(node)
    node.location = at
    aim(node, (0, 0, 5))


def preview():
    scene = bpy.context.scene
    scene.world = bpy.data.worlds.new("Mist-grey ambient")
    scene.world.use_nodes = True
    sky = scene.world.node_tree.nodes["Background"]
    sky.inputs[0].default_value = (.17, .175, .17, 1)
    sky.inputs[1].default_value = .36
    area("Paper sky", (-24, -25, 34), (1, .88, .71), 12800, 24)
    area("Courtyard bounce", (22, 11, 26), (.78, .87, 1), 8100, 23)
    bpy.ops.mesh.primitive_plane_add(size=100, location=(0, 0, -.03))
    floor = bpy.context.object
    floor.data.materials.append(paint("Muted wood preview", (.143, .113, .077), .94))
    camera = bpy.data.objects.new("Altar camera", bpy.data.cameras.new("Altar camera"))
    bpy.context.collection.objects.link(camera)
    camera.location = (19.1, -36, 29)
    aim(camera, (0, 0, 5))
    camera.data.type, camera.data.ortho_scale = "ORTHO", 45
    scene.camera = camera
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 20
    scene.cycles.use_denoising = True
    scene.render.resolution_x, scene.render.resolution_y = 560, 420
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.filepath = str(ROOT / "cloudtower-altar-preview.png")
    bpy.ops.render.render(write_still=True)
    floor.hide_render = True
    scene.render.film_transparent = True
    camera.location = (1.8, -36, 28.8)
    aim(camera, (0, 0, 6))
    camera.data.ortho_scale = 37
    scene.render.resolution_x, scene.render.resolution_y = 444, 300
    scene.render.filepath = str(ROOT / "cloudtower-altar-flat-render.png")
    bpy.ops.render.render(write_still=True)


bpy.ops.wm.read_factory_settings(use_empty=True)
build()
preview()
