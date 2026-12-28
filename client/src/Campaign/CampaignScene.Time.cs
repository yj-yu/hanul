using System;
using Hanul.Shared.Time;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

/// <summary>The campaign scene's side of the world clock: what holds it each frame and the time bar that shows it.</summary>
public partial class CampaignScene
{
    private readonly record struct ClockFrame(CampaignRun Run, int Tick, string Language, int Faction, int CultureAge,
        int Level, int ActiveLevel, bool PlayerPaused, ClockHold Holds, AutoPauseKind LastStop, int Stops,
        CampaignEvent? StoppedBy, bool Sleeping, bool FightingElsewhere, bool PacingLimited, bool StoryShowing,
        bool StopCardAvailable, bool MapVisible, int? MarketDelivery, bool WaitingForPractice, int? Until, bool TownWalk);

    private ClockFrame? _shownClock;

    /// <summary>The old --speed=N ticks-per-half-second values mapped onto the clock's four speeds.</summary>
    private static int ClockLevelOf(int speed) => speed switch
    {
        <= 8 => 1,
        <= 32 => 2,
        <= 128 => 3,
        _ => 4,
    };

    /// <summary>Holds the clock while a window waits for an answer; the holds let go by themselves when it closes.</summary>
    private void HoldClock()
    {
        WorldClock clock = _run!.Time;
        clock.HoldWhile(ClockHold.Event, _eventWindow is { Visible: true });
        clock.HoldWhile(ClockHold.Encounter, _encounterCard is { Visible: true } || _reliefWagonCard is { IsOpen: true }
            || _fieldView is { ShoreDepartureOpen: true } or { RoadCampOpen: true });
        clock.HoldWhile(ClockHold.Story, StoryShowing());
        clock.HoldWhile(ClockHold.HeroScreen, _heroScreen is { Visible: true });
        clock.HoldWhile(ClockHold.Menu, _menu is { IsOpen: true } || _retirementDialog is { Visible: true });
        clock.TownWalk = _townView is { OnTownWalk: true } town && !WalkingField
            && !CampaignOverlayOpen && _run.CanPaceTownWalk(town.Region);
        _run.AutoPause = GameOptions.AutoPause;
    }

    private bool StoryShowing() => _prologue is { Playing: true } || _codex is { Visible: true } || _sagaCard is { Visible: true } || _storyCard is { Visible: true };

