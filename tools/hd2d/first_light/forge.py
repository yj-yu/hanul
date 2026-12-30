"""Original geometry for Heavenspire. Run with Blender 4.3+ in background, with a factory scene."""

import argparse
import json
import struct
from math import cos, pi, sin, tau
from pathlib import Path
from random import Random
import sys

import bpy
from mathutils import Vector


def declare_strides(path):
    # Blender's separate, tightly packed attributes have implicit strides. Godot also
    # checks for the optional byteStride field on every vertex view in verbose exports.
    glb = path.read_bytes()
    length, part = struct.unpack_from('<I4s', glb, 12)
    assert glb[:4] == b'glTF' and part == b'JSON'
    meta = json.loads(glb[20:20+length])
    for mesh in meta['meshes']:
        for primitive in mesh['primitives']:
            for index in primitive['attributes'].values():
                accessor = meta['accessors'][index]
                view = meta['bufferViews'][accessor['bufferView']]
                stride = {5121: 1, 5123: 2, 5126: 4}[accessor['componentType']] * int(accessor['type'][-1])
                assert stride % 4 == 0 and accessor['count'] * stride == view['byteLength']
                view['byteStride'] = stride
    doc = json.dumps(meta, separators=(',', ':')).encode('utf-8')
    doc += b' ' * (-len(doc) % 4)
    path.write_bytes(glb[:8] + struct.pack('<II4s', len(glb) + len(doc) - length, len(doc), part)
                     + doc + glb[20+length:])


def linear(channel):
    x = channel / 255.0
    return x / 12.92 if x <= .04045 else ((x + .055) / 1.055) ** 2.4


