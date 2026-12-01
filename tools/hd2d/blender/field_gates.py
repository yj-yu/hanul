"""Render original low-poly regional gateways for the flat field view."""
import argparse
import math
from pathlib import Path
import sys

import bpy
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
from old_tower_ledge import Masonry, stone


PALETTES = {
    "hanmoe": ((.205,.184,.139),(.307,.282,.204),(.136,.15,.13),(.155,.069,.037),
               (.317,.144,.064),(.057,.110,.107),(.107,.19,.162),(.72,.235,.052)),
    "amanagi": ((.31,.302,.26),(.47,.427,.32),(.18,.184,.143),(.28,.044,.020),
               (.465,.084,.036),(.063,.105,.173),(.121,.178,.246),(.78,.304,.060)),
    "eldmark": ((.245,.237,.213),(.38,.359,.299),(.142,.158,.154),(.12,.068,.041),
                (.253,.128,.048),(.078,.124,.18),(.135,.20,.29),(.82,.395,.10)),
    "karamsar": ((.417,.216,.096),(.54,.342,.161),(.257,.132,.062),(.203,.121,.066),
                 (.396,.214,.095),(.022,.235,.225),(.046,.333,.313),(.82,.40,.110)),
}
BASE, EDGE, SHADE, WOOD, TRIM, TILE, RIDGE, LAMP = range(8)


def roof_strip(masonry, x0, x1, y0, y1, surface, material, thickness=.48):
    first = len(masonry.vertices)
    corners = ((x0,y0),(x1,y0),(x1,y1),(x0,y1))
    masonry.vertices.extend((x, y, surface(x, y) + rise) for rise in (-thickness, 0) for x,y in corners)
    faces = ((3,2,1,0),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7))
    masonry.faces.extend(tuple(first + index for index in face) for face in faces)
    masonry.materials.extend([material] * len(faces))


def tiles(masonry, width, y, z, pitch, sweep):
    def surface(x, along):
        u = abs(along) / y
        return z + pitch * (1 - u) ** 1.4 + sweep * (abs(x) / width) ** 3.4

    step_x = 2 * width / 17
    step_y = 2 * y / 8
    for col in range(17):
        x = -width + col * step_x
        for row in range(8):
            along = -y + row * step_y
            swatch = RIDGE if (col * 5 + row * 3) % 9 < 3 else TILE
            roof_strip(masonry, x+.08, x+step_x-.08, along+.07, along+step_y-.07, surface, swatch)
    for sign in (-1,1):
        for col in range(17):
            x = -width + col * step_x
            along = sign * (y - .5)
            roof_strip(masonry, x, x+step_x, along-.48, along+.48,
                       lambda a,b: surface(a,b)+.25, RIDGE, thickness=.83)
    for col in range(17):
        x = -width + col * step_x
        roof_strip(masonry, x, x+step_x, -.62, .62,
                   lambda a,b: surface(a,b)+.78, RIDGE, thickness=1.4)


def lanterns(masonry, x, height, front=-5.1):
    for side in (-1,1):
        left = side * x
        masonry.block(left, front, height, height+1.4, .7, .7, WOOD)
        masonry.block(left, front, height-3.7, height, 2.4, 1.8, LAMP)
        masonry.block(left, front-.15, height-.6, height+.28, 2.8, 2, TRIM)
        masonry.block(left, front-.15, height-3.9, height-3.35, 2.7, 2, TRIM)


def hanmoe(masonry):
    for side in (-1,1):
        for row in range(4):
            masonry.block(side * (13.25 - row*.34), 0, row*2.2, row*2.2+2.08, 10.1-row*.6,
                           11.0-row*.36, (BASE, EDGE, BASE, SHADE)[row])
            for groove in (-.9,2.3):
                masonry.block(side*(13.8+groove), -5.25, row*2.2+.21, row*2.2+1.9, 1.15, .41, EDGE)
        masonry.block(side*10.5, .1, 5.2, 20.7, 3.72, 5.9, WOOD)
        masonry.block(side*10.5, -.3, 17.0, 21.7, 6.1, 6.9, TRIM)
    masonry.block(0, 0, 17.0, 20.1, 32.0, 7.1, WOOD)
    masonry.block(0, -1.9, 19.8, 21.3, 33.2, 8.5, TRIM)
    masonry.block(0, -4.6, 15.5, 17.6, 5.0, 1.1, SHADE)
    lanterns(masonry, 8.1, 15.7)
    tiles(masonry, 20.4, 9.7, 21.1, 5.9, 2.1)


