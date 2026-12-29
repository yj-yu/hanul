using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private enum TableSetting { Invitation, Sharing, Finished, Refused }

    internal static Vector2 SupperTableFoot => new(150f, RoomWall + 116f);
    private static readonly ImageTexture?[] BowlFrames = new ImageTexture?[13];
    private readonly List<(ImageTexture Art, Rect2 Bounds, float Depth)> _dishHits = new(2);
    private Npc? _dishOwner;
    private int _guestStart, _dishStart;
    private (ImageTexture Sheet, Rect2 Source, bool Left, float Forward)? _flatSeat;

    private void StageTableGuest(TownSpatialView? view, Node2D? flat, Color tint, TableSetting setting)
    {
        _dishHits.Clear();
        _flatSeat = null;
        _guestStart = _dishStart = view?.StreetSpriteCount ?? 0;
        _dishOwner = TableGuest;
        if (_dishOwner is not { } guest) return;

        Vector2 feet = TableFeet;
        int dye = guest.Id >= 0 ? guest.Id : guest.Serial;
        Vector2 gaze = TableHeading;
        if (TableSeated && !TogetherAtBench && setting != TableSetting.Sharing &&
            (_streetSpeaker == guest || _dinnerReply != null && _dinnerReplyUntil > _time))
            gaze = feet.DirectionTo(_hero);
        Vector2 heading = view?.FieldDirection(gaze) ?? gaze;
        var (left, rear) = FacingAlong(heading, TableHeading.X < 0, false);
        var person = _run!.World.CharacterById(guest.Id);
        if (TableSeated)
        {
            var (sheet, source) = PersonArt(guest.Culture, person, guest.Look, rear, false,
                0f, guest.CostumeTrade, paletteSeed: dye);
            if (sheet != null) SeatAtTable(view, flat, feet, sheet, source, left, heading, tint);
            if (view != null) _dishStart = view.StreetSpriteCount;
            else if (sheet != null) _flatSeat = (sheet, source, left, heading.Normalized().X);
        }
        else if (view != null)
        {
            tint = view.ThresholdTint(tint, feet);
            AddSpatialPerson(view, guest.Culture, feet, left, TableWalked, TableMoving, tint,
                guest.Look, person, rear, guest.CostumeTrade, paletteSeed: dye);
            _dishStart = view.StreetSpriteCount;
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
            Dish(art, feet, side * (LoadReach(rear) * scale), (HeldLoadHeight + step) * scale,
                HeldLoadScale * scale, carried: true);
            return;
        }

        // The invitation is a spoon laid out on the free side. The single
        // measure gives way to the two servings only once supper is shared.
        if (setting is TableSetting.Sharing or TableSetting.Finished)
        {
            // In the flat room the hero is drawn later, so the bowl in
            // their hands must also be painted after their sleeves.
            if (view != null || !TogetherAtBench)
                ServeBowl(view, flat, tint, setting, hero: true);
            ServeBowl(view, flat, tint, setting, hero: false);
        }
        else
        {
            if (rice) Place(RiceMeasures[1] ??= PaintRiceMeasure(true), 5.2f, .56f);
            if (setting == TableSetting.Invitation) Place(BowlFrames[0] ??= PaintTableBowl(0), -5.2f, BowlScale);
        }

        void Place(ImageTexture art, float x, float scale)
        {
            // Match the centre and top of the f_table plank in AddRoomFixtures.
            var at = SupperTableFoot + Vector2.Right * x;
            if (view != null)
            {
                _dishHits.Add(view.StageTableDish(art, at, scale, tint));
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
        var across = AtLunchSeat ? InnGuestAisle.Steps[^1] - _hero : Vector2.Right;
        var heading = view?.FieldDirection(across) ?? across;
        var (left, rear) = FacingAlong(heading, false, false);
        _framedHero = _hero;
        _heroScreenFacing = (left, rear);
        if (flat != null)
            flat.DrawArc(_hero - Vector2.Down, 7f * PersonScale, 0f, Mathf.Tau, 16, new Color("#f2c23a"), 1f);
        var (sheet, source) = PersonArt(hero.Culture, hero, -1, rear, false, 0f);
        if (AtLunchSeat && _innBreak is { } visit)
        {
            if (sheet != null && (view != null || !rear)) SeatAtTable(view, flat, _hero, sheet, source, left, heading, tint);
            if (!visit.WaitingForGuest && SittingAtLunch(visit))
                HoldLunchBowl(view, flat, _hero, left, rear, tint, visit.Elapsed + 2.5f);
            if (sheet != null && view == null && rear) SeatAtTable(null, flat, _hero, sheet, source, left, heading, tint);
            return;
        }
        if (sheet != null) SeatAtTable(view, flat, _hero, sheet, source, left, heading, tint);
        if (flat != null)
        {
            var setting = SupperSetting();
            if (setting is TableSetting.Sharing or TableSetting.Finished)
                ServeBowl(null, flat, tint, setting, hero: true);
        }
    }

    // The boot soles stay on the same floor as the walking sprite. Pull
    // the thigh and shin forward separately so the knees clear the seat.
    private static readonly (int Start, int Length, int Top, int Forward)[] SeatedRows =
    [
        (0, 26, -31, 0), (29, 3, -5, 2), (35, 5, -2, 5),
    ];

    private static void SeatAtTable(TownSpatialView? view, Node2D? flat, Vector2 feet,
        ImageTexture sheet, Rect2 source, bool left, Vector2 heading, Color tint)
    {
        float forward = heading.Normalized().X;
        var layers = view?.SeatLayers() ?? default;
        Vector4 light = view?.PersonLight(feet) ?? default;
        if (view != null) view.AddContact(feet + view.RiceGroundRight * (forward * 3f * RoomPersonScale), scale: RoomPersonScale);
        else if (flat != null) WorldContactShadow.Draw(flat, feet + Vector2.Right * (forward * 3f * PersonScale), PersonScale);
        foreach (var (start, height, top, advance) in SeatedRows)
        {
            Vector2 offset = new(Mathf.Round(forward * advance), top + height * .5f);
            var slice = new Rect2(source.Position + Vector2.Down * start, new Vector2(source.Size.X, height));
            if (view != null)
                view.AddSeatRow(sheet, slice, feet, offset, tint, left, start == 0 ? layers.Body : layers.Legs, light);
            else if (flat != null)
            {
                Vector2 size = slice.Size * PersonScale;
                Vector2 corner = feet.Round() + offset * PersonScale - size * .5f;
                if (left) slice = MirrorFrame.Horizontal(slice);
                flat.DrawTextureRectRegion(sheet, new Rect2(corner, size), slice);
            }
        }
    }

    private bool TableSettingAt(Vector2 pointer)
    {
        if (_dishOwner == null || _dishOwner != TableGuest) return false;
        foreach (var (art, bounds, depth) in _dishHits)
        {
            if (!bounds.HasPoint(pointer)) continue;
            if (CameraView is { } room)
                return room.AtSupperInk(pointer, _dishStart, _dishStart + _dishHits.Count);
            if (HeroCoversDish(pointer, depth)) continue;
            var size = art.GetSize();
            if (FlatGearInk(art, new Rect2(Vector2.Zero, size), (pointer - bounds.Position) * size / bounds.Size, false))
                return true;
        }
        return false;
    }

    private bool TableGuestAt(Vector2 pointer)
    {
        if (!TableSeated) return OverKeeper(pointer, TableFeet);
        if (_dishOwner != TableGuest) return false;
        if (CameraView is { } room)
        {
            if (!room.TrySpritePixel(pointer, TableSeat, new Vector2(52, 34) * RoomPersonScale,
                    Vector2.Up * (14 * RoomPersonScale), out _, out _)) return false;
            return room.AtSupperInk(pointer, _guestStart, _dishStart);
        }
        if (_flatSeat is not { } shown) return false;
        Vector2 local = (ToWorld(pointer) - TableSeat.Round()) / PersonScale;
        foreach (var (start, height, top, advance) in SeatedRows)
        {
            if (local.Y < top || local.Y >= top + height) continue;
            Vector2 pixel = new(local.X + TownActorAtlasSize * .5f - Mathf.Round(shown.Forward * advance), start + local.Y - top);
            return FlatGearInk(shown.Sheet, shown.Source, pixel, shown.Left);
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
        if (AtGuestBench)
        {
            float forward = CameraView?.FieldDirection(Vector2.Right).Normalized().X ?? 1f;
            float row = pixel.Y + PersonSpriteOffset.Y - TownActorAtlasSize * .5f;
            foreach (var (start, height, top, advance) in SeatedRows)
            {
                if (row < top || row >= top + height) continue;
                pixel = new Vector2(pixel.X - Mathf.Round(forward * advance), start + row - top);
                break;
            }
            if (row < SeatedRows[0].Top) return false;
        }
        var (sheet, source) = PersonArt(hero.Culture, hero, -1, rear, _moving && !AtGuestBench, _walked);
        return sheet != null && FlatGearInk(sheet, source, pixel, left);
    }

    private static ImageTexture PaintTableBowl(int frame)
    {
        if (frame >= 5) return PaintTableSpoon(frame);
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
    // The room camera is orthographic. Move only along its ray, keeping
    // the soles and their contact shadow at the same projected position.
    // The top of a stool is 4.4 high, 7.2 wide and 5.8 deep. Its centre
    // lies 1.2 floor units behind the seated diner's feet.
    internal (Vector3 Body, Vector3 Legs) SeatLayers()
    {
        Basis axes = _camera.GlobalTransform.Basis;
        Vector3 n = axes.Z;
        float lip = 3.6f * Mathf.Abs(n.X) + 2.9f * Mathf.Abs(n.Z) - 1.2f * DepthScale * n.Z + 4.4f * n.Y;
        // Only the lower rows can overlap the near edge of the cushion.
        // Limit the torso and wrists to its depth at the hem so foreground
        // tables still hide them when looking across the room.
        float hem = (4.4f - 5f * TownView.RoomPersonScale * axes.Y.Y) / Mathf.Max(.01f, n.Y);
        return (n * (Mathf.Min(lip, hem) + .06f), n * (lip + .06f));
    }

    internal void AddSeatRow(ImageTexture sheet, Rect2 source, Vector2 feet, Vector2 offset,
        Color tint, bool left, Vector3 layer, Vector4 light) =>
        AddBillboard(sheet, source, SpriteOrigin(feet) + layer, offset, tint, left, markOcclusion: false,
            pixelSize: TownView.RoomPersonScale, light: light, seatLayer: layer);

    // Restrict picking to the sprites actually presented. A bowl can
    // pass behind a sleeve, and either seat can be behind the table.
    internal bool AtSupperInk(Vector2 pointer, int first, int end)
    {
        var ray = SamplePointer(pointer);
        var hit = PointerInk(ray, 0);
        if (hit.Slot < first || hit.Slot >= end) return false;
        Vector3 stop = ray.Eye + ray.Ray * (hit.Depth - .025f);
        return !RoomWallInFront(ray.Eye, stop) && !HallFurnitureInFront(ray.Eye, stop);
    }

    internal (ImageTexture, Rect2, float) StageTableDish(ImageTexture art, Vector2 at, float scale, Color tint,
        Vector2 holder = default, Vector2 grip = default, float reach = 0f, bool rear = false, float raise = 0f)
    {
        at.Y += PlateOffset - 3.8f;
        Vector3 anchor = Spatial(at, DiningTop + .15f + raise);
        if (reach > 0f)
        {
            var camera = _camera.GlobalTransform.Basis;
            var palm = SpriteOrigin(holder) + SeatLayers().Body + camera.X * grip.X - camera.Y * grip.Y
                + camera.Z * (rear ? -.35f : .35f);
            anchor = anchor.Lerp(palm, reach) + Vector3.Up * (reach * (1f - reach) * 9f);
        }
        return TableBillboard(art, anchor, art.GetHeight() * scale * .5f, scale, tint);
    }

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
