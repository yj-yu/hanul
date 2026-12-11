using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

public readonly record struct FogShotForecast(int TicksUntilShot, bool Immediate);
public readonly record struct ChargeImpactForecast(int TicksUntilImpact, bool Immediate);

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

        return PreviewChargeImpact(general, skill, foe) is { Immediate: true };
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

    public bool WouldWardIncomingVolley(General general, GeneralSkill skill, Squad squad) =>
        WardVolleyTicks(general, skill, squad).HasValue;

    /// <summary>Ticks until the first exposed impact of a threatening volley at the formation's current position.</summary>
    public int? WardVolleyTicks(General general, GeneralSkill skill, Squad squad)
    {
        if (skill.Kind != GeneralSkillKind.Bulwark || _projectiles.Count < 2 || squad.WardTicks > CounterRefreshTicks
            || !PreviewFormationSkill(general, skill, squad).Primary)
            return null;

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
        int firstImpact = int.MaxValue;
        foreach (Projectile arrow in _projectiles)
        {
            // The old ward loses a tick before damage is applied, so equal times expose the unit.
            if (arrow.Side == squad.Side || arrow.TargetEngineId.HasValue || arrow.TicksLeft < squad.WardTicks || arrow.TicksLeft > until
                || (hits >= 2 && arrow.TicksLeft - 1 >= firstImpact)
                || arrow.Target.X < left - ImpactRadius || arrow.Target.X > right + ImpactRadius
                || arrow.Target.Y < top - ImpactRadius || arrow.Target.Y > bottom + ImpactRadius)
                continue;

            for (int i = squad.FirstSoldier; i < end; i++)
            {
                ref readonly Soldier soldier = ref _soldiers[i];
                if (!soldier.IsAlive || FixVec2.DistanceSquared(soldier.Position, arrow.Target) > ImpactRadiusSquared)
                    continue;

                // Generals can raise a ward on the same tick the projectile lands.
                firstImpact = Math.Min(firstImpact, Math.Max(0, arrow.TicksLeft - 1));
                if (++hits >= 2 && firstImpact == 0)
                    return firstImpact;
                break;
            }
        }
        return hits >= 2 ? firstImpact : null;
    }

    internal bool IsWithinBowshot(Squad archer, FixVec2 position)
    {
        Fix64 range = UnitTypeOf(archer).Stats.Range * Battlefield.RangeFactor(GroundAt(archer.Anchor))
            * WeatherRules.RangeFactor(Weather);
        return FixVec2.DistanceSquared(archer.Anchor, position) <= range * range;
    }

    internal static bool IsChargeCounterThreat(UnitType unit) => unit.Stats.Charge > 0 && !unit.Stats.IsRanged;

    /// <summary>Estimates the first exposed charge along the current approach if the threatened units hold position.</summary>
    public ChargeImpactForecast? PreviewChargeImpact(General general, GeneralSkill skill, Squad cavalry)
    {
        if (skill.Kind != GeneralSkillKind.BreakCharge || cavalry.Hidden || cavalry.Alive <= 0
            || cavalry.Order is not (SquadOrderKind.Attack or SquadOrderKind.MoveTo)
            || !PreviewFormationSkill(general, skill, cavalry).Primary)
            return null;

        UnitType unit = UnitTypeOf(cavalry);
        if (!IsChargeCounterThreat(unit))
            return null;

        FixVec2 leg;
        if (cavalry.PathIndex < cavalry.Path.Count)
            leg = cavalry.Path[cavalry.PathIndex] - cavalry.Anchor;
        else if (cavalry.Order == SquadOrderKind.MoveTo)
            leg = cavalry.TargetPosition - cavalry.Anchor;
        else if (cavalry.TargetSquadId >= 0 && cavalry.TargetSquadId < Squads.Count
            && Squads[cavalry.TargetSquadId] is { IsFighting: true, Hidden: false } target)
            leg = target.Anchor - cavalry.Anchor;
        else
            leg = FixVec2.FromAngle(cavalry.Facing) * Fix64.FromInt(8);

        bool mounted = IsMounted(unit);
        Fix64 speed = unit.Stats.SpeedPerTick * WeatherRules.SpeedFactor(Weather, mounted) * Flanking.SpeedFactor(cavalry.Formation);
        if (speed <= Fix64.Zero || leg.LengthSquared == Fix64.Zero)
            return null;

        FixVec2 heading = leg.Normalized();
        int duration = SimClock.BattleTicks(skill.Duration);
        int firstImpact = duration;
        Consider(general.Position, unit.Stats.Range + GeneralReachSlack);
        foreach (Squad friend in Squads)
            if (IsFightingAlly(friend, general) && friend.Formation != FormationKind.Square)
                Consider(friend.Anchor, unit.Stats.Range);

        return firstImpact < duration ? new ChargeImpactForecast(firstImpact, firstImpact <= CounterRefreshTicks) : null;

        void Consider(FixVec2 position, Fix64 reach)
        {
            FixVec2 displacement = position - cavalry.Anchor;
            Fix64 ahead = FixVec2.Dot(displacement, heading);
            if (ahead <= Fix64.Zero || ahead > leg.Length + reach || displacement.LengthSquared > CounterChargeDistanceSquared
                || (displacement - heading * ahead).LengthSquared > CounterChargeLaneSquared)
                return;

            for (int i = cavalry.FirstSoldier; i < cavalry.FirstSoldier + cavalry.SoldierCount; i++)
            {
                ref readonly Soldier rider = ref _soldiers[i];
                Ground ground = GroundAt(rider.Position);
                if (rider.State != SoldierState.Fighting || !Battlefield.AllowsCharge(ground))
                    continue;

                FixVec2 gap = position - rider.Position;
                Fix64 along = FixVec2.Dot(gap, heading);
                Fix64 acrossSquared = (gap - along * heading).LengthSquared;
                if (along < -reach || acrossSquared > reach * reach)
                    continue;

                Fix64 reachAlong = Fix64.Sqrt(Fix64.Max(Fix64.Zero, reach * reach - acrossSquared));
                Fix64 approach = Fix64.Max(Fix64.Zero, along - reachAlong);
                if (!Battlefield.AllowsCharge(GroundAt(rider.Position + heading * approach * Fix64.Half))
                    || !Battlefield.AllowsCharge(GroundAt(rider.Position + heading * approach)))
                    continue;

                Fix64 pace = speed * Battlefield.SpeedFactor(ground, unit.Traits, mounted);
                int impact = Fix64.Ceiling(approach / pace).FloorToInt();
                // A rider who reaches melee before building speed or rearming stops before delivering a charged blow.
                if (impact >= firstImpact || impact < cavalry.ChargeBreakTicks - 1 || impact < rider.Cooldown - 1
                    || rider.MovingTicks + impact < ChargeTicks)
                    continue;

                firstImpact = impact;
            }
        }
    }

    private static bool IsFightingAlly(Squad friend, General general) =>
        friend.Side == general.Side && friend.IsFighting && friend.Alive > 0;
}
