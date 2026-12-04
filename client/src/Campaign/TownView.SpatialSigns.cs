using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private readonly Dictionary<string, (TextLine Line, float Width, float Ascent)> _townSignText = new(StringComparer.Ordinal);
    private readonly List<Rect2> _visibleVenueSigns = new();
    private StyleBoxFlat? _venueSign;
    private StyleBoxFlat? _activeVenueSign;

    private (TextLine Line, float Width, float Ascent) TownSignText(string name)
    {
        if (!_townSignText.TryGetValue(name, out var caption))
        {
            var line = new TextLine();
            line.AddString(name, PixelFont.Small, PixelFont.SmallSize);
            caption = (line, line.GetLineWidth(), line.GetLineAscent());
            _townSignText.Add(name, caption);
        }
        return caption;
    }

    private void ReleaseTownSignText()
    {
        foreach (var caption in _townSignText.Values)
        {
            caption.Line.Dispose();
        }
        _townSignText.Clear();
    }

    private void PaintSpatialSigns(Node2D canvas, Rect2 visible, Rect2? dialogue)
    {
        Rect2? actionCaption = TownActionBounds();
        Rect2 clock = CaptionClock?.CaptionBoundsIn(this) ?? default;
        _visibleVenueSigns.Clear();
        _venueSign ??= SignStyle(false);
        _activeVenueSign ??= SignStyle(true);
        Vector2 offset = _world!.Position;
        Rid item = canvas.GetCanvasItem();
        if (_atDoor is { } active)
        {
            DrawSign(active, _activeVenueSign, focused: true);
        }
        foreach (Placed placed in _townDoors)
        {
            if (placed != _atDoor)
            {
                DrawSign(placed, _venueSign, focused: false);
            }
        }

        void DrawSign(Placed placed, StyleBoxFlat style, bool focused)
        {
            if (TownDoorName(placed) is not { } name || placed.Door is not { } door || !visible.HasPoint(placed.Position))
            {
                return;
            }

            Vector2 roof = new(door.X * Tile + Tile / 2f, placed.Position.Y - 4f);
            Vector2 point = (PlacedVisualPoint(placed, roof) * _zoom + offset).Round();
            if (point.X < 0f || point.X > Width || point.Y < 0f || point.Y > Height - 14f)
            {
                return;
            }

            var caption = TownSignText(name);
            float width = caption.Width + 10f;
            const float signHeight = 13f;
            point.X = Mathf.Clamp(point.X, width * 0.5f, Width - width * 0.5f);
            point.Y = Mathf.Clamp(point.Y, HeaderHeight / Scale.Y + 2f, Height - 15f - signHeight);
            Rect2 area = new(new Vector2(-width * 0.5f, 0f).Round(), new Vector2(width, signHeight));
            Rect2 occupied = ClearTownClock(new Rect2(point + area.Position, area.Size), clock, 15f);
            if ((actionCaption is { } action && action.Intersects(occupied)) ||
                (dialogue is { } speech && speech.Intersects(occupied)))
            {
                return;
            }
            if (!focused && IntersectsCaption(_visibleVenueSigns, occupied))
            {
                return;
            }

            _visibleVenueSigns.Add(occupied.Grow(2f));
            canvas.DrawStyleBox(style, occupied);
            caption.Line.Draw(item, occupied.Position + new Vector2(5f, 9f - caption.Ascent),
                focused ? UiPalette.GoldHi : UiPalette.Cream);
        }
    }

    private static StyleBoxFlat SignStyle(bool focused) => UiTheme.Flat(
        focused ? UiTheme.JourneyInk : new Color(UiTheme.JourneyInk, 0.79f),
        focused ? UiTheme.JourneyBrass : UiTheme.HairlineStrong,
        UiTheme.RadiusSmall);
}
