using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

// The same 11×9 folded letter marks an errand in town, on the road and on the atlas.
internal static class MissionSeal
{
    internal const int Gutter = 14;
    internal static string Title(string town) => (Loc.IsEnglish ? "Mission  " : "임무  ") + town;

    internal static void Draw(CanvasItem canvas, Vector2 centre)
    {
        Vector2 p = centre.Round();
        void Block(int x, int y, int w, int h, Color colour) =>
            canvas.DrawRect(new Rect2(p + new Vector2(x, y), new Vector2(w, h)), colour);
        Block(-5, -4, 11, 9, UiPalette.Ink);
        Block(-4, -3, 9, 7, UiPalette.GoldHi);
        Block(-4, -3, 9, 2, UiPalette.Cream);
        Block(-4, -2, 2, 1, UiPalette.GoldLo);
        Block(3, -2, 2, 1, UiPalette.GoldLo);
        Block(-2, -1, 5, 1, UiPalette.GoldLo);
        Block(-1, 0, 3, 3, UiPalette.Vermilion);
        Block(0, 0, 1, 1, UiPalette.Cream);
    }
}

/// <summary>Places region names in screen space and retains shaped text between redraws.</summary>
internal sealed class MapRegionLabels
{
    internal enum Rank { Home, Hover, Destination, Capital, Town }

    private const int NameSize = 9;
    private static readonly Color Outline = new("#19201f");
    internal static readonly Color ClosedInk = new("#ff9683");
    private readonly Rect2 _bounds;
    private readonly Dictionary<string, Caption> _captions = new(StringComparer.Ordinal);
    private readonly List<Candidate> _candidates = new();
    private readonly List<Placement> _placed = new();
    private (Vector2[] Regions, Vector2 Camera, float Zoom, int Hover, int Destination, string Language)? _view;
    private StyleBox? _pinSurface;
    internal readonly record struct Road(int Region, Vector2 Point, float Radius, string Name, string Duration,
        Vector2? MissionOrigin, bool March = false, bool Origin = false, int Quarry = -1, Vector2? NextGate = null,
        Vector2? Standard = null, Vector2? Departure = null, bool SeasonalClosed = false,
        bool CanFold = false, bool Folded = false)
    {
        public bool Mission => MissionOrigin.HasValue;
    }
    private readonly List<Road> _roads = new();
    private bool _roadsChanged;
    private readonly List<Rect2> _formations = new();
    private readonly List<Rect2> _towns = new();
    internal readonly record struct Journey(Vector2 Start, string Origin, Vector2 End, string Destination);
    private Journey? _journey;
    private readonly List<Rect2> _journeyClearance = new();
    private Rect2? _walker;
    private (Rect2 Roof, string Name)? _home;
    private Rect2? _homeLabel;

    // The walker and the short approach to the door stay clear even when
    // army orders replace the usual formation list. Invalidate old sign hits.
    internal void ReserveWalker(Rect2? bounds)
    {
        if (_walker == bounds) return;
        _walker = bounds;
        _roadsChanged = true;
    }

    internal bool OnHome(Vector2 point, Vector2 camera, float zoom) =>
        !_roadsChanged && _view is { } view && view.Camera == camera && view.Zoom == zoom
        && _homeLabel is { } label && label.HasPoint(point);

    internal void AddHome(Rect2 roof, string name) => _home = (roof, name);

    // Unlike road orders, these two names are not clickable destinations.
    // Include the moving marker in the cache key even when the camera rests.
    internal void ReserveJourney(Journey? journey, List<Rect2> obstacles)
    {
        if (_journey == journey && (journey is null || _journeyClearance.SequenceEqual(obstacles))) return;
        _journey = journey;
        _journeyClearance.Clear();
        if (journey != null) _journeyClearance.AddRange(obstacles);
        _roadsChanged = true;
    }

    internal bool ClearForTerrain(Rect2 box)
    {
        if (_journey is null && _walker is null) return true;
        Rect2 gap = box.Grow(1);
        if (_walker is { } walker && gap.Intersects(walker)) return false;
        foreach (Rect2 occupied in _journeyClearance)
            if (gap.Intersects(occupied)) return false;
        foreach (Placement label in _placed)
            if (gap.Intersects(label.Bounds)) return false;
        return true;
    }

