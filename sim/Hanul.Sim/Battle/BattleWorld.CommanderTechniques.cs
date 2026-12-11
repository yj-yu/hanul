using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Battle;

public readonly record struct FieldAidEffect(int Health, int Soldiers, int SevereWoundsCleared);

public sealed partial class BattleWorld
{
    private const uint ChargeBreakSnapshotTag = 0x4B524243; // CBRK
    private const uint ChargeBreakSourceSnapshotTag = 0x53524243; // CBRS
    public const int FieldAidWoundsForDecisiveCast = 2;

    private static bool CanDeliverCharge(in Soldier soldier, UnitType unit) =>
        unit.Stats.Charge > 0 && soldier.MovingTicks >= ChargeTicks;

    private void RecordWeakenedCharge((int General, int Slot) source, int damagePrevented)
    {
        if (damagePrevented <= 0)
            return;

        General general = _generals[source.General];
        BattleTechniqueTally tally = general.TechniqueTallyAt(source.Slot);
        general.SetTechniqueTally(source.Slot, tally with
        {
            ChargeHitsWeakened = tally.ChargeHitsWeakened + 1,
            ChargeDamagePrevented = tally.ChargeDamagePrevented + damagePrevented,
        });
    }

    /// <summary>Survivors at half health or less, including troops who fled with their wounds.</summary>
    public int SeverelyWounded(Squad squad)
    {
        int count = 0;
        int threshold = _unitTypes[squad.UnitIndex].Stats.Hp / 2;
        int end = squad.FirstSoldier + squad.SoldierCount;
        for (int i = squad.FirstSoldier; i < end; i++)
        {
            ref readonly Soldier soldier = ref _soldiers[i];
            if (soldier.State != SoldierState.Dead && soldier.Hp > 0 && soldier.Hp <= threshold)
                count++;
        }
        return count;
    }

    private bool CanTreatWounds(Squad squad)
    {
        int full = _unitTypes[squad.UnitIndex].Stats.Hp;
        int end = squad.FirstSoldier + squad.SoldierCount;
        for (int i = squad.FirstSoldier; i < end; i++)
        {
            ref readonly Soldier soldier = ref _soldiers[i];
            if (soldier.State == SoldierState.Fighting && soldier.Hp < full)
                return true;
        }
        return false;
    }

    /// <summary>What Field Aid would restore to this formation at the caster's current position.</summary>
    public FieldAidEffect PreviewFieldAid(General general, GeneralSkill skill, Squad squad) =>
        skill.Kind == GeneralSkillKind.FieldAid && IsGeneralSkillSquadTarget(general, skill, squad)
            ? FieldAidRecovery(squad, skill.Power) : default;

    /// <summary>Whether Field Aid can bring enough soldiers out of severe wounds to earn decisive practice.</summary>
    public bool CanTriageSevereWounds(General general, GeneralSkill skill)
    {
        if (skill.Kind != GeneralSkillKind.FieldAid)
            return false;

        int recovered = 0;
        foreach (Squad squad in Squads)
        {
            recovered += PreviewFieldAid(general, skill, squad).SevereWoundsCleared;
            if (recovered >= FieldAidWoundsForDecisiveCast)
                return true;
        }
        return false;
    }

    internal FieldAidEffect FieldAidRecovery(Squad squad, int power, bool apply = false)
    {
        if (power <= 0)
            return default;

        int restored = 0;
        int treated = 0;
        int severeWoundsCleared = 0;
        int full = _unitTypes[squad.UnitIndex].Stats.Hp;
        int severe = full / 2;
        int end = squad.FirstSoldier + squad.SoldierCount;
        for (int i = squad.FirstSoldier; i < end; i++)
        {
            ref Soldier soldier = ref _soldiers[i];
            if (soldier.State != SoldierState.Fighting || soldier.Hp >= full)
                continue;

            int healed = System.Math.Min(full - soldier.Hp, power);
            restored += healed;
            treated++;
            if (soldier.Hp <= severe && soldier.Hp + healed > severe)
                severeWoundsCleared++;
            if (apply)
                soldier.Hp += healed;
        }
        return new(restored, treated, severeWoundsCleared);
    }

