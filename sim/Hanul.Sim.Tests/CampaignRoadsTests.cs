using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// The tides, the folk of the road and what their feet make of the ways: the sea in and out twice a day and swinging
/// with the moon, shore paths quick at the ebb and shellfish only while the sea is out; peddlers and caravans carrying
/// goods between markets; bandit camps barring the hero's road; worn ways hardening into highways and fading again.
/// </summary>
public sealed class CampaignRoadsTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void TheSeaComesInAndGoesOutTwiceADayAndSwingsWithTheMoon()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 3, Hanmoe, Cheonwon));
        int turns = 0;
        bool low = world.IsLowTide(0);
        for (int t = 0; t < CampaignWorld.TicksPerDay; t += CampaignWorld.TicksPerHour / 6)
        {
            bool now = world.IsLowTide(t);
            if (now && !low)
            {
                turns++;
            }

            low = now;
        }

        Assert.InRange(turns, 1, 2);
        int spring = Enumerable.Range(0, CampaignWorld.SpringTideDays).Max(world.TideSwing);
        int neap = Enumerable.Range(0, CampaignWorld.SpringTideDays).Min(world.TideSwing);
        Assert.True(spring - neap >= 250, "springs swing far wider than neaps");
        Assert.Contains(Enumerable.Range(0, CampaignWorld.SpringTideDays), world.IsSpringTide);
        Assert.True(world.TideAllows("low", world.NextTide(0, low: true)));
        Assert.False(world.TideAllows("low", world.NextTide(0, low: false)));
    }

    [Fact]
    public void ABlockedRiderCanForecastTheNightSneakChanceWithoutRollingIt()
    {
        (Simulation<CampaignWorld> sim, Character hero, int sequence) = Hero(7);
        CampaignWorld world = sim.World;
        int index = Enumerable.Range(0, world.Ways.Count).First(i =>
            world.Ways[i].A == hero.Region || world.Ways[i].B == hero.Region);
        while (world.HourOfDay < 18)
        {
            sim.Advance();
        }
        Way way = world.Ways[index];
        way.Camp = 6;
        Assert.Null(world.ForecastBanditDusk(hero, index));
        Submit(sim, new TravelCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id),
            Sequence = sequence, Region = way.Other(hero.Region) });
        Wayfarer rider = world.WayfarerOf(hero.Id)!;
        rider.CampAt = world.Tick;
        sim.Advance();
        Assert.True(rider.Held);

        int now = world.BanditOdds(hero, index, sneak: true);
        ulong before = Hash(world);
        var dusk = Assert.IsType<(int OpensAt, int Odds)>(world.ForecastBanditDusk(hero, index));
        Assert.Equal(20 * CampaignWorld.TicksPerHour, dusk.OpensAt);
        Assert.InRange(dusk.Odds - now, 0, 15);
        Assert.Equal(before, Hash(world));
        while (world.Tick < dusk.OpensAt)
        {
            sim.Advance();
        }
        Assert.True(world.IsNight);
        Assert.True(rider.Held && rider.Halted);
        Assert.Equal(dusk.Odds, world.BanditOdds(hero, index, sneak: true));
        Assert.Null(world.ForecastBanditDusk(hero, index));
    }

    [Fact]
    public void AShorePathIsQuickAtTheEbbAndShellfishWaitForTheSeaToGoOut()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int _) = Hero(4, ContentId.Parse("core:scenario/five_continents"));
        CampaignWorld world = simulation.World;
        int w = Enumerable.Range(0, world.Ways.Count).FirstOrDefault(i => world.WildOf(world.Ways[i]).Tidal, -1);
        Assert.True(w >= 0, "the five continents have a shore path");
        Way way = world.Ways[w];
        WildDef kind = world.WildOf(way);
        int clams = kind.Gathers.ToList().FindIndex(g => g.Tide == "low");
        Assert.True(clams >= 0);
        hero.Region = way.A;
        way.Bounty = 1000;

        int high = world.NextTide(world.Tick, low: false);
        while (world.Tick < high)
        {
            simulation.Step();
        }

        Assert.Equal(CampaignWorld.FloodPace, world.TidePace(way, world.Tick));
        int floodRide = world.RideTicks(way.A, way.B);
        Assert.Equal("tide", world.GatherObstacle(hero, w, clams));
        ulong starting = Hash(world);
        TidalDeparture forecast = Assert.IsType<TidalDeparture>(world.ForecastTidalDeparture(hero, way.B));
        Assert.Equal(world.RideTicks(hero, way.A, way.B), forecast.NowTicks);
        Assert.False(forecast.FloodNow);
        Assert.Equal(starting, Hash(world));

        int ebb = world.Tick + forecast.EbbWaitTicks;
        Assert.False(world.IsLowTide(ebb - 1));
        Assert.True(world.IsLowTide(ebb));
        while (world.Tick < ebb)
        {
            simulation.Step();
        }

        Assert.Equal(CampaignWorld.EbbPace, world.TidePace(way, world.Tick));
        Assert.True(world.RideTicks(way.A, way.B) < floodRide, "the bared flats are quicker than the cliff path");
        Assert.Equal(world.RideTicks(hero, way.A, way.B), forecast.EbbRideTicks);
        Assert.Equal(world.FloodOvertakes(way, ebb, ebb + forecast.EbbRideTicks), forecast.FloodAtEbb);
        Assert.Null(world.GatherObstacle(hero, w, clams));
    }

    [Fact]
    public void FolkSetOutOnTheWaysAndMerchantsCarryGoodsFromCheapMarketsToDearOnes()
    {
        (Simulation<CampaignWorld> simulation, Character _, int _) = Hero(5);
        CampaignWorld world = simulation.World;
        var seen = new HashSet<int>();
        bool carried = false;
        for (int day = 0; day < 12; day++)
        {
            StepDays(simulation, 1);
            foreach (Passer p in world.Passers)
            {
                seen.Add(p.Id);
                Assert.True(p.Arrive > p.Start);
                Assert.Equal(world.Ways[p.Way].Other(p.From), p.To);
                if (p.Goods >= 0 && world.PasserKindOf(p).Role is "peddler" or "caravan")
                {
                    carried = true;
                    City from = world.CityAt(p.From)!;
                    City to = world.CityAt(p.To)!;
                    Assert.True(world.PriceOf(to, p.Goods) > world.PriceOf(from, p.Goods) || p.Units < world.PasserKindOf(p).Units);
                }
            }
        }

        Assert.True(seen.Count >= 10, $"folk walk the roads ({seen.Count})");
        Assert.True(carried, "some merchant carries goods");
        Assert.True(world.Passers.Count <= CampaignWorld.MaxPassers);
    }

    [Fact]
    public void AWayWornHardForLongHardensIntoAHighwayAndFadesWhenLeftAlone()
    {
        (Simulation<CampaignWorld> simulation, Character _, int _) = Hero(6);
        CampaignWorld world = simulation.World;
        int w = Enumerable.Range(0, world.Ways.Count).First(i => !world.IsRoad(world.Ways[i].A, world.Ways[i].B));
        Way way = world.Ways[w];
        int before = world.WayPace(way);
        for (int day = 0; day < CampaignWorld.HighwayDays + 2 && !way.Paved; day++)
        {
            way.Worn = 1000;
            StepDays(simulation, 1);
        }

        Assert.True(way.Paved, "forty days of hard wear lay a highway");
        way.Worn = 1000;
        Assert.True(world.WayPace(way) < before);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.HighwayLaid && e.Value == w);

        for (int day = 0; day < CampaignWorld.HighwayFadeDays + 2 && way.Paved; day++)
        {
            way.Worn = 0;
            StepDays(simulation, 1);
        }

        Assert.False(way.Paved);
        Assert.True(way.OldRoad);
    }

    [Fact]
    public void BanditsBarTheRoadHalfwayUntilTheHeroPaysTheirToll()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(7);
        CampaignWorld world = simulation.World;
        int to = world.LinksOf(hero.Region).First(n => world.WayBetween(hero.Region, n) >= 0);
        int w = world.WayBetween(hero.Region, to);
        world.Ways[w].Camp = 6;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        Submit(simulation, new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Region = to });
        Wayfarer wayfarer = world.WayfarerOf(hero.Id)!;
        Assert.True(wayfarer.CampAt > world.Tick);
        while (!wayfarer.Held && hero.TravelTo >= 0)
        {
            simulation.Step();
        }

        Assert.True(wayfarer.Held, "the bandits bar the road");
        Assert.True(world.IsHalted(hero));
        Submit(simulation, new HaltOnWayCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Halt = false });
        Assert.True(wayfarer.Held, "they will not let the hero walk on unanswered");
        int due = hero.ArriveTick;
        StepDays(simulation, 1);
        Assert.Equal(to, hero.TravelTo);
        Assert.True(hero.ArriveTick > due);

        int silver = hero.Silver;
        int toll = world.BanditToll(w);
        Assert.Null(world.BanditObstacle(hero, w, BanditAnswer.Pay));
        Submit(simulation, new FaceBanditsCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Way = w, Answer = BanditAnswer.Pay });
        Assert.False(wayfarer.Held);
        Assert.Equal(silver - toll, hero.Silver);
        Assert.Equal(toll, world.Ways[w].Loot);
        while (hero.TravelTo >= 0)
        {
            simulation.Step();
        }

        Assert.Equal(to, hero.Region);
    }

    [Fact]
    public void AHeroWhoBreaksACampTakesItsLootAndOneWhoLosesIsRobbed()
    {
        bool broke = false;
        bool beaten = false;
        for (ulong seed = 20; seed < 32 && !(broke && beaten); seed++)
        {
            (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(seed);
            CampaignWorld world = simulation.World;
            int w = world.LinksOf(hero.Region).Select(n => world.WayBetween(hero.Region, n)).First(x => x >= 0);
            Way way = world.Ways[w];
            way.Camp = 5;
            way.Loot = 40;
            hero.Set(Ability.Valour, seed % 2 == 0 ? 100 : 10);
            int silver = hero.Silver;
            Assert.Equal("held", world.BanditObstacle(hero, w, BanditAnswer.Pay));
            Assert.Null(world.BanditObstacle(hero, w, BanditAnswer.Fight));
            Submit(simulation, new FaceBanditsCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence, Way = w, Answer = BanditAnswer.Fight });
            if (way.Camp == 0)
            {
                broke = true;
                Assert.Equal(silver + 40 + (5 * 8), hero.Silver);
                Assert.Equal(1, world.WayfarerOf(hero.Id)!.Camps);
            }
            else
            {
                beaten = true;
                Assert.Equal(silver - (silver / 3), hero.Silver);
                Assert.Equal(0, world.WayfarerOf(hero.Id)!.Carried);
            }
        }

        Assert.True(broke && beaten, "a strong hero breaks camps and a weak one is robbed");
    }

    [Fact]
    public void TheHeroHearsTheNewsAndTradesWithFolkWalkingTheSameWay()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(8);
        CampaignWorld world = simulation.World;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        Passer met = ReachNewsPasser(simulation, hero, sequence++);
        foreach (Way way in world.Ways)
        {
            way.Camp = 0;
        }

        Submit(simulation, new MeetPasserCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Passer = met.Id, Act = PasserAct.News });
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.PasserNews && e.CharacterA == hero.Id && e.CharacterB == met.Id);
        Assert.DoesNotContain(world.ExplorerOf(hero.Id)!.Journal, entry => entry.Kind == JournalKind.BanditReport);
        while (world.IsBusy(hero))
        {
            simulation.Step();
        }

        Assert.Equal("done", world.PasserObstacle(hero, met.Id, PasserAct.News));
    }

    [Fact]
    public void AHeardBanditReportKeepsTheExactWayAndDayInTheHerosSavedJournal()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(8);
        CampaignWorld world = simulation.World;
        Character other = world.People.First(person => person.Id != hero.Id && person.IsAlive
            && person.Post == CharacterPost.Drifter && person.IsAdultAt(world.Day, world.DaysPerYear));
        Submit(simulation, new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(other.Id), Sequence = 0, CharacterId = other.Id,
        });
        Passer passer = ReachNewsPasser(simulation, hero, sequence++);
        int danger = world.LinksOf(passer.From).Select(to => world.WayBetween(passer.From, to)).First(way => way >= 0 && way != passer.Way);
        foreach (Way way in world.Ways)
        {
            way.Camp = 0;
        }

        world.Ways[danger].Camp = 1;
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        int farEnd = world.Ways[danger].Other(passer.From);
        explorer.Regions[farEnd] = RegionKnowledge.Unknown;
        Assert.DoesNotContain(explorer.Journal, entry => entry.Kind == JournalKind.BanditReport);

        int reportDay = world.Day;
        Submit(simulation, new MeetPasserCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id),
            Sequence = sequence, Passer = passer.Id, Act = PasserAct.News,
        });
        CampaignEvent heard = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.PasserNews
            && e.CharacterA == hero.Id && e.CharacterB == passer.Id);
        JournalEntry report = Assert.Single(explorer.Journal, entry => entry.Kind == JournalKind.BanditReport);
        Assert.Equal(0, heard.Amount);
        Assert.Equal(danger, heard.Value);
        Assert.Equal(new JournalEntry(reportDay, JournalKind.BanditReport, heard.Region, -1, danger), report);
        Assert.Equal(RegionKnowledge.Unknown, explorer.Regions[farEnd]);
        Assert.DoesNotContain(world.ExplorerOf(other.Id)!.Journal, entry => entry.Kind == JournalKind.BanditReport);

        world.Ways[danger].Camp = 0;
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld loaded = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 8, Hanmoe, Cheonwon));
        loaded.Load(new SimReader(writer.ToArray()));
        Assert.Equal(Hash(world), Hash(loaded));
        Assert.Equal(0, loaded.Ways[danger].Camp);
        Assert.Contains(report, loaded.ExplorerOf(hero.Id)!.Journal);
        Assert.DoesNotContain(loaded.ExplorerOf(other.Id)!.Journal, entry => entry.Kind == JournalKind.BanditReport);
    }

    [Fact]
    public void ACaravanCanPackItsLastFoodUnitAsARealTravelRation()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(48);
        CampaignWorld world = simulation.World;
        int from = hero.Region;
        int to = world.LinksOf(from).First(r => !world.IsSea(r));
        int way = world.WayBetween(from, to);
        int kind = Enumerable.Range(0, world.PasserList.Count).First(i => world.PasserList[i].Offers.Contains("trade"));
        int food = Enumerable.Range(0, world.CommodityList.Count).First(i => world.CommodityList[i].Kind == CommodityKind.Food);
        int nonFood = Enumerable.Range(0, world.CommodityList.Count).First(i => world.CommodityList[i].Kind != CommodityKind.Food);
        var merchant = new Passer(0, kind, way, from, to)
        {
            Start = world.Tick,
            Arrive = world.Tick + CampaignWorld.TicksPerHour * 12,
            Goods = nonFood,
            Units = 1,
            Silver = 20,
        };
        Assert.IsAssignableFrom<IList<Passer>>(world.Passers).Add(merchant);
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        hero.Silver = 0;
        Submit(simulation, new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Region = to });
        Assert.Equal("goods", world.PasserObstacle(hero, merchant.Id, PasserAct.Provisions));
        merchant.Goods = food;
        Assert.Equal("silver", world.PasserObstacle(hero, merchant.Id, PasserAct.Provisions));
        BuyRation();
        Assert.Equal(1, merchant.Units);

        hero.Silver = 100;
        int price = world.RoadPrice(merchant);
        int rationCount = world.DailyOf(hero.Id)?.Rations ?? 0;
        int cargo = world.WayfarerOf(hero.Id)?.Carried ?? 0;
        Assert.Null(world.PasserObstacle(hero, merchant.Id, PasserAct.Provisions));
        BuyRation();
        Assert.Equal(rationCount + 1, world.DailyOf(hero.Id)?.Rations);
        Assert.Equal(100 - price, hero.Silver);
        Assert.Equal(20 + price, merchant.Silver);
        Assert.Equal(0, merchant.Units);
        Assert.Equal(cargo, world.WayfarerOf(hero.Id)?.Carried ?? 0);
        Assert.Equal("goods", world.PasserObstacle(hero, merchant.Id, PasserAct.Provisions));
        BuyRation();
        Assert.Equal(100 - price, hero.Silver);
        Assert.Equal(rationCount + 1, world.DailyOf(hero.Id)?.Rations);

        merchant.Units = 1;
        world.DailyOf(hero.Id)!.Rations = CampaignWorld.MaxRations;
        Assert.Equal("rations_full", world.PasserObstacle(hero, merchant.Id, PasserAct.Provisions));
        BuyRation();
        Assert.Equal(1, merchant.Units);
        Assert.Equal(100 - price, hero.Silver);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.PasserMet && e.Amount == (int)PasserAct.Provisions);

        void BuyRation() => Submit(simulation, new MeetPasserCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = sequence++, Passer = merchant.Id, Act = PasserAct.Provisions,
        });
    }

    [Fact]
    public void ACourtGatesItsRoadAndTravellersAndStrangersPayIntoItsTreasury()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(5);
        CampaignWorld world = simulation.World;
        int w = Enumerable.Range(0, world.Ways.Count).First(i => world.Gateable(world.Ways[i]) && world.Regions[world.Ways[i].A].Owner >= 0);
        Way way = world.Ways[w];
        int court = world.Regions[way.A].Owner;
        Assert.Equal("rate", world.TollObstacle(court, w, CampaignWorld.MaxToll + 1));
        int stranger = Enumerable.Range(0, world.Factions.Count).First(f => world.Regions[way.A].Owner != f && world.Regions[way.B].Owner != f);
        Assert.Equal("hold", world.TollObstacle(stranger, w, 1));
        for (int i = 0; i < world.Ways.Count; i++)
        {
            if (world.TollObstacle(court, i, 2) is null)
            {
                Submit(simulation, new SetTollCommand { Tick = world.Tick, PlayerId = court, Sequence = i, Way = i, Rate = 2 });
            }
        }

        Assert.Equal(2, way.Toll);
        Assert.Equal(court, way.TollBy);

        hero.Region = way.A;
        int treasury = world.Factions[court].Silver;
        int silver = hero.Silver;
        Assert.Equal(6, world.HeroToll(hero, w));
        Submit(simulation, new TravelCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Region = way.B });
        Assert.Equal(silver - 6, hero.Silver);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.TollPaid && e.CharacterA == hero.Id && e.Amount == 6);
        Assert.True(world.Factions[court].Silver >= treasury + 6);

        StepDays(simulation, 20);
        int taken = world.Ways.Where(x => x.TollBy == court).Sum(x => x.TollTaken);
        Assert.True(taken > 6, "travellers paid at the gates too");
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.BanditsCamped && world.Ways[e.Value].Toll > 0);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(12, 0)]
    [InlineData(12, CampaignWorld.MaxRations)]
    public void DepartureQuoteMatchesActualPackingAndGatePayments(int silver, int rations)
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(5);
        CampaignWorld world = simulation.World;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        Submit(simulation, new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, CharacterId = hero.Id, Needs = true });
        DailyRecord daily = world.DailyOf(hero.Id)!;
        daily.Rations = rations;
        Way way = world.Ways.First(w => world.Gateable(w) && world.Regions[w.A].Owner >= 0);
        hero.Region = way.A;
        hero.Silver = silver;
        way.Toll = 3;
        way.TollBy = world.Regions[way.A].Owner;

        ulong before = Hash(world);
        RoadDepartureQuote quote = Assert.IsType<RoadDepartureQuote>(world.QuoteRoadDeparture(hero, way.B));
        Assert.Null(world.QuoteRoadDeparture(hero, hero.Region));
        Assert.Equal(before, Hash(world));
        Assert.Equal(Math.Min(9, silver - quote.RationSilver), quote.GateSilver);
        Assert.Equal(quote.Rations * CampaignWorld.MealPrice, quote.RationSilver);
        Assert.Equal(rations < CampaignWorld.MaxRations, quote.Rations > 0);

        int depart = world.Tick;
        Submit(simulation, new TravelCommand { Tick = depart, PlayerId = player, Sequence = sequence++, Region = way.B });
        Assert.Equal(way.B, hero.TravelTo);
        Assert.Equal(depart + quote.TravelTicks, hero.ArriveTick);
        Assert.Equal(rations + quote.Rations, daily.Rations);
        Assert.Equal(silver - quote.RationSilver - quote.GateSilver, hero.Silver);
        Assert.Equal(quote.GateSilver, way.TollTaken);
    }

    [Fact]
    public void AGateIsGoneOnceItsCourtHoldsNeitherEnd()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(6);
        CampaignWorld world = simulation.World;
        int w = Enumerable.Range(0, world.Ways.Count).First(i => world.Gateable(world.Ways[i]) && world.Regions[world.Ways[i].A].Owner >= 0);
        Way way = world.Ways[w];
        int court = world.Regions[way.A].Owner;
        Submit(simulation, new SetTollCommand { Tick = world.Tick, PlayerId = court, Sequence = 0, Way = w, Rate = 1 });
        Assert.Equal(1, way.Toll);
        int other = Enumerable.Range(0, world.Factions.Count).First(f => f != court);
        // A court keeping either end may still collect; losing both ends must stop collection immediately,
        // not just when the daily road update removes the old gate record.
        world.Regions[way.B].Owner = court;
        world.Regions[way.A].Owner = other;
        Assert.Equal(3, world.HeroToll(hero, w));
        Assert.Equal(CampaignWorld.CargoTollPerRate, world.CargoTollPermille(way));
        Assert.Equal("gate", world.TollObstacle(other, w, 1));
        world.Regions[way.B].Owner = other;
        Assert.Equal(1, way.Toll);
        Assert.Equal(0, world.HeroToll(hero, w));
        Assert.Equal(0, world.CargoTollPermille(way));
        Assert.Null(world.TollObstacle(other, w, 1));
        hero.Region = way.A;
        int taken = way.TollTaken;
        Submit(simulation, new TravelCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Region = way.B });
        Assert.Equal(way.B, hero.TravelTo);
        Assert.Equal(taken, way.TollTaken);
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.TollPaid && e.CharacterA == hero.Id);
        StepDays(simulation, 1);
        Assert.Equal((other, other), (world.Regions[way.A].Owner, world.Regions[way.B].Owner));
        Assert.Equal(0, way.Toll);
        Assert.Equal(-1, way.TollBy);
    }

    [Fact]
    public void ABoldDrifterAtTheWaysEndTakesUpTheRewardAndBreaksTheCamp()
    {
        bool hunted = false;
        for (ulong seed = 40; seed < 46 && !hunted; seed++)
        {
            (Simulation<CampaignWorld> simulation, Character hero, int _) = Hero(seed);
            CampaignWorld world = simulation.World;
            int w = Enumerable.Range(0, world.Ways.Count).First(i => world.Regions[world.Ways[i].A].Owner >= 0);
            Way way = world.Ways[w];
            int court = world.Regions[way.A].Owner;
            way.Camp = 3;
            way.Loot = 20;
            way.LastRobbed = world.Day + 60;
            world.Factions[court].Silver += 100;
            int treasury = world.Factions[court].Silver;
            Assert.Equal("silver", world.RewardObstacle(court, w, CampaignWorld.MinReward - 1));
            Submit(simulation, new PostRewardCommand { Tick = world.Tick, PlayerId = court, Sequence = 0, Way = w, Silver = 30 });
            Assert.Equal(30, way.Reward);
            Assert.Equal(treasury - 30, world.Factions[court].Silver);
            Character bold = world.People.First(p => p.IsAlive && p.Id != hero.Id && p.Post == CharacterPost.Drifter && p.IsAdultAt(world.Day, world.DaysPerYear));
            bold.Region = way.A;
            bold.Set(Ability.Valour, 100);
            for (int day = 0; day < 40 && way.Camp > 0; day++)
            {
                bold.Region = way.A;
                bold.TravelTo = -1;
                StepDays(simulation, 1);
            }

            CampaignEvent? done = world.Events.LastOrDefault(e => e.Kind == CampaignEventKind.BanditsHunted && e.Value == w);
            if (done is { } e)
            {
                hunted = true;
                Assert.True(e.Amount >= 30 + 20);
                Assert.Equal(0, way.Reward);
                Assert.Equal(0, way.Camp);
            }
        }

        Assert.True(hunted, "someone took up the reward");
    }

    [Fact]
    public void TheHeroWhoBreaksACampAlsoTakesItsReward()
    {
        for (ulong seed = 20; seed < 40; seed++)
        {
            (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(seed);
            CampaignWorld world = simulation.World;
            int w = world.LinksOf(hero.Region).Select(n => world.WayBetween(hero.Region, n)).First(x => x >= 0);
            Way way = world.Ways[w];
            way.Camp = 3;
            way.Loot = 10;
            way.Reward = 25;
            way.RewardBy = 0;
            hero.Set(Ability.Valour, 100);
            int silver = hero.Silver;
            Submit(simulation, new FaceBanditsCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence, Way = w, Answer = BanditAnswer.Fight });
            if (way.Camp == 0)
            {
                Assert.Equal(silver + 10 + (3 * 8) + 25, hero.Silver);
                Assert.Equal(0, way.Reward);
                return;
            }
        }

        Assert.Fail("a strong hero should break a small camp");
    }

    [Fact]
    public void CourtsGateTheirRoadsAndPutRewardsOnCampsOnTheirOwn()
    {
        (Simulation<CampaignWorld> simulation, Character _, int _) = Hero(9);
        CampaignWorld world = simulation.World;
        int w = Enumerable.Range(0, world.Ways.Count).First(i => world.Regions[world.Ways[i].A].Owner == 0 && !world.Gateable(world.Ways[i]));
        world.Ways[w].Camp = 4;
        world.Ways[w].LastRobbed = world.Day + 60;
        world.Factions[0].Silver += 200;
        var ai = new CampaignAi(0, 0);
        for (int i = 0; i < CampaignWorld.TicksPerDay * 8; i++)
        {
            foreach (SimCommand command in ai.Think(world))
            {
                simulation.Submit(command);
            }

            simulation.Step();
        }

        Assert.Contains(world.Ways, x => x.TollBy == 0 && x.Toll > 0);
        Assert.True(world.Ways[w].Reward > 0 || world.Ways[w].Camp == 0);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.RewardPosted && e.Value == w);
    }

    [Fact]
    public void TheRoadsRoundTripThroughSaveAndLoadAndRunOnTheSame()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(13);
        CampaignWorld world = simulation.World;
        int to = world.LinksOf(hero.Region).First(n => world.WayBetween(hero.Region, n) >= 0);
        Way camp = world.Ways[world.WayBetween(hero.Region, to)];
        camp.Camp = 4;
        camp.Toll = 2;
        camp.TollBy = 0;
        camp.TollTaken = 9;
        camp.Reward = 15;
        camp.RewardBy = 0;
        Submit(simulation, new TravelCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Region = to });
        StepDays(simulation, 4);
        Assert.NotEmpty(world.Passers);
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 13, Hanmoe, Cheonwon));
        copy.Load(new SimReader(writer.ToArray()));
        Assert.Equal(Hash(world), Hash(copy));
        Assert.Equal(world.Passers.Select(p => (p.Id, p.Arrive, p.Goods)), copy.Passers.Select(p => (p.Id, p.Arrive, p.Goods)));
        var twin = new Simulation<CampaignWorld>(copy);
        for (int i = 0; i < CampaignWorld.TicksPerDay * 3; i++)
        {
            simulation.Step();
            twin.Step();
        }

        Assert.Equal(Hash(world), Hash(copy));
    }

    private static Passer ReachNewsPasser(Simulation<CampaignWorld> simulation, Character hero, int sequence)
    {
        CampaignWorld world = simulation.World;
        Passer? passer = null;
        for (int day = 0; day < 20 && passer is null; day++)
        {
            StepDays(simulation, 1);
            passer = world.Passers.FirstOrDefault(p => world.PasserKindOf(p).Offers.Contains("news")
                && p.Start > world.Tick + CampaignWorld.TicksPerHour
                && p.Arrive - p.Start > CampaignWorld.TicksPerHour * 4);
        }

        Assert.NotNull(passer);
        hero.Region = passer.From;
        while (world.Tick < passer.Start + 1)
        {
            simulation.Step();
        }

        Submit(simulation, new TravelCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence, Region = passer.To,
        });
        Assert.Null(world.PasserObstacle(hero, passer.Id, PasserAct.News));
        return passer;
    }

    [Fact]
    public void ARealTravelerRemembersAnExchangeOnTheSameRoadAfterSaveLoad()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(18);
        CampaignWorld world = simulation.World;
        int from = hero.Region;
        int to = world.LinksOf(from).First(n => !world.IsSea(n) && world.WayBetween(from, n) >= 0);
        Character traveler = world.People.First(p => p != hero && world.MayTravel(p));
        Submit(simulation, new TravelCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Region = to,
        });

        traveler.Region = to;
        traveler.TravelTo = -1;
        traveler.ArriveTick = -1;
        Assert.False(world.CanGreetRoadTraveler(hero, traveler));
        Greet();
        Assert.False(world.RemembersRoadGreeting(traveler.Id, hero.Id));

        traveler.TravelTo = from;
        traveler.ArriveTick = world.Tick + 4 * CampaignWorld.TicksPerHour;
        Assert.True(world.CanGreetRoadTraveler(hero, traveler));
        int heroSilver = hero.Silver;
        int travelerArrival = traveler.ArriveTick;
        Greet();
        Greet();
        Assert.Equal(heroSilver, hero.Silver);
        Assert.Equal(travelerArrival, traveler.ArriveTick);
        Assert.Single(world.SoulOf(hero.Id)!.Memories, m => m.Kind == MemoryKind.RoadGreeting);
        Assert.Single(world.SoulOf(traveler.Id)!.Memories, m => m.Kind == MemoryKind.RoadGreeting);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 18, Hanmoe, Cheonwon));
        copy.Load(new SimReader(writer.ToArray()));
        Assert.Equal(Hash(world), Hash(copy));
        Assert.True(copy.RemembersRoadGreeting(traveler.Id, hero.Id));

        void Greet() => Submit(simulation, new GreetRoadTravelerCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Traveler = traveler.Id,
        });
    }

    private static (Simulation<CampaignWorld> Simulation, Character Hero, int Sequence) Hero(ulong seed, ContentId? scenario = null)
    {
        CampaignSetup setup = scenario is { } id ? CampaignSetup.FromScenario(Content.Value, id, seed) : CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && !world.IsSea(p.Region)
            && world.CityAt(p.Region) is not null && p.IsAdultAt(world.Day, world.DaysPerYear));
        hero.Silver = 300;
        int sequence = 0;
        Submit(simulation, new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, CharacterId = hero.Id });
        return (simulation, hero, sequence);
    }

    private static void StepDays(Simulation<CampaignWorld> simulation, int days)
    {
        for (int i = 0; i < CampaignWorld.TicksPerDay * days; i++)
        {
            simulation.Step();
        }
    }

    private static void Submit(Simulation<CampaignWorld> simulation, SimCommand command)
    {
        simulation.Submit(command);
        simulation.Step();
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
