using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Shared.Time;

/// <summary>What the player can ask the clock to stop for (Settings → 시간 흐름); several at once.</summary>
[Flags]
public enum AutoPauseKind
{
    None = 0,

    /// <summary>War on the player's realm: declared, a holy war or claim war on it, terms pressed, rebels in its land.</summary>
    War = 1,

    /// <summary>The player's own family: births, deaths, marriages, a child coming of age, a new ruler or heir.</summary>
    Family = 2,

    /// <summary>Offers that wait for an answer from the realm: peace, alliance, ransom.</summary>
    Offer = 4,

    /// <summary>The hero's month sheet at the start of every month (hero mode).</summary>
    Month = 8,

    /// <summary>The turn of a season.</summary>
    Season = 16,

    /// <summary>The turn of the year.</summary>
    Year = 32,

    /// <summary>Finds: a new continent sighted, a site found, lore, a legend won, an artifact growing famous.</summary>
    Discovery = 64,

    /// <summary>Danger to the played person: captured, arrested, robbed, collapsed, scarred, a monster in their land.</summary>
    Danger = 128,
}

/// <summary>
/// Which happenings stop the clock: one rule per kind of event, read from the point of view of the player's realm and
/// the person at its centre (the played hero, or the ruler of the played court) and their close family.
/// </summary>
public static class AutoPauseRules
{
    /// <summary>What a new game stops for until the player changes it.</summary>
    public const AutoPauseKind Defaults = AutoPauseKind.War | AutoPauseKind.Family | AutoPauseKind.Offer | AutoPauseKind.Month | AutoPauseKind.Danger;

    /// <summary>Every kind, in the order the settings list them.</summary>
    public static IReadOnlyList<AutoPauseKind> All { get; } = new[]
    {
        AutoPauseKind.War, AutoPauseKind.Offer, AutoPauseKind.Family, AutoPauseKind.Danger,
        AutoPauseKind.Month, AutoPauseKind.Season, AutoPauseKind.Year, AutoPauseKind.Discovery,
    };

