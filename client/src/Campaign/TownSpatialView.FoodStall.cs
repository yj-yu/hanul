using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // Merchants prop the cover up on delivery days. Keep the original
    // counter, lamp and basket heights, and leave a real gap for picking.
    private const float MarketLift = 13f;
    private sealed record FoodStall(MeshInstance3D Stand, MeshInstance3D Stock, bool Raised)
    {
        public float Lift => Raised ? MarketLift : 0f;
        public Vector2 Centre { get; set; } = Vector2.Inf;
        public (int Filled, bool Shortage, MarketCloth Cargo) Display { get; set; } = (-1, false, MarketCloth.None);
    }

    private FoodStall? _foodStall;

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
        if (_foodStall is not { } stall || !AttachedToField(stall.Stand) || !stall.Stand.Visible) return false;
        // Test in the stall's frame so the empty corners of its rotated footprint
        // and the gap beneath the awning remain walkable through a camera orbit.
        Transform3D local = stall.Stand.GlobalTransform.AffineInverse();
        Vector2 pixel = screen * _renderDensity;
        Vector3 ray = _camera.ProjectRayOrigin(pixel);
        Vector3 start = local * ray;
        float reach = _camera.Far;
        if (RoomView) CastRoomSteps(screen, out _, out reach);
        reach = Mathf.Min(reach, maxDepth - _camera.Near);
        Vector3 end = local * (ray + _camera.ProjectRayNormal(pixel) * reach);
        float lift = stall.Lift;
        if (new Aabb(-17f, 15f + lift, -11f, 34f, 8f, 14f).IntersectsSegment(start, end)
            || stall.Display.Shortage && new Aabb(-5f, 11f + lift, 3f, 10f, 10f, 2f).IntersectsSegment(start, end)
            || new Aabb(-15f, 0f, -4f, 30f, 11f, 14f).IntersectsSegment(start, end)) return true;
        for (int side = -1; side <= 1; side += 2)
        {
            float x = side * 14f;
            if (new Aabb(x - 1, 0, -10, 2, 20 + lift, 2).IntersectsSegment(start, end)
                || new Aabb(x - 1, 0, 0, 2, 20 + lift, 2).IntersectsSegment(start, end)
                || new Aabb(x - 2, 9, 1, 4, 7, 4).IntersectsSegment(start, end)) return true;
        }
        return false;
    }

    private ArrayMesh MarketFrame(bool raised)
    {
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
            Beam(x, 20.7f + lift, -4.5f, 1.4f, 5f, 1.4f, gilt);
            // The lamp paper shares the town's dusk switch, even on low graphics.
            Beam(x, 16, 3, 0.65f, 4, 0.65f, ink);
            Beam(x, 14.8f, 3, 3.6f, 1, 3.6f, ink);
            Beam(x, 10, 3, 3.6f, 1, 3.6f, ink);
            Beam(x, 8.7f, 3, 1.1f, 2, 1.1f, new("#ca3933"));
            RackBox(lamp, new(x, 12.4f, 3), new(3.2f, 4, 3.2f), Colors.White);
        }

        SewMarketAwning(stand, lift);
        for (int i = 0; i < 6; i++) WeaveFoodBasket(stand, FoodBasketSeat(i));
        stand.GenerateNormals();
        ArrayMesh mesh = FinishFieldSurface(stand, RackMaterial(0.19f));
        lamp.GenerateNormals();
        lamp.SetMaterial(_lanternPaper);
        lamp.Commit(mesh);
        return mesh;
    }

    private FoodStall BuildFoodStall(bool raised)
    {
        var root = new MeshInstance3D
        {
            Name = "FoodMarket",
            Mesh = MarketFrame(raised),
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
        var stock = new MeshInstance3D { Name = "Produce" };
        root.AddChild(stock);
        return new FoodStall(root, stock, raised);
    }

    private static void SewMarketAwning(SurfaceTool cloth, float lift)
    {
        // Sag between the two end posts, with a raised ridge and upturned corners.
        Vector3 Fold(int across, int seam)
        {
            float t = across / 5f - 1f;
            float y = seam switch { 0 => 18f, 1 => 19.2f, 2 => 21f, 3 => 18.7f, _ => 17.4f };
            return new(t * 17, y + lift + t * t * 2f - (across & 1) * 0.42f, seam * 3.5f - 11);
        }
        Color sea = new("#17858d"), jade = new("#54c5b4"), hem = new("#143c56"), gold = new("#ffd677");
        for (int i = 0; i < 10; i++)
        {
            Color stripe = i is 0 or 9 ? hem : i is 1 or 8 ? gold : (i & 1) == 0 ? jade : sea;
            for (int j = 0; j < 4; j++)
                ColoredQuad(cloth, Fold(i, j), Fold(i + 1, j), Fold(i, j + 1), Fold(i + 1, j + 1), stripe);
            Vector3 a = Fold(i, 4), b = Fold(i + 1, 4);
            Vector3 c = a + Vector3.Down * (i % 2 == 0 ? 1.2f : 2.8f);
            Vector3 d = b + Vector3.Down * (i % 2 == 0 ? 2.8f : 1.2f);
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
            for (int side = -1; side <= 1; side += 2)
                RackBox(goods, new(side * 1.5f, 16 + lift, 3.7f), new(2.6f, 8, 1), new("#eb4037"), side * 0.48f);
            RackBox(goods, new(0, 16.5f + lift, 4.2f), new(2.9f, 2.9f, 1.2f), new("#ffe49b"), 0.78f);
        }
        goods.GenerateNormals();
        return FinishFieldSurface(goods, RackMaterial(0.38f));
    }
}
