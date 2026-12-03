using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal void AddTravelChannelBank(IReadOnlyList<(Vector2 Centre, Vector2 Radii)> pools, Vector2[] road, float width,
        Func<Vector2, bool> canPlaceBank, Func<Vector2, bool> canPlant)
    {
        (Vector2 centre, Vector2 radii) = pools[0];
        var shore = FieldSurface();
        int sections = Mathf.CeilToInt((width + 65f) / 12f);
        for (int section = 0; section < sections; section++)
        {
            float x0 = Mathf.Lerp(-32f, width + 33f, section / (float)sections);
            float x1 = Mathf.Lerp(-32f, width + 33f, (section + 1) / (float)sections);
            Band(x0, x1, 0f, 0.44f);
            Band(x0, x1, 0.44f, 1f);
        }
        // Use the same feathered ground cover as a path, with darker silt at the waterline.
        var bankMaterial = RoadMaterial("#857858", TerrainMaterial.RiverbankSilt, 0.30f);
        bankMaterial.SetShaderParameter("graded_road", true);
        bankMaterial.SetShaderParameter("verge_pigment", new Color("#495956"));
        AddFieldSurface(shore, bankMaterial);

        var ledges = new List<Transform3D>();
        var gravel = new List<Transform3D>();
        var grasses = new List<Transform3D>();
        var plants = new List<(Vector2 Feet, float Height, uint Seed)>();
        for (int section = 0; section * 27f < width - 31f; section++)
        {
            uint seed = TownGround.Hash(section, (int)centre.Y, 1297);
            float along = 28f + section * 27f + seed % 19;
            float line = ShoreY(along);
            bool moss = (seed >> 11) % 7 < 4;
            Vector2 edge = new(along, line + 2.1f + (seed >> 7) % 6);
            if (!canPlaceBank(edge))
            {
                continue;
            }

            if ((seed >> 14) % 5 < 2)
            {
                Vector2 reeds = edge + Vector2.Down * (2.7f + (seed >> 19) % 5);
                if (canPlaceBank(reeds))
                {
                    plants.Add((reeds, 8.7f + (seed >> 2) % 8, seed));
                }
            }

            float turn = (seed % 19 - 9f) * 0.081f;
            if (seed % 8 < 5)
            {
                float scale = 7.6f + (seed >> 4) % 12 * 0.61f;
                ledges.Add(FieldTransform(edge, 1.08f, new Vector3(scale, scale * 0.41f, scale * 0.63f), turn));
            }
            for (int i = 0; i < 3; i++)
            {
                Vector2 at = edge + new Vector2((i - 1) * 5.5f, 4f + i * 2.1f);
                if (!canPlaceBank(at))
                {
                    continue;
                }
                float pebble = 2.3f + (seed + (uint)(i * 7)) % 11 * 0.21f;
                gravel.Add(FieldTransform(at, 0.42f, new Vector3(pebble, pebble * 0.46f, pebble * 0.68f), turn - i));
                if (moss)
                {
                    float height = 3.2f + (seed + (uint)(i * 13)) % 6 * 0.59f;
                    grasses.Add(FieldTransform(at + Vector2.Down * (2f + i), 0f,
                        new Vector3(height * 0.84f, height, height * 0.86f), turn + i * 2.4f));
                }
            }
        }
        var willows = new List<(Vector2 Feet, float Height, uint Seed)>();
        AddTravelBankLandmarks(width, ShoreY, canPlaceBank, ledges, willows);
        AddTravelPondCover(pools, canPlant, willows, plants);
        AddTravelWillowGroves(road, canPlant, willows, grasses, ledges);
        AddOppositeTravelBank(centre, width, ShoreY, willows);
        AddWillows(willows, onField: true);
        AddFieldInstances(CliffRock("#747564"), ledges);
        AddFieldInstances(CliffRock("#a49b83"), gravel, castShadows: false);
        AddFieldInstances(GrassTuft("#607849"), grasses, castShadows: false);
        AddRiverPlantClusters(plants);

        float ShoreY(float x) => FieldTravelBank.ShoreY(centre, radii, x);

        void Band(float x0, float x1, float a, float b)
        {
            Vertex(x0, a);
            Vertex(x1, a);
            Vertex(x0, b);
            Vertex(x0, b);
            Vertex(x1, a);
            Vertex(x1, b);
        }

        void Vertex(float x, float band)
        {
            float margin = 12f + Mathf.Sin(x * 0.056f) * 3.3f + Mathf.Sin(x * 0.127f + 1.28f) * 2.5f;
            float start = -1.8f + Mathf.Sin(x * 0.14f) * 1.41f;
            Vector2 at = new(x, ShoreY(x) + Mathf.Lerp(start, margin, band));
            float cover = band < 0.01f ? 0.24f : band > 0.99f ? 0f : 0.91f;
            float dry = Mathf.SmoothStep(0.02f, 0.72f, band);
            float height = Mathf.Max(TravelChannelLevel, FieldSurfaceLevel(at)) + 0.07f;
            shore.SetColor(new Color(cover, dry, 0f));
            FieldVertex(shore, at, height);
        }
    }

    private static void AddOppositeTravelBank(Vector2 centre, float width, Func<float, float> shoreY,
        List<(Vector2 Feet, float Height, uint Seed)> willows)
    {
        // The far side is above the flood line in runs of woodland with breaks that reveal the river bend.
        for (int i = 0; i < 13; i++)
        {
            float reach = (i + 0.5f) / 13f;
            uint seed = TownGround.Hash(i, (int)centre.X, 3401);
            if ((seed >> 7) % 5 == 0)
            {
                continue;
            }
            float x = -140f + (width + 290f) * reach;
            for (int j = 0; j < 3; j++)
            {
                uint tree = TownGround.Hash((int)x, j, seed);
                float along = x + (j - 1) * 28f + tree % 13;
                float shore = 2f * centre.Y - shoreY(along);
                var root = new Vector2(along, shore - 29f - j * 13f - (tree >> 10) % 15);
                willows.Add((root, 27f + (tree >> 5) % 19, tree));
            }
        }
    }

    private void AddTravelWillowGroves(Vector2[] road, Func<Vector2, bool> canPlant,
        List<(Vector2 Feet, float Height, uint Seed)> willows, List<Transform3D> grasses, List<Transform3D> ledges)
    {
        ReadOnlySpan<(float Along, float Side)> groves =
        [
            (0.059f, 1f), (0.126f, -1f), (0.24f, 1f), (0.39f, -1f),
            (0.55f, 1f), (0.68f, -1f), (0.82f, 1f), (0.94f, -1f),
        ];
        foreach ((float along, float side) in groves)
        {
            float index = along * (road.Length - 1);
            int lower = (int)index;
            Vector2 forward = (road[lower + 1] - road[lower]).Normalized();
            Vector2 outward = new Vector2(-forward.Y, forward.X) * side;
            Vector2 edge = road[lower].Lerp(road[lower + 1], index - lower) + outward * 63f;
            uint grove = TownGround.Hash((int)edge.X, (int)edge.Y, 2109);
            for (int i = 0; i < 3; i++)
            {
                uint tree = TownGround.Hash((int)edge.X + i, (int)edge.Y, grove);
                float size = i == 0 ? 36f + tree % 9 : 24f + tree % 8;
                Vector2 at = edge + forward * ((i - 1) * 35f + tree % 8)
                    + outward * ((i == 1 ? 20f : 0f) + (tree >> 8) % 8);
                if (!canPlant(at) || !canPlant(at - outward * (size * 0.45f))
                    || willows.Exists(previous => previous.Feet.DistanceSquaredTo(at) < 29f * 29f))
                {
                    continue;
                }

                willows.Add((at, size, tree));
                for (int j = 0; j < 7; j++)
                {
                    uint tuft = TownGround.Hash((int)at.X + j, (int)at.Y, tree);
                    float radius = 6f + (tuft >> 11) % 23;
                    Vector2 foot = at + Vector2.FromAngle(tuft % 37 * (Mathf.Tau / 37f)) * radius;
                    if (canPlant(foot))
                    {
                        float height = 3.3f + (tuft >> 16) % 5 * 0.80f;
                        grasses.Add(FieldTransform(foot, 0f, new Vector3(height * 0.92f, height, height),
                            j * 2.40f));
                    }
                }
                Vector2 rock = at + outward * 8f - forward * 10f;
                if ((tree & 3u) != 0 && canPlant(rock))
                {
                    ledges.Add(FieldTransform(rock, 0.85f,
                        new Vector3(8f + tree % 6, 2.8f + (tree >> 6) % 4, 5f + (tree >> 12) % 7),
                        (tree % 28) * 0.18f));
                }
            }
        }
    }
}
