using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Numerics;

namespace Hanul.Client;

public partial class BattleScene
{
    private const int MarchPreviewBatch = 6;
    private const ulong MarchPreviewWorkMicroseconds = 1800;
    private const ulong MarchPreviewIntervalMsec = 80;
    private const int MarchPreviewRefreshTicks = 20;
    private const int MaxBlockedMarchMarks = 20;

    private readonly record struct MarchSource(Squad Squad, FixVec2 Anchor, bool Mounted);

    private sealed class MarchPreview(BattleWorld world, FixVec2 goal, Ground ground, List<MarchSource> sources)
    {
        internal BattleWorld World { get; } = world;
        internal FixVec2 Goal { get; } = goal;
        internal Ground Ground { get; } = ground;
        internal bool GateStands { get; } = world.GateStands;
        internal List<MarchSource> Sources { get; } = sources;
        internal MarchSource? FirstFoot { get; } = FirstSource(sources, mounted: false);
        internal MarchSource? FirstMounted { get; } = FirstSource(sources, mounted: true);
        internal MarchSource? FootRoute { get; set; }
        internal MarchSource? MountedRoute { get; set; }
        internal int Checked { get; set; }
        internal HashSet<int> BlockedSquads { get; } = new();
        internal int Reachable => Checked - BlockedSquads.Count;
        internal int CompletedTick { get; set; }
        internal (RangedExchange Before, RangedExchange After)? FiringExchange { get; set; }
        internal Fix64 ExposedDistance { get; set; }
        internal MarchDetour? Detour { get; set; }
        internal bool Complete => Checked == Sources.Count;

        private static MarchSource? FirstSource(List<MarchSource> available, bool mounted)
        {
            foreach (MarchSource source in available)
            {
                if (source.Mounted == mounted)
                {
                    return source;
                }
            }

            return null;
        }
    }

    private MarchPreview? _marchPreview;
    private readonly List<FixVec2> _marchPreviewScratch = new();
    private readonly List<FixVec2> _footMarchPreview = new();
    private readonly List<FixVec2> _mountedMarchPreview = new();
    private readonly EngineRouteThreats _marchFireThreats = new();
    private readonly List<EngineRouteThreats.Span> _marchFireSpans = new();
    private ulong _nextMarchPreview;
    private bool _showMarchPreview;
    private Vector2 _marchPreviewCursor;

    private void UpdateMarchPreview()
    {
        _showMarchPreview = false;
        if (!MoveTargeting || World.IsOver || _battleControls is { Visible: true })
        {
            _marchPreview = null;
            return;
        }

        Control? hovered = GetViewport().GuiGetHoveredControl();
        Vector2 pointer = _marchPointerInViewport ?? GetViewport().GetMousePosition();
        FixVec2 goal;
        if (hovered is null && !PointerIsSky(pointer))
        {
            goal = ToTiles(PointerToGround(pointer));
        }
        else if (hovered is not null && _squadHud?.IsAncestorOf(hovered) == true
            && _marchPreview is { } inspecting && inspecting.World == World)
        {
            // Keep the target while the player reads a squad's route status in the roster.
            goal = inspecting.Goal;
        }
        else
        {
            _marchPreview = null;
            return;
        }

        if (!IsMarchTargetOnField(goal))
        {
            _marchPreview = null;
            return;
        }

        Ground ground = World.GroundAt(goal);
        ulong now = Time.GetTicksMsec();
        if (_marchPreview is not { } current || current.World != World || current.Ground != ground
            || current.GateStands != World.GateStands || !InSameTile(current.Goal, goal))
        {
            if (now < _nextMarchPreview)
            {
                return;
            }

            current = StartMarchPreview(goal, ground, now);
        }
        else if (current.Complete && now >= _nextMarchPreview
            && (current.Goal != goal || World.Tick - current.CompletedTick >= MarchPreviewRefreshTicks))
        {
            current = StartMarchPreview(goal, ground, now);
        }

        _marchPreviewCursor = PresentedBattleFoot(ToPixels(current.Goal));
        _showMarchPreview = current.Sources.Count > 0;
        if (current.Ground != Ground.Gate && !current.Complete)
        {
            CheckMarchPreviewBatch(current);
        }
    }

    private static bool InSameTile(FixVec2 a, FixVec2 b) =>
        a.X.FloorToInt() == b.X.FloorToInt() && a.Y.FloorToInt() == b.Y.FloorToInt();

