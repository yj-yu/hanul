using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string OldTowerMeshPath = "res://assets/town/outdoors/old-tower-ledge.glb";
    private const string FujigamaLanternMeshPath = "res://assets/town/outdoors/fujigama-trail-lanterns.glb";
    private const string ZaiganSaltMirrorMeshPath = "res://assets/town/outdoors/zaigan-salt-mirror.glb";
    private const string ZaiganSaltMirrorShaderPath = "res://assets/town/outdoors/zaigan_salt_mirror.gdshader";
    private Shader? _siteStoneShader;

    internal Node3D? AddFieldSite(string piece, Vector2 feet, float width, Vector2 outward, uint seed,
        bool oldTower = false, bool fujigamaLanternRoad = false, bool saltMirror = false, bool hermitage = false)
    {
        if (piece is not ("ruin" or "great_ruin" or "shrine" or "lair" or "village" or "wonder" or "shard" or "tomb" or "spring" or "relic"))
        {
            return null;
        }

        float yaw = Mathf.Atan2(outward.X, outward.Y * DepthScale);
        float cameraYaw = Mathf.DegToRad(_baseCameraYaw);
        yaw = cameraYaw + Mathf.Clamp(Mathf.AngleDifference(cameraYaw, yaw), -1.18f, 1.18f);
        float scale = Mathf.Clamp(width / 42f, 0.72f, 1.24f);
        var site = new Node3D { Position = GroundSpatial(feet), Rotation = Vector3.Up * yaw, Scale = Vector3.One * scale, Visible = false };
        _fortifications.AddChild(site);
        if (oldTower && LoadFixtureMesh(OldTowerMeshPath) is { } tower)
        {
            site.AddChild(new MeshInstance3D
            {
                Name = "OldTowerRuins",
                Mesh = tower,
                Scale = new Vector3(1f, 1.28f, 1f),
            });
            return site;
        }

        if (fujigamaLanternRoad && LoadFixtureMesh(FujigamaLanternMeshPath) is { } lanterns)
        {
            if (lanterns.SurfaceGetMaterial(0) is BaseMaterial3D paint && !paint.VertexColorUseAsAlbedo)
            {
                paint.VertexColorUseAsAlbedo = true;
            }
            site.AddChild(new MeshInstance3D
            {
                Name = "FujigamaTrailLanterns",
                Mesh = lanterns,
                Scale = new Vector3(1.20f, 1.30f, 1.15f),
            });
            return site;
        }

        if (saltMirror && LoadFixtureMesh(ZaiganSaltMirrorMeshPath) is { } basin &&
            GD.Load<Shader>(ZaiganSaltMirrorShaderPath) is { } brine)
        {
            site.Scale = Vector3.One;
            site.AddChild(new MeshInstance3D
            {
                Name = "ZaiganSaltMirror",
                Mesh = basin,
                Position = Vector3.Up * 0.25f,
                Scale = new Vector3(2.1f, 1.45f, 2.1f),
                MaterialOverride = new ShaderMaterial { Shader = brine },
            });
            return site;
        }

        Material stone = SiteMasonry(new Color("#7a7c6a"));
        Material stoneTop = SiteMasonry(new Color("#94927a"));
        Material moss = FieldMaterial(new Color("#65714e"));
        Material timber = FieldMaterial(new Color("#604c37"));
        Material thatch = FieldMaterial(new Color("#957a4d"));
        Material plaster = FieldMaterial(new Color("#a69272"));
        Material dark = FieldMaterial(new Color("#292d2d"));
        var boxes = new Dictionary<Material, List<Transform3D>>();

        switch (piece)
        {
            case "shrine" when hermitage:
            {
                // Face the path, keeping the porch visible from the opening field camera.
                site.Rotation = Vector3.Up * (cameraYaw + Mathf.Clamp(yaw - cameraYaw, -0.57f, 0.57f));
                site.Scale = Vector3.One * Mathf.Clamp(scale, 1f, 1.12f);
                Box(0f, 1.45f, -11f, 30f, 3.6f, 18f, stone);
                Box(0f, 3.55f, -11f, 30.5f, 0.9f, 18.4f, stoneTop);
                for (int step = 0; step < 3; step++)
                {
                    float rise = 1.25f * (step + 1);
                    Box(0f, rise / 2f, 2.6f - step * 1.8f, 11f - step, rise, 2f, stoneTop);
                }

                // An open central bay, with light through the two paper screens.
                Box(0f, 4.5f, -11f, 26f, 1f, 16f, timber);
                Box(0f, 11f, -18f, 23f, 12f, 1.2f, plaster);
                Box(0f, 10.5f, -17f, 8f, 11f, 1f, dark);
                Box(0f, 17f, -4.5f, 27f, 2f, 2.4f, timber);
                for (int side = -1; side <= 1; side += 2)
                {
                    Box(side * 11f, 11f, -11.5f, 1.2f, 12f, 13f, plaster);
                    Box(side * 7.5f, 11f, -6f, 7.5f, 12f, 1f, plaster);
                    Box(side * 7.5f, 11f, -5.2f, 6f, 6f, 0.7f, dark);
                    Box(side * 7.5f, 11f, -4.7f, 4.5f, 4.5f, 0.5f, _lanternPaper);
                    Box(side * 7.5f, 11f, -4.3f, 0.65f, 5f, 0.6f, timber);
                    Box(side * 4f, 11f, -4.5f, 1.4f, 13f, 1.5f, timber);
                    Box(side * 11.6f, 11f, -4.5f, 1.7f, 13f, 1.7f, timber);
                    Box(side * 13.5f, 15f, -3f, 0.6f, 4f, 0.6f, dark);
                    Box(side * 13.5f, 12.5f, -3f, 2.6f, 3.8f, 2.6f, _lanternPaper);
                    Box(side * 13.5f, 10.5f, -3f, 2.7f, 0.7f, 2.7f, dark);
                }

                // The miniature shares the town's lifted eaves, glaze and seasonal roof treatment.
                Material tile = RoofMaterial(_siteStoneShader!, new Color("#31545b"), "curved_tile");
                Place(GateRoof(17.5f, tile), 0f, 3.7f, -11f, new Vector3(1f, 0.54f, 0.61f));
                Box(0f, 27f, -11f, 35f, 1.4f, 1.7f, tile);
                Box(15f, 2.6f, -17f, 8f, 6.8f, 8f, stone, -0.14f);
                Box(15f, 6.1f, -17f, 8.4f, 1.1f, 8.1f, moss, -0.14f);
                Box(18f, 1.4f, -12f, 5f, 3.6f, 6f, stoneTop, 0.21f);
                break;
            }

            case "shrine":
                Box(0f, 0.7f, -7f, 24f, 2f, 20f, stone);
                Box(0f, 2.3f, -7f, 19.5f, 1.3f, 15f, stoneTop);
                Box(0f, 2f, 2f, 12f, 1.8f, 4.2f, stoneTop);
                for (int side = -1; side <= 1; side += 2)
                {
                    Box(side * 7.3f, 9f, -1.2f, 1.8f, 13f, 2.1f, timber);
                    Box(side * 7.3f, 9f, -13.2f, 1.8f, 13f, 2.1f, timber);
                    Box(side * 6.0f, 6.5f, 0f, 1.9f, 3.7f, 1.7f, _lanternPaper);
                }
                Box(0f, 5f, -11.0f, 7f, 4.6f, 3.5f, stoneTop);
                Roof(0f, 17f, -7f, 23f, 18f, FieldMaterial(new Color("#53674d")));
                break;

            case "ruin":
            case "great_ruin":
                bool great = piece == "great_ruin";
                float flank = great ? 15f : 10f;
                Box(0f, 0.55f, -7f, flank * 2.9f, 1.65f, 25f, stone);
                Box(0f, 1.7f, 2f, flank * 1.15f, 1.2f, 5.9f, stoneTop);
                for (int side = -1; side <= 1; side += 2)
                {
                    int courses = great ? 5 : 3 + (int)((seed + (uint)(side < 0 ? 0 : 1)) % 2);
                    for (int i = 0; i < courses; i++)
                    {
                        float settle = (0.25f + i * 0.13f) * (i % 2 == 0 ? -1f : 1f) * side;
                        Box(side * flank + settle, 3.6f + i * 3.3f, -6.1f + settle, i == 0 ? 7.4f : 6.4f,
                            3.45f, 7.6f, i % 3 == 0 ? stoneTop : stone);
                    }
                    Box(side * (flank + 1.2f), 2.2f, -13f, 6.5f, 3.8f, 9.4f, moss);
                    Box(side * (flank - 2.4f), 5.5f, -15.8f, 12.2f, 4.4f, 4.4f, stone);
                }
                if (great)
                {
                    Box(0f, 19.2f, -6.4f, flank * 2.5f, 3.5f, 7.4f, stoneTop);
                }
                break;

            case "tomb":
            case "lair":
                bool tomb = piece == "tomb";
                var rock = new SphereMesh { Height = 1f, Radius = 0.5f, RadialSegments = 9, Rings = 5, Material = tomb ? moss : stone };
                Place(rock, 0f, 5.5f, -13f, new Vector3(27f, 14f, 25f));
                Place(rock, -12f, 2.6f, -10.8f, new Vector3(10f, 7.7f, 13f));
                Place(rock, 10.3f, 2.1f, -13f, new Vector3(13f, 7.3f, 13f));
                Box(0f, 4.8f, -0.7f, 9.4f, 9.1f, 2.8f, dark);
                for (int side = -1; side <= 1; side += 2)
                {
                    Box(side * 5.3f, 4.9f, 0.3f, 3f, 10.4f, 4f, stoneTop);
                }
                Box(0f, 10.2f, 0f, 15.5f, 2.5f, 4.8f, stone);
                Box(0f, 0.72f, 2.2f, 11f, 1.45f, 6.5f, stoneTop);
                break;

            case "village":
                for (int i = 0; i < 3; i++)
                {
                    float x = (i - 1) * 10.4f;
                    float z = -7f - (i == 1 ? 7f : 0f);
                    Box(x, 0.9f, z, 11f, 1.7f, 10f, stone);
                    Box(x, 4.2f, z, 9.8f, 6f, 8.8f, plaster);
                    Box(x, 2.7f, z + 4.6f, 2.4f, 4.1f, 0.7f, timber);
                    Roof(x, 9f, z, 11.7f, 10.6f, thatch);
                }
                break;

            case "spring":
                AddHotSpring(site, seed);
                break;

            case "shard":
            case "wonder":
                bool wonder = piece == "wonder";
                Box(0f, 0.6f, -7f, wonder ? 20f : 12f, 1.55f, 13.5f, stone);
                Box(0f, 1.5f, -7f, wonder ? 16f : 9.4f, 1.1f, 10.5f, stoneTop);
                var crystal = new StandardMaterial3D
                {
                    AlbedoColor = new Color(wonder ? "#5b8f91" : "#538cac"),
                    Emission = new Color("#427286"), EmissionEnabled = true, EmissionEnergyMultiplier = 0.28f,
                    Roughness = 0.44f,
                };
                var prism = new CylinderMesh { Height = 1f, TopRadius = 0f, BottomRadius = 0.5f, RadialSegments = 5,
                    Material = crystal };
                Place(prism, 0f, 10f, -7f, new Vector3(7f, 16.5f, 7f), 0.21f);
                Place(prism, -4.3f, 6.5f, -8.7f, new Vector3(5f, 9f, 5f), 0.63f);
                Place(prism, 4f, 5.9f, -5.2f, new Vector3(4.5f, 8f, 4.5f), 0.41f);
                if (wonder)
                {
                    Box(-8.8f, 5.8f, -9f, 2.7f, 10f, 2.4f, stone);
                    Box(8.8f, 5.8f, -9f, 2.7f, 10f, 2.4f, stone);
                }
                break;

            default:
                Box(0f, 0.7f, -5.3f, 11f, 1.8f, 10.1f, stone);
                Box(0f, 4.5f, -5.3f, 7.7f, 7.2f, 4.8f, stoneTop);
                Box(0f, 8.7f, -5.3f, 6.6f, 2.5f, 4.5f, moss);
                Box(0f, 5.2f, -2.9f, 3.4f, 4.8f, 0.48f, timber);
                break;
        }
        foreach ((Material material, List<Transform3D> instances) in boxes)
        {
            AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = material }, instances, site);
        }
        return site;

        void Roof(float x, float y, float z, float span, float depth, Material material)
        {
            float pitch = 0.44f;
            foreach (int side in new[] { -1, 1 })
            {
                Box(x + side * span * 0.24f, y - 0.7f, z, span * 0.58f, 1.5f, depth, material, pitch * -side);
            }
            Box(x, y + 0.55f, z, 2.0f, 1.35f, depth + 0.75f, timber);
        }

        void Box(float x, float y, float z, float w, float h, float d, Material material, float tilt = 0f)
        {
            if (!boxes.TryGetValue(material, out List<Transform3D>? pieces))
            {
                pieces = new List<Transform3D>();
                boxes.Add(material, pieces);
            }
            var basis = new Basis(Vector3.Back, tilt).ScaledLocal(new Vector3(w, h, d));
            pieces.Add(new Transform3D(basis, new Vector3(x, y, z)));
        }

        void Place(Mesh mesh, float x, float y, float z, Vector3 size, float turn = 0f) =>
            site.AddChild(new MeshInstance3D { Mesh = mesh, Position = new Vector3(x, y, z), Scale = size,
                Rotation = Vector3.Up * turn });
    }
    private Material SiteMasonry(Color color)
    {
        _siteStoneShader ??= new Shader { Code = WallShader };
        ShaderMaterial material = WallMaterial(_siteStoneShader, color, new Vector2(6.3f, 4.2f), stagger: true, jointWidth: 0.24f);
        if (PixelStone.Value is { } pixelStone)
        {
            material.SetShaderParameter("pixel_stone", pixelStone);
            material.SetShaderParameter("textured_stone", true);
        }
        return material;
    }
}
