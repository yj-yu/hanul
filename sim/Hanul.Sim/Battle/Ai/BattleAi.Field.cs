using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle.Ai;

public sealed partial class BattleAi
{
    private static readonly Fix64 ContactSquared = Fix64.FromInt(9 * 9);
    private static readonly Fix64 RegroupClearSquared = Fix64.FromInt(13 * 13);
    private static readonly Fix64 SupportSquared = Fix64.FromInt(24 * 24);
    private static readonly Fix64 LowMorale = Fix64.FromInt(32);
    private static readonly Fix64 ReadyMorale = Fix64.FromInt(47);
    private const int ReserveLimit = SimClock.BattleTicksPerSecond * 22;
    private const int WithdrawalLimit = SimClock.BattleTicksPerSecond * 6;
    private const int RegroupLimit = SimClock.BattleTicksPerSecond * 13;

    private int _reserveId;
    private bool _reserveReleased;
    private readonly Dictionary<int, int> _regrouping = new();
    private readonly HashSet<int> _hasWithdrawn = new();
    private readonly List<(int EnemyId, FixVec2 Wing)> _fieldFlanks = new();

    private bool TryFieldOrder(BattleWorld world, Squad squad, int tick, out SimCommand? order)
    {
        order = null;
        if (_reserveId == -2)
        {
            _reserveId = PickReserve(world);
        }

        Squad? enemy = NearestEnemyAnchor(world, squad);
        if (squad.Id == _reserveId && !_reserveReleased)
        {
            bool infantryContact = enemy is not null && FixVec2.DistanceSquared(squad.Anchor, enemy.Anchor) <= ContactSquared
                && (world.UnitTypeOf(enemy).Traits & UnitTraits.Mounted) == 0;
            if (!infantryContact && TryScreenFlank(world, squad, tick, out order))
            {
                return true;
            }

            _reserveScreen = null;
            Squad? relief = ReinforcementTarget(world, squad);
            if (!ReleaseReserve(world, squad, enemy, relief, tick))
            {
                return true;
            }

            _reserveReleased = true;
            // Cover the point where the line is giving, unless an enemy is already on the reserve.
            Squad? target = enemy is not null && FixVec2.DistanceSquared(squad.Anchor, enemy.Anchor) <= ContactSquared
                ? enemy : relief ?? enemy;
            order = FieldAttack(squad, target, tick);
            return true;
        }

        if (_regrouping.TryGetValue(squad.Id, out int started))
        {
            bool pressed = enemy is not null && FixVec2.DistanceSquared(squad.Anchor, enemy.Anchor) <= RegroupClearSquared;
            int elapsed = tick - started;
            Fix64 ready = Fix64.Min(Advisor is { } advisor ? Fix64.FromInt(advisor.ReturnMorale) : ReadyMorale,
                Fix64.FromInt(world.UnitTypeOf(squad).Stats.Morale));
            if (enemy is null || elapsed >= RegroupLimit || (pressed && elapsed >= WithdrawalLimit)
                || (!pressed && squad.Morale >= ready))
            {
                _regrouping.Remove(squad.Id);
                SquadOrderCommand rally = FieldAttack(squad, enemy, tick);
                if (Advisor.HasValue && !pressed && squad.Morale >= ready)
                    Explain(rally, squad, BattleAdviceKind.Rally, ready.FloorToInt());
                order = rally;
            }
            else
            {
                SquadOrderKind desired = pressed ? SquadOrderKind.Retreat : SquadOrderKind.Hold;
                if (squad.Order != desired)
                {
                    order = FieldCommand(squad, desired, tick);
                }
            }

            return true;
        }

        bool activelyFeigning = _feignUntil.TryGetValue(squad.Id, out int until) && tick <= until;
        Fix64 retreat = Advisor is { } leader ? Fix64.FromInt(leader.RetreatMorale) : LowMorale;
        if (!activelyFeigning && enemy is not null && squad.IsFighting && squad.Encirclement != Encirclement.Trapped
            && squad.Morale <= retreat && squad.Alive * 3 >= squad.SoldierCount
            && FixVec2.DistanceSquared(squad.Anchor, enemy.Anchor) <= ContactSquared
            && !_hasWithdrawn.Contains(squad.Id)
            && world.Squads.Any(friend => friend.Id != squad.Id && friend.Side == _side && friend.IsFighting
                && friend.Morale > retreat && !_regrouping.ContainsKey(friend.Id)
                && FixVec2.DistanceSquared(friend.Anchor, squad.Anchor) <= SupportSquared))
        {
            _hasWithdrawn.Add(squad.Id);
            _regrouping.Add(squad.Id, tick);
            SquadOrderCommand withdraw = FieldCommand(squad, SquadOrderKind.Retreat, tick);
            Explain(withdraw, squad, BattleAdviceKind.Withdraw, retreat.FloorToInt());
            order = withdraw;
            return true;
        }

        UnitType unit = world.UnitTypeOf(squad);
        if (enemy is not null && FixVec2.DistanceSquared(squad.Anchor, enemy.Anchor) > MeleeLockRadiusSquared
            && unit.Stats.IsRanged && (unit.Traits & UnitTraits.Mounted) == 0 && world.HasAmmunition(squad)
            && TryArcherCover(world, squad, tick, out order))
        {
            return true;
        }

        if (!activelyFeigning && enemy is not null && (unit.Stats.IsRanged || (unit.Traits & UnitTraits.AntiCavalry) != 0))
        {
            Squad? target = MatchTarget(world, squad, unit, enemy);
            if (target is not null)
            {
                if (squad.Order != SquadOrderKind.Attack || squad.TargetSquadId != target.Id)
                {
                    order = FieldAttack(squad, target, tick);
                }

                return true;
            }

            if (squad.Order == SquadOrderKind.Attack && squad.TargetSquadId >= 0)
            {
                order = FieldAttack(squad, null, tick);
                return true;
            }
        }

        return false;
    }

