using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle.Ai;

public sealed partial class BattleAi
{
    private const int ScreenMemory = 2 * SimClock.BattleTicksPerSecond;
    private static readonly Fix64 ScreenRadiusSquared = Fix64.FromInt(24 * 24);
    private static readonly Fix64 ScreenLaneSquared = Fix64.FromInt(7 * 7);
    private static readonly Fix64 ScreenLeashSquared = Fix64.FromInt(18 * 18);
    private static readonly Fix64 ScreenOffset = Fix64.FromInt(5);
    private static readonly Fix64 ScreenArrivalSquared = Fix64.FromFraction(9, 4);

    private readonly record struct ReserveScreen(int HorseId, int GuardedId, FixVec2 Home, FixVec2 Post, int SeenAt);

    private ReserveScreen? _reserveScreen;
    private readonly List<FixVec2> _screenRoute = new();

    private bool TryScreenFlank(BattleWorld world, Squad reserve, int tick, out SimCommand? order)
    {
        order = null;
        if (reserve.Morale <= LowMorale || reserve.Alive * 2 < reserve.SoldierCount
            || (_reserveScreen is null && tick >= ReserveLimit))
        {
            return false;
        }

        FixVec2 home = _reserveScreen?.Home ?? reserve.Anchor;
        if (FindFlankScreen(world, reserve, home, tick) is { } screen)
        {
            _reserveScreen = screen;
            order = ScreenPostOrder(reserve, screen.Post, tick);
            return true;
        }

        if (_reserveScreen is not { } last)
        {
            return false;
        }

        if (tick - last.SeenAt < ScreenMemory && world.Squads[last.GuardedId].IsFighting)
        {
            order = ScreenPostOrder(reserve, last.Post, tick);
            return true;
        }

        if (tick >= ReserveLimit || (reserve.Order == SquadOrderKind.Hold
            && FixVec2.DistanceSquared(reserve.Anchor, home) <= ScreenArrivalSquared))
        {
            return false;
        }

        order = MoveOrder(reserve, home, tick);
        return true;
    }

    private SimCommand? ScreenPostOrder(Squad reserve, FixVec2 post, int tick)
    {
        if (FixVec2.DistanceSquared(reserve.Anchor, post) <= ScreenArrivalSquared)
        {
            return reserve.Order == SquadOrderKind.Hold ? null : FieldCommand(reserve, SquadOrderKind.Hold, tick);
        }

        return reserve.Order == SquadOrderKind.MoveTo && FixVec2.DistanceSquared(reserve.TargetPosition, post) <= WingDriftSquared
            ? null : MoveOrder(reserve, post, tick);
    }

    private ReserveScreen? FindFlankScreen(BattleWorld world, Squad reserve, FixVec2 home, int tick)
    {
        ReserveScreen? best = null;
        Fix64 urgency = Fix64.MaxValue;
        foreach (Squad horse in world.Squads)
        {
            if (horse.Side == _side || !horse.IsFighting || horse.Hidden
                || horse.Order is not (SquadOrderKind.Attack or SquadOrderKind.MoveTo))
            {
                continue;
            }

            UnitType rider = world.UnitTypeOf(horse);
            Ground ground = world.GroundAt(horse.Anchor);
            if ((rider.Traits & UnitTraits.Mounted) == 0 || rider.Stats.IsRanged || !Battlefield.AllowsCharge(ground))
            {
                continue;
            }

            Fix64 speed = CoverMarchPace(world, horse, ground, mounted: true);
            FixVec2 heading = FixVec2.FromAngle(horse.Facing);
            foreach (Squad friend in world.Squads)
            {
                if (friend.Side != _side || friend.Id == reserve.Id || !friend.IsFighting || friend.Formation == FormationKind.Square)
                {
                    continue;
                }

                UnitType guardedUnit = world.UnitTypeOf(friend);
                if ((guardedUnit.Traits & UnitTraits.Mounted) != 0)
                {
                    continue;
                }

                FixVec2 approach = friend.Anchor - horse.Anchor;
                Fix64 ahead = FixVec2.Dot(approach, heading);
                if (approach.LengthSquared > ScreenRadiusSquared || ahead <= Fix64.Zero
                    || (approach - heading * ahead).LengthSquared > ScreenLaneSquared
                    || (!guardedUnit.Stats.IsRanged
                        && Flanking.AspectOf(horse.Anchor, friend.Anchor, friend.FacingCos, friend.FacingSin, friend.Formation) == StrikeAspect.Front))
                {
                    continue;
                }

                bool sameThreat = _reserveScreen is { } active && active.HorseId == horse.Id && active.GuardedId == friend.Id;
                FixVec2 post = friend.Anchor - approach.Normalized() * ScreenOffset;
                if (sameThreat && _reserveScreen is { } current && FixVec2.DistanceSquared(current.Post, post) <= WingDriftSquared)
                {
                    post = current.Post;
                }

                if (FixVec2.DistanceSquared(home, post) > ScreenLeashSquared || speed <= Fix64.Zero)
                {
                    continue;
                }

                Fix64 intercept = (approach.Length - ScreenOffset) / speed;
                Fix64 priority = intercept - (sameThreat ? Fix64.One : Fix64.Zero);
                if (priority < urgency && world.TryPlotFieldMarch(reserve, reserve.Anchor, post, _screenRoute, out Fix64 march)
                    && (march <= intercept || FixVec2.DistanceSquared(reserve.Anchor, post) <= ScreenArrivalSquared))
                {
                    best = new ReserveScreen(horse.Id, friend.Id, home, post, tick);
                    urgency = priority;
                }
            }
        }

        return best;
    }
}
