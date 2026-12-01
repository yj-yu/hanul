using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignRoadGreetingTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APassingTravellerIsRememberedWithTheJourneyTheyActuallyHad(bool opposite)
    {
        var (setup, world, hero, traveller) = Prepare(opposite);
        RoadGreeting greeting = Assert.IsType<RoadGreeting>(world.QuoteRoadGreeting(hero, traveller));
        Assert.Equal(traveller.TravelTo, greeting.Destination);
        int expectedRelation = hero.RelationWith(traveller.Id) + 1;
        int expectedOtherRelation = traveller.RelationWith(hero.Id) + 1;
        int heroArrival = hero.ArriveTick;

        CampaignWorld restored = Reload(setup, Save(world));
        Assert.False(world.RemembersRoadGreeting(traveller.Id, hero.Id));
        Greet(world, hero, greeting);
        Greet(restored, restored.CharacterById(hero.Id)!, greeting);

        Assert.Equal(heroArrival, hero.ArriveTick);
        Assert.Equal(greeting.Arrival, traveller.ArriveTick);
        Assert.Equal(expectedRelation, hero.RelationWith(traveller.Id));
        Assert.Equal(expectedOtherRelation, traveller.RelationWith(hero.Id));
        Assert.Contains(world.SoulOf(hero.Id)!.Memories, memory => memory.Kind == MemoryKind.MetOnRoad &&
            memory.Other == traveller.Id && memory.Value == greeting.Way);
        Assert.Contains(world.SoulOf(traveller.Id)!.Memories, memory => memory.Kind == MemoryKind.MetOnRoad &&
            memory.Other == hero.Id && memory.Value == greeting.Way);

        Explorer explorer = world.ExplorerOf(hero.Id)!;
        JournalEntry visit = Assert.Single(explorer.Journal, entry => entry.Kind == JournalKind.NamedRoadGreeting);
        Assert.Equal(greeting.Destination, visit.Region);
        Assert.Equal(traveller.Id, visit.Site);
        Assert.Equal(greeting.Way, visit.Value);
        Assert.Contains(world.Events, item => item.Kind == CampaignEventKind.NamedRoadGreeting &&
            item.CharacterA == hero.Id && item.CharacterB == traveller.Id);
        Assert.Null(world.QuoteRoadGreeting(hero, traveller));
        Assert.True(world.RemembersRoadGreeting(traveller.Id, hero.Id));
        Assert.True(restored.RemembersRoadGreeting(traveller.Id, hero.Id));
        Assert.Equal(Save(world), Save(restored));
        Assert.Equal(Hash(world), Hash(restored));

        Greet(world, hero, greeting);
        Assert.Equal(expectedRelation, hero.RelationWith(traveller.Id));
        Assert.Single(explorer.Journal, entry => entry.Kind == JournalKind.NamedRoadGreeting);
    }

    [Fact]
    public void TheSameRoadIsNotEnoughAndAnOldArrivalCannotBeReused()
    {
        var (_, world, hero, traveller) = Prepare(opposite: true);
        RoadGreeting quote = Assert.IsType<RoadGreeting>(world.QuoteRoadGreeting(hero, traveller));
        int relation = hero.RelationWith(traveller.Id);
        traveller.ArriveTick += 1;
        Assert.NotNull(world.QuoteRoadGreeting(hero, traveller));
        Greet(world, hero, quote);
        Assert.Equal(relation, hero.RelationWith(traveller.Id));

        traveller.ArriveTick = world.Tick + world.TravelTicks(traveller.Region, traveller.TravelTo);
        Assert.Null(world.QuoteRoadGreeting(hero, traveller));
        Greet(world, hero, quote);
        traveller.TravelTo = -1;
        Assert.Null(world.QuoteRoadGreeting(hero, traveller));
        Assert.DoesNotContain(world.ExplorerOf(hero.Id)!.Journal, entry => entry.Kind == JournalKind.NamedRoadGreeting);
    }

    private static (CampaignSetup Setup, CampaignWorld World, Character Hero, Character Traveller) Prepare(bool opposite)
    {
        var setup = CampaignSetup.BorderWar(Content.Value, 630, ContentId.Parse("core:culture/hanmoe"),
            ContentId.Parse("core:culture/cheonwon"));
        CampaignWorld world = CampaignWorld.Create(setup);
        Character[] riders = world.People.Where(world.MayTravel).Take(2).ToArray();
        Character hero = riders[0];
        Character traveller = riders[1];
        world.Advance(new SimCommand[]
        {
            new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id },
        });
        Way way = world.Ways.First(way => !world.WildOf(way).Sea && world.HasTown(way.A) && world.HasTown(way.B));
        hero.Region = way.A;
        hero.TravelTo = way.B;
        hero.ArriveTick = world.Tick + world.RideTicks(hero, way.A, way.B) / 2;
        traveller.Region = opposite ? way.B : way.A;
        traveller.TravelTo = opposite ? way.A : way.B;
        traveller.ArriveTick = world.Tick + world.TravelTicks(traveller.Region, traveller.TravelTo) / 2;
        return (setup, world, hero, traveller);
    }

    private static void Greet(CampaignWorld world, Character hero, RoadGreeting quote) =>
        world.Advance(new SimCommand[]
        {
            new GreetRoadRiderCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = world.Tick, Greeting = quote },
        });

    private static byte[] Save(CampaignWorld world)
    {
        var writer = new SimWriter();
        world.Save(writer);
        return writer.ToArray();
    }

    private static CampaignWorld Reload(CampaignSetup setup, byte[] bytes)
    {
        CampaignWorld world = CampaignWorld.Create(setup);
        var reader = new SimReader(bytes);
        world.Load(reader);
        Assert.True(reader.EndOfData);
        return world;
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
