using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle.Ai;

public sealed partial class BattleAi
{
    private const int HeldEngineReviewInterval = 8 * SimClock.BattleTicksPerSecond;
    private const int BastionReviewTick = 24 * SimClock.BattleTicksPerSecond;
    private const int EnginePullbackRegroupTicks = 6 * SimClock.BattleTicksPerSecond;
    private const int EngineRedeployReviewTicks = 4 * SimClock.BattleTicksPerSecond;
    private const int ImminentBreachTicks = 2 * SimClock.BattleTicksPerSecond;
    private static readonly Fix64 EngineCommitDistanceSquared = Fix64.FromInt(20 * 20);
    private readonly List<FixVec2> _engineRoute = new();
    private readonly List<int> _engineDockRows = new();
    private readonly EngineRouteThreats _engineRouteThreats = new();
    private readonly List<int> _plannedTowerRows = new();
    private bool _plannedAssaultEngines;
    private readonly Dictionary<int, EquipmentRecovery> _equipmentRecovery = new();

    private readonly record struct EquipmentRecovery(int? RedeployAfter = null, bool Redeployed = false);

    private bool AwaitingEquipmentRedeployment(SiegeEngine engine) =>
        _equipmentRecovery.TryGetValue(engine.Id, out EquipmentRecovery recovery) && !recovery.Redeployed;

    private void PlanSiegeEquipment(BattleWorld world, int tick, List<SimCommand> commands, IReadOnlySet<int>? manualEngines)
    {
        if (world.Engines.Count == 0)
        {
            return;
        }

        _engineRouteThreats.Observe(world);
        _plannedTowerRows.Clear();
        PlanEquipmentRecovery(world, tick, commands, manualEngines);
        PlanAssaultEngines(world, tick, commands, manualEngines);
    }

    private void PlanEquipmentRecovery(BattleWorld world, int tick, List<SimCommand> commands, IReadOnlySet<int>? manualEngines)
    {
        foreach (SiegeEngine engine in world.Engines)
        {
            if (!engine.Stands || engine.Kind == SiegeEngineKind.Ladder || manualEngines?.Contains(engine.Id) == true)
            {
                continue;
            }

            if (_equipmentRecovery.TryGetValue(engine.Id, out EquipmentRecovery recovery))
            {
                if (recovery.Redeployed || engine.State != SiegeEngineState.Withdrawn
                    || (engine.Kind == SiegeEngineKind.Ram && !world.GateStands))
                {
                    continue;
                }

                if (recovery.RedeployAfter is not int reviewTick)
                {
                    _equipmentRecovery[engine.Id] = recovery with { RedeployAfter = tick + EnginePullbackRegroupTicks };
                }
                else if (tick >= reviewTick)
                {
                    if (FindSafeEngineApproach(world, engine) is int row)
                    {
                        if (engine.Kind == SiegeEngineKind.Tower)
                        {
                            _plannedTowerRows.Add(row);
                        }

                        _equipmentRecovery[engine.Id] = recovery with { Redeployed = true };
                        commands.Add(EquipmentOrder(engine, tick, SiegeEngineOrderKind.Deploy, row));
                    }
                    else
                    {
                        _equipmentRecovery[engine.Id] = recovery with { RedeployAfter = tick + EngineRedeployReviewTicks };
                    }
                }

                continue;
            }

            if (engine.HasReleasedApproach)
            {
                continue;
            }

            int stationaryDamage = world.IncomingEngineArrowDamage(engine);
            bool lethalVolley = stationaryDamage >= engine.Hp;
            bool sustainedFire = engine.Hp * 4 <= SiegeRules.MaxHp(engine.Kind) && _engineRouteThreats.Covers(engine.Position);
            if ((!lethalVolley && !sustainedFire) || !world.CanWithdrawEngine(engine)
                || (engine.Kind == SiegeEngineKind.Tower && world.TowerCrossingOccupants(engine) > 0))
            {
                continue;
            }

            if (engine.Kind == SiegeEngineKind.Ram && world.PreviewRamBreachTicks(engine) is int breach
                && breach <= ImminentBreachTicks && world.IncomingEngineArrowDamage(engine, breach) < engine.Hp)
            {
                continue;
            }

            if (world.PreviewEngineWithdrawalArrowDamage(engine) is not int retreatDamage || retreatDamage >= engine.Hp
                || !world.PreviewEngineWithdrawal(engine, _engineRoute, out _) || _engineRoute.Count == 0
                || _engineRouteThreats.Covers(_engineRoute[^1]))
            {
                continue;
            }

            _equipmentRecovery.Add(engine.Id, new EquipmentRecovery());
            commands.Add(EquipmentOrder(engine, tick, SiegeEngineOrderKind.Withdraw));
        }
    }

