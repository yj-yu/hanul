using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle.Ai;

public sealed partial class BattleAi
{
    private const int EngineRecoveryTick = 8 * SimClock.BattleTicksPerSecond;
    private readonly List<FixVec2> _engineRoute = new();
    private readonly List<int> _plannedTowerRows = new();
    private bool _plannedAssaultEngines;

    private void PlanAssaultEngines(BattleWorld world, int tick, List<SimCommand> commands)
    {
        if (_plannedAssaultEngines && tick != EngineRecoveryTick)
        {
            return;
        }

        bool recovering = _plannedAssaultEngines;
        _plannedAssaultEngines = true;
        _plannedTowerRows.Clear();
        foreach (SiegeEngine engine in world.Engines)
        {
            if (engine.State is not (SiegeEngineState.Moving or SiegeEngineState.Holding)
                || engine.Kind == SiegeEngineKind.Ladder || (recovering && engine.State != SiegeEngineState.Holding))
            {
                continue;
            }

            int original = engine.Dock.Y.FloorToInt();
            int bestRow = original;
            Fix64 bestCost = Fix64.MaxValue;
            int radius = engine.Kind == SiegeEngineKind.Ram ? 5 : 24;
            int step = engine.Kind == SiegeEngineKind.Ram ? 1 : 3;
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
                Fix64 cost = march + Fix64.FromInt(guards / 3 + (row == original ? 0 : 3)) + support / 2;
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
