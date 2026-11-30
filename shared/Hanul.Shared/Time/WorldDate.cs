using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Shared.Time;

/// <summary>
/// A moment of the campaign read off the calendar, for the time bar and anything else that tells the date: the year of
/// the calendar and of the age of strife, the season and the early/middle/late third of it (a month), the day of
/// the season, the hour, and how far through the day it is.
/// </summary>
public readonly record struct WorldDate(
    int Tick,
    int Day,
    int Year,
    int StrifeYear,
    int MonthOfYear,
    Season? Season,
    int SeasonIndex,
    int DayOfSeason,
    int SeasonPart,
    int Hour,
    int Minute)
{
    /// <summary>How much of the day has gone, 0 to 1 (for the bar under the date).</summary>
    public double DayProgress(int ticksPerDay) => ticksPerDay <= 0 ? 0 : Tick % ticksPerDay / (double)ticksPerDay;

    /// <summary>Reads the calendar at a tick of the world.</summary>
    public static WorldDate Of(CampaignWorld world, int tick)
    {
        ArgumentNullException.ThrowIfNull(world);
        tick = Math.Max(0, tick);
        int day = tick / CampaignWorld.TicksPerDay;
        int inDay = tick % CampaignWorld.TicksPerDay;
        int hour = inDay / CampaignWorld.TicksPerHour;
        int minute = inDay % CampaignWorld.TicksPerHour * 60 / CampaignWorld.TicksPerHour;
        (Season? season, int dayOfSeason) = world.SeasonOf(day);
        int seasonIndex = -1;
        int part = 0;
        if (season is not null && world.Calendar is { } calendar)
        {
            for (int i = 0; i < calendar.Seasons.Count; i++)
            {
                if (ReferenceEquals(calendar.Seasons[i], season))
                {
                    seasonIndex = i;
                    break;
                }
            }

            part = Math.Clamp(dayOfSeason * 3 / Math.Max(1, season.Days), 0, 2);
        }

        // The age of strife counts on with the calendar's own years, so its new year falls with the turn of the year.
        int year = world.YearOf(day);
        int strife = world.StrifeBase + year - world.YearOf(0);
        return new WorldDate(tick, day, year, strife, world.MonthOfYear(day), season, seasonIndex, dayOfSeason + 1, part, hour, minute);
    }
}
