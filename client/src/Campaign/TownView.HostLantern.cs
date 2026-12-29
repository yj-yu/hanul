using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public sealed partial class TownView
{
    private static ImageTexture? _hostLantern;
    internal static ImageTexture HostLantern => _hostLantern ??= PaintHostLantern();

    // World pixels. The grip rests at the belt, with the red silk and split
    // tassel hanging clear of the resident's face on either side of the walk.
    private static ImageTexture PaintHostLantern()
    {
        string[] rows =
        [
            "...g....g...",
            "..kagggggak.",
            "..kwk...b...",
            "..kwk.cgggc.",
            "..kwk.kcbck.",
            "..kwkksrrrsk",
            "..kwkraggaar",
            "..kwkrghhhgr",
            "..kwkrghhhgr",
            ".kwk.ragggar",
            ".kwk.ksrrrsk",
            ".kwk..kbbbk.",
            "kwk.....g...",
            "kgk....rs...",
            "kbk....rsr..",
            ".k.....s.s..",
        ];
        const string key = "kbwsraghc";
        Color[] ink =
        [
            new("#21192c"), new("#60312e"), new("#bd7243"), new("#a31b31"),
            new("#f4432c"), new("#ff9c28"), new("#ffdb58"), new("#fffbd7"), new("#45daff"),
        ];
        using var art = Image.CreateEmpty(rows[0].Length, rows.Length, false, Image.Format.Rgba8);
        for (int y = 0; y < rows.Length; y++)
        for (int x = 0; x < rows[y].Length; x++)
            if (rows[y][x] != '.') art.SetPixel(x, y, ink[key.IndexOf(rows[y][x])]);
        return ImageTexture.CreateFromImage(art);
    }

    private static Vector2 HostLanternOffset(Npc host, bool left)
    {
        float lift = !host.Moving || UiFx.Still || GameOptions.LowGraphics ? 0f
            : Mathf.Sin(host.Walked * Mathf.Tau / 24f) * .65f;
        // Leave a pixel of air between the upright and the eyes, even
        // when the light has to pass to the camera-facing hand.
        return new Vector2(left ? -9.5f : 9.5f, -12f + lift);
    }

    // Keep the same knot in sight when the resident walks on alone and
    // when we come to meet them. Never take the light away from a cart.
    private bool HoldingHostLight(Npc npc) => npc == SquareHost
        || (_gateHost == null && !_showingCart && !_checkingShelf
            && _hostTrip is { Walker: var person, Rice: false, Returning: false, Venue: not null } trip
            && npc == person && npc.Path == trip.Path && !npc.Indoors && !npc.PaidMarketShift
            && npc != _framedSpeaker && (trip.Path.Count > 0 || WalkingToContact && npc == _pendingNpc
                || npc.Id == _pausedContact)
            && !HasBasket(npc) && !HasWarmBowl(npc) && !ShowsWorkGear(npc));

    private bool CartLamp(Npc npc) => _gateHost == null && _run!.World.IsNight
        && (_showingCart && npc == _unloader || _checkingShelf && npc == _cartPorter);

    private bool LampHand(TownSpatialView view, Npc npc, bool left)
    {
        if (CartLamp(npc) && _showingCart && _deliveryAt is { } load)
            return view.FieldDirection(npc.Position - load).X < 0;
        bool outside = npc.Position.DistanceSquaredTo(_hero) <= 23 * 23
            ? view.FieldDirection(npc.Position - _hero).X < 0 : left;
        return ClearLampHand(npc, outside, view);
    }

    private bool FlatLampLeft(Npc host) => ClearLampHand(host,
        HoldingHostLight(host) && host.Position.DistanceSquaredTo(_hero) <= 23 * 23
            ? host.Position.X < _hero.X : host.FaceLeft, null);

    private bool ClearLampHand(Npc host, bool left, TownSpatialView? view)
    {
        // In a narrow square the pennant and lantern can have only one
        // stopping place each. Keep the poles still and use the free hand.
        if (host != SquareHost || host.Moving || _vanguard is not { } guard || IsMarketGuide
            || OnSquareRoad || guard.Feet.DistanceSquaredTo(_hero) < 13 * 13) return left;
        Vector2 Relative(Vector2 feet) => view == null ? feet - host.Position
            : (view.GroundToView(feet) - view.GroundToView(host.Position)) / view.ActorZoom;
        var bearer = Relative(guard.Feet);
        var here = HostLanternOffset(host, left);
        if (Mathf.Abs(bearer.X - here.X) > 17f || bearer.Y is < -15f or > 31f) return left;
        var other = HostLanternOffset(host, !left);
        if (Mathf.Abs(bearer.X - other.X) <= Mathf.Abs(bearer.X - here.X)) return left;
        var traveller = Relative(_hero);
        return Mathf.Abs(traveller.X - other.X) < 11f && Mathf.Abs(traveller.Y) < 17f ? left : !left;
    }

    private void DrawFlatHostGear(Node2D canvas, Npc host)
    {
        bool hand = FlatLampLeft(host);
        if (HoldingHostLight(host))
        {
            var corner = DrawFlatHostLantern(canvas, host.Position, HostLanternOffset(host, hand), hand);
            if (host != _gateHost && _hostTrip is { } trip && trip.Walker == host)
                _hostLanternFrame = new(trip, -1, corner, hand, host.Position.Y);
            if (host == _gateHost ? !_run!.ArrivedTogether(host.Id, _region) : !CarriesRoadBundle(host))
            {
                if (HasSupperBowl(host)) ShowSupperBowl(null, canvas, host.Position, hand, host.Position.DistanceTo(_hero));
                return;
            }
        }
        FieldView.ShowTravelPack(null, canvas, host.Position, hand);
    }

    // Keep the route that owned the displayed lamp. A resident may already
    // have changed hands or been sent to a different job between Light frames.
    private readonly record struct HostLanternFrame(HostTrip Trip, int Slot, Vector2 Corner = default,
        bool Left = false, float Depth = 0f);
    private HostLanternFrame? _hostLanternFrame;

    private bool HostLanternAt(Npc npc, Vector2 screen)
    {
        if (_hostLanternFrame is not { } frame || !ReferenceEquals(frame.Trip, _hostTrip)
            || frame.Trip.Walker != npc || npc == _gateHost || Inside || Building || Chatting
            || !HoldingHostLight(npc) || !_npcs.Contains(npc) || StreetCaptionAt(screen)
            || PointerOverSpeech(screen)) return false;
        foreach (var bubble in _ambientBubbleBounds)
            if (bubble.HasPoint(screen)) return false;

        if (SpatialActive)
            return frame.Slot >= 0 && _streetNpcSlots.GetValueOrDefault(frame.Slot) == npc
                && !_conversationCutaway.Contains(npc) && _spatial!.StreetSpriteAt(screen, direct: true) == frame.Slot
                && !_spatial.HitsDelivery(screen);

        if (frame.Slot >= 0 || _world is not { Visible: true } layer) return false;
        Vector2 point = (screen - layer.Position) / layer.Scale;
        return FlatGearInk(HostLantern, new Rect2(Vector2.Zero, HostLantern.GetSize()), point - frame.Corner, frame.Left)
            && FlatGearVisible(frame.Depth, point, screen, npc);
    }

    // Save the actual cloth slot alongside the resident's body. In Light mode
    // the walker can have taken another step since this frame was drawn.
    private int _roadBundleSlot = -1;

    private bool RoadBundleAt(Npc npc, Vector2 screen)
    {
        if (Inside || Building || npc.Indoors || npc == _gateHost || !CarriesRoadBundle(npc)
            || !_npcs.Contains(npc) || StreetCaptionAt(screen)) return false;
        if (SpatialActive)
            return _roadBundleSlot >= 0 && _streetNpcSlots.GetValueOrDefault(_roadBundleSlot) == npc
                && _spatial!.StreetSpriteAt(screen, direct: true) == _roadBundleSlot && !_spatial.HitsDelivery(screen);

        // The flat layer rounds its camera translation and sorts by feet.
        Vector2 point = (screen - _world!.Position) / _zoom;
        return FieldView.FlatTravelPackAt(point, npc.Position, FlatLampLeft(npc)) && FlatGearVisible(npc, point, screen);
    }

    private bool FlatGearVisible(Npc npc, Vector2 point, Vector2 screen) =>
        FlatGearVisible(npc.Position.Y, point, screen, npc);

    private bool FlatGearVisible(float depth, Vector2 point, Vector2 screen, Npc? npc = null)
    {
        if (_run?.Hero is not { } hero) return false;
        // At equal depth, a shelf draws after actors and stalls.
        bool InFront(float y) => y > depth || npc != null && y == depth;
        if (InFront(_hero.Y + .1f) && Covers(_hero, null)) return false;
        foreach (var other in _npcs)
            if (other != npc && !other.Indoors && InFront(other.Position.Y) && Covers(other.Position, other)) return false;
        if (_stall is { } stall && InFront(stall.Y) && HitsStall(screen)) return false;
        foreach (var placed in _placed)
        {
            if (placed.FeetY <= depth) continue;
            var sprite = placed.Sprite;
            if (FlatGearInk(sprite.Sheet, sprite.Source, point - placed.Position, sprite.Mirrored)) return false;
        }
        return true;

        bool Covers(Vector2 feet, Npc? walker)
        {
            Vector2 size = Vector2.One * SpriteSize;
            var pixel = point - (feet + PersonSpriteOffset * PersonScale - size * .5f).Round();
            if (!new Rect2(Vector2.Zero, size).HasPoint(pixel)) return false;
            var (sheet, source) = walker != null ? SpatialStreetArt(walker, walker.FaceRear)
                : PersonArt(hero.Culture, hero, -1, _faceRear, _moving, _walked);
            return sheet != null ? FlatGearInk(sheet, source, pixel * source.Size / size, walker?.FaceLeft ?? _faceLeft)
                : new Rect2(feet + new Vector2(-4, -16) * PersonScale, new Vector2(8, 16) * PersonScale).HasPoint(point);
        }
    }

    private bool FlatGearInk(Texture2D texture, Rect2 source, Vector2 pixel, bool mirrored)
    {
        if (!new Rect2(Vector2.Zero, source.Size).HasPoint(pixel)) return false;
        if (!_sheetImages.TryGetValue(texture, out var sheet))
            _sheetImages[texture] = sheet = texture.GetImage();
        if (mirrored) pixel.X = source.Size.X - 1 - (int)pixel.X;
        return sheet != null && sheet.GetPixelv((Vector2I)(source.Position + pixel)).A > .5f;
    }

    // Read yesterday's paid table only for a resident who is already
    // here. Neither the bowl nor its click can summon or invite a guest.
    internal static bool SharedSupperYesterday(CampaignRun run, int region, int guest) =>
        guest >= 0 && run.World is { IsNight: true, Day: > 0 } world
        && world.SharedTable(new(run.HeroId, guest, region, world.Day - 1, Rice: false))
        && run.AwaitingBattle == null && run.Hero is { Army: < 0 } && !run.OnSearchShift(region, guest);

    private bool HasSupperBowl(Npc host) =>
        host == SquareHost && !InWatch(host) && !WatchHasPriority && host != _searchShift?.Person
        && !_showingCart && !_checkingShelf && _run is { } run && SharedSupperYesterday(run, _region, host.Id)
        && !HasBasket(host) && !CarriesTablewareOrRice(host) && !HasWarmBowl(host) && !ShowsWorkGear(host);

    // Use the same empty blue glaze and cloth as the return from supper.
    // Raise the free hand as the traveller comes abreast, below both faces.
    internal static void ShowSupperBowl(TownSpatialView? view, CanvasItem canvas, Vector2 feet,
        bool lampLeft, float distance)
    {
        float lift = TownSpatialView.SteadyCamera || GameOptions.LowGraphics
            ? 1f : 1f - Mathf.SmoothStep(20f, 32f, distance);
        float x = (lampLeft ? 1f : -1f) * (5.2f + lift);
        float height = HeldLoadHeight + 1.9f * lift;
        var art = EmptyBowlInHand(lampLeft ? BowlGrip.Left : BowlGrip.Right);
        if (view != null)
            view.StageHeldMeasure(art, feet, view.RiceGroundRight * x, false, height, HeldLoadScale, Colors.White);
        else
        {
            Vector2 size = (art.GetSize() * HeldLoadScale).Round();
            Vector2 corner = (feet + new Vector2(x, -height) - size * .5f).Round();
            canvas.DrawTextureRect(art, new Rect2(corner, size), false);
        }
    }

    internal static Vector2 DrawFlatHostLantern(CanvasItem canvas, Vector2 feet, Vector2 offset, bool left)
    {
        Vector2 size = HostLantern.GetSize();
        Vector2 corner = (feet + offset - size * .5f).Round();
        if (left) size.X = -size.X;
        // The flat street's night tint also covers its actors. Keep the silk lit.
        Color shade = canvas.Modulate;
        Color light = new(1f / Mathf.Max(.3f, shade.R), 1f / Mathf.Max(.3f, shade.G), 1f / Mathf.Max(.3f, shade.B));
        Vector2 pool = feet + Vector2.Right * offset.X;
        canvas.DrawTextureRect(WorldLight.Glow, new Rect2(pool - new Vector2(11, 5), new Vector2(22, 10)),
            false, light * new Color(1f, .58f, .16f, .32f));
        canvas.DrawTextureRect(HostLantern, new Rect2(corner, size), false, light);
        return corner;
    }
}

