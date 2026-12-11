using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

public readonly record struct FogShotForecast(int TicksUntilShot, bool Immediate);

public sealed partial class BattleWorld
{
    private const int CounterRefreshTicks = SimClock.BattleTicksPerSecond;
    private static readonly Fix64 CounterChargeDistanceSquared = Fix64.FromInt(8 * 8);
    private static readonly Fix64 CounterChargeLaneSquared = Fix64.FromInt(4 * 4);

    /// <summary>An eligible visible foe whose attack is an immediate reason to use this counter.</summary>
    public bool IsImmediateCounterTarget(General general, GeneralSkill skill, Squad foe)
    {
        if (skill.Kind == GeneralSkillKind.Fog)
            return PreviewFogShot(general, skill, foe) is { Immediate: true };

        return skill.Kind == GeneralSkillKind.BreakCharge && !foe.Hidden && foe.Alive > 0
            && PreviewFormationSkill(general, skill, foe).Primary
            && foe.ChargeBreakTicks <= CounterRefreshTicks && ChargeThreatensFriend(general, foe);
    }

    /// <summary>The earliest shot this formation might take if its current targets stay in range.</summary>
    public FogShotForecast? PreviewFogShot(General general, GeneralSkill skill, Squad foe)
    {
        if (skill.Kind != GeneralSkillKind.Fog || foe.Hidden || foe.Alive <= 0 || foe.BlindTicks > CounterRefreshTicks
            || !PreviewFormationSkill(general, skill, foe).Primary
            || !(IsWithinBowshot(foe, general.Position) || Squads.Any(friend => IsFightingAlly(friend, general)
                && IsWithinBowshot(foe, friend.Anchor))))
            return null;

        int earliest = int.MaxValue;
        int end = foe.FirstSoldier + foe.SoldierCount;
        for (int i = foe.FirstSoldier; i < end; i++)
        {
            ref readonly Soldier archer = ref _soldiers[i];
            if (archer.State == SoldierState.Fighting && archer.Ammo > 0)
                earliest = Math.Min(earliest, archer.Cooldown);
        }
        if (earliest == int.MaxValue)
            return null;

        // The squad's blindness and each archer's cooldown lose a tick before shots resolve.
        int next = Math.Max(0, Math.Max(earliest, foe.BlindTicks) - 1);
        int suppression = skill.Duration * SimClock.BattleTicksPerSecond;
        return new FogShotForecast(next, next <= CounterRefreshTicks && next < suppression);
    }

    /// <summary>Whether a ward would cover an imminent volley aimed at the formation as it stands now.</summary>
    public bool WouldWardIncomingVolley(General general, GeneralSkill skill, Squad squad)
    {
        if (skill.Kind != GeneralSkillKind.Bulwark || _projectiles.Count < 2 || squad.WardTicks > CounterRefreshTicks
            || !PreviewFormationSkill(general, skill, squad).Primary)
            return false;

        int until = Math.Min(CounterRefreshTicks, skill.Duration * SimClock.BattleTicksPerSecond);
        int end = squad.FirstSoldier + squad.SoldierCount;
        Fix64 left = Fix64.MaxValue, top = Fix64.MaxValue, right = Fix64.MinValue, bottom = Fix64.MinValue;
        for (int i = squad.FirstSoldier; i < end; i++)
        {
            ref readonly Soldier soldier = ref _soldiers[i];
            if (!soldier.IsAlive)
                continue;

            left = Fix64.Min(left, soldier.Position.X);
            top = Fix64.Min(top, soldier.Position.Y);
            right = Fix64.Max(right, soldier.Position.X);
            bottom = Fix64.Max(bottom, soldier.Position.Y);
        }

        int hits = 0;
        foreach (Projectile arrow in _projectiles)
        {
            // The old ward loses a tick before damage is applied, so equal times expose the unit.
            if (arrow.Side == squad.Side || arrow.TargetEngineId.HasValue || arrow.TicksLeft < squad.WardTicks || arrow.TicksLeft > until
                || arrow.Target.X < left - ImpactRadius || arrow.Target.X > right + ImpactRadius
                || arrow.Target.Y < top - ImpactRadius || arrow.Target.Y > bottom + ImpactRadius)
                continue;

            for (int i = squad.FirstSoldier; i < end; i++)
            {
                ref readonly Soldier soldier = ref _soldiers[i];
                if (!soldier.IsAlive || FixVec2.DistanceSquared(soldier.Position, arrow.Target) > ImpactRadiusSquared)
                    continue;

                if (++hits >= 2)
                    return true;
                break;
            }
        }
        return false;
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
