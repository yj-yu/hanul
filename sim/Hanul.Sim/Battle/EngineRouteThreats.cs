using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

/// <summary>Visible bastion fire covering an approaching siege engine.</summary>
public sealed class EngineRouteThreats
{
    private readonly List<BastionThreat> _bastions = new();

    public readonly record struct Span(FixVec2 From, FixVec2 To);

    private readonly record struct BastionThreat(FixVec2 Position, Fix64 RangeSquared, int Archers);

    public bool HasThreats => _bastions.Count > 0;

    public void Observe(BattleWorld world)
    {
        _bastions.Clear();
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
            _bastions.Add(new BastionThreat(squad.Anchor, range * range, Math.Min(squad.Alive, 60)));
        }
    }

    public bool Covers(FixVec2 point) =>
        _bastions.Any(threat => FixVec2.DistanceSquared(point, threat.Position) <= threat.RangeSquared);

    public Fix64 ExposureScore(FixVec2 from, IReadOnlyList<FixVec2> route) => Analyze(from, route, spans: null);

    private Fix64 TravelCost(FixVec2 from, IReadOnlyList<FixVec2> route)
    {
        Fix64 cost = route.Count == 0 ? DockExposure(from) : ExposureScore(from, route);
        foreach (FixVec2 to in route)
        {
            cost += FixVec2.Distance(from, to);
            from = to;
        }

        return cost;
    }

    /// <summary>Picks a reachable dock by travel distance and visible bastion fire, preferring the current dock on a tie.</summary>
    public int RecommendDock(BattleWorld world, SiegeEngine engine, IReadOnlyList<int> rows)
    {
        Observe(world);
        var route = new List<FixVec2>();
        int current = engine.Dock.Y.FloorToInt();
        int best = -1;
        Fix64 bestCost = Fix64.MaxValue;
        foreach (int row in rows)
        {
            if (!world.PreviewEngineRoute(engine, row, route))
            {
                continue;
            }

            Fix64 cost = TravelCost(engine.Position, route);
            if (cost < bestCost || (cost == bestCost && row == current))
            {
                bestCost = cost;
                best = row;
            }
        }

        return best;
    }

    public void CollectExposedSpans(FixVec2 from, IReadOnlyList<FixVec2> route, List<Span> spans)
    {
        spans.Clear();
        Analyze(from, route, spans);
    }

    private Fix64 Analyze(FixVec2 from, IReadOnlyList<FixVec2> route, List<Span>? spans)
    {
        if (_bastions.Count == 0 || route.Count == 0)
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
            foreach (BastionThreat threat in _bastions)
            {
                FixVec2 relative = threat.Position - from;
                Fix64 along = FixVec2.Dot(relative, heading);
                Fix64 depthSquared = threat.RangeSquared - (relative - heading * along).LengthSquared;
                if (depthSquared <= Fix64.Zero)
                {
                    continue;
                }

                Fix64 halfChord = Fix64.Sqrt(depthSquared);
                Fix64 start = Fix64.Max(Fix64.Zero, along - halfChord);
                Fix64 end = Fix64.Min(length, along + halfChord);
                if (end > start)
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
        foreach (BastionThreat threat in _bastions)
        {
            if (FixVec2.DistanceSquared(dock, threat.Position) <= threat.RangeSquared)
            {
                exposure += Fix64.FromFraction(threat.Archers, 4);
            }
        }

        return exposure;
    }
}
