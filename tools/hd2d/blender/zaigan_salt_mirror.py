"""Build the original salt crust, shallow basin, stakes and hand sledge at Zaigan."""

import argparse
import math
from pathlib import Path
import random
import sys

import bpy


PALETTE = {
    "earth": "ab896a",
    "stain": "c6a07e",
    "salt": "dfd8bf",
    "salt_shadow": "c6bdab",
    "lip": "eee6cc",
    "seep": "97b6aa",
    "water": "81baba",
    "wood": "654c37",
    "wood_lit": "a37e59",
    "linen": "c6ded5",
    "linen_edge": "85a8a3",
    "sack": "b19877",
}


def linear_srgb(name):
    rgb = bytes.fromhex(PALETTE[name])
    return tuple(((value / 255 + 0.055) / 1.055) ** 2.4 if value > 10 else value / 3294.6 for value in rgb)


class Basin:
    def __init__(self):
        self.vertices = []
        self.faces = []
        self.paint = []

    def face(self, points, tone, water=0.0):
        start = len(self.vertices)
        self.vertices.extend(points)
        self.faces.append(tuple(range(start, len(self.vertices))))
        self.paint.append((linear_srgb(tone), water))

    def salt_pan(self):
        # Positive Y in Blender is toward the far shore in game. The near edge meets the site's path.
        sides = 28
        rng = random.Random(28037)
        outline = []
        for i in range(sides):
            theta = math.tau * i / sides
            radius = 1 + 0.15 * math.sin(3 * theta + 0.7) + 0.09 * math.sin(5 * theta + 1.1) + rng.uniform(-0.047, 0.047)
            outline.append((radius * math.cos(theta), radius * math.sin(theta), rng.uniform(-0.16, 0.23)))

        layers = [
            (1.04, -0.80, "earth"),
            (0.97, 0.34, "stain"),
            (0.87, 0.65, "salt_shadow"),
            (0.77, 0.76, "salt"),
            (0.72, 0.62, "lip"),
            (0.67, 0.42, "seep"),
        ]
        rings = []
        for index, (scale, height, _) in enumerate(layers):
            contour = []
            for i, (x, y, waviness) in enumerate(outline):
                irregularity = 0.037 * math.sin(i * 1.37 + index * 0.61) if index in (1, 2, 3, 4) else 0
                contour.append((x * 24 * (scale + irregularity), 14 + y * 14.8 * (scale + irregularity),
                                height + (waviness if index < 4 else 0)))
            rings.append(contour)
        for ring, (outer, inner) in enumerate(zip(rings, rings[1:])):
            tone = layers[ring][2]
            for i in range(sides):
                j = (i + 1) % sides
                coat = "salt" if ring in (1, 2, 3) and rng.randrange(4) == 0 else tone
                self.face((outer[i], outer[j], inner[j], inner[i]), coat, water=0.22 if ring == 4 else 0.0)

        for i in range(sides):
            j = (i + 1) % sides
            self.face(((0, 14, 0.42), rings[-1][i], rings[-1][j]), "water", water=1.0)

        for x, y, width, depth, angle in ((-22, 4.0, 3.1, 1.4, -0.2), (-25.1, 8.2, 2.6, 0.8, 0.6),
                                            (23.6, 7.1, 3.6, 1.2, 0.25), (20.3, 24.6, 2.8, 1.4, 0.8),
                                            (10.4, 30.1, 3.0, 1.8, -0.6), (-11.1, 1.5, 2.2, 0.7, 0.1)):
            r = random.Random(round((x + 31) * 100))
            points = []
            for i in range(7):
                theta = i * math.tau / 7
                a, b = math.cos(theta) * width * r.uniform(0.73, 1), math.sin(theta) * depth * r.uniform(0.71, 1)
                points.append((x + a * math.cos(angle) - b * math.sin(angle),
                               y + a * math.sin(angle) + b * math.cos(angle), 0.09 + 0.08 * r.random()))
            self.face(points, "stain")
            cx, cy = x + width * 0.16, y - depth * 0.04
            smaller = [(cx + (a - cx) * 0.72, cy + (b - cy) * 0.69, z + 0.09) for a, b, z in points]
            self.face(smaller, "salt_shadow")

    def plank(self, x, y, z, length, width, height, angle=0.0):
        ca, sa = math.cos(angle), math.sin(angle)
        corners = [((a * length * ca - b * width * sa) * 0.5 + x,
                    (a * length * sa + b * width * ca) * 0.5 + y)
                   for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        bottom = [(a, b, z) for a, b in corners]
        top = [(a, b, z + height) for a, b in corners]
        for i in range(4):
            j = (i + 1) % 4
            self.face((bottom[i], bottom[j], top[j], top[i]), "wood")
        self.face(top, "wood_lit")

    def marker(self, x, y, height, lean):
        bottom = [(x + a * 0.48, y + b * 0.43, 0.53) for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        top = [(x + lean + a * 0.31, y + b * 0.32, height) for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        for i in range(4):
            j = (i + 1) % 4
            self.face((bottom[i], bottom[j], top[j], top[i]), "wood_lit" if i == 0 else "wood")
        self.face(top, "wood_lit")
        self.face(((x + lean, y, height - 0.5), (x + lean + 2.1, y + 0.32, height - 0.82),
                   (x + lean + 1.85, y + 0.38, height - 1.73), (x + lean, y, height - 1.53)), "linen")
        self.face(((x + lean, y + 0.02, height - 1.53), (x + lean + 1.85, y + 0.38, height - 1.73),
                   (x + lean + 1.67, y + 0.36, height - 2.06), (x + lean, y + 0.02, height - 1.81)), "linen_edge")

    def sack(self, x, y, z, width):
        ring = [(x + math.cos(i * math.tau / 7) * width, y + math.sin(i * math.tau / 7) * width * 0.69, z)
                for i in range(7)]
        top = [(x + (a - x) * 0.64, y + (b - y) * 0.67, z + width * 0.90) for a, b, _ in ring]
        for i in range(7):
            j = (i + 1) % 7
            self.face((ring[i], ring[j], top[j], top[i]), "stain" if i % 4 == 0 else "sack")
        self.face(top, "salt")

    def furnish(self):
        for x, y, height, lean in ((-15.2, 6.6, 4.9, 0.34), (-14.8, 23, 4.2, -0.32),
                                   (10.9, 23.1, 5.1, 0.43), (18.5, 10.4, 3.8, -0.47)):
            self.marker(x, y, height, lean)

        for y in (4.64, 6.22):
            self.plank(12.2, y, 0.73, 6.8, 0.31, 0.63, angle=0.15)
        for i in range(5):
            self.plank(9.96 + i * 1.02, 5.41 + i * 0.09, 1.31, 2.64, 0.85, 0.28, angle=1.68)
        self.sack(11.6, 5.48, 1.59, 1.38)
        self.sack(13.43, 5.6, 1.59, 1.08)
        self.sack(-12.4, 3.8, 0.43, 0.68)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--blend", type=Path)
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    bpy.ops.wm.read_factory_settings(use_empty=True)

    basin = Basin()
    basin.salt_pan()
    basin.furnish()
    mesh = bpy.data.meshes.new("Zaigan salt crust and sledge")
    mesh.from_pydata(basin.vertices, [], basin.faces)
    mesh.update()
    obj = bpy.data.objects.new("Zaigan Salt Mirror", mesh)
    bpy.context.scene.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)

    color = mesh.color_attributes.new(name="Salt", type="FLOAT_COLOR", domain="CORNER")
    brine = mesh.uv_layers.new(name="Brine")
    for polygon, (paint, water) in zip(mesh.polygons, basin.paint, strict=True):
        for index in polygon.loop_indices:
            color.data[index].color = (*paint, 1.0)
            brine.data[index].uv = (water, 0.5)

    material = bpy.data.materials.new("Salt and sky")
    material.use_nodes = True
    material.use_backface_culling = False
    bsdf = next(node for node in material.node_tree.nodes if node.type == "BSDF_PRINCIPLED")
    vertex = material.node_tree.nodes.new("ShaderNodeVertexColor")
    vertex.layer_name = color.name
    material.node_tree.links.new(vertex.outputs["Color"], bsdf.inputs["Base Color"])
    mesh.materials.append(material)

    if args.blend:
        args.blend.parent.mkdir(parents=True, exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=str(args.blend.resolve()))
    args.out.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.export_scene.gltf(filepath=str(args.out.resolve()), export_format="GLB", use_selection=True,
                              export_cameras=False, export_lights=False, export_yup=True)
    mesh.calc_loop_triangles()
    print("ZAIGAN_SALT_MIRROR", len(mesh.loop_triangles), obj.dimensions[:])


if __name__ == "__main__":
    main()