    private void ShowTime(float delta)
    {
        if (_timeBar is null || _run is null)
        {
            return;
        }

        // The paused passage fills the field and the clock would cover its far arch.
        _timeBar.Visible = _prologue is not { Playing: true } && _fieldView is not { Visible: true, InPassage: true };
        CampaignRun run = _run;
        CampaignWorld world = run.World;
        WorldClock clock = run.Time;
        int faction = run.FocusFaction;
        int age = faction >= 0 && world.AgeList.Count > 0
            ? Math.Clamp(world.CultureAgeOf(faction), 0, world.AgeList.Count - 1)
            : -1;
        int activeLevel = clock.ActiveLevel;
        bool sleeping = clock.Running && activeLevel > clock.Level && run.Sleeping;
        bool stopCardAvailable = CanShowStopCard(run);
        bool mapVisible = StopMapVisible;
        var delivery = run.ActiveMarketDelivery;
        bool waitingForPractice = run.WaitingForPractice is not null;
        var frame = new ClockFrame(run, world.Tick, Loc.Language, faction, age, clock.Level, activeLevel,
            clock.PlayerPaused, clock.Holds, clock.LastStop, clock.Stops, run.StoppedBy, sleeping,
            run.FightingElsewhere, clock.Lag > 0.34, StoryShowing(), stopCardAvailable, mapVisible, delivery?.Passer,
            waitingForPractice, run.WaitingForPorter?.MeetingTick ?? run.PracticeStartsAt, clock.TownWalk);
        if (_shownClock == frame && !_timeBar.NeedsRefresh)
        {
            return;
        }

        _shownClock = frame;
        WorldDate date = WorldDate.Of(world, frame.Tick);
        string reason = run.StopLine(date);
        string waiting = waitingForPractice ? Loc.T("수련 전 대기")
            : delivery is { } tracked ? Loc.F("{0} 입고 대기", world.CommodityList[tracked.Commodity].Names.Local()) : string.Empty;
        double? appointment = null;
        if (frame.Until is int until && until > frame.Tick && until / CampaignWorld.TicksPerDay == date.Day)
        {
            var target = WorldDate.Of(world, until);
            appointment = target.DayProgress(CampaignWorld.TicksPerDay);
            string at = TimeText.HourName(target);
            waiting = waitingForPractice ? Loc.F("수련 {0}", at) : Loc.F("퇴근 {0}", at);
        }
        _timeBar.Show(clock, date, date.DayProgress(CampaignWorld.TicksPerDay), EraLine(run, date, faction, age),
            reason, waiting, frame.Sleeping, frame.FightingElsewhere, frame.StoryShowing, delta, appointment);

        string action = string.Empty;
        Action? follow = null;
        if (stopCardAvailable && reason.Length > 0 && run.StoppedBy is { } happening)
        {
            if (FindStopOffer(run, happening) is { } offer)
            {
                action = Loc.T("외교 제안 보기");
                follow = () =>
                {
                    if (_run == run && CanShowStopCard(run) && run.Time.LastStop != AutoPauseKind.None
                        && run.StoppedBy == happening && FindStopOffer(run, happening)?.Id == offer.Id)
                    {
                        OpenDiplomaticOffer(run, offer.Id);
                    }
                };
            }
            else if (mapVisible && happening.Region >= 0 && happening.Region < world.RegionCount)
            {
                action = Loc.T("지도에서 보기");
                follow = () =>
                {
                    if (_run == run && CanShowStopCard(run) && StopMapVisible
                        && run.Time.LastStop != AutoPauseKind.None && run.StoppedBy == happening)
                    {
                        LookAtRegion(happening.Region);
                    }
                };
            }
        }
        _timeBar.ShowAutomaticStop(run, reason, stopCardAvailable, action, follow);
    }

    private bool CanShowStopCard(CampaignRun run) =>
        !CampaignOverlayOpen && run.AwaitingBattle is null;

    private bool StopMapVisible => _townView is not { Active: true } && _fieldView is not { Active: true, Visible: true };

    private static DiplomaticOffer? FindStopOffer(CampaignRun run, CampaignEvent happening)
    {
        int receiver = run.ViewFaction;
        if (!run.RulesCourt || receiver < 0 || happening.Value != receiver)
        {
            return null;
        }

        DiplomaticAction? action = happening.Kind switch
        {
            CampaignEventKind.PeaceOffered => DiplomaticAction.OfferPeace,
            CampaignEventKind.AllianceOffered => DiplomaticAction.ProposeAlliance,
            CampaignEventKind.RansomOffered => DiplomaticAction.Ransom,
            CampaignEventKind.TermsDemanded => happening.CharacterA >= 0
                ? DiplomaticAction.DemandCession : DiplomaticAction.DemandTribute,
            _ => null,
        };
        return action is null ? null : run.World.Offers.FirstOrDefault(offer => offer.From == happening.Faction && offer.To == receiver
            && offer.Action == action && offer.ExpiresDay > run.World.Day
            && (action != DiplomaticAction.Ransom || offer.Character == happening.CharacterA));
    }

    /// <summary>The tooltip's era lines: the age of strife, the year of this war, the month, and the age the realm's culture stands in.</summary>
    private string EraLine(CampaignRun run, WorldDate date, int faction, int age)
    {
        CampaignWorld world = run.World;
        string year = TimeText.YearName(date);
        string line = Loc.F("{0}, 이 판 {1}년째, {2}", year, date.Year - world.YearOf(0) + 1,
            run.HeroMode ? TimeText.MonthName(date) : _scenarioName);
        if (age >= 0)
        {
            line += "\n" + Loc.F("{0}의 시대: {1}", run.FactionName(faction), world.AgeList[age].Names.Local());
        }

        return line;
    }
}
