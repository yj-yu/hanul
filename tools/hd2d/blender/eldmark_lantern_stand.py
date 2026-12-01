"""Export the original Eldmark/Seorihol inn lantern. Blender -- --out DIR."""

import argparse
import json
import math
from pathlib import Path
import struct
import sys

import bpy
from mathutils import Vector


VERTICES = []
FACES = []
MATERIAL_IDS = []
ANGLES = tuple(math.pi / 8 + i * math.pi / 4 for i in range(8))


def loft(rings, material, cap=True):
    start = len(VERTICES)
    sides = len(rings[0])
    VERTICES.extend(vertex for ring in rings for vertex in ring)
    faces = []
    if cap:
        faces.append(tuple(start + i for i in reversed(range(sides))))
    for index in range(len(rings) - 1):
        lower = start + index * sides
        upper = lower + sides
        for i in range(sides):
            j = (i + 1) % sides
            faces.append((lower + i, lower + j, upper + j, upper + i))
    if cap:
        last = start + (len(rings) - 1) * sides
        faces.append(tuple(last + i for i in range(sides)))
    FACES.extend(faces)
    MATERIAL_IDS.extend([material] * len(faces))


def octagon(profile, material):
    loft([[(r * math.cos(a), r * math.sin(a), z) for a in ANGLES] for z, r in profile], material)


def bar(x, y, low, high, width, depth, angle=0, material=2):
    sine, cosine = math.sin(angle), math.cos(angle)
    corners = ((-width / 2, -depth / 2), (width / 2, -depth / 2),
               (width / 2, depth / 2), (-width / 2, depth / 2))
    loft([[(x + u * cosine - v * sine, y + u * sine + v * cosine, z)
           for u, v in corners] for z in (low, high)], material)


def surface(name, color, roughness, metal=0, glow=0):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = (*color, 1)
    mat.use_nodes = True
    pbr = mat.node_tree.nodes["Principled BSDF"]
    pbr.inputs["Base Color"].default_value = (*color, 1)
    pbr.inputs["Roughness"].default_value = roughness
    pbr.inputs["Metallic"].default_value = metal
    pbr.inputs["Emission Color"].default_value = (*color, 1)
    pbr.inputs["Emission Strength"].default_value = glow
    return mat


def model():
    # Beveled low oak shoe and faceted taper, with an iron wear band at the neck.
    octagon([(0, 2.72), (.32, 3.19), (1.04, 3.19), (1.47, 2.51)], 0)
    octagon([(1.22, 1.68), (2.05, 1.43), (10.95, 1.06), (12.3, 1.55)], 1)
    for x in (-.52, .39):
        bar(x, -1.05, 2.1, 9.0 if x < 0 else 5.7, .10, .18, material=0)
    octagon([(11.68, 1.58), (12.47, 1.77)], 2)

    # Opaque colored pane segments keep alpha sorting and refraction out of Godot.
    # Orange side glass and lit front panels use the same underlying cage.
    glass = []
    for z in (13.05, 16.9):
        glass.append([(2.48 * math.cos(a), 2.48 * math.sin(a), z) for a in ANGLES])
    first_glass = len(FACES)
    loft(glass, 4, cap=False)
    for panel in (5, 6, 7):
        MATERIAL_IDS[first_glass + panel] = 5
    octagon([(12.22, 1.43), (12.61, 2.73), (13.22, 2.68)], 2)
    for angle in ANGLES:
        bar(2.51 * math.cos(angle), 2.51 * math.sin(angle), 12.93, 17.03, .28, .31, angle)
    octagon([(16.81, 2.71), (17.27, 2.83), (18.24, 1.37), (18.51, .74)], 2)
    octagon([(17.30, 2.70), (17.46, 2.67)], 3)
    bar(0, 0, 18.48, 19.02, .60, .42, material=3)

    mesh = bpy.data.meshes.new("Inn lantern stand")
    mesh.from_pydata(VERTICES, [], FACES)
    assert not mesh.validate()
    mesh.update()
    for args in (
        ("Endgrain and feet", (.115, .049, .020), .91),
        ("Aged oak", (.228, .111, .047), .86),
        ("Blackened iron", (.052, .041, .033), .75, .49),
        ("Worn iron edges", (.141, .101, .063), .64, .33),
        ("Honey amber panes", (.58, .198, .036), .62, .08, .30),
        ("Warm inner amber", (.78, .321, .075), .66, .03, .46),
    ):
        mesh.materials.append(surface(*args))
    for polygon, slot in zip(mesh.polygons, MATERIAL_IDS, strict=True):
        polygon.material_index = slot
    prop = bpy.data.objects.new("Eldmark inn lantern stand", mesh)
    bpy.context.collection.objects.link(prop)
    prop.select_set(True)
    bpy.context.view_layer.objects.active = prop


