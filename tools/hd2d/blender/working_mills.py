"""Build the original outdoor tidewheel and windmill for Hanul with Blender 5.3.

Run: blender --background --factory-startup --python working_mills.py -- <output directory>
The Blender -Y face becomes the Godot +Z face. Each rotor is local to its axle.
"""
import argparse
from math import cos, pi, sin
from pathlib import Path
import sys

import bpy
from mathutils import Euler, Vector


PALETTE = {
    "Wet cedar": (0.17, 0.091, 0.044),
    "Cedar end grain": (0.27, 0.159, 0.084),
    "Dry cedar": (0.31, 0.188, 0.098),
    "Weathered oak": (0.22, 0.141, 0.087),
    "Garden stone": (0.25, 0.26, 0.21),
    "Clay": (0.31, 0.137, 0.074),
    "Iron": (0.11, 0.123, 0.119),
    "Mill race water": (0.06, 0.22, 0.18),
    "Old plaster": (0.52, 0.47, 0.35),
    "Linen": (0.64, 0.55, 0.37),
}


class Woodwork:
    def __init__(self):
        self.points = []
        self.faces = []
        self.slots = []

    def part(self, points, faces, finish):
        offset = len(self.points)
        self.points.extend(points)
        self.faces.extend(tuple(offset + i for i in face) for face in faces)
        self.slots.extend([finish] * len(faces))

    def box(self, at, size, finish, tilt=(0, 0, 0)):
        turn = Euler(tilt).to_matrix()
        points = [tuple(Vector(at) + turn @ Vector((x * size[0] / 2, y * size[1] / 2, z * size[2] / 2)))
                  for z in (-1, 1) for x, y in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        self.part(points, ((3, 2, 1, 0), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5),
                           (2, 3, 7, 6), (3, 0, 4, 7)), finish)

    def round_stack(self, ring_sizes, edges, finish, at=(0, 0, 0)):
        points = [(at[0] + radius * cos(i * 2 * pi / edges), at[1] + radius * sin(i * 2 * pi / edges), at[2] + height)
                  for height, radius in ring_sizes for i in range(edges)]
        last = len(points) - edges
        faces = [tuple(range(edges - 1, -1, -1)), tuple(range(last, last + edges))]
        faces.extend((j + i, j + (i + 1) % edges, j + edges + (i + 1) % edges, j + edges + i)
                     for j in range(0, last, edges) for i in range(edges))
        self.part(points, faces, finish)

    def rim(self, inner, outer, depth, at_y, finish, segments=20):
        points = [(radius * cos(i * 2 * pi / segments), y, radius * sin(i * 2 * pi / segments))
                  for y in (at_y - depth / 2, at_y + depth / 2)
                  for radius in (inner, outer) for i in range(segments)]
        faces = []
        for i in range(segments):
            j = (i + 1) % segments
            faces.extend(((i, j, j + segments, i + segments), (i + 2 * segments, i + 3 * segments, j + 3 * segments, j + 2 * segments),
                          (i + segments, j + segments, j + 3 * segments, i + 3 * segments),
                          (j, i, i + 2 * segments, j + 2 * segments)))
        self.part(points, faces, finish)

    def object(self, name):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(self.points, [], self.faces)
        mesh.validate()
        mesh.update()
        materials = list(dict.fromkeys(self.slots))
        for finish in materials:
            material = bpy.data.materials.get(finish)
            if material is None:
                material = bpy.data.materials.new(finish)
                material.diffuse_color = (*PALETTE[finish], 1)
                material.use_nodes = True
                surface = next(node for node in material.node_tree.nodes if node.type == "BSDF_PRINCIPLED")
                surface.inputs["Base Color"].default_value = (*PALETTE[finish], 1)
                surface.inputs["Roughness"].default_value = 0.94
            mesh.materials.append(material)
        for poly, finish in zip(mesh.polygons, self.slots):
            poly.material_index = materials.index(finish)
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        return obj


