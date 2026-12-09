using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

/// <summary>Formation-centre estimate using the enemy formations already visible to the player.</summary>
public readonly record struct RangedExchange(int Targets, int ReturnFire)
{
    public bool HasContact => Targets > 0 || ReturnFire > 0;
}

public sealed partial class BattleWorld
{
    /// <summary>Estimates what a ranged formation could shoot and which visible formations could shoot back.</summary>
    public RangedExchange PreviewRangedExchange(Squad squad, FixVec2 position)
    {
        if (!squad.IsFighting || RangedReachAt(squad, GroundAt(position)) is not Fix64 reach)
            return default;

        bool canShoot = squad.BlindTicks == 0 && HasAmmunition(squad);
        int targets = 0;
        int returnFire = 0;
        Fix64 reachSquared = reach * reach;
        foreach (Squad enemy in _squads)
        {
            if (enemy.Side == squad.Side || enemy.Hidden || enemy.Alive <= 0)
                continue;

            Fix64 distance = FixVec2.DistanceSquared(position, enemy.Anchor);
            if (distance <= PointBlankSquared)
                continue;

            if (canShoot && distance <= reachSquared)
                targets++;

            if (ObservedArcherRange(enemy) is Fix64 enemyReach && distance <= enemyReach * enemyReach)
            {
                returnFire++;
            }
        }

        return new RangedExchange(targets, returnFire);
    }

    internal Fix64? ObservedArcherRange(Squad squad) =>
        squad.IsFighting && squad.Alive > 0 && !squad.Hidden && squad.BlindTicks == 0
        && squad.Order != SquadOrderKind.BurnEngine && RangedReachAt(squad, GroundAt(squad.Anchor)) is Fix64 reach
        && HasAmmunition(squad) ? reach : null;
}
