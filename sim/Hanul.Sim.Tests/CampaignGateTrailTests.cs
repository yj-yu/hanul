using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignGateTrailTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly CampaignSaveHeader Header = new(CampaignSetup.BorderWarScenario.Value, "core:culture/hanmoe",
        "core:culture/cheonwon", 7, -1, -1, Content.Value.Version, "Gate trail", "", "", 0);

    [Fact]
    public void OnlyTheTravellerWhoListenedRecognisesTheForkAfterArrivalAndReload()
    {
        var (world, hero, offer) = Morning();
        var skipped = Reload(world, hero);
        Character alone = skipped.CharacterById(hero.Id)!;
        Arrive(skipped, alone, offer.Destination);
        Assert.Equal(RegionKnowledge.Known, skipped.ExplorerOf(alone.Id)!.Regions[offer.Beyond]);
        Assert.Null(skipped.GateTrailFor(alone));

        Listen(world, hero, offer);
        Assert.Null(world.GateTrailFor(hero));
        var riding = Reload(world, hero);
        Character rider = riding.CharacterById(hero.Id)!;
        Arrive(riding, rider, offer.Destination);
        var expected = Assert.IsType<GateTrail>(riding.GateTrailFor(rider));
        Assert.Equal((offer.Guide, offer.Town, offer.Destination, offer.Beyond),
            (expected.Guide, expected.Origin, expected.Destination, expected.Beyond));
        Assert.False(expected.Blocked);
        var resumed = Reload(riding, rider);
        Character returned = resumed.CharacterById(hero.Id)!;
        byte[] before = Save(resumed, returned);
        Assert.Equal(expected, resumed.GateTrailFor(returned));
        Assert.Equal(before, Save(resumed, returned));
        Arrive(resumed, returned, offer.Beyond);
        Assert.Null(resumed.GateTrailFor(returned));
        Arrive(resumed, returned, offer.Destination);
        Assert.Equal(expected, resumed.GateTrailFor(returned));
    }

    [Fact]
    public void AdviceEndingAtTheFirstTownDoesNotClaimAnAlreadyKnownRoad()
    {
        var (world, hero, offer) = Morning();
        // Leave exactly one known, unvisited town past the fork. It was on the map before the conversation.
        var regions = world.ExplorerOf(hero.Id)!.Regions;
        foreach (int region in world.LinksOf(offer.Town).Concat(world.LinksOf(offer.Destination)))
            if (region != offer.Destination) regions[region] = RegionKnowledge.Visited;
        regions[offer.Beyond] = RegionKnowledge.Known;
        var shortWalk = Assert.IsType<GateGuide>(world.GateGuideFor(hero));
        Assert.Equal(offer.Destination, shortWalk.Destination);
        Assert.Equal(-1, shortWalk.Beyond);
        Listen(world, hero, shortWalk);
        Assert.NotNull(world.RoadDirectionsFor(hero, shortWalk.Destination));
        Arrive(world, hero, shortWalk.Destination);
        Assert.Null(world.GateTrailFor(hero));
    }

    [Fact]
    public void NewCampChangesTheSafeChoiceWithoutRewritingTheGuidesDirections()
    {
        var (world, hero, offer) = Morning();
        Listen(world, hero, offer);
        Arrive(world, hero, offer.Destination);
        var original = Assert.IsType<GateTrail>(world.GateTrailFor(hero));
        Way road = world.Ways[world.WayBetween(hero.Region, offer.Beyond)];
        road.Camp = 1;
        var warning = Assert.IsType<GateTrail>(world.GateTrailFor(hero));
        Assert.True(warning.Blocked);
        Assert.Equal(offer.Beyond, warning.Beyond);
        Assert.NotEqual(offer.Beyond, warning.Alternative);
        Assert.Contains(warning.Alternative, world.LinksOf(hero.Region));
        Assert.Null(world.TravelObstacle(hero, warning.Alternative));
        Assert.Equal(0, world.Ways[world.WayBetween(hero.Region, warning.Alternative)].Camp);

        foreach (int region in world.LinksOf(hero.Region))
            if (world.WayBetween(hero.Region, region) is >= 0 and var way) world.Ways[way].Camp = 1;
        var stranded = Assert.IsType<GateTrail>(world.GateTrailFor(hero));
        Assert.True(stranded.Blocked);
        Assert.Equal(-1, stranded.Alternative);
        road.Camp = 0;
        Assert.Equal(original, world.GateTrailFor(hero));
    }

    private static (CampaignWorld, Character, GateGuide) Morning()
    {
        var world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, Header));
        var hero = world.People.First(p => p.Post == CharacterPost.Drifter && p.IsAlive);
        hero.Region = world.CapitalOf(1);
        world.Advance([new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id, Needs = true,
        }]);
        int parent = world.RulerOf(1)!.Spouse;
        var guest = world.People.Single(p => (p.Father == parent || p.Mother == parent) && p.IsAdultAt(1, world.DaysPerYear));
        int fish = world.CommodityIndexOf(ContentId.Parse("core:commodity/fish"));
        world.SoulOf(guest.Id)!.Remember(new Memory(0, MemoryKind.ReceivedRoadFood, hero.Id, hero.Region, fish));
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, CampaignWorld.TicksPerDay + 9 * CampaignWorld.TicksPerHour + 5);
        var offer = Assert.IsType<GateGuide>(world.GateGuideFor(hero));
        Assert.True(offer.Beyond >= 0);
        return (world, hero, offer);
    }

    private static void Listen(CampaignWorld world, Character hero, GateGuide offer) =>
        world.Advance([new AcceptGateGuideCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = world.Tick, Offer = offer,
        }]);

    // Move directly to the last step of the journey so ExplorationStep performs its normal arrival.
    private static void Arrive(CampaignWorld world, Character hero, int region)
    {
        hero.Region = region;
        world.Advance([]);
        Assert.Equal(RegionKnowledge.Visited, world.ExplorerOf(hero.Id)!.Regions[region]);
    }

    private static byte[] Save(CampaignWorld world, Character hero) =>
        CampaignSaveFile.Write(Header with { HeroId = hero.Id, Tick = world.Tick }, new CampaignSaveExtras([], []), world);

    private static CampaignWorld Reload(CampaignWorld world, Character hero)
    {
        byte[] bytes = Save(world, hero);
        var copy = CampaignSaveFile.Restore(Content.Value, bytes);
        Assert.Equal(bytes, CampaignSaveFile.Write(copy.Header, copy.Extras, copy.World));
        return copy.World;
    }
}
