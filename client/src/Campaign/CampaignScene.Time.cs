using System;
using Hanul.Shared.Time;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

/// <summary>The campaign scene's side of the world clock: what holds it each frame and the time bar that shows it.</summary>
public partial class CampaignScene
{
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
        clock.HoldWhile(ClockHold.Encounter, _encounterCard is { Visible: true } || _itineraryCard is { IsOpen: true });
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
        WorldDate date = WorldDate.Of(world, world.Tick);
        _timeBar.Show(run.Time, date, date.DayProgress(CampaignWorld.TicksPerDay), EraLine(run, date), run.StopLine(), run.Sleeping, run.FightingElsewhere, delta);
    }

    /// <summary>The tooltip's era lines: the age of strife, the year of this war, the month, and the age the realm's culture stands in.</summary>
    private string EraLine(CampaignRun run, WorldDate date)
    {
        CampaignWorld world = run.World;
        string line = Loc.F("{0} · 이 판 {1}년째 · {2}", TimeText.YearName(date), date.Year - world.YearOf(0) + 1, run.HeroMode ? run.MonthName(world.Tick) : _scenarioName);
        int faction = run.FocusFaction;
        if (faction >= 0 && world.AgeList.Count > 0)
        {
            int age = Math.Clamp(world.CultureAgeOf(faction), 0, world.AgeList.Count - 1);
            line += "\n" + Loc.F("{0}의 시대: {1}", run.FactionName(faction), world.AgeList[age].Names.Local());
        }

        return line;
    }
}
