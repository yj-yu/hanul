using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Battle;

/// <summary>Visible enemies near the target equipment or the passage a sortie will use.</summary>
public readonly record struct SortieThreat(int EnemyStrength, bool ExitScreened, bool EquipmentGuarded);

public sealed partial class BattleWorld
{
    private const uint SortiePassageSnapshotTag = 0x54524F53; // SORT
    private static readonly Fix64 EscortRadiusSquared = Fix64.FromInt(11 * 11);
    private static readonly Fix64 PosternScreenRadiusSquared = Fix64.FromInt(6 * 6);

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
        if (!CanUsePostern(unit))
        {
            return chosen;
        }

        var best = chosen is int gate ? SortiePassageCost(home, engine.Dock, gate) : (Fix64.MaxValue, Fix64.MaxValue);
        foreach (int row in _posternRows)
        {
            var cost = SortiePassageCost(home, engine.Dock, row);
            if (cost.CompareTo(best) < 0)
            {
                best = cost;
                chosen = row;
            }
        }

        return chosen;
    }

    private (Fix64 Total, Fix64 Approach) SortiePassageCost(FixVec2 home, FixVec2 dock, int row)
    {
        FixVec2 inner = FixVec2.FromInts(WallInsideX(row), row);
        FixVec2 outer = SortieApron(row);
        Fix64 approach = FixVec2.Distance(home, inner);
        return (approach + (inner.X - outer.X) + FixVec2.Distance(outer, dock), approach);
    }

    /// <summary>Whether this squad can choose the passage for a new sortie from inside the fortress.</summary>
    public bool CanChooseSortieExit(Squad squad, int row)
    {
        if (IsOver || squad.Side != 1 || !squad.IsFighting || !InsideWalls(squad.Anchor)
            || HasSortieOrder(squad) || UnitTypeOf(squad).Stats.IsRanged)
        {
            return false;
        }

        return row == GateCentre.Y.FloorToInt() ? !GateStands && _field.At(WallFaceX(row), row) == Ground.Gate
            : CanUsePostern(UnitTypeOf(squad)) && Array.IndexOf(_posternRows, row) >= 0;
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

        if (HasSortieOrder(squad))
        {
            return squad.SortiePassageRow ?? SortieExitRow(unit, squad.TargetPosition, engine);
        }

        return SortieExitRow(unit, squad.Anchor, engine);
    }

    /// <summary>The passage an active sortie will use to return to a post inside the fortress.</summary>
    public int? PreviewSortieReturnRow(Squad squad)
    {
        if (!squad.IsFighting || !HasSortieOrder(squad) || !InsideWalls(squad.TargetPosition)
            || EngineById(squad.TargetSquadId) is not { } engine)
        {
            return null;
        }

        return squad.SortiePassageRow ?? SortieExitRow(UnitTypeOf(squad), squad.TargetPosition, engine);
    }

    /// <summary>The exterior end of a gate or postern.</summary>
    public FixVec2 SortieApron(int row) => FixVec2.FromInts(WallFaceX(row) - 1, row);

    private FixVec2 SortieEquipmentApproach(FixVec2 target)
    {
        Fix64 apron = Fix64.FromInt(WallFaceX(target.Y.FloorToInt()) - 1);
        return new FixVec2(Fix64.Min(target.X + Fix64.One, apron), target.Y);
    }

    /// <summary>Preview the exterior march from a sortie's passage to its equipment target.</summary>
    public bool PreviewSortieExterior(Squad squad, SiegeEngine engine, int exit, List<FixVec2> route)
    {
        route.Clear();
        if (WallFaceX(exit) < 0 || !CanTargetEngine(squad, engine, SquadOrderKind.SabotageEngine))
        {
            return false;
        }

        return PreviewSortiePath(squad, SortieApron(exit), SortieEquipmentApproach(engine.Position), route);
    }

    /// <summary>Preview the march back to the chosen passage while a sortie is returning outside.</summary>
    public bool PreviewSortieReturnExterior(Squad squad, List<FixVec2> route)
    {
        route.Clear();
        if (!IsSortieReturning(squad) || PreviewSortieReturnRow(squad) is not int row
            || !TrySortieReturnApproach(squad, row, out FixVec2 apron))
        {
            return false;
        }

        if (squad.PathPlannedTick >= 0 && Tick - squad.PathPlannedTick < ReplanTicks && squad.PathGoal == apron
            && squad.PathIndex < squad.Path.Count)
        {
            for (int i = squad.PathIndex; i < squad.Path.Count; i++)
            {
                route.Add(squad.Path[i]);
            }

            return true;
        }

        return PreviewSortiePath(squad, squad.Anchor, apron, route);
    }

    private bool TrySortieReturnApproach(Squad squad, int row, out FixVec2 apron)
    {
        apron = SortieApron(row);
        // An aligned squad that has passed the apron is already moving through the entrance.
        var remainder = new FixVec2(Fix64.Max(Fix64.Zero, apron.X - squad.Anchor.X), apron.Y - squad.Anchor.Y);
        return OutsideSiegeWall(squad.Anchor) && remainder.LengthSquared > WaypointReachSquared;
    }

    private bool PreviewSortiePath(Squad squad, FixVec2 start, FixVec2 goal, List<FixVec2> route)
    {
        bool mounted = IsMounted(UnitTypeOf(squad));
        if (_paths.LineIsClear(start, goal, mounted))
        {
            route.Add(goal);
            return true;
        }

        return _paths.Find(start, goal, mounted, route);
    }

    /// <summary>Each visible enemy squad counts once even if it covers both the exit and the equipment.</summary>
    public SortieThreat AssessSortieThreat(SiegeEngine engine, int? exit, bool includeDock)
    {
        FixVec2? apron = exit is int row ? SortieApron(row) : null;
        int strength = 0;
        bool exitScreened = false;
        bool equipmentGuarded = false;
        foreach (Squad foe in Squads)
        {
            if (foe.Side != 0 || !foe.IsFighting || foe.Hidden || !OutsideSiegeWall(foe.Anchor))
            {
                continue;
            }

            bool atExit = apron is { } point && FixVec2.DistanceSquared(foe.Anchor, point) <= PosternScreenRadiusSquared;
            bool atEquipment = FixVec2.DistanceSquared(foe.Anchor, engine.Position) <= EscortRadiusSquared
                || (includeDock && FixVec2.DistanceSquared(foe.Anchor, engine.Dock) <= EscortRadiusSquared);
            if (atExit || atEquipment)
            {
                strength += foe.Alive;
                exitScreened |= atExit;
                equipmentGuarded |= atEquipment;
            }
        }

        return new SortieThreat(strength, exitScreened, equipmentGuarded);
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

    private FixVec2 SortieReturnSlot(Squad squad, FixVec2 soldierAt, FixVec2 slot)
    {
        if (InsideWalls(squad.TargetPosition))
        {
            if (InsideWalls(soldierAt) && OutsideSiegeWall(squad.Anchor))
            {
                // Soldiers already inside can reform at their post while the rest of the squad returns.
                slot += squad.TargetPosition - squad.Anchor;
            }
            else if (IsSortieReturnDetouring(squad))
            {
                return slot;
            }

            Fix64 inside = Fix64.FromInt(WallInsideX(slot.Y.FloorToInt()) + 1);
            return new FixVec2(Fix64.Max(slot.X, inside), slot.Y);
        }

        if (OutsideSiegeWall(squad.TargetPosition))
        {
            return new FixVec2(Fix64.Min(slot.X, Fix64.FromInt(WallFaceX(slot.Y.FloorToInt()) - 1)), slot.Y);
        }

        return slot;
    }

    private bool IsSortieReturnDetouring(Squad squad) => squad.SortiePassageRow is int row
        && squad.PathIndex < squad.Path.Count && squad.PathGoal == SortieApron(row) && OutsideSiegeWall(squad.Anchor);

    private static bool HasSortieOrder(Squad squad) =>
        squad.Order is SquadOrderKind.SabotageEngine or SquadOrderKind.RecallSortie;

    private void HashSortiePassages(StateHasher hasher)
    {
        if (!IsSiege)
        {
            return;
        }

        foreach (Squad squad in _squads)
        {
            if (HasSortieOrder(squad) && squad.SortiePassageRow is int row)
            {
                hasher.Add(SortiePassageSnapshotTag);
                hasher.Add(squad.Id);
                hasher.Add(row);
            }
        }
    }

    private void WriteSortiePassages(SimWriter writer)
    {
        if (!IsSiege)
        {
            return;
        }

        int count = _squads.Count(squad => HasSortieOrder(squad) && squad.SortiePassageRow.HasValue);
        if (count == 0)
        {
            return;
        }

        writer.WriteUInt32(SortiePassageSnapshotTag);
        writer.WriteInt32(count);
        foreach (Squad squad in _squads)
        {
            if (HasSortieOrder(squad) && squad.SortiePassageRow is int row)
            {
                writer.WriteInt32(squad.Id);
                writer.WriteInt32(row);
            }
        }
    }

    private void ReadSortiePassages(SimReader reader)
    {
        int count = reader.ReadInt32();
        if (count <= 0 || count > _squads.Length)
        {
            throw new InvalidDataException("Invalid sortie count in battle snapshot.");
        }

        int last = -1;
        int main = GateCentre.Y.FloorToInt();
        for (int i = 0; i < count; i++)
        {
            int id = reader.ReadInt32();
            int row = reader.ReadInt32();
            if (id <= last || id >= _squads.Length || !HasSortieOrder(_squads[id])
                || (row == main ? GateStands : !CanUsePostern(UnitTypeOf(_squads[id])) || !_posternRows.Contains(row)))
            {
                throw new InvalidDataException("Invalid sortie passage in battle snapshot.");
            }

            _squads[id].SortiePassageRow = row;
            last = id;
        }
    }

    private bool TrySortieFormationStep(Squad squad, FixVec2 from, out FixVec2 step, out bool throughPostern)
    {
        step = default;
        throughPostern = false;
        if (!HasSortieOrder(squad) || !squad.IsFighting
            || EngineById(squad.TargetSquadId) is null)
        {
            return false;
        }

        UnitType unit = _unitTypes[squad.UnitIndex];
        int? passage = CanUsePostern(unit) && AtPostern(from, out int activeRow) ? activeRow : squad.SortiePassageRow;
        if (passage is not { } exit)
        {
            return false;
        }

        bool outside = !IsSortieReturning(squad) || OutsideSiegeWall(squad.TargetPosition);
        int outer = WallFaceX(exit) - 1;
        int inner = WallInsideX(exit);
        if (outside ? squad.Anchor.X > Fix64.FromInt(inner + 3)
            : squad.Anchor.X < Fix64.FromInt(outer - 3) || (IsSortieReturnDetouring(squad)
                && FixVec2.DistanceSquared(squad.Anchor, SortieApron(exit)) > Fix64.FromInt(9)))
        {
            return false;
        }

        bool marching = SortieGateWaypoint(from, FixVec2.FromInts(outside ? outer : inner, exit), exit, out step);
        throughPostern = marching && exit != GateCentre.Y.FloorToInt();
        return marching;
    }
}
