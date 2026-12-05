using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Battle;

public sealed partial class BattleWorld
{
    private const uint FieldOfficersSnapshotTag = 0x5243464F; // OFCR

    private void DirectFieldOfficer(General officer, out FixVec2 move, out FixVec2 aim, out GeneralButtons buttons)
    {
        Squad lead = _squads[officer.LeadSquadId];
        aim = new FixVec2(lead.FacingCos, lead.FacingSin);
        move = lead.IsFighting
            ? lead.Anchor - aim * BattleSetup.FieldOfficerDistance - officer.Position
            : FixVec2.Zero;
        buttons = GeneralButtons.None;
        if (officer.RallyCooldown == 0 && (lead.State == SquadState.Wavering || CanRally(lead))
            && FixVec2.DistanceSquared(lead.Anchor, officer.Position) <= RallyShoutRadiusSquared)
        {
            buttons |= GeneralButtons.Rally;
        }

        if (officer.AttackCooldown != 0)
        {
            return;
        }
        int enemy = NearestEnemySoldier(officer.Position, officer.Side, officer.Stats.Reach, current: true, visibleOnly: true);
        if (enemy >= 0)
        {
            aim = _soldiers[enemy].Position - officer.Position;
            buttons |= GeneralButtons.Attack;
        }
    }

    private void WriteFieldOfficers(SimWriter writer)
    {
        int count = _generals.Count(general => general.FieldCorps > 0);
        if (count == 0)
        {
            return;
        }
        writer.WriteUInt32(FieldOfficersSnapshotTag);
        writer.WriteInt32(count);
        foreach (General officer in _generals)
        {
            if (officer.FieldCorps == 0)
            {
                continue;
            }
            writer.WriteInt32(officer.Id);
            writer.WriteInt32(officer.FieldCorps);
            writer.WriteInt32(officer.LeadSquadId);
        }
    }

    private void ReadFieldOfficers(SimReader reader)
    {
        int count = reader.ReadInt32();
        if (count <= 0 || count > _generals.Length)
        {
            throw new InvalidDataException("Invalid officer count in battle snapshot.");
        }
        for (int i = 0; i < count; i++)
        {
            int id = reader.ReadInt32();
            int corps = reader.ReadInt32();
            int squad = reader.ReadInt32();
            if ((uint)id >= _generals.Length || corps is < 1 or > 5 || (uint)squad >= _squads.Length
                || _generals[id].FieldCorps != 0 || _generals[id].Side != _squads[squad].Side)
            {
                throw new InvalidDataException("Invalid field officer in battle snapshot.");
            }
            _generals[id].FieldCorps = corps;
            _generals[id].LeadSquadId = squad;
        }
    }
}
