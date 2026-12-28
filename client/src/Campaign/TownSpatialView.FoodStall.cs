using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // Merchants prop the cover up on delivery days. Keep the original
    // counter, lamp and basket heights, and leave a real gap for picking.
    private const float MarketLift = 13f;
    private const float RollerHeight = MarketLift + 25.5f, RollerDepth = -12f;
    private sealed record FoodStall(MeshInstance3D Stand, MeshInstance3D Stock, bool Raised)
    {
        public float Lift => Raised ? MarketLift : 0f;
        public Vector2 Centre { get; set; } = Vector2.Inf;
        public Aabb Bounds { get; set; }
        public (int Filled, bool Shortage, MarketCloth Cargo) Display { get; set; } = (-1, false, MarketCloth.None);
    }

    private FoodStall? _foodStall;

    // A wall-sized opening would cut away an entire stall. Keep the same
    // depth test and stippled edge, but only open a slit around the walker.
    private static readonly Vector2 StallSight = new(3.05f, 1.92f);
    private static readonly Lazy<Shader> StallProgram = new(() => new Shader
    {
        Code = "#define STREET_VIEW\n" + """
            shader_type spatial;
            render_mode cull_disabled, diffuse_lambert, specular_disabled;
            uniform vec2 stall_sight;
            uniform bool street_lit;
            uniform vec4 lamp_paper : source_color;
            varying vec3 timber;
            varying float elevation;
            """ + "\n" + StreetSightShader + "\n" + """
            void vertex() {
                timber = VERTEX;
                elevation = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
            }
            void fragment() {
                if (!IN_SHADOW_PASS && elevation > 1.2 &&
                        street_cut(VERTEX, VIEW_MATRIX, FRAGCOORD.xy, vec2(1.0, 1.14) * stall_sight)) discard;
                vec3 dye = COLOR.rgb;
                if (!OUTPUT_IS_SRGB) dye = pow(dye, vec3(2.2));
                // Paper glows, the striped cotton and the fruit catch the
                // light only close to the two lanterns on the front posts.
                vec3 delta = vec3(abs(timber.x), timber.yz) - vec3(14.0, 12.4, 3.0);
                float pool = max(0.0, 1.0 - dot(delta, delta) / 182.0);
                bool lamp = COLOR.a < 0.5;
                ALBEDO = lamp ? lamp_paper.rgb * 0.60 : dye * vec3(0.85, 0.78, 0.74);
                if (street_lit) {
                    EMISSION = lamp ? mix(lamp_paper.rgb, vec3(1.0, 0.93, 0.82), 0.17)
                        : dye * vec3(0.33, 0.19, 0.08) * pool * pool;
                }
                ROUGHNESS = 1.0;
            }
            """,
    });

    private ShaderMaterial MarketDye()
    {
        var dye = new ShaderMaterial { Shader = StallProgram.Value };
        dye.SetShaderParameter("stall_sight", StallSight);
        dye.SetShaderParameter("lamp_paper", _lanternPaper.Emission);
        dye.SetShaderParameter("street_lit", _lampMapLit ?? _lanternEmitting);
        if (_streetSight is { } sight)
        {
            dye.SetShaderParameter("street_hero", _wallHero);
            dye.SetShaderParameter("street_guest", _wallGuest);
            dye.SetShaderParameter("street_cart", sight.Cart);
        }
        return dye;
    }

    internal void ShowFoodStall(Vector2? feet, int filled, bool shortage, MarketCloth cargo, bool raised = false)
    {
        // Present clears the old town, including the stall and its contact shadow.
        if (_foodStall is { } old && !AttachedToField(old.Stand)) _foodStall = null;
        if (feet is not { } at)
        {
            _foodStall?.Stand.Hide();
            return;
        }

        FoodStall stall = _foodStall ??= BuildFoodStall(raised);
        if (stall.Raised != raised)
        {
            stall.Stand.Mesh = MarketFrame(raised);
            _foodStall = stall = stall with { Raised = raised, Display = (-1, false, MarketCloth.None) };
        }
        if (stall.Centre != at)
        {
            stall.Centre = at;
            stall.Stand.Position = GroundActorSpatial(at);
        }
        if (!stall.Stand.Visible) stall.Stand.Show();
        filled = Mathf.Clamp(filled, 0, 6);
        if (stall.Display == (filled, shortage, cargo)) return;
        stall.Display = (filled, shortage, cargo);
        stall.Stock.Mesh = filled == 0 && !shortage && cargo == MarketCloth.None
            ? null : FillFoodBaskets(filled, shortage, cargo, stall.Lift);
        // Unpacked cloth can hang past the lip of the counter.
        stall.Bounds = stall.Stand.GetAabb();
        if (stall.Stock.Mesh is { } goods) stall.Bounds = stall.Bounds.Merge(goods.GetAabb());
    }

    private MeshInstance3D? _foodParcel;

    internal void ExchangeFoodParcel(Vector2? counter, Vector2 hero, bool donate, float left)
    {
        if (_foodParcel != null && !AttachedToField(_foodParcel)) _foodParcel = null;
        if (counter is not { } at || left <= 0f)
        {
            _foodParcel?.Hide();
            return;
        }
        if (_foodParcel == null)
        {
            using var cloth = FieldSurface();
            RackBox(cloth, new(0, 0, 0), new(6, 4.3f, 4.5f), new("#dda34b"));
            RackBox(cloth, new(0, 1.8f, 0), new(5.4f, 1.6f, 4.2f), new("#ffdf94"));
            RackBox(cloth, new(0, 0.2f, 0), new(1.2f, 5, 4.8f), new("#93362a"));
            RackBox(cloth, new(0, 3, 0), new(2.5f, 0.9f, 1.5f), new("#bb4931"));
            cloth.GenerateNormals();
            _foodParcel = new MeshInstance3D { Mesh = FinishFieldSurface(cloth, RackMaterial(0.34f)) };
            _fortifications.AddChild(_foodParcel);
        }
        float t = Mathf.Clamp(left / 0.72f, 0f, 1f);
        if (donate) t = 1 - t;
        Vector3 hand = GroundSpatial(hero, 10f) + Vector3.Right * 4f;
        Vector3 shelf = GroundSpatial(at + ReliefForeground * 6f, 8f);
        _foodParcel.Position = hand.Lerp(shelf, t) + Vector3.Up * (4f * t * (1 - t) * 9f);
        _foodParcel.Rotation = new(0, Mathf.DegToRad(_baseCameraYaw), (t - 0.5f) * 0.6f);
        _foodParcel.Show();
    }

    internal bool HitsFoodStall(Vector2 screen, float maxDepth = float.PositiveInfinity)
    {
        if (RoomView) return HitsCourt(screen, maxDepth, board: false);
        var (pixel, camera, ray) = StreetRay(screen);
        if (MarketDepth(camera, ray, Mathf.Min(maxDepth, CameraFar), pixel) is not { } depth) return false;
        if (float.IsFinite(maxDepth)) return true;
        return !CoversDelivery(camera.Origin, ray, depth) && !StreetMeshInFront(camera, ray, pixel, depth - .025f);
    }

    private float MarketOpening(Transform3D camera, Vector3 ray, Vector2 pixel)
    {
        // Only rescale the two dot products measuring the projected opening.
        // Keep the original ray and forward axis for all depth comparisons.
        camera.Basis = camera.Basis.ScaledLocal(new Vector3(StallSight.X, StallSight.Y, 1f));
        return StreetCutaway(camera, ray, pixel).Wall;
    }

    private ArrayMesh? _coveredMarketFrame;

    private ArrayMesh MarketFrame(bool raised)
    {
        // The closed awning belongs to this view's lantern material. The
        // street preview and the first visit can share the same carpentry.
        if (!raised && _coveredMarketFrame != null) return _coveredMarketFrame;
        float lift = raised ? MarketLift : 0f;
        using var stand = FieldSurface();
        using var lamp = FieldSurface();
        Color ink = new("#302333"), cedar = new("#96512f"), ochre = new("#cf8642"), gilt = new("#ffd67b");
        void Beam(float x, float y, float z, float width, float height, float depth, Color color) =>
            RackBox(stand, new(x, y, z), new(width, height, depth), color);

        // Two staggered shelves keep the back row visible over the front row.
        Beam(0, 1.9f, 3, 27, 3.8f, 12, cedar);
        Beam(0, 3.9f, 3, 28, 1, 13, ochre);
        Beam(0, 5.2f, 0, 27, 1.6f, 6, cedar);
        Beam(0, 6.3f, 0, 28, 0.6f, 6.5f, ochre);
        Beam(0, 1, 9, 28, 0.9f, 1, ink);
        Beam(0, 3.8f, 9.5f, 28, 0.6f, 0.5f, gilt);
        for (int side = -1; side <= 1; side += 2)
        {
            float x = side * 14f;
            foreach (float z in new[] { -9f, 1f })
            {
                Beam(x, 9.8f + lift * .5f, z, 1.6f, 20 + lift, 1.6f, ochre);
                Beam(x, 0.85f, z, 2.6f, 2.1f, 2.6f, ink);
                Beam(x, 15, z, 2, 1.3f, 2, cedar);
                Beam(x, 16, z, 2.1f, 0.7f, 2.1f, gilt);
            }
            Beam(x, 17.8f + lift, -3, 1.6f, 1.3f, 13, cedar);
            if (raised)
            {
                // The rear uprights now bear the axle. The front stays
                // clear for a laden shoulder passing between the posts.
                Beam(x, RollerHeight - 3.7f, -9f, 1.5f, 6f, 1.5f, cedar);
                Beam(x, RollerHeight - 1.95f, -10.55f, 2f, 1.15f, 4.9f, ochre);
                Beam(x, RollerHeight - .9f, -9f, 2.1f, .65f, 2.1f, gilt);
            }
            else Beam(x, 20.7f, -4.5f, 1.4f, 5f, 1.4f, gilt);
            // The lamp paper shares the town's dusk switch, even on low graphics.
            Beam(x, 16 + lift * .5f, 3, 0.65f, 4 + lift, 0.65f, ink);
            Beam(x, 14.8f, 3, 3.6f, 1, 3.6f, ink);
            Beam(x, 10, 3, 3.6f, 1, 3.6f, ink);
            Beam(x, 8.7f, 3, 1.1f, 2, 1.1f, new("#ca3933"));
            // Street dye reads this vertex channel as the paper marker.
            RackBox(lamp, new(x, 12.4f, 3), new(3.2f, 4, 3.2f), new Color(1, 1, 1, 0));
        }

        if (raised) Beam(0, RollerHeight, RollerDepth, 36.4f, 1.35f, 1.35f, ochre);
        SewMarketAwning(stand, raised);
        for (int i = 0; i < 6; i++) WeaveFoodBasket(stand, FoodBasketSeat(i));
        stand.GenerateNormals();
        ArrayMesh mesh = FinishFieldSurface(stand, RackMaterial(0.19f));
        lamp.GenerateNormals();
        lamp.SetMaterial(_lanternPaper);
        lamp.Commit(mesh);
        if (!raised) _coveredMarketFrame = mesh;
        return mesh;
    }

    private FoodStall BuildFoodStall(bool raised)
    {
        // Keep a moving counter out of the static building pick index.
        // The inn's orthographic view already has its own light and sight lines.
        ShaderMaterial? dye = RoomView ? null : MarketDye();
        if (dye != null) _streetSurfaces.Add(dye);
        var root = new MeshInstance3D
        {
            Name = "FoodMarket",
            Mesh = MarketFrame(raised),
            MaterialOverride = dye,
            Rotation = Vector3.Up * Mathf.DegToRad(_baseCameraYaw),
        };
        _fortifications.AddChild(root);
        root.AddChild(new MeshInstance3D
        {
            Mesh = _contactMesh,
            Position = Vector3.Up * (Deck + 0.15f),
            Scale = new Vector3(3f, 1f, 3f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        var stock = new MeshInstance3D { Name = "Produce", MaterialOverride = dye };
        root.AddChild(stock);
        return new FoodStall(root, stock, raised);
    }

    private static void SewMarketAwning(SurfaceTool cloth, bool rolled)
    {
        // Sag between the two end posts, with a raised ridge and upturned corners.
        Vector3 Fold(int across, int seam)
        {
            float t = across / 5f - 1f;
            float y = seam switch { 0 => 18f, 1 => 19.2f, 2 => 21f, 3 => 18.7f, _ => 17.4f };
            return new(t * 17, y + t * t * 2f - (across & 1) * 0.42f, seam * 3.5f - 11);
        }
        // Wind the very same ten strips onto an octagonal roll. Leave the
        // last handspan of border loose, visible even in a rear view.
        Vector3 Roll(int across, int seam)
        {
            float angle = (seam & 7) * Mathf.Pi / 4f;
            float radius = 1.78f - (across & 1) * .13f;
            return new((across - 5) * 3.4f, RollerHeight - Mathf.Sin(angle) * radius,
                RollerDepth + Mathf.Cos(angle) * radius);
        }
        Color sea = new("#336474"), jade = new("#61a197"), hem = new("#253f58"), gold = new("#d6ad63");
        if (rolled)
        {
            // The ends expose the layers of cotton around the wooden pin.
            foreach (int end in new[] { 0, 10 })
            {
                Vector3 pin = new((end - 5) * 3.4f, RollerHeight, RollerDepth);
                for (int j = 0; j < 8; ++j)
                {
                    Vector3 a = Roll(end, j), b = Roll(end, j + 1);
                    if (end == 0) (a, b) = (b, a);
                    ColoredQuad(cloth, a, b, a.Lerp(pin, .27f), b.Lerp(pin, .27f), hem);
                    ColoredQuad(cloth, a.Lerp(pin, .27f), b.Lerp(pin, .27f), a.Lerp(pin, .68f), b.Lerp(pin, .68f), jade);
                }
            }
        }
        for (int i = 0; i < 10; i++)
        {
            Color stripe = i is 0 or 9 ? hem : i is 1 or 8 ? gold : (i & 1) == 0 ? jade : sea;
            if (rolled)
            {
                for (int j = 0; j < 8; ++j)
                {
                    Color shade = j is 5 or 6 ? stripe.Lightened(.12f) : j is 1 or 2 ? stripe.Darkened(.24f) : stripe;
                    ColoredQuad(cloth, Roll(i, j), Roll(i + 1, j), Roll(i, j + 1), Roll(i + 1, j + 1), shade);
                }
            }
            else
            {
                for (int j = 0; j < 4; j++)
                {
                    Color shade = j == 1 ? stripe.Lightened(.1f) : j == 3 ? stripe.Darkened(.12f) : stripe;
                    ColoredQuad(cloth, Fold(i, j), Fold(i + 1, j), Fold(i, j + 1), Fold(i + 1, j + 1), shade);
                }
            }
            Vector3 a = rolled ? Roll(i, 1) : Fold(i, 4), b = rolled ? Roll(i + 1, 1) : Fold(i + 1, 4);
            float drop = rolled ? .54f : 1f;
            Vector3 c = a + Vector3.Down * ((i % 2 == 0 ? 1.2f : 2.8f) * drop);
            Vector3 d = b + Vector3.Down * ((i % 2 == 0 ? 2.8f : 1.2f) * drop);
            ColoredQuad(cloth, a, b, c, d, hem);
            ColoredQuad(cloth, c, d, c + Vector3.Down * 0.65f, d + Vector3.Down * 0.65f, gold);
        }
    }

    private static Vector3 FoodBasketSeat(int index) =>
        new((index % 3 - 1) * 8.8f, index < 3 ? 4.4f : 6.6f, index < 3 ? 6.4f : 0f);

    private static void WeaveFoodBasket(SurfaceTool mesh, Vector3 at)
    {
        Color reed = new("#bc7738"), light = new("#f9ce7d"), inside = new("#492a2a");
        Vector3 Edge(int i, float h, float radius) =>
            at + new Vector3(Mathf.Cos(i * Mathf.Pi / 4) * 4.1f * radius, h, Mathf.Sin(i * Mathf.Pi / 4) * 3f * radius);
        for (int i = 0; i < 8; i++)
        {
            void Band(float y, float r, float top, float outer, Color color) =>
                ColoredQuad(mesh, Edge(i, y, r), Edge(i + 1, y, r), Edge(i, top, outer), Edge(i + 1, top, outer), color);
            Band(0, 0.76f, 1.9f, 1, (i & 1) == 0 ? reed : new("#e69f51"));
            Band(1.9f, 1, 2.6f, 1, inside);
            Band(2.6f, 1, 2.6f, 0.78f, light);
            Band(2.6f, 0.78f, 0.7f, 0, inside);
        }
    }

    private static ArrayMesh FillFoodBaskets(int filled, bool shortage, MarketCloth cargo, float lift)
    {
        using var goods = FieldSurface();
        if (cargo != MarketCloth.None) UnpackOnCounter(goods, cargo);
        for (int i = 0; i < filled; i++)
        {
            if (i == 1 && cargo != MarketCloth.None) continue;
            Vector3 p = FoodBasketSeat(i);
            Color crop = i switch
            {
                1 => new("#e0452e"), 2 => new("#80c853"), 3 => new("#f38728"),
                5 => new("#ac76cf"), _ => new("#ffcc49"),
            };
            RackBox(goods, p + Vector3.Up * 2.4f, new(5.6f, 1.5f, 3.8f), crop.Darkened(0.24f));
            for (int j = -1; j <= 1; j++)
            {
                float h = j == 0 ? 4.5f : 3.5f;
                RackBox(goods, p + new Vector3(j * 1.95f, h - 0.65f, 0), new(1.9f, 1.9f, 2.6f), crop, -j * 0.28f);
                RackBox(goods, p + new Vector3(j * 1.95f, h + 0.27f, 0.25f), new(1.2f, 0.6f, 1.4f), crop.Lightened(0.46f));
            }
        }
        // A tied red sash is visible in profile and changes the outline for colour-blind players.
        if (shortage)
        {
            Vector3 knot = lift > 0 ? new(13.5f, 16 + lift, 4.25f) : new(0, 16, 3.7f);
            for (int side = -1; side <= 1; side += 2)
                RackBox(goods, knot + new Vector3(side * 1.5f, 0, 0), new(2.6f, 8, 1), new("#eb4037"), side * 0.48f);
            RackBox(goods, knot + new Vector3(0, .5f, .5f), new(2.9f, 2.9f, 1.2f), new("#ffe49b"), 0.78f);
        }
        goods.GenerateNormals();
        return FinishFieldSurface(goods, RackMaterial(0.38f));
    }
}
