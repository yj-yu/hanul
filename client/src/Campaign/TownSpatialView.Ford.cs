using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const float FordWaterLevel = TravelChannelLevel + 0.13f;

    internal void AddFordCrossing(FieldFord ford, float height)
    {
        // A distributary of the travel channel runs at floodplain level, unlike
        // a regional river that cuts deep into a valley. Hide its head in the
        // main current and carry the tail beyond the navigable field.
        using var stream = FieldSurface();
        using var shoal = FieldSurface();
        var plants = new List<(Vector2 Feet, float Height, uint Seed)>();
        var stones = new List<Transform3D>();
        for (int i = 0; ford.Head + i * 6f < height + 380f; i++)
        {
            float y = ford.Head + i * 6f;
            Vector2 a = new(ford.CentreAt(y), y);
            Vector2 b = new(ford.CentreAt(y + 6f), y + 6f);
            float aw = ford.HalfWidthAt(y);
            float bw = ford.HalfWidthAt(y + 6f);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 outwards = Vector2.Right * side;
                Vector2 left = a + outwards * aw;
                Vector2 right = b + outwards * bw;
                FieldBand(stream, a, a + outwards * (aw - 13f), b, b + outwards * (bw - 13f), 1f, 1f, FordWaterLevel);
                // At the mouth the bed is as deep as the parent stream.
                float edge = 1f - Mathf.SmoothStep(ford.Head, ford.Head + 21f, y);
                FieldBand(stream, left - outwards * 13f, left, right - outwards * 13f, right, 1f, edge, FordWaterLevel);
                if (y < ford.Head + 18f) continue;
                FieldBand(shoal, left, left + outwards * 3f, right, right + outwards * 3f, 0.42f, 1f, 0.29f);
                FieldBand(shoal, left + outwards * 3f, left + outwards * 10f,
                    right + outwards * 3f, right + outwards * 10f, 1f, 0f, 0.29f);
                if (y > height + 72f || ford.Deck.Grow(14f).HasPoint(left)) continue;
                uint seed = TownGround.Hash(i, side, 7521);
                float r = 1.5f + (seed % 23) * 0.14f;
                if (seed % 3 != 0)
                    stones.Add(FieldTransform(left + outwards * 1.3f, 0.34f, new Vector3(r, r * 0.53f, r * 1.18f), i));
                if (seed % 4 == 0 && Mathf.Abs(y - ford.LandingY) > 17f)
                    plants.Add((left + outwards * 3f, 6f + seed % 6, seed));
            }
        }
        stream.Index();
        shoal.Index();
        AddFieldSurface(stream, WaterMaterial(new Color("#406e67"), hasShore: true, flow: 2.3f, direction: Vector2.Right,
            bed: TerrainMaterial.RiverPebbles, sideChannel: true, coastalOptics: true, reflectLamps: true));
        var silt = RoadMaterial("#927f65", TerrainMaterial.RiverbankSilt, 0.42f);
        silt.SetShaderParameter("graded_road", true);
        silt.SetShaderParameter("verge_pigment", new Color("#506252"));
        AddFieldSurface(shoal, silt);
        AddFieldInstances(CliffRock("#848070"), stones, castShadows: false);
        AddRiverPlantClusters(plants);
        float mouth = ford.Head + 19f;
        AddRiverRiffle(new Vector2(ford.CentreAt(mouth), mouth), Vector2.Down, 26f, FordWaterLevel);
        AddFieldBridge(ford.Deck);
        AddFieldBridgeWakes(new FieldRiverChannel(ford.CentreAt, ford.HalfWidthAt), FordWaterLevel);
    }

    internal sealed record FordFlag(Node3D Mast, Node3D Carp);

    internal FordFlag AddFordFlag(Vector2 feet)
    {
        var mast = new Node3D { Position = GroundSpatial(feet) + Vector3.Left * 7f };
        _fortifications.AddChild(mast);
        Material cane = FieldMaterial(new Color("#825731"));
        Material gold = FieldMaterial(new Color("#ffc150"));
        Material silk = FieldMaterial(new Color("#ed4929"));
        AddPiece(mast, Vector3.Up * 14.5f, new Vector3(1.3f, 29f, 1.3f), cane);
        AddPiece(mast, Vector3.Up * 29.3f, new Vector3(2.1f, 2f, 2.1f), gold);
        var carp = new Node3D { Position = Vector3.Up * 24f };
        mast.AddChild(carp);
        AddPiece(carp, new Vector3(7f, 0f, 0f), new Vector3(11f, 6.4f, 2.9f), silk);
        AddPiece(carp, new Vector3(1.4f, 0f, 0f), new Vector3(1.6f, 7.4f, 3.2f), gold);
        AddPiece(carp, new Vector3(6.6f, -2.9f, 0f), new Vector3(9f, 2.1f, 3.1f), gold);
        AddPiece(carp, new Vector3(4.7f, 0.6f, 0f), new Vector3(3.1f, 3.1f, 3.3f), FieldMaterial(new Color("#fff1cd")));
        AddPiece(carp, new Vector3(4.4f, 0.6f, 0f), new Vector3(1.7f, 1.7f, 3.7f), FieldMaterial(new Color("#272430")));
        for (int side = -1; side <= 1; side += 2)
        {
            AddPiece(carp, new Vector3(9f, 0.4f, side * 1.6f), new Vector3(1.2f, 4f, 0.6f), gold, -0.32f);
            AddPiece(carp, new Vector3(15f, side * 2f, 0f), new Vector3(7f, 2.9f, 1.8f), silk, side * 0.39f);
        }
        return new FordFlag(mast, carp);
    }

    internal void FlyFordFlag(FordFlag flag, Vector2 feet, bool carrying, float seconds)
    {
        flag.Mast.Position = GroundActorSpatial(feet, carrying ? 3f : 0f) + Vector3.Left * (carrying ? 4f : 7f);
        if (UiFx.Still || GameOptions.LowGraphics) seconds = 0f;
        flag.Carp.Rotation = new Vector3(0f, 0.28f + 0.17f * Mathf.Sin(seconds * 3.1f), -0.15f + 0.10f * Mathf.Sin(seconds * 4.7f));
    }
}
