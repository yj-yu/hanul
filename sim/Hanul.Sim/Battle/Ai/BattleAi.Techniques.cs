using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle.Ai;

public sealed partial class BattleAi
{
    private const int SkillStaminaReserve = 10;
    private const int EmergencySkillPriority = 80;
    private const int RallyRecoveryPriority = 64;
    private const int FogShotPriority = 65;
    private const int WardVolleyPriority = 68;
    private const int RallyPreventionPriority = 85;
    private const int CombinedRallyPriority = 90;
    private const int SweepWorthwhileTargets = 3;
    private const int ProtectionRefreshTicks = SimClock.BattleTicksPerSecond;
    private static readonly Fix64 ShakenMorale = Fix64.FromInt(50);
    private static readonly Fix64 MoralePressureDistanceSquared = Fix64.FromInt(7 * 7);
    private static readonly Fix64 WardMeleeAlarmSquared = Fix64.FromInt(5 * 5);

    private GeneralButtons SkillButtons(BattleWorld world, General general, bool safeRallyRecovery)
    {
        int priority = 0;
        if (general.RallyStatus.Ready)
        {
            int preventions = world.Squads.Count(squad => world.PreventsRoutAtNextCheck(general, null, squad));
            priority = preventions > 1 || preventions > 0 && safeRallyRecovery ? CombinedRallyPriority
                : preventions > 0 ? RallyPreventionPriority
                : safeRallyRecovery ? RallyRecoveryPriority : 0;
        }
        GeneralButtons buttons = priority > 0 ? GeneralButtons.Rally : GeneralButtons.None;
        (int Slot, int Deadline)? fog = null, ward = null, charge = null;
        for (int k = 0; k < general.Stats.Skills.Count && k < General.MaxSkills; k++)
        {
            GeneralSkill skill = general.Stats.Skills[k];
            GeneralAbilityStatus status = general.SkillStatus(k);
            if (!status.Ready)
                continue;

            int urgency = SkillUrgency(world, general, skill, out int? deadline);
            if (deadline is int attackTick)
            {
                if (skill.Kind == GeneralSkillKind.Fog)
                    fog = (k, attackTick);
                else if (skill.Kind == GeneralSkillKind.Bulwark)
                    ward = (k, attackTick);
                else if (skill.Kind == GeneralSkillKind.BreakCharge)
                    charge = (k, attackTick);
            }

            if (urgency < EmergencySkillPriority && urgency != WardVolleyPriority
                && general.Stamina < Fix64.FromInt(status.StaminaCost + SkillStaminaReserve))
                continue;

            if (urgency > priority)
            {
                priority = urgency;
                buttons = TechniqueButton(k);
            }
        }
        if (priority == EmergencySkillPriority && charge is { } incomingCharge && (ward ?? fog) is { } arrowThreat)
        {
            int bothCosts = general.SkillStatus(incomingCharge.Slot).StaminaCost + general.SkillStatus(arrowThreat.Slot).StaminaCost;
            if (incomingCharge.Deadline == 0 && arrowThreat.Deadline == 0 && general.Stamina >= Fix64.FromInt(bothCosts))
                return TechniqueButton(incomingCharge.Slot) | TechniqueButton(arrowThreat.Slot);

            if (arrowThreat.Deadline < incomingCharge.Deadline
                && BattleWorld.PreviewAbilityStamina(general, arrowThreat.Slot + 1) is { } afterArrowCounter
                && Math.Max(1, BattleWorld.PreviewDelayedAbilityTicks(general, incomingCharge.Slot + 1, afterArrowCounter)) <= incomingCharge.Deadline)
                return TechniqueButton(arrowThreat.Slot);
        }

        if (priority == WardVolleyPriority && fog is { } nextShot && ward is { } incoming)
        {
            // When both attacks resolve this tick, send both buttons if neither needs stamina recovery.
            int bothCosts = general.SkillStatus(nextShot.Slot).StaminaCost + general.SkillStatus(incoming.Slot).StaminaCost;
            if (nextShot.Deadline == 0 && incoming.Deadline == 0 && general.Stamina >= Fix64.FromInt(bothCosts))
                return TechniqueButton(nextShot.Slot) | TechniqueButton(incoming.Slot);

            // There is another decision next tick. Stop new shots first only if the ward can
            // still be raised by the time the first incoming arrow hits.
            if (nextShot.Deadline < incoming.Deadline
                && BattleWorld.PreviewAbilityStamina(general, nextShot.Slot + 1) is { } afterFog
                && Math.Max(1, BattleWorld.PreviewDelayedAbilityTicks(general, incoming.Slot + 1, afterFog)) <= incoming.Deadline)
                return TechniqueButton(nextShot.Slot);
        }

        return buttons;
    }

    private static GeneralButtons TechniqueButton(int slot) => slot == 0 ? GeneralButtons.Skill1 : GeneralButtons.Skill2;