    // The camp marker is painted last. Prefer its original corner and keep
    // the entire disk inside the map without hiding a clickable road sign.
    internal bool TryPlaceShelter(Vector2 point, out Vector2 sign)
    {
        sign = point + new Vector2(10, -15);
        if (_walker is null) return true;
        if (!_bounds.Grow(3).HasPoint(point)) return false;
        // A journey reserves up to 29 pixels above a defended gate. Leave
        // a final row beyond the gate for a shelter at either end of the leg.
        ReadOnlySpan<Vector2> offsets = [new(10, -15), new(-10, -15), new(18, 0), new(-18, 0),
            new(10, 15), new(-10, 15), new(0, -21), new(0, 21), new(26, -12), new(-26, -12),
            new(40, 0), new(-40, 0), new(10, -41), new(-10, -41), new(10, 41), new(-10, 41)];
        foreach (Vector2 offset in offsets)
        {
            sign = point + offset;
            Rect2 disk = new(sign - Vector2.One * 9, Vector2.One * 18);
            if (_bounds.Encloses(disk) && ClearForTerrain(disk)) return true;
        }
        return false;
    }

    internal void ReserveFormations(List<Rect2> formations)
    {
        if (_formations.SequenceEqual(formations)) return;
        _formations.Clear();
        _formations.AddRange(formations);
        _roadsChanged = true;
    }

    internal int PointedQuarry { get; set; } = -1;
    internal int PointedRoad { get; set; } = -1;
    internal (int Region, Vector2 Point, Vector2 Direction)? MissionArrow { get; set; }

    internal void SetRoads(List<Road> roads)
    {
        if (_roads.SequenceEqual(roads)) return;
        _roads.Clear();
        _roads.AddRange(roads);
        _roadsChanged = true;
    }

    internal Road? RoadAt(Vector2 point, Vector2 camera, float zoom)
    {
        if (_roadsChanged || _view is not { } view || view.Camera != camera || view.Zoom != zoom) return null;
        foreach (Placement label in _placed)
            if (label.Sign is { } road && label.Bounds.HasPoint(point)) return road;
        return null;
    }

    internal string? FoldedDuration(int to, Vector2 camera, float zoom)
    {
        if (_roadsChanged || _view is not { } view || view.Camera != camera || view.Zoom != zoom) return null;
        foreach (Placement label in _placed)
            if (label.Sign is { Folded: true } sign && sign.Region == to) return sign.Duration;
        return null;
    }

    // The name continues to mean "march here". Only the separate red
    // pursuit row follows a person if that person changes direction.
    internal int PursuitAt(Vector2 point, Vector2 camera, float zoom)
    {
        if (RoadAt(point, camera, zoom) is not { Quarry: >= 0 } road) return -1;
        foreach (var label in _placed)
            if (label.Sign == road && point.Y >= label.Bounds.Position.Y + 2 + label.Caption.Size.Y)
                return road.Quarry;
        return -1;
    }

    // Count only real, placed labels. Zooming in can bring the other end
    // of the road under the usual bottom corner of the order forecast.
    internal int MarchObstructions(Rect2 box)
    {
        int score = _walker is { } walker && box.Intersects(walker) ? 12 : 0;
        foreach (Placement label in _placed)
            if (label.Sign is { March: true } sign && box.Intersects(label.Bounds))
                score += sign.Duration.Length > 0 ? 12 : sign.Origin ? 4 : 1;
        foreach (Rect2 formation in _formations)
            if (box.Intersects(formation)) score += 2;
        return score;
    }

