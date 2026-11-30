using Hanul.Shared.Time;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

/// <summary>The run's side of the world clock: what it stops for, from whose point of view, and the calendar turns.</summary>
public sealed partial class CampaignRun
{
    /// <summary>What the clock stops for by itself (Settings → 시간 흐름); the hero's month sheet is one of them.</summary>
    public AutoPauseKind AutoPause { get; set; } = AutoPauseRules.Defaults;

    /// <summary>The realm the player's stops are about: the played court, or the court the hero serves (-1 for none).</summary>
    public int FocusFaction => HeroMode ? Hero?.Faction ?? -1 : PlayerFaction;

    /// <summary>The person at the centre: the played hero, or the ruler of the played court.</summary>
    public int FocusPerson => HeroMode ? HeroId : World.RulerOf(PlayerFaction)?.Id ?? -1;

    // The month is not a stop of its own: the hero's sheet opens and holds the clock while it is up.
    private const AutoPauseKind ByHappening = ~(AutoPauseKind.Month | AutoPauseKind.Season | AutoPauseKind.Year);

    private void WatchStop(CampaignEvent e)
    {
        if (Autoplay || !Time.Running)
        {
            return;
        }

        AutoPauseKind kind = AutoPauseRules.Classify(World, e, FocusFaction, FocusPerson) & AutoPause & ByHappening;
        if (kind != AutoPauseKind.None)
        {
            Time.StopFor(kind);
            StoppedBy = e;
        }
    }

    private void WatchCalendar(int fromTick, int toTick)
    {
        if (Autoplay || !Time.Running)
        {
            return;
        }

        AutoPauseKind turned = AutoPauseRules.Calendar(World, fromTick, toTick) & AutoPause;
        if (turned != AutoPauseKind.None)
        {
            Time.StopFor(AutoPauseRules.Foremost(turned));
            StoppedBy = null;
        }
    }

    /// <summary>The happening that last stopped the clock by itself (null for a turn of the calendar).</summary>
    public CampaignEvent? StoppedBy { get; private set; }

    /// <summary>The chronicle line of what last stopped the clock, for the time bar's tooltip (empty for a turn of the calendar).</summary>
    public string StopLine() => Time.LastStop != AutoPauseKind.None && StoppedBy is { } e ? Describe(e) : string.Empty;
}
