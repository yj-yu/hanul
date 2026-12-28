using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // The waiting trader and the standard-bearer can turn independently.
    // A stopped walk keeps its last stride until PatrolWalk.Step runs again.
    private (bool Left, bool Rear)? _traderFacing;
    private PatrolWalk? _drawnTrader;
    private int _traderSlot = -1;
    private (Texture2D Sheet, Rect2 Frame, Rect2 Bounds, bool Left, float Depth)? _flatTrader;

    private void ClearTraderHit()
    {
        _drawnTrader = null;
        _traderSlot = -1;
        _flatTrader = null;
    }

    private void DrawSquareTrader(TownSpatialView? view, Node2D? canvas, Color tint)
    {
        if (_secondTrader is not { } trader || _tradeTrip == null || _run == null || _sprites == null) return;
        Vector2 feet = trader.Feet;
        bool moving = FollowingTrader && trader.Stride > 0;
        Vector2 heading = moving ? trader.Heading : _hero - feet;
        var (left, rear) = ProjectedFacing(view?.FieldDirection(heading) ?? heading, false, ref _traderFacing);
        var culture = _run.World.RegionData(_region).Culture;
        var (sheet, frame) = MarketBearerArt.Pose(_sprites, culture, rear, moving, trader.Travel);
        if (sheet == null) return;
        _drawnTrader = trader;
        if (view != null)
        {
            _traderSlot = view.StreetSpriteCount;
            StageSpatialPerson(view, sheet, frame, feet, left, MarketBearerArt.Light(tint));
        }
        else if (canvas != null)
        {
            WorldContactShadow.Draw(canvas, feet, PersonScale);
            var dest = MarketBearerArt.Destination(feet);
            _flatTrader = (sheet, frame, dest, left, feet.Y);
            if (left) frame = new Rect2(frame.End.X, frame.Position.Y, -frame.Size.X, frame.Size.Y);
            var light = canvas.Modulate;
            Color undo = new(1f / Mathf.Max(.3f, light.R), 1f / Mathf.Max(.3f, light.G), 1f / Mathf.Max(.3f, light.B));
            canvas.DrawTextureRectRegion(sheet, dest, frame, MarketBearerArt.Light(light) * undo);
        }
    }

    private bool SquareTraderAt(Vector2 screen)
    {
        if (_drawnTrader == null || _drawnTrader != _secondTrader || StreetCaptionAt(screen)) return false;
        if (CameraView is { } view)
            return _traderSlot >= 0 && view.StreetSpriteAt(screen, direct: true) == _traderSlot
                && !view.HitsDelivery(screen);
        if (_flatTrader is not { } shown) return false;
        Vector2 point = (screen - _world!.Position) / _zoom;
        if (!shown.Bounds.HasPoint(point)) return false;
        Vector2 pixel = (point - shown.Bounds.Position) * shown.Frame.Size / shown.Bounds.Size;
        return FlatGearInk(shown.Sheet, shown.Frame, pixel, shown.Left) && FlatGearVisible(shown.Depth, point, screen);
    }
}
