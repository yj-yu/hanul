"""Run in factory Blender: --background --python amanagi_tea_counter.py -- OUTPUT_DIR."""

import argparse
import json
from math import cos, pi, sin, tau
from pathlib import Path
import struct
import sys

import bpy
from mathutils import Vector


VERTICES, FACES, SLOTS = [], [], []


def loft(rings, material, *, caps=True):
    width = len(rings[0])
    points = [point for ring in rings for point in ring]
    offset = len(VERTICES)
    VERTICES.extend(points)
    tail = len(points) - width
    faces = []
    if caps:
        faces += [tuple(range(width-1,-1,-1)), tuple(tail+i for i in range(width))]
    for row in range(0, tail, width):
        for col in range(width):
            a, b = row+col, row+(col+1)%width
            faces.append((a,b,b+width,a+width))
    FACES.extend(tuple(i+offset for i in face) for face in faces)
    SLOTS.extend([material]*len(faces))


def box(x, y, rings, pigment):
    loft([[(x + dx*w/2, y + dy*d/2, z)
           for dx,dy in ((-1,-1),(1,-1),(1,1),(-1,1))]
          for z,w,d in rings],pigment)


def block(x,y,z,w,d,h,pigment):
    box(x,y,((z,w,d),(z+h,w,d)),pigment)


def vessel(x,y,profiles,pigment,sides=8, *, caps=True):
    loft([[(x+r*cos(i*tau/sides),y+r*sin(i*tau/sides),z) for i in range(sides)]
          for z,r in profiles],pigment,caps=caps)


def tube(points,radii,pigment,sides=5):
    rings = [
        [(x-sin(heading)*radius*cos(i*tau/sides), y-radius*sin(i*tau/sides),
          z+cos(heading)*radius*cos(i*tau/sides)) for i in range(sides)]
        for (x,y,z,heading),radius in zip(points,radii,strict=True)
    ]
    loft(rings,pigment)


def tea_counter():
    # Blender -Y maps to Godot +Z. Centre of footprint sits at Y=0 in glTF.
    block(0,0,0,35,7.15,1.0,0)
    block(0,.35,1.0,35,7.25,6.8,0)
    block(0,0,7.8,36.8,7.8,0.6,1)
    # Five raised cedar panels, one muted edge on each.
    for i in range(5):
        x = -13.2 + i*6.6
        block(x,-3.36,1.15,6.29,.81,6.35,1 if i%2 else 2)
        block(x-2.63,-3.79,1.8,.23,.1,4.7,1)
    for x in (-17.75,17.75):
        block(x,-3.37,0,2.05,1.17,8.8,1)
    box(0,0,((8.4,38.7,8.6),(8.59,40,9.7),(9.56,40,9.7),(9.75,39.4,9.18)),2)
    # A slim near edge cap and two uneven board seams.
    block(0,-4.44,8.82,39.35,.34,.52,1)
    for y in (-1.48,1.52):
        block(0,y,9.751,37.3,.065,.018,1)

    # Low cast iron tea kettle, offset left and back from the innkeeper's hands.
    x, y = -12.0, 1.15
    vessel(x,y,((9.75,1.40),(9.94,1.70),(10.60,1.95),(11.27,1.87),
                (11.88,1.37),(12.02,1.02)),3,10)
    vessel(x,y,((11.97,1.10),(12.07,1.17),(12.28,.73),(12.48,.35)),3,8)
    vessel(x,y,((12.45,.28),(12.70,.39),(12.83,.27)),6,6)
    tube(((-10.53,y,10.62,0),(-9.57,y,10.94,.61),(-9.00,y,11.46,.89),
          (-8.83,y,11.86,1.15)),(.44,.32,.24,.20),3)
    # Sanded bronze handle rides a low arch; flattened loops need only five facets.
    arc=[]
    for step in range(7):
        angle = pi - step*pi/6
        arc.append((x+1.49*cos(angle),y+.13,11.45+2.08*sin(angle),angle-pi/2))
    tube(tuple(arc),(.16,)*len(arc),6,4)

    # A thin dark cedar tea tray with two empty sea-glazed porcelain cups.
    box(8.8,-.49,((9.75,12.3,5.0),(9.87,12.7,5.25),(10.02,12.5,5.05)),1)
    for cx, cy in ((6.0,-1.02),(10.05,.40)):
        vessel(cx,cy,((10.02,.59),(11.05,.89),(11.24,.94),
                      (11.31,.87),(11.20,.73),(10.38,.44)),4,6)
        vessel(cx,cy,((11.12,.944),(11.29,.954),(11.33,.88)),5,6,caps=False)
    # A narrow folded ochre linen wipe rests beside the closer cup.
    block(13.22,-1.34,10.02,1.8,1.2,.15,6)