    // Keep the control hint clear of the actual destinations.
    internal Rect2 ClearOfRoads(Rect2 hint, float right)
    {
        Rect2 leftSlot = hint, rightSlot = hint;
        foreach (Placement label in _placed)
            if (label.Sign != null) Avoid(label.Bounds.Grow(5));
        if (_walker is { } walker) Avoid(walker.Grow(5));
        void Avoid(Rect2 bounds)
        {
            if (leftSlot.Intersects(bounds))
                leftSlot.Position = new Vector2(bounds.Position.X - hint.Size.X, hint.Position.Y);
            if (rightSlot.Intersects(bounds))
                rightSlot.Position = new Vector2(bounds.End.X, hint.Position.Y);
        }
        if (leftSlot == hint) return hint;
        bool Fits(Rect2 slot) => slot.End.X <= right - 3 && _bounds.Encloses(slot)
            && !(_walker is { } body && slot.Intersects(body.Grow(4)))
            && !_placed.Exists(p => p.Sign != null && slot.Intersects(p.Bounds.Grow(4)));
        if (Fits(leftSlot)) return leftSlot;
        if (Fits(rightSlot)) return rightSlot;
        var above = new Rect2(hint.Position + Vector2.Up * 33, hint.Size);
        if (Fits(above)) return above;
        if (_walker is { } occupied && hint.Grow(4).Intersects(occupied))
        {
            above.Position = new Vector2(hint.Position.X, Mathf.Floor(occupied.Position.Y - hint.Size.Y - 5));
            while (_bounds.Encloses(above))
            {
                if (Fits(above)) return above;
                above.Position += Vector2.Up * (hint.Size.Y + 5);
            }
        }
        return hint;
    }

    private readonly record struct Caption(TextLine Line, Vector2 Size);
    private readonly record struct Candidate(Vector2 Point, float Radius, string Name, Rank Priority);
    private readonly record struct Placement(Caption Caption, Rect2 Bounds, Rank Priority, Road? Sign = null);

    public MapRegionLabels(Rect2 frame) => _bounds = frame.Grow(-3f);

    public bool Begin(Vector2[] regions, Vector2 camera, float zoom, int hover, int destination, List<Rect2> towns)
    {
        string language = Loc.Language;
        var view = (regions, camera, zoom, hover, destination, language);
        if (!_roadsChanged && _view == view && _towns.SequenceEqual(towns))
        {
            return false;
        }

        // March captions include changing strengths and arrival times.
        // Release old shaped lines only when rebuilding the placements.
        if (_view?.Language != language || _captions.Count > 768)
        {
            Release();
        }

        _roadsChanged = false;
        _towns.Clear();
        _towns.AddRange(towns);
        _view = view;
        _candidates.Clear();
        _placed.Clear();
        _home = null;
        _homeLabel = null;
        return true;
    }

    public void Add(Vector2 point, float radius, string name, Rank rank)
    {
        if (_bounds.Grow(12f).HasPoint(point))
        {
            _candidates.Add(new Candidate(point, radius, name, rank));
        }
    }

    public void Place()
    {
        // First reserve the traveller's town. It is the way back to the
        // previous step, even when another destination is highlighted.
        if (_walker != null && _home is { } home) PlaceHome(home.Roof, home.Name);
        if (_journey is { } leg)
        {
            PlaceGate(leg.End, leg.Start, leg.Destination, Rank.Destination);
            PlaceGate(leg.Start, leg.End, leg.Origin, Rank.Hover);
        }
        // Place the name and travel time together. A pointed road keeps
        // its whole hit area instead of jumping when the pointer enters it.
        foreach (Road road in _roads) PlaceRoad(road);
        PlaceRank(Rank.Hover);
        PlaceRank(Rank.Destination);
        PlaceRank(Rank.Capital);
        PlaceRank(Rank.Town);
    }

    private void PlaceHome(Rect2 roof, string name)
    {
        if (!roof.Intersects(_bounds)) return;
        Caption text = Shape(name);
        Vector2 size = text.Size + new Vector2(8, 3);
        if (size.X > _bounds.Size.X) return;
        Vector2 centre = roof.GetCenter() - size * .5f;
        // The staff normally stands on the east wall. Slide along the
        // ridge first, before using a space beside the gate.
        for (int distance = 3; distance <= 22; distance += 6)
        {
            float y = roof.Position.Y - size.Y - distance;
            if (Try(centre.X, y) || Try(centre.X - 10, y) || Try(centre.X + 10, y)
                || Try(roof.Position.X - size.X - distance, centre.Y)
                || Try(roof.End.X + distance, centre.Y)
                || Try(centre.X, roof.End.Y + distance)) return;
        }

        bool Try(float x, float y)
        {
            var box = new Rect2(new Vector2(x, y).Round().Clamp(_bounds.Position, _bounds.End - size), size);
            if (!TryPlace(box, text, Rank.Home)) return false;
            _homeLabel = box;
            return true;
        }
    }

