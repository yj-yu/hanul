using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

/// <summary>Visible ranged threats along siege approaches, sorties, and formation marches.</summary>
public sealed class EngineRouteThreats
{
    private readonly List<ArcherThreat> _archers = new();
    private readonly List<(Fix64 Start, Fix64 End)> _marchIntervals = new();

    public readonly record struct Span(FixVec2 From, FixVec2 To);

    private readonly record struct ArcherThreat(FixVec2 Position, Fix64 RangeSquared, int Archers);

    public bool HasThreats => _archers.Count > 0;

    public void Observe(BattleWorld world)
    {
        _archers.Clear();
        foreach (Squad squad in world.Squads)
        {
            if (squad.Side != 1 || !squad.IsFighting || squad.Hidden || squad.BlindTicks > 0 || !world.IsBastionTile(squad.Anchor))
            {
                continue;
            }

            var unit = world.UnitTypeOf(squad);
            if (!unit.Stats.IsRanged || !world.HasAmmunition(squad))
            {
                continue;
            }

            Fix64 range = unit.Stats.Range * Battlefield.RangeFactor(Ground.Wall)
                * WeatherRules.RangeFactor(world.Weather) * SiegeRules.BastionEngineRange;
            _archers.Add(new ArcherThreat(squad.Anchor, range * range, Math.Min(squad.Alive, 60)));
        }
    }

    /// <summary>Observe visible attackers that can fire at a sortie outside the walls.</summary>
    public void ObserveSortieArchers(BattleWorld world)
    {
        _archers.Clear();
        foreach (Squad squad in world.Squads)
        {
            if (squad.Side != 0 || !squad.IsFighting || squad.Hidden || squad.BlindTicks > 0
                || !world.OutsideSiegeWall(squad.Anchor))
            {
                continue;
            }

            var unit = world.UnitTypeOf(squad);
            if (!unit.Stats.IsRanged || !world.HasAmmunition(squad))
            {
                continue;
            }

            Fix64 range = unit.Stats.Range * Battlefield.RangeFactor(world.GroundAt(squad.Anchor))
                * WeatherRules.RangeFactor(world.Weather);
            _archers.Add(new ArcherThreat(squad.Anchor, range * range, Math.Min(squad.Alive, 60)));
        }
    }

    /// <summary>Observe enemy formations able to shoot at soldiers along a march.</summary>
    public void ObserveMarchArchers(BattleWorld world, int marchingSide)
    {
        _archers.Clear();
        foreach (Squad squad in world.Squads)
        {
            if (squad.Side != marchingSide && world.ObservedArcherRange(squad) is Fix64 reach)
                _archers.Add(new ArcherThreat(squad.Anchor, reach * reach, Math.Min(squad.Alive, 60)));
        }
    }

    public bool Covers(FixVec2 point) =>
        _archers.Any(threat => FixVec2.DistanceSquared(point, threat.Position) <= threat.RangeSquared);

    public Fix64 ExposureScore(FixVec2 from, IReadOnlyList<FixVec2> route) => Analyze(from, route, spans: null);

    internal Fix64 ApproachCost(BattleWorld world, SiegeEngine engine, int row, Fix64 travelSeconds, IReadOnlyList<FixVec2> route)
    {
        Fix64 exposure = route.Count == 0 ? DockExposure(engine.Position) : ExposureScore(engine.Position, route);
        Fix64 openGroundPace = SiegeRules.SpeedPerTick * SimClock.BattleTicksPerSecond;
        Fix64 cost = travelSeconds * openGroundPace + exposure;
        if (engine.Kind == SiegeEngineKind.Tower)
        {
            // Express the wall crossing as equivalent open-ground distance for the infantry behind the tower.
            int thickness = world.WallInsideX(row) - world.WallFaceX(row);
            cost += Fix64.FromInt(thickness) / SiegeRules.TowerWallPace(engine.BridgeDamaged);
        }

        return cost;
    }

    /// <summary>Picks a reachable dock using travel, visible threats and the selected assault squads.</summary>
    public int RecommendDock(BattleWorld world, SiegeEngine engine, IReadOnlyList<int> rows, IReadOnlyList<Squad>? assaultSquads = null)
    {
        Observe(world);
        var route = new List<FixVec2>();
        int current = engine.Dock.Y.FloorToInt();
        int best = -1;
        Fix64 bestCost = Fix64.MaxValue;
        foreach (int row in rows)
        {
            if (!world.PreviewEngineTravel(engine, row, route, out Fix64 travelSeconds))
            {
                continue;
            }

            Fix64 cost = ApproachCost(world, engine, row, travelSeconds, route);
            if (engine.Kind == SiegeEngineKind.Tower)
            {
                cost += Fix64.FromInt(Math.Min(90, TowerLandingGuards(world, row))) / 3;
                if (assaultSquads is { Count: > 0 })
                {
                    Fix64 lateralApproach = Fix64.Zero;
                    foreach (Squad squad in assaultSquads)
                    {
                        lateralApproach += Fix64.Min(Fix64.FromInt(40), Fix64.Abs(squad.Anchor.Y - Fix64.FromInt(row)));
                    }

                    cost += lateralApproach / (2 * assaultSquads.Count);
                }
            }

            if (cost < bestCost || (cost == bestCost && row == current))
            {
                bestCost = cost;
                best = row;
            }
        }

        return best;
    }

