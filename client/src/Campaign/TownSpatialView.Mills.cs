using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string TideMillPath = "res://assets/town/outdoors/tide-mill.glb";
    private const string WindMillPath = "res://assets/town/outdoors/wind-mill.glb";

    private sealed record MillArt(ArrayMesh Building, ArrayMesh Rotor, Vector3 Axle);

    private static readonly Dictionary<string, MillArt?> MillMeshes = new(StringComparer.Ordinal);
    private readonly List<(MeshInstance3D Model, float Speed)> _millRotors = new();

    private bool AddWorkingMill(Vector2 feet, bool water, uint variation)
    {
        string path = water ? TideMillPath : WindMillPath;
        if (!MillMeshes.TryGetValue(path, out MillArt? art))
        {
            art = ReadMill(path);
            MillMeshes.Add(path, art);
        }
        if (art is null)
        {
            return false;
        }

        var building = new MeshInstance3D
        {
            Name = water ? "TideMill" : "WindMill",
            Mesh = art.Building,
            Position = Spatial(feet, Deck),
            Scale = Vector3.One * (water ? 1f : 1.55f),
        };
        var rotor = new MeshInstance3D
        {
            Name = "Rotor",
            Mesh = art.Rotor,
            Position = art.Axle,
            Rotation = Vector3.Back * (variation % 63 * 0.10f),
        };
        building.AddChild(rotor);
        _fortifications.AddChild(building);
        _millRotors.Add((rotor, water ? 0.48f : -0.67f));
        return true;
    }

    private void SpinTownMills(float delta)
    {
        foreach ((MeshInstance3D rotor, float speed) in _millRotors)
        {
            rotor.RotateZ(speed * delta);
        }
    }

    private static MillArt? ReadMill(string path)
    {
        byte[] data = Godot.FileAccess.GetFileAsBytes(path);
        if (data.Length == 0)
        {
            return null;
        }

        using var document = new GltfDocument();
        using var state = new GltfState();
        if (document.AppendFromBuffer(data, string.Empty, state) != Error.Ok)
        {
            return null;
        }

        var meshes = state.GetMeshes();
        ArrayMesh? building = null;
        ArrayMesh? wheel = null;
        Vector3 axle = Vector3.Zero;
        foreach (GltfNode node in state.GetNodes())
        {
            if (node.Mesh < 0 || node.Mesh >= meshes.Count)
            {
                continue;
            }

            if (node.OriginalName == "Rotor")
            {
                wheel = meshes[node.Mesh].Mesh?.GetMesh();
                axle = node.Position;
            }
            else if (node.OriginalName is "TideMill" or "WindMill")
            {
                building = meshes[node.Mesh].Mesh?.GetMesh();
            }
        }
        return building is not null && wheel is not null ? new MillArt(building, wheel, axle) : null;
    }
}
