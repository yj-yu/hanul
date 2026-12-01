"""Build the original Greatwood herbalist's stand and render its flat-view source."""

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


STEM = "greatwood-herb-counter"
PALETTE = (
    ("Smoked cedar", (.113, .061, .032), .91),
    ("Cedar end grain", (.264, .141, .064), .86),
    ("Bottle green", (.056, .169, .089), .84),
    ("Dried sage", (.223, .344, .103), .93),
    ("Heather flowers", (.422, .113, .149), .89),
    ("Twined straw", (.444, .303, .127), .96),
    ("Cream linen", (.606, .502, .290), .96),
    ("Brown glazeware", (.327, .133, .068), .69),
)
DARK, CEDAR, GREEN, SAGE, HEATHER, TWINE, LINEN, CLAY = range(len(PALETTE))


def build():
    frame = Masonry()
    # Low table, joined with exposed timber ends. Blender -Y faces the customer.
    for x in (-12.3, 12.3):
        for y in (-3.9, 3.9):
            frame.block(x, y, 0, 7.9, 1.3, 1.45, DARK)
            frame.block(x, y, 3.25, 4.14, 1.6, 1.67, CEDAR)
    frame.block(0, 0.1, 2.12, 2.84, 25.2, 7.5, DARK)
    for i, y in enumerate((-3.6, -1.14, 1.32, 3.78)):
        frame.block(0, y, 7.5, 8.43, 28.5, 2.39, CEDAR if i % 2 else DARK)
    frame.block(0, -4.3, 5.8, 7.35, 26.2, .65, GREEN)
    for x in (-11.45, 11.45):
        frame.block(x, 4.05, 7.75, 17.8, .94, .88, CEDAR)
        frame.block(x, 4.05, 16.86, 18.10, 1.17, 1.06, DARK)
    frame.block(0, 4.05, 16.9, 17.55, 24.4, .78, DARK)

    # Hung stems point downward. Offset and shape every bunch so color is readable at native pixels.
    for index, (x, tip, paint) in enumerate(((-8.4, 11.3, SAGE), (-4.2, 11.7, HEATHER),
                                             (.1, 10.3, GREEN), (4.2, 11.25, TWINE), (8.3, 11.8, SAGE))):
        y = 3.3 - .1 * (index % 2)
        frame.block(x, y, 15.55, 17.28, .32, .32, TWINE)
        frame.block(x, y, 15.15, 15.72, .82, .65, LINEN)
        # Compact shared stem volume. Taper below the tie and give the leaves alternating folds.
        frame.lift([(x - .44, y - .39), (x + .48, y - .39), (x + .49, y + .39), (x - .43, y + .39)],
                   tip + .28, 15.38, GREEN)
        for j, by in enumerate((-.47, .21, -.21)):
            stem = x + (-1.04, -.15, .94)[j]
            height = tip + (0, .66, .30)[j]
            first = len(frame.vertices)
            frame.vertices.extend(((x, y + by, 15.24),
                                   (stem - .62, y + by - .52, height + 1.07),
                                   (stem, y + by - .68, height), (stem + .55, y + by, height + .91),
                                   (stem, y + by + .59, height + 1.63)))
            frame.faces.extend(tuple(first + k for k in face) for face in ((0, 1, 2), (0, 2, 3), (0, 3, 4), (0, 4, 1), (1, 4, 2), (2, 4, 3)))
            frame.materials.extend([paint] * 6)

    # Shallow sorting tray with freshly gathered sprigs, linen packet stacks and a single glazed jar.
    frame.block(-6.3, -1.75, 8.4, 8.92, 10.6, 4.7, DARK)
    for sign in (-1, 1):
        frame.block(-6.3 + sign * 5.05, -1.75, 8.72, 9.62, .57, 4.77, TWINE)
        frame.block(-6.3, -1.75 + sign * 2.08, 8.72, 9.62, 9.67, .61, TWINE)
    for x, y, turn, shade in ((-8.70, -1.9, .21, SAGE), (-6.0, -.97, -.26, GREEN), (-4.44, -2.35, .16, HEATHER)):
        frame.block(x, y, 8.93, 9.53, 3.05, .9, shade, turn)
        frame.block(x - .55, y, 9.44, 9.68, 1.74, .5, shade, turn - .28)
    for j, x in enumerate((.15, 3.4, 6.8)):
        frame.block(x, -2.13 + .35 * j, 8.43, 9.42 + .14 * j, 2.65, 2.4, LINEN, .12 - .12 * j)
        frame.block(x, -2.13 + .35 * j, 9.37 + .14 * j, 9.53 + .14 * j, .27, 2.46, TWINE, .12 - .12 * j)
    for low, high, radius, shade in ((8.4, 9.0, 1.4, CLAY), (9.0, 10.96, 1.63, CLAY),
                                     (10.96, 11.38, 1.25, DARK), (11.38, 11.7, 1.4, GREEN)):
        frame.lift([(10.65 + radius * cos(i * tau / 8), .72 + radius * sin(i * tau / 8)) for i in range(8)], low, high, shade)

    mesh = bpy.data.meshes.new("Greatwood herbalist counter")
    mesh.from_pydata(frame.vertices, [], frame.faces)
    assert not mesh.validate()
    mesh.update()
    for name, color, roughness in PALETTE:
        mesh.materials.append(stone(name, color, roughness))
    for face, material in zip(mesh.polygons, frame.materials, strict=True):
        face.material_index = material
    obj = bpy.data.objects.new(mesh.name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    return mesh


def export(output, mesh):
    # Bake material colors onto polygon corners so the live stand needs one surface.
    color_layer = mesh.color_attributes.new(name="Pigment", type="FLOAT_COLOR", domain="CORNER")
    for face in mesh.polygons:
        _, color, _ = PALETTE[face.material_index]
        for index in face.loop_indices:
            color_layer.data[index].color = (*color, 1)
    paint = stone("Greatwood vertex pigments", (1, 1, 1), .9)
    color_node = paint.node_tree.nodes.new("ShaderNodeVertexColor")
    color_node.layer_name = color_layer.name
    surface = next(node for node in paint.node_tree.nodes if node.type == "BSDF_PRINCIPLED")
    paint.node_tree.links.new(color_node.outputs["Color"], surface.inputs["Base Color"])
    mesh.materials.clear()
    mesh.materials.append(paint)
    for face in mesh.polygons:
        face.material_index = 0

    model = output / f"{STEM}.glb"
    bpy.ops.export_scene.gltf(filepath=str(model), use_selection=True, export_format="GLB")
    data = model.read_bytes()
    size = struct.unpack_from("<I", data, 12)[0]
    gltf = json.loads(data[20:20 + size])
    parts = gltf["meshes"][0]["primitives"]
    accessors = gltf["accessors"]
    triangles = sum(accessors[part["indices"]]["count"] // 3 for part in parts)
    heights = [accessors[part["attributes"]["POSITION"]] for part in parts]
    assert min(bounds["min"][1] for bounds in heights) == 0
    assert max(bounds["max"][1] for bounds in heights) < 19
    assert len(gltf["meshes"]) == len(parts) == 1 and "COLOR_0" in parts[0]["attributes"]
    assert not gltf.get("textures") and triangles <= 900
    print(f"Greatwood herbs: {triangles} triangles, {len(parts)} materials, {len(data)} bytes")


def render(output):
    scene = bpy.context.scene
    scene.world = bpy.data.worlds.new("Wooded shop daylight")
    scene.world.use_nodes = True
    background = scene.world.node_tree.nodes["Background"]
    background.inputs[0].default_value = (.24, .27, .21, 1)
    background.inputs[1].default_value = .31
    light("Window key", (-19, -23, 31), (1, .91, .75), 14800, 25)
    light("Forest bounce", (17, 9, 25), (.75, .90, 1), 9700, 22)
    lens = bpy.data.cameras.new("Herbalist counter camera")
    camera = bpy.data.objects.new(lens.name, lens)
    bpy.context.collection.objects.link(camera)
    scene.camera = camera
    lens.type = "ORTHO"
    lens.ortho_scale = 36
    camera.location = (4, -49, 33)
    aim(camera, (0, 0, 8.2))
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 24
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 560
    scene.render.resolution_y = 445
    scene.render.film_transparent = True
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.filepath = str(output / f"{STEM}-render.png")
    bpy.ops.render.render(write_still=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    output = parser.parse_args(sys.argv[sys.argv.index("--") + 1:]).output.resolve()
    output.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    mesh = build()
    render(output)
    export(output, mesh)


if __name__ == "__main__":
    main()
