using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // Measure in the same design pixels as the E/F prompt. Only the anchor
    // follows the camera. A larger street must not enlarge a line of text.
    private readonly struct StreetCall
    {
        public readonly string Key, Text;
        public readonly string? Follow;
        public readonly float KeyWidth, FollowWidth, Width;
        public const int Size = UiTheme.JourneyDetailSize;
        public const int Height = 16;

        public StreetCall(string key, string text, string? follow = null)
        {
            Key = key;
            Text = text;
            Follow = follow;
            KeyWidth = Measure(key) + 9f;
            FollowWidth = follow == null ? 0f : Measure(follow) + 9f;
            Width = KeyWidth + Measure(text) + 8f + FollowWidth;
        }

        private static float Measure(string text) => Mathf.Ceil(PixelFont.Bold.GetStringSize(text, fontSize: Size).X);
    }

    private readonly List<Rect2> _streetCallObstacles = new(64);
    private (string Text, Rect2 Area, bool FullLayout)? _readingCall;

    private bool ShowCallDetail(string text)
    {
        // Keep a hovered Ctrl+E on the same side of the split when Alt
        // is pressed or released. A pointer expansion already shows the name.
        if (_readingCall is { } read && read.Text == text && _townPointer is { } mouse && read.Area.HasPoint(mouse))
            return read.FullLayout;
        return !SpatialActive || _showTownNames;
    }

    private void PrepareStreetCalls()
    {
        if (_townPointer is not { } mouse || _readingCall is { } read && !read.Area.HasPoint(mouse))
            _readingCall = null;
        _streetCallObstacles.Clear();
        if (SpatialActive)
        {
            // The signs have released the residents to allow speech over
            // their heads. Keep these invitations clear of their faces too.
            GatherStreetSilhouettes(_streetCallObstacles);
            _streetCallObstacles.AddRange(_visibleVenueSigns);
        }
        else
        {
            if (CaptionClock?.CaptionBoundsIn(this) is { } clock) _streetCallObstacles.Add(clock);
            if (TownActionBounds() is { } action) _streetCallObstacles.Add(action);
            foreach (var door in _doorTargets) _streetCallObstacles.Add(door.Bounds);
        }
        if (HostAtRest is { } host) _streetCallObstacles.Add(host);
        _streetCallObstacles.Add(new Rect2(ToView(_hero) - new Vector2(10, 22), new Vector2(20, 28)));
        _streetCallObstacles.AddRange(_ambientBubbleBounds);
    }

    private bool CallBlocked(Rect2 area) => IntersectsCaption(_streetCallObstacles, area.Grow(2f));

    private Rect2 CallArea(Vector2 at, Vector2 size)
    {
        Vector2 pos = at.Clamp(new Vector2(4, HeaderHeight / Scale.Y + 3), new Vector2(Width - 4, Height - 15) - size);
        return new Rect2((pos * Scale).Round() / Scale, size);
    }

    // Start with the two shoulders. When both are occupied, move straight
    // to the edge of the blocking rectangle. Fixed rows miss narrow gaps
    // between the clock, a roof and the next speaker. Stay near the caller.
    private Rect2? FreeCallBeside(Vector2 tip, Vector2 size, bool preferLeft, Vector2? previous = null)
    {
        float west = tip.X - size.X - 13f, east = tip.X + 13f;
        float top = tip.Y - size.Y * .5f;
        if (previous is { } centre)
        {
            Rect2 kept = CallArea(centre - size * .5f, size);
            if (tip.DistanceSquaredTo(tip.Clamp(kept.Position, kept.End)) < 40f * 40f && !CallBlocked(kept))
                return kept;
        }
        Span<float> columns = stackalloc float[]
        {
            preferLeft ? west : east, preferLeft ? east : west,
            tip.X - size.X * .5f, tip.X - size.X * .8f, tip.X - size.X * .2f,
            previous.GetValueOrDefault().X - size.X * .5f,
        };
        Rect2? best = null;
        float closest = float.PositiveInfinity;
        foreach (float x in previous.HasValue ? columns : columns[..^1])
        {
            Rect2 start = CallArea(new Vector2(x, top), size);
            for (int way = -1; way <= 1; way += 2)
            {
                Rect2 area = start;
                // Each successful shift clears at least one obstacle for good.
                for (int pass = 0; pass <= _streetCallObstacles.Count; pass++)
                {
                    float distance = tip.DistanceSquaredTo(tip.Clamp(area.Position, area.End));
                    if (distance >= 52f * 52f || distance >= closest) break;
                    float y = area.Position.Y;
                    Rect2 padded = area.Grow(2f);
                    foreach (Rect2 obstacle in _streetCallObstacles)
                    {
                        if (!padded.Intersects(obstacle)) continue;
                        y = way < 0 ? Mathf.Min(y, obstacle.Position.Y - 3f - size.Y)
                            : Mathf.Max(y, obstacle.End.Y + 3f);
                    }
                    if (y == area.Position.Y)
                    {
                        if (pass == 0 && !previous.HasValue) return area;
                        if (previous is { } old) distance += area.GetCenter().DistanceSquaredTo(old);
                        if (distance < closest)
                        {
                            best = area;
                            closest = distance;
                        }
                        break;
                    }
                    Rect2 next = CallArea(new Vector2(x, y), size);
                    if ((next.Position.Y - area.Position.Y) * way <= 0f) break;
                    area = next;
                }
            }
        }
        return best;
    }

    // Keep the original click target under the pointer. Expand to the left
    // of a paired action so Ctrl+E keeps its own seat and cannot become Shift+E.
    private void ReadStreetCall(ref Rect2 area, ref StreetCall call, string detail)
    {
        if (_townPointer is not { } mouse) return;
        if (call.Text == detail)
        {
            // Releasing Alt while pointing at the destination keeps that same target.
            if (area.HasPoint(mouse)) _readingCall = (detail, area, true);
            return;
        }
        if (!area.HasPoint(mouse)
            && !(_readingCall is { } previous && previous.Text == detail && previous.Area.HasPoint(mouse))) return;
        var full = new StreetCall(call.Key, detail, call.Follow);
        float extra = (full.Width - call.Width) / Scale.X;
        if (extra <= 0 || full.Width / Scale.X > Width - 8) return;
        for (int i = 0; i < (call.Follow == null ? 3 : 1); i++)
        {
            float left = call.Follow != null || i == 1 ? extra : i == 0 ? extra * .5f : 0f;
            var wide = CallArea(area.Position - new Vector2(left, 0), new Vector2(full.Width / Scale.X, area.Size.Y));
            if (!wide.HasPoint(mouse) || call.Follow != null && !Mathf.IsEqualApprox(wide.End.X, area.End.X)
                || CallBlocked(wide)) continue;
            call = full;
            area = wide;
            _readingCall = (detail, area, false);
            return;
        }
    }

    private Rect2 DrawStreetCall(Node2D canvas, Rect2 area, Vector2 tip, StreetCall call,
        string detail, bool market = false, int house = -1)
    {
        ReadStreetCall(ref area, ref call, detail);
        _callInk ??= UiTheme.Flat(UiTheme.JourneyInk, UiTheme.JourneyBrass, UiTheme.RadiusSmall);
        Color ink = house == 0 ? new Color("#70f7c6") : house == 1 ? new Color("#ffac66")
            : market ? UiPalette.Jade : UiPalette.Gold;
        Vector2 pointer = _townPointer ?? Vector2.Inf;
        bool over = area.HasPoint(pointer);
        float main = call.Width - call.FollowWidth;
        if (call.Follow != null)
            _followBounds = new Rect2(area.Position + Vector2.Right * (main / Scale.X),
                new Vector2(call.FollowWidth / Scale.X, area.Size.Y));
        bool follow = over && call.Follow != null && _followBounds.HasPoint(pointer);
        if (over && !follow) ink = UiPalette.GoldHi;

        Vector2 joint = tip.Clamp(area.Position, area.End);
        // A small pointer belongs to this person. Never cross half the
        // square with a line if a roof or a passing cart occupies the gap.
        Vector2 end = joint.MoveToward(tip, 10f);
        canvas.DrawLine(joint, end, UiPalette.Void, 2f);
        canvas.DrawLine(joint, end, ink, 1f);
        canvas.DrawCircle(end, 1.5f, ink);
        _streetCallObstacles.Add(new Rect2(joint, Vector2.Zero).Expand(end).Grow(1f));
        _streetCallObstacles.Add(area);

        canvas.DrawSetTransform(area.Position, 0f, Vector2.One / Scale);
        var font = PixelFont.Bold;
        float baseline = Mathf.Round((StreetCall.Height - font.GetHeight(StreetCall.Size)) * .5f + font.GetAscent(StreetCall.Size));
        canvas.DrawStyleBox(_callInk, new Rect2(0, 0, call.Width, StreetCall.Height));
        canvas.DrawRect(new Rect2(2, 2, call.KeyWidth - 3, StreetCall.Height - 4), ink);
        canvas.DrawString(font, new Vector2(5, baseline), call.Key, fontSize: StreetCall.Size, modulate: UiPalette.Ink);
        canvas.DrawString(font, new Vector2(call.KeyWidth + 3, baseline), call.Text, fontSize: StreetCall.Size, modulate: UiPalette.Cream);
        if (call.Follow is { } join)
        {
            canvas.DrawRect(new Rect2(main, 2, call.FollowWidth - 2, StreetCall.Height - 4),
                house >= 0 ? new Color("#853d1e") : new Color("#235653"));
            canvas.DrawString(font, new Vector2(main + 4, baseline), join, fontSize: StreetCall.Size,
                modulate: follow ? UiPalette.GoldHi : UiPalette.Cream);
        }
        canvas.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
        return area;
    }
}
