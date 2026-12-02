"""Model a rack of wooden practice weapons for Hanmoe's training rooms."""

import argparse
from pathlib import Path
import sys

import bpy
from mathutils import Vector


COLORS = {
    "oak_shadow": "382d28",
    "oak": "644635",
    "oak_edge": "936a46",
    "birch": "c89c64",
    "birch_edge": "eac481",
    "hilt": "51342a",
    "indigo": "4b666e",
    "indigo_light": "799293",
    "iron": "596164",
    "cord": "bb694d",
    "brass": "be9258",
}
VERTICES, FACES, PAINT = [], [], []


def face(points, tone):
    start = len(VERTICES)
    VERTICES.extend(points)
    FACES.append(tuple(range(start, len(VERTICES))))
    PAINT.append(tone)


def timber(profile, tones):
    """Join four-sided timber sections. Each section gives centre X/Y, Z, width and depth."""
    rings = [
        [(x + sx * width / 2, y + sy * depth / 2, z)
         for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        for x, y, z, width, depth in profile
    ]
    face(tuple(reversed(rings[0])), tones[0])
    for lower, upper in zip(rings, rings[1:]):
        for side, tone in enumerate(tones[:4]):
            nxt = (side + 1) % 4
            face((lower[side], lower[nxt], upper[nxt], upper[side]), tone)
    face(rings[-1], tones[4])


def beam(x, y, z, width, depth, height, face_tone="oak"):
    timber(((x, y, z, width, depth), (x, y, z + height, width, depth)),
           (face_tone, "oak_shadow", "oak_shadow", "oak", "oak_edge"))


def sword(x, y, length, lean, wide, band):
    def centre(z):
        return x + z * lean, y + 0.12 * z

    def profile(*rows):
        return [(*centre(z), z, width, depth) for z, width, depth in rows]

    timber(profile((1.5, wide * .54, .77), (5, wide * .51, .64)),
           ("hilt", "oak_shadow", "hilt", "oak", "iron"))
    timber(profile((4.9, wide * 1.74, 1.02), (5.48, wide * 1.61, .98)),
           ("oak_edge", "hilt", "oak", "oak_edge", "birch"))
    timber(profile((5.48, wide, .66), (length - 2.5, wide * .81, .53),
                   (length - .42, wide * .64, .37), (length, wide * .37, .29)),
           ("birch", "oak_edge", "birch", "birch_edge", "birch_edge"))
    timber(profile((2.78, wide * .61, .83), (3.32, wide * .61, .83)),
           (band, "hilt", band, band, band))


def build():
    for x in (-10.1, 10.2):
        timber(((x, .2, 0, 4.8, 5.5), (x, .2, .47, 5, 5.7),
                (x, .2, 1.27, 4.51, 5.12)),
               ("oak_shadow", "hilt", "oak_shadow", "oak", "oak_edge"))
        timber(((x, 1.0, 1.07, 2.57, 2.75), (x, 1.46, 14, 2.39, 2.39),
                (x, 1.55, 14.85, 2.01, 2.0)),
               ("oak", "oak_shadow", "oak_shadow", "oak_edge", "oak_edge"))
        beam(x, .03, 6.8, .56, .24, .55, "brass")

    beam(.06, -.17, 1.24, 22, 3.3, 1.26)
    beam(.14, 1.25, 9.16, 20.88, 1.32, 1.24)
    beam(.02, 1.31, 12.07, 20.88, 1.22, 1.25)
    sword(-8.2, -2.06, 20.31, 0.105, 1.43, "indigo")
    sword(-3.9, -2.29, 17.39, 0.075, 1.52, "cord")
    sword(1.10, -2.34, 19.13, 0.048, 1.32, "indigo")
    sword(5.31, -2.19, 16.66, 0.027, 1.21, "oak_edge")

    # A washed cloth hangs from the far end with the uneven fold visible from the entrance.
    face(((6.60, .72, 13.37), (9.69, .72, 13.40), (9.87, -.9, 12.57), (6.42, -.9, 12.63)), "indigo_light")
    face(((6.42, -.9, 12.63), (8.29, -.99, 12.60), (8.49, -1.22, 8.56), (6.22, -1.04, 8.27)), "indigo")
    face(((8.29, -.99, 12.60), (9.87, -.9, 12.57), (9.56, -1.0, 8.37), (8.49, -1.22, 8.56)), "indigo_light")
    face(((6.22, -1.05, 8.27), (9.56, -1.01, 8.37), (9.57, -1.01, 8.76), (6.24, -1.05, 8.70)), "oak_edge")


def linear(value):
    return ((value / 255 + .055) / 1.055) ** 2.4 if value > 10 else value / 3294.6


def export_model(out):
    mesh = bpy.data.meshes.new("Hanmoe training rack")
    mesh.from_pydata(VERTICES, [], FACES)
    mesh.update()
    mesh.calc_loop_triangles()
    assert len(mesh.loop_triangles) < 420
    obj = bpy.data.objects.new("HanmoeTrainingRack", mesh)
    bpy.context.scene.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)

    cloth_and_grain = bpy.data.materials.new("Hanmoe stained birch and indigo")
    cloth_and_grain.use_nodes = True
    nodes = cloth_and_grain.node_tree.nodes
    shader = next(node for node in nodes if node.type == "BSDF_PRINCIPLED")
    shader.inputs["Roughness"].default_value = .85
    color = nodes.new("ShaderNodeVertexColor")
    color.layer_name = "Color"
    cloth_and_grain.node_tree.links.new(color.outputs["Color"], shader.inputs["Base Color"])
    mesh.materials.append(cloth_and_grain)
    layer = mesh.color_attributes.new(name="Color", type="FLOAT_COLOR", domain="CORNER")
    for polygon, name in zip(mesh.polygons, PAINT, strict=True):
        rgba = tuple(linear(v) for v in bytes.fromhex(COLORS[name])) + (1.0,)
        for loop in polygon.loop_indices:
            layer.data[loop].color = rgba
    bpy.ops.export_scene.gltf(filepath=str(out), export_format="GLB", use_selection=True,
                              export_cameras=False, export_lights=False)
    print(f"HANMOE_RACK {len(mesh.loop_triangles)} triangles, dimensions {tuple(obj.dimensions)}", flush=True)