    private int PickReserve(BattleWorld world)
    {
        if (world.Squads.Count(s => s.Side == _side && s.IsFighting) < 4)
        {
            return -1;
        }

        return world.Squads.Where(s => s.Side == _side && s.IsFighting && IsFootMelee(world, s))
            .OrderByDescending(s => world.UnitTypeOf(s).Stats.Defense + ((world.UnitTypeOf(s).Traits & UnitTraits.AntiCavalry) != 0 ? 4 : 0))
            .ThenByDescending(s => s.Alive)
            .Select(s => s.Id).DefaultIfEmpty(-1).First();
    }

    private bool ReleaseReserve(BattleWorld world, Squad reserve, Squad? nearest, Squad? relief, int tick) =>
        tick >= ReserveLimit || (nearest is not null && FixVec2.DistanceSquared(reserve.Anchor, nearest.Anchor) <= ContactSquared)
        || relief is not null
        || world.Squads.Count(s => s.Side == _side && s.Id != reserve.Id && s.IsFighting) < 2;

    private Squad? ReinforcementTarget(BattleWorld world, Squad reserve)
    {
        Squad? target = null;
        int worst = 0;
        foreach (Squad friend in world.Squads)
        {
            if (friend.Id == reserve.Id || friend.Side != _side || !friend.IsFighting
                || FixVec2.DistanceSquared(friend.Anchor, reserve.Anchor) > FlankSearchSquared)
            {
                continue;
            }

            Squad? threat = NearestEnemyAnchor(world, friend);
            if (threat is null || FixVec2.DistanceSquared(friend.Anchor, threat.Anchor) > ContactSquared)
            {
                continue;
            }

            int pressure = (friend.Morale <= LowMorale ? 2 : 0)
                + (friend.Alive * 4 < friend.SoldierCount * 3 ? 2 : 0)
                + (threat.Alive * 4 > friend.Alive * 5 ? 1 : 0)
                + (friend.Encirclement != Encirclement.None ? 2 : 0);
            if (pressure > worst)
            {
                target = threat;
                worst = pressure;
            }
        }

        return target;
    }

    private Squad? MatchTarget(BattleWorld world, Squad squad, UnitType unit, Squad nearest)
    {
        if (unit.Stats.IsRanged && !world.HasAmmunition(squad))
        {
            return null;
        }

        Fix64 range = unit.Stats.IsRanged ? unit.Stats.Range : Fix64.FromInt(16);
        Fix64 rangeSquared = range * range;
        Fix64 bestScore = Fix64.MinValue;
        Ground from = world.GroundAt(squad.Anchor);
        Squad? target = null;
        foreach (Squad foe in world.Squads)
        {
            if (foe.Side == _side || !foe.IsFighting || foe.Hidden)
            {
                continue;
            }

            Fix64 distance = FixVec2.DistanceSquared(foe.Anchor, squad.Anchor);
            UnitType other = world.UnitTypeOf(foe);
            if (distance > rangeSquared || (!unit.Stats.IsRanged && (other.Traits & UnitTraits.Mounted) == 0))
            {
                continue;
            }

            Fix64 preference = unit.Stats.IsRanged
                ? Battlefield.CoverFactor(from, world.GroundAt(foe.Anchor), other.Traits) * 4
                : Fix64.FromInt(2);
            Fix64 score = preference - distance / rangeSquared;
            if (foe.Id == squad.TargetSquadId)
            {
                score += Fix64.FromFraction(1, 5);
            }

            if (score > bestScore)
            {
                target = foe;
                bestScore = score;
            }
        }

        // Don't chase cavalry away from an enemy already in melee with the pikes.
        return !unit.Stats.IsRanged && FixVec2.DistanceSquared(nearest.Anchor, squad.Anchor) <= MeleeLockRadiusSquared ? nearest : target;
    }