    private MarchPreview StartMarchPreview(FixVec2 goal, Ground ground, ulong now)
    {
        var sources = new List<MarchSource>(_moveTargetSquads.Count);
        foreach (Squad squad in OwnSelected())
        {
            bool mounted = (World.UnitTypeOf(squad).Traits & UnitTraits.Mounted) != 0;
            sources.Add(new MarchSource(squad, squad.Anchor, mounted));
        }

        _footMarchPreview.Clear();
        _mountedMarchPreview.Clear();
        _marchCrossings.Clear();
        _mountedMarchCrossings.Clear();
        _marchFireSpans.Clear();
        var preview = new MarchPreview(World, goal, ground, sources);
        _marchPreview = preview;
        _nextMarchPreview = now + MarchPreviewIntervalMsec;
        return preview;
    }

    private void CheckMarchPreviewBatch(MarchPreview preview)
    {
        ulong deadline = Time.GetTicksUsec() + MarchPreviewWorkMicroseconds;
        int end = Math.Min(preview.Checked + MarchPreviewBatch, preview.Sources.Count);
        do
        {
            MarchSource source = preview.Sources[preview.Checked++];
            if (FindMoveRoute(source.Squad, preview.Goal, preview.Ground, _marchPreviewScratch, source.Anchor))
            {
                if (source.Mounted && preview.MountedRoute is null)
                {
                    preview.MountedRoute = source;
                    _mountedMarchPreview.AddRange(_marchPreviewScratch);
                    CaptureMarchCrossings(source.Anchor, _mountedMarchPreview, _mountedMarchCrossings);
                }
                else if (!source.Mounted && preview.FootRoute is null)
                {
                    preview.FootRoute = source;
                    _footMarchPreview.AddRange(_marchPreviewScratch);
                    CaptureMarchCrossings(source.Anchor, _footMarchPreview, _marchCrossings);
                }
            }
            else
            {
                preview.BlockedSquads.Add(source.Squad.Id);
            }
        } while (preview.Checked < end && Time.GetTicksUsec() < deadline);

        if (preview.Complete)
        {
            preview.CompletedTick = World.Tick;
            if (preview.Sources.Count == 1 && preview.Reachable == 1)
            {
                MarchSource source = preview.Sources[0];
                var route = source.Mounted ? _mountedMarchPreview : _footMarchPreview;
                _marchFireThreats.ObserveMarchArchers(World, source.Squad.Side);
                preview.ExposedDistance = _marchFireThreats.CollectMarchExposedSpans(source.Anchor, route, _marchFireSpans);
                if (preview.Ground != Ground.Cliff && preview.ExposedDistance > Fix64.Zero)
                    preview.Detour = World.PreviewMarchDetour(source.Squad, source.Anchor, route, _marchFireThreats,
                        _marchFireSpans, preview.ExposedDistance);
                if (preview.Ground != Ground.Cliff && route.Count > 0
                    && World.RangedReachAt(source.Squad, World.GroundAt(route[^1])).HasValue)
                {
                    preview.FiringExchange = (World.PreviewRangedExchange(source.Squad, source.Anchor),
                        World.PreviewRangedExchange(source.Squad, route[^1]));
                }
            }
        }
    }

    private IReadOnlySet<int>? BlockedMarchSquads =>
        MoveTargeting && _showMarchPreview && _marchPreview is { Complete: true } preview
            ? preview.BlockedSquads : null;

