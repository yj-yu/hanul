using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Hanul.Sim.Numerics;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignPursuitTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private const int Grace = 60;

    [Theory]
    [InlineData(0, true)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(1, false)]
    public void AProtectedChaseKeepsTheQuarryAheadUntilContact(int hunterFaction, bool protectHunter)
    {
        // Exercise both army update orders and the retreat speed bonus on either side.
        var (world, hunter, quarry) = OnRoad(hunterFaction);
        (protectHunter ? hunter : quarry).GraceTicks = Grace;
        Fix64 pace = world.MarchPerTick(hunter, hunter.EdgeFrom, hunter.EdgeTo);
        Fix64 start = hunter.Progress;
        world.Advance([Pursue(hunter, quarry)]);
        Assert.Equal(quarry.Id, hunter.Pursuing);
        Assert.InRange((hunter.Progress - start).Raw, 0, pace.Raw);

        while (world.Tick < Grace - 1)
        {
            Fix64 previous = hunter.Progress;
            world.Advance([]);
            Assert.InRange((hunter.Progress - previous).Raw, 0, pace.Raw);
            Assert.True(hunter.Progress < quarry.Progress);
            Assert.Empty(world.PendingBattles);
        }
        Assert.True(hunter.Progress > start);

        // A reload one tick before protection ends must yield the same encounter.
        byte[] bytes = Save(world);
        var restored = CampaignSaveFile.Restore(Content.Value, bytes).World;
        Assert.Equal(bytes, Save(restored));
        world.Advance([]);
        restored.Advance([]);
        var battle = Assert.Single(world.PendingBattles);
        Assert.Equal(Math.Min(hunter.Id, quarry.Id), battle.ArmyA);
        Assert.Equal(Math.Max(hunter.Id, quarry.Id), battle.ArmyB);
        Assert.Equal(ArmyState.InBattle, hunter.State);
        Assert.Equal(ArmyState.InBattle, quarry.State);
        Assert.Equal(Save(world), Save(restored));
    }

    [Fact]
    public void HaltingPursuitLetsTheColumnPassDuringProtection()
    {
        var (world, hunter, quarry) = OnRoad(0);
        hunter.GraceTicks = Grace;
        world.Advance([Pursue(hunter, quarry)]);
        Assert.Equal(quarry.Id, hunter.Pursuing);
        world.Advance([new ArmyHaltCommand
        {
            Tick = world.Tick, PlayerId = hunter.Faction, Sequence = 0, ArmyId = hunter.Id,
        }]);
        Assert.Equal(-1, hunter.Pursuing);
        while (world.Tick < Grace - 1)
            world.Advance([]);
        Assert.True(hunter.Progress > quarry.Progress);
        Assert.Empty(world.PendingBattles);
    }

    [Fact]
    public void AProtectedQuarryCanStillOutrunSlowerPursuers()
    {
        var (world, riders, spears) = OnRoad(0);
        riders.Progress = spears.Progress + Fix64.One;
        riders.GraceTicks = Grace;
        Fix64 start = spears.Progress;
        Fix64 pace = world.MarchPerTick(spears, spears.EdgeFrom, spears.EdgeTo);
        world.Advance([Pursue(spears, riders)]);
        while (world.Tick < Grace)
            world.Advance([]);

        Assert.Equal(riders.Id, spears.Pursuing);
        Assert.Equal(start + pace * Grace, spears.Progress);
        Assert.True(riders.Progress - spears.Progress > Fix64.One);
        Assert.Empty(world.PendingBattles);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OverlappingColumnsSeparateEvenWhenBothArePursuing(bool mutual)
    {
        var (world, first, second) = OnRoad(0);
        Assert.True(first.Id < second.Id);
        Fix64 start = first.Progress;
        second.Progress = start;
        first.GraceTicks = Grace;
        if (mutual)
            world.Advance([Pursue(first, second), Pursue(second, first)]);
        else
            world.Advance([Pursue(first, second)]);

        // The quarry takes the lead. For mutual pursuit the lower army id breaks the tie.
        Army leader = mutual ? first : second;
        Army follower = mutual ? second : first;
        Assert.True(leader.Progress > start);
        Assert.Equal(start, follower.Progress);
        Assert.Equal(leader.Id, follower.Pursuing);
        Assert.Empty(world.PendingBattles);
    }

    private static ArmyPursueCommand Pursue(Army hunter, Army quarry) => new()
    {
        Tick = 0, PlayerId = hunter.Faction, Sequence = 0, ArmyId = hunter.Id, TargetArmyId = quarry.Id,
    };

    private static CampaignSaveHeader Header(int tick) => new(
        "core:scenario/border_war", "core:culture/hanmoe", "core:culture/cheonwon", Seed: 7,
        PlayerFaction: 0, HeroId: -1, ContentVersion: Content.Value.Version,
        Title: "Pursuit", Subtitle: "", SavedAt: "now", Tick: tick);

    private static byte[] Save(CampaignWorld world) =>
        CampaignSaveFile.Write(Header(world.Tick), new CampaignSaveExtras([], []), world);

    private static (CampaignWorld World, Army Hunter, Army Quarry) OnRoad(int hunterFaction)
    {
        var world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, Header(0)));
        Army hunter = Place(hunterFaction, UnitRole.Cavalry, Fix64.FromInt(6));
        Army quarry = Place(1 - hunterFaction, UnitRole.Spear, hunter.Progress + Fix64.FromFraction(1, 5));
        return (world, hunter, quarry);

        Army Place(int faction, UnitRole role, Fix64 progress)
        {
            Army army = world.Armies.First(a => a.Faction == faction);
            ArmySquad squad = army.Squads.First(s => Content.Value.GetUnit(s.Unit).Role == role);
            army.Squads.Clear();
            army.Squads.Add(squad);
            army.Node = -1;
            army.EdgeFrom = world.RegionIndexOf(ContentId.Parse("core:region/bukgwan"));
            army.EdgeTo = world.RegionIndexOf(ContentId.Parse("core:region/nakunseong"));
            army.Progress = progress;
            army.State = ArmyState.Marching;
            return army;
        }
    }
}
