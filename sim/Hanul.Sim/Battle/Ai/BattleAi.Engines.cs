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
    private readonly List<int> _engineDockRows = new();
    private readonly EngineRouteThreats _engineRouteThreats = new();
    private readonly List<int> _plannedTowerRows = new();
    private bool _plannedAssaultEngines;

    private void PlanAssaultEngines(BattleWorld world, int tick, List<SimCommand> commands)
    {
        bool recovering = _plannedAssaultEngines && tick == EngineRecoveryTick;
        bool reviewing = _plannedAssaultEngines && tick == BastionReviewTick;
        if ((_plannedAssaultEngines && !recovering && !reviewing) || world.Engines.Count == 0)
        {
            return;
        }

        _plannedAssaultEngines = true;
        _engineRouteThreats.Observe(world);
        if (reviewing && !_engineRouteThreats.HasThreats)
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
            if (reviewing && (!world.PreviewEngineTravel(engine, original, _engineRoute, out _)
                || _engineRouteThreats.ExposureScore(engine.Position, _engineRoute) == Fix64.Zero))
            {
                continue;
            }
            world.CollectEngineDockRows(engine, original - radius, original + radius, step, _engineDockRows, _plannedTowerRows);
            if (_engineDockRows.Count == 0 && engine.Kind == SiegeEngineKind.Tower && engine.State == SiegeEngineState.Holding)
            {
                int gate = world.GateCentre.Y.FloorToInt();
                world.CollectEngineDockRows(engine, gate - 42, gate + 42, step, _engineDockRows, _plannedTowerRows);
            }

            foreach (int row in _engineDockRows)
            {
                if (!world.PreviewEngineTravel(engine, row, _engineRoute, out Fix64 travelSeconds))
                {
                    continue;
                }

                int guards = engine.Kind == SiegeEngineKind.Tower ? EngineRouteThreats.TowerLandingGuards(world, row)
                    : SectorStrength(world, 1, row, 10);
                Fix64 support = engine.Kind == SiegeEngineKind.Tower ? TowerInfantryDistance(world, row) : Fix64.Zero;
                int diversion = row == original ? 0 : reviewing ? 7 : 3;
                Fix64 approach = _engineRouteThreats.ApproachCost(world, engine, row, travelSeconds, _engineRoute);
                Fix64 cost = approach + Fix64.FromInt(guards / 3 + diversion) + support / 2;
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

    private int? EstimateAssaultRamBreach(BattleWorld world)
    {
        SiegeEngine? ram = world.Engines.FirstOrDefault(engine => engine.Kind == SiegeEngineKind.Ram
            && engine.State is SiegeEngineState.Moving or SiegeEngineState.Docked);
        if (ram is null || world.IsEngineContested(ram) || world.IncomingArrowsCanDestroy(ram))
        {
            return null;
        }

        if (ram.State == SiegeEngineState.Docked)
        {
            return world.PreviewRamBreachTicks(ram);
        }

        if (!world.PreviewEngineTravel(ram, ram.Dock.Y.FloorToInt(), _engineRoute, out Fix64 seconds))
        {
            return null;
        }

        int approachTicks = Fix64.Ceiling(seconds * SimClock.BattleTicksPerSecond).FloorToInt();
        return world.PreviewRamBreachTicks(ram, approachTicks);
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
