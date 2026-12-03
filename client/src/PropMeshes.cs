using Godot;

namespace Hanul.Client;

internal static class PropMeshes
{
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