    private int? FindSafeEngineApproach(BattleWorld world, SiegeEngine engine)
    {
        int center = world.GateCentre.Y.FloorToInt();
        int radius = engine.Kind == SiegeEngineKind.Ram ? 7 : 42;
        int stride = engine.Kind == SiegeEngineKind.Ram ? 1 : 3;
        world.CollectEngineDockRows(engine, center - radius, center + radius, stride, _engineDockRows, _plannedTowerRows);
        int? bestRow = null;
        Fix64 bestCost = Fix64.MaxValue;
        foreach (int row in _engineDockRows)
        {
            if (!world.PreviewEngineTravel(engine, row, _engineRoute, out Fix64 travel)
                || _engineRoute.Count == 0 || _engineRouteThreats.ExposureScore(engine.Position, _engineRoute) > Fix64.Zero)
            {
                continue;
            }

            int guards = engine.Kind == SiegeEngineKind.Tower ? EngineRouteThreats.TowerLandingGuards(world, row)
                : SectorStrength(world, 1, row, 10);
            Fix64 infantryDistance = engine.Kind == SiegeEngineKind.Tower ? TowerInfantryDistance(world, row) : Fix64.Zero;
            Fix64 cost = _engineRouteThreats.ApproachCost(world, engine, row, travel, _engineRoute)
                + Fix64.FromInt(guards / 3) + infantryDistance / 2;
            if (cost < bestCost)
            {
                bestRow = row;
                bestCost = cost;
            }
        }

        return bestRow;
    }

    private SiegeEngineOrderCommand EquipmentOrder(SiegeEngine engine, int tick, SiegeEngineOrderKind order, int row = -1) =>
        new()
        {
            Tick = tick,
            PlayerId = _playerId,
            Sequence = _sequence++,
            EngineId = engine.Id,
            Order = order,
            Row = row,
        };

    private void PlanAssaultEngines(BattleWorld world, int tick, List<SimCommand> commands, IReadOnlySet<int>? manualEngines)
    {
        bool initial = !_plannedAssaultEngines;
        bool reviewHeld = !initial && tick > 0 && tick % HeldEngineReviewInterval == 0;
        bool reviewMoving = !initial && tick == BastionReviewTick;
        if (!initial && !reviewHeld && !reviewMoving)
        {
            return;
        }

        _plannedAssaultEngines = true;
        foreach (SiegeEngine engine in world.Engines)
        {
            if (manualEngines?.Contains(engine.Id) == true)
                continue;

            if (_equipmentRecovery.ContainsKey(engine.Id) || engine.Kind == SiegeEngineKind.Ladder
                || engine.State is not (SiegeEngineState.Moving or SiegeEngineState.Holding))
            {
                continue;
            }

            // A tower already at its landing is not waiting to start an approach.
            bool held = reviewHeld && engine.State == SiegeEngineState.Holding && engine.Position != engine.Dock;
            bool moving = reviewMoving && engine.Kind == SiegeEngineKind.Tower && engine.State == SiegeEngineState.Moving
                && FixVec2.DistanceSquared(engine.Position, engine.Dock) > EngineCommitDistanceSquared;
            if (!initial && !held && !moving)
            {
                continue;
            }

            int original = engine.Dock.Y.FloorToInt();
            int bestRow = original;
            Fix64 bestCost = Fix64.MaxValue;
            int radius = engine.Kind == SiegeEngineKind.Ram ? 5 : 24;
            int step = engine.Kind == SiegeEngineKind.Ram ? 1 : 3;
            // Keep a moving tower on its assigned route while the way is clear.
            if (moving && world.PreviewEngineTravel(engine, original, _engineRoute, out _)
                && _engineRouteThreats.ExposureScore(engine.Position, _engineRoute) == Fix64.Zero)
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
                int diversion = row == original ? 0 : moving ? 7 : 3;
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
                commands.Add(EquipmentOrder(engine, tick, SiegeEngineOrderKind.Deploy, bestRow));
            }
        }
    }

    private int? EstimateRamBreach(BattleWorld world, SiegeEngine ram)
    {
        if (ram.State == SiegeEngineState.Docked)
        {
            int? breach = world.PreviewRamBreachTicks(ram);
            // Projectiles resolve before engines on the same tick as a possible gate blow.
            return breach is int ticks && world.IncomingEngineArrowDamage(ram, ticks) < ram.Hp ? breach : null;
        }

        if (world.IsEngineContested(ram))
        {
            return null;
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
