using Hanul.Shared.Actions;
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
        Assert.True(world.CanTalkOnRoad(hero, traveller));
        Assert.True(world.RemembersRoadGreeting(traveller.Id, hero.Id));
        Assert.True(restored.RemembersRoadGreeting(traveller.Id, hero.Id));
        Assert.Equal(Save(world), Save(restored));
        Assert.Equal(Hash(world), Hash(restored));

        Greet(world, hero, greeting);
        Assert.Equal(expectedRelation, hero.RelationWith(traveller.Id));
        Assert.Single(explorer.Journal, entry => entry.Kind == JournalKind.NamedRoadGreeting);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DisplayProgressUsesTheCurrentArrivalAndDoesNotChangeState(bool opposite)
    {
        var (_, world, hero, traveller) = Prepare(opposite);
        int duration = world.TravelTicks(traveller.Region, traveller.TravelTo);
        Assert.Null(world.RecordedRoadProgress(traveller));
        Assert.NotNull(world.QuoteRoadGreeting(hero, traveller));
        int before = world.RoadGreetingProgress(traveller);
        traveller.ArriveTick = world.Tick + duration;
        ulong hash = Hash(world);
        Assert.Equal(0, world.RoadGreetingProgress(traveller));
        Assert.True(before > 0);
        Assert.Null(world.QuoteRoadGreeting(hero, traveller));
        Assert.False(world.CanTalkOnRoad(hero, traveller));
        Assert.Equal(hash, Hash(world));

        traveller.ArriveTick = world.Tick;
        Assert.Equal(1000, world.RoadGreetingProgress(traveller));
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStoppedHeroCanShareOneFoodAndTheTravellerRemembersAcrossSave(bool opposite)
    {
        var (setup, world, hero, traveller) = Prepare(opposite);
        int fish = world.CommodityIndexOf(ContentId.Parse("core:commodity/fish"));
        int timber = world.CommodityIndexOf(ContentId.Parse("core:commodity/timber"));
        Assert.Null(world.QuoteRoadFoodGift(hero, traveller));
        Halt(world, hero);
        world.WayfarerOf(hero.Id)!.Satchel[fish] = 2;
        world.WayfarerOf(hero.Id)!.Satchel[timber] = 4;
        RoadGreeting greeting = Assert.IsType<RoadGreeting>(world.QuoteRoadGreeting(hero, traveller));
        Greet(world, hero, greeting);
        Assert.Null(world.QuoteRoadGreeting(hero, traveller));
        RoadFoodGift gift = Assert.IsType<RoadFoodGift>(world.QuoteRoadFoodGift(hero, traveller));
        Assert.Equal(fish, gift.Commodity);
        int travellerRegard = traveller.RelationWith(hero.Id);
        CampaignWorld restored = Reload(setup, Save(world));
        Give(world, hero, gift);
        Give(restored, restored.CharacterById(hero.Id)!, gift);

        Assert.Equal(1, world.WayfarerOf(hero.Id)!.Satchel[fish]);
        Assert.Equal(4, world.WayfarerOf(hero.Id)!.Satchel[timber]);
        Assert.Equal(gift.Contact.Arrival, traveller.ArriveTick);
        Assert.Equal(travellerRegard + 3, traveller.RelationWith(hero.Id));
        Assert.Contains(world.SoulOf(traveller.Id)!.Memories, memory => memory.Kind == MemoryKind.ReceivedRoadFood &&
            memory.Other == hero.Id && memory.Value == fish);
        Assert.Contains(world.Events, item => item.Kind == CampaignEventKind.RoadFoodGiven &&
            item.CharacterA == hero.Id && item.CharacterB == traveller.Id && item.Amount == fish);
        Assert.Equal(Save(world), Save(restored));
        Assert.Equal(Hash(world), Hash(restored));

        Assert.Null(world.QuoteRoadFoodGift(hero, traveller));
        Give(world, hero, gift);
        Assert.Equal(1, world.WayfarerOf(hero.Id)!.Satchel[fish]);
        Assert.Equal(travellerRegard + 3, traveller.RelationWith(hero.Id));
    }

    [Theory]
    [InlineData(0, "food_receipt")]
    [InlineData(1, "food_bowl")]
    public void TheActualRecipientRaisesTheMealAgainAfterReachingTown(int option, string next)
    {
        var (_, world, hero, traveller) = Prepare(opposite: false);
        Halt(world, hero);
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        int fish = world.CommodityIndexOf(ContentId.Parse("core:commodity/fish"));
        world.WayfarerOf(hero.Id)!.Satchel[fish] = 1;
        Give(world, hero, Assert.IsType<RoadFoodGift>(world.QuoteRoadFoodGift(hero, traveller)));
        Assert.Equal(0, world.WayfarerOf(hero.Id)!.Satchel[fish]);
        int town = traveller.TravelTo;
        Assert.NotNull(world.CityAt(town));
        Soul resident = world.SoulOf(traveller.Id)!;
        resident.Aim = Enumerable.Range(0, world.AimList.Count).First(i => world.AimList[i].Kind == AimKind.Fortune);
        resident.RestUntil = 8;
        world.Advance([new HaltOnWayCommand { Tick = world.Tick, PlayerId = player, Sequence = world.Tick, Halt = false }]);
        ContentId story = ContentId.Parse("core:event/zzz_living_food");
        while (world.Day < 4 && !world.PendingCourtEvents.Any(item => item.Subject == hero.Id && item.EventId == story))
        {
            world.Advance([]);
        }

        PendingCourtEvent? pending = world.PendingCourtEvents.SingleOrDefault(item => item.Subject == hero.Id && item.EventId == story);
        Assert.True(pending is not null, $"Day {world.Day}, destination {town}, player at {world.LocationOf(hero)} with leg {hero.TravelTo}, recipient at {world.LocationOf(traveller)} with leg {traveller.TravelTo}");
        PendingCourtEvent scene = pending!;
        Assert.Equal(traveller.Id, scene.Other);
        Assert.Equal(town, world.LocationOf(hero));
        Assert.Equal(town, world.LocationOf(traveller));
        Assert.Contains(world.SoulOf(traveller.Id)!.Memories, memory => memory.Kind == MemoryKind.RoadFoodDiscussed && memory.Other == hero.Id);
        int silver = hero.Silver;
        traveller.Silver = 3;
        world.Advance([new ChooseCourtEventCommand { Tick = world.Tick, PlayerId = player, Sequence = world.Tick, EventId = scene.Id, Option = option }]);
        Assert.Equal(silver + (option == 0 ? 3 : 0), hero.Silver);
        Assert.Equal(option == 0 ? 0 : 3, traveller.Silver);
        ScheduledCourtEvent follow = Assert.Single(world.ScheduledCourtEvents, item => item.Subject == hero.Id);
        Assert.Equal(ContentId.Parse("core:event/zzz_living_" + next), follow.EventId);
        Assert.Equal(traveller.Id, follow.Other);
    }

    [Theory]
    [InlineData(0, "_names")]
    [InlineData(1, "_stones")]
    public void ARealRoadGreetingTurnsIntoAChoiceAboutTheMemorial(int option, string ending)
    {
        var (_, world, hero, traveller) = Prepare(opposite: false);
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        int town = traveller.TravelTo;
        Soul resident = world.SoulOf(traveller.Id)!;
        resident.Aim = Enumerable.Range(0, world.AimList.Count).First(i => world.AimList[i].Kind == AimKind.Fortune);
        resident.RestUntil = 8;

        Greet(world, hero, Assert.IsType<RoadGreeting>(world.QuoteRoadGreeting(hero, traveller)));
        ContentId sign = ContentId.Parse("core:event/zzz_living_road_sign");
        while (world.Day < 4 && !world.PendingCourtEvents.Any(item => item.Subject == hero.Id && item.EventId == sign))
        {
            world.Advance([]);
        }

        PendingCourtEvent scene = Assert.Single(world.PendingCourtEvents,
            item => item.Subject == hero.Id && item.EventId == sign);
        Assert.Equal(traveller.Id, scene.Other);
        Assert.Equal(town, world.LocationOf(hero));
        Assert.Equal(town, world.LocationOf(traveller));
        Assert.Contains(world.SoulOf(hero.Id)!.Memories,
            item => item.Kind == MemoryKind.RoadGreetingDiscussed && item.Other == traveller.Id);
        int relation = traveller.RelationWith(hero.Id);
        world.Advance([new ChooseCourtEventCommand { Tick = world.Tick, PlayerId = player, Sequence = world.Tick, EventId = scene.Id, Option = option }]);
        Assert.Equal(relation + (option == 0 ? 6 : 3), traveller.RelationWith(hero.Id));
        ScheduledCourtEvent follow = Assert.Single(world.ScheduledCourtEvents, item => item.Subject == hero.Id);
        Assert.Equal(ContentId.Parse(sign.Value + ending), follow.EventId);
        Assert.Equal(traveller.Id, follow.Other);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASecondJourneyCanReturnAFoodGiftOnceAndSurvivesReload(bool opposite)
    {
        var (setup, world, hero, traveller) = Prepare(opposite, needs: true);
        Halt(world, hero);
        int fish = world.CommodityIndexOf(ContentId.Parse("core:commodity/fish"));
        world.WayfarerOf(hero.Id)!.Satchel[fish] = 1;
        Give(world, hero, Assert.IsType<RoadFoodGift>(world.QuoteRoadFoodGift(hero, traveller)));
        world.DailyOf(hero.Id)!.Rations = 0;
        traveller.Silver = 5;
        int origin = traveller.Region;
        int end = traveller.TravelTo;
        Assert.Null(world.QuoteRoadFoodRepayment(hero, traveller));

        // Stage a reunion on the way back. Passing midnight alone cannot turn the original departure into a reunion.
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, CampaignWorld.TicksPerDay);
        PlaceRiders(origin, end);
        Assert.Null(world.QuoteRoadFoodRepayment(hero, traveller));
        PlaceRiders(end, origin);

        ulong before = Hash(world);
        RoadFoodRepayment offer = Assert.IsType<RoadFoodRepayment>(world.QuoteRoadFoodRepayment(hero, traveller));
        Assert.Equal(before, Hash(world));
        Assert.Equal(0, offer.GiftDay);
        CampaignWorld resumed = Reload(setup, Save(world));
        Character resumedHero = resumed.CharacterById(hero.Id)!;
        Character resumedTraveller = resumed.CharacterById(traveller.Id)!;
        Assert.Equal(offer, resumed.QuoteRoadFoodRepayment(resumedHero, resumedTraveller));

        traveller.Silver = CampaignWorld.RoadFoodRepaymentRations * CampaignWorld.MealPrice;
        AcceptRepayment(world, hero, offer);
        Assert.Equal(0, world.DailyOf(hero.Id)!.Rations);
        Assert.DoesNotContain(world.Events, item => item.Kind == CampaignEventKind.RoadFoodRepaid);
        traveller.Silver = 5;
        world.DailyOf(hero.Id)!.Rations = 2;
        Assert.Null(world.QuoteRoadFoodRepayment(hero, traveller));
        world.DailyOf(hero.Id)!.Rations = 0;

        traveller.ArriveTick++;
        AcceptRepayment(world, hero, offer);
        Assert.Equal(5, traveller.Silver);
        Assert.Equal(0, world.DailyOf(hero.Id)!.Rations);

        RoadFoodRepayment current = Assert.IsType<RoadFoodRepayment>(world.QuoteRoadFoodRepayment(hero, traveller));
        AcceptRepayment(world, hero, current);
        AcceptRepayment(resumed, resumedHero, offer);
        Assert.Equal(CampaignWorld.RoadFoodRepaymentRations, world.DailyOf(hero.Id)!.Rations);
        Assert.Equal(resumed.DailyOf(hero.Id)!.Rations, world.DailyOf(hero.Id)!.Rations);
        Assert.Equal(5 - CampaignWorld.RoadFoodRepaymentRations * CampaignWorld.MealPrice, traveller.Silver);
        Assert.Equal(resumedTraveller.Silver, traveller.Silver);
        Assert.Contains(world.Events, item => item.Kind == CampaignEventKind.RoadFoodRepaid
            && item.CharacterA == hero.Id && item.CharacterB == traveller.Id && item.Amount == CampaignWorld.RoadFoodRepaymentRations);
        Assert.Contains(world.SoulOf(traveller.Id)!.Memories, memory => memory.Kind == MemoryKind.RoadFoodDiscussed
            && memory.Other == hero.Id && memory.Value == offer.GiftDay && memory.Region == origin);

        world.DailyOf(hero.Id)!.Rations = 0;
        Assert.Null(world.QuoteRoadFoodRepayment(hero, traveller));
        AcceptRepayment(world, hero, current);
        Assert.Equal(0, world.DailyOf(hero.Id)!.Rations);
        CampaignWorld after = Reload(setup, Save(world));
        Assert.Null(after.QuoteRoadFoodRepayment(after.CharacterById(hero.Id)!, after.CharacterById(traveller.Id)!));

        void PlaceRiders(int from, int to)
        {
            hero.Region = traveller.Region = from;
            hero.TravelTo = traveller.TravelTo = to;
            hero.ArriveTick = world.Tick + world.RideTicks(hero, from, to) / 2;
            traveller.ArriveTick = world.Tick + world.TravelTicks(from, to) / 2;
        }
    }

    [Fact]
    public void AChangedLegOrMissingFoodDoesNotConsumeAnythingOrEarnRegard()
    {
        var (_, world, hero, traveller) = Prepare(opposite: true);
        Halt(world, hero);
        int fish = world.CommodityIndexOf(ContentId.Parse("core:commodity/fish"));
        int[] satchel = world.WayfarerOf(hero.Id)!.Satchel;
        satchel[fish] = 1;
        int regard = traveller.RelationWith(hero.Id);
        RoadFoodGift quote = Assert.IsType<RoadFoodGift>(world.QuoteRoadFoodGift(hero, traveller));
        traveller.ArriveTick++;
        Give(world, hero, quote);
        Assert.Equal(1, satchel[fish]);

        quote = Assert.IsType<RoadFoodGift>(world.QuoteRoadFoodGift(hero, traveller));
        satchel[fish] = 0;
        Give(world, hero, quote);
        Assert.Equal(0, satchel[fish]);
        Assert.Equal(regard, traveller.RelationWith(hero.Id));
        Assert.DoesNotContain(world.Events, item => item.Kind == CampaignEventKind.RoadFoodGiven);
    }

    [Fact]
    public void TheActionMenuOnlyOffersAnExactFoodGiftToTheNearbyTraveller()
    {
        var (_, world, hero, traveller) = Prepare(opposite: true);
        var advisor = new ActionAdvisor(ActionCatalog.Build(world, ActionContent.LoadDirectory(RepoPaths.ContentRoot)));
        var context = new ActionContext { World = world, Actor = hero, Person = traveller };
        const string action = "share_road_food";
        Assert.DoesNotContain(advisor.Options(context), option => option.Entry.Builtin?.Verb == action);

        Halt(world, hero);
        int fish = world.CommodityIndexOf(ContentId.Parse("core:commodity/fish"));
        world.WayfarerOf(hero.Id)!.Satchel[fish] = 1;
        ActionOption share = Assert.Single(advisor.Options(context), option => option.Entry.Builtin?.Verb == action);
        Assert.True(share.Open);
        Assert.Equal(traveller.Id, share.Person);
        Assert.Equal(world.QuoteRoadFoodGift(hero, traveller), share.RoadFood);
        Assert.Equal(fish, share.RoadFood!.Value.Commodity);

        Give(world, hero, share.RoadFood.Value);
        Assert.DoesNotContain(advisor.Options(context), option => option.Entry.Builtin?.Verb == action);
    }

    private static (CampaignSetup Setup, CampaignWorld World, Character Hero, Character Traveller) Prepare(bool opposite, bool needs = false)
    {
        var setup = CampaignSetup.BorderWar(Content.Value, 630, ContentId.Parse("core:culture/hanmoe"),
            ContentId.Parse("core:culture/cheonwon"));
        CampaignWorld world = CampaignWorld.Create(setup);
        Character[] riders = world.People.Where(world.MayTravel).Take(2).ToArray();
        Character hero = riders[0];
        Character traveller = riders[1];
        world.Advance(new SimCommand[]
        {
            new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id, Needs = needs },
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

    private static void Halt(CampaignWorld world, Character hero) =>
        world.Advance(new SimCommand[]
        {
            new HaltOnWayCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = world.Tick },
        });

    private static void Give(CampaignWorld world, Character hero, RoadFoodGift quote) =>
        world.Advance(new SimCommand[]
        {
            new GiveRoadFoodCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = world.Tick, Gift = quote },
        });

    private static void AcceptRepayment(CampaignWorld world, Character hero, RoadFoodRepayment offer) =>
        world.Advance([new AcceptRoadFoodRepaymentCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = world.Tick, Offer = offer,
        }]);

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
