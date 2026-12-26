using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private MultiMeshInstance3D? _sill;
    private Building? _litDoor;

    // One depth-tested batch for the active entrance. No extra lights or shadow maps.
    internal void ShowSill(Building? target, Vector2 street = default, Vector2 front = default)
    {
        if (target is not { } building || building.Shape is StructureShape.Garden or StructureShape.Tree)
        {
            if (_litDoor.HasValue) _sill!.Hide();
            _litDoor = null;
            return;
        }
        if (_litDoor == building) return;
        _litDoor = building;
        _sill ??= CreateSill();
        _sill.Show();

        // Match the doorway and stone base in AddBuilding / AddFeltDwellings.
        Rect2 lot = building.Bounds;
        bool felt = building.RoofStyle == "felt" && building.Shape is
            (StructureShape.House or StructureShape.Shop or StructureShape.Tavern);
        float level = felt ? 2.4f : 3f;
        float width = building.Civic ? 10f : 7f;
        var inset = felt ? new Vector2(.427f, .427f) : new Vector2(.375f, .354f);
        var edge = Spatial(lot.GetCenter() + front * lot.Size * .5f);
        var turn = new Basis(Vector3.Up, Mathf.Atan2(front.X, front.Y));
        var entry = Spatial(lot.GetCenter() + front * lot.Size * inset);
        float leaf = (felt ? 1.1f : .45f) * (front.X == 0 ? DepthScale : 1f) + .62f;
        float recess = (edge - entry).Dot(turn.Z) - leaf;
        var foot = GroundActorSpatial(street);
        float across = (foot - edge).Dot(turn.X);
        float run = (foot - edge).Dot(turn.Z) * .36f;
        _sill.Transform = new Transform3D(turn, edge);
        var batch = _sill.Multimesh;
        int count = 0;
        void Piece(float x, float y, float z, float w, float h, float d, Color paint)
        {
            var size = new Vector3(w, h, d);
            batch.SetInstanceTransform(count, new Transform3D(Basis.Identity.ScaledLocal(size), new Vector3(x, y, z)));
            batch.SetInstanceColor(count++, paint);
        }

        // Light escapes between the leaves, then falls off across the landing.
        if (!building.Open)
            Piece(0, level + 4.7f, -recess, 1.0f, 9.4f, .24f, new Color("#dfb476"));
        Piece(0, level + .10f, -recess, width, .32f, .85f, new Color("#d79a60"));
        if (recess > 0f)
        {
            Piece(0, level + .06f, -recess * .75f, width, .10f, recess * .5f, new Color("#b78763"));
            Piece(0, level + .06f, -recess * .25f, width + 1f, .10f, recess * .5f, new Color("#9b7563"));
        }

        // Even footprints put the walkable street tile half a tile off centre.
        // Flare the two treads towards it, stopping before the actor's feet.
        for (int i = 0; i < 2; i++)
        {
            float height = Mathf.Lerp(level, foot.Y, (i + 1) / 3f);
            float x = across * (.22f + .28f * i);
            float span = width + 6f + 2f * i;
            Piece(x, height * .5f, run * (i + .5f), span, height, run, new Color("#443849"));
            Piece(x, height + .09f, run * (i + .5f), span + .5f, .22f, run,
                i == 0 ? new Color("#866862") : new Color("#6d5857"));
            Piece(x, height + .12f, run * (i + 1), span, .38f, .7f,
                i == 0 ? new Color("#b58a69") : new Color("#96725d"));
        }
        batch.VisibleInstanceCount = count;
    }

    private MultiMeshInstance3D CreateSill()
    {
        var material = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            VertexColorIsSrgb = true,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        };
        var sill = new MultiMeshInstance3D
        {
            Name = "StreetSill",
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Multimesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                Mesh = new BoxMesh { Size = Vector3.One, Material = material },
                InstanceCount = 10,
            },
        };
        _viewport.AddChild(sill);
        return sill;
    }
}
