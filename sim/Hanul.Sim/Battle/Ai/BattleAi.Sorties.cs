using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle.Ai;

public sealed partial class BattleAi
{
    private const int EquipmentSortieTicks = 36 * SimClock.BattleTicksPerSecond;
    private static readonly Fix64 MaximumSortieMarch = Fix64.FromInt(32);
    private static readonly Fix64 EscortRadiusSquared = Fix64.FromInt(11 * 11);
    private static readonly Fix64 PosternScreenRadiusSquared = Fix64.FromInt(6 * 6);
    private static readonly Fix64 SortieRecallMorale = Fix64.FromInt(42);
    private int _equipmentSortieTick = -1;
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
            int? exit = world.PreviewSortieExitRow(squad, target) ?? world.SortieExitRow(world.UnitTypeOf(squad), squad.TargetPosition, target);
            if (intruder is not null || squad.Morale < SortieRecallMorale || squad.Alive * 10 <= _equipmentSortieStrength * 7
                || tick - _equipmentSortieTick >= EquipmentSortieTicks || SortieOpposition(world, target, exit, includeDock: false) >= squad.Alive)
            {
                order = FieldCommand(squad, SquadOrderKind.RecallSortie, tick);
            }

            return true;
        }

        if (_equipmentSortieTick >= 0 || intruder is not null || !world.GateStands || world.PosternRows.Count == 0
            || squad.Morale < ReadyMorale || squad.Alive * 4 < squad.SoldierCount * 3 || !world.InsideWalls(squad.Anchor))
        {
            return false;
        }

        SiegeEngine? ram = world.GateRamThreat();
        SiegeEngine? best = null;
        Fix64 shortest = MaximumSortieMarch;
        foreach (SiegeEngine engine in world.Engines)
        {
            if ((engine != ram && !world.TowerThreatensWall(engine))
                || world.PreviewSortieExitRow(squad, engine) is not { } exit
                || SortieOpposition(world, engine, exit, includeDock: true) * 2 > squad.Alive)
            {
                continue;
            }

            FixVec2 inner = FixVec2.FromInts(world.WallInsideX(exit), exit);
            FixVec2 outer = SortieApron(world, exit);
            Fix64 march = FixVec2.Distance(squad.Anchor, inner) + inner.X - outer.X
                + Fix64.Max(FixVec2.Distance(outer, engine.Position), FixVec2.Distance(outer, engine.Dock));
            if (march <= shortest && (best is null || march < shortest))
            {
                shortest = march;
                best = engine;
            }
        }

        if (best is null)
        {
            return false;
        }

        _equipmentSortieTick = tick;
        _equipmentSortieStrength = squad.Alive;
        order = FieldCommand(squad, SquadOrderKind.SabotageEngine, tick, best.Id);
        return true;
    }

    private static FixVec2 SortieApron(BattleWorld world, int row) => FixVec2.FromInts(world.WallFaceX(row) - 1, row);

    private static int SortieOpposition(BattleWorld world, SiegeEngine engine, int? exit, bool includeDock)
    {
        FixVec2? apron = exit is int row ? SortieApron(world, row) : null;
        int alive = 0;
        foreach (Squad foe in world.Squads)
        {
            if (foe.Side == 0 && foe.IsFighting && !foe.Hidden && world.OutsideSiegeWall(foe.Anchor)
                && (FixVec2.DistanceSquared(foe.Anchor, engine.Position) <= EscortRadiusSquared
                    || (includeDock && FixVec2.DistanceSquared(foe.Anchor, engine.Dock) <= EscortRadiusSquared)
                    || (apron is { } point && FixVec2.DistanceSquared(foe.Anchor, point) <= PosternScreenRadiusSquared)))
            {
                alive += foe.Alive;
            }
        }

        return alive;
    }
}
