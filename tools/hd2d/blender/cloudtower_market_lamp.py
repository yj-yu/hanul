"""Craft Cloudtower's hanging bronze and paper market lamp in Blender."""

import argparse
from math import cos, sin, tau
from pathlib import Path
import sys

import bpy
from mathutils import Vector


COLORS = {
    "iron": "403734",
    "iron_light": "695148",
    "verdigris": "5b7b72",
    "rim": "b17d50",
    "paper": "f9c777",
    "paper_side": "db8a4c",
    "paper_rib": "b46844",
    "cord": "864039",
    "binding": "cf985b",
}
VERTICES, FACES, PAINT = [], [], []


def face(points, tone):
    start = len(VERTICES)
    VERTICES.extend(points)
    FACES.append(tuple(range(start, len(VERTICES))))
    PAINT.append(tone)


def build():
    sides = 8
    centre_y = -2.85

    def ring(height, wide, deep):
        return [(wide * cos(tau * i / sides + tau / 16),
                 centre_y + deep * sin(tau * i / sides + tau / 16), height) for i in range(sides)]

    def loft(sections, top, sides_for_level):
        face(tuple(reversed(sections[0])), top)
        for index, (lower, upper) in enumerate(zip(sections, sections[1:])):
            for side in range(len(lower)):
                nxt = (side + 1) % len(lower)
                face((lower[side], lower[nxt], upper[nxt], upper[side]), sides_for_level(index, side))
        face(sections[-1], top)

    profiles = [
        (9.0, 1.77, 1.53), (9.45, 2.60, 2.13), (10.05, 2.73, 2.23),
        (12.2, 3.15, 2.62), (15.05, 3.12, 2.60), (16.76, 2.63, 2.20),
        (17.13, 2.63, 2.19), (17.45, 1.62, 1.35),
    ]
    lantern = [ring(*level) for level in profiles]
    loft(lantern, "iron", lambda level, side:
         ("iron_light", "rim", "paper", "paper", "paper", "rim", "verdigris")[level]
         if not (2 <= level <= 4 and side < 4) else "paper_side")

    for index in range(sides):
        for low, high in ((2, 3), (3, 4), (4, 5)):
            x, y, z = lantern[low][index]
            xx, yy, zz = lantern[high][index]
            # A split bronze rib reads as one dark stripe at the sprite's native resolution.
            a = Vector((x, y - centre_y)).normalized()
            dx, dy = -a.y * .125, a.x * .125
            push_x, push_y = a.x * .085, a.y * .085
            face(((x - dx + push_x, y - dy + push_y, z), (x + dx + push_x, y + dy + push_y, z),
                  (xx + dx + push_x, yy + dy + push_y, zz), (xx - dx + push_x, yy - dy + push_y, zz)),
                 "paper_rib")

    def box(x, y, z, w, d, h, tone):
        corners = ((-1, -1), (1, -1), (1, 1), (-1, 1))
        low = [(x + a * w * .5, y + b * d * .5, z) for a, b in corners]
        high = [(xx, yy, z + h) for xx, yy, _ in low]
        loft((low, high), tone, lambda _level, side: tone if side != 1 else "iron")

    box(0, .72, 15.3, 3.10, .67, 8.23, "iron")
    box(0, -.98, 22.47, 1.25, 3.70, 1.01, "verdigris")
    box(0, centre_y, 17.35, .59, .63, 5.61, "iron_light")
    box(0, centre_y, 8.10, 1.04, .84, .97, "rim")
    box(-.06, centre_y, 5.90, .64, .51, 2.24, "cord")
    box(-.06, centre_y, 6.57, .77, .56, .24, "binding")


def linear(value):
    return ((value / 255.0 + .055) / 1.055) ** 2.4 if value > 10 else value / 3294.6


