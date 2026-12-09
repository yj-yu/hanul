using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle.Ai;

public sealed partial class BattleAi
{
    private static readonly Fix64 ArcherChargeAlarmSquared = Fix64.FromInt(18 * 18);
    private static readonly Fix64 ArcherChargeLaneSquared = Fix64.FromInt(5 * 5);
    private static readonly Fix64 ArcherChargeContact = Fix64.FromInt(3);
    private static readonly Fix64 ArcherScreenRangeSquared = Fix64.FromInt(12 * 12);
    private static readonly Fix64 BehindScreenDistance = Fix64.FromInt(4);
    private static readonly Fix64 WoodlineDepth = Fix64.FromInt(2);

    private bool TryArcherCover(BattleWorld world, Squad archers, int tick, out SimCommand? order)
    {
        order = null;
        var threats = world.Squads.Where(horse => IsArcherChargeThreat(world, archers, horse)).ToArray();
        if (threats.Length == 0)
            return false;

        var screens = world.Squads.Where(guard => CanScreenArchers(world, archers, guard)).ToArray();
        Squad? horse = threats.Where(threat => !CoveredFrom(threat, archers.Anchor))
            .MinBy(threat => FixVec2.DistanceSquared(threat.Anchor, archers.Anchor));
        if (horse is null)
        {
            if (archers.Order != SquadOrderKind.Hold)
                order = FieldCommand(archers, SquadOrderKind.Hold, tick);
            return true;
        }

        FixVec2 approach = archers.Anchor - horse.Anchor;
        Fix64 horsePace = CoverMarchPace(world, horse, world.GroundAt(horse.Anchor), mounted: true);
        Fix64 bestTime = Fix64.MaxValue;
        FixVec2? bestPost = null;
        foreach (Squad guard in screens)
        {
            FixVec2 away = (guard.Anchor - horse.Anchor).Normalized();
            ConsiderPost(ClampFieldPoint(world, guard.Anchor + away * BehindScreenDistance));
        }

        if (bestPost is null)
        {
            // Search behind and to either side for woods that break the charge before it reaches the bow line.
            Fix64 retreatHeading = approach.Angle();
            for (int turn = -2; turn <= 2; turn++)
            {
                FixVec2 direction = FixVec2.FromAngle(retreatHeading + Fix64.Pi * turn / 4);
                for (int distance = 2; distance <= 8; distance += 2)
                {
                    FixVec2 post = ClampFieldPoint(world, archers.Anchor + direction * Fix64.FromInt(distance));
                    if (world.GroundAt(post) == Ground.Forest)
                        ConsiderPost(post);
                }
            }
        }

        if (bestPost is not FixVec2 destinationPost)
        {
            return false;
        }

        if (!CommittedTo(destinationPost))
        {
            order = MoveOrder(archers, destinationPost, tick);
        }
        return true;

        bool CoveredFrom(Squad threat, FixVec2 post) =>
            screens.Any(guard => ScreensCharge(world, guard, threat, post)) || WoodsBreakCharge(world, threat, post);

        bool CommittedTo(FixVec2 post) => archers.Order == SquadOrderKind.MoveTo
            && FixVec2.DistanceSquared(archers.TargetPosition, post) <= WingDriftSquared
            && threats.All(threat => CoveredFrom(threat, archers.TargetPosition));

        void ConsiderPost(FixVec2 post)
        {
            FixVec2 march = post - archers.Anchor;
            if (FixVec2.Dot(march, approach) < -Fix64.Half || march.LengthSquared > ArcherScreenRangeSquared)
                return;

            Fix64 distance = march.Length;
            int checkpoints = Math.Max(1, distance.FloorToInt() + 1);
            Fix64 seconds = Fix64.Zero;
            for (int step = 1; step <= checkpoints; step++)
            {
                Ground ground = world.GroundAt(archers.Anchor + march * Fix64.FromFraction(step, checkpoints));
                if (ground is Ground.Water or Ground.Gate or Ground.Wall or Ground.Cliff)
                    return;

                Fix64 pace = CoverMarchPace(world, archers, ground, mounted: false);
                if (pace <= Fix64.Zero)
                    return;
                seconds += distance / checkpoints / pace;
            }

            if (seconds >= bestTime || !threats.All(threat => CoveredFrom(threat, post)))
                return;

            Fix64 averagePace = seconds > Fix64.Zero ? distance / seconds : Fix64.One;
            Fix64 closingPace = Fix64.Max(averagePace, horsePace - averagePace / 2);
            Fix64 chargeSeconds = (approach.Length - ArcherChargeContact) / closingPace;
            if (seconds <= chargeSeconds || CommittedTo(post))
            {
                bestTime = seconds;
                bestPost = post;
            }
        }
    }

