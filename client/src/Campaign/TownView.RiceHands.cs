using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private static readonly ImageTexture?[] RiceMeasures = new ImageTexture?[2];
    private static readonly ImageTexture?[] DishParcels = new ImageTexture?[2];
    private (RiceHandoff? Share, Vector2 At, Vector2 Feet)? _riceLanding;

    private (Vector2 Feet, float Height) RiceReceivingPose(TownSpatialView? view, Vector2 giver, Vector2 receiver)
    {
        // Pick the open side once. Orbiting or looking through a window
        // must not move a measure already on the stones.
        if (_riceLanding is { } landing && landing.Share == _rice && landing.At == receiver)
            return (landing.Feet, 6.5f);
        Vector2 across = view?.RiceGroundRight ?? Vector2.Right;
        Vector2 a = view?.GroundToView(giver) ?? giver;
        Vector2 b = view?.GroundToView(receiver) ?? receiver;
        Vector2 side = a.X < b.X ? -across : across;
        float best = float.NegativeInfinity;
        Vector2 place = receiver.MoveToward(giver, 6f);
        foreach (int sign in new[] { 1, -1 })
        {
            var at = receiver + side * (sign * 9.5f);
            if (!OpenHostLane(receiver, at, stayInside: true) || FindNearbyDoor(at) != null) continue;
            Vector2 p = view?.GroundToView(at) ?? at;
            float room = Mathf.Abs(p.X - a.X);
            float score = Mathf.Min(room, Mathf.Abs(p.X - b.X)) - .07f * room;
            if (_watchCart is { } cart && at.DistanceTo(cart.Guard.Position) < 10f) score -= 12f;
            if (_watchTrail?.Depot is { } rack && at.DistanceTo(rack) < 13f) score -= 12f;
            if (score <= best) continue;
            best = score;
            place = at;
        }
        _riceLanding = (_rice, receiver, place);
        return (place, 6.5f);
    }

    // Both bundles use a fifteen-pixel canvas. At shoulder height that
    // covers an entire head. In the hands they span about two palms.
    // Spread the cloth and its pick surface together when set down.
    private const float HeldLoadScale = 2f / 3f;
    private const float HeldLoadHeight = 7.1f;
    private static float LoadReach(bool rear) => rear ? 6.8f : 5.4f;

    // A short measure of the rice already counted at the gate. Keep the
    // turquoise binding from the porter's sack as the measure changes hands.
    private void StageRiceHands(TownSpatialView? view, Node2D? flat, Vector2 giver, Vector2 receiver,
        float phase, bool serving)
    {
        if (Building || Inside) return;
        float t = serving ? 1f : Mathf.Clamp(phase, 0f, 1f);
        if (UiFx.Still) t = t < .42f ? 0f : t < .79f ? .64f : 1f;
        var rest = RiceReceivingPose(view, giver, receiver);
        float pass = Mathf.SmoothStep(.13f, .60f, t);
        float down = Mathf.SmoothStep(.71f, .98f, t);
        var from = giver.MoveToward(receiver, Mathf.Min(7f, giver.DistanceTo(receiver) * .27f));
        var into = receiver.MoveToward(rest.Feet, 6.8f);
        Vector2 feet = from.Lerp(into, pass).Lerp(rest.Feet, down);
        float height = Mathf.Lerp(HeldLoadHeight + 5f * pass * (1f - pass), rest.Height, down);
        StageRiceMeasure(view, flat, feet, height, down, serving, Colors.White);
    }

    private void StageRiceMeasure(TownSpatialView? view, Node2D? flat, Vector2 feet, float height, float down,
        bool serving, Color light, Npc? carrier = null, bool rear = false, Vector2? windowFeet = null,
        int given = -1, bool sharing = false)
    {
        bool dishes = carrier != null && CarriesDishes(carrier);
        var art = dishes
            ? given >= 0 ? OpenDishParcel(given) : DishParcel(serving)
            : (RiceMeasures[serving ? 1 : 0] ??= PaintRiceMeasure(serving));
        float opening = given >= 0 ? ParcelScale : sharing ? HeldLoadScale
            : Mathf.Lerp(HeldLoadScale, 1f, Mathf.SmoothStep(.15f, .85f, down));
        if (view != null)
        {
            var tint = HandLoadTint(carrier == null ? null : light);
            if (!dishes) tint = tint.Darkened(.12f);
            float scale = windowFeet.HasValue ? WindowRiceScale : 1f;
            var (_, bounds, depth) = view.ShowRiceMeasure(art, feet, height, down, tint,
                windowFeet ?? carrier?.Position, rear, scale, opening, given >= 0);
            if (windowFeet.HasValue && carrier != null)
                _windowRice = (carrier, art, bounds, depth);
            else if (carrier != null)
            {
                _riceCarrierSlot = view.StreetSpriteCount - 1;
                _streetNpcSlots[_riceCarrierSlot] = carrier;
            }
        }
        else if (flat != null)
        {
            Vector2 size = art.GetSize() * opening;
            if (given < 0) size = size.Round();
            var corner = feet - size * .5f + Vector2.Up * height;
            var bounds = new Rect2(given < 0 ? corner.Round() : corner, size);
            if (given >= 0) WorldContactShadow.Draw(flat, feet + Vector2.Up);
            else
            {
                float half = Mathf.Round(5f * opening);
                flat.DrawRect(new Rect2(feet.Round() - new Vector2(half, 1), new Vector2(half * 2f, 2)), Shadow);
            }
            flat.DrawTextureRect(art, bounds, false);
            if (carrier != null) _flatRiceCarrier = (carrier, art, bounds);
        }
    }

    private Color HandLoadTint(Color? light)
    {
        var tint = Colors.White.Lerp(new Color(.86f, .86f, .99f), TownSpatialView.OutdoorNightStrength(Hour));
        return light.HasValue ? tint.Lerp(light.Value, .25f) : tint;
    }

    private static ImageTexture PaintRiceMeasure(bool serving)
    {
        // A mound above a dark inner rim, fingers curled under the hoops.
        // The scoop sticks out of the open measure once it is set down.
        string[] rows =
        [
            serving ? "............kk." : "...............",
            serving ? "...........kgdk" : "...............",
            serving ? "..........kgdk." : "...............",
            serving ? ".........kgdk.." : "...............",
            serving ? "....kkkkkgdk..." : "....kkkkkkk....",
            "...khwwhwwhk...",
            "..khwwhwwhwhk..",
            "..kgghghgggdk..",
            "..kdddddddddk..",
            serving ? "..ktsssssssck.." : ".kftssssssscfk.",
            serving ? "..kgaagggaadk.." : ".kfaagaggaadfk.",
            "...kaddddddk...",
            "....kkkkkkk....",
        ];
        const string keys = "kdagwhftsc";
        Color[] colors =
        [
            new("#201626"), new("#592d32"), new("#a25a3a"), new("#d39853"),
            new("#e6d7ac"), new("#c1a372"), new("#e1a576"), new("#75bfc0"), new("#28768a"), new("#244160"),
        ];
        return PaintHandLoad(rows, keys, colors);
    }

    // The inn's red cloth has the same crossed cord and two loose ends
    // as the small parcel carried at the hip on the roads.
    private static readonly ImageTexture?[] PackedMeals = new ImageTexture?[2];
    internal static ImageTexture TravelMeal(bool held = true) => PackedMeals[held ? 1 : 0] ??= PaintHandLoad(
    [
        "..kkk....kkk...",
        "..khhk..khhk...",
        "...khrkkrhk....",
        "....kkgwgkk....",
        "...khhgwghrk...",
        "..khhgrrrghrk..",
        ".khhgrraraghak.",
        ".kkgwwwgggggkk.",
        held ? "kfrgarrgrragrfk" : ".krgarrgrragrk.",
        held ? "kfrarkagarrarfk" : ".krarkagarrark.",
        ".kkraaagaaarkk.",
        "...kkkkkkkkk...",
    ], "kharwgf",
    [
        new("#321927"), new("#ff9a58"), new("#922439"), new("#e24837"),
        new("#fff4b5"), new("#ffca4b"), new("#ffc99a"),
    ]);

    private static ImageTexture DishParcel(bool resting = false) =>
        DishParcels[resting ? 1 : 0] ??= PaintDishParcel(resting);

    private static ImageTexture PaintDishParcel(bool resting)
    {
        // Two empty bowls with the table's blue glaze. Leave both white
        // rims showing between the folds of the knotted red cloth.
        string[] rows =
        [
            "...kkk...kkk...",
            "...khhkkkhrk...",
            "....krhgark....",
            "...khakkkark...",
            "..khkwccbwkrk..",
            ".khrwbbbbbwark.",
            ".khrcwwwwwcark.",
            ".krakccccbkhrk.",
            resting ? ".khrwkkkkkwark." : "kfrhwkkkkkwarfk",
            resting ? ".khrcwwwwwcark." : "kaffcwwwwwcffak",
            resting ? "..khrhcccbrak.." : ".kkffhcccbffkk.",
            "...kkhrrrakk...",
            ".....kkkkk.....",
        ];
        const string keys = "kwcbhragf";
        Color[] colors =
        [
            new("#241931"), new("#fffae6"), new("#89d6dd"), new("#40618a"),
            new("#ff9466"), new("#e34542"), new("#912442"), new("#ffd251"), new("#ffc59a"),
        ];
        return PaintHandLoad(rows, keys, colors);
    }

    private static ImageTexture PaintHandLoad(string[] rows, string keys, Color[] colors)
    {
        using var image = Image.CreateEmpty(rows[0].Length, rows.Length, false, Image.Format.Rgba8);
        PaintLoadRows(image, rows, keys, colors, Vector2I.Zero);
        return ImageTexture.CreateFromImage(image);
    }

    private static void PaintLoadRows(Image image, string[] rows, string keys, Color[] colors, Vector2I at)
    {
        for (int y = 0; y < rows.Length; y++)
        for (int x = 0; x < rows[y].Length; x++)
            if (rows[y][x] != '.') image.SetPixel(at.X + x, at.Y + y, colors[keys.IndexOf(rows[y][x])]);
    }
}

