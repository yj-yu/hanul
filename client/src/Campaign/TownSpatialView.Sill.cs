using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private MultiMeshInstance3D? _sill;
    private (Building House, Vector2 Street, Vector2 Front, float Ground, int Night)? _litDoor;

    // One depth-tested batch for the active entrance. No extra lights or shadow maps.
    internal void ShowSill(Building? target, Vector2 street = default, Vector2 front = default, float moon = 0f)
    {
        if (target is not { } building || building.Shape is StructureShape.Garden or StructureShape.Tree
            || front == Vector2.Zero)
        {
            if (!_litDoor.HasValue) return;
            _sill!.Hide();
            _litDoor = null;
            _idleRenderElapsed = OutdoorIdleRenderInterval;
            return;
        }
        // One cached pose for hover, the walk and arrival. Regrade at dawn
        // and dusk without rewriting instance data on each calendar tick.
        float ground = TryTownBridgeHeight(street, out float bridge) ? bridge : Deck;
        int night = Mathf.RoundToInt(Mathf.Clamp(moon, 0f, 1f) * 16f);
        var pose = (building, street, front, ground, night);
        if (_litDoor == pose) return;
        _litDoor = pose;
        _sill ??= CreateSill();
        _sill.Show();
        _idleRenderElapsed = OutdoorIdleRenderInterval;

        // Match the doorway and stone base in AddBuilding / AddFeltDwellings.
        Rect2 lot = building.Bounds;
        bool felt = building.RoofStyle == "felt" && building.Shape is
            (StructureShape.House or StructureShape.Shop or StructureShape.Tavern);
        float level = felt ? 2.4f : 3f;
        float width = felt ? 7.2f : building.Civic || building.Open ? 10f : 7f;
        var inset = felt ? new Vector2(.427f, .427f) : new Vector2(.375f, .354f);
        var edge = Spatial(lot.GetCenter() + front * lot.Size * .5f);
        var turn = new Basis(Vector3.Up, Mathf.Atan2(front.X, front.Y));
        var entry = Spatial(lot.GetCenter() + front * lot.Size * inset);
        float leaf = (felt ? 1.1f : .45f) * (front.X == 0 ? DepthScale : 1f) + .62f;
        float recess = (edge - entry).Dot(turn.Z) - leaf;
        var foot = Spatial(street, ground);
        float across = (foot - edge).Dot(turn.X);
        float run = Mathf.Max(0f, (foot - edge).Dot(turn.Z)) * .38f;
        _sill.Transform = new Transform3D(turn, edge);
        var batch = _sill.Multimesh;
        int count = 0;
        void Piece(float x, float y, float z, float w, float h, float d, Color paint)
        {
            var size = new Vector3(w, h, d);
            batch.SetInstanceTransform(count, new Transform3D(Basis.Identity.ScaledLocal(size), new Vector3(x, y, z)));
            batch.SetInstanceColor(count++, paint);
        }

        // The opening stays behind the hanging cloth and the lintel. An
        // open stall gets a pool on its plinth, never a door in midair.
        float dusk = night / 16f;
        Color light = new Color("#fff1b2").Lerp(new Color("#ffdc89"), dusk);
        Color amber = new Color("#edab55").Lerp(new Color("#fba043"), dusk);
        Color stone = new Color("#a98a71").Lerp(new Color("#564354"), dusk);
        if (!building.Open)
        {
            float height = felt ? 9.2f : 10.3f;
            float mid = felt ? 7.5f : 8.3f;
            Piece(0, mid, -recess, width * .62f, height, .16f, amber);
            Piece(0, mid, -recess + .12f, width * .33f, height - .6f, .16f, light);
        }
        Piece(0, level + .18f, -recess, width, .44f, .92f, light);
        if (recess > 0f)
        {
            for (int i = 0; i < 2; i++)
            {
                float z = recess * (-.75f + .5f * i);
                float span = width + 1f + i * 2f;
                Piece(0, level + .06f, z, span, .12f, recess * .5f, stone.Lerp(amber, .61f - .22f * i));
                Piece(0, level + .15f, z, span * .54f, .10f, recess * .5f, amber.Lerp(light, .67f - .39f * i));
            }
        }

        // Even footprints put the walkable street tile half a tile off centre.
        // Flare the two treads towards it, stopping before the actor's feet.
        for (int i = 0; i < 2 && run > 0f; i++)
        {
            float height = Mathf.Lerp(level, foot.Y, (i + 1) / 3f);
            float x = across * (.24f + .39f * i);
            float z = run * (i + .5f);
            float span = width + 5f + 2f * i;
            Piece(x, (height + Deck) * .5f, z, span, height - Deck, run, stone.Darkened(.31f));
            Piece(x, height + .08f, z, span + .5f, .20f, run, stone.Lerp(amber, .30f - .22f * i));
            Piece(x, height + .20f, z, span * .63f, .12f, run, stone.Lerp(amber, .86f - .39f * i));
            Piece(x, height + .15f, run * (i + 1), span, .38f, .64f, stone.Lerp(amber, .53f - .28f * i));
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
                InstanceCount = 15, // 2 door, 1 sill, 4 landing, 8 treads
            },
        };
        _viewport.AddChild(sill);
        return sill;
    }
}
