using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private (string Detail, Vector2 Tip, Rect2 Area) _lastTraderCall, _lastGuardCall;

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
        if (guardFeet is { } post)
            _streetCallObstacles.Add(new Rect2(guard, Vector2.Zero).Expand(ToView(post)).Grow(8));
        _streetCallObstacles.Add(new Rect2(trader, Vector2.Zero).Expand(heels).Grow(8));

        bool guardLeft = guard.X <= trader.X;
        _squareCall = guardFeet == null ? default : Place(guard, guardLeft, "B", Loc.T("호위"),
            Loc.IsEnglish ? $"Escort  {guardRoad}" : $"수레 호위  {guardRoad}", market: false);
        _tradeCall = Place(trader, !guardLeft, guardFeet == null ? "B" : "Ctrl+B", Loc.T("장터 동행"),
            Loc.IsEnglish ? $"{traderRoad} market" : $"{traderRoad} 장터", market: true);

        Rect2 Place(Vector2 head, bool left, string key, string compact, string detail, bool market)
        {
            ref var last = ref (market ? ref _lastTraderCall : ref _lastGuardCall);
            Vector2 tip = market ? head.Lerp(heels, .55f) : head;
            // Keep an invitation on its side of the square when a pedestrian
            // crosses the other side. Alt can change the width under the mouse.
            Vector2? seat = last.Detail == detail && tip.DistanceSquaredTo(last.Tip) < 16f * 16f
                ? last.Area.GetCenter() + (tip - last.Tip) : null;
            // Leave the row over the pack to the speaker and the roof names.
            // Do this before the first passer-by can push the offer upstairs.
            if (market) seat ??= heels + new Vector2(left ? -14f : 14f, 25f);
            last = default;
            for (int pass = ShowCallDetail(detail) ? 0 : 1; pass < 2; pass++)
            {
                var call = new StreetCall(key, pass == 0 ? detail : compact);
                Vector2 size = new Vector2(call.Width, StreetCall.Height) / Scale;
                if (size.X > Width - 8) continue;
                // Place beside the pack first. If a passer-by or a piece of
                // news fills that row, search the actual gaps around the guide.
                Vector2 origin = tip;
                var spot = FreeCallBeside(origin, size, left, seat);
                if (spot == null && market)
                {
                    origin = head;
                    spot = FreeCallBeside(origin, size, left);
                }
                if (spot is not { } area) continue;
                var placed = DrawStreetCall(canvas, area, origin, call, detail, market);
                last = (detail, tip, placed);
                return placed;
            }
            return default;
        }
    }
}
