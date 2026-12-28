using Hanul.Shared.Time;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// The one world clock: pause and four speeds, holds that stack, a frame budget that drops rather than piles up
/// ticks, the sleeping hero's floor, the same world at any speed, the calendar it reads, and the rules that stop it
/// for war, family, offers, danger and the turn of the seasons.
/// </summary>
public sealed class WorldClockTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private const double Frame = 1.0 / 60;

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void LocalWalkPaceFollowsPlayerLevelAndRemainsUsableWhileTimeIsStopped(int level)
    {
        var clock = new WorldClock();
        clock.SetLevel(level);
        clock.Floor = WorldClock.Levels;
        Assert.Equal(level, clock.LocalWalkMultiplier);

        clock.Hold(ClockHold.Menu);
        Assert.Equal(1, clock.LocalWalkMultiplier);
        clock.Release(ClockHold.Menu);
        clock.Pause();
        Assert.Equal(1, clock.LocalWalkMultiplier);

        clock.Resume();
        Assert.Equal(level, clock.LocalWalkMultiplier);
    }

    [Fact]
    public void EachSpeedIsFasterThanTheOneBeforeAndTheFirstKeepsTheOldPace()
    {
        // The old default ran 8 ticks every half second.
        Assert.Equal(16, WorldClock.RateOf(1));
        for (int level = 2; level <= WorldClock.Levels; level++)
        {
            Assert.True(WorldClock.RateOf(level) > WorldClock.RateOf(level - 1));
        }

        // Fast-forward runs a day in a few seconds, not a few minutes.
        Assert.InRange(CampaignWorld.TicksPerDay / (double)WorldClock.RateOf(WorldClock.Levels), 1.0, 6.0);
    }

    [Fact]
    public void TownWalkGivesLunchARealMinuteAndMatchesTheSavedMeal()
    {
        var clock = new WorldClock { TownWalk = true };
        int noon = 12 * CampaignWorld.TicksPerHour;
        var meal = new SavedInnLunch(1, 0, 0, noon, 0, 10, 0, null, default, default);
        int tick = noon;
        // Each quarter second adds less than one tick. Dropping the fraction
        // would freeze the clock, rounding it up would end lunch too early.
        for (int frame = 1; frame <= 240; frame++)
        {
            tick += clock.Advance(.25, () => true, () => false);
            if (frame == 80)
            {
                Assert.Equal(20_000, meal.ElapsedAt(tick));
            }
        }
        Assert.Equal(noon + CampaignWorld.TicksPerHour, tick);
        Assert.Equal(24 * 60d, CampaignWorld.TicksPerDay / clock.RateFor(1));
        Assert.Equal(1, clock.LocalWalkMultiplier);
    }

    [Fact]
    public void TownWalkDropsHeldTimeAndReturnsToMapPaceWithoutACatchUp()
    {
        var clock = new WorldClock { TownWalk = true };
        int Step(double seconds) => clock.Advance(seconds, () => true, () => false);
        Assert.Equal(0, Step(5));
        clock.Hold(ClockHold.Event);
        Assert.Equal(0, Step(5));
        clock.Release(ClockHold.Event);
        Assert.Equal(0, Step(.25));
        clock.StopFor(AutoPauseKind.Family);
        Assert.Equal(0, Step(5));
        Assert.Equal(AutoPauseKind.Family, clock.LastStop);
        clock.Resume();
        Assert.Equal(0, Step(.25));
        Assert.Equal(1, Step(.15));
        clock.TownWalk = false;
        Assert.Equal(4, Step(.25));
    }

    [Theory]
    [InlineData(2, 0)]
    [InlineData(3, 0)]
    [InlineData(4, 0)]
    [InlineData(1, WorldClock.SleepLevel)]
    [InlineData(1, WorldClock.Levels)]
    public void TownWalkKeepsFasterLevelsAndWaitFloors(int level, int floor)
    {
        var clock = new WorldClock { TownWalk = true, Floor = floor };
        clock.SetLevel(level);
        int ran = clock.Advance(.25, () => true, () => false);
        Assert.Equal(WorldClock.RateOf(Math.Max(level, floor)) / 4, ran);
        Assert.Equal(level, clock.LocalWalkMultiplier);
    }

    [Fact]
    public void APausedClockRunsNothingAndForgetsWhatItOwed()
    {
        var clock = new WorldClock();
        int ran = 0;
        clock.Advance(0.04, () => { ran++; return true; }, () => false);
        clock.Pause();
        Assert.Equal(0, clock.Advance(1.0, () => { ran++; return true; }, () => false));
        clock.Resume();
        int after = clock.Advance(Frame, () => { ran++; return true; }, () => false);
        Assert.True(after <= 1, "the paused second was not stored up");
    }

    [Fact]
    public void FractionsOfATickAddUpAcrossFrames()
    {
        var clock = new WorldClock();
        int ran = 0;
        for (int i = 0; i < 60; i++)
        {
            ran += clock.Advance(Frame, () => true, () => false);
        }

        Assert.InRange(ran, WorldClock.RateOf(1) - 1, WorldClock.RateOf(1));
    }

    [Fact]
    public void AHitchNeverBurstsMoreThanAQuarterSecondThrough()
    {
        var clock = new WorldClock();
        clock.SetLevel(4);
        int ran = clock.Advance(5.0, () => true, () => false);
        Assert.Equal((int)(WorldClock.RateOf(4) * WorldClock.MaxCatchUpSeconds), ran);
    }

    [Fact]
    public void ASlowMachineDropsTicksItCannotRunAndReportsTheLag()
    {
        var clock = new WorldClock();
        clock.SetLevel(4);
        int ran = 0;
        for (int i = 0; i < 120; i++)
        {
            int budget = 3;
            ran += clock.Advance(Frame, () => true, () => --budget <= 0);
        }

        // Three ticks a frame at most, and nothing piled up for later.
        Assert.Equal(360, ran);
        int next = clock.Advance(Frame, () => true, () => false);
        Assert.InRange(next, 1, (int)Math.Ceiling(WorldClock.RateOf(4) * Frame) + 1);
        Assert.True(clock.Lag > 0.5, $"lag {clock.Lag}");
    }

    [Fact]
    public void HoldsStackAndTimeFlowsOnlyWhenTheLastIsReleased()
    {
        var clock = new WorldClock();
        clock.Hold(ClockHold.Event);
        clock.Hold(ClockHold.Story);
        Assert.False(clock.Running);
        clock.Release(ClockHold.Event);
        Assert.False(clock.Running);
        clock.HoldWhile(ClockHold.Story, false);
        Assert.True(clock.Running);

        // A hold never undoes the player's own pause, and releasing it leaves them paused.
        clock.Pause();
        clock.Hold(ClockHold.Menu);
        clock.Release(ClockHold.Menu);
        Assert.False(clock.Running);
        Assert.Equal(1, clock.Level);
    }

    [Fact]
    public void TheSleepFloorHurriesTheNightButNeverSlowsTheClock()
    {
        var clock = new WorldClock();
        clock.Floor = WorldClock.SleepLevel;
        Assert.Equal(WorldClock.SleepLevel, clock.ActiveLevel);
        clock.SetLevel(4);
        Assert.Equal(4, clock.ActiveLevel);
        clock.Floor = 0;
        clock.SetLevel(2);
        Assert.Equal(2, clock.ActiveLevel);
    }

    [Fact]
    public void ClickingTheBarWalksPauseThenEverySpeedThenPauseAgain()
    {
        var clock = new WorldClock();
        clock.Pause();
        var seen = new List<string>();
        for (int i = 0; i < WorldClock.Levels + 1; i++)
        {
            clock.Cycle();
            seen.Add(clock.Running ? clock.Level.ToString(System.Globalization.CultureInfo.InvariantCulture) : "pause");
        }

        Assert.Equal(new[] { "1", "2", "3", "4", "pause" }, seen);
    }

    [Fact]
    public void AnAutoStopIsRememberedUntilTimeFlowsAgain()
    {
        var clock = new WorldClock();
        clock.StopFor(AutoPauseKind.War);
        Assert.False(clock.Running);
        Assert.Equal(AutoPauseKind.War, clock.LastStop);
        Assert.Equal(1, clock.Stops);
        clock.StopFor(AutoPauseKind.Family);
        Assert.Equal(1, clock.Stops);
        clock.Toggle();
        Assert.True(clock.Running);
        Assert.Equal(AutoPauseKind.None, clock.LastStop);
    }

    [Fact]
    public void TheWorldIsTheSameAtEverySpeed()
    {
        const int Ticks = 3 * CampaignWorld.TicksPerHour;
        ulong slow = RunAt(1, budget: int.MaxValue, Ticks);
        ulong fast = RunAt(4, budget: 2, Ticks);
        Assert.Equal(slow, fast);
        Assert.Equal(slow, RunAt(1, budget: int.MaxValue, Ticks, townWalk: true));
    }

    [Fact]
    public void TheDateFollowsTheCalendarYearSeasonAndHour()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 5, Hanmoe, Cheonwon));
        WorldDate start = WorldDate.Of(world, 0);
        Assert.Equal(world.YearOf(0), start.Year);
        Assert.Equal(world.StrifeBase, start.StrifeYear);
        Assert.Equal(0, start.Hour);
        Assert.NotNull(start.Season);
        Assert.Equal(world.DayOfSeason, start.DayOfSeason);

        int tick = 30 * CampaignWorld.TicksPerDay + 14 * CampaignWorld.TicksPerHour + CampaignWorld.TicksPerHour / 2;
        WorldDate later = WorldDate.Of(world, tick);
        Assert.Equal(14, later.Hour);
        Assert.Equal(30, later.Minute);
        Assert.Equal(30, later.Day);
        Assert.InRange(later.DayProgress(CampaignWorld.TicksPerDay), 0.6, 0.62);
        Assert.Equal(world.SeasonOf(30).Season, later.Season);
        Assert.InRange(later.SeasonPart, 0, 2);
    }

    [Fact]
    public void TheCalendarTurnsAreFoundBetweenTwoTicks()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 5, Hanmoe, Cheonwon));
        Assert.Equal(AutoPauseKind.None, AutoPauseRules.Calendar(world, 0, CampaignWorld.TicksPerDay));

        int day = 0;
        int season = WorldDate.Of(world, 0).SeasonIndex;
        while (WorldDate.Of(world, day * CampaignWorld.TicksPerDay).SeasonIndex == season)
        {
            day++;
        }

        int turn = day * CampaignWorld.TicksPerDay;
        Assert.True((AutoPauseRules.Calendar(world, turn - 1, turn) & AutoPauseKind.Season) != 0);

        int year = WorldDate.Of(world, 0).Year;
        while (WorldDate.Of(world, day * CampaignWorld.TicksPerDay).Year == year)
        {
            day++;
        }

        turn = day * CampaignWorld.TicksPerDay;
        Assert.Equal(AutoPauseKind.Year | AutoPauseKind.Season, AutoPauseRules.Calendar(world, turn - 1, turn));
        Assert.True(day < world.DaysPerYear);
        Assert.Equal(world.StrifeBase, world.StrifeYearOf(day - 1));
        Assert.Equal(world.StrifeBase + 1, world.StrifeYearOf(day));
        Assert.Equal(WorldDate.Of(world, turn).StrifeYear, world.StrifeYearOf(day));
    }

    [Fact]
    public void WarOnThePlayersRealmStopsTheClockButOtherWarsDoNot()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 5, Hanmoe, Cheonwon));
        var onUs = new CampaignEvent(0, CampaignEventKind.WarDeclared, 0, -1, -1, 1, Value: 0);
        Assert.Equal(AutoPauseKind.War, AutoPauseRules.Classify(world, onUs, faction: 0, focus: -1));
        Assert.Equal(AutoPauseKind.None, AutoPauseRules.Classify(world, onUs with { Faction = 2, Value = 3 }, faction: 0, focus: -1));
        Assert.Equal(AutoPauseKind.None, AutoPauseRules.Classify(world, onUs, faction: -1, focus: -1));

        var peace = new CampaignEvent(0, CampaignEventKind.PeaceOffered, 0, -1, -1, 1, Value: 0, Amount: 100);
        Assert.Equal(AutoPauseKind.Offer, AutoPauseRules.Classify(world, peace, faction: 0, focus: -1));
    }

    [Fact]
    public void TheFamilyOfThePersonAtTheCentreStopsTheClockAndStrangersDoNot()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 5, Hanmoe, Cheonwon));
        Character? child = world.People.FirstOrDefault(p => p.Father >= 0 && world.CharacterById(p.Father) is not null);
        Assert.NotNull(child);
        int parent = child!.Father;
        Character? stranger = world.People.FirstOrDefault(p => !AutoPauseRules.Kin(world, parent, p.Id));
        Assert.NotNull(stranger);

        var died = new CampaignEvent(0, CampaignEventKind.CharacterDied, 0, -1, -1, child.Faction, CharacterA: child.Id);
        Assert.Equal(AutoPauseKind.Family, AutoPauseRules.Classify(world, died, faction: -1, focus: parent));
        Assert.Equal(AutoPauseKind.None, AutoPauseRules.Classify(world, died with { CharacterA = stranger!.Id }, faction: -1, focus: parent));

        var birth = new CampaignEvent(0, CampaignEventKind.Birth, 0, -1, -1, -1, CharacterA: stranger.Id, CharacterB: parent);
        Assert.Equal(AutoPauseKind.Family, AutoPauseRules.Classify(world, birth, faction: -1, focus: parent));

        var robbed = new CampaignEvent(0, CampaignEventKind.Robbed, 0, -1, -1, -1, CharacterA: parent, Amount: 10);
        Assert.Equal(AutoPauseKind.Danger, AutoPauseRules.Classify(world, robbed, faction: -1, focus: parent));
        Assert.Equal(AutoPauseKind.None, AutoPauseRules.Classify(world, robbed, faction: -1, focus: stranger.Id));
    }

    [Theory]
    [InlineData(CampaignEventKind.BanditsBarred)]
    [InlineData(CampaignEventKind.WildDanger)]
    public void RoadDangersStopForThePlayedTravellerOnly(CampaignEventKind kind)
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 5, Hanmoe, Cheonwon));
        Character hero = world.People.First(p => p.IsAlive);
        Character stranger = world.People.First(p => p.IsAlive && p.Id != hero.Id);
        var danger = new CampaignEvent(0, kind, 0, -1, -1, -1, CharacterA: hero.Id);

        var clock = new WorldClock();
        clock.SetLevel(4);
        AutoPauseKind stop = AutoPauseRules.Classify(world, danger, faction: -1, focus: hero.Id);
        Assert.Equal(AutoPauseKind.Danger, stop);
        Assert.True((AutoPauseRules.Defaults & stop) != 0);
        clock.StopFor(stop);
        Assert.False(clock.Running);
        Assert.Equal(AutoPauseKind.Danger, clock.LastStop);

        Assert.Equal(AutoPauseKind.None, AutoPauseRules.Classify(world, danger, faction: -1, focus: stranger.Id));
        Assert.Equal(AutoPauseKind.None, AutoPauseRules.Classify(world, danger, faction: -1, focus: -1));
    }

    [Theory]
    [InlineData(CampaignEventKind.WildDangerWarded)]
    [InlineData(CampaignEventKind.BanditsGone)]
    [InlineData(CampaignEventKind.BanditsSlipped)]
    public void AvertedRoadDangersDoNotStopTheClock(CampaignEventKind kind)
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 5, Hanmoe, Cheonwon));
        Character hero = world.People.First(p => p.IsAlive);
        var e = new CampaignEvent(0, kind, 0, -1, -1, -1, CharacterA: hero.Id);
        Assert.Equal(AutoPauseKind.None, AutoPauseRules.Classify(world, e, faction: -1, focus: hero.Id));
    }

    [Fact]
    public void TheForemostStopIsTheMostPressingKind()
    {
        Assert.Equal(AutoPauseKind.War, AutoPauseRules.Foremost(AutoPauseKind.Season | AutoPauseKind.War | AutoPauseKind.Family));
        Assert.Equal(AutoPauseKind.Year, AutoPauseRules.Foremost(AutoPauseKind.Year | AutoPauseKind.Discovery));
        Assert.Equal(AutoPauseKind.None, AutoPauseRules.Foremost(AutoPauseKind.None));
        Assert.Equal(AutoPauseRules.All.Count, Enum.GetValues<AutoPauseKind>().Length - 1);
    }

    private static ulong RunAt(int level, int budget, int ticks, bool townWalk = false)
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 11, Hanmoe, Cheonwon)));
        var clock = new WorldClock { TownWalk = townWalk };
        clock.SetLevel(level);
        // A regression in the fractional rate must fail instead of spinning forever.
        for (int frame = 0; simulation.World.Tick < ticks && frame < ticks * 60; frame++)
        {
            int left = budget;
            clock.Advance(Frame, () =>
            {
                if (simulation.World.Tick >= ticks)
                {
                    return false;
                }

                simulation.Step();
                return true;
            }, () => --left <= 0);
        }

        Assert.Equal(ticks, simulation.World.Tick);
        var hasher = new StateHasher();
        hasher.Add(simulation.World.Tick);
        simulation.World.WriteHash(hasher);
        return hasher.Finish();
    }
}