    private static bool WoodsBreakCharge(BattleWorld world, Squad horse, FixVec2 post)
    {
        if (world.GroundAt(post) != Ground.Forest)
            return false;

        FixVec2 towardsHorse = (horse.Anchor - post).Normalized() * WoodlineDepth;
        return world.GroundAt(post + towardsHorse * Fix64.Half) == Ground.Forest
            && world.GroundAt(post + towardsHorse) == Ground.Forest;
    }

    private bool CanScreenArchers(BattleWorld world, Squad archers, Squad guard) =>
        guard.Side == _side && guard.State == SquadState.Steady && guard.Alive >= 6
        && guard.Alive * 2 >= guard.SoldierCount && guard.Morale > LowMorale
        && guard.Order is (SquadOrderKind.Hold or SquadOrderKind.Attack)
        && FixVec2.DistanceSquared(guard.Anchor, archers.Anchor) <= ArcherScreenRangeSquared
        && IsFootMelee(world, guard)
        && (guard.Formation == FormationKind.Square || (world.UnitTypeOf(guard).Traits & UnitTraits.AntiCavalry) != 0);

    private static bool ScreensCharge(BattleWorld world, Squad guard, Squad horse, FixVec2 post)
    {
        FixVec2 approach = post - horse.Anchor;
        Fix64 along = FixVec2.Dot(guard.Anchor - horse.Anchor, approach);
        Fix64 reach = world.UnitTypeOf(guard).Stats.Range;
        Fix64 screenWidth = FormationLayout.Spacing(guard.Formation) * Fix64.FromFraction(guard.Width - 1, 2) + reach;
        return along > Fix64.Zero && along < approach.LengthSquared
            && FixVec2.DistanceToSegmentSquared(guard.Anchor, horse.Anchor, post) <= screenWidth * screenWidth;
    }

    private bool IsArcherChargeThreat(BattleWorld world, Squad archers, Squad horse)
    {
        if (horse.Side == _side || !horse.IsFighting || horse.Hidden
            || horse.Order is not (SquadOrderKind.MoveTo or SquadOrderKind.Attack))
            return false;

        FixVec2 approach = archers.Anchor - horse.Anchor;
        UnitType unit = world.UnitTypeOf(horse);
        if (approach.LengthSquared > ArcherChargeAlarmSquared || (unit.Traits & UnitTraits.Mounted) == 0 || unit.Stats.IsRanged)
            return false;

        if (horse.Order == SquadOrderKind.Attack)
            return InChargeLane(FixVec2.FromAngle(horse.Facing), Fix64.MaxValue);

        // A movement order can end short or take a detour first. Check the riders' current approach.
        FixVec2 waypoint = horse.PathGoal == horse.TargetPosition && (uint)horse.PathIndex < (uint)horse.Path.Count
            ? horse.Path[horse.PathIndex] : horse.TargetPosition;
        FixVec2 march = waypoint - horse.Anchor;
        return InChargeLane(march.Normalized(), march.Length + ArcherChargeContact);

        bool InChargeLane(FixVec2 heading, Fix64 reach)
        {
            Fix64 along = FixVec2.Dot(approach, heading);
            return along > Fix64.Zero && along <= reach
                && (approach - heading * along).LengthSquared <= ArcherChargeLaneSquared;
        }
    }

    private static Fix64 CoverMarchPace(BattleWorld world, Squad squad, Ground ground, bool mounted)
    {
        UnitType unit = world.UnitTypeOf(squad);
        return unit.Stats.Speed * Battlefield.SpeedFactor(ground, unit.Traits, mounted)
            * WeatherRules.SpeedFactor(world.Weather, mounted) * Flanking.SpeedFactor(squad.Formation);
    }
}
