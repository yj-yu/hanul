using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private enum TableSetting { Invitation, Sharing, Finished, Refused }

    private static readonly ImageTexture?[] BowlFrames = new ImageTexture?[5];
    private readonly List<(ImageTexture Art, Rect2 Bounds, float Depth)> _dishHits = new(2);
    private Npc? _dishOwner;

    private void StageTableGuest(TownSpatialView? view, Node2D? flat, Color tint, TableSetting setting)
    {
        _dishHits.Clear();
        _dishOwner = TableGuest;
        if (_dishOwner is not { } guest) return;

        Vector2 feet = TableFeet;
        int dye = guest.Id >= 0 ? guest.Id : guest.Serial;
        Vector2 heading = view?.FieldDirection(TableHeading) ?? TableHeading;
        var (left, rear) = FacingAlong(heading, TableHeading.X < 0, false);
        var person = _run!.World.CharacterById(guest.Id);
        if (TableSeated)
        {
            var (sheet, source) = PersonArt(guest.Culture, person, guest.Look, rear, false,
                0f, guest.CostumeTrade, paletteSeed: dye);
            if (sheet != null) SeatAtTable(view, flat, feet, sheet, source, left, tint);
        }
        else if (view != null)
        {
            if (feet.Y > RoomHeight)
            {
                Color street = TownSpatialView.OutdoorActorMoonlight(TownTint(Hour) * _grade,
                    TownSpatialView.OutdoorNightStrength(Hour));
                tint = tint.Lerp(street, .8f * Mathf.SmoothStep(RoomHeight, RoomHeight + 18f, feet.Y));
            }
            AddSpatialPerson(view, guest.Culture, feet, left, TableWalked, TableMoving, tint,
                guest.Look, person, rear, guest.CostumeTrade, paletteSeed: dye);
        }
        else if (flat != null)
        {
            DrawPerson(flat, guest.Culture, feet, left, TableWalked, TableMoving, look: guest.Look,
                person: person, trade: guest.CostumeTrade, rear: rear, paletteSeed: dye);
        }

        bool rice = CarriesRice(guest);
        bool still = UiFx.Still || GameOptions.LowGraphics;
        if (!TableSeated)
        {
            if (!rice && !LeavingTable) return;
            // The street and the stairs share the same grip and tied bundle.
            Vector2 side = (view?.RiceGroundRight ?? Vector2.Right) * (left ? -1f : 1f);
            float scale = view == null ? 1f : WindowRiceScale;
            float step = TableMoving && !still ? .6f * Mathf.Sin(TableWalked * Mathf.Tau / 24f) : 0f;
            var art = LeavingTable ? DishParcel() : (RiceMeasures[0] ??= PaintRiceMeasure(false));
            Dish(art, feet, side * ((rear ? 8f : 6.5f) * scale), (10f + step) * scale, scale, carried: true);
            return;
        }

        // The invitation is a spoon laid out on the free side. The single
        // measure gives way to the two servings only once supper is shared.
        if (setting is TableSetting.Sharing or TableSetting.Finished)
        {
            int frame = setting == TableSetting.Finished ? 1 : still ? 2 : 2 + (int)(_time * 4f) % 3;
            Bowl(-5.2f, frame);
            Bowl(5.2f, frame);
        }
        else
        {
            if (rice) Place(RiceMeasures[1] ??= PaintRiceMeasure(true), 5f, .79f);
            if (setting == TableSetting.Invitation) Bowl(-5.2f, 0);
        }

        void Bowl(float x, int frame) => Place(BowlFrames[frame] ??= PaintTableBowl(frame), x, .85f);

        void Place(ImageTexture art, float x, float scale)
        {
            // Match the centre and top of the f_table plank in AddRoomFixtures.
            var at = new Vector2(150f + x, RoomWall + 116f);
            if (view != null)
            {
                at.Y -= 3.8f;
                float height = _sheets?.Piece("f_table")?.Source.Size.Y ?? 16f;
                float top = Mathf.Clamp(height * .68f, 8f, 15f) + 1.55f;
                _dishHits.Add(view.StageTableDish(art, at, top, scale, tint));
            }
            else Dish(art, at, Vector2.Zero, 8f + art.GetHeight() * scale * .5f, scale, carried: false);
        }

        void Dish(ImageTexture art, Vector2 at, Vector2 offset, float lift, float scale, bool carried)
        {
            if (view != null)
            {
                var hit = view.StageHeldMeasure(art, at, offset, rear, lift, scale, tint);
                _dishHits.Add(hit);
            }
            else if (flat != null)
            {
                var size = art.GetSize() * scale;
                var corner = (at + offset + Vector2.Up * lift - size * .5f).Round();
                if (!carried) flat.DrawRect(new Rect2(at.Round() - new Vector2(4, 9), new Vector2(8, 2)), Shadow);
                flat.DrawTextureRect(art, new Rect2(corner, size), false);
                _dishHits.Add((art, new Rect2(ToView(corner), size * _zoom), feet.Y));
            }
        }
    }

    private void StageTableHero(TownSpatialView? view, Node2D? flat, Color tint)
    {
        if (_run?.Hero is not { } hero) return;
        var heading = view?.FieldDirection(Vector2.Right) ?? Vector2.Right;
        var (left, rear) = FacingAlong(heading, false, false);
        _framedHero = _hero;
        _heroScreenFacing = (left, rear);
        if (flat != null)
            flat.DrawArc(_hero - Vector2.Down, 7f * PersonScale, 0f, Mathf.Tau, 16, new Color("#f2c23a"), 1f);
        var (sheet, source) = PersonArt(hero.Culture, hero, -1, rear, false, 0f);
        if (sheet != null) SeatAtTable(view, flat, _hero, sheet, source, left, tint);
    }

    private static void SeatAtTable(TownSpatialView? view, Node2D? flat, Vector2 feet,
        ImageTexture sheet, Rect2 source, bool left, Color tint)
    {
        // Fold the trouser rows above the boots. Keep the face and hem
        // at their original pixel size and the soles on the floor.
        if (view != null) view.AddContact(feet, scale: RoomPersonScale);
        else if (flat != null) WorldContactShadow.Draw(flat, feet, PersonScale);
        Row(0f, 30f, -18f);
        Row(34f, 6f, 0f);

        void Row(float start, float height, float y)
        {
            var slice = new Rect2(source.Position + Vector2.Down * start, new Vector2(source.Size.X, height));
            if (view != null)
                view.AddSprite(sheet, slice, feet, Vector2.Down * y, tint, left, pixelSize: RoomPersonScale);
            else if (flat != null)
            {
                Vector2 size = slice.Size * PersonScale;
                Vector2 corner = (feet + Vector2.Down * (y * PersonScale) - size * .5f).Round();
                if (left) slice = new Rect2(slice.End.X, slice.Position.Y, -slice.Size.X, slice.Size.Y);
                flat.DrawTextureRectRegion(sheet, new Rect2(corner, size), slice);
            }
        }
    }

    private bool TableSettingAt(Vector2 pointer)
    {
        if (_dishOwner == null || _dishOwner != TableGuest) return false;
        foreach (var (art, bounds, depth) in _dishHits)
        {
            if (!bounds.HasPoint(pointer) || HeroCoversDish(pointer, depth)) continue;
            var size = art.GetSize();
            if (FlatGearInk(art, new Rect2(Vector2.Zero, size), (pointer - bounds.Position) * size / bounds.Size, false))
                return true;
        }
        return false;
    }

    private bool HeroCoversDish(Vector2 pointer, float depth)
    {
        if (_run?.Hero is not { } hero) return false;
        var (left, rear) = _heroScreenFacing ?? (_faceLeft, _faceRear);
        Vector2 pixel;
        if (CameraView is { } view)
        {
            if (!view.TrySpritePixel(pointer, _framedHero, Vector2.One * (TownActorAtlasSize * RoomPersonScale),
                    PersonSpriteOffset * RoomPersonScale, out pixel, out float heroDepth) || heroDepth > depth) return false;
            pixel /= RoomPersonScale;
        }
        else
        {
            if (_hero.Y < depth) return false;
            var corner = (_hero + PersonSpriteOffset * PersonScale - Vector2.One * (SpriteSize * .5f)).Round();
            pixel = (ToWorld(pointer) - corner) / PersonScale;
        }
        if (TogetherAtBench && pixel.Y < 34f) pixel.Y -= 4f;
        var (sheet, source) = PersonArt(hero.Culture, hero, -1, rear, _moving && !TogetherAtBench, _walked);
        return sheet != null && FlatGearInk(sheet, source, pixel, left);
    }

    private static ImageTexture PaintTableBowl(int frame)
    {
        // Earthenware with a blue glaze. The spoon leans towards the
        // open seat, the rim shows once the last grain is gone.
        bool hot = frame >= 2;
        string[] rows =
        [
            ".............",
            ".............",
            ".............",
            ".............",
            frame == 0 ? ".kg.........." : ".............",
            frame == 0 ? ".kgg........." : ".............",
            frame == 0 ? "..kgg........" : ".............",
            frame == 0 ? "...kgkkkkk..." : "...kkkkkkk...",
            hot ? ".kwwywwgwwyk." : frame == 0 ? ".kwwggccwwwk." : ".kccbbbbccck.",
            hot ? "kwgyrggwwgryw" : "kwcbbbbbcccwk",
            hot ? "kgwwygggryggk" : "kccbbbbbbbcck",
            "kwwwwwwwwwwwk",
            ".kbcccccbbbk.",
            "..kbbbbbbbk..",
            "...kkkkkkk...",
            "....sssss....",
        ];
        const string keys = "kwcbygrs";
        Color[] colors =
        [
            new("#241931"), new("#fffae6"), new("#89d6dd"), new("#40618a"),
            new("#fff185"), new("#ffb452"), new("#be4432"), new(0f, 0f, 0f, .58f),
        ];
        using var image = Image.CreateEmpty(13, rows.Length, false, Image.Format.Rgba8);
        for (int y = 0; y < rows.Length; y++)
        for (int x = 0; x < rows[y].Length; x++)
            if (rows[y][x] != '.') image.SetPixel(x, y, colors[keys.IndexOf(rows[y][x])]);
        if (hot)
        {
            Color steam = new(1f, .92f, .76f, .72f);
            for (int y = 1; y < 6; y++)
            {
                int curl = (y + frame) % 4 < 2 ? 0 : 1;
                image.SetPixel(4 + curl, y, steam);
                if (y >= 3) image.SetPixel(8 + curl, y, steam);
            }
        }
        return ImageTexture.CreateFromImage(image);
    }
}

