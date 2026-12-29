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
    private bool _showTownNames;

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
        _showTownNames = CanOpenTownGuide && Input.IsKeyPressed(Key.Alt);
        Vector2 pointer = CanOpenTownGuide ? _townPointer ?? Vector2.Inf : Vector2.Inf;
        // A player can release Alt with the cursor over the end of a long
        // name. Keep that same side of the crest until the pointer leaves.
        Rect2 previousName = default;
        if (_pointedSign != null)
            for (int i = _doorTargets.Count - 1; i >= 0; i--)
                if (_doorTargets[i].Door == _pointedSign && _doorTargets[i].Bounds.HasPoint(pointer))
                {
                    previousName = _doorTargets[i].Bounds;
                    break;
                }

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
        Rid item = canvas.GetCanvasItem();
        float top = Mathf.Max(13f, Mathf.Ceil(HeaderHeight / Scale.Y + 2f));
        Rect2 space = new(2, top, Width - 4, Height - 15 - top);

        // Resolve every crest before any names. Holding Alt, or inspecting
        // a shop while walking, must not reshuffle the other hit targets.
        var destination = _walkingToStall ? _stallHall : _pendingDoor ?? _detour;
        var focus = destination ?? InvitedEntrance ?? _atDoor;
        int firstCrest = _visibleVenueSigns.Count;
        if (focus != null && _townDoors.Contains(focus)) DrawSign(focus, focused: true);
        foreach (Placed placed in _townDoors)
        {
            if (placed != focus) DrawSign(placed, focused: false);
        }

        int crests = _doorTargets.Count;
        var pointed = SignedDoorAt(pointer) ?? _pointedDoor;
        if (pointed != null)
        {
            for (int i = 0; i < crests; i++)
                if (_doorTargets[i].Door == pointed) { DrawName(i, true); break; }
        }
        // A door already named by its E prompt needs only the lit crest.
        if (focus != null && focus != pointed && crests != 0 && _doorTargets[0].Door == focus
            && (destination != null || _showTownNames || _townActionCaption is not { Visible: true }))
            DrawName(0, true);
        if (_showTownNames)
        {
            for (int i = 0; i < crests; i++)
            {
                var door = _doorTargets[i].Door;
                if (door != pointed && door != focus) DrawName(i, false);
            }
        }
        // Labels can step around a passing walker after the world ray
        // was sampled. Use the same final rectangles as a click here.
        RefreshPointerCaption();
        // A passer-by's own silhouette must not suppress their speech bubble.
        _visibleVenueSigns.RemoveRange(firstResident, residents);

        void DrawSign(Placed placed, bool focused)
        {
            if (TownDoorName(placed) == null || placed.Door is not { } door) return;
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

            Vector2 size = new(DoorSealSize, DoorSealSize);
            Vector2 home = (point - new Vector2(size.X / 2, 0)).Round().Clamp(space.Position, space.End - size);
            if (PlaceVenueSign(placed, home, size, space, focused) is not { } occupied) return;

            _signOffsets[placed] = occupied.Position - home;
            focused |= placed == _pointedDoor || occupied.HasPoint(pointer);
            DrawSignStem(canvas, occupied, point.Clamp(space.Position, space.End), focused);
            _visibleVenueSigns.Add(occupied.Grow(2f));
            _doorTargets.Add((occupied, placed));
            DrawDoorCrest(canvas, occupied, placed, focused);
        }

        void DrawName(int index, bool primary)
        {
            var (crest, placed) = _doorTargets[index];
            if (TownDoorName(placed) is not { } name) return;
            if (KnownWorkerAt(placed) is { } worker) name += $" ({FolkName(worker)})";
            var caption = TownSignText(name);
            var size = new Vector2(Mathf.Ceil(caption.Width) + 10f, 13f);
            float centreX = Mathf.Round(crest.GetCenter().X - size.X / 2);
            Span<Vector2> candidates = stackalloc Vector2[]
            {
                new(crest.End.X, crest.Position.Y + 1f),
                new(crest.Position.X - size.X, crest.Position.Y + 1f),
                new(centreX, crest.Position.Y - size.Y),
                new(centreX, crest.End.Y),
                new(crest.End.X - size.X, crest.Position.Y - size.Y),
                new(crest.End.X - size.X, crest.End.Y),
                new(crest.Position.X, crest.Position.Y - size.Y),
                new(crest.Position.X, crest.End.Y),
                // Near the clock the centre line of both shoulders can be
                // covered. Slide along an edge without opening a dead gap.
                new(crest.End.X, crest.Position.Y - 7f),
                new(crest.Position.X - size.X, crest.Position.Y - 7f),
                new(crest.End.X, crest.End.Y - 6f),
                new(crest.Position.X - size.X, crest.End.Y - 6f),
            };
            Rect2 chosen = default;
            foreach (var pos in candidates)
            {
                Rect2 rect = new(pos.Clamp(space.Position, space.End - size), size);
                if (rect.Intersects(crest) || !Clear(rect)) continue;
                if (placed == _pointedSign && previousName.HasPoint(pointer) && rect.HasPoint(pointer))
                {
                    chosen = rect;
                    break;
                }
                if (!chosen.HasArea()) chosen = rect;
                if (placed != _pointedSign || !previousName.HasPoint(pointer)) break;
            }
            // A roof at the edge of the view can have only the width of
            // the letters left beside a sentry. Give back the padding and
            // slide along the top/bottom edge, still touching the seal.
            float margin = 5f;
            if (!chosen.HasArea())
            {
                margin = 2f;
                size.X -= 6f;
                float centre = Mathf.Round(crest.GetCenter().X - size.X * .5f);
                for (int step = 0; step < size.X + crest.Size.X && !chosen.HasArea(); ++step)
                {
                    float x = centre + (step % 2 == 0 ? step / 2 : -(step + 1) / 2);
                    x = Mathf.Clamp(x, space.Position.X, space.End.X - size.X);
                    if (x > crest.End.X - 3 || x + size.X < crest.Position.X + 3) continue;
                    var above = new Rect2(x, crest.Position.Y - size.Y, size.X, size.Y);
                    var below = new Rect2(x, crest.End.Y, size.X, size.Y);
                    if (space.Encloses(above) && Clear(above)) chosen = above;
                    else if (space.Encloses(below) && Clear(below)) chosen = below;
                }
                if (!chosen.HasArea()) return;
            }
            _visibleVenueSigns.Add(chosen.Grow(2f));
            _doorTargets.Add((chosen, placed));
            canvas.DrawStyleBox(primary ? _activeVenueSign : _venueSign, chosen);
            caption.Line.Draw(item, chosen.Position + new Vector2(margin, 9f - caption.Ascent),
                primary ? UiPalette.GoldHi : UiPalette.Cream);

            bool Clear(Rect2 rect)
            {
                for (int i = 0; i < _visibleVenueSigns.Count; ++i)
                    if (i != firstCrest + index && rect.Intersects(_visibleVenueSigns[i])) return false;
                return true;
            }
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