    private void PlaceGate(Vector2 gate, Vector2 other, string name, Rank rank)
    {
        if (!_bounds.HasPoint(gate)) return;
        Caption caption = Shape(name);
        Vector2 size = caption.Size + new Vector2(8, 3);
        float x = Mathf.Clamp(Mathf.Round(gate.X - size.X / 2), _bounds.Position.X, _bounds.End.X - size.X);
        float y = Mathf.Round(gate.Y - size.Y / 2);
        // A recently fought gate can occupy both flanks and the normal
        // caption row. Search outwards, preferring the side off the road.
        for (int extra = 0; extra <= 42; extra += 6)
        {
            if (TryPlace(new Rect2(new Vector2(x, gate.Y + 27 + extra), size), caption, rank)) return;
            float side = gate.X < other.X ? -1 : 1;
            for (int i = 0; i < 2; i++, side = -side)
            {
                float left = side < 0 ? gate.X - 31 - size.X - extra : gate.X + 31 + extra;
                if (TryPlace(new Rect2(new Vector2(left, y), size), caption, rank)) return;
            }
            if (TryPlace(new Rect2(new Vector2(x, gate.Y - size.Y - 27 - extra), size), caption, rank)) return;
        }
    }

    public void Draw(CanvasItem canvas, bool pins)
    {
        // Draw below companies, text and the animated swallow. Keep the arrow
        // still even on the full renderer so a turn can be read at a glance.
        if (!pins && MissionArrow is { } arrow && PointedRoad != arrow.Region
            && _bounds.Grow(-8).HasPoint(arrow.Point) && arrow.Direction != Vector2.Zero)
        {
            Vector2 tip = arrow.Point + arrow.Direction * 5;
            Vector2 back = arrow.Point - arrow.Direction * 3;
            Vector2 wing = arrow.Direction.Orthogonal() * 4;
            canvas.DrawLine(back + wing, tip, UiPalette.Ink, 4);
            canvas.DrawLine(back - wing, tip, UiPalette.Ink, 4);
            canvas.DrawLine(back + wing, tip, UiPalette.GoldHi, 2);
            canvas.DrawLine(back - wing, tip, UiPalette.GoldHi, 2);
        }
        else if (!pins && _placed.Count > 0 && _placed[0].Sign is { Mission: true } errand)
        {
            // On a dense map one pin may have a dozen neighbours. Tie its
            // label to the actual stop beneath the army and hero sprites.
            Rect2 box = _placed[0].Bounds;
            Vector2 stem = errand.Point.Clamp(box.Position, box.End);
            Color thread = errand.SeasonalClosed ? ClosedInk : UiPalette.GoldHi;
            canvas.DrawLine(stem, errand.Point, UiPalette.Ink, 3);
            canvas.DrawLine(stem, errand.Point, thread, 1);
            canvas.DrawArc(errand.Point, 4, 0, Mathf.Tau, 4, thread, 1);
        }
        Rid item = canvas.GetCanvasItem();
        foreach (Placement label in _placed)
        {
            // A sign placed to one side still points to the gate or landing
            // it actually opens. Leave the entire roof and pole visible.
            if (!pins && label.Sign is { March: false, Mission: false } local)
            {
                Vector2 end = local.Point.Clamp(label.Bounds.Position, label.Bounds.End);
                Vector2 start = local.Point.MoveToward(end, local.Radius);
                if (start.DistanceSquaredTo(end) > 4f)
                {
                    canvas.DrawLine(start, end, UiPalette.Void, 3);
                    Color thread = local.SeasonalClosed ? ClosedInk : local.Region == PointedRoad ? new Color("#63ffe3") : UiPalette.Gold;
                    canvas.DrawLine(start, end, thread, 1);
                }
            }
            if ((label.Priority <= Rank.Destination) != pins)
            {
                continue;
            }

            if (label.Sign is { } sign)
            {
                DrawRoad(canvas, label, sign);
                continue;
            }

            var textOffset = new Vector2(pins ? 4f : 2f, 1f);
            Vector2 origin = label.Bounds.Position + textOffset;
            if (pins)
            {
                _pinSurface ??= UiKit.Box("campaign_plate");
                canvas.DrawStyleBox(_pinSurface, label.Bounds);
            }
            else
            {
                // Keep thin Hangul strokes visible on snow, trees and pale beaches. Use the
                // already reserved box, so a quiet name never steals a click from a garrison.
                var paper = label.Bounds;
                canvas.DrawRect(paper.GrowIndividual(0, -1, 0, -1), new Color(.032f, .055f, .099f, .61f));
                label.Caption.Line.DrawOutline(item, origin, 1, Outline);
            }

            Color color = label.Priority is Rank.Home or Rank.Destination ? UiPalette.GoldHi : Colors.White;
            label.Caption.Line.Draw(item, origin, color);
        }
    }

