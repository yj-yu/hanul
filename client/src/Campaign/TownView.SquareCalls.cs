using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private void PaintTradeCall(Node2D canvas, Vector2 traderFeet, string traderRoad) =>
        PaintBothSquareCalls(canvas, null, traderFeet, null, traderRoad);

    private void PaintBothSquareCalls(Node2D canvas, Vector2? guardFeet, Vector2 traderFeet,
        string? guardRoad, string traderRoad)
    {
        var lens = CameraView;
        Vector2 Above(Vector2 feet, float height) =>
            (lens?.ProjectRoomSpeech(feet, height) ?? ToView(feet) - Vector2.Down * (height * _zoom)).Round();
        // Clear the full width of the cloth when the line runs sideways.
        Vector2 guard = guardFeet is { } flag ? Above(flag, WatchBearerHeight) + Vector2.Up * 5 : ToView(_hero);
        Vector2 trader = Above(traderFeet, 24f);
        Vector2 heels = ToView(traderFeet).Round() + Vector2.Down * 4;
        Rect2 clock = CaptionClock?.CaptionBoundsIn(this) ?? default;
        Rect2? action = TownActionBounds(), host = HostAtRest;
        Rect2 hero = new(ToView(_hero) - new Vector2(10, 22), new Vector2(20, 28));
        Rect2 bearer = guardFeet is { } post ? new Rect2(guard, Vector2.Zero).Expand(ToView(post)).Grow(8) : default;
        Rect2 pack = new Rect2(trader, Vector2.Zero).Expand(heels).Grow(8);
        float top = Mathf.Ceil(HeaderHeight / Scale.Y + 3);
        Rect2 occupied = default, pointer = default;
        bool guardLeft = guard.X <= trader.X;
        _squareCall = guardFeet == null ? default : Place(guard, guardLeft, "B",
            Loc.IsEnglish ? $"Escort · {guardRoad}" : $"수레 호위 · {guardRoad}", market: false);
        _tradeCall = Place(trader, !guardLeft, guardFeet == null ? "B" : "Ctrl+B",
            Loc.IsEnglish ? $"{traderRoad} market" : $"{traderRoad} 장터", market: true);

        Rect2 Place(Vector2 head, bool left, string key, string label, bool market)
        {
            var font = PixelFont.Bold;
            float keys = Mathf.Ceil(font.GetStringSize(key, fontSize: 9).X) + 10;
            float w = keys + Mathf.Ceil(font.GetStringSize(label, fontSize: 9).X) + 10;
            // Move the captions apart as the camera turns. The second card
            // must leave both the first key and its short stem unobstructed.
            Rect2 chosen = default;
            Vector2 end = head;
            // Leave the roofline for passing news. A trader's label below
            // their pack stays still when a speaker walks up to the stall.
            for (int slot = market ? -3 : 0; slot < 22; slot++)
            {
                Vector2 tip = slot < 0 ? heels : head;
                float x, y;
                if (slot < 6)
                {
                    float anchor = ((slot + 3) % 3) switch { 0 => .5f, 1 => .9f, _ => .1f };
                    x = tip.X - w * (left ? anchor : 1f - anchor);
                    y = slot < 0 ? tip.Y + 11 : tip.Y - 27 - slot / 3 * 20;
                }
                else
                {
                    x = tip.X + ((slot % 2 == 0) == left ? -w - 15 : 15);
                    int row = (slot - 6) / 2;
                    y = tip.Y - 8 + (row % 2 == 0 ? -(row / 2) : (row + 1) / 2) * 20;
                }
                Vector2 pos = new(Mathf.Clamp(x, 4, Width - w - 4), Mathf.Clamp(y, top, Height - 32));
                Rect2 area = new(pos.Round(), new Vector2(w, 17));
                Rect2 safe = area.Grow(2);
                if (safe.Intersects(clock) || safe.Intersects(hero) || safe.Intersects(bearer) || safe.Intersects(pack)
                    || action?.Intersects(safe) == true || host?.Intersects(safe) == true
                    || safe.Intersects(occupied) || safe.Intersects(pointer) || safe.Intersects(_callBounds)
                    || lens != null && IntersectsCaption(_visibleVenueSigns, safe)
                    || IntersectsCaption(_ambientBubbleBounds, safe)) continue;

                Vector2 joint = tip.Clamp(area.Position, area.End);
                Rect2 stem = new Rect2(joint, Vector2.Zero).Expand(tip).Grow(1);
                if (stem.Intersects(occupied) || stem.Intersects(_callBounds) || action?.Intersects(stem) == true
                    || stem.Intersects(clock) || stem.Intersects(hero) || IntersectsCaption(_ambientBubbleBounds, stem))
                {
                    // Looking along the ranks can hide one guide behind
                    // another caption. Keep a short pointer as a fallback.
                    if (!chosen.HasArea())
                    {
                        chosen = area;
                        end = joint.MoveToward(tip, 3f);
                    }
                    continue;
                }
                chosen = area;
                end = tip;
                break;
            }
            if (chosen.HasArea())
            {
                DrawStreetCall(canvas, chosen, end, key, keys, label, market);
                occupied = chosen;
                pointer = new Rect2(end.Clamp(chosen.Position, chosen.End), Vector2.Zero).Expand(end).Grow(1);
            }
            return chosen;
        }
    }
}
