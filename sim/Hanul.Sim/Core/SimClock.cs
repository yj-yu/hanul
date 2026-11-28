using Hanul.Sim.Numerics;

namespace Hanul.Sim.Core;

/// <summary>Tick rates shared by every layer. Time in the simulation is always a tick count, never seconds.</summary>
public static class SimClock
{
    /// <summary>Battle instances step 20 times per second.</summary>
    public const int BattleTicksPerSecond = 20;

    /// <summary>World-map zones step twice per second.</summary>
    public const int ZoneTicksPerSecond = 2;

    /// <summary>The director (world events, seasons, AI houses) steps once per second.</summary>
    public const int DirectorTicksPerSecond = 1;

    public static readonly Fix64 BattleTickSeconds = Fix64.FromFraction(1, BattleTicksPerSecond);
    public static readonly Fix64 ZoneTickSeconds = Fix64.FromFraction(1, ZoneTicksPerSecond);

    public static int BattleTicks(int seconds) => seconds * BattleTicksPerSecond;

    public static int ZoneTicks(int seconds) => seconds * ZoneTicksPerSecond;
}
