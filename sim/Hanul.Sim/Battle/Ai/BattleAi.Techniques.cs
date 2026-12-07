using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle.Ai;

public sealed partial class BattleAi
{
    private const int SkillStaminaReserve = 10;
    private const int SweepWorthwhileTargets = 3;
    private const int ProtectionRefreshTicks = SimClock.BattleTicksPerSecond;
    private static readonly Fix64 ShakenMorale = Fix64.FromInt(50);
    private static readonly Fix64 RoutingMorale = Fix64.FromInt(BattleWorld.RoutingMorale);
    private static readonly Fix64 MoralePressureDistanceSquared = Fix64.FromInt(7 * 7);
    private static readonly Fix64 WardMeleeAlarmSquared = Fix64.FromInt(5 * 5);

    private GeneralButtons SkillButtons(BattleWorld world, General general, bool rallying)
    {
        var buttons = GeneralButtons.None;
        int priority = 0;
        Fix64 available = general.Stamina - (rallying ? ShoutStamina : Fix64.Zero);
        for (int k = 0; k < general.Stats.Skills.Count && k < General.MaxSkills; k++)
        {
            GeneralSkill skill = general.Stats.Skills[k];
            GeneralAbilityStatus status = general.SkillStatus(k);
            if (!status.Ready || available < Fix64.FromInt(status.StaminaCost + SkillStaminaReserve))
                continue;

            int urgency = SkillUrgency(world, general, skill);
            if (urgency > priority)
            {
                priority = urgency;
                buttons = k == 0 ? GeneralButtons.Skill1 : GeneralButtons.Skill2;
            }
        }

        return buttons;
    }

    private int SkillUrgency(BattleWorld world, General general, GeneralSkill skill)
    {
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
        int untilMoraleCheck = BattleWorld.MoraleCheckInterval - world.Tick % BattleWorld.MoraleCheckInterval;
        foreach (Squad squad in world.Squads)
        {
            if (!squad.IsFighting || squad.Alive == 0 || (squad.Side != _side && squad.Hidden)
                || !(skill.Kind == GeneralSkillKind.FieldAid
                    ? world.IsGeneralSkillSquadTarget(general, skill, squad)
                    : world.PreviewFormationSkill(general, skill, squad).Primary))
                continue;

            switch (skill.Kind)
            {
                case GeneralSkillKind.Bind when squad.Morale < ShakenMorale:
                    if (squad.Morale < RoutingMorale && CanBreakBeforeNextCheck(squad, untilMoraleCheck))
                        return 90;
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
                    FormationMoraleEffect strike = world.PreviewFormationMorale(general, skill, squad);
                    if (strike.CrossedRoutLine && CanBreakBeforeNextCheck(squad, untilMoraleCheck))
                        return 76;
                    if (!CanFollowThroughOnMorale(world, squad))
                        break;
                    if (strike.CrossedWaveringLine)
                        moralePriority = Math.Max(moralePriority, 58);
                    else if (++threats >= 2)
                        moralePriority = Math.Max(moralePriority, 40);
                    break;
                case GeneralSkillKind.Fog when world.IsImmediateCounterTarget(general, skill, squad):
                    return 65;
                case GeneralSkillKind.Bulwark when squad.WardTicks <= ProtectionRefreshTicks && FormationUnderFire(world, squad):
                    return 50;
                case GeneralSkillKind.FieldAid:
                    FieldAidEffect recovery = world.FieldAidRecovery(squad, skill.Power);
                    healing += recovery.Health;
                    severeWoundsCleared += recovery.SevereWoundsCleared;
                    if (severeWoundsCleared >= BattleWorld.FieldAidWoundsForDecisiveCast)
                        return 72;
                    break;
                case GeneralSkillKind.BreakCharge when world.IsImmediateCounterTarget(general, skill, squad):
                    return 80;
            }
        }

        if (severeWoundsCleared > 0)
            return 63;
        if (skill.Kind == GeneralSkillKind.FieldAid && healing >= skill.Power * 2 && healing > 0)
            return 55;
        return moralePriority;
    }

    private static bool CanBreakBeforeNextCheck(Squad squad, int ticks) =>
        squad.Encirclement != Encirclement.Trapped && squad.BoundTicks <= ticks;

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
