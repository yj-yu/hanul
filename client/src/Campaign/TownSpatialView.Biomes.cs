using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal void AddDepthDecorations(GroundArt ground, IReadOnlyList<GroundArt.Decoration> decorations)
    {
        var batches = new Dictionary<(Texture2D Texture, Rect2 Source, Vector2 Centre), List<Transform3D>>();
        foreach (GroundArt.Decoration piece in decorations)
        {
            if (HasFieldMesh(piece))
            {
                continue;
            }
            Vector2 centre = piece.Destination.GetCenter() - piece.Feet;
            var key = (ground.SheetOf(piece), piece.Source, centre);
            if (!batches.TryGetValue(key, out List<Transform3D>? instances))
            {
                instances = new List<Transform3D>();
                batches.Add(key, instances);
            }
            instances.Add(new Transform3D(Basis.Identity, GroundSpatial(piece.Feet, 0.7f)));
        }

        foreach (var (key, transforms) in batches)
        {
            Vector2 sheetSize = key.Texture.GetSize();
            Vector2 uvScale = key.Source.Size / sheetSize;
            Vector2 uvOffset = key.Source.Position / sheetSize;
            var card = new QuadMesh
            {
                Size = key.Source.Size,
                CenterOffset = new Vector3(key.Centre.X, -key.Centre.Y, 0f),
                Material = new StandardMaterial3D
                {
                    AlbedoTexture = key.Texture,
                    Uv1Scale = new Vector3(uvScale.X, uvScale.Y, 1f),
                    Uv1Offset = new Vector3(uvOffset.X, uvOffset.Y, 0f),
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
                    BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
                    Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor,
                    AlphaScissorThreshold = 0.48f,
                    CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                },
            };
            AddFieldInstances(card, transforms, castShadows: false);
        }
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
        var trunks = new List<Transform3D>();
        var roots = new List<Transform3D>();
        var main = new List<Transform3D>();
        var secondary = new List<Transform3D>();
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
                float height = (jungle ? 48f : 36f) + 12f * Mathf.Sin((index + 1) * (tree + 1) * 1.23f);
                float turn = index * 0.73f + tree;
                trunks.Add(FieldTransform(at, height * 0.37f, new Vector3(5.5f, height * 0.76f, 5.5f), turn));
                if (jungle && tree % 2 == 0)
                {
                    for (int root = 0; root < 3; root++)
                    {
                        float facing = turn + root * Mathf.Tau / 3f;
                        Vector2 foot = at + Vector2.FromAngle(facing) * 5f;
                        roots.Add(FieldTransform(foot, 1.2f, new Vector3(15f, 5f, 4f), -facing));
                    }
                }
                for (int branch = 0; branch < 4; branch++)
                {
                    Vector2 outward = Vector2.FromAngle(turn + branch * 1.65f) * height * 0.16f;
                    var level = branch == 3 ? secondary : main;
                    float spread = height * (branch == 3 ? 0.66f : 0.82f);
                    level.Add(FieldTransform(at + outward, height * (0.68f + branch * 0.095f),
                        new Vector3(spread, spread * 0.48f, spread * 0.86f), turn + branch));
                }
            }
        }

        var wood = new BoxMesh { Size = Vector3.One, Material = FieldMaterial(new Color(jungle ? "#514841" : "#665545")) };
        AddFieldInstances(wood, trunks);
        AddFieldInstances(wood, roots);
        AddFieldInstances(Canopy(jungle ? "#3b6453" : "#48684d"), main);
        AddFieldInstances(Canopy(jungle ? "#648871" : "#79865b"), secondary);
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

    internal void AddRiverReeds(IReadOnlyList<Vector2> centreline, float halfWidth, Func<Vector2, bool> canPlace)
    {
        var banks = new List<Vector2>();
        for (int i = 7; i < centreline.Count - 8; i += 4)
        {
            Vector2 at = centreline[i] + new Vector2((i % 3 == 0 ? -1f : 1f) * (halfWidth + 2f), 0f);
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
