"""Build the traveller's original roadside bedroll, mat and field satchel."""

import argparse
from math import cos, pi, sin
from pathlib import Path
import sys

import bpy
from mathutils import Vector


PALETTE = {
    "edge": "564136",
    "straw": "a88a59",
    "seam": "d3ad71",
    "indigo_dark": "333847",
    "indigo": "465d6d",
    "indigo_lit": "6f97a3",
    "wool": "a88c64",
    "leather": "684536",
    "leather_lit": "ad7550",
    "strap": "412d29",
    "brass": "c19a60",
}


def srgb_to_linear(component):
    return ((component / 255 + 0.055) / 1.055) ** 2.4 if component > 10 else component / 3294.6


class Kit:
    def __init__(self):
        self.vertices = []
        self.faces = []
        self.paint = []

    def face(self, points, color):
        first = len(self.vertices)
        self.vertices.extend(points)
        self.faces.append(tuple(range(first, len(self.vertices))))
        self.paint.append(color)

    def section(self, rings, sides, cap):
        for lower, upper in zip(rings, rings[1:]):
            for index in range(len(lower)):
                following = (index + 1) % len(lower)
                self.face((lower[index], lower[following], upper[following], upper[index]), sides[index])
        if cap is not None:
            self.face(rings[-1], cap)

    def pouch(self, x, y, low, high, width, length, tones):
        corners = ((-0.76, -1), (0.76, -1), (1, -0.76), (1, 0.76),
                   (0.76, 1), (-0.76, 1), (-1, 0.76), (-1, -0.76))
        rings = []
        for z, squeeze, shift in ((low, .81, 0), (low + (high - low) * .40, 1, 0),
                                  (high, .76, .32)):
            rings.append([(x + a * width * squeeze / 2, y + shift + b * length * squeeze / 2, z)
                          for a, b in corners])
        self.section(rings, [tones[0]] * 3 + [tones[1]] * 5, tones[1])

    def roll(self, x, y, end, radius):
        return [(x, y + radius * cos(step * pi / 5), end + radius * .91 * sin(step * pi / 5))
                for step in range(10)]

    def bedroll(self):
        centre_y, centre_z = 2.6, 2.15

        def rings(profile):
            return [self.roll(x, centre_y, centre_z, radius) for x, radius in profile]

        cover = rings(((-8.3, 1.55), (-7.7, 1.92), (3.35, 1.76), (4.1, 1.51)))
        self.face(tuple(reversed(cover[0])), "indigo_dark")
        panels = ["indigo_lit"] * 4 + ["indigo"] * 3 + ["indigo_dark"] * 3
        self.section(cover, panels, "indigo_dark")
        for x, radius in ((-6.62, 2.03), (1.98, 1.93)):
            self.section(rings(((x - .48, radius), (x + .48, radius))), ["strap"] * 10, None)
        for x, radius, color in ((4.12, 1.31, "wool"), (4.15, .79, "indigo"), (4.18, .41, "wool")):
            self.face(self.roll(x, centre_y, centre_z, radius), color)

    def model(self):
        # The fringed mat sits low to the ground; the gap at the front keeps the silhouette readable.
        border = [(-8.7, -4.4, .07), (7.55, -5.0, .12), (7.2, 4.85, .17), (-8.9, 5.05, .1)]
        top = [(-8.35, -4.1, .37), (7.22, -4.62, .38), (6.88, 4.55, .38), (-8.58, 4.7, .36)]
        self.section((border, top), ["edge", "edge", "seam", "edge"], "straw")
        for x in (-7.35, -5.8, -4.2, -2.8, -1.3, .35, 1.82, 3.2, 4.65, 6.2):
            y = -4.5 - .038 * (x + 2)
            self.face(((x, y - .51, .16), (x + .44, y - .61, .20),
                       (x + .47, y + .52, .4), (x, y + .54, .4)), "seam")
        self.face(((-7.89, -2.93, .405), (6.75, -3.53, .411),
                   (6.68, -2.82, .414), (-7.94, -2.22, .408)), "edge")
        self.bedroll()
        self.pouch(4.95, -.94, .34, 4.45, 5.2, 3.93, ("leather", "leather_lit"))
        self.pouch(4.88, -.20, 3.33, 4.67, 4.9, 2.36, ("strap", "leather_lit"))
        self.face(((4.49, -2.94, 1.60), (5.38, -2.94, 1.60),
                   (5.32, -2.67, 3.53), (4.45, -2.67, 3.53)), "strap")
        self.face(((4.42, -2.90, 2.29), (5.43, -2.90, 2.29),
                   (5.41, -2.83, 2.94), (4.42, -2.83, 2.94)), "brass")

    def export(self, out):
        self.model()
        mesh = bpy.data.meshes.new("Bedding")
        mesh.from_pydata(self.vertices, [], self.faces)
        mesh.update()
        obj = bpy.data.objects.new("RoadsideBedding", mesh)
        bpy.context.scene.collection.objects.link(obj)
        bpy.context.view_layer.objects.active = obj
        obj.select_set(True)

        coat = bpy.data.materials.new("Indigo, straw and copper")
        coat.use_nodes = True
        nodes = coat.node_tree.nodes
        shader = next(node for node in nodes if node.type == "BSDF_PRINCIPLED")
        shader.inputs["Roughness"].default_value = .92
        color = nodes.new("ShaderNodeVertexColor")
        color.layer_name = "Color"
        coat.node_tree.links.new(color.outputs["Color"], shader.inputs["Base Color"])
        mesh.materials.append(coat)
        colors = mesh.color_attributes.new(name="Color", type="FLOAT_COLOR", domain="CORNER")
        for polygon, name in zip(mesh.polygons, self.paint, strict=True):
            rgba = tuple(srgb_to_linear(component) for component in bytes.fromhex(PALETTE[name])) + (1,)
            for loop in polygon.loop_indices:
                colors.data[loop].color = rgba

        mesh.calc_loop_triangles()
        assert len(mesh.loop_triangles) < 270 and obj.dimensions.z < 5.0
        bpy.ops.export_scene.gltf(filepath=str(out), export_format="GLB", use_selection=True,
                                  export_cameras=False, export_lights=False)
        print(f"TRAIL_BEDDING {len(mesh.loop_triangles)} triangles, dimensions {tuple(obj.dimensions)}", flush=True)