class Model:
    """One draw surface, a vertex palette, and a material coordinate for the hour and season."""

    def __init__(self, seed):
        self.rand = Random(seed)
        self.vertices = []
        self.faces = []
        self.paint = []

    def face(self, points, colour, kind=.1):
        start = len(self.vertices)
        self.vertices.extend(points)
        self.faces.append(tuple(range(start, len(self.vertices))))
        self.paint.append((tuple(linear(c) for c in bytes.fromhex(colour)) + (1,), kind))

    def span(self, lower, upper, colours, kind=.1):
        for i in range(len(lower)):
            self.face((lower[i-1], lower[i], upper[i], upper[i-1]), colours[i % len(colours)], kind)

    def rings(self, x, y, profile, sides, bands, kind=.1, phase=0):
        last = None
        for i, (z, rx, ry) in enumerate(profile):
            angles = (phase + tau * j / sides for j in range(sides))
            ring = [(x + rx * cos(a), y + ry * sin(a), z) for a in angles]
            if last is None:
                self.face(ring[::-1], bands[0][0], kind)
            else:
                self.span(last, ring, bands[i-1], kind)
            last = ring
        self.face(last, bands[-1][0], kind)

    def bar(self, path, radii, colours, kind=.1, sides=5):
        points = [Vector(pt) for pt in path]
        last = None
        for j, centre in enumerate(points):
            heading = (points[min(j + 1, len(points) - 1)] - points[max(0, j - 1)]).normalized()
            if last is None:
                u = heading.orthogonal().normalized()
            v = heading.cross(u).normalized()
            u = v.cross(heading).normalized()
            angles = (tau * k / sides for k in range(sides))
            ring = [centre + radii[j] * (cos(a) * u + sin(a) * v) for a in angles]
            if last is None:
                self.face(ring[::-1], colours[0], kind)
            else:
                self.span(last, ring, colours, kind)
            last = ring
        self.face(last, colours[-1], kind)

    def box(self, x, y, z, w, d, h, colour, kind=.1):
        self.rings(x, y, [(z, w / 2**.5, d / 2**.5), (z+h, w / 2**.5, d / 2**.5)],
                   4, [[colour]], kind, pi/4)

    def save(self, path):
        mesh = bpy.data.meshes.new(path.stem)
        mesh.from_pydata(self.vertices, [], self.faces)
        mesh.update()
        assert not mesh.validate(verbose=True)
        obj = bpy.data.objects.new(mesh.name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        bpy.ops.object.select_all(action='DESELECT')
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        material = bpy.data.materials.new(mesh.name + ' dyes')
        material.use_nodes = True
        mesh.materials.append(material)
        nodes, links = material.node_tree.nodes, material.node_tree.links
        paint = nodes.new('ShaderNodeVertexColor')
        paint.layer_name = 'Pigment'
        shader = next(node for node in nodes if node.type == 'BSDF_PRINCIPLED')
        links.new(paint.outputs['Color'], shader.inputs['Base Color'])
        shader.inputs['Roughness'].default_value = .95
        colours = mesh.color_attributes.new(name='Pigment', type='FLOAT_COLOR', domain='CORNER')
        uv = mesh.uv_layers.new(name='Season')
        for polygon, (rgba, kind) in zip(mesh.polygons, self.paint, strict=True):
            for loop in polygon.loop_indices:
                colours.data[loop].color = rgba
                uv.data[loop].uv = (kind, .5)
        bpy.ops.export_scene.gltf(filepath=str(path), export_format='GLB', use_selection=True,
                                 export_cameras=False, export_lights=False, export_animations=False,
                                 export_yup=True)
        declare_strides(path)
        path.with_name(path.name + '.import').write_text('[remap]\n\nimporter="keep"\n')
        print('HANUL', path.name, len(mesh.loop_triangles), 'triangles', tuple(round(x, 2) for x in obj.dimensions))


def pad(m, centre, size, palette, sides, kind):
    """A flat underside and a folded rim, with a smaller facet gathering the light."""
    x, y, z = centre
    w, d, h = size
    angle = m.rand.uniform(0, tau)
    low, rim, top = [], [], []
    for i in range(sides):
        a = angle + (i + m.rand.uniform(-.17, .17)) * tau / sides
        scale = m.rand.uniform(.81, 1.19)
        u, v = w * cos(a) * scale, d * sin(a) * scale
        low.append((x + u * .54, y + v * .54, z - h * .48))
        rim.append((x + u, y + v, z + h * m.rand.uniform(-.34, .19)))
        top.append((x + w * .13 + u * .56, y + v * .52, z + h * m.rand.uniform(.43, .88)))
    m.face(low[::-1], palette[0], kind)
    m.span(low, rim, palette[:2], kind)
    m.span(rim, top, [m.rand.choice(palette[1:3]) for _ in rim], kind)
    m.face(top, palette[-1], kind)


BARK = ['261f33', '342235', '563444', '864c47', '392538']


def bankside():
    """Four fans of sword grass, flowering spires and low wild chrysanthemums."""
    m = Model(102)
    for x, y, height in [(-6.,.7,3.8), (1.3,-.37,6.7), (7.,.82,4.6), (-1.6,2.5,4.9)]:
        root = Vector((x,y,-.46))
        for i in range(8):
            angle = i * 2.4
            direction = Vector((cos(angle), sin(angle), 0.))
            width = Vector((-direction.y, direction.x, 0)) * m.rand.uniform(.52,1.08)
            tip = root + direction * m.rand.uniform(1.1,4.7)
            tip.z = height * m.rand.uniform(.42,1.1)
            fold = root.lerp(tip,.62) + Vector((0,0,.55))
            left, right = fold - width, fold + width
            m.face([root,left,right], '1c503e', .32)
            m.face([left,tip,right], m.rand.choice(['569047','8ca54a','397f58','9fb969']), .32)
        if height < 4: continue
        for j in range(2):
            centre = root + Vector((m.rand.uniform(-2,2), m.rand.uniform(-2,2), height * m.rand.uniform(.84,1.34)))
            width = Vector((.26,.15,0))
            m.face([root,centre-width,centre+width], '8fb14e', .32)
            petal = m.rand.choice(['ffdb84', 'ffd1a4', 'ff977c'])
            for k in range(3):
                a = k * tau/3
                d = Vector((cos(a),sin(a),0))
                v = Vector((-d.y,d.x,0)) * .85
                tip = centre + d * 1.22 + Vector((0,0,.61))
                m.face([centre,tip-v,tip+v], petal, .70)
    return m


def bramble():
    """A bank of low azaleas. The three folded crowns replace a row of round shrubs."""
    m = Model(49)
    foliage = ['203a3e', '2a573e', '57833e', '9db64f']
    for x, y, z, spread in [(-3.31,.95,1.8,3.14), (3.21,.74,2.07,2.72), (.32,-.78,2.78,3.64)]:
        cluster(m, (x,y,z-.27), (spread*1.19,spread,3.99), foliage, 6, .32)
        for i in range(8):
            angle = i * 2.4
            face = Vector((cos(angle), sin(angle), 0))
            across = Vector((-face.y, face.x, 0)) * m.rand.uniform(.68,1.11)
            root = Vector((x, y, z-.42)) + face * (spread * m.rand.uniform(.02,.43))
            base = root + face * (spread*.60) + Vector((0,0,m.rand.uniform(.53,2.06)))
            head = base + face * 1.42 + Vector((0,0,.24))
            m.face([root, base-across, head], m.rand.choice(foliage[:3]), .32)
            m.face([root, head, base+across], m.rand.choice(foliage[2:]), .32)
            if i in (1, 4, 6):
                bud = base + Vector((0,0,.62))
                for petal in range(3):
                    a = petal * tau / 3 + angle
                    ray = Vector((cos(a),sin(a),.43))
                    edge = Vector((-ray.y,ray.x,0)) * .54
                    m.face([bud, bud+ray-edge, bud+ray+edge], ['ce5560','fca982','ffe2af'][petal], .70)
    return m


def way_lantern():
    # The central lantern, its cap and the arrow share the same footprint and bearings as
    # the original field post. +X points inland. The light source is exactly 16 units up.
    m = Model(808)
    dark, cedar, red, gold, brass = '2e2133', '703139', 'a93d32', 'ffbd58', '995031'
    green, teal, blue = '24475b', '368183', '172c48'
    m.rings(0,0,[(-.86,3.63,3.63),(1.3,3.63,3.63),(2.3,2.7,2.7),(2.7,3,3),
                 (3.2,3,3)], 8, [['544551','735761'],['b48468'],['392e40'],['c89765']])
    m.rings(0,0,[(3.2,1.93,1.93),(4.1,1.83,1.83),(4.3,1.4,1.4),(9.7,1.3,1.3),
                 (10.4,1.9,1.9)], 8, [[brass], [gold], [cedar,dark,red], [brass]])
    m.box(1.78,0,10.15,11.35,2.8,1.58,cedar)
    m.box(1.7,0,10.6,10.3,3.02,.60,gold,.72)
    m.box(6.55,0,9.35,1.45,4.7,3.25,brass)
    for i in range(4):
        m.box(7.3+i,0,8.28+.67*i,1.3,2.85,5.75-1.34*i,gold,.72)
    m.rings(0,0,[(11.28,2.1,2.1),(11.85,4.46,4.46),(12.38,4.4,4.4),
                 (12.76,3.40,3.40)], 8, [[dark],[gold],[red]], phase=pi/8)
    paper = [(12.76,2.9,2.9),(13.53,3.56,3.56),(15.28,3.73,3.73),
             (17.85,3.69,3.69),(19.18,3.24,3.24),(19.69,3,3)]
    panels = [['e86f34'], ['ffb041','ff942b'], ['ffde75','ffc155'], ['ff9739'], ['e86a28']]
    m.rings(0,0,paper,8,panels,.87,pi/8)
    for i in range(8):
        a = tau * i/8 + pi/8
        # A bamboo spline just proud of each silk fold. Both sides of this ribbon are lit.
        path = [Vector(((r+.09)*cos(a), (r+.09)*sin(a), z)) for z,r,_ in paper]
        width = Vector((-sin(a), cos(a), 0)) * .28
        for low, high in zip(path, path[1:]):
            m.face([low-width, low+width, high+width, high-width], dark)
    m.rings(0,0,[(19.56,3.3,3.3),(19.98,4,4),(20.65,4.64,4.64)],
            8, [[red],[gold]], phase=pi/8)
    # Four concave eaves with raised corner bells, a real ridge and a gilt finial.
    def tile(side, u, v):
        a = side * pi/2
        d = 5.46 - 4.53 * v
        x, y = d*u, d
        return (x*cos(a)-y*sin(a), x*sin(a)+y*cos(a),
                20.71 + v * (1.73 + 2.03 * v) + u*u * (1.21-v))
    for side in range(4):
        eave = [tile(side, i*.5, 0) for i in range(-2,3)]
        m.bar(eave, [.42]*len(eave), [green,teal,gold], sides=4)
        for i in range(4):
            u = -1 + i * .5
            for v, end in ((0,.5),(.5,1)):
                m.face([tile(side,u,v),tile(side,u+.5,v),tile(side,u+.5,end),tile(side,u,end)],
                       (green, blue, teal, green)[i%4])
        m.bar([tile(side,1,v) for v in (0,.5,1)], [.51,.43,.42], [teal,green,gold], sides=4)
        x,y,z = eave[0]
        m.rings(x,y,[(z-.65,.52,.52),(z+.39,.52,.52),(z+1.24,.12,.12)], 5, [[brass],[gold]])
        m.rings(x,y,[(z-2.96,.27,.27),(z-1.72,.18,.18),(z-.53,.15,.15)], 4, [[red],[gold]])
    m.rings(0,0,[(24.04,1.72,1.72),(24.88,1.25,1.25),(25.37,.75,.75),
                 (26.19,1,1),(27.48,.19,.19)], 8, [[blue],[teal],[brass],[gold]])
    return m


def shadow(m, width, depth):
    for k, (radius, x, y) in enumerate([(1.,-.27,-.17),(.71,-.09,-.08),(.38,0.,0.)]):
        footprint = []
        for i in range(12):
            a = tau * i / 12
            r = radius * (1 + .135 * sin(i * 7.3))
            footprint.append((width * (x + r * cos(a)), depth * (y + r * sin(a)), .045 + .023*k))
        m.face(footprint, ['2a4944','233c40','1c2a38'][k], .01)


def cluster(m, centre, size, palette, sides, kind):
    """Distant foliage has a single rim with a pale shoulder and a dark underside."""
    x, y, z = centre
    w, d, h = size
    angle = m.rand.uniform(0, tau)
    rim = []
    for i in range(sides):
        a = angle + (i + m.rand.uniform(-.15, .15)) * tau / sides
        r = m.rand.uniform(.85, 1.19)
        rim.append((x + w*cos(a)*r, y + d*sin(a)*r, z + h*m.rand.uniform(-.35, .23)))
    for i in range(sides):
        m.face((rim[i], rim[i-1], (x, y, z - .58*h)), palette[i % 2], kind)
        m.face((rim[i-1], rim[i], (x + w*.12, y, z + h*.82)), m.rand.choice(palette[1:]), kind)


def old_pine():
    m = Model(37)
    shadow(m, 2.5, 1.94)
    needles = ['142c3c', '21474b', '345e4c', '648749']
    m.bar([(0,0,0), (.24,0,1.32), (-.54,0,2.5), (-.1,.15,3.7), (-.52,0,5.34)],
          [.39, .25, .22, .14, .065], BARK, sides=3)
    for x, y, z, spread in [(-1.60,0,2.36,1.16),(1.48,.29,2.79,1.68),
                            (.11,-1.09,3.20,1.38),(-1.37,.34,3.95,1.78),
                            (1.02,-.31,4.25,1.16),(-.35,.06,5.08,1.35)]:
        m.face([(-.32,-.1,z-.95),(-.32,.14,z-.62),(x,y,z)], BARK[2])
        cluster(m, (x, y, z), (spread, spread * .98, .91), needles, 6, .32)
        cluster(m, (x + spread * .5, y - .4, z + .27), (spread * .65, .77, .78),
                ['1e3b42', '225555', '336451', '799b56'], 4, .32)
        # Unequal outside shoots catch the sun. Keep the dark skirts below them.
        for i in range(5):
            a = i*tau/5 + z
            d = Vector((cos(a), sin(a), 0))
            v = Vector((-d.y, d.x, 0))
            base = Vector((x,y,z)) + d * spread * .62
            tip = base + d * spread * .67 + Vector((0,0,.12))
            knee = base + d * .22 + Vector((0,0,.39))
            m.face([base - v*.41, tip, knee], needles[2], .32)
            m.face([knee, tip, base + v*.48], ['4e7148','86a65d','345b47'][i%3], .32)
    return m


def flowering_plum(distant=False, wayside=False):
    m = Model(141)
    if not distant:
        shadow(m, 5.7, 2.91)
    # The main trunk curls out above the shore. The second fork leans against it.
    m.bar([(0,0,-.12),(-.6,-.16,1.78),(-.18,.30,3.6),(1.78,.47,5.1),
           (2.24,.73,7.3),(4.1,.84,8.6),(5.22,.23,9.34)],
          [.96,.67,.55,.48,.32,.19,.025], BARK, sides=4 if distant else 7)
    for angle in (() if distant else (.24, 1.9, 2.92, 4.78, 5.50)):
        m.bar([(-.42,0,1.54),(.87*cos(angle),.87*sin(angle),.40),
               (2.31*cos(angle),2.31*sin(angle),0)], [.41,.38,.06], BARK)
    m.bar([(-.25,0,3.3),(-2.42,.03,4.27),(-2.98,.04,6.31),(-4.47,.27,7.23)],
          [.45,.32,.20,.069], BARK, sides=3 if distant else 5)
    branches = [
        ((-2.4,0,4.3), (-4.9,-.6,4.4), (-6.4,-1.0,5.85), 2.52),
        ((-2.9,0,5.6), (-3.4,-1.2,7.3), (-4.7,-1.7,7.8), 2.55),
        ((-2.9,.15,6), (-3.7,1.9,7), (-3,3.23,8.43), 2.44),
        ((-.25,0,3.6), (-.87,-1.23,5.3), (-1.12,-3.1,6.58), 2.38),
        ((1.7,.44,5.1), (3.78,-1.4,5.37), (4.6,-2.3,6.48), 2.43),
        ((1.89,.5,5.48), (4.92,.38,6.1), (6.99,-.21,7.37), 2.32),
        ((2.2,.7,7.2), (3.42,2.8,7.6), (5.12,3.45,8.71), 2.42),
        ((2.21,.6,6.8), (.84,-.84,8.74), (2.46,-1.7,9.68), 2.97),
        ((2.11,.6,6.1), (.05,2.22,7.34), (-.43,2.46,9.83), 2.83),
        ((2.33,.76,7), (3.8,.24,8.62), (4.51,.24,9.61), 2.51),
        ((2.1,.73,7), (.06,.67,9.2), (.61,.21,11.05), 2.63),
    ]
    for index, (base, elbow, tip, width) in enumerate(branches):
        # The field camera sees the whole stand. Keep the outer forks and the high crown.
        if wayside and index in (1, 4, 9):
            continue
        m.bar([base, elbow, tip], [.245, .142, .026], BARK, sides=3 if distant else 5)
        x, y, z = tip
        for turn in (() if distant else (-1, 1)):
            end = (x + turn * width * .82, y + turn * .3, z + m.rand.uniform(-.6,.72))
            m.bar([elbow, (x,y,z-.57), end], [.088,.075,.019], BARK, sides=3)
        # The cap follows the branch rather than the outer flowers. The game exchanges
        # the flowers and this layer in winter without rebuilding the tree or its sight cut.
        base_snow = Vector(tip)
        joint = Vector(elbow).lerp(base_snow, .54)
        slope = base_snow - joint
        up = Vector((0, 0, 1))
        along = Vector((slope.x, slope.y, 0.)).normalized()
        across = Vector((-along.y, along.x, 0.))
        end = base_snow + along * 1.17 + up * .42
        if not distant:
            m.bar([joint,base_snow,end], [.13,.098,.022], BARK, sides=3)
        if wayside:
            left = across * .22
            m.face([joint, base_snow, end, base_snow + up*.37, joint + up*.15], 'b5c6d7', .4)
            m.face([joint-left, joint+left, end + up*.18], 'eef0df', .4)
        else:
            m.bar([joint + up*.08, base_snow + up*.13, end + up*.05],
                  [.14,.215,.042], ['63718a','90a5be','d0d6e1','fff0dc'], .4, sides=3 if distant else 4)
        for side in ((1 if index % 2 else -1,) if wayside else (-1, 1)):
            bend = base_snow + along * .18 + across * side * .71 + up * (.53 + .19*side)
            twig = bend + along * .63 + across * side * .6 + up * .53
            if distant:
                # Narrow twigs need only a fold of bark and a wedge for the settled snow.
                left = across * .15
                m.face([base_snow, bend, twig, bend - up*.17, base_snow - up*.2], BARK[2])
                m.face([base_snow - left, base_snow + left, twig], BARK[1])
                m.face([base_snow - left, bend, twig, bend + up*.31, base_snow + up*.21], 'c2cede', .4)
                m.face([base_snow + up*.2 - left, base_snow + up*.2 + left, twig], 'edf2ec', .4)
                continue
            m.bar([base_snow,bend,twig], [.105,.065,.016], BARK, sides=3)
            m.bar([base_snow + up*.14,bend + up*.17,twig + up*.05],
                  [.12,.16,.026], ['7e93b0','bccce4','e2eced'], .4, sides=3)
        petals = ['6c3554','a24568','d46576','f7a58a']
        pad(m, tip, (width, width * .92, 1.85), petals, 5 if wayside else 7, .55)
        sprays = 3 if wayside else 6 if distant else 7
        for j in range(sprays):
            a = j * tau / sprays + (index * .8 if wayside else 0)
            px = x + width * .86 * cos(a)
            py = y + width * .88 * sin(a)
            pz = z + m.rand.uniform(-.63, .86)
            palette = m.rand.choice([petals, ['9c3659','be5369','ee8184','ffd3a5'],
                                     ['6e3258','8b405d','dc6581','ffab99']])
            size = m.rand.uniform(.52, 1.19)
            if distant:
                cluster(m, (px,py,pz), (size, size, size * 1.18), palette, 3 if wayside else 4, .55)
            else:
                pad(m, (px,py,pz), (size, size, size * 1.18), palette, 5, .55)
            # Loose outer sprays break the contour without depending on transparency.
            for _ in range(2 if distant else 3):
                dx, dy = m.rand.uniform(-1, 1), m.rand.uniform(-1, 1)
                a = Vector((px + dx, py + dy, pz + m.rand.uniform(-.68, .93)))
                m.face([a, a + Vector((.49,.16,.21)), a + Vector((.17,-.35,.53))],
                       m.rand.choice(palette[1:]), .55)
    return m


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('output', type=Path)
    args = parser.parse_args(sys.argv[sys.argv.index('--') + 1:])
    args.output.mkdir(parents=True, exist_ok=True)
    for name, artist in [('pass-pine', old_pine), ('river-plum', flowering_plum), ('way-lantern', way_lantern),
                         ('bank-plum', lambda: flowering_plum(True)), ('sword-grass', bankside),
                         ('road-plum', lambda: flowering_plum(True, True)), ('bramble', bramble)]:
        artist().save(args.output / (name + '.glb'))
