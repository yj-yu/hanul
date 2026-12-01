"""Build a low-poly Hanul old tower. Blender --background --python this_file -- --out model.glb."""

import argparse
import math
from pathlib import Path
import sys

import bpy


class Masonry:
    def __init__(self):
        self.vertices = []
        self.faces = []
        self.materials = []

    def lift(self, plan, floor, ceiling, material):
        first = len(self.vertices)
        sides = len(plan)
        self.vertices.extend((x, y, z) for z in (floor, ceiling) for x, y in plan)
        bottom = tuple(first + i for i in range(sides))
        top = tuple(first + sides + i for i in range(sides))
        faces = [bottom[::-1], top]
        for i in range(sides):
            nxt = (i + 1) % sides
            faces.append((bottom[i], bottom[nxt], top[nxt], top[i]))
        self.faces.extend(faces)
        self.materials.extend([material] * len(faces))

    def block(self, x, y, floor, ceiling, width, length, material, angle=0):
        c, s = math.cos(angle), math.sin(angle)
        outline = ((-width / 2, -length / 2), (width / 2, -length / 2),
                   (width / 2, length / 2), (-width / 2, length / 2))
        self.lift([(x + u*c - v*s, y + u*s + v*c) for u, v in outline], floor, ceiling, material)

    def ring_piece(self, inner, outer, start, end, floor, ceiling, material):
        def point(radius, angle):
            return radius * math.cos(angle), 7.5 + radius * math.sin(angle)

        self.lift([point(inner, start), point(outer, start),
                   point(outer, end), point(inner, end)], floor, ceiling, material)


def stone(name, color, roughness, glow=0):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = (*color, 1)
    mat.use_nodes = True
    bsdf = next(node for node in mat.node_tree.nodes if node.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (*color, 1)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Emission Color"].default_value = (*color, 1)
    bsdf.inputs["Emission Strength"].default_value = glow
    return mat


def build():
    masonry = Masonry()
    materials = (
        stone("Old grey-green masonry", (.176, .199, .167), .96),
        stone("Sand-worn edges", (.311, .282, .214), .92),
        stone("Moss and lichen", (.114, .163, .098), 1),
        stone("Shaded mortar", (.096, .107, .102), .97),
        stone("Oxidised bronze", (.207, .157, .083), .76),
        stone("Blue-green inlay", (.087, .227, .211), .55, .16),
    )
    for floor, ceiling, radius, material in ((0, 1.0, 15.6, 3), (1.0, 2.2, 14.4, 1), (2.2, 2.95, 13.3, 0)):
        plan = [(radius * math.cos(i * math.tau / 12), 7.5 + radius * math.sin(i * math.tau / 12))
                for i in range(12)]
        masonry.lift(plan, floor, ceiling, material)

    # The front face is interrupted by a wide opening and a broken upper crown.
    sectors = 20
    span = math.tau / sectors
    first = -math.pi / 2
    courses = (5, 6, 7, 7, 8, 8, 9, 9, 9, 9, 8, 9, 8, 7, 8, 7, 8, 7, 6, 5)
    for index, count in enumerate(courses):
        for course in range(count):
            if index in (0, sectors - 1) and course < 4:
                continue
            floor = 2.89 + course * 3.32
            taper = course * .18
            gap = .028 if (course + index) % 3 else .045
            start = first + index * span + gap
            end = first + (index + 1) * span - gap
            swatch = (0, 1, 0, 3, 0, 2, 0)[(index * 11 + course * 3) % 7]
            masonry.ring_piece(8.45 - taper, 12.55 - taper, start, end,
                               floor, floor + 3.25 - .10 * (index % 3), swatch)

    masonry.block(0, -3.4, 15.6, 17.2, 10.8, 3.8, 1)
    for x in (-4.2, 4.2):
        masonry.block(x, -4.8, 2.7, 15.7, 2, 2.9, 1)
        masonry.block(x * 1.25, -6.0, 3.0, 10.5, 1.1, .8, 4)
    for step in range(4):
        masonry.block(0, -10.1 + step * 1.53, 0, .9 + step * .65, 9.2 - step * .45, 2.1, 1)

    # Weathered side ledge and uneven supporting corbels along the east face.
    for i in range(10):
        angle = -1.22 + i * .239
        y = 7.11 + i * .12
        masonry.ring_piece(11.3, 16.6 - i * .12, angle, angle + .229, y, y + .83, 1 if i % 4 else 2)
        if i % 2 == 0:
            masonry.block(13.21 * math.cos(angle), 7.5 + 13.21 * math.sin(angle), y - 3.2, y + .13,
                          4.6, 1.65, 0, angle)
    for i in range(5):
        x = -3.8 + i * 1.9
        y = -5.43
        height = 15.94
        if i == 2:
            masonry.block(x, y, height, height + .85, .74, .23, 5, .32)
        else:
            masonry.block(x, y, height + .16, height + .64, .53, .23, 4)

    for x, y, size, angle in ((-11, -6, 2.8, -.33), (-12, -4, 2.0, .23), (9, -6.8, 2.1, .17),
                               (13, 14, 1.7, -.21), (-8, -7.5, 1.3, .9), (7.9, -6.1, 1.3, -.56)):
        masonry.block(x, y, 0, .42 * size, size, size * .62, 2 if x < 0 else 0, angle)

    mesh = bpy.data.meshes.new("Old Tower masonry")
    mesh.from_pydata(masonry.vertices, [], masonry.faces)
    mesh.update()
    for material in materials:
        mesh.materials.append(material)
    for poly, material in zip(mesh.polygons, masonry.materials, strict=True):
        poly.material_index = material

    tower = bpy.data.objects.new("Old Tower with outer ledge", mesh)
    bpy.context.collection.objects.link(tower)
    tower.select_set(True)
    bpy.context.view_layer.objects.active = tower
    return mesh


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", required=True, type=Path)
    out = parser.parse_args(sys.argv[sys.argv.index("--") + 1:]).out.resolve()
    out.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    mesh = build()
    mesh.calc_loop_triangles()
    bpy.ops.export_scene.gltf(filepath=str(out), export_format="GLB", use_selection=True, export_cameras=False, export_lights=False)
    print(f"{out.name}: {len(mesh.loop_triangles)} triangles, {len(mesh.materials)} materials")


if __name__ == "__main__":
    main()