def tidewheel():
    stand, rotor = Woodwork(), Woodwork()
    stand.box((-3.5, 0, 0.6), (16.5, 11, 1.2), "Garden stone")
    for side in (-1, 1):
        for x in (-10.3, 0.4):
            stand.box((x, side * 4.1, 4.8), (1.18, 1.2, 8.6), "Weathered oak")
        stand.box((-4.9, side * 4.15, 8.7), (13.2, 1.05, 1.15), "Dry cedar")
        for panel in range(8):
            x = -10.7 + panel * 1.7
            stand.box((x, side * 2.80, 10.0), (1.66, 7.3, 0.56),
                      "Dry cedar" if panel % 3 == 1 else "Clay", (-side * 0.39, 0, 0))
    for i in range(7):
        stand.box((-10.2 + i * 1.57, 4.25, 5.15), (1.48, 0.54, 6.3), "Dry cedar" if i % 3 else "Cedar end grain")
    stand.box((7.2, -3.75, 6.4), (11.9, 0.85, 0.88), "Weathered oak")
    # A short raised race feeds the wheel without pushing the model onto the navigable channel.
    stand.box((11.13, -3.75, 12.16), (8.15, 2.46, 0.45), "Wet cedar", (0, -0.072, 0))
    stand.box((11.13, -3.75, 12.43), (7.65, 1.64, 0.12), "Mill race water", (0, -0.072, 0))
    for y in (-2.71, -4.79):
        stand.box((11.06, y, 12.52), (8.0, 0.37, 0.72), "Cedar end grain", (0, -0.072, 0))
        stand.box((14.65, y, 6.24), (0.75, 0.76, 12.48), "Weathered oak")
    for side in (-1, 1):
        stand.box((7.3 + side * 4.15, -2.95, 3.75), (0.98, 1.25, 6.8), "Wet cedar", (0, side * 0.22, 0))
        rotor.rim(4.42, 5.48, 0.73, side * 1.31, "Wet cedar")
        rotor.rim(5.19, 5.5, 0.29, side * 1.75, "Cedar end grain")
    for i in range(14):
        angle = i * 2 * pi / 14
        if i % 2 == 0:
            rotor.box((2.73 * sin(angle), 0, 2.73 * cos(angle)), (0.59, 1.28, 4.83), "Weathered oak", (0, angle, 0))
        rotor.box((5.02 * sin(angle), 0, 5.02 * cos(angle)), (2.21, 3.64, 0.64),
                  "Cedar end grain" if i % 3 else "Weathered oak", (0, angle + 0.16, 0))
    rotor.box((0, 0, 0), (1.62, 4.65, 1.62), "Iron")
    return stand.object("TideMill"), rotor.object("Rotor"), (7.3, -3.75, 6.4)


def windmill():
    stand, rotor = Woodwork(), Woodwork()
    stand.round_stack(((0, 7.4), (1.5, 7.3), (2.9, 6.74)), 8, "Garden stone")
    stand.round_stack(((2.8, 6.53), (7.7, 5.83), (13.9, 4.87)), 8, "Old plaster")
    stand.round_stack(((13.4, 5.2), (14.05, 5.74), (15, 5.68), (19.65, 0.52)), 10, "Clay")
    stand.round_stack(((18.95, 0.74), (20.5, 0.37)), 8, "Weathered oak")
    stand.box((0, -6.03, 3.65), (3.16, 0.71, 6.0), "Weathered oak")
    for side in (-1, 1):
        stand.box((side * 1.63, -6.25, 3.7), (0.45, 0.4, 6.3), "Dry cedar")
    stand.box((0, -6.32, 6.63), (3.7, 0.47, 0.67), "Dry cedar")
    stand.box((0, -6.25, 11.8), (2.43, 3.18, 2.18), "Weathered oak")
    for i in range(4):
        angle = pi / 9 + i * pi / 2
        for tangential in (-0.92, 0.72):
            rotor.box((3.85 * sin(angle) + tangential * cos(angle), 0, 3.85 * cos(angle) - tangential * sin(angle)),
                      (0.39, 0.62, 7.0), "Dry cedar", (0, angle, 0))
        for panel in range(4):
            r = 3.4 + panel * 0.99
            rotor.box((r * sin(angle), -0.36, r * cos(angle)), (1.81, 0.20, 0.88),
                      "Linen", (0, angle, 0))
            rotor.box((r * sin(angle), -0.46, r * cos(angle)), (2.13, 0.18, 0.16),
                      "Weathered oak", (0, angle, 0))
    rotor.box((0, 0, 0), (1.76, 2.0, 1.76), "Iron")
    return stand.object("WindMill"), rotor.object("Rotor"), (0, -7.55, 11.8)


def export(model, name, output):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    fixed, rotor, axle = model()
    rotor.parent = fixed
    rotor.location = axle
    bpy.ops.wm.save_as_mainfile(filepath=str(output / f"{name}.blend"))
    bpy.ops.export_scene.gltf(filepath=str(output / f"{name}.glb"), export_format="GLB", export_apply=True)


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("output", type=Path)
args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
out = args.output.resolve()
out.mkdir(parents=True, exist_ok=True)
export(tidewheel, "tide-mill", out)
export(windmill, "wind-mill", out)
