using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private readonly Dictionary<string, (TextLine Line, float Width, float Ascent)> _townSignText = new(StringComparer.Ordinal);
    private readonly List<Rect2> _visibleVenueSigns = new();
    // Screen rectangles come from the final, unobstructed draw position.
    // Projecting a click back onto the roof can select a different house.
    private readonly List<(Rect2 Bounds, Placed Door)> _doorTargets = new();
    private Dictionary<Placed, Vector2> _signOffsets = new(), _lastSignOffsets = new();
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

    private Placed? SignedDoorAt(Vector2 screen)
    {
        if (!CanOpenTownGuide || TownActionBounds()?.HasPoint(screen) == true) return null;
        for (int i = _doorTargets.Count - 1; i >= 0; --i)
            if (_doorTargets[i].Bounds.HasPoint(screen)) return _doorTargets[i].Door;
        return null;
    }

    private void PaintSpatialSigns(Node2D canvas, Rect2 visible, Rect2? dialogue)
    {
        (_lastSignOffsets, _signOffsets) = (_signOffsets, _lastSignOffsets);
        _signOffsets.Clear();
        _doorTargets.Clear();
        _visibleVenueSigns.Clear();
        if (CaptionClock?.CaptionBoundsIn(this) is { } clock && clock.HasArea()) _visibleVenueSigns.Add(clock);
        if (TownActionBounds() is { } action) _visibleVenueSigns.Add(action);
        if (dialogue is { } speech) _visibleVenueSigns.Add(speech);
        int firstResident = GatherStreetSilhouettes(_visibleVenueSigns);
        if (RememberedWalker != null && CanHearCall && RejoinWorker is { } worker)
        {
            var projected = ToView(worker.Position);
            if (projected.Y < 90 || projected.X < 0 || projected.X > Width)
                _visibleVenueSigns.Add(ReunionSpace.Grow(5));
        }
        int residents = _visibleVenueSigns.Count - firstResident;

        _venueSign ??= SignStyle(false);
        _activeVenueSign ??= SignStyle(true);
        Vector2 offset = _world!.Position;
        Vector2 pointer = CanOpenTownGuide ? _townPointer ?? Vector2.Inf : Vector2.Inf;
        Rid item = canvas.GetCanvasItem();
        float top = Mathf.Max(13f, Mathf.Ceil(HeaderHeight / Scale.Y + 2f));
        Rect2 space = new(2, top, Width - 4, Height - 15 - top);

        // Reserve the destination first, but keep the other doors available
        // for a change of course, even during the walk from the gate.
        var focus = _walkingToStall ? _stallHall : _pendingDoor ?? _detour ?? _atDoor;
        if (focus != null && _townDoors.Contains(focus)) DrawSign(focus, focused: true);
        foreach (Placed placed in _townDoors)
        {
            if (placed != focus) DrawSign(placed, focused: false);
        }
        // Labels can step around a passing walker after the world ray
        // was sampled. Use the same final rectangles as a click here.
        RefreshPointerCaption();
        // A passer-by's own silhouette must not suppress their speech bubble.
        _visibleVenueSigns.RemoveRange(firstResident, residents);

        void DrawSign(Placed placed, bool focused)
        {
            if (TownDoorName(placed) is not { } name || placed.Door is not { } door) return;
            bool inView = visible.HasPoint(placed.Position) || visible.HasPoint(BillboardFeet(placed));
            if (!inView && !visible.HasPoint(VenueDoor(placed))) return;

            // Anchor an open yard on the ground mesh. The sprite's offset
            // would put the sign in the street when the camera turns.
            Vector2 roof = new(door.X * Tile + Tile / 2f, placed.Position.Y - 4f);
            Vector2 point = placed.Flat && placed.SpatialProp != null && placed.Lot is { } lot
                ? ToView(SpatialLotBounds(lot).GetCenter()).Round()
                : (PlacedVisualPoint(placed, roof) * _zoom + offset).Round();
            // At a bend the ridge can briefly cross the top edge even while
            // the player is looking straight at the eaves and the doorway.
            if (point.X < 0f || point.X > Width || point.Y > Height - 14f) return;
            if (point.Y < 0f)
            {
                // Keep an already drawn target for half a sign's height at
                // the edge. New signs still need a visible threshold.
                float margin = _lastSignOffsets.ContainsKey(placed) ? 7f : 0f;
                if (point.Y < -24f || !space.Grow(margin).HasPoint(ToView(VenueDoor(placed)))) return;
            }

            var caption = TownSignText(name);
            Vector2 size = new(Mathf.Ceil(caption.Width) + 10f, 13f);
            Vector2 home = (point - new Vector2(size.X / 2, 0)).Round().Clamp(space.Position, space.End - size);
            if (PlaceVenueSign(placed, home, size, space, focused) is not { } occupied) return;

            _signOffsets[placed] = occupied.Position - home;
            focused |= (_pointedSign == null && placed == _pointedDoor) || occupied.HasPoint(pointer);
            DrawSignStem(canvas, occupied, point.Clamp(space.Position, space.End), focused);
            _visibleVenueSigns.Add(occupied.Grow(2f));
            _doorTargets.Add((occupied, placed));
            canvas.DrawStyleBox(focused ? _activeVenueSign : _venueSign, occupied);
            caption.Line.Draw(item, occupied.Position + new Vector2(5f, 9f - caption.Ascent),
                focused ? UiPalette.GoldHi : UiPalette.Cream);
        }
    }

    private Rect2? PlaceVenueSign(Placed placed, Vector2 home, Vector2 size, Rect2 space, bool focused)
    {
        // Keep the displacement relative to the projected roof, so panning
        // moves the sign with the building. Only ease back across clear space.
        bool shown = _lastSignOffsets.TryGetValue(placed, out Vector2 shift);
        Vector2 last = (home + shift).Clamp(space.Position, space.End - size);
        Rect2 current = new(last, size);
        if (!IntersectsCaption(_visibleVenueSigns, current))
        {
            if (home == last) return current;
            float step = UiFx.Still ? float.MaxValue : Mathf.Clamp(60f * (float)GetProcessDeltaTime(), 1f, 4f);
            Rect2 closer = new(last.MoveToward(home, step).Round(), size);
            return IntersectsCaption(_visibleVenueSigns, closer.Grow(2f)) ? current : closer;
        }

        // When a standard approaches, slide around its nearest corner.
        // Search the wider roof only when a small step cannot clear it.
        int reach = focused ? 60 : 48;
        if (shown && !UiFx.Still)
        {
            Vector2 target = last;
            foreach (var obstacle in _visibleVenueSigns)
            {
                if (!current.Intersects(obstacle)) continue;
                Vector2 away = current.GetCenter() - obstacle.GetCenter();
                target += new Vector2(away.X < 0 ? -4 : 4, away.Y < 0 ? -4 : 4);
                break;
            }
            if (FindGap(last, 4, 2, target) is { } step) return step;
        }
        return FindGap(home, reach, 4, home.Lerp(last, .2f));

        Rect2? FindGap(Vector2 centre, int radius, int stride, Vector2 target)
        {
            Rect2? best = null;
            float score = float.MaxValue;
            for (int dy = -radius; dy <= radius; dy += stride)
            for (int dx = -radius; dx <= radius; dx += stride)
            {
                Vector2 pos = centre + new Vector2(dx, dy);
                float cost = pos.DistanceSquaredTo(target);
                if (cost >= score || pos.DistanceSquaredTo(home) > reach * reach) continue;
                Rect2 candidate = new(pos, size);
                if (!space.Encloses(candidate) || IntersectsCaption(_visibleVenueSigns, candidate)) continue;
                best = candidate;
                score = cost;
            }
            return best;
        }
    }

    private void DrawSignStem(Node2D canvas, Rect2 box, Vector2 roof, bool focused)
    {
        Vector2 edge = roof.Clamp(box.Position, box.End);
        float distance = edge.DistanceTo(roof);
        if (distance < 4f) return;
        // End the line at the first obstruction, including the flag itself.
        Vector2 tip = edge;
        int steps = Mathf.CeilToInt(distance / 2f);
        for (int i = 1; i <= steps; ++i)
        {
            Vector2 next = edge.Lerp(roof, (float)i / steps);
            if (IntersectsCaption(_visibleVenueSigns, new Rect2(next - Vector2.One, Vector2.One * 2f))) break;
            tip = next;
        }
        if (tip == edge) return;
        canvas.DrawLine(edge, tip, UiPalette.Ink, 2f);
        canvas.DrawLine(edge, tip, focused ? UiPalette.GoldHi : UiTheme.JourneyBrass, 1f);
    }

    private static StyleBoxFlat SignStyle(bool focused) => UiTheme.Flat(
        focused ? UiTheme.JourneyInk : new Color(UiTheme.JourneyInk, 0.79f),
        focused ? UiTheme.JourneyBrass : UiTheme.HairlineStrong,
        UiTheme.RadiusSmall);
}
