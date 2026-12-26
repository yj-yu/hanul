using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // LayTown puts a non-venue house at the east end of the wall. Use its lot
    // for both the model and the picking pass, leaving the gate and shops alone.
    private bool IsGateBuilding(string piece) => piece != "gate" && (piece != "house_2" || _reachSite == null);

    private const float TowerFace = 11f;
    private const float SealHeight = 37f;
    private const float GreatSpringHeight = 42f;
    private const float WildSpringHeight = 46f;
    private static float ReachHeight(int kind) => kind switch { 1 => SealHeight, 2 => GreatSpringHeight, _ => WildSpringHeight };
    private (Transform3D Pose, int Kind, Node3D Glow)? _reachSite;
    private bool _reachAwake;
    private readonly Dictionary<int, ArrayMesh> _reachMeshes = new();
    private StandardMaterial3D? _reachInlay;

    internal Vector2 ReachSiteMark
    {
        get
        {
            if (_reachSite is not { } site) return Vector2.Inf;
            Vector3 point = site.Pose.Origin + Vector3.Up * ReachHeight(site.Kind);
            if (site.Kind == 1)
            {
                // The engraving is repeated on all four faces. Follow the near one on orbit.
                Vector3 eye = site.Pose.Basis.Transposed() * (_camera.Position - point);
                Vector3 face = Mathf.Abs(eye.X) > Mathf.Abs(eye.Z)
                    ? site.Pose.Basis.X * Mathf.Sign(eye.X) : site.Pose.Basis.Z * Mathf.Sign(eye.Z);
                point += face * (TowerFace + 0.15f);
            }
            return ProjectToView(point);
        }
    }

    // The region chooses the lot once before AddFieldTown. Only the light changes
    // when the hero records a visit, even if the same field stays on screen.
    internal void ShowReachSite(Vector2 town, Vector2 entrance, int kind, bool awakened)
    {
        if (kind is < 1 or > 3) return;
        if (_reachSite is null)
        {
            _reachInlay ??= RackMaterial(0f);
            if (!_reachMeshes.TryGetValue(kind, out var mesh))
            {
                mesh = MakeReachMesh(kind, _reachInlay);
                _reachMeshes.Add(kind, mesh);
            }
            var model = new MeshInstance3D
            {
                Name = kind switch { 1 => "SealedTower", 2 => "GreatWell", _ => "WildWell" },
                Mesh = mesh,
                Position = Spatial(new Vector2(entrance.X + 95f, town.Y + 6f)),
                Rotation = Vector3.Up * (kind == 1 ? -0.18f : kind == 3 ? Mathf.DegToRad(_baseCameraYaw) : 0f),
            };
            _fortifications.AddChild(model);
            model.AddChild(new MeshInstance3D
            {
                Mesh = _contactMesh, Position = Vector3.Up, Scale = new(4.2f, 1, 7.4f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
            _reachSite = (model.Transform, kind, ReachGlow(model, kind));
            if (kind == 3)
            {
                // Steam shares the spring's still-frame and low-graphics controls.
                _springSteamShader ??= new Shader { Code = SpringSteamShader };
                var steam = new ShaderMaterial { Shader = _springSteamShader };
                TrackWaterMotion(steam);
                model.AddChild(new MeshInstance3D
                {
                    Mesh = new QuadMesh { Size = new Vector2(21, 32), Material = steam },
                    Position = new Vector3(1, 58, 1),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                });
            }
        }
        else if (_reachAwake == awakened) return;
        _reachAwake = awakened;
        _reachSite.Value.Glow.Visible = awakened;
        _reachInlay!.AlbedoColor = awakened ? Colors.White : new Color("#787070");
        _reachInlay.EmissionEnergyMultiplier = awakened ? 2.3f : 0.14f;
    }

    // One depth-tested pass. The four inscriptions cast light on the stone,
    // while the two springs glow from inside the outcrop.
    private Node3D ReachGlow(Node3D model, int kind)
    {
        bool tower = kind == 1;
        var tint = new Color(kind switch { 1 => "#43ffdc", 2 => "#ffcb50", _ => "#ff6538" });
        var material = new StandardMaterial3D
        {
            AlbedoTexture = WorldLight.Glow,
            AlbedoColor = new Color(tint, tower ? 0.32f : 0.46f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            BillboardMode = tower ? BaseMaterial3D.BillboardModeEnum.Disabled : BaseMaterial3D.BillboardModeEnum.Enabled,
        };
        var mesh = new QuadMesh { Size = Vector2.One * (tower ? 42 : 48), Material = material };
        var glows = new Transform3D[tower ? 4 : 1];
        for (int i = 0; i < glows.Length; i++)
        {
            var face = new Basis(Vector3.Up, i * Mathf.Pi / 2f);
            Vector3 at = Vector3.Up * ReachHeight(kind);
            if (tower) at += face.Z * (TowerFace + 0.4f);
            glows[i] = new Transform3D(face, at);
        }
        return AddFieldInstances(mesh, glows, model, castShadows: false)!;
    }

    private static ArrayMesh MakeReachMesh(int kind, Material inlay)
    {
        using var stone = FieldSurface();
        using var vein = FieldSurface();
        stone.SetSmoothGroup(uint.MaxValue);
        vein.SetSmoothGroup(uint.MaxValue);
        if (kind == 1) SealedTower(stone, vein);
        else if (kind == 2) GreatWell(stone, vein);
        else WildWell(stone, vein);
        stone.GenerateNormals();
        stone.Index();
        var mesh = FinishFieldSurface(stone, RackMaterial(0.18f));
        vein.GenerateNormals();
        vein.Index();
        vein.SetMaterial(inlay);
        vein.Commit(mesh);
        return mesh;
    }

    // Join two polygon rings. Off-centre upper rings let the wild outcrop
    // bend away from the spring without a separate mesh for each rock.
    private static void ReachBand(SurfaceTool mesh, int sides, float bottom, float foot, float top, float rim,
        Color tint, Vector3 start = default, Vector3 end = default)
    {
        Vector3 Corner(int i)
        {
            float a = (i - 0.5f) * Mathf.Tau / sides;
            return new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
        }
        start.Y = bottom;
        end.Y = top;
        Vector3 previous = Corner(0);
        for (int i = 0; i < sides; i++)
        {
            Vector3 next = Corner(i + 1);
            Color face = tint.Darkened((i * 3 % 5) * 0.035f);
            if (rim == 0f)
            {
                mesh.SetColor(face);
                mesh.AddVertex(start + previous * foot);
                mesh.AddVertex(end);
                mesh.AddVertex(start + next * foot);
            }
            else
            {
                ColoredQuad(mesh, start + previous * foot, end + previous * rim, start + next * foot, end + next * rim, face);
            }
            previous = next;
        }
    }

    private static void SealedTower(SurfaceTool stone, SurfaceTool vein)
    {
        Color basalt = new("#28283b"), dark = new("#151625"), bevel = new("#48485a");
        Color bronze = new("#ac845a"), jade = new("#24ecc9"), pearl = new("#b1ffee");
        float shaft = TowerFace * Mathf.Sqrt(2f);
        ReachBand(stone, 8, -3, 18, 4, 18, dark);
        ReachBand(stone, 8, 4, 18, 6, 17, bevel);
        ReachBand(stone, 8, 6, 17, 6, 0, basalt);
        ReachBand(stone, 4, 6, 17, 10, shaft, bevel);
        ReachBand(vein, 4, 10, shaft, 11, shaft, jade);
        ReachBand(stone, 4, 11, shaft, 48, shaft, basalt);
        ReachBand(stone, 4, 48, shaft, 49, 17, bronze);
        ReachBand(stone, 4, 49, 17, 52, 17, dark);
        ReachBand(stone, 4, 52, 17, 55, 13, bevel);
        ReachBand(vein, 4, 55, 13, 56, 13, jade);
        ReachBand(stone, 4, 56, 13, 65, 4, basalt);
        ReachBand(stone, 4, 65, 4, 66, 0, bronze);

        // Smooth, sealed black stone. A stepped knot runs down each face,
        // with finer bronze cuts on the two edges. No door or windows.
        for (int i = 0; i < 4; i++)
        {
            var face = new Basis(Vector3.Up, i * Mathf.Pi / 2f);
            void Cut(SurfaceTool mesh, float x, float y, float w, float h, Color tint)
            {
                Vector3 p = face * new Vector3(x, y, TowerFace + 0.15f);
                Vector3 u = face.X * (w * 0.5f), v = Vector3.Up * (h * 0.5f);
                ColoredQuad(mesh, p - u - v, p - u + v, p + u - v, p + u + v, tint);
            }

            Cut(vein, 0, SealHeight, 3, 4, pearl);
            Cut(vein, 0, 24, 1.8f, 9, jade);
            Cut(vein, 0, 16, 2.5f, 3, pearl);
            RackBox(stone, face * new Vector3(10.5f, 29.5f, 10.5f), new(2, 37, 2), bevel);
            for (int side = -1; side <= 1; side += 2)
            {
                Cut(stone, side * 9, 29.5f, 0.85f, 37, bronze);
                Cut(vein, 0, SealHeight + side * 7.5f, 3, 2, pearl);
                Cut(vein, side * 6, SealHeight, 2, 4, jade);
                for (int step = 1; step <= 2; step++)
                {
                    float dy = 7.5f - step * 2.2f;
                    Cut(vein, side * step * 2, SealHeight + dy, 2.2f, 2.6f, jade);
                    Cut(vein, side * step * 2, SealHeight - dy, 2.2f, 2.6f, jade);
                }
            }
        }
    }

    private static void GreatWell(SurfaceTool stone, SurfaceTool vein)
    {
        Color shade = new("#385057"), jade = new("#24746e"), gold = new("#ce9b4c");
        Color chalk = new("#cec09c"), stream = new("#ffae3e"), foam = new("#fff29a");

        // Two circular cisterns with a star rising from the upper bowl.
        ReachBand(stone, 16, -3, 18, 5, 18, shade);
        ReachBand(stone, 16, 5, 18, 7, 16, chalk);
        ReachBand(stone, 16, 7, 16, 10, 18, jade);
        ReachBand(stone, 16, 10, 18, 11, 18, gold);
        ReachBand(stone, 16, 11, 18, 11, 16, chalk);
        ReachBand(vein, 16, 11, 16, 11, 0, stream);
        ReachBand(stone, 12, 11, 10, 21, 7, shade);
        ReachBand(stone, 12, 21, 7, 24, 14, chalk);
        ReachBand(stone, 12, 24, 14, 28, 14, jade);
        ReachBand(stone, 12, 28, 14, 29, 15, gold);
        ReachBand(stone, 12, 29, 15, 29, 13, chalk);
        ReachBand(vein, 12, 29, 13, 29, 0, stream);
        ReachBand(vein, 8, 29, 5, 34, 2.5f, foam);
        ReachBand(vein, 8, 34, 2.5f, GreatSpringHeight, 7, stream);
        ReachBand(vein, 8, GreatSpringHeight, 7, 55, 0, foam);
        for (int i = 0; i < 8; i++)
        {
            Vector3 axis = Vector3.Back.Rotated(Vector3.Up, i * Mathf.Tau / 8);
            if (i % 2 == 0)
            {
                // Water spills over the lip to the outer pool.
                Vector3 head = axis * 12, edge = axis * 15.2f;
                ReachBand(vein, 5, 11, 2.4f, 29.5f, 1.4f, stream, edge, edge);
                ReachBand(vein, 5, 29, 1.7f, 30, 1.6f, foam, head, edge);
                ReachBand(vein, 5, 30, 1.6f, 30.4f, 0, foam, edge, edge);
            }
            else
            {
                Vector3 petal = axis * 11;
                ReachBand(stone, 4, 28, 3.5f, 35, 2.7f, chalk, petal, petal);
                ReachBand(stone, 4, 35, 2.7f, 40, 0, gold, petal, axis * 13);
            }
        }
    }

    private static void WildWell(SurfaceTool stone, SurfaceTool vein)
    {
        Color rock = new("#54424b"), rust = new("#985247"), cliff = new("#352e40");
        Color fire = new("#ff512a"), spark = new("#ffd573");
        ReachBand(stone, 9, -3, 18, 8, 17, cliff);
        ReachBand(stone, 9, 8, 17, 12, 13, rust);
        ReachBand(vein, 9, 12, 13, 11, 0, fire);

        // Bent strata split around a hot central vent. Carry each seam right
        // around the rock so it still reads when the camera crosses the ridge.
        Crag(-8, -4, -16, 64);
        Crag(8, -5, 18, 53);
        Crag(-10, 6, -15, 32);
        Crag(9, 7, 15, 26);
        Crag(0, 10, -4, 18);
        Vector3 bend = new(-3, 0, 2), crown = new(1, 0, 0);
        ReachBand(vein, 6, 11, 7, 25, 2.5f, fire, end: bend);
        ReachBand(vein, 6, 25, 2.5f, 37, 5, spark, bend, crown);
        ReachBand(vein, 6, 37, 5, WildSpringHeight, 4, fire, crown);
        ReachBand(vein, 6, WildSpringHeight, 4, 53, 0, spark, end: bend);

        void Crag(float x, float z, float lean, float h)
        {
            Vector3 root = new(x, 0, z);
            Vector3 knee = new(lean * 0.9f, 0, z + 1.5f);
            Vector3 neck = new(x * 0.88f, 0, z - 1);
            Vector3 tip = new(lean, 0, z + 1);
            ReachBand(stone, 5, -2, 8, h * 0.53f, 5, rock, root, knee);
            ReachBand(vein, 5, h * 0.53f, 5, h * 0.53f + 1.6f, 5, fire, knee, knee);
            ReachBand(stone, 5, h * 0.53f + 1.6f, 5, h * 0.81f, 4, cliff, knee, neck);
            ReachBand(stone, 5, h * 0.81f, 4, h, 0, rust, neck, tip);
        }
    }
}