    /// <summary>
    /// The kind of stop an event calls for, or None. <paramref name="faction"/> is the player's realm (-1 for a hero
    /// without one) and <paramref name="focus"/> the person at its centre (-1 for none).
    /// </summary>
    public static AutoPauseKind Classify(CampaignWorld world, CampaignEvent e, int faction, int focus)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(e);
        bool ours = faction >= 0;
        switch (e.Kind)
        {
            case CampaignEventKind.WarDeclared:
            case CampaignEventKind.ClaimPressed:
                return ours && (e.Faction == faction || e.Value == faction) ? AutoPauseKind.War : AutoPauseKind.None;
            case CampaignEventKind.HolyWarCalled:
                return ours && (e.Faction == faction || e.Amount == faction) ? AutoPauseKind.War : AutoPauseKind.None;
            case CampaignEventKind.TermsDemanded:
                return ours && e.Value == faction ? AutoPauseKind.War : AutoPauseKind.None;
            case CampaignEventKind.RebelsRose:
                return ours && e.Region >= 0 && e.Region < world.RegionCount && world.Regions[e.Region].Owner == faction ? AutoPauseKind.War : AutoPauseKind.None;
            case CampaignEventKind.Revolt:
                return focus >= 0 && e.CharacterB == focus ? AutoPauseKind.War : AutoPauseKind.None;

            case CampaignEventKind.PeaceOffered:
            case CampaignEventKind.AllianceOffered:
            case CampaignEventKind.RansomOffered:
                return ours && e.Value == faction ? AutoPauseKind.Offer : AutoPauseKind.None;

            case CampaignEventKind.Birth:
                // CharacterA was born to CharacterB.
                return Kin(world, focus, e.CharacterB) || Kin(world, focus, e.CharacterA) ? AutoPauseKind.Family : AutoPauseKind.None;
            case CampaignEventKind.TwinsBorn:
                return Kin(world, focus, e.People) || Kin(world, focus, e.CharacterA) ? AutoPauseKind.Family : AutoPauseKind.None;
            case CampaignEventKind.Marriage:
                return Kin(world, focus, e.CharacterA) || Kin(world, focus, e.CharacterB) ? AutoPauseKind.Family : AutoPauseKind.None;
            case CampaignEventKind.ComingOfAge:
            case CampaignEventKind.CharacterDied:
            case CampaignEventKind.CharacterFell:
            case CampaignEventKind.CharacterExecuted:
            case CampaignEventKind.Murdered:
                return Kin(world, focus, e.CharacterA) ? AutoPauseKind.Family : AutoPauseKind.None;
            case CampaignEventKind.RulerSucceeded:
                return ours && e.Faction == faction ? AutoPauseKind.Family : AutoPauseKind.None;
            case CampaignEventKind.HeirSucceeded:
                return AutoPauseKind.Family;

            case CampaignEventKind.CharacterCaptured:
            case CampaignEventKind.Arrested:
            case CampaignEventKind.Robbed:
            case CampaignEventKind.BanditsBarred:
            case CampaignEventKind.WildDanger:
            case CampaignEventKind.Collapsed:
            case CampaignEventKind.Scarred:
                return focus >= 0 && e.CharacterA == focus ? AutoPauseKind.Danger : AutoPauseKind.None;
            case CampaignEventKind.SchemeExposed:
                return focus >= 0 && e.CharacterB == focus ? AutoPauseKind.Danger : AutoPauseKind.None;
            case CampaignEventKind.SecretExposed:
                return focus >= 0 && e.CharacterA == focus ? AutoPauseKind.Danger : AutoPauseKind.None;
            case CampaignEventKind.MonsterAppeared:
                return e.Region >= 0 && FocusRegion(world, focus) == e.Region ? AutoPauseKind.Danger : AutoPauseKind.None;

            case CampaignEventKind.ContinentSighted:
                return ours && e.Faction == faction ? AutoPauseKind.Discovery : AutoPauseKind.None;
            case CampaignEventKind.SiteFound:
            case CampaignEventKind.LegendWon:
            case CampaignEventKind.ArtifactRose:
                return focus >= 0 && e.CharacterA == focus ? AutoPauseKind.Discovery : AutoPauseKind.None;
            case CampaignEventKind.LoreFound:
                return (ours && e.Faction == faction) || (focus >= 0 && e.Faction < 0 && e.CharacterA == focus) ? AutoPauseKind.Discovery : AutoPauseKind.None;

            case CampaignEventKind.MonthBegan:
                return focus >= 0 && e.CharacterA == focus ? AutoPauseKind.Month : AutoPauseKind.None;
            default:
                return AutoPauseKind.None;
        }
    }

    /// <summary>The calendar turns crossed between two ticks: a new season, a new year (both when the year turns with the season).</summary>
    public static AutoPauseKind Calendar(CampaignWorld world, int fromTick, int toTick)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (toTick <= fromTick)
        {
            return AutoPauseKind.None;
        }

        WorldDate from = WorldDate.Of(world, fromTick);
        WorldDate to = WorldDate.Of(world, toTick);
        AutoPauseKind turned = AutoPauseKind.None;
        if (to.Year != from.Year)
        {
            turned |= AutoPauseKind.Year;
        }

        if (to.Year != from.Year || to.SeasonIndex != from.SeasonIndex)
        {
            turned |= AutoPauseKind.Season;
        }

        return turned;
    }

    /// <summary>The most pressing kind among several that happened at once (the time bar names one).</summary>
    public static AutoPauseKind Foremost(AutoPauseKind kinds)
    {
        foreach (AutoPauseKind kind in All)
        {
            if ((kinds & kind) != 0)
            {
                return kind;
            }
        }

        return AutoPauseKind.None;
    }

    /// <summary>Whether <paramref name="other"/> is <paramref name="focus"/> or one of their close family (spouse, parents, children, brothers and sisters).</summary>
    public static bool Kin(CampaignWorld world, int focus, int other)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (focus < 0 || other < 0)
        {
            return false;
        }

        if (focus == other)
        {
            return true;
        }

        Character? me = world.CharacterById(focus);
        Character? them = world.CharacterById(other);
        if (me is null || them is null)
        {
            return false;
        }

        return me.Spouse == other || them.Spouse == focus
            || me.Father == other || me.Mother == other
            || them.Father == focus || them.Mother == focus
            || (me.Father >= 0 && me.Father == them.Father)
            || (me.Mother >= 0 && me.Mother == them.Mother);
    }

    private static int FocusRegion(CampaignWorld world, int focus) => focus >= 0 && world.CharacterById(focus) is { } person ? world.LocationOf(person) : -1;
}
