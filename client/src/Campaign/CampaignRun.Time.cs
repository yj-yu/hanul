using Hanul.Shared.Time;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

/// <summary>The run's side of the world clock: what it stops for, from whose point of view, and the calendar turns.</summary>
public sealed partial class CampaignRun
{
    private (int Hero, int Region, int OpensAt, int? Site, int? RoadTo)? _tideWait;
    private (int Hero, int Region, int Destination, int Until)? _readyRoadEbb;
    private RoadWakeLeg? _roadWakeWait;
    private RoadWakeLeg? _finishedRoadWake;

    private readonly record struct RoadWakeLeg(int Hero, int From, int To, int Wake);

    internal bool WaitingForRoadWake => _roadWakeWait.HasValue;
    internal bool ReadyAfterRoadWake => _finishedRoadWake is { } rest && Time.PlayerPaused
        && World.Tick == rest.Wake && StillOnWakeLeg(rest) && World.RoadRestUntil(Hero!) is null;
    internal bool CanContinueAfterRoadWake => ReadyAfterRoadWake && !World.IsBusy(Hero!)
        && World.WayfarerOf(HeroId) is not { Held: true } && AwaitingBattle is null;

    internal void WaitForRoadWake()
    {
        if (_roadWakeWait is not null || Hero is not { IsAlive: true, TravelTo: >= 0 } hero
            || World.RoadRestUntil(hero) is not int wake)
        {
            return;
        }

        StopTideWait();
        StopBanditDusk();
        StopTrainingWait();
        StopPracticeWait();
        _finishedRoadWake = null;
        _roadWakeWait = new RoadWakeLeg(hero.Id, hero.Region, hero.TravelTo, wake);
        Time.Resume();
    }

    internal void ToggleRoadWakePause()
    {
        if (_roadWakeWait is not { } rest)
        {
            return;
        }
        if (!StillOnWakeLeg(rest) || World.RoadRestUntil(Hero!) != rest.Wake)
        {
            StopRoadWakeWait();
            return;
        }

        Time.Toggle();
    }

    internal void StopRoadWakeWait()
    {
        _finishedRoadWake = null;
        if (_roadWakeWait.HasValue)
        {
            _roadWakeWait = null;
            Time.Pause();
        }
    }

    internal void ContinueAfterRoadWake()
    {
        if (CanContinueAfterRoadWake)
        {
            _finishedRoadWake = null;
            Time.Resume();
        }
    }

    private bool StillOnWakeLeg(RoadWakeLeg rest) => Hero is { IsAlive: true } hero
        && hero.Id == rest.Hero && hero.Region == rest.From && hero.TravelTo == rest.To;

    internal int? RoadEbbDestination => _tideWait?.RoadTo;
    internal int? RoadEbbOpensAt => RoadEbbDestination is not null ? _tideWait?.OpensAt : null;
    internal int? ReadyRoadEbbDestination => _readyRoadEbb is { } ready && World.Tick < ready.Until
        && Hero is { IsAlive: true, TravelTo: < 0 } hero && hero.Id == ready.Hero && hero.Region == ready.Region
        && World.TravelObstacle(hero, ready.Destination) is null ? ready.Destination : null;

    internal bool ResumeRoadEbb(int destination)
    {
        if (_tideWait is not { } wait || wait.RoadTo != destination || !Time.PlayerPaused)
        {
            return false;
        }
        if (!CanKeepWaiting(wait.Hero, wait.Region, destination))
        {
            StopTideWait();
            return false;
        }

        Time.Resume();
        return true;
    }

    internal void ClearRoadEbb()
    {
        if (RoadEbbDestination is not null || _readyRoadEbb is not null)
        {
            StopTideWait();
        }
    }

    internal bool IsWaitingForSiteTide(int site) => _tideWait is { } wait && wait.Site == site;

    internal void WaitForSiteTide(int site)
    {
        if (Hero is not { } hero || World.ExploreObstacle(hero, site) is not string obstacle || obstacle is not ("tide" or "flood"))
        {
            return;
        }

        BeginTideWait(hero.Id, World.Sites[site].Region, site, roadTo: null, low: obstacle == "tide");
    }

    internal bool WaitForRoadEbb(int destination)
    {
        if (_tideWait is not null || Hero is not { } hero || World.IsLowTide(World.Tick) ||
            World.ForecastTidalDeparture(hero, destination) is null)
        {
            return false;
        }

        BeginTideWait(hero.Id, hero.Region, site: null, roadTo: destination, low: true);
        return true;
    }

    private void BeginTideWait(int hero, int region, int? site, int? roadTo, bool low)
    {
        StopPracticeWait();
        _readyRoadEbb = null;
        _tideWait = (hero, region, World.NextTideChange(World.Tick, low), site, roadTo);
        Time.Resume();
    }

    internal void StopTideWait()
    {
        _readyRoadEbb = null;
        if (_tideWait is not null)
        {
            _tideWait = null;
            Time.Pause();
        }
    }

    private bool AdvanceClockTick()
    {
        if (!StepOnce(wait: false))
        {
            return false;
        }

        if (_tideWait is { } wait)
        {
            if (!CanKeepWaiting(wait.Hero, wait.Region, wait.RoadTo))
            {
                StopTideWait();
            }
            else if (World.Tick >= wait.OpensAt)
            {
                StopTideWait();
                if (wait.RoadTo is int destination && World.IsLowTide(World.Tick))
                {
                    _readyRoadEbb = (wait.Hero, wait.Region, destination, World.NextLowTideChange(World.Tick));
                }
            }
        }
        CheckBanditDusk();
        if (_roadWakeWait is { } rest)
        {
            bool sameLeg = StillOnWakeLeg(rest);
            if (!sameLeg || World.RoadRestUntil(Hero!) != rest.Wake)
            {
                StopRoadWakeWait();
                if (sameLeg && World.Tick == rest.Wake && World.RoadRestUntil(Hero!) is null)
                {
                    _finishedRoadWake = rest;
                }
            }
        }
        CheckTrainingWait();
        return true;
    }

    private bool CanKeepWaiting(int traveller, int region, int? roadTo) =>
        Hero is { IsAlive: true, TravelTo: < 0 } hero && hero.Id == traveller && World.LocationOf(hero) == region
        && (roadTo is null || World.TravelObstacle(hero, roadTo.Value) is null);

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

    public string StopLine(WorldDate date)
    {
        if (Time.LastStop == AutoPauseKind.None)
        {
            return string.Empty;
        }
        if (StoppedBy is { } happening)
        {
            return EventText(happening);
        }

        return Time.LastStop switch
        {
            AutoPauseKind.Season when date.Season is { } season => Loc.F("계절이 바뀌었다. 이제 {0}이다.", season.Names.Local()),
            AutoPauseKind.Season => Loc.T("새 계절이 시작됐다."),
            AutoPauseKind.Year => Loc.T("새해가 밝았다."),
            _ => string.Empty,
        };
    }
}
