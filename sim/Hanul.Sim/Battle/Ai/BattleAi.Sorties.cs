using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle.Ai;

public sealed partial class BattleAi
{
    private const int EquipmentSortieTicks = 36 * SimClock.BattleTicksPerSecond;
    private const int EquipmentRegroupTicks = 16 * SimClock.BattleTicksPerSecond;
    private static readonly Fix64 MaximumSortieMarch = Fix64.FromInt(32);
    private static readonly Fix64 ArcherCoveragePenalty = Fix64.FromInt(7);
    private static readonly Fix64 SortieRecallMorale = Fix64.FromInt(42);
    private enum SortieAttempt { First, RetryAllowed, Final }

    private readonly Dictionary<int, SortieAttempt> _sortieAttempts = new();
    private readonly EngineRouteThreats _sortieRouteThreats = new();
    private readonly List<FixVec2> _sortieRoute = new();
    private int _equipmentSortieTick = -1;
    private int _equipmentReadyTick;
    private int _equipmentSortieStrength;

    private bool TryEquipmentSortie(BattleWorld world, Squad squad, Squad? intruder, int tick, out SimCommand? order)
    {
        order = null;
        if (world.IsSortieReturning(squad))
        {
            return true;
        }

        if (world.CanRecallSortie(squad) && world.EngineById(squad.TargetSquadId) is { } target)
        {
            int? exit = squad.SortiePassageRow ?? world.SortieExitRow(world.UnitTypeOf(squad), squad.TargetPosition, target);
            bool enemyInterference = intruder is not null
                || world.AssessSortieThreat(target, exit, includeDock: false).EnemyStrength >= squad.Alive;
            if (enemyInterference || squad.Morale < SortieRecallMorale || squad.Alive * 10 <= _equipmentSortieStrength * 7
                || tick - _equipmentSortieTick >= EquipmentSortieTicks)
            {
                if (enemyInterference && _sortieAttempts.TryGetValue(target.Id, out SortieAttempt attempt) && attempt == SortieAttempt.First)
                {
                    _sortieAttempts[target.Id] = SortieAttempt.RetryAllowed;
                }

                order = FieldCommand(squad, SquadOrderKind.RecallSortie, tick);
            }

            return true;
        }

        if (_equipmentSortieTick >= 0)
        {
            _equipmentSortieTick = -1;
            _equipmentReadyTick = tick + EquipmentRegroupTicks;
        }

        if (tick < _equipmentReadyTick || intruder is not null || !world.GateStands || world.PosternRows.Count == 0
            || squad.Morale < ReadyMorale || squad.Alive * 4 < squad.SoldierCount * 3 || !world.InsideWalls(squad.Anchor))
        {
            return false;
        }

        SiegeEngine? ram = world.GateRamThreat();
        SiegeEngine? best = null;
        int bestExit = -1;
        Fix64 bestCost = Fix64.MaxValue;
        bool observedArchers = false;
        foreach (SiegeEngine engine in world.Engines)
        {
            bool retry = _sortieAttempts.TryGetValue(engine.Id, out SortieAttempt attempt);
            if ((retry && attempt != SortieAttempt.RetryAllowed) || (engine != ram && !world.TowerThreatensWall(engine))
                || world.IncomingArrowsCanDestroy(engine))
            {
                continue;
            }

            Fix64 archerCoverage = HasImmediateArcherCoverage(world, engine) ? ArcherCoveragePenalty : Fix64.Zero;
            foreach (int exit in world.PosternRows)
            {
                if (!world.CanChooseSortieExit(squad, exit))
                {
                    continue;
                }

                SortieThreat threat = world.AssessSortieThreat(engine, exit, includeDock: true);
                int acceptableEnemies = retry ? 0 : squad.Alive / 2;
                if (threat.EnemyStrength > acceptableEnemies)
                {
                    continue;
                }

                FixVec2 inner = FixVec2.FromInts(world.WallInsideX(exit), exit);
                FixVec2 outer = world.SortieApron(exit);
                Fix64 march = FixVec2.Distance(squad.Anchor, inner) + inner.X - outer.X
                    + Fix64.Max(FixVec2.Distance(outer, engine.Position), FixVec2.Distance(outer, engine.Dock));
                if (march > MaximumSortieMarch || !world.PreviewSortieExterior(squad, engine, exit, _sortieRoute))
                {
                    continue;
                }

                Fix64 length = Fix64.Zero;
                FixVec2 previous = outer;
                foreach (FixVec2 waypoint in _sortieRoute)
                {
                    length += FixVec2.Distance(previous, waypoint);
                    previous = waypoint;
                }

                // Keep the conservative dock estimate and add only the excess distance around obstacles.
                march += Fix64.Max(Fix64.Zero, length - FixVec2.Distance(outer, previous));
                if (march > MaximumSortieMarch)
                {
                    continue;
                }

                if (!observedArchers)
                {
                    _sortieRouteThreats.ObserveSortieArchers(world);
                    observedArchers = true;
                }

                Fix64 exposure = _sortieRouteThreats.HasThreats
                    ? _sortieRouteThreats.ExposureScore(outer, _sortieRoute) : Fix64.Zero;
                if (retry && exposure > Fix64.Zero)
                {
                    continue;
                }

                Fix64 cost = march + archerCoverage + Fix64.FromFraction(threat.EnemyStrength, 2) + exposure;
                if (cost < bestCost)
                {
                    bestCost = cost;
                    best = engine;
                    bestExit = exit;
                }
            }
        }

        if (best is null)
        {
            return false;
        }

        _sortieAttempts[best.Id] = _sortieAttempts.ContainsKey(best.Id) ? SortieAttempt.Final : SortieAttempt.First;
        _equipmentSortieTick = tick;
        _equipmentSortieStrength = squad.Alive;
        order = FieldCommand(squad, SquadOrderKind.SabotageEngine, tick, best.Id) with { SortieExitRow = bestExit };
        return true;
    }

    private bool HasImmediateArcherCoverage(BattleWorld world, SiegeEngine engine)
    {
        if (_ramVolleyEngineId == engine.Id)
        {
            return world.CanVolleyReachEngine(world.Squads[_ramArcherId], engine);
        }

        foreach ((int squadId, int engineId) in _towerVolleys)
        {
            if (engineId == engine.Id && world.CanVolleyReachEngine(world.Squads[squadId], engine))
            {
                return true;
            }
        }

        return false;
    }
}
