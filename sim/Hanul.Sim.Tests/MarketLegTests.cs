using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class MarketLegTests
{
    [Fact]
    public void OnlyAConfirmedMarketRideUpgradesTheSaveAndTurningBackCannotClaimArrival()
    {
        var content = ContentDatabase.LoadDirectory(RepoPaths.ContentRoot);
        var header = new CampaignSaveHeader(CampaignSetup.BorderWarScenario.Value, "core:culture/hanmoe",
            "core:culture/cheonwon", 711, -1, -1, content.Version, "Market road", "", "", 0);
        var world = CampaignWorld.Create(CampaignSaveFile.SetupFor(content, header));
        var hero = world.People.First(p => p.Post == CharacterPost.Drifter && world.MayTravel(p)
            && world.CityAt(p.Region) != null && world.WaysOf(p.Region).Any(i => i >= 0));
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id }]);
        int from = hero.Region;
        int to = world.TravelLinksOf(from).First(r => world.CityAt(r) != null && world.WayBetween(from, r) >= 0
            && world.TravelObstacle(hero, r) == null);
        var leg = new SavedMarketLeg(from, to);
        Assert.False(leg.Fits(world, hero.Id));

        var ride = new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Region = to };
        world.Advance([ride]);
        Assert.Equal(to, hero.TravelTo);
        Assert.True(leg.Fits(world, hero.Id));
        header = header with { HeroId = hero.Id, Tick = world.Tick };
        var extras = new CampaignSaveExtras([], []);
        var plain = CampaignSaveFile.Write(header, extras, world);
        Assert.Equal(1, CampaignSaveFile.ReadHeader(plain).Version);
        Assert.Null(CampaignSaveFile.Restore(content, plain).Extras.MarketLeg);
        foreach (var wrong in new[] { new SavedMarketLeg(to, from), leg with { ArrivalTick = world.Tick } })
            Assert.Equal(plain, CampaignSaveFile.Write(header, extras with { MarketLeg = wrong }, world));

        var saved = CampaignSaveFile.Write(header, extras with { MarketLeg = leg }, world);
        var restored = CampaignSaveFile.Restore(content, saved);
        Assert.Equal(48, restored.Header.Version);
        Assert.Equal(leg, restored.Extras.MarketLeg);
        Assert.Equal(saved, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));

        world.Advance([ride with { Tick = world.Tick, Sequence = 2, Region = from }]);
        Assert.Equal(-1, hero.TravelTo);
        Assert.False(leg.Fits(world, hero.Id));
        Assert.False(new SavedMarketLeg(to, from, world.Tick).Fits(world, hero.Id));
    }
}