def amanagi(masonry):
    for side in (-1,1):
        masonry.block(side*11.8, 0, 0, 2.7, 6.8, 7.1, SHADE)
        masonry.block(side*11.8, 0, 2.7, 4.2, 5.5, 5.9, EDGE)
        masonry.block(side*11.0, 0, 4.2, 23.0, 3.5, 4.4, WOOD)
        masonry.block(side*10.9, -.5, 15.9, 19.1, 3.65, 4.8, TRIM)
    masonry.block(0, 0, 16.7, 19.0, 31, 4.4, WOOD)
    masonry.block(0, -.35, 20.2, 22.7, 34.0, 5.5, TRIM)
    masonry.block(0, -.35, 22.65, 23.25, 35.1, 6.1, SHADE)
    masonry.block(0, -2.5, 18.1, 21.3, 4.1, 1.1, TILE)
    for take in (-1.0, 1.0):
        masonry.block(take, -3.14, 18.55, 19.9, .45, .2, TRIM)
    lanterns(masonry, 8.0, 15.6, front=-3.7)
    tiles(masonry, 19.6, 6.6, 23.1, 3.8, 1.4)


def arch(masonry, span, depth, pier, radius, thickness, center, floor):
    for side in (-1, 1):
        for row in range(5):
            masonry.block(side * (span + .16*(row % 2)), 0, row*floor, (row+1)*floor-.1,
                           pier + (1.7 if row==0 else 0), depth,
                           (SHADE, BASE, BASE, EDGE, BASE)[row])
    segments = 13
    for i in range(segments):
        a = i * math.pi / segments + .014
        b = (i+1) * math.pi / segments - .014
        def vertex(r, angle, y):
            return (r*math.cos(angle), y, center+r*math.sin(angle))
        corners = [(radius,a), (radius+thickness,a), (radius+thickness,b), (radius,b)]
        first = len(masonry.vertices)
        masonry.vertices.extend(vertex(r,t,y) for y in (-depth*.42, depth*.42) for r,t in corners)
        faces = ((0,1,2,3), (7,6,5,4), (0,4,5,1), (1,5,6,2), (2,6,7,3), (3,7,4,0))
        masonry.faces.extend(tuple(first+j for j in face) for face in faces)
        masonry.materials.extend([EDGE if i%3 else RIDGE] * len(faces))


def eldmark(masonry):
    arch(masonry, span=13.5, depth=11.1, pier=7.8, radius=9.9, thickness=3.8, center=13.25, floor=3.21)
    for side in (-1,1):
        masonry.block(side*14, 0, 15.7, 18.4, 8.3, 12.1, BASE)
        masonry.block(side*15, -3.2, 18.2, 24.1, 5.8, 6.2, EDGE)
        masonry.block(side*15, 3.2, 18.2, 24.1, 5.8, 6.2, BASE)
        masonry.block(side*15, -3.2, 23.95, 24.8, 6.8, 6.6, TILE)
        masonry.block(side*15, 3.2, 23.95, 24.8, 6.8, 6.6, TILE)
    masonry.block(0, 0, 26.0, 28.4, 21.4, 7.7, SHADE)
    for x in range(-8,9,4):
        masonry.block(x, -1.6, 28.23, 31.6, 2.8, 5.1, BASE)
    lanterns(masonry, 11.4, 12.1)


def karamsar(masonry):
    arch(masonry, span=13.35, depth=10.95, pier=8.4, radius=9.2, thickness=3.5, center=13.0, floor=3.45)
    for side in (-1,1):
        masonry.block(side*14.1, 0, 16.9, 21.2, 9.6, 12.2, BASE)
        masonry.block(side*14.1, -.3, 21.05, 22.55, 10.4, 12.6, EDGE)
        masonry.block(side*14.05, -5.9, 17.0, 19.2, 5.9, .65, TILE)
        masonry.block(side*14.05, -6.1, 17.8, 18.3, 5.5, .6, RIDGE)
    masonry.block(0, 0, 25.1, 27.65, 22, 7.2, BASE)
    masonry.block(0, -3.8, 25.2, 27.3, 20.4, .6, TILE)
    masonry.block(0, -4.22, 25.45, 27.0, 2.1, .6, EDGE, math.pi/4)
    masonry.block(0, -.2, 27.6, 29.7, 11.1, 5.7, EDGE)
    lanterns(masonry, 10.75, 13.1)