def export_model(path):
    mesh = bpy.data.meshes.new("Cloudtower market lamp")
    mesh.from_pydata(VERTICES, [], FACES)
    mesh.update()
    mesh.calc_loop_triangles()
    assert len(mesh.loop_triangles) < 280
    obj = bpy.data.objects.new("CloudtowerMarketLantern", mesh)
    bpy.context.scene.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)

    material = bpy.data.materials.new("Fog bronze and warm paper")
    material.use_nodes = True
    mesh.materials.append(material)
    nodes, links = material.node_tree.nodes, material.node_tree.links
    shader = next(node for node in nodes if node.type == "BSDF_PRINCIPLED")
    shader.inputs["Roughness"].default_value = .89
    color = nodes.new("ShaderNodeVertexColor")
    color.layer_name = "Color"
    links.new(color.outputs["Color"], shader.inputs["Base Color"])
    # The amber half of the strip glows. The bracket and wire use the unlit half.
    pixels = bpy.data.images.new("Cloudtower amber emission", width=4, height=4, alpha=False)
    pixels.pixels[:] = [component for _ in range(4) for pixel in
                        ((0, 0, 0, 1), (0, 0, 0, 1), (.57, .25, .066, 1), (.57, .25, .066, 1))
                        for component in pixel]
    pixels.pack()
    glow = nodes.new("ShaderNodeTexImage")
    glow.image, glow.interpolation = pixels, "Closest"
    links.new(glow.outputs["Color"], shader.inputs["Emission Color"])
    shader.inputs["Emission Strength"].default_value = .52

    colors = mesh.color_attributes.new(name="Color", type="FLOAT_COLOR", domain="CORNER")
    uv = mesh.uv_layers.new(name="Lamp")
    for polygon, tone in zip(mesh.polygons, PAINT, strict=True):
        rgba = tuple(linear(channel) for channel in bytes.fromhex(COLORS[tone])) + (1.0,)
        for loop in polygon.loop_indices:
            colors.data[loop].color = rgba
            uv.data[loop].uv = (.75 if tone in ("paper", "paper_side") else .22, .5)
    bpy.ops.export_scene.gltf(filepath=str(path), export_format="GLB", use_selection=True,
                              export_cameras=False, export_lights=False)
    print(f"CLOUDTOWER_LAMP {len(mesh.loop_triangles)} triangles; {tuple(obj.dimensions)}", flush=True)


def point_at(obj, target):
    obj.rotation_euler = (Vector(target) - obj.location).to_track_quat("-Z", "Y").to_euler()


def render(path):
    scene = bpy.context.scene
    scene.world = bpy.data.worlds.new("Twilight market")
    scene.world.use_nodes = True
    scene.world.node_tree.nodes["Background"].inputs[0].default_value = (.19, .24, .32, 1)
    data = bpy.data.lights.new("Warm paper", "AREA")
    data.energy, data.color, data.size = 1650, (1, .81, .62), 11
    light = bpy.data.objects.new("Warm paper", data)
    scene.collection.objects.link(light)
    light.location = (-8, -16, 24)
    point_at(light, (0, -2, 13))
    cam = bpy.data.objects.new("Pixel framing", bpy.data.cameras.new("Pixel framing"))
    scene.collection.objects.link(cam)
    cam.location = (6, -32, 23)
    point_at(cam, (0, -.9, 11.6))
    cam.data.type, cam.data.ortho_scale, scene.camera = "ORTHO", 28, cam
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 24
    scene.cycles.seed = 6
    scene.render.threads_mode = "FIXED"
    scene.render.threads = 4
    scene.render.film_transparent = True
    scene.view_settings.view_transform = "Standard"
    scene.render.resolution_x, scene.render.resolution_y = 144, 144
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.filepath = str(path)
    bpy.ops.render.render(write_still=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, required=True)
    out = parser.parse_args(sys.argv[sys.argv.index("--") + 1:]).out.resolve()
    out.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    build()
    export_model(out / "cloudtower-market-lamp.glb")
    render(out / "cloudtower-market-lamp-render.png")


if __name__ == "__main__":
    main()
