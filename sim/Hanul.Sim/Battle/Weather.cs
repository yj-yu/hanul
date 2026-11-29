using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

/// <summary>The sky over a battle; each kind changes how far soldiers see and shoot, how well arrows fly and how fast men and horses go.</summary>
public enum BattleWeather : byte
{
    Clear = 0,

    /// <summary>Wet bowstrings and mud: shorter, poorer shooting, slower riders, charges bog down.</summary>
    Rain = 1,

    /// <summary>Nobody sees far: bows reach little more than half as far.</summary>
    Fog = 2,

    /// <summary>Deep snow: everyone wades, riders most, and arrows fall short.</summary>
    Snow = 3,
}

/// <summary>
/// Weather rules of the battlefield. Every factor is exactly one under a clear sky, so clear battles play the same as
/// before weather existed and the balance benchmark stays on clear skies.
/// </summary>
public static class WeatherRules
{
    private static readonly Fix64 FourFifths = Fix64.FromFraction(4, 5);
    private static readonly Fix64 ThreeFifths = Fix64.FromFraction(3, 5);
    private static readonly Fix64 NineTenths = Fix64.FromFraction(9, 10);
    private static readonly Fix64 FiveSixths = Fix64.FromFraction(5, 6);
    private static readonly Fix64 ThreeQuarters = Fix64.FromFraction(3, 4);

    /// <summary>Factor on a shooter's range.</summary>
    public static Fix64 RangeFactor(BattleWeather weather) => weather switch
    {
        BattleWeather.Rain => FourFifths,
        BattleWeather.Fog => ThreeFifths,
        BattleWeather.Snow => NineTenths,
        _ => Fix64.One,
    };

    /// <summary>Factor on the chance that an arrow landing on a soldier hurts him.</summary>
    public static Fix64 HitFactor(BattleWeather weather) => weather switch
    {
        BattleWeather.Rain => ThreeQuarters,
        BattleWeather.Snow => FiveSixths,
        _ => Fix64.One,
    };

    /// <summary>Factor on walking and riding speed.</summary>
    public static Fix64 SpeedFactor(BattleWeather weather, bool mounted) => weather switch
    {
        BattleWeather.Rain => mounted ? NineTenths : Fix64.One,
        BattleWeather.Snow => mounted ? ThreeQuarters : FiveSixths,
        _ => Fix64.One,
    };

    /// <summary>Divisor of the charge bonus: mud and snow take the weight out of a charge.</summary>
    public static int ChargeDivisor(BattleWeather weather) => weather is BattleWeather.Rain or BattleWeather.Snow ? 2 : 1;

    /// <summary>
    /// Draws the weather of a battle from the season's odds with its own generator seeded by the battle seed, so the
    /// draw never disturbs the campaign's random stream. A season without odds, or with all odds zero, is clear.
    /// </summary>
    public static BattleWeather Draw(ulong seed, WeatherOdds? odds)
    {
        if (odds is null)
        {
            return BattleWeather.Clear;
        }

        int total = odds.Clear + odds.Rain + odds.Fog + odds.Snow;
        if (total <= 0)
        {
            return BattleWeather.Clear;
        }

        var random = new DeterministicRandom(seed ^ 0x5745415448455221UL);
        int roll = random.NextInt(total);
        if ((roll -= odds.Clear) < 0)
        {
            return BattleWeather.Clear;
        }

        if ((roll -= odds.Rain) < 0)
        {
            return BattleWeather.Rain;
        }

        return roll - odds.Fog < 0 ? BattleWeather.Fog : BattleWeather.Snow;
    }
}
