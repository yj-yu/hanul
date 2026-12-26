using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignGateGuideTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly CampaignSaveHeader Header = new(CampaignSetup.BorderWarScenario.Value, "core:culture/hanmoe",
        "core:culture/cheonwon", 7, -1, -1, Content.Value.Version, "Gate guide", "", "", 0);

    [Fact]
    public void OnlyTheFreeAdultOffersToWalkAndSkippingTheMorningPreservesTheMealStory()
    {
        var (world, hero, adult) = YesterdayAtTheGate();
        int dawn = CampaignWorld.TicksPerDay + 6 * CampaignWorld.TicksPerHour;
        Clock(world, dawn - 1);
        Assert.Null(world.GateGuideFor(hero));
        Clock(world, dawn);
        GateGuide offer = Assert.IsType<GateGuide>(world.GateGuideFor(hero));
        Assert.Equal(adult.Id, offer.Guide);

        // Neither the child nor the parent responsible for them can take over.
        adult.Region = offer.Destination;
        Assert.Null(world.GateGuideFor(hero));
        adult.Region = hero.Region;
        Clock(world, dawn + 6 * CampaignWorld.TicksPerHour);
        Assert.Null(world.GateGuideFor(hero));
        Accept(world, hero.Id, offer);
        Assert.NotNull(world.RoadFoodReunionWith(hero, adult));
        Assert.Empty(Directions(world, hero.Id));
    }

    [Fact]
    public void ChangedRoadOrRefusalInvalidatesAnOfferWithoutSettlingTheDebt()
    {
        var (world, hero, adult) = YesterdayAtTheGate();
        GateGuide offer = Assert.IsType<GateGuide>(world.GateGuideFor(hero));
        Accept(world, hero.Id, offer with { Beyond = offer.Town });
        Assert.Empty(Directions(world, hero.Id));
        Way way = world.Ways[world.WayBetween(hero.Region, offer.Destination)];
        way.Camp = 1;
        Accept(world, hero.Id, offer);
        Assert.Empty(Directions(world, hero.Id));
        way.Camp = 0;
        Assert.Equal(offer, world.GateGuideFor(hero));
        adult.ChangeRelation(hero.Id, -200);
        Assert.Null(world.GateGuideFor(hero));
        Accept(world, hero.Id, offer);
        Assert.NotNull(world.RoadFoodReunionWith(hero, adult));
        Assert.Empty(Directions(world, hero.Id));
    }

    [Fact]
    public void DirectionsRevealTheNextUnknownTownExactlyOnceAcrossSaveAndReplay()
    {
        var (world, hero, adult) = YesterdayAtTheGate();
        ulong before = Hash(world);
        GateGuide offer = Assert.IsType<GateGuide>(world.GateGuideFor(hero));
        Assert.Equal(before, Hash(world));
        Assert.Contains(offer.Destination, world.LinksOf(offer.Town));
        Assert.Contains(offer.Beyond, world.LinksOf(offer.Destination));
        Assert.Equal(RegionKnowledge.Unknown, world.ExplorerOf(hero.Id)!.Regions[offer.Beyond]);
        var replay = Reload(world, hero.Id);
        foreach (var run in new[] { world, replay })
        {
            Character traveller = run.CharacterById(hero.Id)!;
            Assert.Equal(offer, run.GateGuideFor(traveller));
            Accept(run, hero.Id, offer);
            Assert.Equal(RegionKnowledge.Known, run.ExplorerOf(hero.Id)!.Regions[offer.Beyond]);
            JournalEntry note = Assert.Single(Directions(run, hero.Id));
            Assert.Equal(new JournalEntry(run.Day, JournalKind.RoadFoodDirections, offer.Destination, adult.Id, offer.Town), note);
            RoadItinerary route = Assert.IsType<RoadItinerary>(run.RoadDirectionsItinerary(traveller, note));
            Assert.Equal(offer.Destination, Assert.Single(route.Regions));
            Assert.Contains(run.Events, e => e.Kind == CampaignEventKind.RoadFoodDirectionsShared
                && e.Region == offer.Beyond && e.Amount == offer.Destination && e.CharacterB == adult.Id);
            Assert.Null(run.RoadFoodReunionWith(traveller, run.CharacterById(adult.Id)!));
        }
        Assert.Equal(Hash(world), Hash(replay));

        var resumed = Reload(world, hero.Id);
        Assert.Null(resumed.GateGuideFor(resumed.CharacterById(hero.Id)!));
        Accept(resumed, hero.Id, offer);
        Assert.Single(Directions(resumed, hero.Id));
        Assert.Single(resumed.SoulOf(adult.Id)!.Memories, m => m.Kind == MemoryKind.RoadFoodDiscussed && m.Other == hero.Id);
    }

    // A parent, an adult sibling and a child shared the same meal in the capital.
    private static (CampaignWorld World, Character Hero, Character Adult) YesterdayAtTheGate()
    {
        var world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, Header));
        var hero = world.People.First(p => p.Post == CharacterPost.Drifter && p.IsAlive);
        hero.Region = world.CapitalOf(1);
        world.Advance([new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id, Needs = true,
        }]);
        int parent = world.RulerOf(1)!.Spouse;
        var family = world.People.Where(p => p.Id == parent || p.Father == parent || p.Mother == parent).ToArray();
        int fish = world.CommodityIndexOf(ContentId.Parse("core:commodity/fish"));
        foreach (var member in family)
            world.SoulOf(member.Id)!.Remember(new Memory(0, MemoryKind.ReceivedRoadFood, hero.Id, hero.Region, fish));
        Clock(world, CampaignWorld.TicksPerDay + 9 * CampaignWorld.TicksPerHour + 5);
        return (world, hero, family.Single(p => p.Id != parent && p.IsAdultAt(world.Day, world.DaysPerYear)));
    }

    private static void Clock(CampaignWorld world, int tick) =>
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, tick);

    private static IEnumerable<JournalEntry> Directions(CampaignWorld world, int hero) =>
        world.ExplorerOf(hero)!.Journal.Where(entry => entry.Kind == JournalKind.RoadFoodDirections);

    private static void Accept(CampaignWorld world, int hero, GateGuide offer) =>
        world.Advance([new AcceptGateGuideCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero), Sequence = world.Tick, Offer = offer,
        }]);

    private static CampaignWorld Reload(CampaignWorld world, int hero)
    {
        byte[] file = CampaignSaveFile.Write(Header with { HeroId = hero, Tick = world.Tick }, new CampaignSaveExtras([], []), world);
        var copy = CampaignSaveFile.Restore(Content.Value, file);
        Assert.Equal(file, CampaignSaveFile.Write(copy.Header, copy.Extras, copy.World));
        Assert.Equal(Hash(world), Hash(copy.World));
        return copy.World;
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hash = new StateHasher();
        hash.Add(world.Tick);
        world.WriteHash(hash);
        return hash.Finish();
    }
}
