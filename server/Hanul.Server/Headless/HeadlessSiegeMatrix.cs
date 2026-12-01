using System.Globalization;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Server.Headless;

/// <summary>Runs a fixed grid of siege setups and writes the results in case order, independent of worker completion order.</summary>
public static class HeadlessSiegeMatrix
{
    private const int DefaultTicks = 5 * 60 * SimClock.BattleTicksPerSecond;
    private static readonly SiegeKit[] DefaultKits = [SiegeKit.None, SiegeKit.ForDays(1), SiegeKit.ForDays(2), SiegeKit.ForDays(8)];

    private readonly record struct SiegeCase(ulong Seed, Terrain Terrain, BattleWeather Weather, SiegeKit Kit);

    public static void Run(ContentDatabase content, ServerOptions options, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(output);

        Terrain[] terrains = options.Terrain is Terrain terrain ? [terrain] : Enum.GetValues<Terrain>();
        BattleWeather[] weathers = options.WeatherOverride is BattleWeather weather ? [weather] : Enum.GetValues<BattleWeather>();
        SiegeKit[] kits = options.SiegeKit is SiegeKit kit ? [kit]
            : options.SiegeDaysOverride.HasValue ? [SiegeKit.ForDays(options.SiegeDays)] : DefaultKits;
        SiegeCase[] cases = (from land in terrains
                             from sky in weathers
                             from equipment in kits
                             from seedOffset in Enumerable.Range(0, options.SiegeMatrixSeeds)
                             select new SiegeCase(options.Seed + (ulong)seedOffset, land, sky, equipment)).ToArray();
        int limit = options.HeadlessTicks > 0 ? options.HeadlessTicks : DefaultTicks;
        ContentId left = ContentId.Parse(options.LeftCulture);
        ContentId right = ContentId.Parse(options.RightCulture);
        var results = new HeadlessResult[cases.Length];
        void Fight(int index)
        {
            SiegeCase setup = cases[index];
            results[index] = HeadlessBattle.Run(content, setup.Seed, limit, left, right, options.Scale,
                terrain: setup.Terrain, weather: setup.Weather, siege: true, kit: setup.Kit, stopAtConclusion: true);
        }

        if (options.SerialBattles)
        {
            for (int i = 0; i < cases.Length; i++)
            {
                Fight(i);
            }
        }
        else
        {
            Parallel.For(0, cases.Length, Fight);
        }

        output.WriteLine("seed,terrain,weather,rams,towers,ladders,ticks,winner,alive_attack,alive_defense,gate_start_hp,gate_hp,breach_tick,ram_damage,engines,engines_lost,hash");
        for (int i = 0; i < cases.Length; i++)
        {
            SiegeCase setup = cases[i];
            HeadlessResult result = results[i];
            string winner = result.Winner switch { 0 => "attack", 1 => "defense", 2 => "draw", _ => "ongoing" };
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{setup.Seed},{setup.Terrain},{setup.Weather},{setup.Kit.Rams},{setup.Kit.Towers},{setup.Kit.Ladders},{result.Ticks},{winner},{result.AliveLeft},{result.AliveRight},{result.GateStartingHp},{result.GateHp},{result.GateBreachTick},{result.RamGateDamage},{result.Engines},{result.EnginesLost},{result.Hash:x16}"));
        }
    }
}
