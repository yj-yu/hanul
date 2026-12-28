using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class RoadWorkReturnTests
{
    [Fact]
    public void OnlyTheAcceptedGatherAtThisStopCanKeepARequestToReturn()
    {
        var content = ContentDatabase.LoadDirectory(RepoPaths.ContentRoot);
        var header = new CampaignSaveHeader(CampaignSetup.BorderWarScenario.Value, "core:culture/hanmoe",
            "core:culture/cheonwon", 711, -1, -1, content.Version, "Wreck", "", "", 0);
        var world = CampaignWorld.Create(CampaignSaveFile.SetupFor(content, header));
        var hero = world.People.First(world.MayTravel);
        header = header with { HeroId = hero.Id };
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id }]);
        var road = world.Ways.First(r => world.WildOf(r) is { Sea: false, Remains: not null }
            && world.Regions[r.A].Owner == world.Regions[r.B].Owner);
        hero.Region = road.A;
        hero.Silver = 50;
        road.Camp = 0;
        road.Remains = 1000;
        int way = world.WayBetween(road.A, road.B);
        world.Advance([new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Region = road.B }]);
        world.Advance([new GatherWildCommand { Tick = world.Tick, PlayerId = player, Sequence = 2, Way = way, Gather = -1 }]);
        var (departure, walked) = world.RoadHaltStamp(hero)!.Value;
        int until = world.LifeOf(hero.Id)!.BusyUntil;
        Assert.True(until > world.Tick);
        var feet = new SavedRoadFooting(hero.Id, way, departure, walked, 1040, 800, -1, -1, 1040, 576);
        var queued = feet with { ReturnAfterWork = until };
        byte[] Save(SavedRoadFooting stop) =>
            CampaignSaveFile.Write(header, new CampaignSaveExtras([], []) { RoadFooting = stop }, world);

        byte[] plain = Save(feet);
        Assert.Equal(51, CampaignSaveFile.ReadHeader(plain).Version);
        Assert.Equal(plain, Save(queued with { ReturnAfterWork = until + 1 }));
        Assert.False((queued with { Walked = walked + 1 }).CanReturnAfterWork(world, hero.Id));
        Assert.False((queued with { Gather = SavedRoadFooting.NoGather }).CanReturnAfterWork(world, hero.Id));
        byte[] selected = Save(queued);
        var loaded = CampaignSaveFile.Restore(content, selected);
        Assert.Equal(54, loaded.Header.Version);
        Assert.Equal(queued, loaded.Extras.RoadFooting);
        Assert.Equal(selected, CampaignSaveFile.Write(loaded.Header, loaded.Extras, loaded.World));
        Assert.Null(loaded.World.QuoteRoadReturn(loaded.World.CharacterById(hero.Id)!));
    }
}
