using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Command;
using Hanul.Sim.Battle;
using Hanul.Sim.Numerics;

namespace Hanul.Client;

public partial class BattleScene
{
    private const int QueuedMarchForecastRefreshTicks = 15;

    private readonly record struct QueuedMarchForecast(BattleWorld World, PendingMove Move, FixVec2 Origin,
        int Tick, bool GateStands, bool Blocked, Fix64 Exposure)
    {
        internal string? Warning => Blocked ? Loc.T("다음 경유지로 가는 길이 막혔습니다.")
            : Exposure > Fix64.Zero ? Loc.F("다음 이동에서 약 {0}칸이 적 사격권",
                ReachText(Fix64.Max(Exposure, Fix64.FromFraction(1, 10)))) : null;
    }

    private QueuedMarchForecast? _queuedMarchForecast;
    private readonly List<FixVec2> _queuedMarchRoute = new();
    private readonly List<EngineRouteThreats.Span> _queuedMarchFireSpans = new();
    private readonly EngineRouteThreats _queuedMarchThreats = new();

    private void UpdateQueuedMarchForecast()
    {
        PendingMove? next = VisiblePendingMove;
        if (next is null && _selectedSquads.Count == 1 && _pendingOrderRows.Count == 1)
            next = _pendingOrderRows[0].NextMove;

        if (next is not { } move)
        {
            _queuedMarchForecast = null;
            return;
        }

        Squad squad = World.Squads[move.Squad];
        FixVec2 origin = _queue.Running(move.Squad) is { Kind: QueuedStepKind.Move } running ? running.Target : squad.Anchor;
        if (_queuedMarchForecast is { } previous && previous.World == World && previous.Move == move
            && InSameTile(previous.Origin, origin) && previous.GateStands == World.GateStands
            && World.Tick - previous.Tick < QueuedMarchForecastRefreshTicks)
            return;

        World.PreviewMarchRoute(squad, origin, move.Destination, _queuedMarchRoute);
        bool blocked = _queuedMarchRoute.Count == 0 || _queuedMarchRoute[^1] != move.Destination;
        _queuedMarchFireSpans.Clear();
        Fix64 exposure = Fix64.Zero;
        if (!blocked)
        {
            _queuedMarchThreats.ObserveMarchArchers(World, squad.Side);
            exposure = _queuedMarchThreats.CollectMarchExposedSpans(origin, _queuedMarchRoute, _queuedMarchFireSpans);
        }

        _queuedMarchForecast = new QueuedMarchForecast(World, move, origin, World.Tick, World.GateStands, blocked, exposure);
    }

    private void DrawQueuedMarchForecast(Rect2 view)
    {
        if (_resultShown || MoveTargeting || _queuedMarchForecast is not { Warning: { } warning } forecast)
            return;

        float unit = 1f / _zoom;
        DrawMarchFireSpans(_queuedMarchFireSpans, unit);
        Vector2 at = PresentedBattleFoot(ToPixels(forecast.Move.Destination));
        if (view.HasPoint(at))
            DrawMarchTag(at, warning, UiPalette.GoldHi, unit, 10f);
    }
}
