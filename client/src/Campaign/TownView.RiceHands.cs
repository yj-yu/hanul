using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private static readonly ImageTexture?[] RiceMeasures = new ImageTexture?[2];
    private static readonly ImageTexture?[] DishParcels = new ImageTexture?[2];

    // A short measure of the rice already counted at the gate. Keep the
    // turquoise binding from the porter's sack as the measure changes hands.
    private void StageRiceHands(TownSpatialView? view, Node2D? flat, Vector2 giver, Vector2 receiver,
        float phase, bool serving)
    {
        if (Building || Inside) return;
        float t = serving ? 1f : UiFx.Still ? .5f : Mathf.Clamp(phase, 0f, 1f);
        float reach = Mathf.Min(7f, giver.DistanceTo(receiver) * .29f);
        Vector2 feet = giver.MoveToward(receiver, reach).Lerp(receiver.MoveToward(giver, reach),
            Mathf.SmoothStep(.08f, .69f, t));
        float down = Mathf.SmoothStep(.69f, .98f, t);
        float lift = 4f * t * (1f - t);
        float height = 10f + 2.5f * lift - 4.5f * down;
        StageRiceMeasure(view, flat, feet, height, down, serving, Colors.White);
    }

    private void StageRiceMeasure(TownSpatialView? view, Node2D? flat, Vector2 feet, float height, float down,
        bool serving, Color light, Npc? carrier = null, bool rear = false, Vector2? windowFeet = null,
        int given = -1)
    {
        var art = carrier != null && CarriesDishes(carrier)
            ? given >= 0 ? OpenDishParcel(given) : DishParcel(serving)
            : (RiceMeasures[serving ? 1 : 0] ??= PaintRiceMeasure(serving));
        if (view != null)
        {
            var tint = HandLoadTint(carrier == null ? null : light);
            float scale = windowFeet.HasValue ? WindowRiceScale : 1f;
            var (_, bounds, depth) = view.ShowRiceMeasure(art, feet, height, down, tint, windowFeet ?? carrier?.Position, rear, scale);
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
            Vector2 corner = (feet - art.GetSize() * .5f + Vector2.Up * height).Round();
            flat.DrawRect(new Rect2(feet.Round() - new Vector2(5, 1), new Vector2(10, 2)), Shadow);
            flat.DrawTexture(art, corner);
            if (carrier != null) _flatRiceCarrier = (carrier, art, corner);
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
            "...kwwwhwwgk...",
            "..kwhwwwwhwhk..",
            ".kghhwhhhgggdk.",
            ".kdagggggggadk.",
            serving ? "..ktsssssssck.." : ".kftssssssscfk.",
            serving ? "..kgagwwgaadk.." : ".kafagwwgaafdk.",
            "...kaadddddk...",
            "....kkkkkkk....",
        ];
        const string keys = "kdagwhftsc";
        Color[] colors =
        [
            new("#21172c"), new("#6a312c"), new("#b96132"), new("#ffaf47"),
            new("#fffbe0"), new("#ffda80"), new("#ffc59a"), new("#95fff1"), new("#27bdcd"), new("#27548c"),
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
        for (int y = 0; y < rows.Length; y++)
        for (int x = 0; x < rows[y].Length; x++)
            if (rows[y][x] != '.') image.SetPixel(x, y, colors[keys.IndexOf(rows[y][x])]);
        return ImageTexture.CreateFromImage(image);
    }
}

internal sealed partial class TownSpatialView
{
    internal Vector2 RiceGroundRight => GroundOffset(_camera.GlobalTransform.Basis.X);

    internal (ImageTexture, Rect2, float) ShowRiceMeasure(ImageTexture art, Vector2 feet, float height, float down, Color tint,
        Vector2? carrier, bool rear, float scale)
    {
        // The hand follows the sleeve over bridge steps even when the
        // shadow falls off the edge. Tuck the rim behind a rear sleeve.
        AddContact(feet, scale: (.46f + .27f * down) * scale);
        var anchor = SpriteOrigin(feet);
        if (carrier is { } walker && down < 1f)
            anchor.Y = Mathf.Lerp(SpriteOrigin(walker).Y, anchor.Y, down);
        anchor += _camera.GlobalTransform.Basis.Z * (rear && down < .5f ? -.25f : .25f);
        // Through a doorway, pick the same projected hand as on the stairs,
        // including the depth adjustment for a sleeve in front of the bowls.
        return TableBillboard(art, anchor, height * scale, scale, tint);
    }
}
