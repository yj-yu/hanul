"""Build the Tide Court's ceramic basin, flanking lamps and seaworn plinth."""

import argparse
import json
from math import cos, sin, tau
from pathlib import Path
import struct
import sys

import bpy

sys.path.insert(0, str(Path(__file__).resolve().parent))
from old_tower_ledge import Masonry, stone
from field_gates import aim, light


STEM = "haein-tidal-shrine"
STELE = "haein-tidal-stele"
COLORS = (
    ("Salt-shadowed slate", (.070, .102, .113)),
    ("Blue-grey slate", (.184, .249, .249)),
    ("Sea-smoothed edges", (.349, .428, .399)),
    ("Deep celadon glaze", (.040, .176, .151)),
    ("Celadon relief", (.138, .384, .305)),
    ("Quiet water", (.154, .333, .357)),
    ("Oxidized brass", (.324, .221, .086)),
    ("Warm oiled paper", (.799, .526, .237)),
    ("Moon-white ceramic", (.729, .775, .651)),
)
DARK, SLATE, EDGE, JADE, RELIEF, WATER, BRASS, AMBER, WHITE = range(len(COLORS))


def ring(frame, x, y, profile, sides, cap=True, vertical=1.0):
    """Sweep a ring profile, including the inner wall of the offering bowl."""
    start = len(frame.vertices)
    for z, radius, _ in profile:
        frame.vertices.extend((x + radius * cos(i * tau / sides),
                               y + vertical * radius * sin(i * tau / sides), z)
                              for i in range(sides))
    for index, (_, _, pigment) in enumerate(profile[:-1]):
        base = start + index * sides
        for i in range(sides):
            j = (i + 1) % sides
            frame.faces.append((base + i, base + j, base + j + sides, base + i + sides))
            frame.materials.append(pigment)
    if cap:
        top = start + (len(profile) - 1) * sides
        frame.faces.append(tuple(top + i for i in range(sides)))
        frame.materials.append(profile[-1][2])


def build():
    frame = Masonry()

    # Blender -Y is the customer's side. Broad bevels remain legible in the 2D sprite.
    for bottom, top, width, depth, shade in ((0, .68, 30, 10.0, DARK), (.65, 1.64, 30, 10.0, SLATE),
                                             (1.6, 2.20, 28.8, 9.4, EDGE), (5.8, 6.48, 27.8, 8.1, SLATE),
                                             (6.4, 7.54, 30, 9.5, EDGE), (7.52, 8.28, 29.2, 9.1, DARK)):
        radius = .85
        x, y = width * .5, depth * .5
        outline = [(-x + radius, -y), (x - radius, -y), (x, -y + radius), (x, y - radius),
                   (x - radius, y), (-x + radius, y), (-x, y - radius), (-x, -y + radius)]
        frame.lift(outline, bottom, top, shade)

    # Slate core and a ceramic apron inlaid with a simple step-wave motif.
    frame.block(0, 0, 1.6, 6.9, 27.0, 8.5, SLATE)
    frame.block(0, -4.24, 2.0, 5.37, 24.8, .38, JADE)
    for x in (-7.8, 0, 7.8):
        for index in range(3):
            frame.block(x + (index - 1) * 1.19, -4.47, 2.75 + .45 * index, 3.35 + .45 * index,
                        1.17, .28, RELIEF)
    for x in (-11.55, 11.55):
        frame.block(x, -4.48, 2.12, 5.25, .48, .27, BRASS)

    # Dished celadon basin, true inner lip, high water line and a pale votive disc.
    frame.block(0, .62, 7.95, 8.86, 8.7, 4.81, EDGE)
    ring(frame, 0, .65, [(8.75, 3.39, JADE), (9.45, 4.40, JADE), (10.35, 6.24, RELIEF),
                          (11.92, 7.07, RELIEF), (12.22, 7.00, BRASS), (12.30, 6.48, JADE),
                          (11.58, 5.63, WATER)], 16, vertical=.55)
    start = len(frame.vertices)
    for y in (2.60, 3.11):
        for i in range(12):
            angle = -i * tau / 12
            frame.vertices.append((2.37 * cos(angle), y, 14.68 + 2.69 * sin(angle)))
    frame.faces.append(tuple(start + i for i in range(11, -1, -1)))
    frame.materials.append(WHITE)
    for i in range(12):
        j = (i + 1) % 12
        frame.faces.append((start + i, start + j, start + 12 + j, start + 12 + i))
        frame.materials.append(EDGE)
    frame.faces.append(tuple(start + 12 + i for i in range(12)))
    frame.materials.append(EDGE)
    frame.block(0, 3.10, 9.2, 14.4, 1.15, .58, BRASS)

    # Low brass lanterns, warm panes and vent caps frame the taller ceramic.
    for x in (-10.7, 10.7):
        for low, high, width, depth, shade in ((8.14, 8.72, 3.55, 2.98, DARK),
                                               (8.72, 9.78, 1.47, 1.56, BRASS),
                                               (9.78, 10.13, 3.18, 2.78, BRASS),
                                               (10.13, 12.52, 2.52, 2.18, AMBER),
                                               (12.52, 13.17, 3.39, 2.96, BRASS),
                                               (13.17, 13.54, 1.28, .94, SLATE)):
            frame.block(x, -.84, low, high, width, depth, shade)
        for dx in (-1.16, 1.16):
            frame.block(x + dx, -2.01, 10.01, 12.64, .35, .37, DARK)

    finish(frame, "Tide Court offering altar")


