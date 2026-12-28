using Hanul.Shared.Time;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

/// <summary>The run's side of the world clock: what it stops for, from whose point of view, and the calendar turns.</summary>
public sealed partial class CampaignRun
{
    private (int Hero, int Region, int OpensAt, int? Site, int? RoadTo)? _tideWait;
    private (int Hero, int Region, int Destination, int Until)? _readyRoadEbb;
    private SavedSeasonalRoadWait? _seasonalRoadWait;
    private SavedSeasonalRoadWait? _readySeasonalRoad;
    private RoadWakeLeg? _roadWakeWait;
    private RoadWakeLeg? _finishedRoadWake;
    private int _familyRoadWaitStoppedAt = -1;
    private (int Hero, int Town, int CheckedAt, int Wake, int Level, int Stops)? _townRest;

    // A street can remain visible during a job or an explicit wait. The clock
    // keeps its normal pace for those, even when no speed floor was requested.
    internal bool CanPaceTownWalk(int town) =>
        !Autoplay && Hero is { IsAlive: true, Army: < 0, Follows: < 0, TravelTo: < 0 } hero
        && hero.Region == town && !HeroInCustody && !World.IsAsleep(hero) && !World.IsBusy(hero)
        && AwaitingBattle == null && AutoResolvingBattle == null && !FightingElsewhere && RoadPlan == null
        && _townRest == null && _campWait == null && _musterWait == null && _roadWakeWait == null
        && _tideWait == null && _seasonalRoadWait == null && _banditDusk == null
        && _trainingWait == null && _practiceWait == null && _marketWait == null && _escortWait == null
        && _watchReminder == null && WaitingForPassExile < 0 && !AtFishFire
        && PayWait == PayWatch.None && HearthLedgerDue == null;

    // Remember a single wake-up after a confirmed night indoors. A loaded
    // game must remain paused until the player chooses to resume.
    internal void BeginTownRest(int region, int sleeper, bool loading = false)
    {
        if (_townRest.HasValue || sleeper != HeroId
            || !Time.PlayerPaused || Time.LastStop != AutoPauseKind.None
            || !HeroMode || Autoplay || Hero is not { IsAlive: true } hero
            || region < 0 || StationaryTownOf(hero) != region
            || World.DailyOf(hero.Id) is not { } day || day.SleepUntil <= World.Tick)
            return;

        _townRest = (hero.Id, region, World.Tick, day.SleepUntil, Time.Level, Time.Stops);
        if (!loading) Time.Resume();
    }

    private void CheckTownRest()
    {
        if (_townRest is not { } rest) return;
        if (Autoplay || Time.Stops != rest.Stops || Time.Level != rest.Level || Time.PlayerPaused
            || HeroId != rest.Hero || Hero is not { IsAlive: true } hero)
        {
            _townRest = null;
            return;
        }

        // The wake event is hourly, but a night can start between hours. Use
        // the exact deadline and never follow a replacement sleep into day two.
        if (World.Tick < rest.Wake && hero.Region == rest.Town && hero.TravelTo < 0
            && World.DailyOf(hero.Id)?.SleepUntil == rest.Wake)
        {
            rest.CheckedAt = World.Tick;
            _townRest = rest;
            return;
        }

        _townRest = null;
        Time.Pause();
    }

    // This is a wait at the counter, never a queued handover. At its end
    // the army, commander and town may all be different.
    private (int Hero, int Town, int Until)? _musterWait;

    internal void WaitForMuster(int town, int until)
    {
        if (!CanWaitAtSettlement(town) || Sleeping || Autoplay || until <= World.Tick
            || World.LifeOf(HeroId)?.BusyUntil != until || OngoingConversation(HeroId) < 0) return;
        _musterWait = (HeroId, town, until);
        Time.Resume();
    }

    internal void StopMusterWait()
    {
        if (_musterWait == null) return;
        _musterWait = null;
        Time.Pause();
    }

    private readonly record struct RoadWakeLeg(int Hero, int From, int To, int Wake);

    internal bool WaitingForRoadWake => _roadWakeWait.HasValue;
    internal bool ReadyAfterRoadWake => _finishedRoadWake is { } rest && Time.PlayerPaused
        && World.Tick == rest.Wake && StillOnWakeLeg(rest) && World.RoadRestUntil(Hero!) is null;
    internal bool CanContinueAfterRoadWake => ReadyAfterRoadWake && !World.IsBusy(Hero!)
        && World.WayfarerOf(HeroId) is not { Held: true } && AwaitingBattle is null;