public partial class FieldView
{
    // Match the rounded destination and horizontal flip in ShowTravelPack.
    internal static bool FlatTravelPackAt(Vector2 point, Vector2 feet, bool lampLeft)
    {
        var offset = new Vector2(lampLeft ? 8 : -8, -10);
        var pixel = point - (feet + offset - BundleFrame.Size * .5f).Round();
        if (!new Rect2(Vector2.Zero, BundleFrame.Size).HasPoint(pixel)) return false;
        int x = lampLeft ? (int)pixel.X : (int)BundleFrame.Size.X - 1 - (int)pixel.X;
        return TravellerDots[(int)BundleFrame.Position.Y + (int)pixel.Y][(int)BundleFrame.Position.X + x] != '.';
    }
}

internal sealed partial class TownSpatialView
{
    private MeshInstance3D? _hostPool;

    internal void ShowHostLantern(Texture2D silk, Vector2 feet, Vector2 offset, bool left)
    {
        Basis camera = _camera.GlobalTransform.Basis;
        // Keep the grip in front of the resident without shifting it along the street.
        AddBillboard(silk, new Rect2(Vector2.Zero, silk.GetSize()), SpriteOrigin(feet) + camera.Z * .25f,
            offset, Colors.White, left, markOcclusion: false);
        if (_hostPool == null)
        {
            _hostPool = new MeshInstance3D
            {
                Mesh = new PlaneMesh
                {
                    Size = Vector2.One * 23f,
                    Material = WatchGlow(.34f, BaseMaterial3D.BillboardModeEnum.Disabled),
                },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            _viewport.AddChild(_hostPool);
        }
        _hostPool.Position = GroundActorSpatial(feet, .21f) + camera.X * offset.X;
        _hostPool.Show();
    }

    internal void HideHostLantern() => _hostPool?.Hide();
}
