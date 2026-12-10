using Hanul.Sim.Content;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

public readonly record struct FieldScreenApproach(int Attacker, int Guarded, FixVec2 Post, Fix64 EnemySeconds);

public sealed partial class BattleWorld
{
    private static readonly Fix64 ScreenRadiusSquared = Fix64.FromInt(24 * 24);
    private static readonly Fix64 ScreenLaneSquared = Fix64.FromInt(7 * 7);
    private static readonly Fix64 ScreenOffset = Fix64.FromInt(5);

    /// <summary>The visible horsemen who will reach a guarded formation’s screen first.</summary>
    public FieldScreenApproach? FirstFieldScreenThreat(Squad guarded)
    {
        if (IsSiege || !guarded.IsFighting)
            return null;

        FieldScreenApproach? first = null;
        foreach (Squad enemy in Squads)
        {
            if (FieldScreenAgainst(enemy, guarded) is { } approach
                && (first is null || approach.EnemySeconds < first.Value.EnemySeconds))
                first = approach;
        }
        return first;
    }

    /// <summary>Projects a visible mounted approach to the position a screen would have to hold.</summary>
    public FieldScreenApproach? FieldScreenAgainst(Squad horse, Squad guarded)
    {
        if (IsSiege || horse.Side == guarded.Side || !horse.IsFighting || horse.Hidden || !guarded.IsFighting
            || horse.Order is not (SquadOrderKind.Attack or SquadOrderKind.MoveTo) || guarded.Formation == FormationKind.Square)
        {
            return null;
        }

        UnitType rider = UnitTypeOf(horse);
        UnitType foot = UnitTypeOf(guarded);
        Ground ground = GroundAt(horse.Anchor);
        if ((rider.Traits & UnitTraits.Mounted) == 0 || rider.Stats.IsRanged || !Battlefield.AllowsCharge(ground)
            || (foot.Traits & UnitTraits.Mounted) != 0)
        {
            return null;
        }

        FixVec2 approach = guarded.Anchor - horse.Anchor;
        FixVec2 heading = FixVec2.FromAngle(horse.Facing);
        Fix64 ahead = FixVec2.Dot(approach, heading);
        if (approach.LengthSquared > ScreenRadiusSquared || ahead <= Fix64.Zero
            || (approach - heading * ahead).LengthSquared > ScreenLaneSquared
            || (!foot.Stats.IsRanged
                && Flanking.AspectOf(horse.Anchor, guarded.Anchor, guarded.FacingCos, guarded.FacingSin, guarded.Formation) == StrikeAspect.Front))
        {
            return null;
        }

        Fix64 speed = FieldMarchPace(horse, ground, mounted: true);
        if (speed <= Fix64.Zero)
            return null;

        FixVec2 post = guarded.Anchor - approach.Normalized() * ScreenOffset;
        return new FieldScreenApproach(horse.Id, guarded.Id, post, (approach.Length - ScreenOffset) / speed);
    }

    internal Fix64 FieldMarchPace(Squad squad, Ground ground, bool mounted)
    {
        UnitType unit = UnitTypeOf(squad);
        return unit.Stats.Speed * Battlefield.SpeedFactor(ground, unit.Traits, mounted)
            * WeatherRules.SpeedFactor(Weather, mounted) * Flanking.SpeedFactor(squad.Formation);
    }
}
