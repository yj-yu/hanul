"""Build Karamsar's spice counter and render its isometric sprite source with Blender."""

import argparse
import json
import math
from pathlib import Path
import struct
import sys

import bpy
from mathutils import Vector


PALETTE = {
    "walnut": ((0.107, 0.061, 0.043), 0.86),
    "edge wood": ((0.224, 0.129, 0.079), 0.81),
    "indigo": ((0.055, 0.127, 0.252), 0.77),
    "glazed blue": ((0.103, 0.251, 0.385), 0.52),
    "brass": ((0.497, 0.317, 0.105), 0.46),
    "dark brass": ((0.252, 0.151, 0.060), 0.55),
    "clay": ((0.396, 0.160, 0.080), 0.76),
    "saffron": ((0.864, 0.369, 0.043), 0.95),
    "sumac": ((0.510, 0.068, 0.045), 0.95),
    "dried leaves": ((0.255, 0.337, 0.111), 0.92),
    "flax": ((0.576, 0.379, 0.190), 0.94),
    "woven russet": ((0.299, 0.093, 0.081), 0.88),
}


def build_counter():
    vertices, faces, pigments = [], [], []

    def part(points, polygons, material):
        offset = len(vertices)
        vertices.extend(points)
        faces.extend(tuple(offset + index for index in face) for face in polygons)
        pigments.extend([material] * len(polygons))

    def box(at, size, paint):
        x, y, z = at
        a, b, c = (value / 2 for value in size)
        verts = [
            (x + a * sx, y + b * sy, z + c * sz)
            for sz in (-1, 1)
            for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))
        ]
        shell = [(3, 2, 1, 0), (4, 5, 6, 7)]
        shell.extend((s, (s + 1) % 4, (s + 1) % 4 + 4, s + 4) for s in range(4))
        part(verts, shell, paint)

    def profile(at, shape, paints, sides=10, cap=False):
        x, y, z = at
        rings = [
            [(x + radius * math.cos(2 * math.pi * i / sides),
              y + radius * math.sin(2 * math.pi * i / sides), z + height) for i in range(sides)]
            for radius, height in shape
        ]
        for lower, upper, paint in zip(rings[:-1], rings[1:], paints, strict=True):
            part(lower + upper, [
                (i, (i + 1) % sides, sides + (i + 1) % sides, sides + i) for i in range(sides)
            ], paint)
        if cap:
            part(rings[-1], [tuple(range(sides))], paints[-1])

    # Painted boards sit inside a wooden frame. The shopkeeper works on the +Y side.
    for x in (-12.7, 12.7):
        for y in (-4.0, 4.0):
            box((x, y, 4.4), (1.25, 1.15, 8.8), "walnut")
            box((x, y, 0.43), (1.55, 1.44, 0.86), "edge wood")
    box((0, -4.0, 4.90), (25.6, 0.8, 4.9), "indigo")
    box((0, 4.0, 6.5), (25.6, 0.85, 1.8), "edge wood")
    box((0, -4.4, 2.6), (25.8, 0.73, 0.74), "walnut")
    box((0, -4.4, 7.2), (25.8, 0.73, 0.74), "edge wood")
    box((0, -4.49, 7.73), (26.6, 0.55, 0.31), "brass")
    box((0, 0, 8.78), (29.6, 10.5, 1.0), "edge wood")
    box((0, 0, 9.38), (30.1, 10.8, 0.35), "walnut")
    for index in range(5):
        x = (index - 2) * 4.9
        box((x, -4.47, 4.96), (4.18, 0.20, 3.64), "glazed blue")
        part([(x, -4.59, 6.33), (x - 1.38, -4.59, 4.96), (x, -4.59, 3.59), (x + 1.38, -4.59, 4.96)],
             [(0, 1, 2, 3)], "brass")
        part([(x, -4.60, 5.68), (x - 0.73, -4.60, 4.96), (x, -4.60, 4.24), (x + 0.73, -4.60, 4.96)],
             [(0, 1, 2, 3)], "indigo")

    # Low open dishes show the measured goods rather than a row of identical pots.
    for x, y, r, spice in ((-9.0, -1.4, 2.45, "saffron"), (-3.65, -1.7, 2.34, "sumac"),
                           (1.54, -1.5, 2.17, "dried leaves")):
        profile((x, y, 9.55),
                [(r * .43, 0), (r * .72, .35), (r, 1.07), (r, 1.34), (r * .86, 1.34), (r * .68, .48)],
                ["dark brass", "clay", "brass", "brass", "dark brass"])
        profile((x, y, 9.55), [(r * .76, .83), (r * .61, 1.02), (.12, 1.69)], [spice, spice], cap=True)

    # Lidded jar, folded packet, and a small fabric runner.
    profile((7.0, 1.27, 9.55),
            [(1.66, 0), (2.0, .45), (2.17, 2.22), (1.67, 3.45), (1.38, 3.85),
             (1.6, 3.96), (.83, 4.19), (.18, 4.46)],
            ["clay", "clay", "clay", "indigo", "glazed blue", "brass", "dark brass"], cap=True)
    box((10.8, -1.23, 9.79), (4.1, 3.54, 0.44), "woven russet")
    box((10.75, -1.16, 10.09), (3.82, 3.11, 0.24), "flax")
    box((10.68, -1.16, 10.24), (0.31, 3.17, 0.12), "woven russet")
    box((-7.3, 3.15, 9.65), (11.4, 2.28, 0.16), "woven russet")
    for y in (2.2, 4.08):
        box((-7.3, y, 9.76), (11.4, 0.15, 0.10), "flax")

    mesh = bpy.data.meshes.new("Karamsar spice counter")
    mesh.from_pydata(vertices, [], faces)
    assert not mesh.validate(), "Invalid counter mesh"
    mesh.update()
    for name, (color, roughness) in PALETTE.items():
        mesh.materials.append(material(name, color, roughness))
    indices = {name: index for index, name in enumerate(PALETTE)}
    for face, paint in zip(mesh.polygons, pigments, strict=True):
        face.material_index = indices[paint]
    obj = bpy.data.objects.new("Karamsar spice counter", mesh)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    return obj