    public void Release()
    {
        foreach (Caption caption in _captions.Values)
        {
            caption.Line.Dispose();
        }

        _captions.Clear();
        _placed.Clear();
        _view = null;
    }

    private void PlaceRoad(Road road)
    {
        Caption name = Shape(road.Mission ? MissionSeal.Title(road.Name) : road.Name);
        if (road.March)
        {
            // Place the town name close to its roof. A second line appears only
            // at a threatened gate, leaving ordinary destinations one line tall.
            var warning = road.Duration.Length > 0 ? Shape(road.Duration).Size : Vector2.Zero;
            var span = new Vector2(Mathf.Max(name.Size.X, warning.X) + 9, name.Size.Y + warning.Y + 4);
            Vector2 p = (road.Standard ?? road.Point).Round();
            if (road.Standard.HasValue)
            {
                // Leave the rider, its strength and the way ahead uncovered.
                float flagTop = Mathf.Clamp(p.Y - span.Y, _bounds.Position.Y, _bounds.End.Y - span.Y);
                float away = road.Point.X < p.X ? 1 : -1;
                for (int i = 0; i < 2; i++, away = -away)
                {
                    float side = away > 0 ? p.X + 27 : p.X - span.X - 27;
                    if (TryPlace(new Rect2(new Vector2(side, flagTop), span), name, Rank.Destination, road)) return;
                }
            }
            float x = Mathf.Round(p.X - span.X * .5f);
            float dy = road.Radius > 20 ? road.Radius : road.Origin && warning.Y > 0 ? 10 : road.Radius;
            // Offset the return command away from the outgoing road.
            // Keep the corner anchored at the gate as the alert changes.
            if (road.NextGate is { } next && next.Y > p.Y + 16)
            {
                float edge = next.X < p.X ? p.X - 5 : p.X + 5 - span.X;
                float away = Mathf.Clamp(edge, _bounds.Position.X, _bounds.End.X - span.X);
                if (TryPlace(new Rect2(new Vector2(away, p.Y + dy), span), name, Rank.Destination, road)) return;
            }
            if (TryPlace(new Rect2(new Vector2(x, p.Y + dy), span), name, Rank.Destination, road)) return;
            float sideY = Mathf.Round(p.Y - span.Y * .5f);
            if (TryPlace(new Rect2(new Vector2(p.X - span.X - 19, sideY), span), name, Rank.Destination, road)) return;
            if (TryPlace(new Rect2(new Vector2(p.X + 19, sideY), span), name, Rank.Destination, road)) return;
            if (TryPlace(new Rect2(new Vector2(x, p.Y - span.Y - 19), span), name, Rank.Destination, road)) return;
            // A company with its flag can fill a whole side of a close pass.
            // Try the four corners before giving up on this particular sign.
            for (int i = 0; i < 2; i++)
            {
                float sx = i == 0 ? p.X - span.X - 11 : p.X + 11;
                if (TryPlace(new Rect2(new Vector2(sx, p.Y - span.Y - 14), span), name, Rank.Destination, road)) return;
                if (TryPlace(new Rect2(new Vector2(sx, p.Y + 14), span), name, Rank.Destination, road)) return;
            }
            if (warning.Y > 0 || road.Origin)
            {
                // On a close front the two standards and a roof can use all
                // immediate slots. Search the nearest clear row, once per layout.
                for (int dy2 = 30; dy2 <= 78; dy2 += 12)
                    foreach (float dx in new[] { 0f, -span.X * .55f, span.X * .55f })
                    {
                        float sx = Mathf.Clamp(Mathf.Round(x + dx), _bounds.Position.X, _bounds.End.X - span.X);
                        if (TryPlace(new Rect2(new Vector2(sx, p.Y + dy2), span), name, Rank.Destination, road)
                            || TryPlace(new Rect2(new Vector2(sx, p.Y - span.Y - dy2), span), name, Rank.Destination, road))
                            return;
                    }
                if (road.Quarry >= 0 || warning.Y == 0) return; // Never cover a normal order with a pursuit button.
                // Keep the warning visible even among overlapping town roofs.
                float bx = Mathf.Clamp(x, _bounds.Position.X, _bounds.End.X - span.X);
                float by = Mathf.Clamp(p.Y + dy, _bounds.Position.Y, _bounds.End.Y - span.Y);
                if (_walker is { } walker)
                {
                    // This last resort may overlap a roof. Keep it clear of the
                    // walker and other orders, including at the map's edges.
                    for (int row = 0; row < _bounds.Size.Y; row += 8)
                        if (Fits(by + row) || row > 0 && Fits(by - row)) return;
                    return;

                    bool Fits(float top)
                    {
                        var box = new Rect2(new Vector2(bx, top), span);
                        Rect2 gap = box.Grow(1);
                        if (!_bounds.Encloses(box) || gap.Intersects(walker)) return false;
                        foreach (Placement prior in _placed)
                            if (gap.Intersects(prior.Bounds)) return false;
                        _placed.Add(new Placement(name, box, Rank.Destination, road));
                        return true;
                    }
                }
                _placed.Add(new Placement(name, new Rect2(new Vector2(bx, by), span), Rank.Destination, road));
            }
            return;
        }
        Caption time = Shape(road.Duration);
        float seal = road.Mission ? MissionSeal.Gutter : 0;
        var full = new Vector2(Mathf.Max(name.Size.X + seal, time.Size.X) + 10, name.Size.Y + time.Size.Y + 4);
        if (full.X > _bounds.Size.X || full.Y > _bounds.Size.Y) return;
        // Fan the captions away from the departure town. The mouse never
        // affects this ordering, so hovering cannot move a clickable sign.
        Vector2 bearing = road.Point - (road.Departure ?? road.Point);
        int right = bearing.X < 0 ? -1 : 1;
        int down = bearing.Y < 0 ? -1 : 1;
        bool sideways = Mathf.Abs(bearing.X) > Mathf.Abs(bearing.Y);
        // If two lines would need a long leader across the settlement, keep
        // the name close and put its duration beside the walking command.
        // A closure, a muster or a mission must always show its second line.
        bool fold = _walker.HasValue && road.CanFold && !road.Mission && !road.SeasonalClosed;
        ReadOnlySpan<(int Gap, bool Short)> trials = [(5, false), (14, false), (5, true), (14, true),
            (24, false), (24, true), (34, false)];
        foreach (var (gap, shortName) in trials)
        {
            if (shortName && !fold) continue;
            var size = shortName ? name.Size + new Vector2(10, 3) : full;
            var sign = shortName ? road with { Folded = true } : road;
            float dx = road.Radius + gap;
            if (sideways && TrySide(right, 0) || TrySide(0, down)
                || !sideways && TrySide(right, 0) || TrySide(right, down)
                || TrySide(-right, down) || TrySide(right, -down)
                || TrySide(0, -down) || TrySide(-right, 0) || TrySide(-right, -down)) return;

            bool TrySide(int x, int y)
            {
                var offset = new Vector2(x * (size.X * .5f + dx), y * (size.Y * .5f + dx));
                var pos = (road.Point + offset - size * .5f).Round().Clamp(_bounds.Position, _bounds.End - size);
                var box = new Rect2(pos, size);
                if (box.Grow(road.Radius).HasPoint(road.Point)) return false;
                if (TryPlace(box, name, Rank.Destination, sign)) return true;
                // A label can slide parallel to the road's edge into a
                // narrow opening. Keep its leader short and the gate free.
                if (x != 0 && y != 0) return false;
                var along = new Vector2(y, x);
                for (int n = 1; n <= 3; n++)
                {
                    Vector2 shift = along * (n * 8);
                    if (TryPlace(new Rect2(pos + shift, size), name, Rank.Destination, sign)
                        || TryPlace(new Rect2(pos - shift, size), name, Rank.Destination, sign)) return true;
                }
                return false;
            }
        }
    }