def point_at(obj, target):
    obj.rotation_euler = (Vector(target) - obj.location).to_track_quat("-Z", "Y").to_euler()


def render_sprite(out):
    scene = bpy.context.scene
    scene.world = bpy.data.worlds.new("Traillight")
    scene.world.use_nodes = True
    scene.world.node_tree.nodes["Background"].inputs[0].default_value = (.35, .40, .53, 1)
    for xyz, rgb, energy in (((-10, -13, 21), (1, .83, .66), 3100),
                             ((7, 8, 16), (.64, .76, 1), 1350)):
        data = bpy.data.lights.new("Cloth light", "AREA")
        data.color, data.energy, data.size = rgb, energy, 12
        lamp = bpy.data.objects.new("Cloth light", data)
        scene.collection.objects.link(lamp)
        lamp.location = xyz
        point_at(lamp, (0, 0, 0))
    camera = bpy.data.objects.new("Pixel camera", bpy.data.cameras.new("Pixel camera"))
    scene.collection.objects.link(camera)
    camera.location = (8, -27, 28)
    point_at(camera, (0, 0, 2.9))
    camera.data.type, camera.data.ortho_scale, scene.camera = "ORTHO", 31, camera
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 24
    scene.cycles.seed = 12
    scene.render.threads_mode = "FIXED"
    scene.render.threads = 4
    scene.render.film_transparent = True
    scene.view_settings.view_transform = "Standard"
    scene.render.resolution_percentage = 100
    scene.render.resolution_x, scene.render.resolution_y = 36, 26
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.filepath = str(out)
    bpy.ops.render.render(write_still=True)
    # Blender writes the renderer's wall time and date into PNG text chunks.
    # Keep the original color and pixel chunks so repeated bakes produce the same asset.
    png = out.read_bytes()
    clean = bytearray(png[:8])
    start = 8
    while start < len(png):
        length = int.from_bytes(png[start:start + 4], "big")
        end = start + 12 + length
        if png[start + 4:start + 8] not in (b"tEXt", b"zTXt", b"iTXt"):
            clean.extend(png[start:end])
        start = end
    out.write_bytes(clean)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", required=True, type=Path)
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    out = args.out.resolve()
    out.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    Kit().export(out / "trail-bedding.glb")
    render_sprite(out / "trail-bedding.png")


if __name__ == "__main__":
    main()