    internal void ChooseRoadCamp(RoadCampChoices quote, RoadCampChoice choice, int bedtime = -1)
    {
        if (!HeroMode)
            return;

        _simulation.Submit(new ChooseRoadCampCommand
        {
            Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Way = quote.Way, Departure = quote.Departure,
            Choice = choice, Bedtime = bedtime,
        });
        if (!Time.Running)
            StepOnce(wait: false);
    }

    internal void WaitForRoadWake()
    {
        if (_roadWakeWait is not null || Hero is not { IsAlive: true, TravelTo: >= 0 } hero
            || World.RoadRestUntil(hero) is not int wake)
        {
            return;
        }

        StopTideWait();
        StopSeasonalRoadWait();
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

    internal int? SeasonalRoadDestination => _seasonalRoadWait?.Destination;
    internal int? SeasonalRoadOpensAt => _seasonalRoadWait?.Opening;
    internal int? ReadySeasonalRoadDestination => _readySeasonalRoad is { } ready && World.Tick == ready.Opening
        && SameSeasonalRoadShore(ready) && World.TravelObstacle(Hero!, ready.Destination) is null ? ready.Destination : null;

    internal bool WaitForSeasonalRoad(int destination)
    {
        if (_seasonalRoadWait is not null || Hero is not { IsAlive: true, TravelTo: < 0 } hero
            || AwaitingBattle is not null || AutoResolvingBattle is not null
            || World.TravelObstacle(hero, destination) != "seasonal_crossing"
            || World.ForecastSeasonalDeparture(hero, destination) is not int opens || opens <= World.Tick)
        {
            return false;
        }

        StopTideWait();
        StopBanditDusk();
        StopRoadWakeWait();
        StopTrainingWait();
        StopPracticeWait();
        _readySeasonalRoad = null;
        _familyRoadWaitStoppedAt = -1;
        _seasonalRoadWait = new SavedSeasonalRoadWait(hero.Id, hero.Region, destination, opens);
        Time.Resume();
        return true;
    }

    internal bool ResumeSeasonalRoadWait(int destination)
    {
        if (_seasonalRoadWait is not { } wait || wait.Destination != destination || !Time.PlayerPaused)
            return false;

        if (StopObsoleteFamilyRoadWait(FamilyVisitForRoadWait()))
            return false;

        CheckSeasonalRoadWait();
        if (_seasonalRoadWait is null)
            return false;

        Time.Resume();
        return true;
    }

    internal void StopSeasonalRoadWait()
    {
        _readySeasonalRoad = null;
        if (_seasonalRoadWait is not null)
        {
            _seasonalRoadWait = null;
            Time.Pause();
        }
    }

    private bool SameSeasonalRoadShore(SavedSeasonalRoadWait wait) =>
        Hero is { IsAlive: true, TravelTo: < 0 } hero && hero.Id == wait.Hero && hero.Region == wait.Region;

    private void CheckSeasonalRoadWait()
    {
        if (_seasonalRoadWait is not { } wait)
            return;

        if (!SameSeasonalRoadShore(wait) || AwaitingBattle is not null || AutoResolvingBattle is not null)
        {
            StopSeasonalRoadWait();
            return;
        }

        if (World.ForecastSeasonalWaitEnd(Hero!, wait.Destination, wait.Opening) is not int departure)
        {
            StopSeasonalRoadWait();
        }
        else if (departure == World.Tick)
        {
            StopSeasonalRoadWait();
            _readySeasonalRoad = wait with { Opening = departure };
        }
        else
        {
            _seasonalRoadWait = wait with { Opening = departure };
        }
    }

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
        if (StopObsoleteFamilyRoadWait(FamilyVisitForRoadWait()))
            return false;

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
        StopSeasonalRoadWait();
        _readyRoadEbb = null;
        _familyRoadWaitStoppedAt = -1;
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

    // An optional reminder follows one phase only. It issues no orders and never fast-forwards past a battle.
    private KitchenVisit? _watchReminder;

    internal bool WatchingVisit(KitchenVisit visit) => _watchReminder == visit;

    internal void ReturnToHall(KitchenVisit visit)
    {
        if (Time.Running || AwaitingBattle is not null || AutoResolvingBattle is not null
            || visit.Commander != HeroId || !World.OffersKitchenShelter(visit))
            return;
        March(visit.Army, World.RegionData(visit.From).Id);
        _watchReminder = visit;
        Time.Resume();
    }

    internal void ToggleVisitReminder(KitchenVisit visit)
    {
        if (World.KitchenVisitFor(HeroId) != visit || AwaitingBattle is not null || AutoResolvingBattle is not null)
            return;
        _watchReminder = WatchingVisit(visit) ? null : visit;
        if (_watchReminder.HasValue)
            Time.Resume();
    }

    private bool AdvanceClockTick()
    {
        SavedFamilyVisit? family = FamilyVisitForRoadWait();
        if (StopObsoleteFamilyRoadWait(family))
            return false;

        int departing = HeroMode ? World.LastPassCommand(HeroId)?.Exile ?? -1 : -1;
        int freshBeforeStep = _fresh.Count;
        int wardArmy = WardRoadArmy();
        bool toKitchen = HeroMode && World.LetterFor(HeroId) is { } l && MarchingToKitchen(l);
        if (!StepOnce(wait: false))
        {
            if (_seasonalRoadWait is not null && (AwaitingBattle is not null || AutoResolvingBattle is not null))
                StopSeasonalRoadWait();
            return false;
        }

        StopObsoleteFamilyRoadWait(family);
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
        CheckSeasonalRoadWait();
        CheckBanditDusk();
        CheckFishFire();
        CheckPorterWait();
        if (_musterWait is { } roll && (World.Tick >= roll.Until || HeroId != roll.Hero
            || !CanWaitAtSettlement(roll.Town) || Sleeping || Autoplay
            || World.LifeOf(roll.Hero)?.BusyUntil != roll.Until)) StopMusterWait();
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
        CheckPassArrival(departing);
        CheckHearthArrival();
        CheckPayWatch();
        CheckLetter(toKitchen, freshBeforeStep);
        CheckWatch(freshBeforeStep);
        CheckTestimony();
        CheckWardRoad(freshBeforeStep);
        CheckWardHome(wardArmy);
        // End a fast batch on the waking tick. Account for any season/year
        // change in this frame before restoring the player's pause.
        if (_townRest is { } night && World.Tick >= night.Wake)
            WatchCalendar(night.CheckedAt, World.Tick);
        return true;
    }

    private SavedFamilyVisit? FamilyVisitForRoadWait()
    {
        if ((SeasonalRoadDestination ?? RoadEbbDestination) is not int next || FamilyVisit is not { } visit
            || Hero is not { } hero || visit.Hero != hero.Id || RoadPlan is not { } plan
            || plan.Hero != hero.Id || plan.Stops[^1] != visit.Region)
            return null;

        int here = World.LocationOf(hero);
        if (here == plan.Origin)
            return plan.Stops[0] == next ? visit : null;

        for (int i = 1; i < plan.Stops.Count; i++)
        {
            if (plan.Stops[i - 1] == here)
                return plan.Stops[i] == next ? visit : null;
        }
        return null;
    }

    private bool StopObsoleteFamilyRoadWait(SavedFamilyVisit? visit)
    {
        if (visit is not { } family || (SeasonalRoadDestination ?? RoadEbbDestination) is null
            || AwaitingBattle is not null || AutoResolvingBattle is not null
            || World.CharacterById(family.Person) is { } person && StationaryTownOf(person) == family.Region)
            return false;

        StopSeasonalRoadWait();
        ClearRoadEbb();
        _familyRoadWaitStoppedAt = World.Tick;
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
        if (!Autoplay && Time.Running)
        {
            AutoPauseKind turned = AutoPauseRules.Calendar(World, fromTick, toTick) & AutoPause;
            if (Delegates(CampaignDelegation.Routine))
                turned &= ~AutoPauseKind.Month;
            if (turned != AutoPauseKind.None)
            {
                Time.StopFor(AutoPauseRules.Foremost(turned));
                StoppedBy = null;
            }
        }

        // Auto-battle results can also advance a tick while the clock is held.
        if (_townRest.HasValue) CheckTownRest();
    }

    /// <summary>The happening that last stopped the clock by itself (null for a turn of the calendar).</summary>
    public CampaignEvent? StoppedBy { get; private set; }

    internal string FamilyRoadWaitStop => Time.PlayerPaused && _familyRoadWaitStoppedAt == World.Tick
        ? Loc.T("가족이 방문 예정지에 없어 대기를 멈췄다.") : string.Empty;

    public string StopLine(WorldDate date)
    {
        if (FamilyRoadWaitStop is { Length: > 0 } familyStop)
            return familyStop;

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