    private void DrawRoad(CanvasItem canvas, Placement label, Road road)
    {
        Rect2 box = label.Bounds;
        bool pointed = PointedRoad == road.Region;
        if (road.March)
        {
            bool alert = road.Duration.Length > 0;
            bool pursuing = road.Quarry >= 0 && PointedQuarry == road.Quarry;
            bool active = pointed && !pursuing || _view?.Destination == road.Region;
            Color ink = active ? new Color("#82ffe0") : road.Origin ? UiPalette.GoldHi : Colors.White;
            Color trim = alert ? new Color("#ffbe91") : ink;
            Vector2 anchor = road.Standard ?? road.Point;
            Vector2 stem = anchor.Clamp(box.Position, box.End);
            Vector2 roof = anchor.MoveToward(stem, road.Standard.HasValue ? 5 : alert ? 20 : 8);
            Rect2 thread = new Rect2(stem, Vector2.Zero).Expand(roof).Grow(2);
            if (_walker is not { } walker || !thread.Intersects(walker))
            {
                canvas.DrawLine(stem, roof, UiPalette.Ink, 3);
                canvas.DrawLine(stem, roof, trim, 1);
            }
            canvas.DrawRect(box, alert && road.Quarry < 0 ? new Color("#321921f5") : new Color("#101423e6"));
            canvas.DrawRect(box, new Color(trim, active || alert ? 1f : .52f), false, 1);
            void Centre(Caption words, float top, Color colour) =>
                words.Line.Draw(canvas.GetCanvasItem(), new Vector2(Mathf.Round(box.GetCenter().X - words.Size.X * .5f), top), colour);
            Centre(label.Caption, box.Position.Y + 2, ink);
            if (alert)
            {
                float row = box.Position.Y + 2 + label.Caption.Size.Y;
                if (road.Quarry >= 0)
                {
                    canvas.DrawRect(new Rect2(box.Position.X + 1, row, box.Size.X - 2, box.End.Y - row - 1),
                        pursuing ? new Color("#ad412f") : new Color("#75302a"));
                    trim = UiPalette.Cream;
                }
                Centre(Shape(road.Duration), row, trim);
            }
            return;
        }
        Color accent = road.SeasonalClosed ? ClosedInk : pointed ? new Color("#63ffe3") : UiPalette.GoldHi;
        Color border = road.SeasonalClosed ? (pointed ? UiPalette.Cream : UiPalette.Vermilion)
            : road.Mission && !pointed ? UiPalette.Vermilion : accent;
        bool bright = pointed || road.Mission || road.SeasonalClosed;
        canvas.DrawRect(box, new Color(UiPalette.Void, bright ? .98f : .83f));
        canvas.DrawRect(box, new Color(border, bright ? 1f : .62f), filled: false, width: 1);
        Caption duration = Shape(road.Duration);
        float centre = box.GetCenter().X;
        Vector2 nameAt = new(Mathf.Round(centre - label.Caption.Size.X * .5f), box.Position.Y + 1);
        if (road.Folded)
        {
            label.Caption.Line.Draw(canvas.GetCanvasItem(), nameAt, pointed ? accent : Colors.White);
            return;
        }
        if (road.Mission)
        {
            nameAt.X += MissionSeal.Gutter * .5f;
            MissionSeal.Draw(canvas, nameAt + new Vector2(-8, label.Caption.Size.Y * .5f));
        }
        Vector2 timeAt = new(Mathf.Round(centre - duration.Size.X * .5f), nameAt.Y + label.Caption.Size.Y + 1);
        if (road.SeasonalClosed)
        {
            // Use the existing ten pixels of padding. Neither the sign nor
            // its click target moves when the pointer highlights the crossing.
            timeAt.X += 3;
            Vector2 mark = (timeAt + new Vector2(-5, duration.Size.Y * .5f)).Round();
            canvas.DrawLine(mark + new Vector2(-2, -2), mark + new Vector2(2, 2), ClosedInk, 1);
            canvas.DrawLine(mark + new Vector2(-2, 2), mark + new Vector2(2, -2), ClosedInk, 1);
        }
        label.Caption.Line.Draw(canvas.GetCanvasItem(), nameAt, Colors.White);
        duration.Line.Draw(canvas.GetCanvasItem(), timeAt, accent);
    }

