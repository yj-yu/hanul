using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // World pixels measured from the guard's feet.
    private const float WatchBearerHeight = 34f;
    private const float WatchPennantScale = .4f;
    private static readonly Dictionary<Texture2D, ImageTexture> WatchPennants = new();
    private UnitType? _watchVanguard;
    private (bool Left, bool Rear)? _watchBearerFacing;
    private float _watchShoulder = 1f;
    private (Vector2 Feet, Texture2D Sheet, Rect2 Frame, bool Left, Rect2 Body, Texture2D? Flag, Rect2 Cloth)? _flatBearer;
    private (Texture2D Sheet, Rect2 Frame, bool Left, Rect2 Body)? _bearerCrown;

    private Texture2D CarriedWatchPennant()
    {
        var flag = TownSpatialView.RallyTexture(false, _time, UiFx.Still);
        if (WatchPennants.TryGetValue(flag, out var held)) return held;

        // Keep the field's red sun, rippling silk and lamp. Replace the tripod
        // at row 49 with enough shaft to reach the hand below the shoulder.
        using var source = flag.GetImage();
        using var art = Image.CreateEmpty(40, 70, false, Image.Format.Rgba8);
        art.BlitRect(source, new Rect2I(0, 0, 40, 49), Vector2I.Zero);
        for (int y = 49; y < 70; y++)
            art.BlitRect(source, new Rect2I(18, y is 60 or 62 ? 44 : 45, 5, 1), new Vector2I(18, y));
        return WatchPennants[flag] = ImageTexture.CreateFromImage(art);
    }

    private void DrawWatchBearer(TownSpatialView? view, Node2D? canvas, Vector2 feet, Vector2 heading,
        bool moving, float distance, Color tint)
    {
        _flatBearer = null;
        _bearerCrown = null;
        if (_run is not { } run || _sprites is not { } sprites) return;
        var culture = run.World.RegionData(_marketOrigin >= 0 ? _marketOrigin : _region).Culture;
        if (!IsMarketGuide) PrepareSquareUnits(run, culture);
        var facing = view?.FieldDirection(heading) ?? heading;
        var (left, rear) = ProjectedFacing(facing, false, ref _watchBearerFacing);
        ImageTexture? sheet;
        Rect2 frame;
        Texture2D? flag = null;
        Vector2 size = default, offset = default;
        Color ambient = canvas?.Modulate ?? tint;
        Color coat, silk = default;
        bool unloaded = _marketOrigin >= 0 && _unloadingPack && MarketUnpack > 0;
        if (IsMarketGuide)
        {
            (sheet, frame) = MarketBearerArt.Pose(sprites, culture, rear, moving, distance, unloaded);
            if (sheet == null) return;
            coat = MarketBearerArt.Light(ambient);
        }
        else
        {
            // While the cart is in the same scene, the guide is a different
            // recruit from the one at its shafts. Keep the original flat file.
            if (_watchVanguard is not { } front) return;
            var directional = sprites.ForDirectionalUnit(front.Id, rear);
            sheet = directional ?? sprites.ForUnit(front.Id);
            if (sheet == null) return;
            int pose = moving && !UiFx.Still ? UnitSprites.WalkFrame(distance, directional != null) : 0;
            frame = sprites.FrameRect(pose, sheet, view != null && GateEscortStaged ? 1 : 0);

            // Hold the outer shoulder through small changes of camera angle.
            float gap = ToView(feet).X - ToView(_hero).X;
            if (Mathf.Abs(gap) > 2f * _zoom) _watchShoulder = Mathf.Sign(gap);
            flag = CarriedWatchPennant();
            size = flag.GetSize() * WatchPennantScale;
            offset = new Vector2(_watchShoulder * 4f, size.Y * .5f - WatchBearerHeight);

            // The lamp is closer to the armour here than on the freestanding pole.
            silk = ambient.Lerp(Colors.White, .24f);
            float night = TownSpatialView.OutdoorNightStrength(Hour);
            coat = silk.Lerp(new Color(1.62f, 1.46f, 1.24f), .84f * night);
        }
        if (view != null)
        {
            if (flag != null) StageSquareGuards(view, coat);
            StageSpatialPerson(view, sheet, frame, feet, left, coat);
            if (flag != null) view.ShowWatchPennant(flag, feet, offset, WatchPennantScale, silk);
        }
        else if (canvas != null)
        {
            // The flat street already modulates both layers by the town light.
            Color undo = new(1f / Mathf.Max(.3f, ambient.R), 1f / Mathf.Max(.3f, ambient.G), 1f / Mathf.Max(.3f, ambient.B));
            WorldContactShadow.Draw(canvas, feet, PersonScale);
            Vector2 body = Vector2.One * SpriteSize;
            var dest = flag == null && !unloaded ? MarketBearerArt.Destination(feet)
                : new Rect2((feet + PersonSpriteOffset * PersonScale - body * .5f).Round(), body);
            var cloth = flag == null ? dest : new Rect2((feet + offset - size * .5f).Round(), size);
            if (flag != null) canvas.DrawTextureRect(flag, cloth, false, silk * undo);
            _flatBearer = (feet, sheet, frame, left, dest, flag, cloth);
            if (left) frame = MirrorFrame.Horizontal(frame);
            canvas.DrawTextureRectRegion(sheet, dest, frame, coat * undo);

            // Match the town's 3D hero visibility pass when a narrow street
            // puts the silk directly in front of the traveller's head.
            if (feet.Y <= _hero.Y || run.Hero is not { } hero) return;
            var crown = (_hero + PersonSpriteOffset * PersonScale - body * .5f).Round();
            var face = new Rect2(crown, new Vector2(body.X, 13f)).Intersection(cloth);
            if (!face.HasArea()) return;
            var (portrait, source) = PersonArt(hero.Culture, hero, -1, _faceRear, _moving, _walked);
            if (portrait == null) return;
            _bearerCrown = (portrait, source, _faceLeft, new Rect2(crown, body));
            // Crop from the opposite edge inside this pose before mirroring the visible strip.
            Vector2 crop = face.Position - crown;
            if (_faceLeft) crop.X = body.X - crop.X - face.Size.X;
            source.Position += crop * source.Size / body;
            source.Size *= face.Size / body;
            if (_faceLeft) source = MirrorFrame.Horizontal(source);
            canvas.DrawTextureRectRegion(portrait, face, source);
        }
    }

    // Keep the displayed frame and rounded corners. A gap in the knot or
    // between the pennant's streamers remains ordinary paving.
    private bool FlatWatchBearerAt(Vector2 at)
    {
        if (_flatBearer is not { } shown || _vanguard?.Feet != shown.Feet || IsMarketGuide != (shown.Flag == null))
            return false;
        Vector2 point = shown.Feet + at;
        if (shown.Flag != null && FlatSquareGuardAt(point)) return true;
        if (!Hit(shown.Body, shown.Sheet, shown.Frame, shown.Left)
            && (shown.Flag == null || !Hit(shown.Cloth, shown.Flag, new Rect2(Vector2.Zero, shown.Flag.GetSize()), false)))
            return false;
        if (_bearerCrown is { } crown && point.Y < crown.Body.Position.Y + 13f && shown.Cloth.HasPoint(point)
            && Hit(crown.Body, crown.Sheet, crown.Frame, crown.Left)) return false;
        return FlatGearVisible(shown.Feet.Y, point, _world!.Position + point * _zoom);

        bool Hit(Rect2 dest, Texture2D texture, Rect2 source, bool left)
        {
            if (!dest.HasPoint(point)) return false;
            Vector2 pixel = ((point - dest.Position) * source.Size / dest.Size).Floor();
            if (left) pixel.X = source.Size.X - 1 - pixel.X;
            if (!_sheetImages.TryGetValue(texture, out var sheet))
                _sheetImages[texture] = sheet = texture.GetImage();
            return sheet != null && sheet.GetPixelv((Vector2I)(source.Position + pixel)).A > TownSpatialView.BillboardAlphaThreshold;
        }
    }
}

internal sealed partial class TownSpatialView
{
    internal void ShowWatchPennant(Texture2D flag, Vector2 feet, Vector2 offset, float scale, Color tint)
    {
        // Tuck the grip behind the sleeve without displacing it along the road.
        var shoulder = SpriteOrigin(feet) - _camera.GlobalTransform.Basis.Z * .25f;
        AddBillboard(flag, new Rect2(Vector2.Zero, flag.GetSize()), shoulder, offset / scale,
            tint, flip: false, markOcclusion: false, pixelSize: scale);
    }
}
