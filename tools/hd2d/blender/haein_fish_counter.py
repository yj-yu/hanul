"""Run with blender --background --factory-startup --python haein_fish_counter.py -- <output dir>."""

import argparse
from pathlib import Path
import struct
import json
import sys

import bpy
from mathutils import Vector


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("output", type=Path)
args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
OUTPUT = args.output.resolve()
OUTPUT.mkdir(parents=True, exist_ok=True)
VERTICES, FACES, SURFACES = [], [], []


def mesh_part(vertices, faces, material):
    offset = len(VERTICES)
    VERTICES.extend(vertices)
    FACES.extend(tuple(offset + i for i in face) for face in faces)
    SURFACES.extend([material] * len(faces))


def box(at, size, material, chamfer=0):
    x, y, z = size
    extents = (x / 2, y / 2, z / 2)
    levels = ((-extents[2], chamfer), (-extents[2] + chamfer, 0),
              (extents[2] - chamfer, 0), (extents[2], chamfer)) if chamfer else ((-z / 2, 0), (z / 2, 0))
    vertices = [(at[0] + a * (extents[0] - cut), at[1] + b * (extents[1] - cut), at[2] + h)
                for h, cut in levels for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    last = len(vertices) - 4
    faces = [(3, 2, 1, 0), (last, last + 1, last + 2, last + 3)]
    faces.extend((i + j, i + (j + 1) % 4, i + (j + 1) % 4 + 4, i + j + 4)
                 for i in range(0, last, 4) for j in range(4))
    mesh_part(vertices, faces, material)


def fish(at, direction):
    """Low faceted fish with a silvery flank and a dark forked tail."""
    centre = Vector(at)
    along = Vector((*direction, 0)).normalized()
    side = Vector((-along.y, along.x, 0))
    above = Vector((0, 0, 1))
    points = [(2.15, 0, 0.35), (0.68, -0.70, 0.24), (0.50, 0, 0.61),
              (0.68, 0.70, 0.24), (-1.36, 0, 0.16), (0, 0, 0),
              (-2.35, -0.59, 0.55), (-1.98, 0, 0.27), (-2.35, 0.59, .55)]
    vertices = [tuple(centre + along * x + side * y + above * z) for x, y, z in points]
    mesh_part(vertices, ((0, 2, 1), (0, 3, 2), (4, 1, 2), (4, 2, 3)), 5)
    mesh_part(vertices, ((0, 5, 3), (0, 1, 5), (1, 4, 5), (3, 5, 4),
                         (4, 7, 6), (4, 8, 7)), 4)


def create_material(name, color, roughness):
    result = bpy.data.materials.new(name)
    result.diffuse_color = (*color, 1)
    result.use_nodes = True
    shader = result.node_tree.nodes["Principled BSDF"]
    shader.inputs["Base Color"].default_value = (*color, 1)
    shader.inputs["Roughness"].default_value = roughness
    return result


def build():
    # Positive glTF Z faces the customer (Blender -Y). Mark full footprint at floor centre.
    for x in (-11.1, 11.1):
        for y in (-3.3, 3.3):
            box((x, y, 4.2), (1.25, 1.35, 8.4), 0)
        box((x, 0, 2.3), (1.1, 6.8, 0.76), 1)
    box((0, 0, 2.5), (22.55, 1.0, 0.86), 0)
    box((0, -3.26, 6.84), (23.85, 0.9, 2.1), 0)
    box((0, 3.32, 6.93), (23.85, 0.88, 1.92), 0)
    for plank, y in enumerate((-3.17, 0, 3.17)):
        box((0.06 if plank == 1 else 0, y, 8.66), (27.86 if plank == 1 else 28.0, 3.35, 1.18),
            1 if plank == 1 else 2, 0.22)
    # A few worn decorative sea-green frontage boards leave the legs and timber dominant.
    for index in range(11):
        box((-10.3 + 2.06 * index, -3.69, 6.14 + (0.07 if index % 3 == 0 else 0.0)),
            (1.99, 0.36, 2.37 - (0.16 if index % 2 else 0)), 3 if index % 4 else 4)

    # Four raised, beveled rails make true hollow pottery. Pale fish silhouettes sit below its lip.
    tray_x, tray_y = -3.5, 0.08
    box((tray_x, tray_y, 9.56), (13.85, 6.52, 0.62), 3, 0.12)
    for sign in (-1, 1):
        box((tray_x + sign * 6.59, tray_y, 10.25), (0.69, 6.54, 1.37), 4, 0.16)
        box((tray_x, tray_y + sign * 2.93, 10.25), (12.77, 0.73, 1.37), 4, 0.16)
    fish((-6.45, -1.12, 9.88), (1.0, 0.24))
    fish((-1.18, -0.95, 9.88), (1.0, -0.27))
    fish((-3.75, 1.39, 9.88), (-1.0, 0.18))
    # Small timber box of wrapped stock, set back from the customer edge.
    box((8.54, 1.22, 9.60), (4.79, 4.15, 0.72), 1, 0.12)
    for sign in (-1, 1):
        box((8.54 + sign * 2.11, 1.22, 10.17), (0.50, 4.11, 1.3), 1)
        box((8.54, 1.22 + sign * 1.76, 10.17), (3.77, 0.52, 1.3), 2)
    box((8.47, 1.31, 10.57), (2.82, 2.25, 0.95), 6, 0.11)

    mesh = bpy.data.meshes.new("Tidecourt fish counter")
    mesh.from_pydata(VERTICES, [], FACES)
    assert not mesh.validate(), "Invalid procedural mesh"
    mesh.update()
    for paint in PALETTE:
        mesh.materials.append(create_material(*paint))
    for face, pigment in zip(mesh.polygons, SURFACES, strict=True):
        face.material_index = pigment
    obj = bpy.data.objects.new("Haein Tidecourt fish counter", mesh)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    path = OUTPUT / "haein-fish-counter.glb"
    bpy.ops.export_scene.gltf(filepath=str(path), use_selection=True, export_format="GLB")
    data = path.read_bytes()
    length = struct.unpack_from("<I", data, 12)[0]
    gltf = json.loads(data[20:20 + length])
    primitives = gltf["meshes"][0]["primitives"]
    assert len(gltf["nodes"]) == len(gltf["meshes"]) == 1 and not gltf.get("textures")
    accessors = gltf["accessors"]
    count = sum(accessors[p["indices"]]["count"] // 3 for p in primitives)
    bounds = [accessors[p["attributes"]["POSITION"]] for p in primitives]
    lows = [min(b["min"][i] for b in bounds) for i in range(3)]
    highs = [max(b["max"][i] for b in bounds) for i in range(3)]
    assert count <= 1000 and lows[1] == 0 and highs[1] <= 12
    print(f"{count} triangles, {len(primitives)} primitives; GLB bounds {lows} to {highs}")


def aim(obj, target):
    obj.rotation_euler = (Vector(target) - obj.location).to_track_quat("-Z", "Y").to_euler()


def area(name, at, color, power, size):
    light = bpy.data.lights.new(name, "AREA")
    light.color, light.energy, light.size = color, power, size
    node = bpy.data.objects.new(name, light)
    bpy.context.collection.objects.link(node)
    node.location = at
    aim(node, (0, 0, 5))


def render():
    scene = bpy.context.scene
    scene.world = bpy.data.worlds.new("Harbour daylight")
    scene.world.use_nodes = True
    bg = scene.world.node_tree.nodes["Background"]
    bg.inputs[0].default_value = (0.24, 0.28, 0.25, 1)
    bg.inputs[1].default_value = 0.29
    area("Market key", (-22, -18, 32), (1, 0.90, 0.76), 15500, 25)
    area("Cool fill", (20, 12, 22), (0.78, 0.92, 1), 10000, 22)
    bpy.ops.mesh.primitive_plane_add(size=100, location=(0, 0, -0.03))
    floor = bpy.context.object
    floor.data.materials.append(create_material("Floor preview", (0.19, 0.18, 0.125), 0.9))
    camera = bpy.data.objects.new("Preview camera", bpy.data.cameras.new("Preview camera"))
    bpy.context.collection.objects.link(camera)
    camera.data.type, camera.data.ortho_scale = "ORTHO", 43
    scene.camera = camera
    camera.location = (23, -36, 32)
    aim(camera, (0, 0, 4.3))
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 24
    scene.cycles.use_denoising = True
    scene.render.resolution_x, scene.render.resolution_y = 550, 400
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.filepath = str(OUTPUT / "haein-fish-counter-preview.png")
    bpy.ops.render.render(write_still=True)
    floor.hide_render = True
    scene.render.film_transparent = True
    camera.location = (3, -42, 34)
    aim(camera, (0, 0, 4.5))
    camera.data.ortho_scale = 37
    scene.render.resolution_x, scene.render.resolution_y = 448, 352
    scene.render.filepath = str(OUTPUT / "haein-fish-counter-2d-render.png")
    bpy.ops.render.render(write_still=True)


PALETTE = [
    ("Tannin aged dark timber", (0.122, 0.072, 0.039), 0.84),
    ("Pale worn oak", (0.239, 0.145, 0.073), 0.77),
    ("Sun-aged timber", (0.179, 0.106, 0.057), 0.82),
    ("Weathered blue-green glaze", (0.062, 0.237, 0.217), 0.67),
    ("Celadon ceramic ridge", (0.102, 0.340, 0.278), 0.52),
    ("Slate-silver fish", (0.38, 0.50, 0.52), 0.44),
    ("Pale ochre wrapping", (0.477, 0.329, 0.172), 0.9),
]
bpy.ops.wm.read_factory_settings(use_empty=True)
build()
render()