    private void PlaceRank(Rank rank)
    {
        foreach (Candidate candidate in _candidates)
        {
            if (candidate.Priority != rank)
            {
                continue;
            }

            if (_roads.Count > 0 && _placed.Exists(p => p.Sign?.Point == candidate.Point)) continue;
            if (_journey is { } leg && (candidate.Point == leg.Start || candidate.Point == leg.End)) continue;
            Caption caption = Shape(candidate.Name);
            bool pin = rank <= Rank.Destination;
            Vector2 size = caption.Size + new Vector2(pin ? 8f : 4f, 3f);
            float left = Mathf.Round(candidate.Point.X - size.X * 0.5f);
            if (pin && size.X <= _bounds.Size.X)
            {
                left = Mathf.Clamp(left, _bounds.Position.X, _bounds.End.X - size.X);
            }

            float below = candidate.Point.Y + candidate.Radius + 3f;
            var normal = new Rect2(left, below, size.X, size.Y);
            if (TryPlace(normal, caption, rank)) continue;
            bool atDoor = _walker is { } walker && normal.Grow(1).Intersects(walker);
            if (pin || atDoor)
            {
                float above = candidate.Point.Y - candidate.Radius - size.Y - 3f;
                if (TryPlace(new Rect2(left, above, size.X, size.Y), caption, rank)) continue;
            }
            if (atDoor)
            {
                float side = candidate.Radius + 7;
                float y = Mathf.Round(candidate.Point.Y - size.Y * .5f);
                if (!TryPlace(new Rect2(candidate.Point.X - side - size.X, y, size.X, size.Y), caption, rank))
                    TryPlace(new Rect2(candidate.Point.X + side, y, size.X, size.Y), caption, rank);
            }
        }
    }