DESIGNS = {"hanmoe":hanmoe, "amanagi":amanagi, "eldmark":eldmark, "karamsar":karamsar}


def aim(obj, target):
    obj.rotation_euler = (Vector(target) - obj.location).to_track_quat("-Z", "Y").to_euler()


def light(name, location, color, energy, size):
    data = bpy.data.lights.new(name, type="AREA")
    data.color, data.energy, data.size = color, energy, size
    node = bpy.data.objects.new(name, data)
    bpy.context.collection.objects.link(node)
    node.location = location
    aim(node, (0,0,12))


def finished_material(name, color, index):
    mat = stone(name, color, .88, .32 if index == LAMP else 0)
    if index == LAMP:
        return mat
    graph = mat.node_tree
    shader = next(node for node in graph.nodes if node.type == "BSDF_PRINCIPLED")
    coords = graph.nodes.new("ShaderNodeTexCoord")
    grain = graph.nodes.new("ShaderNodeTexNoise")
    grain.inputs["Scale"].default_value = .8 if index in (WOOD, TRIM) else .64
    grain.inputs["Detail"].default_value = 2.8
    grain.inputs["Roughness"].default_value = .69
    colors = graph.nodes.new("ShaderNodeValToRGB")
    for chip, position, shade in zip(colors.color_ramp.elements, (.22, .80), (.64, 1.19), strict=True):
        chip.position = position
        chip.color = (*(channel * shade for channel in color), 1)
    bump = graph.nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = .19
    bump.inputs["Distance"].default_value = .12
    graph.links.new(coords.outputs["Object"], grain.inputs["Vector"])
    graph.links.new(grain.outputs["Fac"], colors.inputs["Fac"])
    graph.links.new(grain.outputs["Fac"], bump.inputs["Height"])
    graph.links.new(colors.outputs["Color"], shader.inputs["Base Color"])
    graph.links.new(bump.outputs["Normal"], shader.inputs["Normal"])
    return mat


def render(culture, file):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    masonry = Masonry()
    DESIGNS[culture](masonry)
    mesh = bpy.data.meshes.new(culture + " gate masonry")
    mesh.from_pydata(masonry.vertices, [], masonry.faces)
    assert not mesh.validate()
    for i, rgb in enumerate(PALETTES[culture]):
        mesh.materials.append(finished_material(f"{culture} material {i}", rgb, i))
    for face, pigment in zip(mesh.polygons, masonry.materials, strict=True):
        face.material_index = pigment
    gate = bpy.data.objects.new(culture + " gate", mesh)
    bpy.context.collection.objects.link(gate)

    scene = bpy.context.scene
    scene.world = bpy.data.worlds.new("Soft sky outside the town")
    scene.world.use_nodes = True
    background = next(node for node in scene.world.node_tree.nodes if node.type=="BACKGROUND")
    background.inputs["Color"].default_value = (.51,.60,.68,1)
    background.inputs["Strength"].default_value = .59
    light("Warm stone key", (-33,-39,46), (1,.85,.69), 37000, 27)
    light("Courtyard bounce", (26,11,32), (.71,.87,1), 14800, 19)
    lens = bpy.data.cameras.new("Regional field lens")
    camera = bpy.data.objects.new(lens.name, lens)
    bpy.context.collection.objects.link(camera)
    camera.location = (5,-55,44)
    aim(camera, (0,0,12.6))
    lens.type, lens.ortho_scale = "ORTHO", 49.5
    scene.camera = camera
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 20
    scene.cycles.use_denoising = True
    scene.view_settings.view_transform = "Standard"
    scene.render.film_transparent = True
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.resolution_x, scene.render.resolution_y = 384, 300
    scene.render.resolution_percentage = 100
    scene.render.filepath = str(file)
    bpy.ops.render.render(write_still=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", required=True, type=Path)
    parser.add_argument("--culture", choices=DESIGNS)
    args = parser.parse_args(sys.argv[sys.argv.index("--")+1:])
    out = args.out.resolve()
    out.mkdir(parents=True, exist_ok=True)
    for culture in ([args.culture] if args.culture else DESIGNS):
        render(culture, out / f"{culture}-gate-master.png")


if __name__ == "__main__":
    main()
