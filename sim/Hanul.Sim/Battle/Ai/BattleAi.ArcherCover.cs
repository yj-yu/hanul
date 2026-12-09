using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle.Ai;

public sealed partial class BattleAi
{
    private static readonly Fix64 ArcherChargeAlarmSquared = Fix64.FromInt(18 * 18);
    private static readonly Fix64 ArcherChargeLaneSquared = Fix64.FromInt(5 * 5);
    private static readonly Fix64 ArcherScreenRangeSquared = Fix64.FromInt(12 * 12);
    private static readonly Fix64 BehindScreenDistance = Fix64.FromInt(4);

    private bool TryArcherCover(BattleWorld world, Squad archers, int tick, out SimCommand? order)
    {
        order = null;
        Squad? horse = ArcherChargeThreat(world, archers);
        if (horse is null)
        {
            return false;
        }

        FixVec2 approach = archers.Anchor - horse.Anchor;
        Fix64 approachSquared = approach.LengthSquared;
        Fix64 horsePace = CoverMarchPace(world, horse, world.GroundAt(horse.Anchor), mounted: true);
        Fix64 bestTime = Fix64.MaxValue;
        FixVec2? bestPost = null;
        foreach (Squad guard in world.Squads)
        {
            if (guard.Side != _side || guard.State != SquadState.Steady || guard.Alive < 6
                || guard.Alive * 2 < guard.SoldierCount || guard.Morale <= LowMorale
                || guard.Order is not (SquadOrderKind.Hold or SquadOrderKind.Attack)
                || FixVec2.DistanceSquared(guard.Anchor, archers.Anchor) > ArcherScreenRangeSquared
                || !IsFootMelee(world, guard)
                || (guard.Formation != FormationKind.Square && (world.UnitTypeOf(guard).Traits & UnitTraits.AntiCavalry) == 0))
            {
                continue;
            }

            FixVec2 fromHorse = guard.Anchor - horse.Anchor;
            Fix64 along = FixVec2.Dot(fromHorse, approach);
            Fix64 reach = world.UnitTypeOf(guard).Stats.Range;
            Fix64 screenWidth = FormationLayout.Spacing(guard.Formation) * Fix64.FromFraction(guard.Width - 1, 2) + reach;
            if (along > Fix64.Zero && along < approachSquared
                && FixVec2.DistanceToSegmentSquared(guard.Anchor, horse.Anchor, archers.Anchor) <= screenWidth * screenWidth)
            {
                if (archers.Order != SquadOrderKind.Hold)
                {
                    order = FieldCommand(archers, SquadOrderKind.Hold, tick);
                }
                return true;
            }

            FixVec2 post = ClampFieldPoint(world, guard.Anchor + fromHorse.Normalized() * BehindScreenDistance);
            FixVec2 march = post - archers.Anchor;
            if (FixVec2.Dot(march, approach) < Fix64.Zero || march.LengthSquared > ArcherScreenRangeSquared)
            {
                continue;
            }

            Ground midpoint = world.GroundAt(archers.Anchor + march * Fix64.Half);
            Ground destination = world.GroundAt(post);
            if (midpoint is Ground.Water or Ground.Gate or Ground.Wall || destination is Ground.Water or Ground.Gate or Ground.Wall)
            {
                continue;
            }

            Fix64 pace = CoverMarchPace(world, archers, midpoint, mounted: false);
            if (pace <= Fix64.Zero)
            {
                continue;
            }

            Fix64 seconds = march.Length / pace;
            Fix64 closingPace = Fix64.Max(pace, horsePace - pace / 2);
            Fix64 chargeSeconds = (approach.Length - Fix64.FromInt(3)) / closingPace;
            bool committed = archers.Order == SquadOrderKind.MoveTo
                && FixVec2.DistanceSquared(archers.TargetPosition, post) <= WingDriftSquared;
            if (seconds < bestTime && (committed || seconds <= chargeSeconds))
            {
                bestTime = seconds;
                bestPost = post;
            }
        }

        if (bestPost is not FixVec2 destinationPost)
        {
            return false;
        }

        if (archers.Order != SquadOrderKind.MoveTo
            || FixVec2.DistanceSquared(archers.TargetPosition, destinationPost) > WingDriftSquared)
        {
            order = MoveOrder(archers, destinationPost, tick);
        }
        return true;
    }

    private Squad? ArcherChargeThreat(BattleWorld world, Squad archers)
    {
        Squad? threat = null;
        Fix64 closest = ArcherChargeAlarmSquared;
        foreach (Squad horse in world.Squads)
        {
            if (horse.Side == _side || !horse.IsFighting || horse.Hidden
                || horse.Order is not (SquadOrderKind.MoveTo or SquadOrderKind.Attack))
            {
                continue;
            }

            FixVec2 approach = archers.Anchor - horse.Anchor;
            Fix64 distance = approach.LengthSquared;
            if (distance > closest)
            {
                continue;
            }

            UnitType unit = world.UnitTypeOf(horse);
            FixVec2 heading = FixVec2.FromAngle(horse.Facing);
            Fix64 along = FixVec2.Dot(approach, heading);
            if ((unit.Traits & UnitTraits.Mounted) != 0 && !unit.Stats.IsRanged
                && along > Fix64.Zero && (approach - heading * along).LengthSquared <= ArcherChargeLaneSquared
                && (threat is null || distance < closest))
            {
                closest = distance;
                threat = horse;
            }
        }
        return threat;
    }

    private static Fix64 CoverMarchPace(BattleWorld world, Squad squad, Ground ground, bool mounted)
    {
        UnitType unit = world.UnitTypeOf(squad);
        return unit.Stats.Speed * Battlefield.SpeedFactor(ground, unit.Traits, mounted)
            * WeatherRules.SpeedFactor(world.Weather, mounted) * Flanking.SpeedFactor(squad.Formation);
    }
}
