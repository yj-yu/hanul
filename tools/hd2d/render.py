"""Render CC0 glTF props to transparent, nearest-filtered Godot sprites."""

import argparse
from hashlib import file_digest
import json
from math import cos, radians, sin
from pathlib import Path
import sys
from urllib.parse import unquote, urlsplit

import bpy
from bpy_extras.object_utils import world_to_camera_view
from mathutils import Vector


def source_hashes(source):
    def sha256(path):
        with path.open("rb") as stream:
            return file_digest(stream, "sha256").hexdigest()

    hashes = {source.name: sha256(source)}
    if source.suffix.lower() == ".gltf":
        document = json.loads(source.read_text(encoding="utf-8-sig"))
        for resource in document.get("buffers", []) + document.get("images", []):
            uri = resource.get("uri")
            if not uri or uri.startswith("data:"):
                continue
            url = urlsplit(uri)
            relative = Path(unquote(url.path))
            if url.scheme or url.netloc or relative.is_absolute():
                raise ValueError(f"{source}: expected a local relative glTF resource: {uri}")
            hashes[relative.as_posix()] = sha256(source.parent / relative)
    return hashes


def ground_anchor(meshes):
    # Use points near the actual base, so an overhanging roof or canopy does
    # not pull the estimated placement origin away from its support.
    vertices = [
        obj.matrix_world @ vertex.co
        for obj in meshes
        for vertex in obj.data.vertices
    ]
    low = min(point.z for point in vertices)
    high = max(point.z for point in vertices)
    limit = low + max((high - low) * 0.02, 0.000001)
    support = [point for point in vertices if point.z <= limit]
    return Vector((
        (min(point.x for point in support) + max(point.x for point in support)) / 2,
        (min(point.y for point in support) + max(point.y for point in support)) / 2,
        low,
    ))


def render(source, target, size, yaw, write_metadata):
    hashes = source_hashes(source) if write_metadata else None
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(source))
    meshes = [
        obj for obj in bpy.context.scene.objects
        if obj.type == "MESH" and obj.data.vertices
    ]
    corners = [
        obj.matrix_world @ Vector(point)
        for obj in meshes
        for point in obj.bound_box
    ]
    if not corners:
        raise ValueError(f"{source}: no meshes")

    angle = radians(yaw)
    direction = Vector((sin(angle), -cos(angle), 0.82)).normalized()
    rotation = direction.to_track_quat("Z", "Y")
    projected = [rotation.inverted() @ point for point in corners]
    low = Vector(tuple(min(point[i] for point in projected) for i in range(3)))
    high = Vector(tuple(max(point[i] for point in projected) for i in range(3)))
    center = rotation @ ((low + high) / 2)
    span = max(high.x - low.x, high.y - low.y, 0.001)
    distance = max(span, high.z - low.z, 1) * 3

    camera_data = bpy.data.cameras.new("Prop camera")
    camera = bpy.data.objects.new("Prop camera", camera_data)
    scene = bpy.context.scene
    scene.collection.objects.link(camera)
    camera.location = center + direction * distance
    camera.rotation_euler = rotation.to_euler()
    camera_data.type = "ORTHO"
    camera_data.ortho_scale = span * 1.20
    camera_data.clip_start = distance / 1000
    camera_data.clip_end = distance * 4
    scene.camera = camera

    scene.render.engine = "BLENDER_WORKBENCH"
    shading = scene.display.shading
    shading.light = "STUDIO"
    shading.color_type = "TEXTURE"
    shading.show_cavity = True
    shading.cavity_type = "BOTH"
    shading.show_shadows = True
    scene.render.film_transparent = True
    scene.render.resolution_x = scene.render.resolution_y = size
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.filepath = str(target)
    if write_metadata:
        bpy.context.view_layer.update()
        anchor = world_to_camera_view(scene, camera, ground_anchor(meshes))
        metadata = {
            "version": 1,
            "sprite": target.name,
            "size_px": [size, size],
            "ground_anchor_px": [round(anchor.x * size, 3), round((1 - anchor.y) * size, 3)],
            "pixels_per_blender_unit": round(size / camera_data.ortho_scale, 6),
            "camera_yaw_degrees": yaw,
            "blender_version": bpy.app.version_string,
            "sources_sha256": hashes,
        }
    bpy.ops.render.render(write_still=True)
    if write_metadata:
        sidecar = target.with_suffix(".png.json")
        sidecar.write_text(json.dumps(metadata, indent=2, sort_keys=True) + "\n", encoding="utf-8")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--input", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--size", type=int, choices=(32, 48, 64, 96, 128), default=64)
    parser.add_argument("--yaw", type=float, default=35)
    parser.add_argument("--write-metadata", action="store_true")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    source = args.input.resolve()
    extensions = {".glb", ".gltf"}
    if source.is_dir():
        models = sorted(
            path for path in source.rglob("*")
            if path.is_file() and path.suffix.lower() in extensions
        )
    else:
        models = [source] if source.is_file() and source.suffix.lower() in extensions else []
    if not models:
        parser.error("input must contain at least one .glb or .gltf file")
    output = args.output.resolve()
    for model in models:
        relative = model.relative_to(source) if source.is_dir() else Path(model.name)
        # Retain the source extension so foo.glb and foo.gltf can coexist.
        target = output / relative.with_name(relative.name + ".png")
        target.parent.mkdir(parents=True, exist_ok=True)
        render(model, target, args.size, args.yaw, args.write_metadata)


if __name__ == "__main__":
    main()
