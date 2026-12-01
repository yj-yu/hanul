"""Craft the original basalt and paper lanterns for Fujigama's named field landmark."""

import argparse
from pathlib import Path
import sys

import bpy


VERTICES = []
FACES = []
COATS = []
PALETTE = {
    "basalt": "555759",
    "stone": "79776d",
    "edge": "999281",
    "soot": "494344",
    "moss": "6a7855",
    "frame": "402b27",
    "rust": "825244",
    "roof": "4c625c",
    "ridge": "778273",
    "bronze": "b38953",
    "paper": "fac378",
    "paper_shade": "e69150",
}


def rgba(name):
    rgb = bytes.fromhex(PALETTE[name])
    return tuple(((s / 255 + 0.055) / 1.055) ** 2.4 if s > 10 else s / 3294.6 for s in rgb) + (1,)


def face(points, coat):
    first = len(VERTICES)
    VERTICES.extend(points)
    FACES.append(tuple(range(first, len(VERTICES))))
    COATS.append(coat)


def ring(x, y, z, width, depth, chamfer=False):
    corners = ((-1, -1), (1, -1), (1, 1), (-1, 1))
    if chamfer:
        cut = 0.70
        corners = ((-cut, -1), (cut, -1), (1, -cut), (1, cut),
                   (cut, 1), (-cut, 1), (-1, cut), (-1, -cut))
    return [(x + a * width * 0.5, y + b * depth * 0.5, z) for a, b in corners]


def wrap(low, high, coat):
    for first, lower in enumerate(low):
        next_vertex = (first + 1) % len(low)
        shadowed = len(low) // 4 <= first <= len(low) // 2
        tone = "paper_shade" if coat == "paper" and shadowed else coat
        face((lower, low[next_vertex], high[next_vertex], high[first]), tone)


def moulding(x, y, profile, chamfer=False):
    """Each height gives the next stone or carpentry edge in the section."""
    sections = [(ring(x, y, z, width, depth, chamfer), coat) for z, width, depth, coat in profile]
    for (lower, paint), (upper, _) in zip(sections, sections[1:]):
        wrap(lower, upper, paint)
    face(*sections[-1])


