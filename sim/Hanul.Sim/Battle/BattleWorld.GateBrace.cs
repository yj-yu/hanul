using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Battle;

public sealed partial class BattleWorld
{
    public const int GateBraceDuration = 8 * SimClock.BattleTicksPerSecond;
    private const uint GateBraceSnapshotTag = 0x45435242; // BRCE
    private static readonly Fix64 GateBraceThreatRadius = Fix64.FromInt(5);

    private int _gateBraceSquadId = -1;
    private int _gateBraceWorkTicks;
    private int _gateBraceHp;
    private bool _gateBraceBuilt;

    public int GateBraceHp => _gateBraceHp;
    public int GateBraceMaxHp => GateStartingHp > 0
        ? Math.Clamp(GateStartingHp / 8, SiegeRules.RamBlow, 3 * SiegeRules.RamBlow) : 0;
    public int GateResistance => Math.Min(int.MaxValue - _gateBraceHp, _gateHp) + _gateBraceHp;
    public bool GateBraceBuilt => _gateBraceBuilt;
    public int GateBraceWorkTicks => _gateBraceWorkTicks;
    public Squad? GateBraceBuilder => _gateBraceSquadId >= 0 ? _squads[_gateBraceSquadId] : null;
    public FixVec2 GateBracePost
    {
        get
        {
            int row = GateCentre.Y.FloorToInt();
            return ClampToField(FixVec2.FromInts(WallInsideX(row) + 4, row));
        }
    }

    public bool GateBraceUnderThreat => GateStands && NearestEnemySoldier(GateCentre, 1, GateBraceThreatRadius, current: true) >= 0;

    public bool CanBuildGateBrace(Squad squad) => !IsOver && GateStands && !_gateBraceBuilt && _gateBraceSquadId < 0
        && CanWorkOnGateBrace(squad);

    private bool CanWorkOnGateBrace(Squad squad)
    {
        UnitType unit = UnitTypeOf(squad);
        return squad.Side == 1 && squad.IsFighting && squad.Alive >= 4 && InsideWalls(squad.Anchor)
            && !unit.Stats.IsRanged && unit.Stats.Speed > Fix64.Zero
            && (unit.Traits & (UnitTraits.Mounted | UnitTraits.Elephant | UnitTraits.Giant)) == 0;
    }

    private void StartGateBrace(Squad squad)
    {
        if (!CanBuildGateBrace(squad))
        {
            return;
        }

        _gateBraceSquadId = squad.Id;
        _gateBraceWorkTicks = 0;
        squad.Order = SquadOrderKind.MoveTo;
        squad.TargetPosition = GateBracePost;
        squad.TargetSquadId = -1;
        squad.SortiePassageRow = null;
        squad.ClearPath();
    }

    private void ClearGateBraceWork()
    {
        _gateBraceSquadId = -1;
        _gateBraceWorkTicks = 0;
    }

    private void AdvanceGateBraceWork()
    {
        if (GateBraceBuilder is not { } squad)
        {
            return;
        }

        if (!GateStands || !CanWorkOnGateBrace(squad) || squad.TargetPosition != GateBracePost
            || squad.Order is not (SquadOrderKind.MoveTo or SquadOrderKind.Hold))
        {
            ClearGateBraceWork();
            return;
        }

        if (squad.Anchor != squad.TargetPosition || GateBraceUnderThreat)
        {
            return;
        }

        if (++_gateBraceWorkTicks >= GateBraceDuration)
        {
            _gateBraceHp = GateBraceMaxHp;
            _gateBraceBuilt = true;
            ClearGateBraceWork();
        }
    }

    private int AbsorbGateDamage(int damage)
    {
        int absorbed = Math.Min(damage, _gateBraceHp);
        _gateBraceHp -= absorbed;
        return damage - absorbed;
    }

    private bool HasGateBraceState => _gateBraceBuilt || _gateBraceSquadId >= 0;

    private void HashGateBrace(StateHasher hasher)
    {
        if (HasGateBraceState)
        {
            hasher.Add(GateBraceSnapshotTag);
            hasher.Add(_gateBraceBuilt);
            hasher.Add(_gateBraceHp);
            hasher.Add(_gateBraceSquadId);
            hasher.Add(_gateBraceWorkTicks);
        }
    }

    private void WriteGateBrace(SimWriter writer)
    {
        if (HasGateBraceState)
        {
            writer.WriteUInt32(GateBraceSnapshotTag);
            writer.WriteBool(_gateBraceBuilt);
            writer.WriteInt32(_gateBraceHp);
            writer.WriteInt32(_gateBraceSquadId);
            writer.WriteInt32(_gateBraceWorkTicks);
        }
    }

    private void ReadGateBrace(SimReader reader)
    {
        _gateBraceBuilt = reader.ReadBool();
        _gateBraceHp = reader.ReadInt32();
        _gateBraceSquadId = reader.ReadInt32();
        _gateBraceWorkTicks = reader.ReadInt32();
        if (!IsSiege || _gateBraceHp < 0 || _gateBraceHp > GateBraceMaxHp || _gateBraceSquadId < -1
            || _gateBraceSquadId >= _squads.Length || _gateBraceWorkTicks < 0 || _gateBraceWorkTicks >= GateBraceDuration
            || (!GateStands && _gateBraceHp > 0)
            || (_gateBraceBuilt ? _gateBraceSquadId != -1 || _gateBraceWorkTicks != 0
                : _gateBraceHp != 0 || _gateBraceSquadId < 0 || !CanWorkOnGateBrace(_squads[_gateBraceSquadId]) || !GateStands))
        {
            throw new InvalidDataException("Invalid gate brace in battle snapshot.");
        }
    }
}
