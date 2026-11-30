using Hanul.Sim.Content;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

public sealed partial class BattleWorld
{
    /// <summary>Defender-only foot passages concealed behind projecting towers.</summary>
    public IReadOnlyList<int> PosternRows => _posternRows;

    public bool CanRecallSortie(Squad squad) =>
        !IsOver && squad.Side == 1 && squad.IsFighting && squad.Order == SquadOrderKind.SabotageEngine
        && EngineById(squad.TargetSquadId) is { Stands: true };

    public bool IsSortieReturning(Squad squad) => squad.Order == SquadOrderKind.RecallSortie
        || (squad.Order == SquadOrderKind.SabotageEngine && EngineById(squad.TargetSquadId) is not { Stands: true });

    /// <summary>The shortest passage for a squad to reach an engine and return. The full gate admits mounts.</summary>
    public int? SortieExitRow(UnitType unit, FixVec2 home, SiegeEngine engine)
    {
        int main = GateCentre.Y.FloorToInt();
        int? chosen = GateStands ? null : main;
        Fix64 Cost(int row) => Fix64.Abs(home.Y - Fix64.FromInt(row)) + Fix64.Abs(engine.Dock.Y - Fix64.FromInt(row));

        if (CanUsePostern(unit))
        {
            foreach (int row in _posternRows)
            {
                if (chosen is not { } prior || Cost(row) < Cost(prior))
                {
                    chosen = row;
                }
            }
        }

        return chosen;
    }

    /// <summary>The exit a new or retargeted sortie would use from this squad's current position.</summary>
    public int? PreviewSortieExitRow(Squad squad, SiegeEngine engine)
    {
        if (!CanTargetEngine(squad, engine, SquadOrderKind.SabotageEngine) || OutsideSiegeWall(squad.Anchor))
        {
            return null;
        }

        UnitType unit = UnitTypeOf(squad);
        if (CanUsePostern(unit) && AtPostern(squad.Anchor, out int occupied))
        {
            return occupied;
        }

        FixVec2 home = squad.Order is SquadOrderKind.SabotageEngine or SquadOrderKind.RecallSortie
            ? squad.TargetPosition : squad.Anchor;
        return SortieExitRow(unit, home, engine);
    }

    private int[] FindPosternRows()
    {
        int middle = _fieldSize / 2;
        int face = WallFaceX(middle);
        int thickness = WallInsideX(middle) - face;
        if (thickness < 3 || _field.At(face, middle) != Ground.Gate)
        {
            return Array.Empty<int>();
        }

        var rows = new List<int>(2);
        foreach (int direction in new[] { -1, 1 })
        {
            bool byTower = false;
            for (int distance = 2; distance < Math.Min(42, middle - 2); distance++)
            {
                int row = middle + direction * distance;
                int outer = WallFaceX(row);
                byTower |= outer >= 0 && outer < face;
                if (byTower && outer == face && _field.At(face, row) == Ground.Wall)
                {
                    rows.Add(row);
                    break;
                }
            }
        }

        return rows.ToArray();
    }

    private bool CanUsePostern(UnitType unit) => _posternRows.Length != 0
        && (unit.Traits & (UnitTraits.Mounted | UnitTraits.Giant | UnitTraits.Elephant)) == 0;

    private bool AtPostern(FixVec2 at) => AtPostern(at, out _);

    private bool AtPostern(FixVec2 at, out int occupied)
    {
        foreach (int row in _posternRows)
        {
            if (Fix64.Abs(at.Y - Fix64.FromInt(row)) <= Fix64.Half
                && at.X >= Fix64.FromInt(WallFaceX(row)) && at.X < Fix64.FromInt(WallInsideX(row)))
            {
                occupied = row;
                return true;
            }
        }

        occupied = -1;
        return false;
    }

    private bool SortieHasStragglers(Squad squad)
    {
        bool homeOutside = OutsideSiegeWall(squad.TargetPosition);
        bool homeInside = InsideWalls(squad.TargetPosition);
        int end = squad.FirstSoldier + squad.SoldierCount;
        for (int i = squad.FirstSoldier; i < end; i++)
        {
            ref readonly Soldier soldier = ref _soldiers[i];
            bool outside = OutsideSiegeWall(soldier.Position);
            bool straggling = homeOutside ? !outside : outside || (homeInside && !InsideWalls(soldier.Position));
            if (soldier.State == SoldierState.Fighting && straggling)
            {
                return true;
            }
        }

        return false;
    }

    private FixVec2 SortieReturnSlot(Squad squad, FixVec2 slot)
    {
        if (InsideWalls(squad.TargetPosition))
        {
            return new FixVec2(Fix64.Max(slot.X, GateCentre.X + Fix64.FromInt(2)), slot.Y);
        }

        if (OutsideSiegeWall(squad.TargetPosition))
        {
            return new FixVec2(Fix64.Min(slot.X, Fix64.FromInt(WallFaceX(slot.Y.FloorToInt()) - 1)), slot.Y);
        }

        return slot;
    }

    private bool TrySortieFormationStep(Squad squad, FixVec2 from, out FixVec2 step, out bool throughPostern)
    {
        step = default;
        throughPostern = false;
        if (squad.Order is not (SquadOrderKind.SabotageEngine or SquadOrderKind.RecallSortie) || !squad.IsFighting
            || EngineById(squad.TargetSquadId) is not { } engine)
        {
            return false;
        }

        UnitType unit = _unitTypes[squad.UnitIndex];
        int? passage = CanUsePostern(unit) && AtPostern(from, out int activeRow) ? activeRow : SortieExitRow(unit, squad.TargetPosition, engine);
        if (passage is not { } exit)
        {
            return false;
        }

        bool outside = !IsSortieReturning(squad) || OutsideSiegeWall(squad.TargetPosition);
        int outer = WallFaceX(exit) - 1;
        int inner = WallInsideX(exit);
        if (outside ? squad.Anchor.X > Fix64.FromInt(inner + 3) : squad.Anchor.X < Fix64.FromInt(outer - 3))
        {
            return false;
        }

        bool marching = SortieGateWaypoint(from, FixVec2.FromInts(outside ? outer : inner, exit), exit, out step);
        throughPostern = marching && exit != GateCentre.Y.FloorToInt();
        return marching;
    }
}