def box(x, y, z, width, depth, height, coat):
    low = [(x + side * width / 2, y + end * depth / 2, z) for side, end in
           ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    high = [(a, b, z + height) for a, b, _ in low]
    wrap(low, high, coat)
    face(high, coat)


def lantern(x, y, scale):
    def profile(*tiers):
        moulding(x, y, [(z * scale, w * scale, d * scale, color) for z, w, d, color in tiers],
                  chamfer=scale >= 1)

    profile(
        (0.0, 5.6, 5.1, "basalt"), (0.58, 5.8, 5.2, "stone"),
        (1.40, 4.85, 4.5, "edge"), (2.45, 2.65, 2.5, "stone"),
        (6.52, 2.12, 2.0, "soot"), (7.68, 3.95, 3.70, "edge"),
        (8.00, 3.84, 3.59, "edge"),
    )
    profile(
        (7.98, 3.55, 3.32, "frame"), (8.77, 3.76, 3.42, "paper"),
        (11.83, 3.53, 3.19, "rust"), (12.27, 4.14, 3.75, "rust"),
    )
    for side in (-1, 1):
        for end in (-1, 1):
            box(x + side * 1.48 * scale, y + end * 1.28 * scale, 8.53 * scale,
                0.39 * scale, 0.39 * scale, 3.75 * scale, "frame")
        if scale >= 1:
            box(x + side * 1.88 * scale, y, 9.84 * scale,
                0.18 * scale, 2.62 * scale, 0.25 * scale, "rust")
            box(x, y + side * 1.73 * scale, 9.84 * scale,
                2.85 * scale, 0.18 * scale, 0.25 * scale, "rust")
    profile(
        (12.25, 4.05, 3.70, "frame"), (12.44, 5.73, 5.09, "roof"),
        (12.82, 5.52, 4.91, "roof"), (13.77, 3.59, 3.26, "ridge"),
        (14.73, 0.98, 0.88, "bronze"), (15.21, 1.14, 1.02, "bronze"),
        (15.67, 0.26, 0.24, "bronze"),
    )


def model():
    # The original site anchor is on the trail. Positive Blender Y is uphill behind it in Godot.
    moulding(-0.28, 6.50, (
        (0.0, 14.7, 7.75, "basalt"), (0.48, 14.4, 7.6, "stone"),
        (1.10, 13.9, 7.2, "edge"),
    ))
    moulding(-0.6, 2.28, (
        (0.0, 8.5, 3.6, "soot"), (0.41, 8.9, 3.7, "stone"),
        (0.64, 8.2, 3.5, "edge"),
    ))
    # Set the taller lantern into the landing instead of floating it above the bevel.
    lantern(-0.45, 7.07, 1.14)
    lantern(-8.08, 4.55, 0.65)
    lantern(8.12, 10.70, 0.80)
    for x, y, width, depth, peak, tint in (
        (-8.69, 3.45, 2.35, 1.18, 0.67, "moss"),
        ( 6.53, 6.67, 2.52, 1.76, 0.61, "stone"),
        ( 8.83, 9.82, 1.94, 1.22, 0.72, "moss"),
    ):
        moulding(x, y, ((0.0, width, depth, "basalt"),
                       (peak, width * 0.67, depth * 0.71, tint)))


def emissive_strip():
    """The black half is for every opaque surface except the lantern paper."""
    image = bpy.data.images.new("Fujigama paper emissive strip", width=4, height=4, alpha=False)
    image.pixels[:] = [component for _ in range(4) for rgba_color in
                       ((0, 0, 0, 1), (0, 0, 0, 1), (0.42, 0.19, 0.053, 1), (0.42, 0.19, 0.053, 1))
                       for component in rgba_color]
    image.pack()
    return image


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--blend", type=Path)
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])

    bpy.ops.wm.read_factory_settings(use_empty=True)
    model()
    mesh = bpy.data.meshes.new("Fujigama Trail Lanterns")
    mesh.from_pydata(VERTICES, [], FACES)
    mesh.update()
    obj = bpy.data.objects.new("FujigamaTrailLanterns", mesh)
    bpy.context.scene.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)

    coat = bpy.data.materials.new("Fujigama basalt and amber paper")
    if coat.node_tree is None:
        coat.use_nodes = True
    nodes, links = coat.node_tree.nodes, coat.node_tree.links
    shader = next(node for node in nodes if node.type == "BSDF_PRINCIPLED")
    shader.inputs["Roughness"].default_value = 0.89
    vertex = nodes.new("ShaderNodeVertexColor")
    vertex.layer_name = "Color"
    links.new(vertex.outputs["Color"], shader.inputs["Base Color"])
    lamp = nodes.new("ShaderNodeTexImage")
    lamp.image = emissive_strip()
    lamp.interpolation = "Closest"
    links.new(lamp.outputs["Color"], shader.inputs["Emission Color"])
    shader.inputs["Emission Strength"].default_value = 0.48
    mesh.materials.append(coat)

    colors = mesh.color_attributes.new(name="Color", type="FLOAT_COLOR", domain="CORNER")
    uv = mesh.uv_layers.new(name="Lamp")
    for polygon, paint in zip(mesh.polygons, COATS, strict=True):
        for loop in polygon.loop_indices:
            colors.data[loop].color = rgba(paint)
            uv.data[loop].uv = (0.75 if paint.startswith("paper") else 0.25, 0.5)

    if args.blend:
        args.blend.parent.mkdir(parents=True, exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=str(args.blend.resolve()))

    args.out.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.export_scene.gltf(filepath=str(args.out.resolve()), export_format="GLB", use_selection=True,
                              export_cameras=False, export_lights=False, export_yup=True)
    mesh.calc_loop_triangles()
    print("FUJIGAMA_LANTERNS", len(mesh.loop_triangles), obj.dimensions[:])


if __name__ == "__main__":
    main()
