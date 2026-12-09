using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

public sealed partial class BattleWorld
{
    private const int CounterRefreshTicks = SimClock.BattleTicksPerSecond;
    private static readonly Fix64 CounterChargeDistanceSquared = Fix64.FromInt(8 * 8);
    private static readonly Fix64 CounterChargeLaneSquared = Fix64.FromInt(4 * 4);

    /// <summary>An eligible visible foe whose attack is an immediate reason to use this counter.</summary>
    public bool IsImmediateCounterTarget(General general, GeneralSkill skill, Squad foe)
    {
        if (skill.Kind is not (GeneralSkillKind.Fog or GeneralSkillKind.BreakCharge) || foe.Hidden || foe.Alive <= 0
            || !PreviewFormationSkill(general, skill, foe).Primary)
            return false;

        return skill.Kind == GeneralSkillKind.Fog
            ? foe.BlindTicks <= CounterRefreshTicks && HasAmmunition(foe)
                && (IsWithinBowshot(foe, general.Position) || Squads.Any(friend => IsFightingAlly(friend, general)
                    && IsWithinBowshot(foe, friend.Anchor)))
            : foe.ChargeBreakTicks <= CounterRefreshTicks && ChargeThreatensFriend(general, foe);
    }

    internal bool IsWithinBowshot(Squad archer, FixVec2 position)
    {
        Fix64 range = UnitTypeOf(archer).Stats.Range * Battlefield.RangeFactor(GroundAt(archer.Anchor))
            * WeatherRules.RangeFactor(Weather);
        return FixVec2.DistanceSquared(archer.Anchor, position) <= range * range;
    }

    internal static bool IsChargeCounterThreat(UnitType unit) => unit.Stats.Charge > 0 && !unit.Stats.IsRanged;

    private bool ChargeThreatensFriend(General general, Squad cavalry)
    {
        if (cavalry.Order is not (SquadOrderKind.Attack or SquadOrderKind.MoveTo)
            || !Battlefield.AllowsCharge(GroundAt(cavalry.Anchor)) || !IsChargeCounterThreat(UnitTypeOf(cavalry)))
            return false;

        FixVec2 heading = cavalry.Order == SquadOrderKind.MoveTo
            ? (cavalry.TargetPosition - cavalry.Anchor).Normalized() : FixVec2.FromAngle(cavalry.Facing);
        return Threatens(general.Position) || Squads.Any(friend => IsFightingAlly(friend, general)
            && friend.Formation != FormationKind.Square && Threatens(friend.Anchor));

        bool Threatens(FixVec2 position)
        {
            FixVec2 displacement = position - cavalry.Anchor;
            Fix64 ahead = FixVec2.Dot(displacement, heading);
            return ahead > Fix64.Zero && displacement.LengthSquared <= CounterChargeDistanceSquared
                && (displacement - heading * ahead).LengthSquared <= CounterChargeLaneSquared
                && Battlefield.AllowsCharge(GroundAt(cavalry.Anchor + displacement * Fix64.Half));
        }
    }

    private static bool IsFightingAlly(Squad friend, General general) =>
        friend.Side == general.Side && friend.IsFighting && friend.Alive > 0;
}
