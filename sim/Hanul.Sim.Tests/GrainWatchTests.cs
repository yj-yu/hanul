using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class GrainWatchTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly CampaignSaveHeader Header = new(CampaignSetup.BorderWarScenario.Value, "core:culture/hanmoe",
        "core:culture/cheonwon", 7, -1, -1, Content.Value.Version, "Grain watch", "", "", 0);

    [Fact]
    public void TheSameNeighbourMeetsBothOutcomesWithoutChangingEitherSave()
    {
        var (win, first) = Home(true);
        var (loss, second) = Home(false);
        Assert.Equal(first, second);
        int? seen = null;
        foreach (var world in new[] { win, loss })
        {
            var header = Header with { Tick = world.Tick, HeroId = first.Hero };
            var bytes = CampaignSaveFile.Write(header, new CampaignSaveExtras([], []), world);
            var neighbour = Assert.IsType<Character>(world.GrainWatchLeader(first.Town));
            Assert.NotEqual(first.Hero, neighbour.Id);
            Assert.Equal(first.Town, neighbour.Region);
            seen ??= neighbour.Id;
            Assert.Equal(seen, neighbour.Id);
            Assert.Equal(bytes, CampaignSaveFile.Write(header, new CampaignSaveExtras([], []), world));
            var restored = CampaignSaveFile.Restore(Content.Value, bytes);
            Assert.Equal(seen, restored.World.GrainWatchLeader(first.Town)?.Id);
            Assert.Equal(bytes, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
        }
    }

    [Fact]
    public void RivalsAndAbsentNeighboursCannotLeadAndTheGovernorDoesNotReplaceThem()
    {
        var (world, offer) = Home(false);
        var neighbour = Assert.IsType<Character>(world.GrainWatchLeader(offer.Town));
        int original = neighbour.RelationWith(offer.Hero);
        neighbour.ChangeRelation(offer.Hero, -100 - original);
        Assert.NotSame(neighbour, world.GrainWatchLeader(offer.Town));
        neighbour.ChangeRelation(offer.Hero, original - neighbour.RelationWith(offer.Hero));
        Assert.Same(neighbour, world.GrainWatchLeader(offer.Town));
        foreach (var resident in world.People)
            if (resident.Region == offer.Town && resident.Id != offer.Hero
                && resident.Post is CharacterPost.Drifter or CharacterPost.Courtier)
                resident.TravelTo = offer.To;
        Assert.Null(world.GrainWatchLeader(offer.Town));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyDeliveredRiceRemembersTheHandsWithoutChangingTheWorld(bool won)
    {
        var (world, offer) = Home(won);
        var header = Header with { Tick = world.Tick, HeroId = offer.Hero };
        var plain = new CampaignSaveExtras([], []);
        var before = CampaignSaveFile.Write(header, plain, world);
        int leader = Assert.IsType<Character>(world.GrainWatchLeader(offer.Town)).Id;
        var handoff = new SavedRiceHandoff(offer.Hero, offer.Town, offer.Day, leader, -1);
        var bytes = CampaignSaveFile.Write(header, plain with { RiceHandoff = handoff }, world);
        var restored = CampaignSaveFile.Restore(Content.Value, bytes);
        Assert.Equal(won ? handoff : null, restored.Extras.RiceHandoff);
        Assert.Equal(before, CampaignSaveFile.Write(header, plain, restored.World));
        Assert.Equal(bytes, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
        Assert.False((handoff with { Receiver = leader }).Fits(world, offer.Hero));
        Assert.False((handoff with { Day = offer.Day + 1 }).Fits(world, offer.Hero));
        if (!won) Assert.Equal(before, bytes);
    }

    [Fact]
    public void AFirstVisitCanOutlastThePausedPrologueWithoutClaimingTheHero()
    {
        var world = Opening();
        var hero = world.CharacterById(world.CreatedHero)!;
        var header = Header with { HeroId = hero.Id };
        var neighbour = world.People.First(p => p.Id != hero.Id && p.Region == hero.Region
            && p.IsAlive && p.IsAdultAt(world.Day, world.DaysPerYear) && p.Post == CharacterPost.Drifter
            && p.Follows < 0 && p.TravelTo < 0 && p.HeldBy < 0 && p.Army < 0 && !world.IsJailed(p));
        var stop = new SavedHostStop(hero.Id, neighbour.Id, hero.Region, world.Day, 1, 2, 2, "tavern");
        var extras = new CampaignSaveExtras([], []) { HostStop = stop };
        var bytes = CampaignSaveFile.Write(header, extras, world);
        var restored = CampaignSaveFile.Restore(Content.Value, bytes);
        Assert.Equal(42, restored.Header.Version);
        Assert.Equal(stop, restored.Extras.HostStop);
        Assert.Empty(restored.World.Heroes);
        Assert.Equal(bytes, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
        Assert.False(stop.Fits(world, neighbour.Id));
        Assert.False((stop with { Hero = neighbour.Id, Person = hero.Id }).Fits(world, neighbour.Id));
        Assert.False((stop with { Venue = "unknown" }).Fits(world, hero.Id));
        world.Advance([]);
        Assert.False(stop.Fits(world, hero.Id));
    }

    [Fact]
    public void ATableMealCanBeOfferedBeforeTheOpeningClaimAndServedAfterIt()
    {
        var world = Opening();
        var hero = world.People[world.CreatedHero];
        var table = world.People.Where(p => p.Region == hero.Region)
            .Select(p => new TableMeal(hero.Id, p.Id, hero.Region, world.Day, false))
            .First(t => world.TableMealObstacle(t) == null);
        Assert.Empty(world.Heroes);
        world.Advance([new ClaimHeroCommand
        {
            Tick = 0, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id, Needs = true,
        }, Dinner(table, 0)]);
        Assert.True(world.SharedTableToday(hero.Id, table.Guest, hero.Region));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATableMealUsesOneDinnerAndOnlyRescuedRiceDrawsASecondBowl(bool rice)
    {
        var (world, offer) = Home(true);
        var hero = world.People[offer.Hero];
        var guest = Assert.IsType<Character>(world.GrainWatchLeader(offer.Town));
        guest.ChangeRelation(hero.Id, 80);
        var table = new TableMeal(hero.Id, guest.Id, offer.Town, world.Day, rice);
        var stock = world.CityAt(offer.Town)!.Stock;
        long before = stock.Sum();
        int purse = hero.Silver;
        var cart = world.RallyAt(offer.Town);
        Assert.Null(world.TableMealObstacle(table));
        world.Advance([Dinner(table, world.Tick)]);
        Assert.Equal(purse - CampaignWorld.DinnerPrice, hero.Silver);
        Assert.Equal(before - (rice ? 1000L : 0), stock.Sum());
        Assert.Equal(cart, world.RallyAt(offer.Town));
        Assert.True(world.SharedTableToday(hero.Id, guest.Id, offer.Town));
        Assert.Contains(world.SoulOf(guest.Id)!.Memories, memory => memory.Kind == MemoryKind.Met && memory.Other == hero.Id);

        var header = Header with { HeroId = hero.Id, Tick = world.Tick };
        var bytes = CampaignSaveFile.Write(header, new CampaignSaveExtras([], []), world);
        var restored = CampaignSaveFile.Restore(Content.Value, bytes);
        Assert.Equal(bytes, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
        Assert.Equal("served", restored.World.TableMealObstacle(table));
        Assert.True(restored.World.SharedTable(table));
        Assert.False(restored.World.SharedTable(table with { Day = table.Day + 1 }));
        Assert.False(restored.World.SharedTable(table with { Region = offer.To }));
        Assert.False(restored.World.SharedTable(table with { Guest = hero.Id }));
        restored.World.Advance([Dinner(table, restored.World.Tick)]);
        Assert.Equal(hero.Silver, restored.World.People[hero.Id].Silver);
        Assert.Equal(stock, restored.World.CityAt(offer.Town)!.Stock);
    }

    [Fact]
    public void ATableMealCanBeRefusedOrRunOutBetweenInvitationAndDinner()
    {
        var (world, offer) = Home(true);
        var hero = world.People[offer.Hero];
        var guest = Assert.IsType<Character>(world.GrainWatchLeader(offer.Town));
        var table = new TableMeal(hero.Id, guest.Id, offer.Town, world.Day, true);
        guest.ChangeRelation(hero.Id, -100 - guest.RelationWith(hero.Id));
        Assert.Equal("refused", world.TableMealObstacle(table));
        guest.ChangeRelation(hero.Id, 80 - guest.RelationWith(hero.Id));
        Assert.Null(world.TableMealObstacle(table));
        var dinner = Dinner(table, world.Tick);
        int purse = hero.Silver;
        var stock = world.CityAt(offer.Town)!.Stock;
        Array.Fill(stock, 999L);
        Assert.Equal("reserved", world.TableMealObstacle(table));
        world.Advance([dinner]);
        Assert.Equal(purse, hero.Silver);
        Assert.False(world.SharedTableToday(hero.Id, guest.Id, offer.Town));
        Assert.All(stock, amount => Assert.Equal(999L, amount));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATableMealWithAnUnnamedPorterIsBoundToTodaysRescuedCart(bool won)
    {
        var (world, offer) = Home(won);
        var hero = world.People[offer.Hero];
        var table = new TableMeal(hero.Id, -1, offer.Town, world.Day, true);
        var stop = new SavedHostStop(hero.Id, -1, offer.Town, world.Day, 1, 2, 2, "tavern");
        Assert.Equal(won, stop.Fits(world, hero.Id));
        Assert.False((stop with { Person = -2 }).Fits(world, hero.Id));
        Assert.False((stop with { Venue = "market" }).Fits(world, hero.Id));
        Assert.False((stop with { Day = world.Day - 1 }).Fits(world, hero.Id));
        Assert.False((stop with { X = -1 }).Fits(world, hero.Id));
        Assert.False((stop with { Region = offer.To }).Fits(world, hero.Id));
        Assert.Equal("away", world.TableMealObstacle(table with { Rice = false }));
        Assert.Equal("away", world.TableMealObstacle(table with { Guest = -2 }));
        Assert.Equal(won ? null : "reserved", world.TableMealObstacle(table));

        int silver = hero.Silver;
        var stock = world.CityAt(offer.Town)!.Stock;
        long before = stock.Sum();
        world.Advance([Dinner(table, world.Tick)]);
        Assert.Equal(silver - (won ? CampaignWorld.DinnerPrice : 0), hero.Silver);
        Assert.Equal(before - (won ? 1000L : 0), stock.Sum());
        Assert.Null(world.LifeOf(-1));
        Assert.DoesNotContain(world.SoulOf(hero.Id)!.Memories, m => m.Kind == MemoryKind.Met && m.Other == -1);
        var header = Header with { HeroId = hero.Id, Tick = world.Tick };
        var extras = new CampaignSaveExtras([], [])
        {
            HostStop = stop,
            RiceHandoff = new SavedRiceHandoff(hero.Id, offer.Town, offer.Day, -1, -1),
        };
        var bytes = CampaignSaveFile.Write(header, extras, world);
        var saved = CampaignSaveFile.Restore(Content.Value, bytes);
        Assert.Equal(won ? stop : null, saved.Extras.HostStop);
        var next = stop with { Venue = "market" };
        Assert.Equal(won, next.Fits(saved.World, hero.Id));
        Assert.False((stop with { Venue = null }).Fits(saved.World, hero.Id));
        Assert.Equal(won, saved.World.SharedTableToday(hero.Id, -1, offer.Town));
        Assert.Equal(won ? "served" : "reserved", saved.World.TableMealObstacle(table));
        Assert.Equal(bytes, CampaignSaveFile.Write(saved.Header, saved.Extras, saved.World));
        if (won) Assert.Equal(43, saved.Header.Version);

        var returned = next with { FirstBowl = new BowlHome(7, 4), SecondBowl = new BowlHome(3, 6) };
        var collected = CampaignSaveFile.Write(header, extras with { HostStop = returned }, world);
        var restored = CampaignSaveFile.Restore(Content.Value, collected);
        Assert.Equal(won ? 44 : saved.Header.Version, restored.Header.Version);
        Assert.Equal(won ? returned : null, restored.Extras.HostStop);
        Assert.Equal(saved.Extras.RiceHandoff, restored.Extras.RiceHandoff);
        Assert.Equal(collected, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
        if (!won) Assert.Equal(bytes, collected);
    }

    [Fact]
    public void OneBowlFromAnOrdinaryDinnerSurvivesWithoutChangingTheWorld()
    {
        var (world, offer) = Home(false);
        var guest = Assert.IsType<Character>(world.GrainWatchLeader(offer.Town));
        guest.ChangeRelation(offer.Hero, 80);
        var table = new TableMeal(offer.Hero, guest.Id, offer.Town, world.Day, false);
        var stop = new SavedHostStop(offer.Hero, guest.Id, offer.Town, world.Day, 1, 2, 2, "temple");
        var returned = stop with { FirstBowl = new BowlHome(4, 5) };
        byte[] Save(SavedHostStop? visit) => CampaignSaveFile.Write(Header with { HeroId = offer.Hero, Tick = world.Tick },
            new CampaignSaveExtras([], []) { HostStop = visit }, world);

        Assert.Equal(Save(stop), Save(returned));
        world.Advance([Dinner(table, world.Tick)]);
        Assert.True(world.SharedTable(table));
        var before = new StateHasher();
        world.WriteHash(before);
        var bytes = Save(returned);
        var restored = CampaignSaveFile.Restore(Content.Value, bytes);
        Assert.Equal(44, restored.Header.Version);
        Assert.Equal(returned, restored.Extras.HostStop);
        Assert.Null(restored.Extras.BowlRound);
        Assert.Equal(bytes, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
        var after = new StateHasher();
        restored.World.WriteHash(after);
        Assert.Equal(before.Finish(), after.Finish());
        Assert.Equal(world.People[offer.Hero].Silver, restored.World.People[offer.Hero].Silver);
        Assert.Equal(world.CityAt(offer.Town)!.Stock, restored.World.CityAt(offer.Town)!.Stock);

        var legacy = Save(stop);
        Assert.Equal(42, CampaignSaveFile.ReadHeader(legacy).Version);
        Assert.Equal(legacy, Save(stop with { SecondBowl = returned.FirstBowl }));
        Assert.Equal(legacy, Save(returned with { SecondBowl = returned.FirstBowl }));
        Assert.Equal(legacy, Save(returned with { FirstBowl = new BowlHome(-1, 5) }));
        Assert.Equal(legacy, Save(returned with { SecondBowl = new BowlHome(3, world.TownPlanOf(offer.Town).Height) }));
        Assert.Equal(Save(stop with { Venue = "tavern" }), Save(returned with { Venue = "tavern" }));
        Assert.Equal(Save(stop with { Venue = null }), Save(returned with { Venue = null }));
        Assert.Equal(Save(null), Save(returned with { Day = world.Day - 1 }));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BowlRoundKeepsTheSameHouseholdsWhenTheHeroMovesOn(bool beforeDawn)
    {
        var (world, offer) = Home(false);
        var first = new SavedBowlBearer(new(4, 5), 0, 2, new BowlHome(7, 8), true);
        var second = new SavedBowlBearer(new(3, 6), 16, 0, null, false);
        var round = new SavedBowlRound(offer.Hero, offer.Town, world.Day, ulong.MaxValue, first,
            beforeDawn ? second : null, beforeDawn);
        Assert.Equal(world.Day + (beforeDawn ? 0 : 1), round.ReturnDay);
        var header = Header with { HeroId = offer.Hero, Tick = world.Tick };
        var plain = new CampaignSaveExtras([], []);
        var before = CampaignSaveFile.Write(header, plain, world);
        var bytes = CampaignSaveFile.Write(header, plain with { BowlRound = round }, world);
        var restored = CampaignSaveFile.Restore(Content.Value, bytes);
        Assert.Equal(45, restored.Header.Version);
        Assert.Null(restored.Extras.HostStop);
        Assert.Equal(round, restored.Extras.BowlRound);
        Assert.Equal(bytes, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
        Assert.Equal(before, CampaignSaveFile.Write(header, plain, restored.World));

        world.People[offer.Hero].TravelTo = offer.To;
        Assert.True(round.Fits(world, offer.Hero));
        Assert.False(round.Fits(world, -1));
        Assert.False((round with { Day = world.Day + 1 }).Fits(world, offer.Hero));
        Assert.False((round with { Day = -1 }).Fits(world, offer.Hero));
    }

    [Fact]
    public void BowlRoundDiscardsBadCoordinatesOrDuplicatesWithoutLosingTheVisit()
    {
        var (world, offer) = Home(true);
        var header = Header with { HeroId = offer.Hero, Tick = world.Tick };
        var stop = new SavedHostStop(offer.Hero, -1, offer.Town, world.Day, 1, 2, 2, "tavern");
        var extras = new CampaignSaveExtras([], []) { HostStop = stop };
        var first = new SavedBowlBearer(new(4, 5), 7, 0, null, false);
        var second = new SavedBowlBearer(new(3, 6), 8, 0, null, false);
        var round = new SavedBowlRound(offer.Hero, offer.Town, world.Day, 1, first, second);
        var legacy = CampaignSaveFile.Write(header, extras, world);
        Assert.Equal(42, CampaignSaveFile.ReadHeader(legacy).Version);
        byte[] Save(SavedBowlBearer other) => CampaignSaveFile.Write(header,
            extras with { BowlRound = round with { Second = other } }, world);
        var restored = CampaignSaveFile.Restore(Content.Value, Save(second));
        Assert.Equal(stop, restored.Extras.HostStop);
        Assert.Equal(round, restored.Extras.BowlRound);
        Assert.Equal(legacy, Save(second with { Serial = first.Serial }));
        Assert.Equal(legacy, Save(second with { Home = first.Home }));
        Assert.Equal(legacy, Save(second with { Look = -1 }));
        Assert.Equal(legacy, Save(second with { Home = new(-1, 0) }));
        Assert.Equal(legacy, Save(second with { Work = new BowlHome(0, world.TownPlanOf(offer.Town).Height) }));
    }

    private static DineCommand Dinner(TableMeal table, int tick) => new()
    {
        Tick = tick, PlayerId = CampaignWorld.HeroPlayerId(table.Hero), Sequence = 2, Table = table,
    };

    private static CampaignWorld Opening()
    {
        var setup = CampaignSaveFile.SetupFor(Content.Value, Header).WithHero(new HeroSetup
        {
            GivenName = "다온", FamilyName = "솔내", Abilities = [55, 50, 45, 55, 45],
            Culture = ContentId.Parse(Header.Right), Origin = ContentId.Parse("core:region/bukgwan"),
        });
        return CampaignWorld.Create(setup);
    }

    private static (CampaignWorld World, RallyOffer Offer) Home(bool won)
    {
        var world = Opening();
        var hero = world.CharacterById(world.CreatedHero)!;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance([new ClaimHeroCommand
        {
            Tick = 0, PlayerId = player, Sequence = 0, CharacterId = hero.Id, Needs = true,
        }]);
        var offer = Assert.IsType<RallyOffer>(world.QuoteRally(hero));
        Assert.Null(world.GrainWatchLeader(offer.Town));
        world.Advance([new ResolveRallyCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 1, Offer = offer, Won = won, Losses = 4,
        }]);
        return (world, offer);
    }
}
