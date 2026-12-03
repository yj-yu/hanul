using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private readonly List<Placed> _townSignDoors = new();
    private readonly Dictionary<string, (TextLine Line, float Width, float Ascent)> _townSignText = new(StringComparer.Ordinal);
    private readonly List<Rect2> _visibleVenueSigns = new();
    private StyleBoxFlat? _venueSign;
    private StyleBoxFlat? _activeVenueSign;

    private void RefreshTownSignDoors()
    {
        _townSignDoors.Clear();
        foreach (Placed placed in _placed)
        {
            if (placed.Door is not null && TownDoorName(placed) is not null)
            {
                _townSignDoors.Add(placed);
            }
        }
    }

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

    private void PaintSpatialSigns(Node2D canvas, Rect2 visible)
    {
        Rect2? actionCaption = NpcActionBounds();
        _visibleVenueSigns.Clear();
        _venueSign ??= SignStyle(false);
        _activeVenueSign ??= SignStyle(true);
        float scale = 1f / _zoom;
        Rid item = canvas.GetCanvasItem();
        if (_atDoor is { } active)
        {
            DrawSign(active, _activeVenueSign, focused: true);
        }
        foreach (Placed placed in _townSignDoors)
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
            Vector2 point = (PlacedVisualPoint(placed, roof) * _zoom + canvas.Position).Round();
            if (point.X < 0f || point.X > Width || point.Y < 0f || point.Y > Height - 14f)
            {
                return;
            }

            var caption = TownSignText(name);
            float width = caption.Width + 10f;
            const float signHeight = 13f;
            point.X = Mathf.Clamp(point.X, width * 0.5f, Width - width * 0.5f);
            point.Y = Mathf.Clamp(point.Y, 14f, Height - 15f - signHeight);
            Vector2 anchor = point - canvas.Position;
            Rect2 area = new(new Vector2(-width * 0.5f, 0f).Round(), new Vector2(width, signHeight));
            Rect2 occupied = new(point + area.Position, area.Size);
            if (actionCaption is { } action && action.Intersects(occupied))
            {
                return;
            }
            if (!focused)
            {
                foreach (Rect2 sign in _visibleVenueSigns)
                {
                    if (sign.Intersects(occupied))
                    {
                        return;
                    }
                }
            }

            _visibleVenueSigns.Add(occupied.Grow(2f));
            // Follow the projected roof while keeping the text the same size at every town zoom.
            canvas.DrawSetTransform(anchor * scale, 0f, Vector2.One * scale);
            canvas.DrawStyleBox(style, area);
            caption.Line.Draw(item, area.Position + new Vector2(5f, 9f - caption.Ascent), UiPalette.Cream);
            canvas.DrawSetTransform(Vector2.Zero);
        }
    }

    private static StyleBoxFlat SignStyle(bool focused)
    {
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.065f, 0.058f, 0.069f, focused ? 0.91f : 0.74f),
            BorderColor = new Color(0.88f, 0.72f, 0.40f, focused ? 0.92f : 0.29f),
        };
        style.SetCornerRadiusAll(3);
        style.SetBorderWidthAll(1);
        return style;
    }
}