    private void DrawMarchPreview()
    {
        if (!MoveTargeting || !_showMarchPreview || _marchPreview is not { } preview)
        {
            return;
        }

        float unit = 1f / _camera!.Zoom.X;
        if (preview.Ground == Ground.Gate)
        {
            DrawClosedGateTarget(_marchPreviewCursor, unit, direct: false);
            return;
        }

        if (BlockedMarchSquads is { Count: > 0 } blockedSquads)
        {
            DrawBlockedMarchSquads(blockedSquads, unit);
        }
        if (preview.Complete && preview.Reachable == 0)
        {
            DrawBlockedMarchTarget(_marchPreviewCursor, BlockedMarchReason(preview.Ground), unit);
            if (preview.Sources.Count > 1)
            {
                DrawMarchTag(_marchPreviewCursor, Loc.F("{0}개 부대 경로 없음", preview.Sources.Count), UiPalette.Cream, unit, 24f);
            }
            return;
        }

        bool mixed = preview.FirstFoot.HasValue && preview.FirstMounted.HasValue;
        Color footInk = new(PlanColor, 0.92f);
        Color horseInk = mixed ? new Color(UiPalette.Sky, 0.92f) : footInk;
        Vector2? foot = DrawMarchTrail(_footMarchPreview, preview.FootRoute, footInk, unit);
        Vector2? horse = DrawMarchTrail(_mountedMarchPreview, preview.MountedRoute, horseInk, unit);
        DrawMarchCrossings(mixed, unit);
        if (preview.Detour is { } detour)
        {
            MarchSource source = preview.Sources[0];
            Vector2 from = PresentedBattleFoot(ToPixels(source.Anchor));
            Vector2 entry = PresentedBattleFoot(ToPixels(detour.Entry));
            Vector2 exit = PresentedBattleFoot(ToPixels(detour.Exit));
            Vector2 goal = PresentedBattleFoot(ToPixels(detour.Destination));
            Color ink = new(UiPalette.Jade, 0.9f);
            DrawDashedLine(from, entry, ink, 1.7f * unit, 6f * unit);
            DrawDashedLine(entry, exit, ink, 1.7f * unit, 6f * unit);
            DrawDashedLine(exit, goal, ink, 1.7f * unit, 6f * unit);
        }
        if (preview.ExposedDistance > Fix64.Zero)
            DrawMarchFireSpans(_marchFireSpans, unit);

        if (preview.Complete && preview.FirstFoot is { } firstFoot && preview.FirstMounted is { } firstMounted)
        {
            DrawMarchMobility(preview.FootRoute ?? firstFoot, foot is null ? Loc.T("도보 통과 불가") : Loc.T("도보 경로"), footInk, unit);
            DrawMarchMobility(preview.MountedRoute ?? firstMounted, horse is null ? Loc.T("기병 통과 불가") : Loc.T("기병 경로"), horseInk, unit);
        }
        if (foot is { } footAt)
        {
            DrawMarchEndpoint(footAt, footInk, unit);
        }
        if (horse is { } horseAt && (foot is null || horseAt.DistanceSquaredTo(foot.Value) > 16f * unit * unit))
        {
            DrawMarchEndpoint(horseAt, horseInk, unit);
        }

        Vector2? cliffEdge = preview.Ground == Ground.Cliff ? foot ?? horse : null;
        if (cliffEdge is { } reachableEdge)
        {
            DrawCliffPreview(reachableEdge, unit);
        }

        if (preview.Complete && preview.Sources.Count == 1 && cliffEdge is null)
        {
            if (preview.FootRoute is { } footSource && foot is { } footEnd)
                DrawMarchFiringDetails(footSource, _footMarchPreview[^1], footEnd, unit, preview);
            else if (preview.MountedRoute is { } horseSource && horse is { } horseEnd)
                DrawMarchFiringDetails(horseSource, _mountedMarchPreview[^1], horseEnd, unit, preview);
        }

        if (preview.Sources.Count > 1)
        {
            int blocked = preview.Sources.Count - preview.Reachable;
            string label = !preview.Complete ? Loc.F("경로 확인 중 {0}/{1}", preview.Checked, preview.Sources.Count)
                : blocked == 0 ? Loc.F("{0}개 부대 이동 가능", preview.Reachable)
                : Loc.F("이동 가능 {0} / 경로 없음 {1}", preview.Reachable, blocked);
            DrawMarchTag(_marchPreviewCursor, label, UiPalette.Cream, unit, cliffEdge.HasValue ? 24f : 10f);
        }
    }

    private void DrawMarchFireSpans(IReadOnlyList<EngineRouteThreats.Span> spans, float unit)
    {
        Color danger = new(UiPalette.Vermilion.Lightened(0.3f), 0.95f);
        foreach (EngineRouteThreats.Span span in spans)
        {
            DrawLine(PresentedBattleFoot(ToPixels(span.From)), PresentedBattleFoot(ToPixels(span.To)),
                danger, 2f * unit, antialiased: true);
        }
    }

    private void DrawMarchFiringDetails(MarchSource source, FixVec2 destination, Vector2 marker, float unit, MarchPreview preview)
    {
        float top = 10f;
        if (preview.ExposedDistance > Fix64.Zero)
        {
            DrawMarchTag(marker, MarchExposureLabel(preview.ExposedDistance), UiPalette.GoldHi, unit, top);
            top += 14f;
        }
        if (preview.Detour is { } detour)
        {
            DrawMarchTag(marker, MarchDetourLabel(detour), UiPalette.Jade, unit, top);
            top += 14f;
        }
        if (preview.FiringExchange is { } fire && (fire.Before.HasContact || fire.After.HasContact))
        {
            string label = FiringExchangeLabel(fire.Before, fire.After);
            Color tint = fire.After.ReturnFire > fire.Before.ReturnFire ? UiPalette.GoldHi : UiPalette.Cream;
            DrawMarchTag(marker, label, tint, unit, top);
            top += 14f;
        }

        Ground currentGround = World.GroundAt(source.Anchor);
        Ground targetGround = World.GroundAt(destination);
        if (currentGround == targetGround)
            return;

        var (reach, cover) = FiringPositionLabels(source.Squad, currentGround, targetGround);
        if (reach is not null)
        {
            DrawMarchTag(marker, reach, UiPalette.Cream, unit, top);
            top += 14f;
        }
        if (cover is not null)
            DrawMarchTag(marker, cover, UiPalette.Cream, unit, top);
    }

