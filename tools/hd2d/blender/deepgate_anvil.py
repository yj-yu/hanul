"""Build the original Deepgate anvil; run Blender with -- --out DIRECTORY."""

import argparse
from pathlib import Path
import struct
import json
import sys

import bpy
from mathutils import Vector


VERTICES, FACES, SLOTS = [], [], []


def loft(rows, slot):
    """Stitch parallel four-vertex cross-sections counterclockwise along their axis."""
    first = len(VERTICES)
    VERTICES.extend(point for row in rows for point in row)
    end = 4 * (len(rows) - 1)
    faces = [(3, 2, 1, 0), (end, end + 1, end + 2, end + 3)]
    for row in range(0, end, 4):
        for i in range(4):
            j = (i + 1) % 4
            faces.append((row + i, row + j, row + j + 4, row + i + 4))
    FACES.extend(tuple(first + i for i in face) for face in faces)
    SLOTS.extend([slot] * len(faces))


def upright(levels, slot, cx=0, cy=0):
    loft([
        [(cx + sign_x * width / 2, cy + sign_y * depth / 2, z)
         for sign_x, sign_y in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        for z, width, depth in levels
    ], slot)


def horizontal(levels, slot):
    loft([
        [(x, sign_y * depth / 2, z) for sign_y, z in
         ((-1, bottom), (1, bottom), (1, top), (-1, top))]
        for x, depth, bottom, top in levels
    ], slot)


def paint(name, color, roughness, metallic=0):
    material = bpy.data.materials.new(name)
    material.diffuse_color = (*color, 1)
    material.use_nodes = True
    shader = material.node_tree.nodes["Principled BSDF"]
    shader.inputs["Base Color"].default_value = (*color, 1)
    shader.inputs["Roughness"].default_value = roughness
    shader.inputs["Metallic"].default_value = metallic
    return material


def make():
    # Square worn slate footing, tightly chamfered short oak block, exposed iron straps.
    upright([(0, 8.9, 6.9), (.22, 9.45, 7.32), (.78, 9.45, 7.32), (1.05, 8.82, 6.75)], 0)
    upright([(1.05, 7.95, 6), (1.23, 8.25, 6.2), (2.32, 8.25, 6.2), (2.6, 7.78, 5.89)], 1)
    for x in (-2.7, 2.7):
        upright([(1.07, .58, 6.18), (1.25, .75, 6.38),
                 (2.27, .75, 6.38), (2.46, .58, 6.18)], 2, x)

    # Four compact feet merge to a narrow waist, leaving room for the metalwork silhouette.
    upright([(2.6, 7.3, 4.95), (2.98, 7.1, 4.7), (3.56, 4.98, 3.7),
             (3.92, 4.4, 3.15), (4.86, 3.45, 2.9), (5.82, 4.72, 3.81),
             (6.42, 6.8, 4.82)], 3)
    # Long tip on one end and vertical square heel on the other. Facing Blender -Y / Godot +Z.
    horizontal([(-7.8, .46, 6.85, 7.17), (-6.42, 1.8, 6.73, 7.18),
                (-4.25, 3.04, 6.43, 7.21), (-2.52, 4.91, 5.99, 7.41)], 3)
    horizontal([(-2.54, 4.84, 6.21, 7.30), (-2.34, 5.0, 6.09, 7.43),
                (6.21, 5.0, 6.09, 7.43), (6.53, 4.78, 6.24, 7.32)], 3)
    horizontal([(-2.6, 4.81, 7.27, 7.58), (-2.39, 5.1, 7.35, 7.78),
                (6.20, 5.1, 7.35, 7.78), (6.53, 4.80, 7.30, 7.59)], 4)
    # Small warm unfinished blank on the face with no emission.
    upright([(7.79, 2.8, 1.35), (7.90, 3.25, 1.53), (8.34, 3.25, 1.53),
             (8.45, 2.85, 1.30)], 5, 1.62, -.10)

    mesh = bpy.data.meshes.new("Deepgate anvil")
    mesh.from_pydata(VERTICES, [], FACES)
    assert not mesh.validate(), "Invalid anvil mesh"
    mesh.update()
    palette = (
        ("Slate charcoal", (.083, .095, .103), .96),
        ("Old oak", (.151, .093, .054), .91),
        ("Black iron straps", (.079, .086, .092), .72, .43),
        ("Blue-grey forged steel", (.127, .167, .203), .58, .48),
        ("Burnished steel face", (.223, .281, .328), .47, .52),
        ("Dull bronze blank", (.47, .249, .092), .66, .40),
    )
    for material in palette:
        mesh.materials.append(paint(*material))
    for polygon, slot in zip(mesh.polygons, SLOTS, strict=True):
        polygon.material_index = slot
    anvil = bpy.data.objects.new("Deepgate anvil", mesh)
    bpy.context.collection.objects.link(anvil)
    anvil.select_set(True)
    bpy.context.view_layer.objects.active = anvil


def export(out):
    path = out / "deepgate-anvil.glb"
    bpy.ops.export_scene.gltf(filepath=str(path), use_selection=True, export_format="GLB")
    data = path.read_bytes()
    size = struct.unpack_from("<I", data, 12)[0]
    gltf = json.loads(data[20:20 + size])
    assert len(gltf["meshes"]) == len(gltf["nodes"]) == 1 and not gltf.get("textures")
    accessors = gltf["accessors"]
    groups = gltf["meshes"][0]["primitives"]
    positions = [accessors[g["attributes"]["POSITION"]] for g in groups]
    low = [min(p["min"][i] for p in positions) for i in range(3)]
    high = [max(p["max"][i] for p in positions) for i in range(3)]
    triangles = sum(accessors[g["indices"]]["count"] // 3 for g in groups)
    assert triangles <= 550 and len(groups) <= 6
    assert low[1] == 0 and 7 <= high[1] <= 9 and high[0] - low[0] <= 16 and high[2] - low[2] <= 7.5
    print(f"triangles={triangles}, materials={len(groups)}, glTF bounds {low} through {high}")


def aim(node, location):
    node.rotation_euler = (Vector(location) - node.location).to_track_quat("-Z", "Y").to_euler()


def light(name, position, color, energy, size):
    data = bpy.data.lights.new(name, "AREA")
    data.color, data.energy, data.size = color, energy, size
    lamp = bpy.data.objects.new(name, data)
    bpy.context.collection.objects.link(lamp)
    lamp.location = position
    aim(lamp, (0, 0, 3))


def preview(out):
    scene = bpy.context.scene
    scene.world = bpy.data.worlds.new("Slate ambient")
    scene.world.use_nodes = True
    background = scene.world.node_tree.nodes["Background"]
    background.inputs[0].default_value = (.15, .169, .194, 1)
    background.inputs[1].default_value = .44
    light("Neutral overhead", (-12, -14, 19), (1, .89, .75), 4600, 14)
    light("Cool side fill", (14, 7, 14), (.68, .79, 1), 3000, 11)
    bpy.ops.mesh.primitive_plane_add(size=85, location=(0, 0, -.025))
    floor = bpy.context.object
    floor.data.materials.append(paint("Preview slate", (.117, .129, .138), .97))
    camera = bpy.data.objects.new("Anvil camera", bpy.data.cameras.new("Anvil camera"))
    bpy.context.collection.objects.link(camera)
    camera.location = (10.8, -21, 18.5)
    aim(camera, (-.4, 0, 3.9))
    camera.data.type, camera.data.ortho_scale = "ORTHO", 23
    scene.camera = camera
    scene.render.engine = "CYCLES"
    scene.cycles.samples, scene.cycles.use_denoising = 20, True
    scene.render.resolution_x, scene.render.resolution_y = 480, 360
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.filepath = str(out / "deepgate-anvil-preview.png")
    bpy.ops.render.render(write_still=True)
    floor.hide_render = True
    scene.render.film_transparent = True
    camera.location = (1.1, -25, 18)
    aim(camera, (-.6, 0, 4.0))
    camera.data.ortho_scale = 18.5
    scene.render.resolution_x, scene.render.resolution_y = 384, 264
    scene.render.filepath = str(out / "deepgate-anvil-flat-render.png")
    bpy.ops.render.render(write_still=True)


def main():
    parser = argparse.ArgumentParser(__doc__)
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    out = args.out.resolve()
    out.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    make()
    export(out)
    preview(out)


if __name__ == "__main__":
    main()
