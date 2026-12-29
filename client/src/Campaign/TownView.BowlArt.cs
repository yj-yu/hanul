using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private enum BowlGrip { None, Left, Both, Right }
    private static readonly ImageTexture?[,] StreetBowls = new ImageTexture?[4, 3];
    private static readonly ImageTexture?[] OpenParcels = new ImageTexture?[3];
    private const float ParcelScale = PersonScale;
    private const int ParcelWidth = 27, ParcelRows = 13;
    private const float ParcelHeight = ParcelRows * ParcelScale * .5f;
    private const float SupperHeight = HeldLoadHeight + 2.5f * HeldLoadScale;

    // Top left of the exposed porcelain. The nearer, right-hand bowl goes first.
    private static Vector2I ServingRim(int index) => index == 0 ? new(14, 2) : new(2, 1);

    private readonly record struct BowlFrame(Texture2D Art, Rect2 Bounds, float Depth, int Slot);
    private readonly Dictionary<Npc, BowlFrame> _warmBowls = new(2);
    private BowlFrame? _passingBowl;

    private void StageBowlPass(TownSpatialView? view, Node2D? flat, Npc guest, Npc receiver, Vector2 parcel,
        int given, float phase, Color lit, Vector2? windowFeet)
    {
        Vector2 giver = windowFeet ?? guest.Position;
        Vector2 taker = receiver.Position;
        float t = UiFx.Still ? .6f : phase;
        if (windowFeet.HasValue && !TryMarketPoint(receiver.Position, out taker))
        {
            // A doorway can show just the giver. Stop at the near sleeve.
            taker = giver;
            t = Mathf.Min(t, .3f);
        }

        // Lift from the open cloth, offer, then settle into the same grip
        // used on the walk home. Both sets of fingers touch the rim midway.
        // Lift clear of the near fold before moving back towards the sleeve.
        // Otherwise the cloth wins the depth test over the rising bowl.
        float lift = Mathf.SmoothStep(0f, .21f, t);
        float reach = Mathf.SmoothStep(.15f, .34f, t);
        float pass = Mathf.SmoothStep(.34f, .92f, t);
        Vector2 heading = receiver.Heading;
        if (windowFeet.HasValue && _inside is { } door)
        {
            var outward = DoorOutward(door);
            var depth = door.Venue == "market" && outward.Y < 0 ? -outward : outward;
            heading = new(heading.Dot(outward.Orthogonal()), heading.Dot(depth));
        }
        var (left, rear) = FacingAlong(view?.FieldDirection(heading) ?? heading, receiver.FaceLeft, receiver.FaceRear);
        float side = left ? -1f : 1f;
        var rim = ServingRim(given);
        float start = (rim.X + 5.5f - ParcelWidth * .5f) * ParcelScale;
        // A loose bowl has five rows of steam above its eight rows of glaze.
        float bottom = (ParcelRows - rim.Y + 5f - 6.5f) * ParcelScale;
        float x = Mathf.Lerp(Mathf.Lerp(start, -side * LoadReach(false), reach), side * LoadReach(rear), pass);
        float height = Mathf.Lerp(bottom, SupperHeight, lift) + 5f * pass * (1f - pass);
        Vector2 feet = parcel.Lerp(giver, reach).Lerp(taker, pass);
        BowlGrip offer = left ? BowlGrip.Left : BowlGrip.Right;
        BowlGrip take = left ? BowlGrip.Right : BowlGrip.Left;
        BowlGrip grip = lift < .1f ? BowlGrip.None : pass < .26f ? offer : pass > .74f ? take : BowlGrip.Both;
        _passingBowl = DrawHeldBowl(view, flat, guest, feet, x, height, HotBowlInHand(grip),
            rear && pass >= .95f, lit, windowFeet.HasValue, Mathf.Lerp(ParcelScale, HeldLoadScale, lift));
    }

    private void StageWarmBowl(TownSpatialView? view, Node2D? flat, Npc npc, bool left, bool rear, Color lit,
        Vector2? windowFeet = null)
    {
        float step = npc.Moving && !UiFx.Still && !GameOptions.LowGraphics
            ? .6f * Mathf.Sin(npc.Walked * Mathf.Tau / 24f) : 0f;
        bool returning = ReturningBowl(npc);
        float x = (left ? -1f : 1f) * (returning ? (rear ? 8f : 6.5f) : LoadReach(rear));
        BowlGrip grip = left ? BowlGrip.Right : BowlGrip.Left;
        var art = returning ? EmptyBowlInHand(grip) : HotBowlInHand(grip);
        var feet = windowFeet ?? npc.Position;
        float height = (returning ? 11f : SupperHeight) + step;
        if (returning && npc.Path.Count == 0 && _stackFeet is { } ledge
            && (!windowFeet.HasValue || TryMarketPoint(ledge, out ledge)))
        {
            float down = UiFx.Still ? .65f : Mathf.SmoothStep(0f, 1f, 1f - npc.Wait / ReturnPause);
            feet = feet.Lerp(ledge, down);
            // Align the upper lip with the final stack. The wrapped bowl
            // has four clear rows above it and the bare bowl has none.
            float lip = ReturnedBowlsArt(_returnedCount + 1).GetHeight();
            height = Mathf.Lerp(height + 2.5f, lip, down);
            x *= 1f - down;
            if (down > .7f)
            {
                art = EmptyBowlArt();
                rear = false;
            }
            height -= art.GetHeight() * .5f - (down > .7f ? 0f : 4f);
        }
        _warmBowls[npc] = DrawHeldBowl(view, flat, npc, feet, x, height,
            art, rear, lit, windowFeet.HasValue, returning ? 1f : HeldLoadScale);
    }

    private ImageTexture HotBowlInHand(BowlGrip grip)
    {
        int curl = UiFx.Still || GameOptions.LowGraphics ? 0 : (int)(_time * 4f) % 3;
        return StreetBowls[(int)grip, curl] ??= PaintStreetBowl(grip, curl);
    }

    private BowlFrame DrawHeldBowl(TownSpatialView? view, Node2D? flat, Npc npc, Vector2 feet, float x, float height,
        ImageTexture art, bool rear, Color lit, bool window, float artScale = 1f)
    {
        if (view != null)
        {
            float scale = window ? WindowRiceScale : 1f;
            Vector2 offset = view.RiceGroundRight * (x * scale);
            var (_, bounds, depth) = view.StageHeldMeasure(art, feet, offset, rear, height * scale, scale * artScale, HandLoadTint(lit));
            int slot = view.StreetSpriteCount - 1;
            if (!window) _streetNpcSlots[slot] = npc;
            return new(art, bounds, depth, slot);
        }

        var size = art.GetSize() * artScale;
        var corner = feet + new Vector2(x, -height) - size * .5f;
        var rect = new Rect2(artScale < HeldLoadScale ? corner : corner.Round(), size);
        flat!.DrawTextureRect(art, rect, false);
        return new(art, rect, feet.Y, -1);
    }

    private bool WarmBowlAt(Npc npc, Vector2 screen)
    {
        if (Inside || Building || npc.Indoors || !_warmBowls.TryGetValue(npc, out var frame)
            || !HasWarmBowl(npc) || !_npcs.Contains(npc) || StreetCaptionAt(screen)) return false;
        if (SpatialActive)
        {
            return frame.Slot >= 0 && _streetNpcSlots.GetValueOrDefault(frame.Slot) == npc
                && _spatial!.StreetSpriteAt(screen, direct: true) == frame.Slot && !_spatial.HitsDelivery(screen);
        }
        Vector2 point = (screen - _world!.Position) / _zoom;
        return frame.Slot < 0 && BowlInk(frame, point) && FlatGearVisible(npc, point, screen);
    }

    private Npc? FlatBowlOwner(Vector2 screen)
    {
        Npc? owner = null;
        float front = float.NegativeInfinity;
        foreach (var (npc, frame) in _warmBowls)
        {
            if (frame.Depth < front || !WarmBowlAt(npc, screen)) continue;
            owner = npc;
            front = frame.Depth;
        }
        return owner;
    }

    private bool WindowBowlAt(Npc npc, Vector2 pointer, out float depth)
    {
        depth = 0f;
        if (_windowRice?.Person == npc && _passingBowl is { } pass && CarriesTablewareOrRice(npc)
            && BowlInk(pass, pointer))
        {
            depth = pass.Depth;
            return true;
        }
        if (!_warmBowls.TryGetValue(npc, out var frame) || !HasWarmBowl(npc) || !BowlInk(frame, pointer)) return false;
        depth = frame.Depth;
        return true;
    }

    private bool BowlInk(BowlFrame frame, Vector2 point)
    {
        if (!frame.Bounds.HasPoint(point)) return false;
        Vector2 size = frame.Art.GetSize();
        return FlatGearInk(frame.Art, new Rect2(Vector2.Zero, size), (point - frame.Bounds.Position) * size / frame.Bounds.Size, false);
    }

    private static ImageTexture WarmBowlArt() => StreetBowls[0, 0] ??= PaintStreetBowl(BowlGrip.None, 0);

    private const string BowlKeys = "kwcbygrfas";
    private static readonly Color[] BowlPalette =
    [
        new("#241931"), new("#fffae6"), new("#62c8ed"), new("#315599"),
        new("#fff185"), new("#ffb452"), new("#be4432"), new("#ffc59a"),
        new("#be633c"), new(1f, .94f, .8f, .83f),
    ];

    private static ImageTexture PaintStreetBowl(BowlGrip grip, int curl) =>
        PaintHandLoad(StreetBowlRows(grip, curl), BowlKeys, BowlPalette);

    private static string[] StreetBowlRows(BowlGrip grip, int curl)
    {
        bool left = grip is BowlGrip.Left or BowlGrip.Both;
        bool right = grip is BowlGrip.Right or BowlGrip.Both;
        string[] rows =
        [
            curl == 1 ? ".....s........." : "......s........",
            curl == 2 ? "......s..s....." : ".....s...s.....",
            curl == 0 ? ".....s....s...." : "......s.s......",
            curl == 1 ? ".......s.s....." : "......s..s.....",
            "...............",
            "....kkkkkkk....",
            "...kwwywwgwk...",
            "..kwggwryggwk..",
            "..kwwwwwwwwwk..",
            (left ? ".kfk" : "...k") + "cwcccbb" + (right ? "kfk." : "k..."),
            (left ? "kffak" : "....k") + "ccbbb" + (right ? "kaffk" : "k...."),
            (left ? ".kaffk" : ".....k") + "ccc" + (right ? "kffak." : "k....."),
            (left ? "..kkk" : ".....") + "kkkkk" + (right ? "kkk.." : "....."),
        ];
        if (grip == BowlGrip.None)
        {
            for (int y = 0; y < rows.Length; y++) rows[y] = rows[y][2..^2];
        }
        return rows;
    }

    private static ImageTexture OpenDishParcel(int given) =>
        OpenParcels[given] ??= PaintOpenParcel(given);

    private static ImageTexture PaintOpenParcel(int given)
    {
        // A foreshortened cloth with one folded corner. Do not move the
        // hem or either bowl when a hand removes the other serving.
        string[] cloth =
        [
            "...........................",
            "...........................",
            "...........kkkkk...........",
            "........kkkhhhhakk.........",
            ".....kkkhhrrrrrrrakk.......",
            "...kkhrrraaarghrrrraakk....",
            ".kkhrrahrrrrrghrrrrrrrakk..",
            "kghrrrrrrrhhrrraaarrrrhhrkk",
            ".kahrraaaaaaarraaaaaarrhgak",
            "...kkahrhrrrrghhrrrrrhakk..",
            "......kkahrrrggrrrhhakk....",
            ".........kkaahhhhaakk......",
            "............kkkkkk.........",
        ];
        using var image = Image.CreateEmpty(ParcelWidth, ParcelRows, false, Image.Format.Rgba8);
        PaintLoadRows(image, cloth, "khrag",
            [new("#241931"), new("#ff9466"), new("#e34542"), new("#912442"), new("#ffd251")], Vector2I.Zero);
        var bowl = StreetBowlRows(BowlGrip.None, 0)[5..];
        for (int i = given; i < 2; ++i) PaintLoadRows(image, bowl, BowlKeys, BowlPalette, ServingRim(i));
        return ImageTexture.CreateFromImage(image);
    }
}