internal sealed partial class TownSpatialView
{
    internal (ImageTexture, Rect2, float) StageTableDish(ImageTexture art, Vector2 at, float top, float scale, Color tint) =>
        TableBillboard(art, Spatial(at, top + .15f), art.GetHeight() * scale * .5f, scale, tint);

    internal (ImageTexture, Rect2, float) StageHeldMeasure(ImageTexture art, Vector2 feet, Vector2 side, bool rear, float lift, float scale, Color tint)
    {
        var anchor = SpriteOrigin(feet + side);
        anchor.Y = SpriteOrigin(feet).Y;
        anchor += _camera.GlobalTransform.Basis.Z * (rear ? -.25f : .25f);
        return TableBillboard(art, anchor, lift, scale, tint);
    }

    // Project the same two corners the renderer uses, including stair height.
    private (ImageTexture, Rect2, float) TableBillboard(ImageTexture art, Vector3 anchor, float lift, float scale, Color tint)
    {
        Vector2 size = art.GetSize();
        AddBillboard(art, new Rect2(Vector2.Zero, size), anchor, Vector2.Up * (lift / scale), tint,
            flip: false, markOcclusion: false, pixelSize: scale);
        var basis = _camera.GlobalTransform.Basis;
        var centre = anchor + basis.Y * lift;
        var corner = (basis.X * size.X - basis.Y * size.Y) * (.5f * scale);
        var first = ProjectToView(centre - corner);
        float depth = (_camera.GlobalTransform.Origin - anchor).Dot(basis.Z);
        return (art, new Rect2(first, ProjectToView(centre + corner) - first), depth);
    }
}
