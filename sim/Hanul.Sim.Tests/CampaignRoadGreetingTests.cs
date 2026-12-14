using Hanul.Shared.Actions;
using Hanul.Shared.Talk;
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
    [InlineData(17UL)]
    [InlineData(630UL)]
    public void SeveralMealRecipientsLetTheHeroDecideWhoToSpeakToFirst(ulong seed)
    {
        var (setup, world, hero, first) = Prepare(opposite: false, seed: seed);
        int town = hero.Region, origin = hero.TravelTo;
        Character second = world.People.First(person => person.Id != hero.Id && person.Id != first.Id
            && person.Post == CharacterPost.Drifter && world.MayTravel(person));
        hero.TravelTo = -1;
        int aim = Enumerable.Range(0, world.AimList.Count).First(i => world.AimList[i].Kind == AimKind.Fortune);
        foreach (Character recipient in new[] { first, second })
        {
            recipient.Region = town;
            recipient.TravelTo = -1;
            Soul soul = world.SoulOf(recipient.Id)!;
            soul.Aim = aim;
            soul.RestUntil = 30;
            soul.Remember(new Memory(0, MemoryKind.ReceivedRoadFood, hero.Id, origin, 0));
            soul.Remember(new Memory(1, MemoryKind.ReceivedRoadFood, hero.Id, origin, 0));
        }

        var story = ContentId.Parse("core:event/zzz_living_food");
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, 3 * CampaignWorld.TicksPerDay - 1);
        world.Advance([]);
        Assert.DoesNotContain(world.PendingCourtEvents, item => item.Subject == hero.Id && item.EventId == story);
        foreach (PendingCourtEvent earlier in world.PendingCourtEvents.Where(item => item.Subject == hero.Id).ToArray())
            Choose(world, hero, earlier.Id, 0);

        var advisor = new ActionAdvisor(ActionCatalog.Build(world, ActionContent.LoadDirectory(RepoPaths.ContentRoot)));
        var firstOffer = new RoadFoodReunion(first.Id, town, 1, origin);
        var secondOffer = new RoadFoodReunion(second.Id, town, 1, origin);
        Assert.Equal(firstOffer, Assert.Single(Actions(first)).FoodReunion);
        Assert.Equal(secondOffer, Assert.Single(Actions(second)).FoodReunion);
        Assert.Equal(secondOffer, Assert.Single(Starters(second)).FoodReunion);
        Assert.Empty(Actions(null));

        CampaignWorld restored = Reload(setup, Save(world));
        Character copy = restored.CharacterById(hero.Id)!;
        Assert.Equal(secondOffer, restored.RoadFoodReunionWith(copy, restored.CharacterById(second.Id)!));

        second.Region = origin;
        Assert.Empty(Actions(second));
        Assert.DoesNotContain(Starters(second), option => option.FoodReunion.HasValue);
        Tell(world, hero, secondOffer);
        Assert.DoesNotContain(world.PendingCourtEvents, item => item.Subject == hero.Id && item.EventId == story);
        second.Region = town;

        Tell(world, hero, secondOffer with { GiftDay = 0 });
        Assert.DoesNotContain(world.PendingCourtEvents, item => item.Subject == hero.Id && item.EventId == story);
        Tell(world, hero, secondOffer);
        PendingCourtEvent chosen = Assert.Single(world.PendingCourtEvents, item => item.Subject == hero.Id && item.EventId == story);
        Assert.Equal(second.Id, chosen.Other);
        Assert.Empty(Actions(first));
        Choose(world, hero, chosen.Id, 1);
        Assert.Empty(Actions(second));
        Assert.DoesNotContain(Starters(second), option => option.FoodReunion.HasValue);
        Assert.Equal(firstOffer, Assert.Single(Starters(first)).FoodReunion);

        CampaignWorld completed = Reload(setup, Save(world));
        Character player = completed.CharacterById(hero.Id)!;
        Assert.Null(completed.RoadFoodReunionWith(player, completed.CharacterById(second.Id)!));
        Assert.Equal(firstOffer, completed.RoadFoodReunionWith(player, completed.CharacterById(first.Id)!));
        Assert.Contains(completed.ScheduledCourtEvents, item => item.Subject == hero.Id
            && item.Other == second.Id && item.EventId == ContentId.Parse("core:event/zzz_living_food_bowl"));

        IEnumerable<ActionOption> Actions(Character? recipient) =>
            advisor.Options(new ActionContext { World = world, Actor = hero, Person = recipient })
                .Where(option => option.Entry.Builtin?.Verb == "recall_road_meal");

        IEnumerable<ActionOption> Starters(Character recipient)
        {
            var context = new ActionContext { World = world, Actor = hero, Person = recipient };
            return ActionAdvisor.ConversationStarters(context, advisor.Options(context), count: 1);
        }

        static void Tell(CampaignWorld campaign, Character actor, RoadFoodReunion reunion) =>
            campaign.Advance([new TellRoadFoodReunionCommand
            {
                Tick = campaign.Tick, PlayerId = CampaignWorld.HeroPlayerId(actor.Id), Sequence = campaign.Tick, Reunion = reunion,
            }]);

        static void Choose(CampaignWorld campaign, Character actor, int eventId, int option) =>
            campaign.Advance([new ChooseCourtEventCommand
            {
                Tick = campaign.Tick, PlayerId = CampaignWorld.HeroPlayerId(actor.Id), Sequence = campaign.Tick,
                EventId = eventId, Option = option,
            }]);
    }

    [Theory]
    [InlineData(17UL)]
    [InlineData(630UL)]
    public void TheTravellersWorkLeadStartsAnActualPaidShiftAndChecksTheLiveMarket(ulong seed)
    {
        var (setup, world, hero, traveller) = Prepare(opposite: false, seed: seed);
        int town = hero.Region;
        hero.TravelTo = traveller.TravelTo = -1;
        traveller.Region = town;
        int workDay = 7;
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world,
            workDay * CampaignWorld.TicksPerDay + 9 * CampaignWorld.TicksPerHour);
        var market = world.CityAt(town)!;
        market.Coffer = 3000;
        market.Peril = market.Hard = 0;
        var follow = ContentId.Parse("core:event/zzz_living_food_receipt");
        CourtEventDef story = world.Content.GetCourtEvent(follow);
        int acceptWork = story.Options.ToList().FindIndex(option =>
            option.Effects.Any(effect => effect.Kind == CourtEffectKind.ShareMarketShift));
        Assert.True(acceptWork > 0);
        world.FireChainStep(story, hero, new ScheduledCourtEvent(follow, hero.Id, traveller.Id, -1, world.Day));
        PendingCourtEvent pending = Assert.Single(world.PendingCourtEvents, item => item.EventId == follow);
        CampaignWorld restored = Reload(setup, Save(world));
        Assert.Equal(world.CourtMarketShiftOffer(pending), restored.CourtMarketShiftOffer(pending));
        Assert.NotNull(world.CourtMarketShiftOffer(pending));

        traveller.TravelTo = world.TravelLinksOf(town)[0];
        traveller.ArriveTick = world.Tick + CampaignWorld.TicksPerHour;
        Assert.False(world.CanChooseCourtOption(pending, story.Options[acceptWork]));
        world.Advance([Choose(world)]);
        Assert.Contains(world.PendingCourtEvents, item => item.Id == pending.Id);
        Assert.False(world.IsWorkingMarketShift(hero));
        Assert.Equal(3000, market.Coffer);

        Character restoredHero = restored.CharacterById(hero.Id)!;
        Character restoredTraveller = restored.CharacterById(traveller.Id)!;
        int heroSilver = restoredHero.Silver, partnerSilver = restoredTraveller.Silver;
        restored.Advance([Choose(restored), Choose(restored) with { Sequence = 1 }]);
        Assert.DoesNotContain(restored.PendingCourtEvents, item => item.Id == pending.Id);
        Assert.Equal(heroSilver + CampaignWorld.MarketShiftWage, restoredHero.Silver);
        Assert.Equal(partnerSilver + CampaignWorld.MarketShiftWage, restoredTraveller.Silver);
        Assert.Equal(2000, restored.CityAt(town)!.Coffer);
        Assert.Equal(traveller.Id, restored.ActiveMarketPartnerOf(restoredHero));
        Assert.Equal(hero.Id, restored.ActiveMarketPartnerOf(restoredTraveller));
        Assert.Contains(restored.SoulOf(hero.Id)!.Memories,
            memory => memory.Kind == MemoryKind.SharedMarketShift && memory.Other == traveller.Id);

        ChooseCourtEventCommand Choose(CampaignWorld run) => new()
        {
            Tick = run.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0,
            EventId = pending.Id, Option = acceptWork,
        };
    }

    [Theory]
    [InlineData(17UL)]
    [InlineData(630UL)]
    public void PayingAMealForwardFeedsANamedGuestAndContinuesTheFavor(ulong seed)
    {
        var (setup, world, hero, payer) = Prepare(opposite: false, seed: seed);
        int town = hero.Region;
        hero.TravelTo = payer.TravelTo = -1;
        payer.Region = town;
        payer.Silver = 80;
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world,
            7 * CampaignWorld.TicksPerDay + 9 * CampaignWorld.TicksPerHour);

        Character guest = world.People.First(person => person.Id != hero.Id && person.Id != payer.Id
            && person.Post == CharacterPost.Drifter && world.MayTravel(person));
        guest.Region = town;
        guest.TravelTo = -1;
        guest.Silver = 1;
        foreach (Character person in world.People.Where(person => person.Id != guest.Id && person.Post == CharacterPost.Drifter))
            person.Silver = Math.Max(person.Silver, 5);

        City market = world.CityAt(town)!;
        market.Peril = 0;
        for (int i = 0; i < market.Stock.Length; i++)
            market.Stock[i] = market.Desired[i] + 2000;

        var storyId = ContentId.Parse("core:event/zzz_living_food_bowl");
        CourtEventDef story = world.Content.GetCourtEvent(storyId);
        int fund = story.Options.ToList().FindIndex(option => option.Effects.Any(effect => effect.Kind == CourtEffectKind.PayRoadMealForward));
        world.FireChainStep(story, hero, new ScheduledCourtEvent(storyId, hero.Id, payer.Id, -1, world.Day));
        PendingCourtEvent pending = Assert.Single(world.PendingCourtEvents, item => item.EventId == storyId);
        RoadMealOffer quote = Assert.IsType<RoadMealOffer>(world.RoadMealToPayForward(pending));
        Assert.Equal((town, payer.Id, guest.Id), (quote.Region, quote.Payer, quote.Guest));

        CampaignWorld restored = Reload(setup, Save(world));
        Assert.Equal(quote, restored.RoadMealToPayForward(pending));

        Character local = restored.People.First(person => person.Id != guest.Id && person.Id != payer.Id
            && person.Id != hero.Id && person.Post == CharacterPost.Drifter && restored.MayTravel(person));
        local.Region = town;
        local.TravelTo = -1;
        local.Stress = 0;
        Array.Clear(restored.SoulOf(local.Id)!.Facets);
        restored.SoulOf(local.Id)!.Facets[(int)Facet.Compassion] = 80;
        restored.FireChainStep(story, local, new ScheduledCourtEvent(storyId, local.Id, payer.Id, -1, restored.Day));
        Assert.Contains(restored.SoulOf(guest.Id)!.Memories, item => item.Kind == MemoryKind.ReceivedRoadFood && item.Other == local.Id);
        restored = Reload(setup, Save(world));

        // Another decision may have consumed the surplus while the event was pending.
        foreach (int i in Enumerable.Range(0, market.Stock.Length))
            market.Stock[i] = market.Desired[i];
        Assert.False(world.CanChooseCourtOption(pending, story.Options[fund]));
        world.Advance([Choose(world, 0)]);
        Assert.Contains(world.PendingCourtEvents, item => item.Id == pending.Id);
        Assert.Equal(80, payer.Silver);

        City restoredMarket = restored.CityAt(town)!;
        long stock = restoredMarket.Stock[quote.Commodity], coffer = restoredMarket.Coffer;
        Character restoredGuest = restored.CharacterById(guest.Id)!;
        int relation = restoredGuest.RelationWith(hero.Id);
        restored.Advance([Choose(restored, 0), Choose(restored, 1)]);
        Assert.Equal(stock - 1000, restoredMarket.Stock[quote.Commodity]);
        Assert.Equal(coffer + quote.Silver * 100L, restoredMarket.Coffer);
        Assert.Equal(80 - quote.Silver, restored.CharacterById(payer.Id)!.Silver);
        Assert.Equal(relation + 4, restoredGuest.RelationWith(hero.Id));
        Memory memory = Assert.Single(restored.SoulOf(guest.Id)!.Memories,
            item => item.Kind == MemoryKind.ReceivedRoadFood && item.Other == hero.Id);
        Assert.Equal((town, quote.Commodity), (memory.Region, memory.Value));

        CampaignWorld later = Reload(setup, Save(restored));
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(later, later.Tick + CampaignWorld.TicksPerDay);
        Assert.NotNull(later.RoadFoodReunionWith(later.CharacterById(hero.Id)!, later.CharacterById(guest.Id)!));

        // A traveler can share their own food when the market has no surplus.
        CampaignWorld scarce = Reload(setup, Save(world));
        City scarceMarket = scarce.CityAt(town)!;
        Array.Copy(scarceMarket.Desired, scarceMarket.Stock, scarceMarket.Stock.Length);
        int share = story.Options.ToList().FindIndex(option => option.Effects.Any(effect => effect.Kind == CourtEffectKind.ShareRoadMealForward));
        int fish = scarce.CommodityIndexOf(ContentId.Parse("core:commodity/fish"));
        int timber = scarce.CommodityIndexOf(ContentId.Parse("core:commodity/timber"));
        Assert.False(scarce.CanChooseCourtOption(pending, story.Options[share]));
        var makeSatchel = typeof(CampaignWorld).GetMethod("WayfarerFor", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        Wayfarer cargo = Assert.IsType<Wayfarer>(makeSatchel.Invoke(scarce, [scarce.CharacterById(hero.Id)!]));
        int[] satchel = cargo.Satchel;
        satchel[timber] = 4;
        Assert.False(scarce.CanChooseCourtOption(pending, story.Options[fund]));
        Assert.False(scarce.CanChooseCourtOption(pending, story.Options[share]));
        satchel[fish] = 1;
        Assert.Equal(new RoadMealOffer(town, hero.Id, guest.Id, fish, 0), scarce.RoadMealToPayForward(pending, fromSatchel: true));

        scarce = Reload(setup, Save(scarce));
        scarceMarket = scarce.CityAt(town)!;
        satchel = scarce.WayfarerOf(hero.Id)!.Satchel;
        satchel[fish] = 0;
        scarce.Advance([Choose(scarce, 0, share)]);
        Assert.Contains(scarce.PendingCourtEvents, item => item.Id == pending.Id);
        satchel[fish] = 1;
        long scarceCoffer = scarceMarket.Coffer;
        long scarceFish = scarceMarket.Stock[fish];
        scarce.Advance([Choose(scarce, 1, share), Choose(scarce, 2, share)]);
        Assert.Equal(0, satchel[fish]);
        Assert.Equal(4, satchel[timber]);
        Assert.Equal(80, scarce.CharacterById(payer.Id)!.Silver);
        Assert.Equal((scarceCoffer, scarceFish), (scarceMarket.Coffer, scarceMarket.Stock[fish]));
        Memory shared = Assert.Single(scarce.SoulOf(guest.Id)!.Memories,
            item => item.Kind == MemoryKind.ReceivedRoadFood && item.Other == hero.Id);
        Assert.Equal((town, fish), (shared.Region, shared.Value));
        scarce = Reload(setup, Save(scarce));
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(scarce, scarce.Tick + CampaignWorld.TicksPerDay);
        Assert.NotNull(scarce.RoadFoodReunionWith(scarce.CharacterById(hero.Id)!, scarce.CharacterById(guest.Id)!));


        ChooseCourtEventCommand Choose(CampaignWorld run, int sequence, int? option = null) => new()
        {
            Tick = run.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence,
            EventId = pending.Id, Option = option ?? fund,
        };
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
    [InlineData(17UL)]
    [InlineData(630UL)]
    public void SeveralRoadReunionsLeaveTheChoiceToTheHeroAndKeepTheOtherStoryOpen(ulong seed)
    {
        var (setup, world, hero, first) = Prepare(opposite: false, seed: seed);
        int town = hero.Region;
        int destination = hero.TravelTo;
        Character second = world.People.First(person => person.Id != hero.Id && person.Id != first.Id
            && person.Post == CharacterPost.Drifter && world.MayTravel(person));
        hero.TravelTo = -1;
        int aim = Enumerable.Range(0, world.AimList.Count).First(i => world.AimList[i].Kind == AimKind.Fortune);
        foreach (Character guide in new[] { first, second })
        {
            guide.Region = town;
            guide.TravelTo = -1;
            world.SoulOf(guide.Id)!.Aim = aim;
            world.SoulOf(guide.Id)!.RestUntil = 30;
        }

        ContentId story = ContentId.Parse("core:event/zzz_living_directions");
        var map = world.ExplorerOf(hero.Id)!;
        map.Regions[destination] = RegionKnowledge.Visited;
        map.AppendJournal(new JournalEntry(0, JournalKind.RoadFoodDirections, destination, first.Id, town));
        map.AppendJournal(new JournalEntry(1, JournalKind.RoadFoodDirections, destination, first.Id, town));
        map.AppendJournal(new JournalEntry(1, JournalKind.RoadFoodDirections, destination, second.Id, town));

        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, 3 * CampaignWorld.TicksPerDay - 1);
        world.Advance([]);
        Assert.DoesNotContain(world.PendingCourtEvents, item => item.Subject == hero.Id && item.EventId == story);
        foreach (PendingCourtEvent earlier in world.PendingCourtEvents.Where(item => item.Subject == hero.Id).ToArray())
            Choose(world, hero, earlier.Id, 0);

        var firstOffer = new RoadDirectionsReunion(first.Id, town, destination, 1);
        var secondOffer = new RoadDirectionsReunion(second.Id, town, destination, 1);
        Assert.Equal(new[] { secondOffer, firstOffer }, world.RoadDirectionsReunions(hero));
        var advisor = new ActionAdvisor(ActionCatalog.Build(world, ActionContent.LoadDirectory(RepoPaths.ContentRoot)));
        Assert.Equal(firstOffer, Assert.Single(GuideActions(first)).RoadDirections);
        Assert.Equal(secondOffer, Assert.Single(GuideActions(second)).RoadDirections);

        CampaignWorld restored = Reload(setup, Save(world));
        Assert.Equal(new[] { secondOffer, firstOffer }, restored.RoadDirectionsReunions(restored.CharacterById(hero.Id)!));
        first.Region = destination;
        Assert.Empty(GuideActions(first));
        Tell(world, hero, firstOffer);
        Assert.DoesNotContain(world.PendingCourtEvents, item => item.Subject == hero.Id && item.EventId == story);
        first.Region = town;

        Tell(world, hero, firstOffer);
        PendingCourtEvent chosen = Assert.Single(world.PendingCourtEvents, item => item.Subject == hero.Id && item.EventId == story);
        Assert.Equal(first.Id, chosen.Other);
        Assert.Equal(destination, world.RoadDirectionsReunionDestination(hero.Id, first.Id, chosen.Day));
        Assert.Empty(world.RoadDirectionsReunions(hero));
        Choose(world, hero, chosen.Id, 1);
        Assert.Equal(secondOffer, Assert.Single(world.RoadDirectionsReunions(hero)));
        Assert.DoesNotContain(world.UnfinishedRoadDirections(hero), note => note.Site == first.Id);
        Assert.Empty(GuideActions(first));

        IEnumerable<ActionOption> GuideActions(Character person) =>
            advisor.Options(new ActionContext { World = world, Actor = hero, Person = person })
                .Where(option => option.Entry.Builtin?.Verb == "tell_road_directions");

        static void Tell(CampaignWorld campaign, Character actor, RoadDirectionsReunion reunion) =>
            campaign.Advance([new TellRoadDirectionsReunionCommand
            {
                Tick = campaign.Tick, PlayerId = CampaignWorld.HeroPlayerId(actor.Id), Sequence = campaign.Tick, Reunion = reunion,
            }]);

        static void Choose(CampaignWorld campaign, Character actor, int eventId, int option) =>
            campaign.Advance([new ChooseCourtEventCommand
            {
                Tick = campaign.Tick, PlayerId = CampaignWorld.HeroPlayerId(actor.Id), Sequence = campaign.Tick,
                EventId = eventId, Option = option,
            }]);
    }

    [Theory]
    [InlineData(17UL, 0, "_market", 3, false)]
    [InlineData(630UL, 1, "_word", 6, false)]
    [InlineData(17UL, 0, "_market", 3, true)]
    [InlineData(630UL, 1, "_word", 6, true)]
    public void VisitingTheMarkedRoadLeadsToADifferentReunionByChoice(ulong seed, int option, string ending, int regard, bool initiated)
    {
        var (setup, world, hero, guide) = Prepare(opposite: false, needs: true, seed: seed);
        int town = hero.Region;
        int destination = hero.TravelTo;
        Assert.NotNull(world.CityAt(town));
        hero.TravelTo = guide.TravelTo = -1;
        guide.Region = town;
        Soul traveller = world.SoulOf(guide.Id)!;
        traveller.Aim = Enumerable.Range(0, world.AimList.Count).First(i => world.AimList[i].Kind == AimKind.Fortune);
        traveller.RestUntil = 30;
        Explorer map = world.ExplorerOf(hero.Id)!;
        map.Regions[destination] = RegionKnowledge.Known;
        map.AppendJournal(new JournalEntry(world.Day, JournalKind.RoadFoodDirections, destination, guide.Id, town));
        ContentId story = ContentId.Parse("core:event/zzz_living_directions");

        AdvanceDay(world, 2);
        Assert.DoesNotContain(world.PendingCourtEvents, item => item.EventId == story);
        foreach (PendingCourtEvent earlier in world.PendingCourtEvents.Where(item => item.Subject == hero.Id).ToArray())
            Choose(world, hero, earlier.Id, 0);

        Assert.Empty(world.RoadDirectionsReunions(hero));
        Assert.Empty(world.UnfinishedRoadDirections(hero));
        map.Regions[destination] = RegionKnowledge.Visited;
        JournalEntry unfinished = Assert.Single(world.UnfinishedRoadDirections(hero));
        Assert.Equal((guide.Id, destination, town), (unfinished.Site, unfinished.Region, unfinished.Value));
        if (initiated)
        {
            RoadDirectionsReunion offer = Assert.Single(world.RoadDirectionsReunions(hero));
            Assert.Equal((guide.Id, town, destination, 0), (offer.Guide, offer.Town, offer.Destination, offer.NoteDay));
            guide.Region = destination;
            Assert.Empty(world.RoadDirectionsReunions(hero));
            Assert.Equal(unfinished, Assert.Single(world.UnfinishedRoadDirections(hero)));
            world.Advance([Tell()]);
            Assert.DoesNotContain(world.PendingCourtEvents, item => item.EventId == story);
            guide.Region = town;
            Assert.Equal(offer, Assert.Single(world.RoadDirectionsReunions(hero)));
            world.Advance([Tell(), Tell() with { Sequence = world.Tick + 1 }]);
            Assert.Empty(world.RoadDirectionsReunions(hero));

            TellRoadDirectionsReunionCommand Tell() => new()
            {
                Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = world.Tick, Reunion = offer,
            };
        }
        else
        {
            AdvanceDay(world, 3);
        }
        PendingCourtEvent scene = Assert.Single(world.PendingCourtEvents, item => item.Subject == hero.Id && item.EventId == story);
        Assert.Equal(guide.Id, scene.Other);
        Assert.Equal(destination, world.RoadDirectionsReunionDestination(hero.Id, guide.Id, scene.Day));
        Assert.Single(map.Journal, entry => entry.Kind == JournalKind.RoadDirectionsDiscussed && entry.Region == destination);

        CampaignWorld resumed = Reload(setup, Save(world));
        Character actor = resumed.CharacterById(hero.Id)!;
        Character contact = resumed.CharacterById(guide.Id)!;
        Assert.Equal(destination, resumed.RoadDirectionsReunionDestination(actor.Id, contact.Id, scene.Day));
        Assert.Empty(resumed.UnfinishedRoadDirections(actor));
        int fame = actor.Fame;
        int before = contact.RelationWith(actor.Id);
        Choose(resumed, actor, scene.Id, option);
        Assert.Equal(fame + (option == 0 ? 2 : 0), actor.Fame);
        Assert.Equal(before + regard, contact.RelationWith(actor.Id));

        RoadRestStop stop = Assert.Single(resumed.KnownRoadRestStops(actor));
        Assert.Equal(option == 0 ? new RoadRestStop(destination, RoadRestStopKind.PublicWell) : new RoadRestStop(town, RoadRestStopKind.TeaHouse), stop);
        VerifyRoadRestStop(setup, resumed, actor.Id, stop, option == 0 ? town : destination);

        ContentId continuation = ContentId.Parse(story.Value + ending);
        ScheduledCourtEvent follow = Assert.Single(resumed.ScheduledCourtEvents, item => item.Subject == actor.Id && item.EventId == continuation);
        Assert.Equal(contact.Id, follow.Other);
        Assert.Equal(stop, follow.RestStop);
        int actorId = actor.Id;
        int contactId = contact.Id;
        int otherRegion = option == 0 ? town : destination;

        if (!initiated && option == 0)
        {
            byte[] snapshot = Save(resumed);
            int linkSection = snapshot.AsSpan().LastIndexOf("RLNK"u8);
            Assert.True(linkSection > 0);
            CampaignWorld legacy = Reload(setup, snapshot[..linkSection]);
            AdvanceDay(legacy, follow.Day + 1);
            PendingCourtEvent olderFollowUp = Assert.Single(legacy.PendingCourtEvents, item => item.EventId == continuation);
            Assert.Null(olderFollowUp.RestStop);
            Assert.Equal(stop, legacy.RoadRestStopForFollowUp(olderFollowUp));
        }

        // A second place credited to the same guide must not redirect the queued follow-up.
        resumed.ExplorerOf(actorId)!.AppendJournal(new JournalEntry(resumed.Day, JournalKind.RoadRestStopRecorded,
            otherRegion, contactId, (int)stop.Kind));
        ulong beforeReload = Hash(resumed);
        resumed = Reload(setup, Save(resumed));
        Assert.Equal(beforeReload, Hash(resumed));
        Assert.Equal(stop, Assert.Single(resumed.ScheduledCourtEvents, item => item.EventId == continuation).RestStop);
        AdvanceDay(resumed, follow.Day + 1);
        byte[] open = Save(resumed);
        beforeReload = Hash(resumed);
        resumed = Reload(setup, open);
        Assert.Equal(beforeReload, Hash(resumed));
        actor = resumed.CharacterById(actorId)!;
        contact = resumed.CharacterById(contactId)!;
        PendingCourtEvent endingEvent = Assert.Single(resumed.PendingCourtEvents,
            item => item.EventId == continuation && item.Subject == actor.Id && item.Other == contact.Id);
        Assert.Equal(stop, resumed.RoadRestStopForFollowUp(endingEvent));
        int endingRegard = contact.RelationWith(actor.Id);
        int endingFame = actor.Fame;
        int endingChoice = initiated ? 1 : 0;
        Choose(resumed, actor, endingEvent.Id, endingChoice);
        int followUpRegard = option == 0 ? (initiated ? 5 : 3) : (initiated ? 4 : 2);
        Assert.Equal(endingRegard + followUpRegard, contact.RelationWith(actor.Id));
        Assert.Equal(endingFame - (option == 0 && initiated ? 1 : 0), actor.Fame);

        RoadRestArrangement arrangement = (option, endingChoice) switch
        {
            (0, 0) => RoadRestArrangement.WellCare,
            (0, 1) => RoadRestArrangement.WellSupplies,
            (1, 0) => RoadRestArrangement.TeaNotice,
            _ => RoadRestArrangement.TeaWelcome,
        };
        Assert.Equal(arrangement, resumed.RoadRestArrangementAt(actor, stop));
        Assert.Equal(RoadRestArrangement.None, resumed.RoadRestArrangementAt(actor, stop with { Region = otherRegion }));
        VerifyArrangedRoadRest(setup, resumed, actorId, stop, arrangement);
        Assert.DoesNotContain(resumed.PendingCourtEvents, item => item.EventId == story);
        Assert.Single(resumed.ExplorerOf(actor.Id)!.Journal, entry => entry.Kind == JournalKind.RoadDirectionsDiscussed);

        static void AdvanceDay(CampaignWorld campaign, int day)
        {
            typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(campaign, day * CampaignWorld.TicksPerDay - 1);
            campaign.Advance([]);
        }

        static void Choose(CampaignWorld campaign, Character actor, int eventId, int option) =>
            campaign.Advance([new ChooseCourtEventCommand
            {
                Tick = campaign.Tick, PlayerId = CampaignWorld.HeroPlayerId(actor.Id), Sequence = campaign.Tick,
                EventId = eventId, Option = option,
            }]);
    }

    [Fact]
    public void AnExistingTravelJournalCanStartTheNewReunionAfterAContentUpdate()
    {
        var legacyFiles = Directory.EnumerateDirectories(RepoPaths.ContentRoot)
            .Where(folder => File.Exists(Path.Combine(folder, "pack.json")))
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.json", SearchOption.AllDirectories))
            .Select(file => new ContentFile(Path.GetRelativePath(RepoPaths.ContentRoot, file).Replace('\\', '/'), File.ReadAllBytes(file)))
            .Where(file => !file.RelativePath.StartsWith("core/events/zzz_living_directions", StringComparison.Ordinal));
        ContentDatabase legacy = ContentDatabase.Load(legacyFiles);
        ContentId left = ContentId.Parse("core:culture/hanmoe");
        ContentId right = ContentId.Parse("core:culture/cheonwon");
        const ulong seed = 630;
        CampaignWorld old = CampaignWorld.Create(CampaignSetup.BorderWar(legacy, seed, left, right));
        Character[] pair = old.People.Where(old.MayTravel).Take(2).ToArray();
        Character hero = pair[0];
        Character guide = pair[1];
        old.Advance([new ClaimHeroCommand
        {
            Tick = old.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id,
        }]);
        Way road = old.Ways.First(way => !old.WildOf(way).Sea && old.HasTown(way.A) && old.HasTown(way.B));
        hero.Region = guide.Region = road.A;
        hero.TravelTo = guide.TravelTo = -1;
        Soul guideSoul = old.SoulOf(guide.Id)!;
        guideSoul.Aim = Enumerable.Range(0, old.AimList.Count).First(i => old.AimList[i].Kind == AimKind.Fortune);
        guideSoul.RestUntil = 20;
        Explorer map = old.ExplorerOf(hero.Id)!;
        map.Regions[road.B] = RegionKnowledge.Visited;
        var note = new JournalEntry(old.Day, JournalKind.RoadFoodDirections, road.B, guide.Id, road.A);
        map.AppendJournal(note);

        CampaignWorld updated = Reload(CampaignSetup.BorderWar(Content.Value, seed, left, right), Save(old));
        Assert.Contains(note, updated.ExplorerOf(hero.Id)!.Journal);
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(updated, 2 * CampaignWorld.TicksPerDay - 1);
        updated.Advance([]);
        ContentId story = ContentId.Parse("core:event/zzz_living_directions");
        Assert.Single(updated.PendingCourtEvents,
            item => item.Subject == hero.Id && item.Other == guide.Id && item.EventId == story);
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

    [Theory]
    [InlineData(630UL, true)]
    [InlineData(17UL, false)]
    public void TheReturningTravellerCanReportBanditsInsteadOfGivingProvisions(ulong seed, bool provisions)
    {
        var (setup, world, hero, traveller) = Prepare(opposite: false, needs: true, seed);
        Halt(world, hero);
        int fish = world.CommodityIndexOf(ContentId.Parse("core:commodity/fish"));
        world.WayfarerOf(hero.Id)!.Satchel[fish] = 1;
        RoadFoodGift gift = Assert.IsType<RoadFoodGift>(world.QuoteRoadFoodGift(hero, traveller));
        Give(world, hero, gift);

        // The recipient has set out back toward the place where they were first fed.
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, CampaignWorld.TicksPerDay);
        (traveller.Region, traveller.TravelTo) = (traveller.TravelTo, traveller.Region);
        traveller.ArriveTick = world.Tick + world.TravelTicks(traveller.Region, traveller.TravelTo) * 48 / 100;
        hero.ArriveTick = world.Tick + world.RideTicks(hero, hero.Region, hero.TravelTo) * 52 / 100;
        traveller.Silver = provisions ? (CampaignWorld.RoadFoodRepaymentRations + 1) * CampaignWorld.MealPrice : 0;
        world.DailyOf(hero.Id)!.Rations = 0;
        int way = provisions ? gift.Contact.Way : Enumerable.Range(0, world.Ways.Count).First(i =>
            i != gift.Contact.Way && !world.WildOf(world.Ways[i]).Sea
            && (world.Ways[i].A == hero.TravelTo || world.Ways[i].B == hero.TravelTo));
        world.Ways[way].Camp = 4;
        int[] stops = provisions ? [hero.TravelTo] : [hero.TravelTo, world.Ways[way].Other(hero.TravelTo)];

        Assert.Null(world.FirstReportedBanditLeg(hero, stops, 0));
        RoadFoodRepayment offer = Assert.IsType<RoadFoodRepayment>(world.QuoteRoadFoodRepayment(hero, traveller));
        Assert.Equal(way, offer.WarningWay);
        Assert.Equal(provisions, offer.Provisions);
        int silver = traveller.Silver;
        CampaignWorld resumed = Reload(setup, Save(world));
        Character resumedHero = resumed.CharacterById(hero.Id)!;
        Character resumedTraveller = resumed.CharacterById(traveller.Id)!;
        Assert.Equal(offer, resumed.QuoteRoadFoodRepayment(resumedHero, resumedTraveller));

        // An offer made before a camp was cleared cannot be used to file a stale report.
        CampaignWorld changed = Reload(setup, Save(world));
        changed.Ways[way].Camp = 0;
        AcceptRepayment(changed, changed.CharacterById(hero.Id)!, offer, askForWarning: true);
        Assert.Null(changed.FirstReportedBanditLeg(changed.CharacterById(hero.Id)!, stops, 0));
        Assert.DoesNotContain(changed.Events, item => item.Kind == CampaignEventKind.RoadFoodWarningShared);

        if (provisions)
        {
            AcceptRepayment(resumed, resumedHero, offer);
            Assert.Equal(CampaignWorld.RoadFoodRepaymentRations, resumed.DailyOf(hero.Id)!.Rations);
            Assert.Null(resumed.FirstReportedBanditLeg(resumedHero, stops, 0));
            Assert.Null(resumed.QuoteRoadFoodRepayment(resumedHero, resumedTraveller));
        }
        else
        {
            AcceptRepayment(resumed, resumedHero, offer);
            Assert.Equal(0, resumed.DailyOf(hero.Id)!.Rations);
            Assert.Equal(offer.Contact.Person, resumed.QuoteRoadFoodRepayment(resumedHero, resumedTraveller)?.Contact.Person);
        }

        AcceptRepayment(world, hero, offer, askForWarning: true);
        ReportedBanditLeg report = Assert.IsType<ReportedBanditLeg>(world.FirstReportedBanditLeg(hero, stops, 0));
        Assert.Equal(way, report.Way);
        Assert.Equal(world.Day, report.Day);
        Assert.Equal(0, world.DailyOf(hero.Id)!.Rations);
        Assert.Equal(silver, traveller.Silver);
        Assert.Contains(world.Events, item => item.Kind == CampaignEventKind.RoadFoodWarningShared
            && item.CharacterA == hero.Id && item.CharacterB == traveller.Id && item.Value == offer.Contact.Way && item.Amount == way);
        Assert.Null(world.QuoteRoadFoodRepayment(hero, traveller));
        CampaignWorld reloaded = Reload(setup, Save(world));
        Character copy = reloaded.CharacterById(hero.Id)!;
        Assert.Equal(report, reloaded.FirstReportedBanditLeg(copy, stops, 0));
        Assert.Null(reloaded.QuoteRoadFoodRepayment(copy, reloaded.CharacterById(traveller.Id)!));
        JournalEntry entry = Assert.Single(reloaded.ExplorerOf(copy.Id)!.Journal,
            item => item.Value == way && item.IsBanditReport);
        bool witnessed = way == offer.Contact.Way;
        Assert.Equal(witnessed ? JournalKind.BanditWitnessReport : JournalKind.BanditReport, entry.Kind);
        if (witnessed)
            Assert.Equal(traveller.Id, entry.Site);

        Assert.Null(reloaded.QuoteBanditRoadNotice(copy, way));
        int town = stops[0];
        copy.Region = town;
        copy.TravelTo = copy.ArriveTick = -1;
        Assert.Null(reloaded.QuoteBanditComplaint(copy, way));
        if (!witnessed)
        {
            Assert.Null(reloaded.QuoteBanditRoadNotice(copy, way));
            return;
        }

        BanditRoadNotice notice = Assert.IsType<BanditRoadNotice>(reloaded.QuoteBanditRoadNotice(copy, way));
        Assert.Equal(entry, notice.Evidence);

        CampaignWorld later = Reload(setup, Save(reloaded));
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(later, (entry.Day + 5) * CampaignWorld.TicksPerDay);
        Assert.Null(later.QuoteBanditRoadNotice(later.CharacterById(copy.Id)!, way));

        CampaignWorld replaced = Reload(setup, Save(reloaded));
        typeof(CampaignWorld).GetMethod("PostBanditClearance", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(replaced, [way, traveller.Id]);
        Assert.Null(replaced.QuoteBanditRoadNotice(replaced.CharacterById(copy.Id)!, way));

        var leaving = new Passer(1, 0, way, town, reloaded.Ways[way].Other(town)) { Start = reloaded.Tick + 1 };
        int before = reloaded.PasserRobberyOdds(leaving, 0, false);
        reloaded.Advance([new PostBanditRoadNoticeCommand
        {
            Tick = reloaded.Tick, PlayerId = CampaignWorld.HeroPlayerId(copy.Id), Sequence = reloaded.Tick, Notice = notice,
        }]);
        Assert.True(reloaded.PasserRobberyOdds(leaving, 0, false) < before);
        Assert.Equal(reloaded.PasserRobberyOdds(leaving, 0, false),
            Reload(setup, Save(reloaded)).PasserRobberyOdds(leaving, 0, false));
    }

    [Theory]
    [InlineData(17UL)]
    [InlineData(630UL)]
    public void AReturningTravellerCanMarkARealRoadWithoutFoodOrSilver(ulong seed)
    {
        var (setup, world, hero, traveller) = Prepare(opposite: false, needs: true, seed);
        Halt(world, hero);
        int fish = world.CommodityIndexOf(ContentId.Parse("core:commodity/fish"));
        world.WayfarerOf(hero.Id)!.Satchel[fish] = 1;
        RoadFoodGift gift = Assert.IsType<RoadFoodGift>(world.QuoteRoadFoodGift(hero, traveller));
        Give(world, hero, gift);

        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, CampaignWorld.TicksPerDay);
        (traveller.Region, traveller.TravelTo) = (traveller.TravelTo, traveller.Region);
        traveller.ArriveTick = world.Tick + world.TravelTicks(traveller.Region, traveller.TravelTo) / 2;
        hero.ArriveTick = world.Tick + world.RideTicks(hero, hero.Region, hero.TravelTo) / 2;
        traveller.Silver = 0;
        foreach (Way way in world.Ways)
            way.Camp = 0;

        int via = traveller.Region;
        int[] neighbouring = world.WaysOf(via)
            .Where(way => way >= 0 && way != gift.Contact.Way && !world.WildOf(world.Ways[way]).Sea)
            .Select(way => world.Ways[way].Other(via)).ToArray();
        int destination = neighbouring.First();
        Explorer map = world.ExplorerOf(hero.Id)!;
        foreach (int neighbour in neighbouring)
            map.Regions[neighbour] = RegionKnowledge.Known;
        map.Regions[destination] = RegionKnowledge.Unknown;

        RoadFoodRepayment offer = Assert.IsType<RoadFoodRepayment>(world.QuoteRoadFoodRepayment(hero, traveller));
        Assert.Equal(destination, offer.DirectionsTo);
        Assert.Equal(-1, offer.WarningWay);
        Assert.False(offer.Provisions);
        CampaignWorld resumed = Reload(setup, Save(world));
        Character resumedHero = resumed.CharacterById(hero.Id)!;
        Character resumedTraveller = resumed.CharacterById(traveller.Id)!;
        Assert.Equal(offer, resumed.QuoteRoadFoodRepayment(resumedHero, resumedTraveller));

        // Someone else marked the same road while the offer was open.
        map.Regions[destination] = RegionKnowledge.Known;
        AskDirections(world, hero);
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.RoadFoodDirectionsShared);

        AskDirections(resumed, resumedHero);
        Explorer updated = resumed.ExplorerOf(hero.Id)!;
        Assert.Equal(RegionKnowledge.Known, updated.Regions[destination]);
        Assert.Equal(0, resumedTraveller.Silver);
        Assert.Contains(updated.Journal, e => e.Kind == JournalKind.RoadFoodDirections && e.Region == destination
            && e.Site == traveller.Id && e.Value == via);
        Assert.Contains(resumed.Events, e => e.Kind == CampaignEventKind.RoadFoodDirectionsShared && e.Region == destination
            && e.CharacterB == traveller.Id && e.Amount == via);
        Assert.Null(resumed.QuoteRoadFoodRepayment(resumedHero, resumedTraveller));

        CampaignWorld after = Reload(setup, Save(resumed));
        Assert.Equal(RegionKnowledge.Known, after.ExplorerOf(hero.Id)!.Regions[destination]);
        Assert.Contains(after.ExplorerOf(hero.Id)!.Journal, e => e.Kind == JournalKind.RoadFoodDirections && e.Region == destination);
        Assert.Null(after.QuoteRoadFoodRepayment(after.CharacterById(hero.Id)!, after.CharacterById(traveller.Id)!));

        void AskDirections(CampaignWorld campaign, Character player) =>
            campaign.Advance([new AcceptRoadFoodRepaymentCommand
            {
                Tick = campaign.Tick, PlayerId = CampaignWorld.HeroPlayerId(player.Id), Sequence = campaign.Tick,
                Offer = offer, Reply = RoadFoodReply.Directions,
            }]);
    }

    [Theory]
    [InlineData(630UL, true, true, true)]
    [InlineData(851UL, false, true, false)]
    [InlineData(982UL, true, false, false)]
    public void AGuideOnTheRoadCanHearTheStoryOrPointOutAWellAfterTheHeroHasVisited(
        ulong seed, bool opposite, bool trusted, bool askAboutWell)
    {
        var (setup, world, hero, guide) = Prepare(opposite, seed: seed);
        int dayOffset = 3 * CampaignWorld.TicksPerDay;
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, world.Tick + dayOffset);
        hero.ArriveTick += dayOffset;
        guide.ArriveTick += dayOffset;
        int destination = world.LandRegions.First(region => region != hero.TravelTo && region != hero.Region);
        Explorer map = world.ExplorerOf(hero.Id)!;
        map.AppendJournal(new JournalEntry(world.Day - 2, JournalKind.RoadFoodDirections, destination, guide.Id, guide.Region));
        map.Regions[destination] = RegionKnowledge.Known;
        Assert.Null(world.QuoteRoadGuideReunion(hero, guide));
        map.Regions[destination] = RegionKnowledge.Visited;
        guide.ChangeRelation(hero.Id, (trusted ? 20 : 0) - guide.RelationWith(hero.Id));
        int regard = guide.RelationWith(hero.Id);
        int arrival = hero.ArriveTick;
        var offer = Assert.IsType<RoadGuideReunion>(world.QuoteRoadGuideReunion(hero, guide));
        Assert.Equal((guide.Id, destination, world.Day - 2, trusted),
            (offer.Contact.Person, offer.Destination, offer.NoteDay, offer.CanAskAboutWell));

        CampaignWorld displaced = Reload(setup, Save(world));
        Character movingGuide = displaced.CharacterById(guide.Id)!;
        movingGuide.ArriveTick++;
        Answer(displaced, askAboutWell);
        Assert.DoesNotContain(displaced.Events, e => e.Kind == CampaignEventKind.RoadDirectionsStoryShared);

        if (!trusted)
        {
            Answer(world, well: true);
            Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.RoadDirectionsStoryShared);
        }

        // A saved meeting still has the same named guide and destination.
        CampaignWorld copy = Reload(setup, Save(world));
        Character savedHero = copy.CharacterById(hero.Id)!;
        Character savedGuide = copy.CharacterById(guide.Id)!;
        if (!trusted)
            offer = Assert.IsType<RoadGuideReunion>(copy.QuoteRoadGuideReunion(savedHero, savedGuide));
        else
            Assert.Equal(offer, copy.QuoteRoadGuideReunion(savedHero, savedGuide));

        Answer(copy, askAboutWell);
        var receipt = Assert.Single(copy.Events, e => e.Kind == CampaignEventKind.RoadDirectionsStoryShared);
        Assert.Equal((hero.Id, guide.Id, destination, askAboutWell ? 1 : 0),
            (receipt.CharacterA, receipt.CharacterB, receipt.Region, receipt.Amount));
        Assert.Equal(arrival, savedHero.ArriveTick);
        Assert.Equal(regard + (askAboutWell ? 0 : 3), savedGuide.RelationWith(hero.Id));
        var wellStop = new RoadRestStop(destination, RoadRestStopKind.PublicWell);
        Assert.Equal(askAboutWell, copy.KnownRoadRestStops(savedHero).Contains(wellStop));
        Assert.Null(copy.QuoteRoadGuideReunion(savedHero, savedGuide));
        Assert.DoesNotContain(copy.UnfinishedRoadDirections(savedHero), note => note.Region == destination && note.Site == guide.Id);

        CampaignWorld later = Reload(setup, Save(copy));
        string reply = askAboutWell ? "m_road_guide_well" : "m_road_guide_journey";
        Assert.Equal(reply, FreeTalk.Answer(later, "past", later.CharacterById(guide.Id)!, later.CharacterById(hero.Id)!)?.Reply.Id.Name);

        void Answer(CampaignWorld campaign, bool well) => campaign.Advance([new TellRoadGuideOnTheWayCommand
        {
            Tick = campaign.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = campaign.Tick,
            Reunion = offer, AskAboutWell = well,
        }]);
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

    [Theory]
    [InlineData(false, ChildhoodResponse.GiveResponsibility)]
    [InlineData(true, ChildhoodResponse.HearThem)]
    public void AChanceMeetingOnTheRoadCanRenewAnOldSiblingLesson(bool opposite, ChildhoodResponse response)
    {
        var (setup, world, hero, sibling) = Prepare(opposite);
        int home = hero.Region, destination = hero.TravelTo;
        int parent = world.People.First(person => person.Id != hero.Id && person.Id != sibling.Id).Id;
        hero.Father = sibling.Father = parent;
        hero.House = world.Houses.First().Id;
        hero.ChangeRelation(sibling.Id, 20 - hero.RelationWith(sibling.Id));
        sibling.ChangeRelation(hero.Id, 20 - sibling.RelationWith(hero.Id));
        Assert.Null(world.QuoteSiblingReunionOnRoad(hero, sibling));

        var lessons = (List<ChildhoodEpisode>)typeof(CampaignWorld)
            .GetField("_childhood", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .GetValue(world)!;
        lessons.Add(new ChildhoodEpisode(hero.Id, sibling.Id, home, world.Day, 0,
            ChildhoodExample.HouseholdLedger, response, sibling.Id));
        RoadGreeting meeting = Assert.IsType<RoadGreeting>(world.QuoteSiblingReunionOnRoad(hero, sibling));
        int prestige = world.HouseOf(hero)!.Prestige;

        Remember(meeting with { Arrival = meeting.Arrival + 1 });
        Assert.Equal(SiblingReunionChoice.None, world.SharedSiblingLesson(hero, sibling)?.Reunion);
        Assert.Equal(20, hero.RelationWith(sibling.Id));
        int arrival = hero.ArriveTick;
        Remember(meeting);
        Assert.Equal(destination, hero.TravelTo);
        Assert.Equal(arrival, hero.ArriveTick);
        Assert.Equal(20 + CampaignWorld.RoadSiblingReunionRegard, hero.RelationWith(sibling.Id));
        Assert.Equal(20 + CampaignWorld.RoadSiblingReunionRegard, sibling.RelationWith(hero.Id));
        Assert.Equal(prestige, world.HouseOf(hero)!.Prestige);
        Assert.False(world.IsBusy(hero));
        Assert.False(world.IsBusy(sibling));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.SiblingLessonReunionOnRoad
            && e.CharacterA == hero.Id && e.CharacterB == sibling.Id && e.Value == meeting.Way);

        CampaignWorld reloaded = Reload(setup, Save(world));
        Character player = reloaded.CharacterById(hero.Id)!;
        Character relative = reloaded.CharacterById(sibling.Id)!;
        Assert.Equal(Hash(world), Hash(reloaded));
        Assert.Equal(SiblingReunionChoice.RememberOnRoad, reloaded.SharedSiblingLesson(player, relative)?.Reunion);
        Assert.Null(reloaded.QuoteSiblingReunionOnRoad(player, relative));
        for (int until = Math.Max(player.ArriveTick, relative.ArriveTick) + 1; reloaded.Tick < until;)
            reloaded.Advance([]);
        Assert.Equal(destination, player.Region);
        if (opposite)
        {
            Assert.Equal(home, relative.Region);
            Assert.False(reloaded.CanRevisitSiblingLesson(player, relative));
            return;
        }

        Assert.True(reloaded.CanRevisitSiblingLesson(player, relative));
        Revisit(SiblingReunionChoice.Remember);
        Assert.Equal(SiblingReunionChoice.RememberOnRoad, reloaded.SharedSiblingLesson(player, relative)?.Reunion);
        Revisit(SiblingReunionChoice.WorkTogether);
        Assert.Equal(SiblingReunionChoice.WorkTogether, reloaded.SharedSiblingLesson(player, relative)?.Reunion);
        Assert.Equal(prestige + 1, reloaded.HouseOf(player)!.Prestige);
        Assert.False(reloaded.CanRevisitSiblingLesson(player, relative));

        void Remember(RoadGreeting offer) => world.Advance([new RememberSiblingOnRoadCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = world.Tick, Meeting = offer,
        }]);
        void Revisit(SiblingReunionChoice choice) => reloaded.Advance([new RevisitSiblingLessonCommand
        {
            Tick = reloaded.Tick, PlayerId = CampaignWorld.HeroPlayerId(player.Id), Sequence = reloaded.Tick,
            Sibling = relative.Id, Choice = choice,
        }]);
    }

    private static (CampaignSetup Setup, CampaignWorld World, Character Hero, Character Traveller) Prepare(bool opposite, bool needs = false, ulong seed = 630)
    {
        var setup = CampaignSetup.BorderWar(Content.Value, seed, ContentId.Parse("core:culture/hanmoe"),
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

    private static void AcceptRepayment(CampaignWorld world, Character hero, RoadFoodRepayment offer, bool askForWarning = false) =>
        world.Advance([new AcceptRoadFoodRepaymentCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = world.Tick, Offer = offer, Reply = askForWarning ? RoadFoodReply.Warning : RoadFoodReply.Provisions,
        }]);

    private static byte[] Save(CampaignWorld world)
    {
        var writer = new SimWriter();
        world.Save(writer);
        return writer.ToArray();
    }

    private static void VerifyArrangedRoadRest(CampaignSetup setup, CampaignWorld afterChoice, int actorId, RoadRestStop stop,
        RoadRestArrangement arrangement)
    {
        CampaignWorld world = Reload(setup, Save(afterChoice));
        Character hero = world.CharacterById(actorId)!;
        hero.Region = stop.Region;
        hero.TravelTo = -1;
        DailyRecord daily = world.DailyOf(actorId)!;
        daily.Fatigue = 60;
        daily.Rations = 0;
        hero.Stress = 20;
        Assert.Equal(arrangement, world.RoadRestArrangementAt(hero, stop));
        Assert.True(world.CanRestAtRoadStop(hero, stop));

        world.Advance([new RestAtRoadStopCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(actorId), Sequence = world.Tick, Stop = stop,
        }]);
        Assert.True(world.IsAsleep(hero));
        Assert.Equal(arrangement == RoadRestArrangement.WellSupplies ? 1 : 0, daily.Rations);
        Assert.Equal(arrangement == RoadRestArrangement.TeaWelcome ? 16 : stop.Kind == RoadRestStopKind.TeaHouse ? 18 : 20, hero.Stress);
        int expectedGap = arrangement is RoadRestArrangement.WellCare or RoadRestArrangement.TeaNotice ? 4 : 7;
        int dayUsed = world.Day;
        var clock = typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!;
        clock.SetValue(world, (dayUsed + expectedGap - 1) * CampaignWorld.TicksPerDay);
        Assert.False(world.CanRestAtRoadStop(hero, stop));
        clock.SetValue(world, (dayUsed + expectedGap) * CampaignWorld.TicksPerDay);
        Assert.True(world.CanRestAtRoadStop(hero, stop));
    }

    private static void VerifyRoadRestStop(CampaignSetup setup, CampaignWorld afterChoice, int actorId, RoadRestStop stop, int otherRegion)
    {
        CampaignWorld world = Reload(setup, Save(afterChoice));
        Character hero = world.CharacterById(actorId)!;
        Assert.Equal(stop, Assert.Single(world.KnownRoadRestStops(hero)));
        var daily = world.DailyOf(hero.Id)!;
        daily.Fatigue = 60;
        hero.Stress = 20;
        int silver = hero.Silver;
        hero.Region = otherRegion;
        world.Advance([Rest(world, hero, stop)]);
        Assert.False(world.IsAsleep(hero));
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.RestedAtRoadStop);

        hero.Region = stop.Region;
        Assert.True(world.CanRestAtRoadStop(hero, stop));
        world.Advance([Rest(world, hero, stop)]);
        Assert.True(world.IsAsleep(hero));
        Assert.Equal(silver, hero.Silver);
        Assert.Equal(stop.Kind == RoadRestStopKind.TeaHouse ? 20 - CampaignWorld.TeaHouseRestComfort : 20, hero.Stress);
        CampaignEvent used = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.RestedAtRoadStop);
        Assert.Equal((stop.Region, stop.Hours), (used.Region, used.Amount));

        int wake = daily.SleepUntil;
        world = Reload(setup, Save(world));
        hero = world.CharacterById(actorId)!;
        daily = world.DailyOf(hero.Id)!;
        while (world.Tick <= wake)
            world.Advance([]);
        Assert.Equal(60 - stop.Hours * CampaignWorld.RestPerHour, daily.Fatigue);
        Assert.False(world.CanRestAtRoadStop(hero, stop));
        world.Advance([Rest(world, hero, stop)]);
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.RestedAtRoadStop);

        static RestAtRoadStopCommand Rest(CampaignWorld campaign, Character hero, RoadRestStop stop) =>
            new() { Tick = campaign.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = campaign.Tick, Stop = stop };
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