def export(out):
    path = out / "eldmark-lantern-stand.glb"
    bpy.ops.export_scene.gltf(filepath=str(path), use_selection=True, export_format="GLB")
    data = path.read_bytes()
    document = json.loads(data[20:20 + struct.unpack_from("<I", data, 12)[0]])
    mesh, = document["meshes"]
    node, = document["nodes"]
    assert node["mesh"] == 0 and not document.get("textures")
    groups = mesh["primitives"]
    accessors = document["accessors"]
    triangles = sum(accessors[p["indices"]]["count"] // 3 for p in groups)
    sizes = [accessors[p["attributes"]["POSITION"]] for p in groups]
    low = [min(a["min"][axis] for a in sizes) for axis in range(3)]
    high = [max(a["max"][axis] for a in sizes) for axis in range(3)]
    assert triangles <= 500 and len(groups) == 6
    assert low[1] == 0 and 18 <= high[1] <= 19.1 and high[0] - low[0] <= 6
    print(f"{triangles} triangles, {len(groups)} surfaces; glTF bounds {low} to {high}", flush=True)


def aim(node, target):
    node.rotation_euler = (Vector(target) - node.location).to_track_quat("-Z", "Y").to_euler()


def area(name, xyz, color, watts, size):
    data = bpy.data.lights.new(name, "AREA")
    data.color, data.energy, data.size = color, watts, size
    light = bpy.data.objects.new(name, data)
    bpy.context.collection.objects.link(light)
    light.location = xyz
    aim(light, (0, 0, 9))


def render(out):
    scene = bpy.context.scene
    scene.world = bpy.data.worlds.new("Inn ambient")
    scene.world.use_nodes = True
    background = scene.world.node_tree.nodes["Background"]
    background.inputs[0].default_value = (.19, .15, .12, 1)
    background.inputs[1].default_value = .55
    area("Hearth-lit room", (-8, -16, 24), (1, .83, .66), 3500, 15)
    area("Window fill", (11, 5, 19), (.73, .82, 1), 2500, 12)
    bpy.ops.mesh.primitive_plane_add(size=160, location=(0, 0, -.025))
    floor = bpy.context.object
    floor.data.materials.append(surface("Preview stone", (.108, .088, .074), 1))
    cam = bpy.data.objects.new("Fixture camera", bpy.data.cameras.new("Fixture camera"))
    bpy.context.collection.objects.link(cam)
    cam.location = (10, -31, 26.8)
    aim(cam, (0, 0, 9.5))
    cam.data.type, cam.data.ortho_scale = "ORTHO", 23
    scene.camera = cam
    scene.render.engine = "CYCLES"
    scene.cycles.samples, scene.cycles.use_denoising = 16, True
    scene.render.resolution_x, scene.render.resolution_y = 360, 360
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.filepath = str(out / "eldmark-lantern-stand-preview.png")
    bpy.ops.render.render(write_still=True)
    floor.hide_render = True
    scene.render.film_transparent = True
    cam.location = (1.8, -28, 23.8)
    aim(cam, (0, 0, 9.5))
    scene.render.resolution_x, scene.render.resolution_y = 192, 384
    scene.render.filepath = str(out / "eldmark-lantern-stand-flat-render.png")
    bpy.ops.render.render(write_still=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", required=True, type=Path)
    out = parser.parse_args(sys.argv[sys.argv.index("--") + 1:]).out.resolve()
    out.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    model()
    export(out)
    render(out)


if __name__ == "__main__":
    main()
