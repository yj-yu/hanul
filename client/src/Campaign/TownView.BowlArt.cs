using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private enum BowlGrip { None, Left, Both, Right }
    private static readonly ImageTexture?[,] StreetBowls = new ImageTexture?[4, 3];
    private static readonly ImageTexture?[] OpenParcels = new ImageTexture?[3];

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
        float lift = Mathf.SmoothStep(0f, .29f, t);
        float pass = Mathf.SmoothStep(.3f, .92f, t);
        Vector2 heading = giver - taker;
        var (left, rear) = FacingAlong(view?.FieldDirection(heading) ?? heading, receiver.FaceLeft, receiver.FaceRear);
        float side = left ? -1f : 1f;
        float start = given == 0 ? 5f : -5f;
        float x = Mathf.Lerp(Mathf.Lerp(start, -side * 5f, lift), side * (rear ? 8f : 6.5f), pass);
        float height = Mathf.Lerp(8f, 11f, lift) + 7f * pass * (1f - pass);
        Vector2 feet = parcel.Lerp(giver, lift).Lerp(taker, pass);
        BowlGrip offer = left ? BowlGrip.Left : BowlGrip.Right;
        BowlGrip take = left ? BowlGrip.Right : BowlGrip.Left;
        BowlGrip grip = pass < .26f ? offer : pass > .74f ? take : BowlGrip.Both;
        _passingBowl = DrawHeldBowl(view, flat, guest, feet, x, height, HotBowlInHand(grip), rear && pass >= .95f, lit, windowFeet.HasValue);
    }

    private void StageWarmBowl(TownSpatialView? view, Node2D? flat, Npc npc, bool left, bool rear, Color lit,
        Vector2? windowFeet = null)
    {
        float step = npc.Moving && !UiFx.Still && !GameOptions.LowGraphics
            ? .6f * Mathf.Sin(npc.Walked * Mathf.Tau / 24f) : 0f;
        float x = (left ? -1f : 1f) * (rear ? 8f : 6.5f);
        BowlGrip grip = left ? BowlGrip.Right : BowlGrip.Left;
        var art = ReturningBowl(npc) ? EmptyBowlInHand(grip) : HotBowlInHand(grip);
        var feet = windowFeet ?? npc.Position;
        float height = 11f + step;
        if (ReturningBowl(npc) && npc.Path.Count == 0 && _stackFeet is { } ledge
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
            art, rear, lit, windowFeet.HasValue);
    }

    private ImageTexture HotBowlInHand(BowlGrip grip)
    {
        int curl = UiFx.Still || GameOptions.LowGraphics ? 0 : (int)(_time * 4f) % 3;
        return StreetBowls[(int)grip, curl] ??= PaintStreetBowl(grip, curl);
    }

    private BowlFrame DrawHeldBowl(TownSpatialView? view, Node2D? flat, Npc npc, Vector2 feet, float x, float height,
        ImageTexture art, bool rear, Color lit, bool window)
    {
        if (view != null)
        {
            float scale = window ? WindowRiceScale : 1f;
            Vector2 offset = view.RiceGroundRight * (x * scale);
            var (_, bounds, depth) = view.StageHeldMeasure(art, feet, offset, rear, height * scale, scale, HandLoadTint(lit));
            int slot = view.StreetSpriteCount - 1;
            if (!window) _streetNpcSlots[slot] = npc;
            return new(art, bounds, depth, slot);
        }

        Vector2 corner = (feet + new Vector2(x, -height) - art.GetSize() * .5f).Round();
        flat!.DrawTexture(art, corner);
        return new(art, new Rect2(corner, art.GetSize()), feet.Y, -1);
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

    private static ImageTexture PaintStreetBowl(BowlGrip grip, int curl)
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
        Color[] palette =
        [
            new("#241931"), new("#fffae6"), new("#62c8ed"), new("#315599"),
            new("#fff185"), new("#ffb452"), new("#be4432"), new("#ffc59a"),
            new("#be633c"), new(1f, .94f, .8f, .83f),
        ];
        return PaintHandLoad(rows, "kwcbygrfas", palette);
    }

    private static ImageTexture OpenDishParcel(int given) =>
        OpenParcels[given] ??= PaintOpenParcel(given);

    private static ImageTexture PaintOpenParcel(int given)
    {
        // Take the right serving first. The untouched bowl stays on its
        // own fold until the second hand reaches in.
        string[] rows = given == 2 ?
        [
            "...............",
            "...............",
            "...............",
            "...............",
            "...............",
            "...............",
            "...............",
            "....kkkkkkkk...",
            "...khhhhhrhak..",
            "..khrrrghraak..",
            ".khrhaaaaaaark.",
            "..karrhhhrrakk.",
            "...kkkkkkkkk...",
        ] :
        [
            "...................",
            "..kkk.........kkk..",
            ".khrhkkkkkkkkkhrhk.",
            ".khraahhrgrhharrak.",
            given == 0 ? ".kkkkkkkhhhkkkkkkk." : ".kkkkkkkhhhhhrhrak.",
            given == 0 ? ".kwyggwkhhrkwygwwk." : ".kwyggwkhhrraarrak.",
            given == 0 ? "kwgwyggwkrkwggyrgwk" : "kwgwyggwkrkhhhrrrak",
            given == 0 ? "kwwwwwwwkhkwwwwwwwk" : "kwwwwwwwkhrraaaahrk",
            given == 0 ? ".kcwcbbkrrhkcwcbbk." : ".kcwcbbkrrhrrhrrak.",
            given == 0 ? ".kkbbbkrrarrkbbbkk." : ".kkbbbkrrarrhhrrak.",
            given == 0 ? "..kkkkhrrahrhkkkk.." : "..kkkkhrrahhrraakk.",
            "...kkhhrraarraak...",
            ".....kkkkkkkkk.....",
        ];
        Color[] palette =
        [
            new("#241931"), new("#fffae6"), new("#62c8ed"), new("#315599"),
            new("#fff185"), new("#ffb452"), new("#ff9466"), new("#e34542"), new("#912442"),
        ];
        return PaintHandLoad(rows, "kwcbyghra", palette);
    }
}