    private bool TryPlace(Rect2 bounds, Caption caption, Rank rank, Road? road = null)
    {
        if (!_bounds.Encloses(bounds))
        {
            return false;
        }

        Rect2 gap = bounds.Grow(1f);
        if (_walker is { } walker && gap.Intersects(walker)) return false;
        foreach (Rect2 occupied in _journeyClearance)
            if (gap.Intersects(occupied)) return false;
        foreach (Rect2 formation in _formations)
            if (gap.Intersects(formation)) return false;
        if (road is { March: true })
        {
            foreach (Road other in _roads)
                if (other.Region != road.Value.Region && gap.Intersects(
                    new Rect2(other.Point.X - 16, other.Point.Y - 15, 32, 24))) return false;
        }
        else if (rank != Rank.Hover)
        {
            foreach (Rect2 roof in _towns)
                if (gap.Intersects(roof)) return false;
        }
        // Distant markers still use the original gate and click target.
        if (_walker is null && road is { MissionOrigin: { } from }
            && gap.Intersects(new Rect2(from.X - 12, from.Y - 34, 24, 47))) return false;
        foreach (Placement label in _placed)
        {
            if (gap.Intersects(label.Bounds))
            {
                return false;
            }
        }

        _placed.Add(new Placement(caption, bounds, rank, road));
        return true;
    }

    private Caption Shape(string name)
    {
        if (!_captions.TryGetValue(name, out Caption caption))
        {
            var line = new TextLine();
            line.AddString(name, PixelFont.Small, NameSize, Loc.Language);
            caption = new Caption(line, line.GetSize().Ceil());
            _captions.Add(name, caption);
        }

        return caption;
    }
}