    private Fix64 FlankCost(BattleWorld world, Squad squad, Squad enemy, UnitType unit, FixVec2 wing, bool mounted)
    {
        if (FixVec2.DistanceSquared(wing, enemy.Anchor) < ContactSquared
            || Flanking.AspectOf(wing, enemy.Anchor, enemy.FacingCos, enemy.FacingSin, enemy.Formation) == StrikeAspect.Front)
        {
            return Fix64.MaxValue;
        }

        FixVec2 approach = wing - squad.Anchor;
        Fix64 cost = approach.Length;
        for (int i = 1; i <= 4; i++)
        {
            Ground ground = world.GroundAt(squad.Anchor + approach * Fix64.FromFraction(i, 4));
            if (i == 4 && (ground is Ground.Water or Ground.Wall or Ground.Gate or Ground.Cliff || (mounted && !Battlefield.AllowsCharge(ground))))
            {
                return Fix64.MaxValue;
            }

            cost += (Fix64.One - Battlefield.SpeedFactor(ground, unit.Traits, mounted)) * 16;
            if (!mounted && ground == Ground.Forest)
            {
                cost -= Fix64.FromInt(4);
            }
        }

        if (world.IsSiege)
        {
            return cost;
        }

        int following = _fieldFlanks.Count(plan => plan.EnemyId == enemy.Id
            && FixVec2.DistanceSquared(plan.Wing, wing) <= WingDriftSquared);
        cost += Fix64.FromInt(9 * Math.Min(following, 2));

        // A comparable alternative shouldn't turn around a squad already making its way to the wing.
        if (squad.Order == SquadOrderKind.MoveTo && FixVec2.DistanceSquared(squad.TargetPosition, wing) <= WingDriftSquared)
        {
            cost -= Fix64.FromInt(2);
        }

        return mounted ? cost + PikeScreenCost(world, squad, enemy, wing) : cost;
    }

    private static Fix64 PikeScreenCost(BattleWorld world, Squad rider, Squad target, FixVec2 wing)
    {
        Fix64 risk = Fix64.Zero;
        foreach (Squad guard in world.Squads)
        {
            if (guard.Side == rider.Side || guard.Id == target.Id || !guard.IsFighting || guard.Hidden
                || (world.UnitTypeOf(guard).Traits & UnitTraits.AntiCavalry) == 0)
            {
                continue;
            }

            Fix64 radius = Fix64.FromInt(3 + Math.Min(5, (guard.Width + 1) / 2));
            Fix64 distanceSquared = Fix64.Min(DistanceToLegSquared(guard.Anchor, rider.Anchor, wing),
                DistanceToLegSquared(guard.Anchor, wing, target.Anchor));
            if (distanceSquared >= radius * radius)
            {
                continue;
            }

            Fix64 coverage = Fix64.One - distanceSquared / (radius * radius);
            Fix64 strength = Fix64.FromInt(12 + Math.Min(24, guard.Alive));
            if (guard.Order is SquadOrderKind.MoveTo or SquadOrderKind.Retreat || guard.State == SquadState.Wavering)
            {
                strength /= 2;
            }
            risk = Fix64.Max(risk, strength * coverage);
        }
        return risk;
    }

    private static Fix64 DistanceToLegSquared(FixVec2 point, FixVec2 from, FixVec2 to)
    {
        FixVec2 leg = to - from;
        Fix64 lengthSquared = leg.LengthSquared;
        if (lengthSquared <= Fix64.Zero)
        {
            return FixVec2.DistanceSquared(point, from);
        }

        Fix64 along = Fix64.Clamp(FixVec2.Dot(point - from, leg) / lengthSquared, Fix64.Zero, Fix64.One);
        return FixVec2.DistanceSquared(point, from + leg * along);
    }

    private static StrikeAspect FlankingAspect(Squad friend, Squad enemy) =>
        Flanking.AspectOf(friend.Anchor, enemy.Anchor, enemy.FacingCos, enemy.FacingSin, enemy.Formation);

    private static FixVec2 ClampFieldPoint(BattleWorld world, FixVec2 point)
    {
        Fix64 edge = Fix64.FromInt(world.FieldSize - 1);
        return new FixVec2(Fix64.Clamp(point.X, Fix64.One, edge), Fix64.Clamp(point.Y, Fix64.One, edge));
    }

    private SquadOrderCommand FieldAttack(Squad squad, Squad? target, int tick) =>
        FieldCommand(squad, SquadOrderKind.Attack, tick, target?.Id ?? -1);

    private SquadOrderCommand FieldCommand(Squad squad, SquadOrderKind order, int tick, int target = -1) => new()
    {
        Tick = tick, PlayerId = _playerId, Sequence = _sequence++, SquadId = squad.Id, Order = order, TargetSquadId = target,
    };
}
