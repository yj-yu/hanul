using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal void AddFieldUnderstory(IReadOnlyList<GroundArt.Decoration> decorations)
    {
        var wood = new List<Transform3D>();
        var green = new List<Transform3D>();
        var caps = new List<Transform3D>();
        var ferns = new List<Transform3D>();
        foreach (GroundArt.Decoration piece in decorations)
        {
            if (HasFieldMesh(piece))
            {
                continue;
            }

            Vector2 at = piece.Feet;
            uint roll = TownGround.Hash((int)at.X, (int)at.Y, 423);
            float turn = roll % 41 * 0.15f;
            if (piece.Name.Contains("stump") || piece.Name.Contains("log") || piece.Name.Contains("wood"))
            {
                wood.Add(FieldTransform(at, 1.6f, new Vector3(5.3f, 3.8f, 4.5f), turn));
            }
            else if ((_fieldBiome is Terrain.Forest or Terrain.Jungle) && roll % 3 == 0
                && !piece.Name.Contains("mushroom") && !piece.Name.Contains("flower"))
            {
                float scale = 0.77f + (roll % 16) * 0.043f;
                ferns.Add(FieldTransform(at, 0.10f, new Vector3(scale, scale, scale), turn));
            }
            else
            {
                bool bloom = piece.Name.Contains("mushroom") || piece.Name.Contains("flower");
                for (int i = 0; i < 4; i++)
                {
                    Vector2 position = at + Vector2.FromAngle(turn + i * 2.4f) * (1f + i);
                    float height = 1.7f + (roll + (uint)i) % 4 * 0.42f;
                    green.Add(FieldTransform(position, height * 0.49f, new Vector3(1.4f, height, 1.3f), turn));
                    if (bloom && i != 3)
                    {
                        caps.Add(FieldTransform(position, height + 0.15f, new Vector3(2.1f, 1.2f, 2.1f), turn));
                    }
                }
            }
        }
        AddFieldInstances(new CylinderMesh { TopRadius = 0.4f, BottomRadius = 0.5f, Height = 1f, RadialSegments = 7,
            Material = FieldMaterial(new Color("#765641")) }, wood);
        AddFieldInstances(new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.5f, Height = 1f, RadialSegments = 4,
            Material = FieldMaterial(new Color("#798b51")) }, green, castShadows: false);
        AddFieldInstances(Canopy("#c49854"), caps, castShadows: false);
        AddFieldFerns(ferns);
    }

    internal void AddBiomeLandmarks(Terrain terrain, Vector2 size, Vector2[] road, Vector2 bearing, Func<Vector2, bool> canPlace)
    {
        if (terrain is Terrain.Coast or Terrain.River or Terrain.Mountain)
        {
            return;
        }

        var anchors = new List<Vector2>();
        if (road.Length > 1)
        {
            float far = -CliffValleySide(bearing);
            foreach (float fraction in new[] { 0.12f, 0.43f, 0.72f, 0.87f })
            {
                Vector2 path = road[Mathf.RoundToInt(fraction * (road.Length - 1))];
                if (!AddAnchor(path + new Vector2(0f, far * 109f)))
                {
                    AddAnchor(path + new Vector2(-32f, far * 91f));
                }
                if (!AddAnchor(path + new Vector2(32f, -far * 98f)))
                {
                    AddAnchor(path + new Vector2(53f, -far * 82f));
                }
            }
        }
        else
        {
            for (int i = 0; i < 9; i++)
            {
                Vector2 axis = Vector2.FromAngle(0.19f + i * Mathf.Tau / 9f);
                AddAnchor(size * 0.5f + axis * size * 0.34f);
            }
        }

        if (terrain is Terrain.Forest or Terrain.Jungle)
        {
            AddFieldGrove(terrain, anchors, canPlace);
        }
        else if (terrain is Terrain.Desert or Terrain.Hills or Terrain.Steppe)
        {
            AddWeatheredRocks(terrain, anchors, canPlace);
        }
        else
        {
            AddMeadowTrees(anchors, canPlace);
        }

        bool AddAnchor(Vector2 point)
        {
            if (!new Rect2(Vector2.One * 23f, size - Vector2.One * 46f).HasPoint(point) || !canPlace(point))
            {
                return false;
            }

            anchors.Add(point);
            return true;
        }
    }

    private void AddWeatheredRocks(Terrain terrain, List<Vector2> anchors, Func<Vector2, bool> canPlace)
    {
        string baseColor = terrain == Terrain.Desert ? "#a07959" : "#777374";
        string strata = terrain == Terrain.Desert ? "#c49b74" : "#898475";
        var eroded = new List<Transform3D>();
        var shelves = new List<Transform3D>();
        var rubble = new List<Transform3D>();
        for (int index = 0; index < anchors.Count; index++)
        {
            Vector2 centre = anchors[index];
            float yaw = index * 2.4f;
            float height = (terrain == Terrain.Desert ? 58f : 36f) * (0.65f + 0.35f * Mathf.Abs(Mathf.Sin(yaw)));
            eroded.Add(FieldTransform(centre, height * 0.28f, new Vector3(51f, height, 43f), yaw));
            shelves.Add(FieldTransform(centre + new Vector2(-7f, 2f), height * 0.65f,
                new Vector3(37f, height * 0.46f, 32f), yaw + 1f));
            if (terrain != Terrain.Steppe)
            {
                Vector2 twin = centre + new Vector2(24f, -13f);
                if (canPlace(twin))
                {
                    eroded.Add(FieldTransform(twin, height * 0.2f, new Vector3(28f, height * 0.67f, 27f), yaw - 0.7f));
                }
            }
            for (int i = 0; i < 4; i++)
            {
                Vector2 direction = Vector2.FromAngle(yaw + i * 1.56f);
                Vector2 at = centre + direction * (25f + i * 4f);
                if (canPlace(at))
                {
                    rubble.Add(FieldTransform(at, 0.4f, new Vector3(11f + i * 3f, 7f + i, 13f), i + yaw));
                }
            }
        }
        AddFieldInstances(CliffRock(baseColor), eroded);
        AddFieldInstances(CliffRock(strata), shelves);
        AddFieldInstances(CliffRock(baseColor), rubble);
    }

    private void AddFieldGrove(Terrain terrain, List<Vector2> anchors, Func<Vector2, bool> canPlace)
    {
        bool jungle = terrain == Terrain.Jungle;
        var trees = new List<(Vector2 Feet, float Height, uint Seed)>();
        var roots = new List<Transform3D>();
        for (int index = 0; index < anchors.Count; index++)
        {
            Vector2 centre = anchors[index];
            for (int tree = 0; tree < 4; tree++)
            {
                Vector2 at = centre + Vector2.FromAngle(index * 2.1f + tree * 2.4f) * tree * 9f;
                if (!canPlace(at))
                {
                    continue;
                }
                float height = (jungle ? 64f : 51f) + 16f * Mathf.Sin((index + 1) * (tree + 1) * 1.23f);
                float turn = index * 0.73f + tree;
                trees.Add((at, height, TownGround.Hash((int)at.X, (int)at.Y, 721)));
                if (jungle && tree % 2 == 0)
                {
                    for (int root = 0; root < 3; root++)
                    {
                        float facing = turn + root * Mathf.Tau / 3f;
                        Vector2 foot = at + Vector2.FromAngle(facing) * 5f;
                        roots.Add(FieldTransform(foot, 1.2f, new Vector3(15f, 5f, 4f), -facing));
                    }
                }

            }
        }

        var wood = new BoxMesh { Size = Vector3.One, Material = FieldMaterial(new Color(jungle ? "#514841" : "#665545")) };
        AddFieldInstances(wood, roots);
        AddBroadleafTrees(trees, wood.Material, onField: true);
    }

    private void AddMeadowTrees(List<Vector2> anchors, Func<Vector2, bool> canPlace)
    {
        var trunks = new List<Transform3D>();
        var crowns = new List<Transform3D>();
        for (int index = 0; index < anchors.Count; index += 2)
        {
            Vector2 at = anchors[index];
            float sway = Mathf.Sin(index * 1.94f) * 7f;
            trunks.Add(FieldTransform(at, 10f, new Vector3(5f, 21f, 5f), sway));
            crowns.Add(FieldTransform(at + new Vector2(sway, 0f), 25f, new Vector3(36f, 20f, 27f), sway));
            Vector2 limb = at + new Vector2(-14f, 9f);
            if (canPlace(limb))
            {
                crowns.Add(FieldTransform(limb, 21f, new Vector3(25f, 16f, 26f), -sway));
            }
        }

        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = FieldMaterial(new Color("#685344")) }, trunks);
        AddFieldInstances(Canopy("#758d54"), crowns);
    }

    internal void AddWetlandReeds(Vector2 centre, Vector2 radius, float width)
    {
        var banks = new List<Vector2>();
        for (float x = 96f; x < width - 70f; x += 35f)
        {
            float fromCentre = (x - centre.X) / radius.X;
            float shore = centre.Y + radius.Y * Mathf.Sqrt(Mathf.Max(0f, 1f - fromCentre * fromCentre));
            banks.Add(new Vector2(x, shore - 1.8f));
        }
        AddReedPatches(banks);
    }

    internal void AddRiverReeds(IReadOnlyList<Vector2> centreline, FieldRiverChannel channel, Func<Vector2, bool> canPlace)
    {
        var banks = new List<Vector2>();
        for (int i = 7; i < centreline.Count - 8; i += 4)
        {
            Vector2 water = centreline[i];
            Vector2 at = water + Vector2.Right * (i % 3 == 0 ? -1f : 1f) * (channel.HalfWidthAt(water.Y) + 2f);
            if (canPlace(at))
            {
                banks.Add(at);
            }
        }
        AddReedPatches(banks);
    }

    private void AddReedPatches(List<Vector2> banks)
    {
        var leaves = new List<Transform3D>();
        var heads = new List<Transform3D>();
        for (int clump = 0; clump < banks.Count; clump++)
        {
            for (int sprig = 0; sprig < 6; sprig++)
            {
                float facing = sprig * 2.4f + clump * 0.4f;
                Vector2 foot = banks[clump] + Vector2.FromAngle(facing) * (1.4f * sprig);
                float height = 6f + 7f * Mathf.Abs(Mathf.Sin(facing * 2.7f));
                Basis lean = new Basis(Vector3.Forward, Mathf.Sin(facing) * 0.27f);
                leaves.Add(new Transform3D(lean.Scaled(new Vector3(0.9f, height, 1.1f)),
                    GroundSpatial(foot, height * 0.48f)));
                if (sprig < 3)
                {
                    heads.Add(FieldTransform(foot + new Vector2(height * 0.10f * Mathf.Sin(facing), 0f),
                        height - 0.45f, new Vector3(1.6f, 3.5f, 1.65f), facing));
                }
            }
        }
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = FieldMaterial(new Color("#68764f")) }, leaves);
        AddFieldInstances(Canopy("#a18350"), heads);
    }

    private static SphereMesh Canopy(string pigment) => new()
    {
        Radius = 0.5f,
        Height = 1f,
        RadialSegments = 8,
        Rings = 4,
        Material = new StandardMaterial3D { AlbedoColor = new Color(pigment), Roughness = 1f },
    };

    private void AddSeaArch(Vector2 bottom, Vector2 axis, float scale)
    {
        var surface = FieldSurface();
        surface.SetSmoothGroup(uint.MaxValue);
        const int segments = 13;
        for (int i = 0; i < segments; i++)
        {
            float a = Mathf.Pi * i / segments;
            float b = Mathf.Pi * (i + 1) / segments;
            Vector3 i0 = Rim(a, false, -0.5f);
            Vector3 i1 = Rim(b, false, -0.5f);
            Vector3 o0 = Rim(a, true, -0.5f);
            Vector3 o1 = Rim(b, true, -0.5f);
            Vector3 back = new(0f, 0f, 1f);
            Face(i0, i1, o0, o1);
            Face(i1 + back, i0 + back, o1 + back, o0 + back);
            Face(o0, o1, o0 + back, o1 + back);
            Face(i1, i0, i1 + back, i0 + back);
        }
        surface.GenerateNormals();
        ArrayMesh arch = FinishFieldSurface(surface, CliffRock("#9b8d7e").SurfaceGetMaterial(0)!);
        float yaw = -Mathf.Atan2(axis.Y * DepthScale, axis.X);
        _fortifications.AddChild(new MeshInstance3D
        {
            Mesh = arch,
            Position = GroundSpatial(bottom, -3f),
            Rotation = new Vector3(0f, yaw, 0f),
            Scale = new Vector3(37f, 66f, 18f) * scale,
        });

        static Vector3 Rim(float angle, bool outer, float depth)
        {
            float radius = (outer ? 1f : 0.60f) + Mathf.Sin(angle * 6.3f) * 0.037f;
            float x = Mathf.Cos(angle) * radius + Mathf.Sin(angle) * 0.10f;
            return new Vector3(x, Mathf.Sin(angle) * radius, depth);
        }

        void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            surface.AddVertex(a);
            surface.AddVertex(b);
            surface.AddVertex(c);
            surface.AddVertex(c);
            surface.AddVertex(b);
            surface.AddVertex(d);
        }
    }
}
