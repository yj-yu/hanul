using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

/// <summary>Estimated time and flood exposure for departing now or at the next opening of the shore path.</summary>
public readonly record struct TidalDeparture(int NowTicks, int EbbWaitTicks, int EbbRideTicks, bool FloodNow, bool FloodAtEbb);

/// <summary>
/// The tides (물때): the sea comes in and goes out twice a day (every twelve hours and twenty-five minutes), and the
/// swing grows and shrinks with the moon, from the great ebbs of a spring tide (사리) to the slack water of a neap (조금).
/// Tidal ways along the shore are quick over the bared flats at the ebb and the long way round the cliffs at the flood;
/// a flood that comes in mid-crossing can strand the traveller; shellfish are dug only while the sea is out, and pearl
/// beds bare themselves only at the great ebb. The tide is a pure function of the tick, so it needs no saving.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Ticks from one high water to the next: twelve hours and twenty-five minutes.</summary>
    public const int TidePeriodTicks = (TicksPerHour * 745 + 30) / 60;

    /// <summary>Days from one spring tide to the next.</summary>
    public const int SpringTideDays = 15;

    /// <summary>The calendar day of the visual lunar cycle. New and full moons fall on spring tides.</summary>
    public int MoonCycleDay => (_daysBeforeStart + Day) % (2 * SpringTideDays);

    /// <summary>Water below this (of 0..1000) is low: the flats are bare and the shore path open.</summary>
    public const int LowWater = 330;

    /// <summary>Water above this is high: the shore path is drowned.</summary>
    public const int HighWater = 670;

    /// <summary>Water below this is the great ebb of a spring tide: the pearl beds and the far rocks are bare.</summary>
    public const int GreatEbb = 120;

    /// <summary>Per mille of the time a tidal way takes over the bared flats at low water.</summary>
    public const int EbbPace = 700;

    /// <summary>Per mille of the time a tidal way takes round the cliffs at high water.</summary>
    public const int FloodPace = 1350;

    /// <summary>The swing of the tide on the day, 200 (neap) .. 500 (spring), half of the range from low to high.</summary>
    public int TideSwing(int day)
    {
        int into = Math.Abs((day + _daysBeforeStart) % SpringTideDays);
        int half = SpringTideDays / 2;
        int fromSpring = into <= half ? into : SpringTideDays - into;
        return 500 - (300 * fromSpring / Math.Max(1, half));
    }

    /// <summary>Whether the day is about a spring tide (the swing at least 440): the great ebbs come.</summary>
    public bool IsSpringTide(int day) => TideSwing(day) >= 440;

    /// <summary>The water of the sea at the tick, 0 (the lowest ebb) .. 1000 (the highest flood).</summary>
    public int TideAt(int tick)
    {
        int phase = ((tick % TidePeriodTicks) + TidePeriodTicks) % TidePeriodTicks;
        int p = (int)((long)phase * 4000 / TidePeriodTicks);
        int wave = p < 2000 ? 1000 - p : p - 3000;
        return Math.Clamp(500 + (TideSwing(tick / TicksPerDay) * wave / 1000), 0, 1000);
    }

    /// <summary>The water now.</summary>
    public int Tide => TideAt(Tick);

    /// <summary>Whether the sea is out at the tick.</summary>
    public bool IsLowTide(int tick) => TideAt(tick) < LowWater;

    /// <summary>Whether the sea is in at the tick.</summary>
    public bool IsHighTide(int tick) => TideAt(tick) > HighWater;

    /// <summary>The first tick at which a low-tide entrance changes its access from now.</summary>
    public int NextLowTideChange(int tick) => NextTideChange(tick, low: true);

    /// <summary>The first tick at which the nominated tide starts or ends.</summary>
    public int NextTideChange(int tick, bool low)
    {
        int boundary = low ? LowWater : HighWater;
        bool OpenAt(int at) => low ? TideAt(at) < boundary : TideAt(at) > boundary;
        bool open = OpenAt(tick);
        // Even a neap tide crosses both water thresholds within one period.
        for (int offset = 1; offset < TidePeriodTicks; offset++)
        {
            if (OpenAt(tick + offset) != open)
            {
                return tick + offset;
            }
        }

        return tick + TidePeriodTicks;
    }

    /// <summary>Whether the water is rising at the tick (the flood) rather than falling (the ebb).</summary>
    public bool TideRising(int tick)
    {
        int phase = ((tick % TidePeriodTicks) + TidePeriodTicks) % TidePeriodTicks;
        return phase * 2 >= TidePeriodTicks;
    }

    /// <summary>The first tick from the given one (inclusive) at which the water is low (or high), searched a quarter hour at a time over a day.</summary>
    public int NextTide(int from, bool low)
    {
        int step = Math.Max(1, TicksPerHour / 4);
        for (int t = from; t < from + TicksPerDay; t += step)
        {
            if (low ? IsLowTide(t) : IsHighTide(t))
            {
                return t;
            }
        }

        return from + TicksPerDay;
    }

    /// <summary>Per mille of its time a way takes at the tide of the tick: only tidal ways feel it.</summary>
    public int TidePace(Way way, int tick)
    {
        ArgumentNullException.ThrowIfNull(way);
        if (!WildOf(way).Tidal)
        {
            return 1000;
        }

        return IsLowTide(tick) ? EbbPace : IsHighTide(tick) ? FloodPace : 1000;
    }

    /// <summary>Whether a crossing of a tidal way from the tick to the arrival is overtaken by high water after setting out on a bared shore.</summary>
    public bool FloodOvertakes(Way way, int from, int arrive)
    {
        ArgumentNullException.ThrowIfNull(way);
        if (!WildOf(way).Tidal || IsHighTide(from))
        {
            return false;
        }

        return NextTide(from, low: false) < arrive;
    }

    /// <summary>A tidal leg's outlook from the rider's current region using the same travel rules as departure.</summary>
    public TidalDeparture? ForecastTidalDeparture(Character hero, int destination)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (hero.TravelTo >= 0 || TravelObstacle(hero, destination) is not null)
        {
            return null;
        }

        int from = hero.Region;
        int wayIndex = WayBetween(from, destination);
        if (wayIndex < 0 || !WildOf(_ways[wayIndex]).Tidal)
        {
            return null;
        }

        Way way = _ways[wayIndex];
        int now = RideTicks(hero, from, destination);
        int ebb = NextLowTideChange(Tick);
        if (IsLowTide(Tick))
        {
            ebb = NextLowTideChange(ebb);
        }

        int ebbRide = RideTicksAt(hero, from, destination, ebb);
        return new TidalDeparture(now, ebb - Tick, ebbRide, FloodOvertakes(way, Tick, Tick + now),
            FloodOvertakes(way, ebb, ebb + ebbRide));
    }

    /// <summary>Whether the water meets a gathering or encounter's tidal requirement.</summary>
    public bool TideAllows(string? tide, int tick) => tide switch
    {
        "low" => IsLowTide(tick),
        "high" => IsHighTide(tick),
        "spring" => TideAt(tick) < GreatEbb,
        _ => true,
    };
}
