using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle.Ai;

public sealed partial class BattleAi
{
    private const int EquipmentSortieTicks = 36 * SimClock.BattleTicksPerSecond;
    private static readonly Fix64 MaximumSortieMarch = Fix64.FromInt(32);
    private static readonly Fix64 EscortRadiusSquared = Fix64.FromInt(11 * 11);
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
            if (intruder is not null || squad.Morale < SortieRecallMorale || squad.Alive * 10 <= _equipmentSortieStrength * 7
                || tick - _equipmentSortieTick >= EquipmentSortieTicks || EquipmentEscort(world, target) >= squad.Alive)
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

        UnitType unit = world.UnitTypeOf(squad);
        SiegeEngine? ram = world.GateRamThreat();
        SiegeEngine? best = null;
        Fix64 shortest = MaximumSortieMarch;
        foreach (SiegeEngine engine in world.Engines)
        {
            if ((engine != ram && !world.TowerThreatensWall(engine))
                || !world.CanTargetEngine(squad, engine, SquadOrderKind.SabotageEngine)
                || world.SortieExitRow(unit, squad.Anchor, engine) is not { } exit
                || EquipmentEscort(world, engine) * 2 > squad.Alive)
            {
                continue;
            }

            FixVec2 inner = FixVec2.FromInts(world.WallInsideX(exit), exit);
            FixVec2 outer = FixVec2.FromInts(world.WallFaceX(exit) - 1, exit);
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

    private static int EquipmentEscort(BattleWorld world, SiegeEngine engine)
    {
        int alive = 0;
        foreach (Squad foe in world.Squads)
        {
            if (foe.Side == 0 && foe.IsFighting && !foe.Hidden && world.OutsideSiegeWall(foe.Anchor)
                && FixVec2.DistanceSquared(foe.Anchor, engine.Position) <= EscortRadiusSquared)
            {
                alive += foe.Alive;
            }
        }

        return alive;
    }
}
