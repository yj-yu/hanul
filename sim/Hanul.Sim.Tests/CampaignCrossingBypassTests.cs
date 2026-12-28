using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignCrossingBypassTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    private static (CampaignWorld World, CampaignSaveHeader Header, Character Hero) Opening(bool winter = false)
    {
        var header = new CampaignSaveHeader(CampaignSetup.BorderWarScenario.Value, "core:culture/hanmoe",
            "core:culture/cheonwon", 7, -1, -1, Content.Value.Version, "백수관", "", "", 0);
        var setup = CampaignSaveFile.SetupFor(Content.Value, header);
        if (winter)
            setup = new CampaignSetup(setup.Content, setup.Seed, setup.Factions, setup.Armies, setup.Regions,
                setup.LevyPercent, setup.Calendar, setup.Calendar!.IndexOf("winter"));
        var world = CampaignWorld.Create(setup.WithHero(new HeroSetup
        {
            GivenName = "다온", FamilyName = "솔내", Abilities = [55, 50, 45, 55, 45],
            Culture = ContentId.Parse(header.Right), Origin = ContentId.Parse("core:region/baeksugwan"),
        }));
        return (world, header with { HeroId = world.CreatedHero }, world.People[world.CreatedHero]);
    }

    private static int Region(CampaignWorld world, string id) => world.RegionIndexOf(ContentId.Parse($"core:region/{id}"));

    private static ClaimHeroCommand Claim(Character hero) => new()
    {
        Tick = 0, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id, Needs = true,
    };

    [Fact]
    public void FirstDepartureLearnsOnlyTheNamedPassAndKeepsBothStopsOnReload()
    {
        var (world, header, hero) = Opening();
        int from = Region(world, "baeksugwan"), via = Region(world, "dolgol"), to = Region(world, "baramjae");
        Assert.Equal(from, hero.Region);
        Assert.True(world.IsIceRoad(from, to));
        Assert.Equal("seasonal_crossing", world.TravelObstacle(hero, to));
        Assert.False(world.IsHero(hero.Id));
        Assert.True(world.CanMarkCrossingBypass(hero, via, to));

        // The paused opening queues the claim and the ride in the same tick.
        var claim = Claim(hero);
        var ride = new TravelCommand { Tick = 0, PlayerId = claim.PlayerId, Sequence = 1, Region = via };
        Assert.Equal(-1, ride.MarkedCrossing);
        var ordinary = Opening();
        Assert.True(ordinary.World.CanMarkCrossingBypass(ordinary.Hero, via, to));
        ordinary.World.Advance([claim, ride]);
        world.Advance([claim, ride with { MarkedCrossing = to }]);
        Assert.Equal(via, ordinary.Hero.TravelTo);
        Assert.Equal((via, ordinary.Hero.ArriveTick), (hero.TravelTo, hero.ArriveTick));
        Assert.False(world.CanMarkCrossingBypass(hero, via, to));
        var baseline = Assert.IsType<Explorer>(ordinary.World.ExplorerOf(ordinary.Hero.Id));
        var map = Assert.IsType<Explorer>(world.ExplorerOf(hero.Id));
        Assert.Equal(RegionKnowledge.Unknown, baseline.Regions[to]);
        var expected = baseline.Regions.ToArray();
        expected[to] = RegionKnowledge.Known;
        Assert.Equal(expected, map.Regions);
        Assert.Equal(baseline.Sites, map.Sites);

        var plan = new CampaignRoadPlan(hero.Id, from, [via, to], null);
        byte[] bytes = CampaignSaveFile.Write(header with { Tick = world.Tick }, new CampaignSaveExtras([], [], plan), world);
        var saved = CampaignSaveFile.Restore(Content.Value, bytes);
        Assert.Equal(expected, saved.World.ExplorerOf(hero.Id)!.Regions);
        Assert.Equal(via, saved.World.CharacterById(hero.Id)!.TravelTo);
        Assert.Equal(new[] { via, to }, Assert.IsType<CampaignRoadPlan>(saved.Extras.RoadPlan).Stops);
        Assert.Equal(bytes, CampaignSaveFile.Write(saved.Header, saved.Extras, saved.World));
    }

    [Theory]
    [InlineData(false, "dolgol", "huinmoe")] // No seasonal crossing from Baeksu.
    [InlineData(false, "bukgwan", "baramjae")] // No second leg from Bukgwan.
    [InlineData(false, "dolgol", null)] // A malformed negative id cannot act like the unmarked default.
    [InlineData(true, "dolgol", "baramjae")] // The ice road is open.
    public void InvalidMarkRejectsEvenAnOtherwiseLegalFirstLeg(bool winter, string stop, string? name)
    {
        var (world, _, hero) = Opening(winter);
        var claim = Claim(hero);
        world.Advance([claim]);
        int via = Region(world, stop), to = name is null ? -2 : Region(world, name);
        Assert.Null(world.TravelObstacle(hero, via));
        if (winter) Assert.Null(world.TravelObstacle(hero, to));
        else Assert.True(world.CanMarkCrossingBypass(hero, Region(world, "dolgol"), Region(world, "baramjae")));
        Assert.False(world.CanMarkCrossingBypass(hero, via, to));
        var before = world.ExplorerOf(hero.Id)!.Regions.ToArray();
        world.Advance([new TravelCommand
        {
            Tick = world.Tick, PlayerId = claim.PlayerId, Sequence = 1, Region = via, MarkedCrossing = to,
        }]);
        Assert.Equal(-1, hero.TravelTo);
        Assert.Equal(before, world.ExplorerOf(hero.Id)!.Regions);
    }
}
