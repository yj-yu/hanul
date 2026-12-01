using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignRoadItineraryTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Fact]
    public void ALongerDetourCanSaveGateFeesWithoutChangingTheTraveller()
    {
        (CampaignWorld world, Character hero, _) = Start();
        var before = new StateHasher();
        world.WriteHash(before);
        IReadOnlyList<RoadItinerary> routes = world.RoadItineraries(hero, 3);

        Assert.Equal(2, routes.Count);
        Assert.Equal(new[] { 0, 1, 3 }, routes[0].Regions);
        Assert.Equal(new[] { 0, 2, 3 }, routes[1].Regions);
        Assert.Equal(9, routes[0].GateFees);
        Assert.Equal(0, routes[1].GateFees);
        Assert.Equal(world.RideTicks(0, 1) + world.RideTicks(1, 3), routes[0].Ticks);
        Assert.True(routes[0].Ticks < routes[1].Ticks);
        var after = new StateHasher();
        world.WriteHash(after);
        Assert.Equal(before.Finish(), after.Finish());

        int tick = world.Tick;
        world.Advance(new SimCommand[]
        {
            new TravelCommand { Tick = tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, Region = routes[1].Regions[1] },
        });
        Assert.Equal(2, hero.TravelTo);
        Assert.Equal(tick + world.RideTicks(0, 2), hero.ArriveTick);
        Assert.Empty(world.RoadItineraries(hero, 3));
    }

    [Fact]
    public void ARouteCannotUseAnUnknownRelayOrRevealAnUnknownDestination()
    {
        (CampaignWorld world, Character hero, Explorer explorer) = Start();
        explorer.Regions[1] = RegionKnowledge.Unknown;
        Assert.Equal(new[] { 0, 2, 3 }, Assert.Single(world.RoadItineraries(hero, 3)).Regions);
        explorer.Regions[2] = RegionKnowledge.Unknown;
        Assert.Empty(world.RoadItineraries(hero, 3));
        explorer.Regions[2] = RegionKnowledge.Visited;
        explorer.Regions[3] = RegionKnowledge.Unknown;
        Assert.Empty(world.RoadItineraries(hero, 3));
    }

    private static (CampaignWorld World, Character Hero, Explorer Explorer) Start()
    {
        ContentId culture = ContentId.Parse("core:culture/cheonwon");
        ContentId[] ids = Enumerable.Range(0, 4).Select(i => ContentId.Parse($"core:region/route_test_{i}")).ToArray();
        var names = new LocalizedText { Ko = "Test", En = "Test" };
        Region Place(int id, int x, int y, params int[] links) => new()
        {
            Id = ids[id], Names = names, Culture = culture, Terrain = Terrain.Plain, Position = new MapPoint(x, y),
            Capital = id == 0, City = new Settlement { Names = names, Walls = 0 }, Food = 50,
            Neighbours = links.Select(i => new RegionLink { Region = ids[i], Road = true }).ToArray(),
        };
        var setup = new CampaignSetup(Content.Value, 711, new[] { new FactionSetup(culture, names) }, Array.Empty<ArmyPlacement>(),
            new[] { Place(0, 0, 0, 1, 2), Place(1, 22, 0, 0, 3), Place(2, 15, 240, 0, 3), Place(3, 44, 0, 1, 2) });
        CampaignWorld world = CampaignWorld.Create(setup);
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter
            && p.IsAdultAt(world.Day, world.DaysPerYear));
        world.Advance(new SimCommand[]
        {
            new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id },
        });
        hero.Region = 0;
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        Array.Fill(explorer.Regions, RegionKnowledge.Known);
        explorer.Regions[0] = RegionKnowledge.Visited;
        Way gate = world.Ways[world.WayBetween(0, 1)];
        gate.TollBy = 0;
        gate.Toll = 3;
        return (world, hero, explorer);
    }
}