    private static string MarchDetourLabel(MarchDetour detour) =>
        Loc.F("Shift 클릭으로 우회, 거리 {0}칸 증가, 사격권 {1}칸 감소",
            ReachText(detour.ExtraDistance), ReachText(detour.ExposureReduction));

    private static string MarchExposureLabel(Fix64 distance) =>
        Loc.F("이동 중 약 {0}칸이 적 사격권", ReachText(Fix64.Max(distance, Fix64.FromFraction(1, 10))));

    private static string FiringExchangeLabel(RangedExchange before, RangedExchange after) =>
        Loc.F("사격권에 든 적 {0} → {1}, 응사 가능 {2} → {3}",
            before.Targets, after.Targets, before.ReturnFire, after.ReturnFire);

    private (string? Reach, string? Cover) FiringPositionLabels(Squad squad, Ground current, Ground target)
    {
        if (World.RangedReachAt(squad, target) is not Fix64 projected || !World.HasAmmunition(squad))
            return (null, null);

        Fix64 from = World.RangedReachAt(squad, current) ?? projected;
        UnitTraits traits = World.UnitTypeOf(squad).Traits;
        int currentExposure = Percent(Battlefield.CoverFactor(Ground.Open, current, traits));
        int targetExposure = Percent(Battlefield.CoverFactor(Ground.Open, target, traits));
        string? reach = from == projected ? null : Loc.F("사거리 {0}칸 → {1}칸", ReachText(from), ReachText(projected));
        string? cover = currentExposure == targetExposure ? null
            : Loc.F("평지 사격에서 받는 명중 배율 {0}% → {1}%", currentExposure, targetExposure);
        return (reach, cover);
    }

    private void DrawBlockedMarchSquads(IReadOnlySet<int> blocked, float unit)
    {
        Rect2 view = BattleRenderBounds();
        int shown = 0;
        foreach (int id in blocked)
        {
            Squad squad = World.Squads[id];
            Vector2 at = PresentedBattleFoot(ToPixels(squad.Anchor));
            if (!squad.IsFighting || !view.HasPoint(at))
            {
                continue;
            }

            DrawSetTransform(at, _viewYawRadians, Vector2.One * unit);
            Vector2 centre = new(0, -15f);
            Color ink = UiPalette.Vermilion.Lightened(0.40f);
            DrawCircle(centre, 6f, RouteOutline);
            DrawLine(centre + new Vector2(-2.5f, -2.5f), centre + new Vector2(2.5f, 2.5f), ink, 1.5f, antialiased: true);
            DrawLine(centre + new Vector2(-2.5f, 2.5f), centre + new Vector2(2.5f, -2.5f), ink, 1.5f, antialiased: true);
            DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
            if (++shown >= MaxBlockedMarchMarks)
            {
                break;
            }
        }
    }

    private void DrawCliffPreview(Vector2 reachable, float unit)
    {
        Vector2 separation = _marchPreviewCursor - reachable;
        if (separation.Length() > 17f * unit)
        {
            Vector2 direction = separation.Normalized();
            DrawDashedLine(reachable + direction * (7f * unit), _marchPreviewCursor - direction * (7f * unit),
                new Color(EnemyHover, 0.62f), unit, 4f * unit);
        }
        DrawBlockedMarchTarget(_marchPreviewCursor, Loc.T("절벽 가장자리에서 멈춤"), unit);
    }

    private Vector2? DrawMarchTrail(List<FixVec2> route, MarchSource? source, Color ink, float unit)
    {
        if (source is not { } start)
        {
            return null;
        }

        Vector2 from = PresentedBattleFoot(ToPixels(start.Anchor));
        foreach (FixVec2 waypoint in route)
        {
            Vector2 to = PresentedBattleFoot(ToPixels(waypoint));
            DrawDashedLine(from, to, RouteOutline, 4f * unit, 9f * unit);
            DrawDashedLine(from, to, ink, 1.8f * unit, 9f * unit);
            from = to;
        }
        return from;
    }

    private void DrawMarchEndpoint(Vector2 at, Color ink, float unit)
    {
        DrawCircle(at, 6f * unit, RouteOutline, filled: false, width: 3f * unit);
        DrawCircle(at, 6f * unit, ink, filled: false, width: 1.2f * unit);
    }

    private void DrawMarchMobility(MarchSource source, string label, Color ink, float unit) =>
        DrawMarchTag(PresentedBattleFoot(ToPixels(source.Anchor)), label, ink, unit, -21f);
}