internal sealed partial class TownSpatialView
{
    internal Vector2 RiceGroundRight => GroundOffset(_camera.GlobalTransform.Basis.X);

    internal (ImageTexture, Rect2, float) ShowRiceMeasure(ImageTexture art, Vector2 feet, float height, float down, Color tint,
        Vector2? carrier, bool rear, float scale, float opening = 1f, bool spread = false)
    {
        // The hand follows the sleeve over bridge steps even when the
        // shadow falls off the edge. Tuck the rim behind a rear sleeve.
        // Centre the shadow under the cloth instead of beyond the hem.
        if (spread) AddContact(feet - StreetForeground * (2f * scale), scale: .96f * scale);
        else AddContact(feet, scale: (.46f + .27f * down) * scale * opening);
        var anchor = SpriteOrigin(feet);
        if (carrier is { } walker && down < 1f)
            anchor.Y = Mathf.Lerp(SpriteOrigin(walker).Y, anchor.Y, down);
        // The first pixels of a lifted bowl must draw just ahead of its fold.
        if (!spread) anchor += _camera.GlobalTransform.Basis.Z * (rear && down < .5f ? -.25f : .25f);
        // Through a doorway, pick the same projected hand as on the stairs,
        // including the depth adjustment for a sleeve in front of the bowls.
        return TableBillboard(art, anchor, height * scale, scale * opening, tint);
    }
}