    private int SkillUrgency(BattleWorld world, General general, GeneralSkill skill, out int? deadline)
    {
        deadline = null;
        if (skill.Kind == GeneralSkillKind.Sweep)
        {
            Fix64 strike = BattleWorld.GeneralSkillStrikeRadius(skill);
            int targets = 0;
            foreach (ref readonly Soldier soldier in world.Soldiers)
            {
                if (!world.Squads[soldier.SquadId].Hidden
                    && BattleWorld.IsGeneralSkillSoldierTarget(general, soldier, strike * strike)
                    && ++targets == SweepWorthwhileTargets)
                    return 60;
            }

            return world.Generals.Any(other => BattleWorld.IsSweepGeneralTarget(general, other, skill.Radius * skill.Radius))
                ? 60 : 0;
        }

        int threats = 0;
        int healing = 0;
        int severeWoundsCleared = 0;
        int moralePriority = 0;
        foreach (Squad squad in world.Squads)
        {
            if (!squad.IsFighting || squad.Alive == 0 || (squad.Side != _side && squad.Hidden)
                || !(skill.Kind == GeneralSkillKind.FieldAid
                    ? world.IsGeneralSkillSquadTarget(general, skill, squad)
                    : world.PreviewFormationSkill(general, skill, squad).Primary))
                continue;

            switch (skill.Kind)
            {
                case GeneralSkillKind.Bind or GeneralSkillKind.Fervour when world.PreventsRoutAtNextCheck(general, skill, squad):
                    return 90;
                case GeneralSkillKind.Bind when squad.Morale < ShakenMorale:
                    if (squad.BoundTicks <= ProtectionRefreshTicks && FormationUnderFire(world, squad))
                        moralePriority = 70;
                    break;
                case GeneralSkillKind.Fervour when world.PreviewFormationMorale(general, skill, squad).Steadied
                    && FormationUnderFire(world, squad):
                    return 62;
                case GeneralSkillKind.Fervour when EnemyWithin(world, squad.Anchor, WardMeleeAlarmSquared, visibleOnly: true):
                    moralePriority = Math.Max(moralePriority, 30);
                    break;
                case GeneralSkillKind.Terror:
                    if (world.CanForceRoutAtNextCheck(general, skill, squad, out bool alreadyBreaking))
                        return 76;
                    if (alreadyBreaking || !CanFollowThroughOnMorale(world, squad))
                        break;
                    if (world.PreviewFormationMorale(general, skill, squad).CrossedWaveringLine)
                        moralePriority = Math.Max(moralePriority, 58);
                    else if (++threats >= 2)
                        moralePriority = Math.Max(moralePriority, 40);
                    break;
                case GeneralSkillKind.Fog when world.PreviewFogShot(general, skill, squad) is { Immediate: true } shot:
                    deadline = Math.Min(deadline ?? int.MaxValue, shot.TicksUntilShot);
                    if (deadline == 0)
                        return FogShotPriority;
                    break;
                case GeneralSkillKind.Bulwark when world.WardVolleyTicks(general, skill, squad) is int impact:
                    deadline = Math.Min(deadline ?? int.MaxValue, impact);
                    if (deadline == 0)
                        return WardVolleyPriority;
                    break;
                case GeneralSkillKind.Bulwark when squad.WardTicks <= ProtectionRefreshTicks && FormationUnderFire(world, squad):
                    moralePriority = Math.Max(moralePriority, 50);
                    break;
                case GeneralSkillKind.FieldAid:
                    FieldAidEffect recovery = world.FieldAidRecovery(squad, skill.Power);
                    healing += recovery.Health;
                    severeWoundsCleared += recovery.SevereWoundsCleared;
                    if (severeWoundsCleared >= BattleWorld.FieldAidWoundsForDecisiveCast)
                        return 72;
                    break;
                case GeneralSkillKind.BreakCharge when world.PreviewChargeImpact(general, skill, squad) is { Immediate: true } charge:
                    deadline = Math.Min(deadline ?? int.MaxValue, charge.TicksUntilImpact);
                    if (deadline == 0)
                        return EmergencySkillPriority;
                    break;
            }
        }

        if (deadline.HasValue)
            return skill.Kind switch
            {
                GeneralSkillKind.Fog => FogShotPriority,
                GeneralSkillKind.Bulwark => WardVolleyPriority,
                _ => EmergencySkillPriority,
            };
        if (severeWoundsCleared > 0)
            return 63;
        if (skill.Kind == GeneralSkillKind.FieldAid && healing >= skill.Power * 2 && healing > 0)
            return 55;
        return moralePriority;
    }

    private bool CanFollowThroughOnMorale(BattleWorld world, Squad enemy) =>
        world.Squads.Any(friend => friend.Side == _side && friend.IsFighting && friend.Alive > 0
            && (FixVec2.DistanceSquared(friend.Anchor, enemy.Anchor) <= MoralePressureDistanceSquared
                || world.UnitTypeOf(friend).Stats.IsRanged && world.HasAmmunition(friend) && world.IsWithinBowshot(friend, enemy.Anchor)));

    private bool FormationUnderFire(BattleWorld world, Squad friend) =>
        EnemyWithin(world, friend.Anchor, WardMeleeAlarmSquared, visibleOnly: true)
        || world.Squads.Any(enemy => enemy.Side != _side && enemy.IsFighting && enemy.Alive > 0 && !enemy.Hidden
            && enemy.BlindTicks <= 1 && world.UnitTypeOf(enemy).Stats.IsRanged
            && world.IsWithinBowshot(enemy, friend.Anchor) && world.HasAmmunition(enemy));
}
