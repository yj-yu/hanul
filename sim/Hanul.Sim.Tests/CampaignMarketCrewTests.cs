using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignMarketCrewTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly CampaignSetup Setup = CampaignSetup.BorderWar(Content.Value, 211,
        ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACompanionCanShareOnlyTheirCurrentLeadersShift(bool leftBeforeSigning)
    {
        var (world, city, partner, stranger, hero) = Scene();
        hero.Region = city.Region;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id }]);
        partner.Post = CharacterPost.Companion;
        partner.Follows = hero.Id;
        partner.Region = world.Cities.First(c => c != city).Region;
        partner.HeldBy = 0;
        Assert.Null(world.QuoteMarketShift(hero, partner));
        partner.HeldBy = -1;
        MarketShiftQuote quote = Assert.IsType<MarketShiftQuote>(world.QuoteMarketShift(hero, partner));
        int mine = hero.Silver, theirs = partner.Silver;
        long treasury = city.Coffer;
        if (leftBeforeSigning) partner.Follows = stranger.Id;
        world.Advance([new DoActivityCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 1, Activity = CampaignWorld.MarketShiftActivity, MarketShift = quote,
        }]);

        int wage = leftBeforeSigning ? 0 : quote.Wage;
        Assert.Equal(mine + wage, hero.Silver);
        Assert.Equal(theirs + wage, partner.Silver);
        Assert.Equal(treasury - 200L * wage, city.Coffer);
        Assert.Null(world.QuoteMarketShift(hero, partner));
        if (leftBeforeSigning)
        {
            Assert.Null(world.RecentMarketDelivery(hero, city.Region));
            Assert.False(world.IsBusy(hero));
            return;
        }

        MarketDelivery load = Assert.IsType<MarketDelivery>(world.RecentMarketDelivery(hero, city.Region));
        Assert.True(load.Working);
        Assert.Equal(partner.Id, load.Partner);
        Assert.Equal(hero.Id, world.RecentMarketDelivery(partner, city.Region)?.Partner);
        Clock(world, load.Until);
        Assert.Equal(load with { Working = false }, world.RecentMarketDelivery(hero, city.Region));
        Assert.Null(world.QuoteMarketShift(hero, partner));
    }

    [Fact]
    public void AReturningWorkerRemembersTheCrewWithoutExtendingMarketSales()
    {
        var (world, city, partner, _, hero) = Scene();
        hero.Region = city.Region;
        hero.Silver = 300;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id }]);
        MarketShiftQuote work = Assert.IsType<MarketShiftQuote>(world.QuoteMarketShift(hero, partner));
        world.Advance([new DoActivityCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 1, Activity = CampaignWorld.MarketShiftActivity, MarketShift = work,
        }]);
        Clock(world, world.LifeOf(hero.Id)!.BusyUntil);
        MarketDelivery completed = Assert.IsType<MarketDelivery>(world.RecentMarketDelivery(hero, city.Region));
        Assert.Null(world.ReturningMarketDelivery(hero, city.Region));

        int away = world.TravelLinksOf(city.Region).First(to => !world.IsSea(to) && world.TravelObstacle(hero, to) is null);
        TravelTo(away, 2);
        TravelTo(city.Region, 3);
        Assert.Equal(completed, world.ReturningMarketDelivery(hero, city.Region));

        Clock(world, completed.Until + CampaignWorld.TicksPerDay);
        Assert.Null(world.RecentMarketDelivery(hero, city.Region));
        Assert.Null(world.QuoteSackMeal(hero, city.Region));
        CampaignWorld restored = Reload(world);
        Character loadedHero = restored.CharacterById(hero.Id)!;
        Character loadedPartner = restored.CharacterById(partner.Id)!;
        ulong digest = Hash(restored);
        Assert.Equal(completed, restored.ReturningMarketDelivery(loadedHero, city.Region));
        Assert.Equal(digest, Hash(restored));
        loadedPartner.Region = away;
        Assert.Equal(completed, restored.ReturningMarketDelivery(loadedHero, city.Region));
        loadedPartner.Region = city.Region;
        restored.SoulOf(partner.Id)!.Memories.RemoveAll(m => m.Kind == MemoryKind.SharedMarketShift);
        Assert.Null(restored.ReturningMarketDelivery(loadedHero, city.Region));

        Clock(world, (completed.Day + CampaignWorld.MarketShiftRestDays) * CampaignWorld.TicksPerDay);
        Assert.Null(world.ReturningMarketDelivery(hero, city.Region));

        void TravelTo(int destination, int sequence)
        {
            world.Advance([new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence, Region = destination }]);
            Assert.Equal(destination, hero.TravelTo);
            Assert.Null(world.ReturningMarketDelivery(hero, city.Region));
            hero.ArriveTick = world.Tick;
            world.Advance([]);
            Assert.Equal(destination, hero.Region);
        }
    }

    [Fact]
    public void OnlyOneMealCanComeFromTheDeliveredSackEvenAfterReloading()
    {
        var (world, city, partner, _, hero) = Scene();
        hero.Region = city.Region;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id }]);
        MarketShiftQuote work = Assert.IsType<MarketShiftQuote>(world.QuoteMarketShift(hero, partner));
        world.Advance([new DoActivityCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 1, Activity = CampaignWorld.MarketShiftActivity, MarketShift = work,
        }]);
        Assert.Null(world.QuoteSackMeal(hero, city.Region));
        Clock(world, world.LifeOf(hero.Id)!.BusyUntil);
        MarketSackMeal offer = Assert.IsType<MarketSackMeal>(world.QuoteSackMeal(hero, city.Region));
        int silver = hero.Silver;
        int meals = world.DailyOf(hero.Id)?.Rations ?? 0;
        long funds = city.Coffer;
        var order = new PackCommand { Tick = world.Tick, PlayerId = player, Sequence = 2, Sack = offer };
        world.Advance([order with { Sack = offer with { Stock = offer.Stock + 1 } }]);
        Assert.Equal(silver, hero.Silver);
        Assert.False(world.MarketSackOpened(offer.Load));
        world.Advance([order with { Tick = world.Tick, Sequence = 3 }, order with { Tick = world.Tick, Sequence = 4 }]);
        Assert.Equal(silver - CampaignWorld.MealPrice, hero.Silver);
        Assert.Equal(meals + 1, world.DailyOf(hero.Id)!.Rations);
        Assert.Equal(funds + 100L * CampaignWorld.MealPrice, city.Coffer);
        Assert.Equal(offer.Stock - 1000, city.Stock[offer.Commodity]);
        CampaignWorld restored = Reload(world);
        Assert.Equal(Hash(world), Hash(restored));
        Assert.True(restored.MarketSackOpened(offer.Load));
        Assert.Null(restored.QuoteSackMeal(restored.People[hero.Id], city.Region));
        restored.Advance([order with { Tick = restored.Tick, Sequence = 5 }]);
        world.Advance([]);
        Assert.Equal(Hash(world), Hash(restored));
    }

    [Fact]
    public void ALocalCrewGetsPaidOnceAndChoosesTheFamiliarPartnerAfterLoading()
    {
        var (world, city, a, b, newcomer) = Scene();
        long treasury = city.Coffer;
        int oldA = a.Silver;
        int oldB = b.Silver;
        _ = Hash(world); // Populate the city digest before the shift debits the coffer.
        Morning(world, 0);

        Assert.Equal(oldA + CampaignWorld.MarketShiftWage, a.Silver);
        Assert.Equal(oldB + CampaignWorld.MarketShiftWage, b.Silver);
        Assert.Equal(treasury - 2 * CampaignWorld.MarketShiftWage * 100L, city.Coffer);
        Assert.True(world.IsWorkingMarketShift(a));
        Assert.True(world.IsWorkingMarketShift(b));
        Assert.Equal(2, a.RelationWith(b.Id));
        Assert.Equal(2, b.RelationWith(a.Id));
        AssertCrew(world, a, b, city.Region, day: 0, repeat: false);

        CampaignWorld restored = Reload(world);
        Assert.Equal(Hash(world), Hash(restored));
        int newcomerSilver = newcomer.Silver;
        foreach (CampaignWorld run in new[] { world, restored })
        {
            Character localNewcomer = run.CharacterById(newcomer.Id)!;
            localNewcomer.Region = city.Region;
            Morning(run, 2);
            Assert.False(run.IsWorkingMarketShift(run.CharacterById(a.Id)!));
            Assert.Equal(newcomerSilver, localNewcomer.Silver);
            Morning(run, 3);
            AssertCrew(run, run.CharacterById(a.Id)!, run.CharacterById(b.Id)!, city.Region, day: 3, repeat: true);
            Assert.Equal(newcomerSilver, localNewcomer.Silver);
        }
        Assert.Equal(Hash(world), Hash(restored));
    }

    [Fact]
    public void TheFirstLaterMeetingIsWarmerIfBothWorkersRememberTheShift()
    {
        var (world, city, a, b, _) = Scene();
        Morning(world, 0);
        CampaignWorld withoutMemory = Reload(world);
        Character otherA = withoutMemory.CharacterById(a.Id)!;
        Character otherB = withoutMemory.CharacterById(b.Id)!;
        withoutMemory.SoulOf(otherB.Id)!.Memories.RemoveAll(memory => memory.Kind == MemoryKind.SharedMarketShift);
        Tomorrow(world);
        Tomorrow(withoutMemory);

        world.Meet(a, b, city.Region, forced: false);
        withoutMemory.Meet(otherA, otherB, city.Region, forced: false);
        Assert.Equal(otherA.RelationWith(otherB.Id) + 3, a.RelationWith(b.Id));
        Assert.Equal(otherB.RelationWith(otherA.Id) + 3, b.RelationWith(a.Id));
        const string reunion = "core:talk/v_zz_market_coworkers";
        Assert.Equal(reunion, world.TalkList[world.TalksOf(a.Id)[0].Talk].Id.Value);
        Assert.DoesNotContain(withoutMemory.TalksOf(a.Id), talk => withoutMemory.TalkList[talk.Talk].Id.Value == reunion);
        int gainA = a.RelationWith(b.Id);
        int otherGainA = otherA.RelationWith(otherB.Id);
        world.Meet(a, b, city.Region, forced: false);
        withoutMemory.Meet(otherA, otherB, city.Region, forced: false);
        Assert.Equal(otherA.RelationWith(otherB.Id) - otherGainA, a.RelationWith(b.Id) - gainA);
        Assert.Single(world.TalksOf(a.Id), talk => world.TalkList[talk.Talk].Id.Value == reunion);
    }

    [Fact]
    public void ThePlayerCanOfferWorkAfterTheResidentsAutonomousRestPeriod()
    {
        var (world, city, worker, _, hero) = Scene();
        Morning(world, 0);
        hero.Region = city.Region;
        Clock(world, 2 * CampaignWorld.TicksPerDay + 8 * CampaignWorld.TicksPerHour);
        world.Advance(new SimCommand[]
        {
            new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id },
        });
        Assert.Null(world.QuoteMarketShift(hero, worker));
        Clock(world, 3 * CampaignWorld.TicksPerDay + 8 * CampaignWorld.TicksPerHour);
        Assert.NotNull(world.QuoteMarketShift(hero, worker));
    }

    [Fact]
    public void AnUnplayedMarketCrewCanStartAndResolveItsOwnStory()
    {
        var (world, city, a, b, _) = Scene();
        Morning(world, 0);
        ContentId story = ContentId.Parse("core:event/zzz_living_shift");
        Assert.True(world.IsWorkingMarketShift(a));
        while (world.Day < 2 && !world.ScheduledCourtEvents.Any(step => step.Subject == a.Id || step.Subject == b.Id))
        {
            world.Advance([]);
        }

        ScheduledCourtEvent follow = Assert.Single(world.ScheduledCourtEvents, step => step.Subject == a.Id || step.Subject == b.Id);
        Assert.True((follow.Subject == a.Id && follow.Other == b.Id) || (follow.Subject == b.Id && follow.Other == a.Id));
        Assert.DoesNotContain(world.PendingCourtEvents, item => item.EventId == story);
        Assert.Contains(world.SoulOf(a.Id)!.Memories, memory => memory.Kind == MemoryKind.SharedShiftDiscussed && memory.Other == b.Id);
        Assert.True(a.RelationWith(b.Id) > 2);
        Assert.Contains(world.SoulOf(b.Id)!.Memories, memory => memory.Kind == MemoryKind.SharedShiftDiscussed && memory.Other == a.Id);
    }

    [Theory]
    [InlineData(0, "shift_tally")]
    [InlineData(1, "shift_time")]
    public void ARealPaidShiftSelectsThatCoworkerForANewDilemma(int option, string next)
    {
        var (world, city, worker, stranger, hero) = Scene();
        Clock(world, 8 * CampaignWorld.TicksPerHour);
        hero.Region = city.Region;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id }]);
        hero.ChangeRelation(stranger.Id, 80);
        MarketShiftQuote shift = Assert.IsType<MarketShiftQuote>(world.QuoteMarketShift(hero, worker));
        world.Advance([new DoActivityCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 1, Activity = CampaignWorld.MarketShiftActivity, MarketShift = shift,
        }]);
        Assert.True(world.IsWorkingMarketShift(hero));
        ContentId story = ContentId.Parse("core:event/zzz_living_shift");
        Assert.DoesNotContain(world.PendingCourtEvents, item => item.EventId == story);
        int deadline = world.Day + 3;
        while (world.Day < deadline && !world.PendingCourtEvents.Any(item => item.Subject == hero.Id && item.EventId == story))
        {
            world.Advance([]);
        }

        PendingCourtEvent scene = Assert.Single(world.PendingCourtEvents, item => item.Subject == hero.Id && item.EventId == story);
        Assert.Equal(worker.Id, scene.Other);
        Assert.False(world.IsWorkingMarketShift(hero));
        Assert.Contains(world.SoulOf(worker.Id)!.Memories, memory => memory.Kind == MemoryKind.SharedShiftDiscussed
            && memory.Other == hero.Id && memory.Region == city.Region);
        world.Advance([new ChooseCourtEventCommand { Tick = world.Tick, PlayerId = player, Sequence = 2, EventId = scene.Id, Option = option }]);
        ScheduledCourtEvent follow = Assert.Single(world.ScheduledCourtEvents, item => item.Subject == hero.Id);
        Assert.Equal(ContentId.Parse("core:event/zzz_living_" + next), follow.EventId);
        Assert.Equal(worker.Id, follow.Other);
    }

    [Fact]
    public void AShortPurseOrHostileCoworkersCannotOpenAnAutonomousShift()
    {
        var (world, city, a, b, _) = Scene();
        city.Coffer = 999;
        Morning(world, 0);
        Assert.False(world.IsWorkingMarketShift(a));
        Assert.Equal(999, city.Coffer);

        city.Coffer = 20_000;
        b.ChangeRelation(a.Id, -1);
        Morning(world, 3);
        Assert.False(world.IsWorkingMarketShift(b));
        Assert.Equal(20_000, city.Coffer);
        Assert.DoesNotContain(world.SoulOf(a.Id)!.Memories, m => m.Kind == MemoryKind.SharedMarketShift);
    }

    private static (CampaignWorld World, City City, Character A, Character B, Character Newcomer) Scene()
    {
        CampaignWorld world = CampaignWorld.Create(Setup);
        City city = world.Cities.First(c => c.Region % 3 == 0);
        int elsewhere = world.Cities.First(c => c.Region != city.Region).Region;
        Character[] workers = world.People.Where(world.MayTravel).Take(3).ToArray();
        foreach (Character person in world.People.Where(world.MayTravel))
        {
            person.Region = elsewhere;
            person.TravelTo = -1;
        }

        city.Coffer = 20_000;
        city.Peril = city.Hard = 0;
        workers[1].Region = workers[2].Region = city.Region;
        return (world, city, workers[1], workers[2], workers[0]);
    }

    private static void AssertCrew(CampaignWorld world, Character a, Character b, int region, int day, bool repeat)
    {
        Assert.Contains(new Memory(day, MemoryKind.SharedMarketShift, b.Id, region, CampaignWorld.MarketShiftWage), world.SoulOf(a.Id)!.Memories);
        Assert.Contains(new Memory(day, MemoryKind.SharedMarketShift, a.Id, region, CampaignWorld.MarketShiftWage), world.SoulOf(b.Id)!.Memories);
        LifeNote note = Assert.Single(world.TownNewsOf(region), n => n.Tick / CampaignWorld.TicksPerDay == day && n.Other >= 0);
        Assert.Equal(a.Id, note.Person);
        Assert.Equal(b.Id, note.Other);
        Assert.Equal(repeat ? 1 : 0, note.Detail);
    }

    private static void Morning(CampaignWorld world, int day)
    {
        Clock(world, day * CampaignWorld.TicksPerDay + 9 * CampaignWorld.TicksPerHour - 1);
        world.Advance(Array.Empty<SimCommand>());
    }

    private static void Tomorrow(CampaignWorld world) => Clock(world, CampaignWorld.TicksPerDay);

    private static void Clock(CampaignWorld world, int tick) =>
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, tick);

    private static CampaignWorld Reload(CampaignWorld world)
    {
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(Setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        return restored;
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