    /// <summary>Visible defenders close enough to contest the tower's landing.</summary>
    public static int TowerLandingGuards(BattleWorld world, int row)
    {
        FixVec2 entry = new(world.GateCentre.X, Fix64.FromInt(row));
        int guards = 0;
        foreach (Squad squad in world.Squads)
        {
            if (squad.Side == 1 && squad.IsFighting && !squad.Hidden
                && FixVec2.DistanceSquared(squad.Anchor, entry) <= Fix64.FromInt(10 * 10))
            {
                guards += squad.Alive;
            }
        }

        return guards;
    }

    public void CollectExposedSpans(FixVec2 from, IReadOnlyList<FixVec2> route, List<Span> spans)
    {
        spans.Clear();
        Analyze(from, route, spans);
    }

    /// <summary>Mark each part of the march under fire once, including where several ranges overlap.</summary>
    public Fix64 CollectMarchExposedSpans(FixVec2 from, IReadOnlyList<FixVec2> route, List<Span> spans)
    {
        spans.Clear();
        if (_archers.Count == 0)
            return Fix64.Zero;

        Fix64 exposed = Fix64.Zero;
        foreach (FixVec2 to in route)
        {
            FixVec2 delta = to - from;
            Fix64 length = delta.Length;
            if (length != Fix64.Zero)
                exposed += CollectMarchLeg(from, delta / length, length, spans);
            from = to;
        }

        return exposed;
    }

    private Fix64 CollectMarchLeg(FixVec2 from, FixVec2 heading, Fix64 length, List<Span> spans)
    {
        _marchIntervals.Clear();
        foreach (ArcherThreat threat in _archers)
        {
            FixVec2 relative = threat.Position - from;
            Fix64 along = FixVec2.Dot(relative, heading);
            Fix64 lateralSquared = (relative - heading * along).LengthSquared;
            if (!ClipShotCircle(along, lateralSquared, threat.RangeSquared, length, out var start, out var end))
                continue;

            if (ClipShotCircle(along, lateralSquared, BattleWorld.PointBlankSquared, length, out var nearStart, out var nearEnd))
            {
                if (start < nearStart)
                    _marchIntervals.Add((start, Fix64.Min(end, nearStart)));
                if (end > nearEnd)
                    _marchIntervals.Add((Fix64.Max(start, nearEnd), end));
            }
            else
            {
                _marchIntervals.Add((start, end));
            }
        }

        if (_marchIntervals.Count == 0)
            return Fix64.Zero;

        _marchIntervals.Sort();
        var (open, close) = _marchIntervals[0];
        Fix64 exposed = Fix64.Zero;
        for (int i = 1; i < _marchIntervals.Count; i++)
        {
            var (start, end) = _marchIntervals[i];
            if (start <= close)
            {
                close = Fix64.Max(close, end);
                continue;
            }

            spans.Add(new Span(from + heading * open, from + heading * close));
            exposed += close - open;
            (open, close) = (start, end);
        }

        spans.Add(new Span(from + heading * open, from + heading * close));
        return exposed + close - open;
    }

    private static bool ClipShotCircle(Fix64 along, Fix64 lateralSquared, Fix64 radiusSquared, Fix64 length,
        out Fix64 start, out Fix64 end)
    {
        Fix64 depthSquared = radiusSquared - lateralSquared;
        if (depthSquared <= Fix64.Zero)
        {
            start = end = Fix64.Zero;
            return false;
        }

        Fix64 halfChord = Fix64.Sqrt(depthSquared);
        start = Fix64.Max(Fix64.Zero, along - halfChord);
        end = Fix64.Min(length, along + halfChord);
        return end > start;
    }

    private Fix64 Analyze(FixVec2 from, IReadOnlyList<FixVec2> route, List<Span>? spans)
    {
        if (_archers.Count == 0 || route.Count == 0)
        {
            return Fix64.Zero;
        }

        Fix64 exposure = Fix64.Zero;
        foreach (FixVec2 to in route)
        {
            FixVec2 delta = to - from;
            Fix64 length = delta.Length;
            if (length == Fix64.Zero)
            {
                from = to;
                continue;
            }

            FixVec2 heading = delta / length;
            foreach (ArcherThreat threat in _archers)
            {
                FixVec2 relative = threat.Position - from;
                Fix64 along = FixVec2.Dot(relative, heading);
                Fix64 lateralSquared = (relative - heading * along).LengthSquared;
                if (ClipShotCircle(along, lateralSquared, threat.RangeSquared, length, out var start, out var end))
                {
                    exposure += (end - start) * threat.Archers / 24;
                    spans?.Add(new Span(from + heading * start, from + heading * end));
                }
            }

            from = to;
        }

        return exposure + DockExposure(from);
    }

    private Fix64 DockExposure(FixVec2 dock)
    {
        Fix64 exposure = Fix64.Zero;
        foreach (ArcherThreat threat in _archers)
        {
            if (FixVec2.DistanceSquared(dock, threat.Position) <= threat.RangeSquared)
            {
                exposure += Fix64.FromFraction(threat.Archers, 4);
            }
        }

        return exposure;
    }
}
