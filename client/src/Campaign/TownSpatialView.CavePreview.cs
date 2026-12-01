using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private OmniLight3D? _previewTorch;
    private MeshInstance3D? _previewFlame;

    internal void PresentCavePreview(int site, int room, bool emptied, ulong worldSeed)
    {
        foreach (Node child in _fortifications.GetChildren())
        {
            _fortifications.RemoveChild(child);
            child.QueueFree();
        }
        _fieldRelief = null;
        uint seed = TownGround.Hash(site, room, worldSeed);
        bool flooded = room > 0 && seed % 3 != 0;
        string rockColor = room > 1 ? "#625572" : room == 1 ? "#41565c" : "#59635a";
        string shelfColor = room > 1 ? "#8b7489" : room == 1 ? "#697d79" : "#82826e";
        var caveFloor = new StandardMaterial3D
        {
            AlbedoColor = new Color("#565d54"),
            AlbedoTexture = FieldRockAlbedo(),
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear,
            Uv1Scale = new Vector3(1.52f, 1.45f, 1f),
            Roughness = 0.95f,
        };
        _ground.Mesh = new PlaneMesh { Size = new Vector2(195f, 170f), Material = caveFloor };
        _ground.Position = new Vector3(0f, -0.04f, -10f);

        var walls = new List<Transform3D>();
        var ledges = new List<Transform3D>();
        var crumbs = new List<Transform3D>();
        for (int side = -1; side <= 1; side += 2)
        {
            for (int tier = 0; tier < 5; tier++)
            {
                float height = 32f + (seed + tier * 101L + side * 11L) % 33;
                float z = -48f + 24f * tier;
                float x = side * (43f + Mathf.Sin(tier * 1.64f + side) * 3.8f);
                Place(walls, new Vector3(x, height * 0.29f, z), new Vector3(24f, height, 32f), tier * 0.58f);
                Place(ledges, new Vector3(x - side * 8f, 3.4f + tier * 0.9f, z + 5f),
                    new Vector3(18f, 8f + tier, 17f), -tier * 0.35f);
            }
            for (int tier = 0; tier < 4; tier++)
            {
                Place(walls, new Vector3(side * (25f + tier * 8f), 16f + tier * 2.9f, -62f),
                    new Vector3(25f, 53f, 27f), tier * 0.83f + side);
            }
        }
        for (int i = 0; i < 7; i++)
        {
            float angle = i * Mathf.Pi / 6f;
            var rim = new Vector3(Mathf.Cos(angle) * 26f, 9f + Mathf.Sin(angle) * 27f, -40f);
            Place(i % 3 == 1 ? ledges : walls, rim, new Vector3(16f, 22f, 16f), i * 0.52f);
        }
        for (int i = 0; i < 25; i++)
        {
            uint rock = TownGround.Hash(i, site + room, worldSeed);
            float x = (int)(rock % 73) - 36f;
            float z = (int)(rock / 97 % 71) - 35f;
            if (Mathf.Abs(x) < 19f || (!flooded && z > 33f))
            {
                continue;
            }
            float breadth = 2.7f + rock % 7;
            Place(crumbs, new Vector3(x, 0.85f, z), new Vector3(breadth, breadth * 0.46f, breadth * 0.74f), rock % 27);
        }
        AddFieldInstances(CliffRock(rockColor), walls);
        AddFieldInstances(CliffRock(shelfColor), ledges);
        AddFieldInstances(CliffRock("#77786c"), crumbs);

        var darkness = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color("#111b23"),
        };
        var farWall = new BoxMesh { Size = new Vector3(65f, 49f, 2f), Material = darkness };
        Add(farWall, new Vector3(0f, 18f, -72f));
        var step = new BoxMesh { Material = FieldMaterial(new Color("#695e4b")), Size = new Vector3(25f, 2.8f, 7.3f) };
        for (int i = 0; i < 4; i++)
        {
            Add(step, new Vector3(0f, 0.86f + i * 1.16f, -24f - i * 6.3f));
        }
        if (flooded)
        {
            var pool = new CylinderMesh
            {
                TopRadius = 1f, BottomRadius = 1f, Height = 0.21f, RadialSegments = 23,
                Material = WaterMaterial(new Color("#22454d")),
            };
            Add(pool, new Vector3(-28f, 0.15f, 14f)).Scale = new Vector3(16.5f, 1f, 18.3f);
        }
        if (!emptied && room > 0)
        {
            Material wood = WeatheredTimber() ?? FieldMaterial(new Color("#6b4f35"));
            Add(new BoxMesh { Size = new Vector3(9f, 5.5f, 6.5f), Material = wood }, new Vector3(26f, 2.8f, -18f));
        }

        var torch = new CylinderMesh
        {
            TopRadius = 0.45f, BottomRadius = 0.8f, Height = 15.7f, RadialSegments = 6,
            Material = FieldMaterial(new Color("#795333")),
        };
        Vector3 hearth = new(-19f, 9.6f, -8f);
        Add(torch, hearth);
        var glow = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color("#ffcb6f"),
            EmissionEnabled = true,
            Emission = new Color("#fbaa54"),
            EmissionEnergyMultiplier = 1.33f,
        };
        _previewFlame = Add(new SphereMesh { Radius = 1f, Height = 4.2f, Rings = 4, RadialSegments = 7, Material = glow },
            hearth + Vector3.Up * 9f);
        _previewTorch = new OmniLight3D
        {
            Position = hearth + new Vector3(0f, 10f, 3f),
            OmniRange = 69f,
            OmniAttenuation = 1.1f,
            LightColor = new Color("#ffc582"),
            LightEnergy = 1.9f,
        };
        _fortifications.AddChild(_previewTorch);
        _sun.LightColor = new Color("#a5c8d0");
        _sun.LightEnergy = room == 0 ? 0.51f : 0.38f;
        _sun.RotationDegrees = new Vector3(-39f, -25f, 0f);
        if (_viewport.GetChildren().OfType<WorldEnvironment>().FirstOrDefault()?.Environment is { } environment)
        {
            environment.BackgroundColor = new Color("#171e25");
            environment.AmbientLightColor = new Color("#9ea6c5");
            environment.AmbientLightEnergy = 0.39f;
        }
        _camera.Size = 116f;
        _camera.Position = new Vector3(room == 0 ? 24f : -22f, 54f, 108f);
        _camera.LookAt(new Vector3(0f, 11f, -17f), Vector3.Up);

        MeshInstance3D Add(Mesh mesh, Vector3 at)
        {
            var instance = new MeshInstance3D { Mesh = mesh, Position = at };
            _fortifications.AddChild(instance);
            return instance;
        }

        static void Place(List<Transform3D> batch, Vector3 at, Vector3 scale, float yaw) =>
            batch.Add(new Transform3D(new Basis(Vector3.Up, yaw).ScaledLocal(scale), at));
    }

    internal void StageCaveVisitor(Texture2D? sheet, Rect2 source, int room)
    {
        _used = 0;
        _contactsUsed = 0;
        if (sheet is not null)
        {
            var feet = new Vector2(room == 0 ? 11f : 4f, room == 0 ? 19f : 13f);
            AddContact(feet);
            AddSprite(sheet, source, feet, new Vector2(0f, 2f - source.Size.Y * 0.5f), new Color("#e5d5c9"));
            _billboards[_used - 1].PixelSize = 0.82f;
        }
        EndFrame();
    }

    internal void LightCavePreview(float time)
    {
        float flicker = Mathf.Sin(time * 8.4f) * 0.09f + Mathf.Sin(time * 17.2f) * 0.04f;
        if (_previewTorch is { } torch && _previewFlame is { } flame)
        {
            torch.LightEnergy = 1.9f + flicker;
            flame.Scale = new Vector3(1f - flicker * 0.8f, 1f + flicker * 1.4f, 1f);
        }
    }
}
