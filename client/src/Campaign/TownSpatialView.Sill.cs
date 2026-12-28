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
        float run = Mathf.Max(0f, (foot - edge).Dot(turn.Z)) * .76f / TreadCount;
        _sill.Transform = new Transform3D(turn, edge);
        var batch = _sill.Multimesh;
        int count = 0;
        void Piece(float x, float y, float z, float w, float h, float d, Color paint, bool? exit = null)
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
        var wood = DoorMaterials(building.Shape, dusk);
        float frontage = front.X == 0f ? lot.Size.X : lot.Size.Y * DepthScale;
        if (!building.Open)
        {
            float height = felt ? 9.2f : 10.3f;
            float mid = felt ? 7.5f : 8.3f;
            Piece(0, mid, -recess, width * .81f, height, .16f, amber);
            Piece(0, mid, -recess + .12f, width * .47f, height - .6f, .16f, light);
            if (!felt)
            {
                float hinge = width * .5f + .85f;
                float scale = Mathf.Min(.6f, (frontage * .42f - hinge) / 15f);
                FoldDoorLeaves(Piece, wood, building.Shape, hinge, level, .12f - recess, scale, height / 13.8f);
            }
        }
        Piece(0, level + .18f, -recess, width, .44f, .92f, light);
        if (recess > .12f)
        {
            for (int i = 0; i < 2; i++)
            {
                float z = recess * (-.75f + .5f * i);
                float span = width + 1f + i * 2f;
                Piece(0, level + .07f, z, span, .14f, recess * .5f - .06f, wood.Beam.Lerp(wood.Leaf, .6f));
                Piece(0, level + .15f, z, span * .59f, .10f, recess * .5f, amber.Lerp(light, .67f - .39f * i));
            }
            // Return each rail to the building's own outer pillar. A
            // narrow lot or a tent has no spare bay beside the doorway.
            float post = width * .5f + 5f;
            float length = frontage * .42f - post;
            if (!felt && length > 3f && recess > 2.5f)
                for (int side = -1; side <= 1; side += 2)
                {
                    float mid = side * (post + length * .5f);
                    Piece(side * post, level + .4f, -1.15f, 2.55f, .87f, 2.45f, wood.Stone);
                    Piece(side * post, level + 2.1f, -1.15f, 1.6f, 3f, 1.6f, wood.Beam);
                    Piece(side * post, level + 3.72f, -1.15f, 2.1f, .6f, 2.1f, wood.Leaf.Lightened(.13f));
                    Piece(mid, level + 1.25f, -1.15f, length, .65f, .86f, wood.Beam);
                    Piece(mid, level + 2.85f, -1.15f, length, .75f, 1.08f, wood.Leaf);
                }
        }

        // Keep the four noses on the same side of the last street tile
        // as the house, even when the door is half a tile off the axis.
        for (int i = 0; i < TreadCount && run > 0f; i++)
        {
            float height = Mathf.Lerp(level, foot.Y, (i + 1f) / (TreadCount + 1f));
            float x = across * ((i + .5f) / TreadCount);
            float z = run * (i + .5f);
            float span = width + 5f + i;
            float glow = 1f - i / (float)TreadCount;
            DoorTread(Piece, i, x, z, span, run, Deck, height, wood.Stone.Lerp(amber, .42f * glow),
                wood.Stone.Lightened(.21f).Lerp(wood.Pin, .66f * glow));
            Piece(x, height + .08f, z, span * .52f, .09f, run * .88f,
                wood.Stone.Lerp(amber, .84f * glow));
            if (i == TreadCount - 1)
                Piece(x, foot.Y, z + run * .5f, span + 1.1f, .08f, run, wood.Iron.Darkened(.19f));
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
                InstanceCount = 66, // 28 leaf and jamb parts, 7 landing, 10 rail, 21 stair and shadow.
            },
        };
        _viewport.AddChild(sill);
        return sill;
    }
}
