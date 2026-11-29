using Hanul.Sim.Numerics;

namespace Hanul.Sim.Content;

/// <summary>One season of a calendar: how many days it lasts and how it changes marching, eating and the harvest.</summary>
public sealed record Season
{
    public required string Id { get; init; }

    public required LocalizedText Names { get; init; }

    public required int Days { get; init; }

    /// <summary>Factor on march speed; 1 is the pace of spring.</summary>
    public Fix64 March { get; init; } = Fix64.One;

    /// <summary>Days of food an army eats per day; winter costs more than one.</summary>
    public Fix64 FoodUse { get; init; } = Fix64.One;

    /// <summary>Factor on the food a region regrows each day.</summary>
    public Fix64 Harvest { get; init; } = Fix64.One;

    /// <summary>Map colour clients paint the season with, as #rrggbb; the simulation ignores it.</summary>
    public string? Tint { get; init; }

    /// <summary>Relative odds of each sky over a battle fought in this season; none means always clear.</summary>
    public WeatherOdds? Weather { get; init; }
}

/// <summary>Relative weights of the battle weathers a season brings; only their ratio matters.</summary>
public sealed record WeatherOdds
{
    public int Clear { get; init; }

    public int Rain { get; init; }

    public int Fog { get; init; }

    public int Snow { get; init; }
}

/// <summary>
/// The year a campaign runs on, loaded from <c>content/&lt;pack&gt;/calendars/</c>: its seasons in order. The campaign
/// world turns its day count into a season and reads that season's factors; a scenario names the calendar it uses
/// and the season it opens in.
/// </summary>
public sealed record Calendar
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public required IReadOnlyList<Season> Seasons { get; init; }

    /// <summary>Days in one full turn of the seasons.</summary>
    public int YearDays
    {
        get
        {
            int total = 0;
            for (int i = 0; i < Seasons.Count; i++)
            {
                total += Seasons[i].Days;
            }

            return total;
        }
    }

    /// <summary>Index of the season with this id, or -1.</summary>
    public int IndexOf(string seasonId)
    {
        for (int i = 0; i < Seasons.Count; i++)
        {
            if (Seasons[i].Id == seasonId)
            {
                return i;
            }
        }

        return -1;
    }
}
