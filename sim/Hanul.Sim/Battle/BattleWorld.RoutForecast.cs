using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

public sealed partial class BattleWorld
{
    private int TicksUntilMoraleCheck => MoraleCheckInterval - Tick % MoraleCheckInterval;

    /// <summary>Ticks to rally without a shout if nobody closes in and the current commander support holds.
    /// Returns no estimate if the squad cannot rally or is already under visible pursuit.</summary>
    public int? EstimateOwnRegroupTicks(Squad squad)
    {
        if (!CanRally(squad))
            return null;

        FixVec2 anchor = RallyShoutAnchor(squad);
        if (NearestEnemySoldier(anchor, squad.Side, FleeSearchRadius, current: true, visibleOnly: true) >= 0)
            return null;

        Fix64 needed = Fix64.Max(Fix64.Zero, WaverMorale - squad.Morale);
        Fix64 recovery = RoutingMoraleRecovery(squad.Side, anchor);
        int checks = (int)((needed.Raw + recovery.Raw - 1) / recovery.Raw);
        return TicksUntilMoraleCheck + (Math.Max(1, checks) - 1) * MoraleCheckInterval;
    }

    internal bool CanBreakAtNextCheck(Squad squad) =>
        squad.Encirclement != Encirclement.Trapped && squad.BoundTicks <= TicksUntilMoraleCheck;

    /// <summary>Whether the rally or morale skill would keep a fighting ally from routing at the next check,
    /// assuming the current losses and pressure do not change.</summary>
    public bool PreventsRoutAtNextCheck(General general, GeneralSkill? skill, Squad ally)
    {
        if (ally.Side != general.Side || !ally.IsFighting || ally.Alive == 0 || !CanBreakAtNextCheck(ally))
            return false;

        Fix64 power;
        bool binds = false;
        if (skill is null)
        {
            if (!IsRallyShoutSquadTarget(general, ally))
                return false;
            power = RallyShoutMorale;
        }
        else
        {
            if (skill.Kind is not (GeneralSkillKind.Bind or GeneralSkillKind.Fervour)
                || !IsGeneralSkillSquadTarget(general, skill, ally))
                return false;
            power = Fix64.FromInt(skill.Power);
            binds = skill.Kind == GeneralSkillKind.Bind
                && skill.Duration * SimClock.BattleTicksPerSecond >= TicksUntilMoraleCheck;
        }

        int lost = ally.AliveAtLastCheck - ally.Alive;
        int shock = lost + ally.ShockLosses;
        if (MoraleAtCheck(ally, ally.Morale, lost, shock) >= RoutMorale)
            return false;
        if (binds)
            return true;
        Fix64 raised = RaiseMorale(ally, ally.Morale, power);
        if (skill?.Flourish == SkillFlourish.Rally && IsGeneralSkillFlourishSquadTarget(general, skill, ally))
            raised = RaiseMorale(ally, raised, FlourishRallyMorale);
        return MoraleAtCheck(ally, raised, lost, shock) >= RoutMorale;
    }

    /// <summary>Whether Terror would change the next morale check from holding to routing at current pressure.</summary>
    public bool CanForceRoutAtNextCheck(General general, GeneralSkill skill, Squad foe) =>
        CanForceRoutAtNextCheck(general, skill, foe, out _);

    internal bool CanForceRoutAtNextCheck(General general, GeneralSkill skill, Squad foe, out bool alreadyBreaking)
    {
        alreadyBreaking = false;
        if (skill.Kind != GeneralSkillKind.Terror || foe.Hidden || !CanBreakAtNextCheck(foe)
            || !IsGeneralSkillSquadTarget(general, skill, foe))
            return false;

        int lost = foe.AliveAtLastCheck - foe.Alive;
        int shock = lost + foe.ShockLosses;
        alreadyBreaking = MoraleAtCheck(foe, foe.Morale, lost, shock) < RoutMorale;
        return !alreadyBreaking && MoraleAtCheck(foe, MoraleAfterTerror(foe, skill), lost, shock) < RoutMorale;
    }

    private Fix64 MoraleAtCheck(Squad squad, Fix64 morale, int lost, int shock)
    {
        UnitType unit = _unitTypes[squad.UnitIndex];
        Fix64 maxMorale = Fix64.FromInt(unit.Stats.Morale);
        if (squad.Encirclement == Encirclement.Encircled)
            morale -= Stratagems.EncircledPenalty;

        // Casualty shock uses the full starting strength, with separate pressure on severely depleted formations.
        if (lost > 0)
        {
            long scale = (unit.Traits & UnitTraits.Monster) != 0 ? CasualtyMoraleScale / 2 : CasualtyMoraleScale;
            morale -= Veterancy.Shock(scale, shock, squad.SoldierCount, squad.Veterans);
        }

        morale += lost == 0 ? Fix64.FromInt(2) : Fix64.One;
        if (HasOwnGeneralNear(squad.Side, squad.Anchor))
        {
            morale += Fix64.One;
            if (lost == 0 && squad.Order == SquadOrderKind.Hold && squad.Encirclement == Encirclement.None
                && squad.DisorderTicks == 0 && morale < maxMorale
                && NearestEnemySoldier(squad.Anchor, squad.Side, FleeSearchRadius, current: true) < 0)
            {
                morale += ReformBonus;
            }
        }

        if (OwnGeneralAtFront(squad))
            morale += FrontMorale;

        int remaining = squad.Order == SquadOrderKind.Extract ? squad.Survivors : squad.Alive;
        if (remaining * 4 < squad.SoldierCount)
            morale -= PressurePenalty;
        else if (remaining * 2 < squad.SoldierCount)
            morale -= StrainPenalty;

        return Fix64.Clamp(morale, Fix64.Zero, maxMorale);
    }
}