    private void ApplyFormationTechnique(General general, int slot, GeneralSkill skill, Fix64 radiusSquared, int durationTicks,
        BattleAbilityImpact impact)
    {
        foreach (Squad squad in _squads)
        {
            if (!IsGeneralSkillSquadTarget(general, skill.Kind, radiusSquared, squad))
                continue;

            switch (skill.Kind)
            {
                case GeneralSkillKind.Bulwark when squad.WardTicks < durationTicks + 1:
                    // The ward clock runs at the end of the casting tick.
                    squad.WardTicks = durationTicks + 1;
                    impact.AffectFormation(squad, BattleAbilityEffect.Support);
                    break;
                case GeneralSkillKind.FieldAid when FieldAidRecovery(squad, skill.Power, apply: true) is { Health: > 0 } recovery:
                    impact.RestoredHealth += recovery.Health;
                    impact.SoldiersTreated += recovery.Soldiers;
                    impact.SevereWoundsCleared += recovery.SevereWoundsCleared;
                    impact.AffectFormation(squad, BattleAbilityEffect.Support);
                    break;
                case GeneralSkillKind.BreakCharge when squad.ChargeBreakTicks < durationTicks:
                    squad.ChargeBreakTicks = durationTicks;
                    squad.ChargeBreakSource = (general.Id, slot);
                    impact.AffectFormation(squad, BattleAbilityEffect.Disrupt, visible: !squad.Hidden);
                    break;
            }
        }
    }

    private void HashChargeBreak(StateHasher hasher)
    {
        if (!_squads.Any(squad => squad.ChargeBreakTicks > 0))
            return;

        hasher.Add(ChargeBreakSnapshotTag);
        foreach (Squad squad in _squads)
            hasher.Add(squad.ChargeBreakTicks);
    }

    private void WriteChargeBreak(SimWriter writer)
    {
        if (!_squads.Any(squad => squad.ChargeBreakTicks > 0))
            return;

        writer.WriteUInt32(ChargeBreakSnapshotTag);
        foreach (Squad squad in _squads)
            writer.WriteInt32(squad.ChargeBreakTicks);
    }

    private void ReadChargeBreak(SimReader reader)
    {
        foreach (Squad squad in _squads)
        {
            int remaining = reader.ReadInt32();
            if (remaining < 0)
                throw new InvalidDataException("Invalid charge break duration.");
            squad.ChargeBreakTicks = remaining;
            squad.ChargeBreakSource = null;
        }
    }

    private void WriteChargeBreakSources(SimWriter writer)
    {
        int count = _squads.Count(squad => squad.ChargeBreakSource.HasValue);
        if (count == 0)
            return;

        writer.WriteUInt32(ChargeBreakSourceSnapshotTag);
        writer.WriteInt32(count);
        foreach (Squad squad in _squads)
        {
            if (squad.ChargeBreakSource is not { } source)
                continue;

            writer.WriteInt32(squad.Id);
            writer.WriteInt32(source.General);
            writer.WriteInt32(source.Slot);
        }
    }

    private void ReadChargeBreakSources(SimReader reader)
    {
        int count = reader.ReadInt32();
        if (count <= 0 || count > _squads.Length)
            throw new InvalidDataException("Invalid charge break source count.");

        for (int i = 0; i < count; i++)
        {
            int squad = reader.ReadInt32();
            int general = reader.ReadInt32();
            int slot = reader.ReadInt32();
            if ((uint)squad >= (uint)_squads.Length || _squads[squad].ChargeBreakTicks <= 0
                || _squads[squad].ChargeBreakSource.HasValue || (uint)general >= (uint)_generals.Length
                || _generals[general].Side == _squads[squad].Side
                || (uint)slot >= (uint)_generals[general].Stats.Skills.Count
                || _generals[general].Stats.Skills[slot].Kind != GeneralSkillKind.BreakCharge)
                throw new InvalidDataException("Invalid charge break source.");

            _squads[squad].ChargeBreakSource = (general, slot);
        }
    }
}
