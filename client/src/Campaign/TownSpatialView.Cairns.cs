using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private void AddMountainCairns(FieldRelief relief)
    {
        const string path = "res://assets/town/outdoors/mountain-cairn.glb";
        if (LoadFixtureMesh(path) is not { } mesh)
        {
            return;
        }
        if (mesh.SurfaceGetMaterial(0) is BaseMaterial3D stone)
        {
            stone.VertexColorUseAsAlbedo = true;
        }

        var placements = new List<Transform3D>(relief.Cairns.Length);
        foreach (FieldRelief.Cairn cairn in relief.Cairns)
        {
            placements.Add(FieldTransform(cairn.Feet, 0.08f, Vector3.One * cairn.Scale, cairn.Yaw));
        }
        if (AddFieldInstances(mesh, placements) is { } instances)
        {
            instances.Name = "MountainCairns";
        }
    }
}
