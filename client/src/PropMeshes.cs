using Godot;

namespace Hanul.Client;

internal static class PropMeshes
{
    private static readonly Dictionary<string, ArrayMesh?> GlbMeshes = new(StringComparer.Ordinal);

    // Files from the Blender journey project have one surface, vertex dyes and a material strip in UV.x.
    internal static ArrayMesh? Journey(string name)
    {
        string path = $"res://assets/hd2d/journey/{name}.glb";
        return Godot.FileAccess.FileExists(path) && LoadGlb(path) is { } mesh && mesh.GetSurfaceCount() == 1
            ? mesh : null;
    }

    internal static ArrayMesh? LoadGlb(string path)
    {
        if (!GlbMeshes.TryGetValue(path, out ArrayMesh? mesh))
        {
            byte[] data = Godot.FileAccess.GetFileAsBytes(path);
            if (data.Length > 0)
            {
                using var gltf = new GltfDocument();
                using var state = new GltfState();
                if (gltf.AppendFromBuffer(data, "", state) == Error.Ok && state.GetMeshes() is { Count: 1 } meshes)
                {
                    mesh = meshes[0].Mesh?.GetMesh();
                }
            }
            GlbMeshes[path] = mesh;
        }

        return mesh;
    }

    internal static ArrayMesh? Load(string name, Material material)
    {
        string path = $"res://assets/hd2d/props/{name}.obj";
        if (!ResourceLoader.Exists(path) || ResourceLoader.Load<ArrayMesh>(path) is not { } source
            || source.GetSurfaceCount() != 1)
        {
            return null;
        }

        // Each scene supplies its own palette without tinting the shared import.
        var mesh = (ArrayMesh)source.Duplicate();
        mesh.SurfaceSetMaterial(0, material);
        return mesh;
    }
}
