using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private MeshInstance3D? _tideStaffIndicator;

    internal static float TideStaffRise(int tide) => 8.2f + 15.5f * (tide / 1000f);

    internal void PresentTideStaff(Vector2? foot)
    {
        _tideStaffIndicator = null;
        const string path = "res://assets/town/outdoors/haein-tide-staff.glb";
        if (foot is not { } point || LoadFixtureMesh(path) is not { } mesh)
        {
            return;
        }
        if (mesh.SurfaceGetMaterial(0) is BaseMaterial3D pigment)
        {
            pigment.VertexColorUseAsAlbedo = true;
        }

        var post = new MeshInstance3D { Name = "HaeinTideStaff", Mesh = mesh, Position = Spatial(point, Deck) };
        _fortifications.AddChild(post);
        var slider = new BoxMesh { Size = new Vector3(6.3f, 1.6f, 4.9f), Material = FieldMaterial(new Color("#d49a59")) };
        _tideStaffIndicator = new MeshInstance3D
        {
            Name = "TideStaffIndicator",
            Mesh = slider,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        post.AddChild(_tideStaffIndicator);
    }

    internal void UpdateTideStaff(int tide)
    {
        if (_tideStaffIndicator is { } indicator)
        {
            indicator.Position = Vector3.Up * TideStaffRise(tide);
        }
    }
}