def material(name, color, roughness):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = (*color, 1)
    mat.use_nodes = True
    surface = mat.node_tree.nodes["Principled BSDF"]
    surface.inputs["Base Color"].default_value = (*color, 1)
    surface.inputs["Roughness"].default_value = roughness
    return mat


def export(output):
    filename = output / "karamsar-spice-counter.glb"
    bpy.ops.export_scene.gltf(filepath=str(filename), use_selection=True, export_format="GLB")
    data = filename.read_bytes()
    length = struct.unpack_from("<I", data, 12)[0]
    gltf = json.loads(data[20:20 + length])
    parts = gltf["meshes"][0]["primitives"]
    accessors = gltf["accessors"]
    faces = sum(accessors[part["indices"]]["count"] // 3 for part in parts)
    assert len(gltf["meshes"]) == 1 and not gltf.get("textures") and faces < 1250
    print(f"Spice counter: {faces} triangles, {len(parts)} materials, {len(data)} bytes")


def render(output):
    def aim(node, at):
        node.rotation_euler = (Vector(at) - node.location).to_track_quat("-Z", "Y").to_euler()

    def area(name, at, color, energy):
        light = bpy.data.lights.new(name, "AREA")
        light.color, light.energy, light.size = color, energy, 26
        node = bpy.data.objects.new(name, light)
        bpy.context.collection.objects.link(node)
        node.location = at
        aim(node, (0, 0, 5))

    scene = bpy.context.scene
    scene.world = bpy.data.worlds.new("Morning light")
    scene.world.use_nodes = True
    background = scene.world.node_tree.nodes["Background"]
    background.inputs[0].default_value = (0.26, 0.24, 0.20, 1)
    background.inputs[1].default_value = 0.31
    area("Gold window", (-22, -20, 36), (1.0, 0.89, 0.71), 14500)
    area("Cool bounce", (19, 12, 29), (0.73, 0.88, 1.0), 10700)
    lens = bpy.data.cameras.new("Counter camera")
    camera = bpy.data.objects.new("Counter camera", lens)
    bpy.context.collection.objects.link(camera)
    scene.camera = camera
    lens.type = "ORTHO"
    lens.ortho_scale = 36.5
    camera.location = (4, -47, 39)
    aim(camera, (0, 0, 5.7))
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 24
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 506
    scene.render.resolution_y = 375
    scene.render.film_transparent = True
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.filepath = str(output / "karamsar-spice-counter-render.png")
    bpy.ops.render.render(write_still=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    output = args.output.resolve()
    output.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    build_counter()
    export(output)
    render(output)


if __name__ == "__main__":
    main()