def build_stele():
    frame = Masonry()
    frame.block(0, 0, 0, 1.25, 14.1, 6.0, DARK)
    frame.block(0, 0, 1.18, 2.55, 12.8, 5.2, EDGE)
    frame.block(0, 0, 2.52, 3.4, 10.7, 4.3, SLATE)
    # Tapered scalloped silhouette. The inset catches a slim sidelight like old carved slate.
    bands = [(3.33, 4.82, 1.76), (14.4, 4.62, 1.65), (17.04, 3.75, 1.55), (19.25, 2.63, 1.49),
             (20.51, 1.11, 1.45)]
    points = []
    for z, w, d in bands:
        points.extend([(-w + .34, -d, z), (w - .34, -d, z), (w, -d + .34, z),
                       (w, d - .34, z), (w - .34, d, z), (-w + .34, d, z),
                       (-w, d - .34, z), (-w, -d + .34, z)])
    start = len(frame.vertices)
    frame.vertices.extend(points)
    for level in range(len(bands) - 1):
        for i in range(8):
            j = (i + 1) % 8
            base = start + level * 8
            frame.faces.append((base + i, base + j, base + j + 8, base + i + 8))
            frame.materials.append(SLATE if level <= 1 and i == 0 else EDGE)
    frame.faces.append(tuple(start + (len(bands) - 1) * 8 + i for i in range(8)))
    frame.materials.append(EDGE)
    frame.block(0, -1.79, 4.7, 13.7, 6.42, .27, DARK)
    # Raised ceramic tide bands and a centered shell made from quiet pale ribs.
    for i in range(4):
        frame.block((-1 if i % 2 else 1) * .28, -1.955, 5.3 + i * 1.22, 5.71 + i * 1.22,
                    4.4 - .26 * i, .28, RELIEF)
    for i in range(-2, 3):
        frame.block(i * .65, -1.97, 11.1 + abs(i) * .19, 13.43 - abs(i) * .46,
                    .44, .26, WHITE if i % 2 == 0 else EDGE)
    finish(frame, "Tide Court carved stele")


def finish(frame, name):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(frame.vertices, [], frame.faces)
    assert not mesh.validate()
    mesh.update()
    color = mesh.color_attributes.new(name="Pigment", type="FLOAT_COLOR", domain="CORNER")
    for face, shade in zip(mesh.polygons, frame.materials, strict=True):
        for index in face.loop_indices:
            color.data[index].color = (*COLORS[shade][1], 1)
    pigment = stone("Tide Court vertex pigments", (1, 1, 1), .78)
    source = pigment.node_tree.nodes.new("ShaderNodeVertexColor")
    source.layer_name = color.name
    surface = pigment.node_tree.nodes["Principled BSDF"]
    pigment.node_tree.links.new(source.outputs["Color"], surface.inputs["Base Color"])
    mesh.materials.append(pigment)
    obj = bpy.data.objects.new(mesh.name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj


def export(output, stem, height, limit):
    model = output / f"{stem}.glb"
    bpy.ops.export_scene.gltf(filepath=str(model), use_selection=True, export_format="GLB")
    blob = model.read_bytes()
    size = struct.unpack_from("<I", blob, 12)[0]
    gltf = json.loads(blob[20:20 + size])
    parts = gltf["meshes"][0]["primitives"]
    part, = parts
    accessors = gltf["accessors"]
    assert len(gltf["nodes"]) == len(gltf["meshes"]) == 1
    assert "COLOR_0" in part["attributes"] and not gltf.get("textures")
    bounds = accessors[part["attributes"]["POSITION"]]
    assert bounds["min"][1] == 0.0 and height[0] <= bounds["max"][1] <= height[1]
    triangles = accessors[part["indices"]]["count"] // 3
    assert triangles <= limit
    print(f"{stem}: {triangles} triangles, one material, {len(blob)} bytes")


def render(output, stem, camera_target, image_scale):
    scene = bpy.context.scene
    scene.world = bpy.data.worlds.new("Blue hour")
    scene.world.use_nodes = True
    ambient = scene.world.node_tree.nodes["Background"]
    ambient.inputs[0].default_value = (.21, .26, .29, 1)
    ambient.inputs[1].default_value = .34
    light("Window light", (-21, -26, 37), (1, .93, .76), 16200, 26)
    light("Sea bounce", (19, 16, 25), (.73, .89, 1), 8900, 21)
    lens = bpy.data.cameras.new("Offering altar camera")
    camera = bpy.data.objects.new(lens.name, lens)
    bpy.context.collection.objects.link(camera)
    camera.location = (14, -46, 35)
    lens.type, lens.ortho_scale = "ORTHO", image_scale
    aim(camera, (0, 0, camera_target))
    scene.camera = camera
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 18
    scene.cycles.use_denoising = True
    scene.render.resolution_x, scene.render.resolution_y = 480, 380
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.film_transparent = True
    scene.render.filepath = str(output / f"{stem}-preview.png")
    bpy.ops.render.render(write_still=True)
    camera.location = (3.2, -46, 33)
    aim(camera, (0, 0, camera_target))
    scene.render.filepath = str(output / f"{stem}-flat-render.png")
    bpy.ops.render.render(write_still=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    output = parser.parse_args(sys.argv[sys.argv.index("--") + 1:]).output.resolve()
    output.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    build()
    export(output, STEM, (17, 18), 850)
    bpy.ops.wm.save_as_mainfile(filepath=str(output / f"{STEM}.blend"))
    render(output, STEM, 7.4, 39)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    build_stele()
    export(output, STELE, (20, 21), 310)
    bpy.ops.wm.save_as_mainfile(filepath=str(output / f"{STELE}.blend"))
    render(output, STELE, 8.4, 31)


if __name__ == "__main__":
    main()
