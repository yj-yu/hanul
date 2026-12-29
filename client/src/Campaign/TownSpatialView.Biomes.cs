using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal void AddFieldUnderstory(IReadOnlyList<GroundArt.Decoration> decorations,
        IReadOnlyList<Vector2[]> paths, Func<Vector2, bool> clearVerge)
    {
        var stumps = new List<Transform3D>();
        var logs = new List<Transform3D>();
        var cutEnds = new List<Transform3D>();
        var moss = new List<Transform3D>();
        var sprouts = new List<Transform3D>();
        var flowers = new List<Transform3D>();
        var fungiStipes = new List<Transform3D>();
        var fungiCaps = new List<Transform3D>();
        var ferns = new List<Transform3D>();
        foreach (GroundArt.Decoration piece in decorations)
        {
            if (HasFieldMesh(piece))
            {
                continue;
            }

            Vector2 at = piece.Feet;
            uint roll = TownGround.Hash((int)at.X, (int)at.Y, 423);
            float yaw = roll % 96 * Mathf.Tau / 96f;
            switch (piece.Name)
            {
                case "mossy_log":
                {
                    float length = 9.5f + roll % 9 * 0.80f;
                    float diameter = 3.4f + (roll >> 6) % 6 * 0.41f;
                    var turn = new Basis(Vector3.Up, yaw) * new Basis(Vector3.Right, Mathf.Pi * 0.5f);
                    Vector3 root = GroundSpatial(at, diameter * 0.37f);
                    logs.Add(new Transform3D(turn.ScaledLocal(new Vector3(diameter, length, diameter)), root));
                    cutEnds.Add(new Transform3D(turn.ScaledLocal(new Vector3(diameter * 0.80f, 0.42f, diameter * 0.80f)),
                        root - turn.Y * (length * 0.492f)));
                    for (int patch = 0; patch < 3; patch++)
                    {
                        float offset = (patch - 1) * length * 0.24f;
                        moss.Add(new Transform3D(new Basis(Vector3.Up, yaw).ScaledLocal(
                            new Vector3(diameter * 0.49f, 0.83f + patch * 0.12f, length * 0.29f)),
                            root + turn.Y * offset + Vector3.Up * (diameter * 0.43f)));
                    }
                    break;
                }
                case "stump":
                {
                    float size = 4.8f + roll % 4 * 0.39f;
                    float height = 2.8f + (roll >> 4) % 6 * 0.32f;
                    stumps.Add(FieldTransform(at, height * 0.43f, new Vector3(size, height, size * 0.84f), yaw));
                    cutEnds.Add(FieldTransform(at, height * 0.91f, new Vector3(size * 0.75f, 0.49f, size * 0.65f), yaw));
                    break;
                }
                case "mushrooms":
                    for (int i = 0; i < 4; i++)
                    {
                        Vector2 feet = at + Vector2.FromAngle(yaw + i * 2.38f) * (1.2f + i * 0.87f);
                        float lift = 1.65f + (roll + (uint)(i * 5)) % 11 * 0.22f;
                        float size = 1.85f + lift * 0.41f;
                        fungiStipes.Add(FieldTransform(feet, lift * 0.48f, new Vector3(0.67f, lift, 0.67f), yaw + i));
                        fungiCaps.Add(FieldTransform(feet, lift * 0.90f, new Vector3(size, size * 0.58f, size * 0.97f), yaw + i));
                    }
                    break;
                case "flowers":
                case "cactus_flower":
                    for (int i = 0; i < 4; i++)
                    {
                        float turn = yaw + i * 2.4f;
                        Vector2 feet = at + Vector2.FromAngle(turn) * (1.1f + i * 1.25f);
                        float lift = 2.4f + (roll + (uint)(i * 3)) % 7 * 0.28f;
                        sprouts.Add(FieldTransform(feet, 0.03f, new Vector3(lift * 0.63f, lift, lift * 0.70f), turn));
                        flowers.Add(FieldTransform(feet + Vector2.FromAngle(turn) * 0.69f, lift * 0.83f,
                            new Vector3(1.89f, 0.93f, 1.78f), turn));
                    }
                    break;
                default:
                    if (_fieldBiome is (Terrain.Forest or Terrain.Jungle) && roll % 3 == 0)
                    {
                        float scale = 0.77f + roll % 16 * 0.043f;
                        ferns.Add(FieldTransform(at, 0.10f, Vector3.One * scale, yaw));
                    }
                    else
                    {
                        for (int i = 0; i < 4; i++)
                        {
                            float turn = yaw + i * 2.4f;
                            Vector2 feet = at + Vector2.FromAngle(turn) * (1f + i);
                            float height = 1.7f + (roll + (uint)i) % 4 * 0.42f;
                            sprouts.Add(FieldTransform(feet, 0f, new Vector3(1.5f, height, 1.42f), turn));
                        }
                    }
                    break;
            }
        }

        if (_fieldBiome == Terrain.Plain)
        {
            // Scattered seed heads pick out the two shoulders. Keep the walking
            // strip and the sightline to the next fork clear in either view.
            int budget = GameOptions.LowGraphics ? 72 : 180;
            foreach (var path in paths)
            {
                for (int i = 1; i < path.Length && budget > 0; i++)
                {
                    Vector2 axis = (path[i] - path[i - 1]).Normalized();
                    float length = path[i].DistanceTo(path[i - 1]);
                    for (float along = 7f; along < length && budget > 0; along += 18f)
                    {
                        Vector2 centre = path[i - 1] + axis * along;
                        uint seed = TownGround.Hash((int)centre.X, (int)centre.Y, 881);
                        if (seed % 5 == 0) continue;
                        Vector2 normal = axis.Orthogonal() * ((seed & 1) == 0 ? -1 : 1);
                        Vector2 root = centre + normal * (14f + (seed >> 4) % 11);
                        int count = 3 + (int)((seed >> 9) % 4);
                        for (int j = 0; j < count && budget > 0; j++)
                        {
                            Vector2 toe = root + axis * (j * 3f - 6f) + normal * (j * 7 % 9 - 4f);
                            if (!clearVerge(toe)) continue;
                            float height = 2.6f + (seed >> (12 + j * 2) & 3) * 0.8f;
                            float yaw = j * 2.4f + seed % 17;
                            sprouts.Add(FieldTransform(toe, 0, new Vector3(3.7f, height, 3.4f), yaw));
                            if (j == 2 && seed % 3 == 0)
                                flowers.Add(FieldTransform(toe, height * 0.82f, new Vector3(2.1f, 1.3f, 1.9f), yaw));
                            budget--;
                        }
                    }
                }
            }
        }

        Material bark = FieldMaterial(new Color("#624939"));
        AddFieldInstances(UnderstoryCut(bark, taper: 0.41f), stumps);
        AddFieldInstances(UnderstoryCut(bark, taper: 0.47f), logs);
        AddFieldInstances(UnderstoryCut(FieldMaterial(new Color("#a38256")), taper: 0.48f), cutEnds);
        AddFieldInstances(Canopy("#607843"), moss, castShadows: false);
        AddGroveInstances(GrassTuft("#72894f"), sprouts, castShadows: false);
        AddGroveInstances(FieldOrb("#cfc27d"), flowers, castShadows: false);
        AddFieldInstances(UnderstoryCut(FieldMaterial(new Color("#ad9a7a")), taper: 0.31f), fungiStipes, castShadows: false);
        AddFieldInstances(new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 8, Rings = 4,
            IsHemisphere = true, Material = FieldMaterial(new Color("#b17b47")) }, fungiCaps, castShadows: false);
        AddFieldFerns(ferns);
    }

    private static CylinderMesh UnderstoryCut(Material material, float taper) => new()
    {
        TopRadius = taper, BottomRadius = 0.5f, Height = 1f, RadialSegments = 7, Rings = StraightRings, Material = material,
    };

    internal void AddBiomeLandmarks(Terrain terrain, Vector2 size, Vector2[] road, Vector2 bearing,
        Vector2? settlement, Func<Vector2, bool> canPlace, List<(Vector2 Feet, float Height, uint Seed)> meadow)
    {
        if (terrain is Terrain.Coast or Terrain.River)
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
        else if (terrain is Terrain.Desert or Terrain.Hills or Terrain.Steppe or Terrain.Mountain)
        {
            if (settlement is { } centre && terrain != Terrain.Steppe)
            {
                // Break the empty belt around inland settlements while keeping the gate and trails open.
                for (int i = 0, placed = 0; i < 12 && placed < 4; i++)
                {
                    Vector2 axis = Vector2.FromAngle(0.26f + i * Mathf.Tau / 12f);
                    Vector2 point = centre + axis * (159f + i % 3 * 10f);
                    if (anchors.All(anchor => anchor.DistanceSquaredTo(point) > 86f * 86f) && AddAnchor(point))
                    {
                        placed++;
                    }
                }
            }
            if (terrain == Terrain.Mountain)
            {
                AddRegionalAlpineLedges(anchors, canPlace);
            }
            else if (terrain == Terrain.Hills)
            {
                AddWoodedLedges(anchors, canPlace, meadow);
            }
            else
            {
                AddWeatheredRocks(terrain, anchors, canPlace);
            }
        }
        else
        {
            // Feed the same tree batch as the town approaches. One stem and
            // one season-aware crown per landmark, with no detached side orb.
            for (int i = 0; i < anchors.Count; i += 2)
            {
                Vector2 feet = anchors[i];
                uint seed = TownGround.Hash((int)feet.X, (int)feet.Y, 723);
                meadow.Add((feet, 33f + seed % 12, seed));
            }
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
        string baseColor = terrain switch
        {
            Terrain.Desert => "#a97852",
            _ => "#6e655c",
        };
        var mesas = new List<Transform3D>();
        var fins = new List<Transform3D>();
        var roundedRidges = new List<Transform3D>();
        var splitRidges = new List<Transform3D>();
        var chips = new List<Transform3D>();
        for (int index = 0; index < anchors.Count; index++)
        {
            Vector2 centre = anchors[index];
            uint roll = TownGround.Hash((int)centre.X, (int)centre.Y, 612);
            float yaw = roll % 64 * Mathf.Tau / 64f;
            float height = (terrain == Terrain.Desert ? 55f : 17f)
                * (0.61f + roll % 16 * 0.044f);
            Vector2 ridge = Vector2.FromAngle(yaw);
            if (terrain == Terrain.Desert)
            {
                bool fin = roll % 3 == 0;
                float breadth = 0.83f + (roll >> 11) % 13 * 0.024f;
                var scale = new Vector3(fin ? 33f : 72f, height * (fin ? 1.01f : 0.84f), fin ? 29f : 50f);
                (fin ? fins : mesas).Add(FieldTransform(centre, -1.3f, scale * new Vector3(breadth, 1f, breadth), yaw));
            }
            else
            {
                bool split = (roll & 2) != 0;
                var ridgeScale = new Vector3(53f, height * 0.47f, 31f);
                (split ? splitRidges : roundedRidges).Add(FieldTransform(centre, -0.36f, ridgeScale, yaw));
                Vector2 shoulder = centre - ridge * 17f;
                if (canPlace(shoulder))
                {
                    var shoulderScale = new Vector3(27f, height * 0.22f, 21f);
                    (split ? roundedRidges : splitRidges).Add(FieldTransform(shoulder, -0.52f, shoulderScale, yaw + 0.32f));
                }
            }
            for (int stone = 0; stone < 4; stone++)
            {
                float side = stone % 2 == 0 ? -1f : 1f;
                Vector2 foot = centre + ridge * (26f + stone * 4.8f) * side
                    + new Vector2(-ridge.Y, ridge.X) * (stone - 1.5f) * 5.6f;
                if (!canPlace(foot))
                {
                    continue;
                }
                float width = 8f + (roll + (uint)(stone * 3)) % 9;
                chips.Add(FieldTransform(foot, -0.15f, new Vector3(width, width * 0.44f, width * 0.78f), yaw + stone));
            }
        }
        if (mesas.Count != 0)
        {
            AddFieldInstances(DesertStone(fin: false), mesas);
        }
        if (fins.Count != 0)
        {
            AddFieldInstances(DesertStone(fin: true), fins);
        }
        if (roundedRidges.Count != 0 || splitRidges.Count != 0)
        {
            ArrayMesh roundRock = CliffRock("#8b805a");
            ArrayMesh splitRock = CliffRock("#786f55");
            AddFieldInstances(PropMeshes.Load("kaykit-round-ridge", roundRock.SurfaceGetMaterial(0)!) ?? roundRock, roundedRidges);
            AddFieldInstances(PropMeshes.Load("kaykit-split-ridge", splitRock.SurfaceGetMaterial(0)!) ?? splitRock, splitRidges);
        }
        if (chips.Count != 0)
        {
            AddFieldInstances(PropMeshes.Load("battlefield-slate", FieldMaterial(new Color(baseColor))) ?? CliffRock(baseColor), chips);
        }
    }

    private void AddFieldGrove(Terrain terrain, List<Vector2> anchors, Func<Vector2, bool> canPlace)
    {
        bool jungle = terrain == Terrain.Jungle;
        var trees = new List<(Vector2 Feet, float Height, uint Seed)>();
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
                trees.Add((at, height, TownGround.Hash((int)at.X, (int)at.Y, 721)));
            }
        }

        Material bark = FieldMaterial(new Color(jungle ? "#514841" : "#665545"));
        if (jungle)
        {
            AddJungleRoots(trees, bark, canPlace);
        }
        AddBroadleafTrees(trees, bark, onField: true);
    }

    internal void AddWetlandReeds(Vector2 centre, Vector2 radius, float width, Func<Vector2, bool> canPlace)
    {
        AddReedPatches(WetlandReedFeet(centre, radius, width).Where(canPlace).ToList(), canPlace);
    }

    internal static IEnumerable<Vector2> WetlandReedFeet(Vector2 centre, Vector2 radius, float width)
    {
        for (int group = 0; 96f + group * 35f < width - 90f; group++)
        {
            uint offset = TownGround.Hash(group, 0, 829UL);
            if (offset % 7 == 0)
            {
                continue;
            }
            float x = 82f + group * 35f + offset % 28;
            float fromCentre = (x - centre.X) / radius.X;
            float shore = centre.Y + radius.Y * Mathf.Sqrt(Mathf.Max(0f, 1f - fromCentre * fromCentre));
            yield return new Vector2(x, shore - 4.8f + (offset >> 6) % 6);
        }
    }

    internal void AddRiverReeds(IReadOnlyList<Vector2> centreline, FieldRiverChannel channel, Func<Vector2, bool> canPlace)
    {
        var banks = new List<Vector2>();
        for (int i = 7; i < centreline.Count - 8; i += 4)
        {
            uint key = TownGround.Hash(i, centreline.Count, 2197);
            if (key % 7 < 2)
            {
                continue;
            }

            Vector2 water = centreline[i];
            float side = (key & 8) == 0 ? -1f : 1f;
            float margin = 1.5f + (key >> 10) % 5;
            Vector2 edge = water + Vector2.Right * side * (channel.HalfWidthAt(water.Y) + margin);
            if (canPlace(edge))
            {
                banks.Add(edge);
            }
        }
        AddReedPatches(banks, canPlace);
    }

    internal void AddRiverBankGroundcover(FieldRiverChannel channel, float fieldDepth, Func<Vector2, bool> canPlace)
    {
        var bankGrass = new List<Transform3D>();
        var meadowGrass = new List<Transform3D>();
        var blooms = new List<Transform3D>();
        int clump = 0;
        for (float y = -68f; y < fieldDepth + 76f; y += 22f, clump++)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                uint key = TownGround.Hash(clump, side, 7813);
                if (key % 7 == 0)
                {
                    continue;
                }

                float along = y + key % 17;
                float terrace = 15f + (key >> 8) % 10;
                float spread = 0.5f + 0.5f * Mathf.Sin(along * 0.014f + side);
                int tufts = 6 + (int)(spread * 5f);
                ulong salt = side < 0 ? 7620UL : 8006UL;
                for (int tuft = 0; tuft < tufts; tuft++)
                {
                    uint leaf = TownGround.Hash(clump, tuft, salt);
                    float atY = along + (int)(leaf % 27) - 13f;
                    float margin = terrace + ((leaf >> 6) % 31) * (0.38f + spread);
                    Vector2 feet = new(channel.CentreAt(atY) + side * (channel.HalfWidthAt(atY) + margin), atY);
                    if (!canPlace(feet))
                    {
                        continue;
                    }

                    bool inMeadow = margin > 32f;
                    float height = 2.4f + ((leaf >> 14) % 10) * 0.42f;
                    float yaw = ((leaf >> 20) % 96) * 0.065f;
                    var grass = inMeadow ? meadowGrass : bankGrass;
                    grass.Add(FieldTransform(feet, 0f, new Vector3(height * 0.82f, height, height * 0.86f), yaw));
                    if (inMeadow && leaf % 11 < 2)
                    {
                        Vector2 tip = feet + Vector2.FromAngle(yaw) * (height * 0.22f);
                        blooms.Add(FieldTransform(tip, height * 0.66f, new Vector3(1.35f, 0.94f, 1.35f), yaw));
                    }
                }
            }
        }
        AddGroveInstances(GrassTuft("#536843"), bankGrass, castShadows: false);
        AddGroveInstances(GrassTuft("#758454"), meadowGrass, castShadows: false);
        AddGroveInstances(FieldOrb("#c7b67b"), blooms, castShadows: false);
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
