using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle.Ai;

public sealed partial class BattleAi
{
    private const int EngineRecoveryTick = 8 * SimClock.BattleTicksPerSecond;
    private const int BastionReviewTick = 24 * SimClock.BattleTicksPerSecond;
    private static readonly Fix64 EngineCommitDistanceSquared = Fix64.FromInt(20 * 20);
    private readonly List<FixVec2> _engineRoute = new();
    private readonly List<BastionThreat> _bastionThreats = new();
    private readonly List<int> _plannedTowerRows = new();
    private bool _plannedAssaultEngines;

    private readonly record struct BastionThreat(FixVec2 Position, Fix64 RangeSquared, int Archers);

    private void PlanAssaultEngines(BattleWorld world, int tick, List<SimCommand> commands)
    {
        bool recovering = _plannedAssaultEngines && tick == EngineRecoveryTick;
        bool reviewing = _plannedAssaultEngines && tick == BastionReviewTick;
        if ((_plannedAssaultEngines && !recovering && !reviewing) || world.Engines.Count == 0)
        {
            return;
        }

        _plannedAssaultEngines = true;
        ObserveBastionThreats(world);
        if (reviewing && _bastionThreats.Count == 0)
        {
            return;
        }

        _plannedTowerRows.Clear();
        foreach (SiegeEngine engine in world.Engines)
        {
            if (engine.State is not (SiegeEngineState.Moving or SiegeEngineState.Holding)
                || engine.Kind == SiegeEngineKind.Ladder || (recovering && engine.State != SiegeEngineState.Holding)
                || (reviewing && (engine.Kind != SiegeEngineKind.Tower || engine.State != SiegeEngineState.Moving
                    || FixVec2.DistanceSquared(engine.Position, engine.Dock) <= EngineCommitDistanceSquared)))
            {
                continue;
            }

            int original = engine.Dock.Y.FloorToInt();
            int bestRow = original;
            Fix64 bestCost = Fix64.MaxValue;
            int radius = engine.Kind == SiegeEngineKind.Ram ? 5 : 24;
            int step = engine.Kind == SiegeEngineKind.Ram ? 1 : 3;
            // Once the crews are on the move, only divert a tower whose current lane is under fire.
            if (reviewing && (!world.PreviewEngineRoute(engine, original, _engineRoute)
                || BastionExposure(engine.Position) == Fix64.Zero))
            {
                continue;
            }
            for (int offset = -radius; offset <= radius; offset += step)
            {
                int row = original + offset;
                if ((engine.Kind == SiegeEngineKind.Tower && _plannedTowerRows.Any(prior => Math.Abs(prior - row) <= 2 * SiegeRules.TowerReach))
                    || !world.PreviewEngineRoute(engine, row, _engineRoute))
                {
                    continue;
                }

                FixVec2 from = engine.Position;
                Fix64 march = Fix64.Zero;
                foreach (FixVec2 waypoint in _engineRoute)
                {
                    march += FixVec2.Distance(from, waypoint);
                    from = waypoint;
                }

                int guards = SectorStrength(world, 1, row, 10);
                Fix64 support = engine.Kind == SiegeEngineKind.Tower ? TowerInfantryDistance(world, row) : Fix64.Zero;
                int diversion = row == original ? 0 : reviewing ? 7 : 3;
                Fix64 cost = march + Fix64.FromInt(guards / 3 + diversion) + support / 2 + BastionExposure(engine.Position);
                if (cost < bestCost)
                {
                    bestRow = row;
                    bestCost = cost;
                }
            }

            if (bestCost == Fix64.MaxValue)
            {
                continue;
            }

            if (engine.Kind == SiegeEngineKind.Tower)
            {
                _plannedTowerRows.Add(bestRow);
            }

            if (bestRow != original || engine.State == SiegeEngineState.Holding)
            {
                commands.Add(new SiegeEngineOrderCommand
                {
                    Tick = tick,
                    PlayerId = _playerId,
                    Sequence = _sequence++,
                    EngineId = engine.Id,
                    Order = SiegeEngineOrderKind.Deploy,
                    Row = bestRow,
                });
            }
        }
    }

    private void ObserveBastionThreats(BattleWorld world)
    {
        _bastionThreats.Clear();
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
            _bastionThreats.Add(new BastionThreat(squad.Anchor, range * range, Math.Min(squad.Alive, 60)));
        }
    }

    private Fix64 BastionExposure(FixVec2 from)
    {
        if (_bastionThreats.Count == 0 || _engineRoute.Count == 0)
        {
            return Fix64.Zero;
        }

        Fix64 exposure = Fix64.Zero;
        foreach (FixVec2 to in _engineRoute)
        {
            FixVec2 delta = to - from;
            Fix64 length = delta.Length;
            if (length == Fix64.Zero)
            {
                from = to;
                continue;
            }

            FixVec2 heading = delta / length;
            foreach (BastionThreat threat in _bastionThreats)
            {
                FixVec2 relative = threat.Position - from;
                Fix64 along = FixVec2.Dot(relative, heading);
                Fix64 depthSquared = threat.RangeSquared - (relative - heading * along).LengthSquared;
                if (depthSquared > Fix64.Zero)
                {
                    Fix64 halfChord = Fix64.Sqrt(depthSquared);
                    Fix64 crossing = Fix64.Min(length, along + halfChord) - Fix64.Max(Fix64.Zero, along - halfChord);
                    exposure += Fix64.Max(Fix64.Zero, crossing) * threat.Archers / 24;
                }
            }

            from = to;
        }

        foreach (BastionThreat threat in _bastionThreats)
        {
            if (FixVec2.DistanceSquared(from, threat.Position) <= threat.RangeSquared)
            {
                exposure += Fix64.FromFraction(threat.Archers, 4);
            }
        }

        return exposure;
    }

    private static Fix64 TowerInfantryDistance(BattleWorld world, int row)
    {
        Fix64 closest = Fix64.FromInt(40);
        foreach (Squad squad in world.Squads)
        {
            if (squad.Side != 0 || !squad.IsFighting || world.InsideWalls(squad.Anchor))
            {
                continue;
            }

            UnitType unit = world.UnitTypeOf(squad);
            if (!unit.Stats.IsRanged && (unit.Traits & (UnitTraits.Mounted | UnitTraits.Giant | UnitTraits.Elephant)) == 0)
            {
                closest = Fix64.Min(closest, Fix64.Abs(squad.Anchor.Y - Fix64.FromInt(row)));
            }
        }

        return closest;
    }
}
