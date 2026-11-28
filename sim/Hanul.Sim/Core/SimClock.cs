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

    /// <summary>A campaign day is 30 real minutes at the zone rate: 3,600 ticks. Economy and supply settle once a day.</summary>
    public const int CampaignTicksPerDay = 30 * 60 * ZoneTicksPerSecond;

    /// <summary>A campaign hour (1/24 of a day) is 150 ticks; prices, fatigue and capture progress move hourly.</summary>
    public const int CampaignTicksPerHour = CampaignTicksPerDay / 24;

    public static readonly Fix64 BattleTickSeconds = Fix64.FromFraction(1, BattleTicksPerSecond);
    public static readonly Fix64 ZoneTickSeconds = Fix64.FromFraction(1, ZoneTicksPerSecond);

    public static int BattleTicks(int seconds) => seconds * BattleTicksPerSecond;

    public static int ZoneTicks(int seconds) => seconds * ZoneTicksPerSecond;
}