def look_at(obj, target):
    obj.rotation_euler = (Vector(target) - obj.location).to_track_quat("-Z", "Y").to_euler()


def render(out):
    scene = bpy.context.scene
    scene.world = bpy.data.worlds.new("Courtyard shadow")
    scene.world.use_nodes = True
    scene.world.node_tree.nodes["Background"].inputs[0].default_value = (.25, .28, .35, 1)
    for xyz, color, energy in (((-13, -24, 34), (1, .83, .65), 7000),
                               ((18, 2, 24), (.65, .80, 1), 3550)):
        data = bpy.data.lights.new("Practice room light", "AREA")
        data.color, data.energy, data.size = color, energy, 17
        lamp = bpy.data.objects.new("Practice room light", data)
        scene.collection.objects.link(lamp)
        lamp.location = xyz
        look_at(lamp, (0, 0, 10))
    camera = bpy.data.objects.new("Room sprite", bpy.data.cameras.new("Room sprite"))
    scene.collection.objects.link(camera)
    camera.location = (7.0, -37, 28.9)
    look_at(camera, (0, 0, 10.6))
    camera.data.type, camera.data.ortho_scale, scene.camera = "ORTHO", 34, camera
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 24
    scene.cycles.seed = 7
    scene.render.threads_mode = "FIXED"
    scene.render.threads = 4
    scene.render.film_transparent = True
    scene.view_settings.view_transform = "Standard"
    scene.render.resolution_x, scene.render.resolution_y = 144, 132
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.filepath = str(out)
    bpy.ops.render.render(write_still=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, required=True)
    out = parser.parse_args(sys.argv[sys.argv.index("--") + 1:]).out.resolve()
    out.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    build()
    export_model(out / "hanmoe-training-rack.glb")
    render(out / "hanmoe-training-rack-render.png")


if __name__ == "__main__":
    main()