def new_material(name,rgb,roughness,metal=0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    mat.diffuse_color = (*rgb,1)
    shader = mat.node_tree.nodes["Principled BSDF"]
    shader.inputs["Base Color"].default_value = (*rgb,1)
    shader.inputs["Roughness"].default_value = roughness
    shader.inputs["Metallic"].default_value = metal
    return mat


def finish(out):
    mesh = bpy.data.meshes.new("Amanagi cedar teahouse counter")
    mesh.from_pydata(VERTICES,[],FACES)
    assert not mesh.validate(), "Invalid counter mesh"
    mesh.update()
    palette=(
        ("Deep seasoned cedar",(.095,.042,.023),.93),
        ("Dark lacquered cedar",(.133,.058,.029),.80),
        ("Aged honey cedar",(.195,.091,.043),.80),
        ("Low wrought iron kettle",(.075,.085,.091),.62,.50),
        ("Sea-glazed stoneware",(.095,.285,.238),.66),
        ("Pale blue-green glaze lip",(.156,.39,.33),.57),
        ("Muted warm fittings",(.32,.213,.087),.74,.20),
    )
    for row in palette:
        mesh.materials.append(new_material(*row))
    for face,pigment in zip(mesh.polygons,SLOTS,strict=True):
        face.material_index=pigment
    prop=bpy.data.objects.new("Amanagi tea counter",mesh)
    bpy.context.collection.objects.link(prop)
    prop.select_set(True)
    bpy.context.view_layer.objects.active=prop
    asset=out/"amanagi-tea-counter.glb"
    bpy.ops.export_scene.gltf(filepath=str(asset),use_selection=True,export_format="GLB")
    data=asset.read_bytes()
    gltf=json.loads(data[20:20+struct.unpack_from("<I",data,12)[0]])
    primitives=gltf["meshes"][0]["primitives"]
    accessors=gltf["accessors"]
    triangles=sum(accessors[p["indices"]]["count"]//3 for p in primitives)
    coordinates=[accessors[p["attributes"]["POSITION"]] for p in primitives]
    low=[min(entry["min"][i] for entry in coordinates) for i in range(3)]
    high=[max(entry["max"][i] for entry in coordinates) for i in range(3)]
    assert len(gltf["nodes"])==len(gltf["meshes"])==1 and not gltf.get("textures")
    assert triangles<800 and 6<=len(primitives)<=8 and low[1]==0.0 and 38<=high[0]-low[0]<=42
    print(f"{triangles} triangles, {len(primitives)} surfaces; glTF bounds {low} through {high}")


def aim(obj,target):
    obj.rotation_euler=(Vector(target)-obj.location).to_track_quat("-Z","Y").to_euler()


def area(name,at,color,energy,size):
    data=bpy.data.lights.new(name,"AREA")
    data.color,data.energy,data.size=color,energy,size
    node=bpy.data.objects.new(name,data)
    bpy.context.collection.objects.link(node)
    node.location=at
    aim(node,(0,0,6))


def preview(out):
    scene=bpy.context.scene
    scene.world=bpy.data.worlds.new("Tea-room ambient")
    scene.world.use_nodes=True
    sky=scene.world.node_tree.nodes["Background"]
    sky.inputs[0].default_value=(.25,.196,.155,1)
    sky.inputs[1].default_value=.44
    area("Paper shoji key",(-27,-23,32),(1,.91,.77),16200,24)
    area("Harbour bounce",(22,11,25),(.75,.87,1),9900,18)
    bpy.ops.mesh.primitive_plane_add(size=100,location=(0,0,-.03))
    floor=bpy.context.object
    floor.data.materials.append(new_material("Warm oat-plank preview",(.25,.183,.111),.96))
    camera=bpy.data.objects.new("Tea room camera",bpy.data.cameras.new("Tea room camera"))
    bpy.context.collection.objects.link(camera)
    camera.location=(22,-38,33)
    aim(camera,(0,0,6))
    camera.data.type,camera.data.ortho_scale="ORTHO",53
    scene.camera=camera
    scene.render.engine="CYCLES"
    scene.cycles.samples,scene.cycles.use_denoising=22,True
    scene.render.resolution_x,scene.render.resolution_y=560,400
    scene.render.image_settings.color_mode="RGBA"
    scene.render.filepath=str(out/"amanagi-tea-counter-preview.png")
    bpy.ops.render.render(write_still=True)
    floor.hide_render=True
    scene.render.film_transparent=True
    camera.location=(2.8,-43,35)
    aim(camera,(0,0,5.5))
    camera.data.ortho_scale=49
    scene.render.resolution_x,scene.render.resolution_y=480,240
    scene.render.filepath=str(out/"amanagi-tea-counter-flat-render.png")
    bpy.ops.render.render(write_still=True)


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output",type=Path)
    out=parser.parse_args(sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else []).output.resolve()
    out.mkdir(parents=True,exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    tea_counter()
    finish(out)
    preview(out)


if __name__=="__main__":
    main()
