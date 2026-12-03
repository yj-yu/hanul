using System;
using Hanul.Shared.Time;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

/// <summary>The campaign scene's side of the world clock: what holds it each frame and the time bar that shows it.</summary>
public partial class CampaignScene
{
    private readonly record struct ClockFrame(CampaignRun Run, int Tick, string Language, int Faction, int CultureAge,
        int Level, int ActiveLevel, bool PlayerPaused, ClockHold Holds, AutoPauseKind LastStop, int Stops,
        CampaignEvent? StoppedBy, bool Sleeping, bool FightingElsewhere, bool PacingLimited, bool StoryShowing);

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
        clock.HoldWhile(ClockHold.Encounter, _encounterCard is { Visible: true });
        clock.HoldWhile(ClockHold.Story, StoryShowing());
        clock.HoldWhile(ClockHold.HeroScreen, _heroScreen is { Visible: true });
        clock.HoldWhile(ClockHold.Menu, _menu is { IsOpen: true });
        _run.AutoPause = GameOptions.AutoPause;
    }

    private bool StoryShowing() => _prologue is { Playing: true } || _codex is { Visible: true } || _sagaCard is { Visible: true } || _storyCard is { Visible: true };

    private void ShowTime(float delta)
    {
        if (_timeBar is null || _run is null)
        {
            return;
        }

        CampaignRun run = _run;
        CampaignWorld world = run.World;
        WorldClock clock = run.Time;
        int faction = run.FocusFaction;
        int age = faction >= 0 && world.AgeList.Count > 0
            ? Math.Clamp(world.CultureAgeOf(faction), 0, world.AgeList.Count - 1)
            : -1;
        int activeLevel = clock.ActiveLevel;
        bool sleeping = clock.Running && activeLevel > clock.Level && run.Sleeping;
        var frame = new ClockFrame(run, world.Tick, Loc.Language, faction, age, clock.Level, activeLevel,
            clock.PlayerPaused, clock.Holds, clock.LastStop, clock.Stops, run.StoppedBy, sleeping,
            run.FightingElsewhere, clock.Lag > 0.34, StoryShowing());
        if (_shownClock == frame && !_timeBar.NeedsRefresh)
        {
            return;
        }

        _shownClock = frame;
        WorldDate date = WorldDate.Of(world, frame.Tick);
        _timeBar.Show(clock, date, date.DayProgress(CampaignWorld.TicksPerDay), EraLine(run, date, faction, age),
            run.StopLine(), frame.Sleeping, frame.FightingElsewhere, frame.StoryShowing, delta);
    }

    /// <summary>The tooltip's era lines: the age of strife, the year of this war, the month, and the age the realm's culture stands in.</summary>
    private string EraLine(CampaignRun run, WorldDate date, int faction, int age)
    {
        CampaignWorld world = run.World;
        string year = TimeText.YearName(date);
        string line = Loc.F("{0}, 이 판 {1}년째, {2}", year, date.Year - world.YearOf(0) + 1,
            run.HeroMode ? $"{year} {TimeText.MonthName(date)}" : _scenarioName);
        if (age >= 0)
        {
            line += "\n" + Loc.F("{0}의 시대: {1}", run.FactionName(faction), world.AgeList[age].Names.Local());
        }

        return line;
    }
}
