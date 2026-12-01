"""Run with blender --background --factory-startup --python render_forge_sprite.py -- <output dir>."""

import argparse
from pathlib import Path
import sys

import bpy
from mathutils import Vector


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("output", type=Path, help="Folder containing volcanopeak-forge.glb")
args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
OUTPUT = args.output.resolve()


def aim(obj, target):
    obj.rotation_euler = (Vector(target) - obj.location).to_track_quat("-Z", "Y").to_euler()


def area(name, location, target, color, power, size):
    light = bpy.data.lights.new(name, "AREA")
    light.energy, light.color, light.size = power, color, size
    lamp = bpy.data.objects.new(name, light)
    bpy.context.collection.objects.link(lamp)
    lamp.location = location
    aim(lamp, target)


bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=str(OUTPUT / "volcanopeak-forge.glb"))
# Give the same ember faces enough contrast to survive the 26 px footprint.
for paint in bpy.data.materials:
    if paint.use_nodes and "ember" in paint.name.lower():
        shader = paint.node_tree.nodes.get("Principled BSDF")
        if shader is not None:
            shader.inputs["Emission Strength"].default_value *= 2.25
scene = bpy.context.scene
world = bpy.data.worlds.new("Ash ambient")
scene.world = world
world.use_nodes = True
world.node_tree.nodes["Background"].inputs[0].default_value = (0.19, 0.18, 0.16, 1.0)
world.node_tree.nodes["Background"].inputs[1].default_value = 0.46
area("Fireside key", (-14, -17, 26), (0, 0, 6), (1, 0.84, 0.70), 10000, 18)
area("Cool rim", (17, 6, 20), (0, 0, 6), (0.77, 0.81, 1), 7500, 15)
area("Basin glow", (-2.35, -0.6, 9.7), (-2.35, 0.6, 7), (1, 0.31, 0.064), 110, 4)

camera = bpy.data.objects.new("Forge sprite", bpy.data.cameras.new("Forge sprite"))
bpy.context.collection.objects.link(camera)
camera.location = (5.0, -42, 37)
aim(camera, (0, 0, 6))
camera.data.type, camera.data.ortho_scale = "ORTHO", 26
scene.camera = camera
scene.render.engine = "CYCLES"
scene.cycles.samples = 24
scene.cycles.use_denoising = True
scene.render.film_transparent = True
scene.render.resolution_x, scene.render.resolution_y = 416, 352
scene.render.resolution_percentage = 100
scene.render.image_settings.color_mode = "RGBA"
scene.render.filepath = str(OUTPUT / "volcanopeak-forge-sprite-render.png")
bpy.ops.render.render(write_still=True)
