"""Bake a transparent orthographic sprite from the original Old Tower masonry."""
import argparse
from pathlib import Path
import sys

import bpy
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
from old_tower_ledge import build


def aim(obj, point):
    obj.rotation_euler = (Vector(point) - obj.location).to_track_quat("-Z", "Y").to_euler()


def light(name, position, energy, color, radius):
    data = bpy.data.lights.new(name, type="AREA")
    data.energy = energy
    data.color = color
    data.size = radius
    node = bpy.data.objects.new(name, data)
    bpy.context.collection.objects.link(node)
    node.location = position
    aim(node, (0, 6, 12))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", required=True, type=Path)
    out = parser.parse_args(sys.argv[sys.argv.index("--") + 1:]).out.resolve()
    out.parent.mkdir(parents=True, exist_ok=True)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    build()
    scene = bpy.context.scene
    scene.world = bpy.data.worlds.new("Tower ambient")
    scene.world.use_nodes = True
    sky = next(node for node in scene.world.node_tree.nodes if node.type == "BACKGROUND")
    sky.inputs["Color"].default_value = (.36, .47, .54, 1)
    sky.inputs["Strength"].default_value = .52
    light("Warm grazing daylight", (-42, -34, 59), 51500, (1, .88, .72), 26)
    light("Blue hillside bounce", (42, 14, 43), 20200, (.74, .90, 1), 30)

    lens = bpy.data.cameras.new("Flat field camera")
    camera = bpy.data.objects.new(lens.name, lens)
    bpy.context.collection.objects.link(camera)
    camera.location = (16, -47, 46)
    aim(camera, (0, 4.4, 14))
    lens.type = "ORTHO"
    lens.ortho_scale = 54
    scene.camera = camera

    scene.render.engine = "CYCLES"
    scene.cycles.samples = 16
    scene.cycles.use_denoising = True
    scene.view_settings.view_transform = "Standard"
    scene.render.film_transparent = True
    scene.render.resolution_x = 320
    scene.render.resolution_y = 320
    scene.render.resolution_percentage = 100
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.filepath = str(out)
    bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    main()
