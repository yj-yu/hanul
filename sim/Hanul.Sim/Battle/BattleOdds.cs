using Hanul.Sim.Content;

namespace Hanul.Sim.Battle;

/// <summary>How an attack is likely to go, read before the order is given (ui-principles 6).</summary>
public enum OddsVerdict
{
    /// <summary>The attackers should lose.</summary>
    Unfavourable,

    /// <summary>Too close to call.</summary>
    Even,

    /// <summary>The attackers should win.</summary>
    Favourable,
}

/// <summary>Why a match-up leans one way: the rules that the estimate saw at work.</summary>
[Flags]
public enum OddsReason
{
    None = 0,

    /// <summary>Our pikes face their horse.</summary>
    PikesOnHorse = 1,

    /// <summary>Our horse would run onto their pikes.</summary>
    HorseOnPikes = 2,

    /// <summary>Our riders charge home.</summary>
    Charge = 4,

    /// <summary>Our shots pierce their armour.</summary>
    Piercing = 8,

    /// <summary>We outnumber them two to one or more.</summary>
    Numbers = 16,

    /// <summary>They outnumber us two to one or more.</summary>
    Outnumbered = 32,

    /// <summary>Their morale is shaken.</summary>
    TheyWaver = 64,

    /// <summary>Our morale is shaken.</summary>
    WeWaver = 128,
}

/// <summary>One side of an estimate: a unit type, how many still stand and their morale.</summary>
public readonly record struct OddsSide(UnitType Unit, int Alive, int Morale);

/// <summary>An estimate of an attack: the attackers' share of the strength in percent, the verdict and the reasons.</summary>
public readonly record struct BattleOdds(int Percent, OddsVerdict Verdict, OddsReason Reasons);

/// <summary>
/// A quick, deterministic estimate of one side attacking another, for the client to show before an order. It uses the
/// same blow formulas as the battle (<see cref="BattleWorld.MeleeDamage"/>, <see cref="BattleWorld.ShotDamage"/>) with an
/// average roll and a Lanchester square law (strength grows with the square of the numbers), weighted by morale.
/// It reads the world and changes nothing.
/// </summary>
public static class BattleOddsEstimator
{
    /// <summary>The average of the 0..3 melee and shot roll, rounded up.</summary>
    private const int AverageRoll = 2;

    /// <summary>Estimates <paramref name="attackers"/> (one or more squads) falling on <paramref name="defender"/>.</summary>
    public static BattleOdds Estimate(BattleWorld world, IReadOnlyList<Squad> attackers, Squad defender)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(attackers);
        ArgumentNullException.ThrowIfNull(defender);
        var sides = new List<OddsSide>(attackers.Count);
        foreach (Squad squad in attackers)
        {
            if (squad.IsFighting && squad.Alive > 0)
            {
                sides.Add(new OddsSide(world.UnitTypeAt(squad.UnitIndex), squad.Alive, squad.Morale.FloorToInt()));
            }
        }

        return Estimate(sides, new OddsSide(world.UnitTypeAt(defender.UnitIndex), defender.IsFighting ? defender.Alive : 0, defender.Morale.FloorToInt()));
    }

    /// <summary>The same estimate from unit types and numbers alone.</summary>
    public static BattleOdds Estimate(IReadOnlyList<OddsSide> attackers, OddsSide defender)
    {
        ArgumentNullException.ThrowIfNull(attackers);
        UnitType them = defender.Unit;
        OddsReason reasons = OddsReason.None;

        // Sums over the attackers, weighted by men: blows dealt, blows taken, hit points and morale.
        long men = 0;
        long dealt = 0;
        long taken = 0;
        long hp = 0;
        long morale = 0;
        foreach (OddsSide squad in attackers)
        {
            if (squad.Alive <= 0)
            {
                continue;
            }

            UnitType us = squad.Unit;
            bool rider = us.Stats.Charge > 0;
            int give = us.Stats.IsRanged ? BattleWorld.ShotDamage(us, them, AverageRoll) : BattleWorld.MeleeDamage(us, them, rider, AverageRoll);
            int take = them.Stats.IsRanged ? BattleWorld.ShotDamage(them, us, AverageRoll) : BattleWorld.MeleeDamage(them, us, false, AverageRoll);
            men += squad.Alive;
            dealt += (long)give * squad.Alive;
            taken += (long)take * squad.Alive;
            hp += (long)us.Stats.Hp * squad.Alive;
            morale += (long)squad.Morale * squad.Alive;
            reasons |= Lean(us, them, rider);
        }

        if (men == 0 || defender.Alive <= 0)
        {
            return men == 0 ? new BattleOdds(0, OddsVerdict.Unfavourable, reasons) : new BattleOdds(100, OddsVerdict.Favourable, reasons);
        }

        // Lanchester's square law: a side's strength is its men squared times the share of a foe it fells per blow.
        long foes = defender.Alive;
        long ourMorale = Math.Max(1, morale / men);
        long theirMorale = Math.Max(1, defender.Morale);
        long ours = men * men * (dealt * 1000 / men) / Math.Max(1, them.Stats.Hp) * ourMorale;
        long theirs = foes * foes * (taken * 1000 / men) / Math.Max(1, hp / men) * theirMorale;
        reasons |= men >= foes * 2 ? OddsReason.Numbers : foes >= men * 2 ? OddsReason.Outnumbered : OddsReason.None;
        reasons |= theirMorale < 40 ? OddsReason.TheyWaver : OddsReason.None;
        reasons |= ourMorale < 40 ? OddsReason.WeWaver : OddsReason.None;

        long total = Math.Max(1, ours + theirs);
        int percent = (int)(ours * 100 / total);
        OddsVerdict verdict = percent >= 60 ? OddsVerdict.Favourable : percent <= 40 ? OddsVerdict.Unfavourable : OddsVerdict.Even;
        return new BattleOdds(percent, verdict, reasons);
    }

    private static OddsReason Lean(UnitType us, UnitType them, bool rider)
    {
        OddsReason reasons = OddsReason.None;
        if ((us.Traits & UnitTraits.AntiCavalry) != 0 && (them.Traits & UnitTraits.Mounted) != 0)
        {
            reasons |= OddsReason.PikesOnHorse;
        }

        if (rider && (them.Traits & UnitTraits.AntiCavalry) != 0)
        {
            reasons |= OddsReason.HorseOnPikes;
        }
        else if (rider)
        {
            reasons |= OddsReason.Charge;
        }

        if (us.Stats.IsRanged && (us.Traits & UnitTraits.ArmorPiercing) != 0)
        {
            reasons |= OddsReason.Piercing;
        }

        return reasons;
    }
}
