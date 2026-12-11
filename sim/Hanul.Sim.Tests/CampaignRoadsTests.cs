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
        Assert.Equal(forecast.NowTicks, world.EstimateRoadLegTicks(hero, way.A, way.B, world.Tick));
        Assert.Equal(forecast.EbbRideTicks, world.EstimateRoadLegTicks(hero, way.A, way.B, world.Tick + forecast.EbbWaitTicks));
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
    public void AProjectedOrdinaryLegDoesNotKeepAnExpiredGuide()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int _) = Hero(4, ContentId.Parse("core:scenario/five_continents"));
        CampaignWorld world = simulation.World;
        Way way = world.Ways.First(w => !world.IsSea(w.A) && !world.IsSea(w.B)
            && !world.IsRoad(w.A, w.B) && !world.WildOf(w).Tidal
            && world.RideTicks(hero, w.A, w.B) > 2 * CampaignWorld.TicksPerHour);
        hero.Region = way.A;
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        explorer.GuideUntil = world.Day + 1;
        int expiry = explorer.GuideUntil * CampaignWorld.TicksPerDay;
        int guided = world.RideTicks(hero, way.A, way.B);
        ulong before = Hash(world);
        Assert.Equal(guided, world.EstimateRoadLegTicks(hero, way.A, way.B, world.Tick));
        int projected = Assert.IsType<int>(world.EstimateRoadLegTicks(hero, way.A, way.B, expiry));
        Assert.Equal(before, Hash(world));

        // Compare the projection against the same untouched world at the actual departure tick.
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, expiry);
        Assert.False(explorer.Guided(world.Day));
        Assert.Equal(world.RideTicks(hero, way.A, way.B), projected);
        Assert.True(projected > guided);
    }

    [Fact]
    public void TheCliffPathTakesLongerAvoidsTheFloodAndRemainsACliffDetourAfterReload()
    {
        ContentId scenario = ContentId.Parse("core:scenario/five_continents");
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(4, scenario);
        CampaignWorld world = simulation.World;
        Way way = world.Ways.First(w => world.WildOf(w).Tidal && !world.IsSea(w.A) && !world.IsSea(w.B));
        int index = world.WayBetween(way.A, way.B);
        int flood = world.WildOf(way).Hazards.ToList().FindIndex(hazard => hazard.Tide == "flood");
        Assert.True(flood >= 0);
        hero.Region = way.A;
        hero.Set(Ability.Wisdom, 0);
        way.Paved = false;
        way.Worn = 0;
        while (!world.IsLowTide(world.Tick))
        {
            simulation.Step();
        }

        int depart = world.Tick;
        ulong before = Hash(world);
        RoadDepartureQuote shore = Assert.IsType<RoadDepartureQuote>(world.QuoteRoadDeparture(hero, way.B));
        RoadDepartureQuote cliff = Assert.IsType<RoadDepartureQuote>(world.QuoteRoadDeparture(hero, way.B, cliffPath: true));
        Assert.True(cliff.TravelTicks > shore.TravelTicks);
        Assert.True(world.FloodOvertakes(way, depart, depart + shore.TravelTicks));
        Assert.Equal(before, Hash(world));
        Assert.Null(world.QuoteRoadDeparture(hero, way.A, cliffPath: true));
        Assert.Null(world.QuoteRoadDeparture(hero, world.LinksOf(way.A)
            .First(r => !world.WildOf(world.Ways[world.WayBetween(way.A, r)]).Tidal), cliffPath: true));

        CampaignSetup setup = CampaignSetup.FromScenario(Content.Value, scenario, 4);
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld other = CampaignWorld.Create(setup);
        other.Load(new SimReader(writer.ToArray()));
        Assert.Equal(before, Hash(other));
        var cross = new TravelCommand
        {
            Tick = depart, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence, Region = way.B,
        };
        other.Advance(new SimCommand[] { cross });
        Character shoreRider = other.CharacterById(hero.Id)!;
        Assert.False(other.IsFollowingCliffDetour(shoreRider));
        Assert.True(other.IsAfloat(shoreRider));
        var ongoingShore = new SimWriter();
        other.Save(ongoingShore);
        CampaignWorld resumedShore = CampaignWorld.Create(setup);
        resumedShore.Load(new SimReader(ongoingShore.WrittenMemory));
        Assert.True(resumedShore.IsAfloat(resumedShore.CharacterById(hero.Id)!));
        Assert.Contains(other.Events, e => e.Kind == CampaignEventKind.WildDanger && e.CharacterA == hero.Id
            && e.Value == index && e.Amount == flood);

        Submit(simulation, cross with { CliffPath = true });
        Assert.Equal(way.B, hero.TravelTo);
        Assert.True(world.IsFollowingCliffDetour(hero));
        Assert.False(world.IsAfloat(hero));
        Assert.True(hero.ArriveTick >= depart + cliff.TravelTicks, "the quote gives the base ride before other hazards");
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.WildDanger && e.CharacterA == hero.Id
            && e.Value == index && e.Amount == flood);
        Assert.Null(world.QuoteRoadDeparture(hero, way.B, cliffPath: true));

        var ongoing = new SimWriter();
        world.Save(ongoing);
        CampaignWorld resumed = CampaignWorld.Create(setup);
        resumed.Load(new SimReader(ongoing.ToArray()));
        Assert.Equal(Hash(world), Hash(resumed));
        Character restored = resumed.CharacterById(hero.Id)!;
        Assert.Equal(hero.ArriveTick, restored.ArriveTick);
        Assert.True(resumed.IsFollowingCliffDetour(restored));
        Assert.False(resumed.IsAfloat(restored));
        resumed.Advance([new HaltOnWayCommand { Tick = resumed.Tick, PlayerId = cross.PlayerId, Sequence = sequence + 1, Halt = true }]);
        Assert.Equal("cliff_detour", resumed.HuntObstacle(restored, index, 0));
        Assert.Equal("cliff_detour", resumed.GatherObstacle(restored, index, 0));

        resumed.Advance([new HaltOnWayCommand { Tick = resumed.Tick, PlayerId = cross.PlayerId, Sequence = sequence + 2, Halt = false }]);
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(resumed, restored.ArriveTick);
        resumed.Advance(Array.Empty<SimCommand>());
        Assert.False(resumed.IsFollowingCliffDetour(restored));
        Assert.True(Assert.Single(resumed.RecentRoadLegs(restored.Id)).CliffPath);
        var arrived = new SimWriter();
        resumed.Save(arrived);
        CampaignWorld archive = CampaignWorld.Create(setup);
        archive.Load(new SimReader(arrived.WrittenMemory));
        Assert.Equal(Hash(resumed), Hash(archive));
        Assert.True(Assert.Single(archive.RecentRoadLegs(restored.Id)).CliffPath);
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
    public void AcceptedCaravanEscortShowsTheGateAndSettlesOnTheLedgerOnlyOnce()
    {
        (Simulation<CampaignWorld> sim, Character hero, int sequence) = Hero(5);
        CampaignWorld world = sim.World;
        Passer? offered = null;
        for (int day = 0; day < 20 && offered is null; day++)
        {
            StepDays(sim, 1);
            offered = world.Passers.FirstOrDefault(p => p.Start > world.Tick
                && world.PasserKindOf(p).Offers.Contains("escort"));
        }
        Passer caravan = Assert.IsType<Passer>(offered);
        hero.Region = caravan.From;
        world.Ways[caravan.Way].Camp = 0;
        while (world.Tick <= caravan.Start)
        {
            sim.Step();
        }

        int player = CampaignWorld.HeroPlayerId(hero.Id);
        Submit(sim, new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Region = caravan.To });
        Assert.Null(world.PasserObstacle(hero, caravan.Id, PasserAct.Escort));
        Assert.Empty(world.ActiveRoadEscorts(hero));
        Submit(sim, new MeetPasserCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = sequence, Passer = caravan.Id, Act = PasserAct.Escort,
        });
        int pay = world.ForecastEscortPay(caravan);
        ulong before = Hash(world);
        RoadEscort travelling = Assert.Single(world.ActiveRoadEscorts(hero));
        Assert.Equal(new RoadEscort(caravan.Id, caravan.To, caravan.Arrive,
            (caravan.Arrive / CampaignWorld.TicksPerDay + 1) * CampaignWorld.TicksPerDay, pay, false), travelling);
        Assert.Equal(before, Hash(world));

        while (hero.TravelTo >= 0 && world.Tick < travelling.Settle)
        {
            world.Ways[caravan.Way].Camp = 0;
            sim.Step();
        }
        Assert.Equal(caravan.To, hero.Region);
        Assert.Equal(travelling with { AtDestination = true }, Assert.Single(world.ActiveRoadEscorts(hero)));
        // A bandit camp existed by the time the ledger closed. Escort credit survives entering the gate.
        world.Ways[caravan.Way].Camp = 6;
        while (world.Tick < travelling.Settle)
        {
            sim.Step();
        }
        Assert.Empty(world.ActiveRoadEscorts(hero));
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.EscortPaid && e.CharacterA == hero.Id
            && e.Region == caravan.To && e.Value == caravan.Id && e.Amount == pay);
        sim.Step();
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.EscortPaid && e.Value == caravan.Id);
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

        // Clicking the same destination again must not reset the encounter or resume the ride.
        int barredDue = hero.ArriveTick;
        Submit(simulation, new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Region = to });
        Assert.True(wayfarer.Held);
        Assert.True(world.IsHalted(hero));
        Assert.Equal(barredDue + 1, hero.ArriveTick);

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
    public void TurningBackFromBanditsTakesTravelTimeAndDoesNotCountAsCrossingTheRoad()
    {
        const ulong seed = 7;
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(seed);
        CampaignWorld world = simulation.World;
        int from = hero.Region;
        int to = world.LinksOf(from).First(n => world.WayBetween(from, n) >= 0 && !world.IsSea(n));
        int way = world.WayBetween(from, to);
        world.Ways[way].Camp = 6;
        world.Ways[way].Loot = 33;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        Assert.Null(world.BanditRetreatTicks(hero, way));
        Submit(simulation, new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Region = to });
        while (world.WayfarerOf(hero.Id) is { Held: false } && hero.TravelTo >= 0)
            simulation.Step();

        Assert.True(world.WayfarerOf(hero.Id)!.Held);
        int back = Assert.IsType<int>(world.BanditRetreatTicks(hero, way));
        int silver = hero.Silver;
        for (int i = 0; i < CampaignWorld.TicksPerHour; i++)
            simulation.Step();
        Assert.Equal(back, world.BanditRetreatTicks(hero, way));

        Submit(simulation, new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Region = from });
        Assert.Equal(to, hero.TravelTo);
        Assert.True(world.WayfarerOf(hero.Id)!.Held);

        int start = world.Tick;
        int progress = Assert.IsType<int>(world.RecordedRoadProgress(hero));
        Submit(simulation, new FaceBanditsCommand { Tick = start, PlayerId = player, Sequence = sequence++, Way = way, Answer = BanditAnswer.TurnBack });
        Assert.False(world.WayfarerOf(hero.Id)!.Held);
        Assert.Equal(from, hero.TravelTo);
        Assert.Equal(start + back, hero.ArriveTick);
        Assert.InRange(Assert.IsType<int>(world.RecordedRoadProgress(hero)), 1000 - progress - 2, 1000 - progress + 12);
        Assert.Equal(silver, hero.Silver);
        Assert.Equal(6, world.Ways[way].Camp);
        Assert.Equal(33, world.Ways[way].Loot);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.TurnedBackFromBandits && e.Region == from && e.Amount == back);
        Assert.Contains(world.ExplorerOf(hero.Id)!.Journal, entry => entry.Kind == JournalKind.BanditRetreat && entry.Value == way);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld resumed = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon));
        resumed.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(resumed));
        Character returning = resumed.CharacterById(hero.Id)!;
        Assert.Equal(world.RecordedRoadProgress(hero), resumed.RecordedRoadProgress(returning));
        Assert.Equal("travel", resumed.TravelObstacle(returning, to));
        Assert.Null(resumed.RecentBanditRetreat(returning));

        var twin = new Simulation<CampaignWorld>(resumed);
        while (hero.TravelTo >= 0)
        {
            simulation.Step();
            twin.Step();
        }
        Assert.Equal(from, hero.Region);
        Assert.Equal(from, returning.Region);
        Assert.Empty(world.RecentRoadLegs(hero.Id));
        Assert.Equal(way, resumed.RecentBanditRetreat(returning)?.Value);
        Assert.Equal(Hash(world), Hash(resumed));
    }

    [Theory]
    [InlineData(7UL, 6)]
    [InlineData(17UL, 0)]
    public void TurningBackOnAWarningPreservesTravelTimeAndIsNotFirsthandEvidence(ulong seed, int camp)
    {
        var (simulation, hero, sequence) = Hero(seed);
        CampaignWorld world = simulation.World;
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        int home = hero.Region;
        int destination = world.LinksOf(home).First(n => world.WayBetween(home, n) >= 0 && !world.IsSea(n));
        int way = world.WayBetween(home, destination);
        int reportDay = world.Day;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Ways[way].Camp = camp;
        Assert.Null(world.QuoteReportedRoadRetreat(hero));
        Submit(simulation, new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Region = destination });
        Assert.Null(world.QuoteReportedRoadRetreat(hero));

        explorer.AppendJournal(new JournalEntry(reportDay, JournalKind.BanditReport, home, -1, way));
        ReportedRoadRetreat offer = Assert.IsType<ReportedRoadRetreat>(world.QuoteReportedRoadRetreat(hero));
        SubmitRetreat(offer with { Departure = offer.Departure - 1 });
        Assert.Equal(destination, hero.TravelTo);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld resumed = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon));
        resumed.Load(new SimReader(writer.WrittenMemory));
        Character traveler = resumed.CharacterById(hero.Id)!;
        resumed.ExplorerOf(hero.Id)!.AppendJournal(new JournalEntry(reportDay, JournalKind.BanditClearanceHeard, home, -1, way));
        Assert.Null(resumed.QuoteReportedRoadRetreat(traveler));

        int start = world.Tick;
        int silver = hero.Silver;
        int progress = Assert.IsType<int>(world.RecordedRoadProgress(hero));
        offer = Assert.IsType<ReportedRoadRetreat>(world.QuoteReportedRoadRetreat(hero));
        SubmitRetreat(offer);
        Assert.Equal(home, hero.TravelTo);
        Assert.Equal(start + offer.ReturnTicks, hero.ArriveTick);
        Assert.InRange(Assert.IsType<int>(world.RecordedRoadProgress(hero)), 1000 - progress - 2, 1000 - progress + 150);
        Assert.Null(world.QuoteReportedRoadRetreat(hero));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.TurnedBackOnBanditReport && e.Region == home);

        writer = new SimWriter();
        world.Save(writer);
        resumed.Load(new SimReader(writer.WrittenMemory));
        traveler = resumed.CharacterById(hero.Id)!;
        Assert.Equal(Hash(world), Hash(resumed));
        var twin = new Simulation<CampaignWorld>(resumed);
        while (hero.TravelTo >= 0)
        {
            simulation.Step();
            twin.Step();
        }
        Assert.Equal(home, hero.Region);
        Assert.Equal(home, traveler.Region);
        Assert.Equal(silver, hero.Silver);
        Assert.Empty(world.RecentRoadLegs(hero.Id));
        Assert.Null(world.QuoteBanditComplaint(hero, way));
        Assert.Equal(JournalKind.BanditReportRetreat, world.RecentBanditRetreat(hero)?.Kind);
        Assert.DoesNotContain(explorer.Journal, e => e.Kind is JournalKind.BanditEncountered or JournalKind.BanditRetreat);
        Assert.Equal(reportDay, Assert.Single(explorer.Journal, e => e.IsBanditReport && e.Value == way).Day);
        Assert.Equal(Hash(world), Hash(resumed));

        void SubmitRetreat(ReportedRoadRetreat quote) =>
            Submit(simulation, new TurnBackOnRoadReportCommand
            {
                Tick = world.Tick, PlayerId = player, Sequence = sequence++, Way = quote.Way,
                Departure = quote.Departure, ReportDay = quote.ReportDay,
            });
    }

    [Theory]
    [InlineData(7UL, BanditAnswer.TurnBack)]
    [InlineData(17UL, BanditAnswer.Pay)]
    public void FirsthandBanditTestimonyCanFundAHuntFromEitherEndOfTheRoad(ulong seed, BanditAnswer answer)
    {
        var (simulation, hero, sequence) = Hero(seed);
        CampaignWorld world = simulation.World;
        int from = hero.Region;
        int to = world.LinksOf(from).First(region => world.WayBetween(from, region) >= 0
            && world.CityAt(region) is not null && world.Regions[region].Owner >= 0);
        int wayIndex = world.WayBetween(from, to);
        Way way = world.Ways[wayIndex];
        way.Camp = 3;
        way.LastRobbed = world.Day;
        world.ExplorerOf(hero.Id)!.AppendJournal(new JournalEntry(world.Day, JournalKind.BanditReport, from, -1, wayIndex));
        Assert.Null(world.QuoteBanditComplaint(hero, wayIndex));

        int player = CampaignWorld.HeroPlayerId(hero.Id);
        Submit(simulation, new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Region = to });
        while (world.WayfarerOf(hero.Id) is { Held: false } && hero.TravelTo >= 0)
            simulation.Step();

        Assert.True(world.WayfarerOf(hero.Id)!.Held);
        Assert.Contains(world.ExplorerOf(hero.Id)!.Journal, entry => entry.Kind == JournalKind.BanditEncountered && entry.Value == wayIndex);
        Assert.Null(world.QuoteBanditComplaint(hero, wayIndex));
        Submit(simulation, new FaceBanditsCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = sequence++, Way = wayIndex, Answer = answer,
        });
        while (hero.TravelTo >= 0)
            simulation.Step();

        int town = answer == BanditAnswer.Pay ? to : from;
        Assert.Equal(town, hero.Region);
        int court = world.Regions[town].Owner;
        Assert.True(court >= 0);
        world.Factions[court].Silver = 100;
        int trueGang = way.Gang;
        way.Gang++;
        Assert.Null(world.QuoteBanditComplaint(hero, wayIndex));
        way.Gang = trueGang;
        var offer = Assert.IsType<BanditComplaint>(world.QuoteBanditComplaint(hero, wayIndex));
        Assert.Equal(town, offer.Town);

        world.Factions[court].Silver = offer.Silver;
        Assert.Null(world.QuoteBanditComplaint(hero, wayIndex));
        world.Factions[court].Silver = 100;
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon));
        restored.Load(new SimReader(writer.WrittenMemory));
        Character copy = restored.CharacterById(hero.Id)!;
        Assert.Equal(offer, restored.QuoteBanditComplaint(copy, wayIndex));

        int purse = hero.Silver;
        var command = new SubmitBanditComplaintCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence, Complaint = offer };
        Submit(simulation, command with { Complaint = offer with { Silver = offer.Silver + 1 } });
        Assert.Equal(0, way.Reward);
        command = command with { Tick = world.Tick };
        Submit(simulation, command);
        Assert.Equal(offer.Silver, way.Reward);
        Assert.Equal(court, way.RewardBy);
        Assert.Equal(100 - offer.Silver, world.Factions[court].Silver);
        Assert.Equal(purse, hero.Silver);
        Assert.True(way.Camp > 0);

        // A save made before the complaint settles the same bounty when the command is replayed.
        restored.Advance([command with { Tick = restored.Tick }]);
        Assert.Equal(offer.Silver, restored.Ways[wayIndex].Reward);
        var receipt = Assert.Single(world.ExplorerOf(hero.Id)!.Journal, entry => entry.Kind == JournalKind.BanditComplaint);
        Assert.Equal((town, offer.Silver, wayIndex), (receipt.Region, receipt.Site, receipt.Value));
        Assert.Null(world.QuoteBanditComplaint(hero, wayIndex));
        way.Reward = 0;
        Assert.Null(world.QuoteBanditComplaint(hero, wayIndex));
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
                JournalEntry clearance = Assert.Single(world.ExplorerOf(hero.Id)!.Journal, entry => entry.Kind == JournalKind.BanditCampCleared);
                Assert.Equal(w, clearance.Value);
            }
            else
            {
                beaten = true;
                Assert.Equal(silver - (silver / 3), hero.Silver);
                Assert.Equal(0, world.WayfarerOf(hero.Id)!.Carried);
                Assert.DoesNotContain(world.ExplorerOf(hero.Id)?.Journal ?? new List<JournalEntry>(),
                    entry => entry.Kind == JournalKind.BanditCampCleared);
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

    [Theory]
    [InlineData("peddler", true, true)]
    [InlineData("caravan", true, true)]
    [InlineData("refugee", true, true)]
    [InlineData("hunter", true, false)]
    [InlineData("peddler", false, false)]
    public void MarketNewsComesFromTheTravellersOwnTownAndKeepsTheHeardStock(string role, bool shortageAtSource, bool reportExpected)
    {
        const ulong seed = 8;
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(seed);
        CampaignWorld world = simulation.World;
        int from = hero.Region;
        int to = world.LinksOf(from).First(r => world.HasTown(r) && !world.IsSea(r));
        int route = world.WayBetween(from, to);
        int kind = Enumerable.Range(0, world.PasserList.Count).Single(i => world.PasserList[i].Role == role);
        foreach (Way way in world.Ways)
        {
            way.Camp = 0;
        }
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        Submit(simulation, new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Region = to });

        var passer = new Passer(99_000, kind, route, to, from)
        {
            Start = world.Tick,
            Arrive = world.Tick + CampaignWorld.TicksPerHour * 12,
        };
        Assert.IsAssignableFrom<IList<Passer>>(world.Passers).Add(passer);
        City otherEnd = world.CityAt(from)!;
        City source = world.CityAt(to)!;
        foreach (int food in Enumerable.Range(0, world.CommodityList.Count)
            .Where(i => world.CommodityList[i].Kind is CommodityKind.Food or CommodityKind.Staple))
        {
            otherEnd.Stock[food] = 0;
            source.Stock[food] = shortageAtSource ? source.Desired[food] / 5 : source.Desired[food];
        }
        MarketFoodStatus status = world.MarketFoodAt(to);
        Assert.True(world.MarketFoodAt(from).InCrisis);
        Assert.Equal(shortageAtSource, status.InCrisis);
        Assert.Null(world.PasserObstacle(hero, passer.Id, PasserAct.News));
        int day = world.Day;
        Submit(simulation, new MeetPasserCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = sequence, Passer = passer.Id, Act = PasserAct.News,
        });

        CampaignEvent heard = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.PasserNews && e.CharacterB == passer.Id);
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        if (!reportExpected)
        {
            Assert.NotEqual((int)PasserNewsKind.MarketShortage, heard.Amount);
            Assert.NotEqual((int)PasserNewsKind.MarketShortageWithClosures, heard.Amount);
            Assert.DoesNotContain(explorer.Journal, entry => entry.Kind == JournalKind.MarketShortageReport);
            return;
        }

        Assert.Equal((int)(status.BlockedRoads > 0 ? PasserNewsKind.MarketShortageWithClosures : PasserNewsKind.MarketShortage), heard.Amount);
        Assert.Equal(to, heard.Value);
        JournalEntry report = Assert.Single(explorer.Journal, entry => entry.Kind == JournalKind.MarketShortageReport);
        Assert.Equal(new JournalEntry(day, JournalKind.MarketShortageReport, to, -1, status.Coverage), report);
        for (int i = 0; i < source.Stock.Length; i++)
        {
            source.Stock[i] = source.Desired[i];
        }
        Assert.False(world.MarketFoodAt(to).InCrisis);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld loaded = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon));
        loaded.Load(new SimReader(writer.WrittenMemory));
        // This fixture sets market stock directly, outside the normal economy's cached hash invalidation.
        var roundTrip = new SimWriter();
        loaded.Save(roundTrip);
        Assert.Equal(writer.ToArray(), roundTrip.ToArray());
        Assert.Contains(report, loaded.ExplorerOf(hero.Id)!.Journal);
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

        // A repeated click must neither charge the gate again nor restart the journey.
        int arrival = hero.ArriveTick;
        Submit(simulation, new TravelCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Region = way.B });
        Assert.Equal(way.B, hero.TravelTo);
        Assert.Equal(arrival, hero.ArriveTick);
        Assert.Equal(silver - 6, hero.Silver);
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.TollPaid && e.CharacterA == hero.Id);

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

    [Theory]
    [InlineData(7UL, false)]
    [InlineData(29UL, true)]
    [InlineData(74UL, true)]
    public void APassingTravelerCanRelayADatedWarningInTimeToTurnBack(ulong seed, bool oppositeDirection)
    {
        var (simulation, witness, sequence) = Hero(seed);
        CampaignWorld world = simulation.World;
        int town = witness.Region;
        int way = world.WaysOf(town).First(index => index >= 0);
        int next = world.Ways[way].Other(town);
        world.Ways[way].Camp = 6;
        int reportedOn = world.Day;
        world.ExplorerOf(witness.Id)!.AppendJournal(new JournalEntry(reportedOn, JournalKind.BanditEncountered, town, world.Ways[way].Gang, way));
        var notice = Assert.IsType<BanditRoadNotice>(world.QuoteBanditRoadNotice(witness, way));
        Submit(simulation, new PostBanditRoadNoticeCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(witness.Id), Sequence = sequence, Notice = notice,
        });

        int departure = oppositeDirection ? next : town;
        int destination = oppositeDirection ? town : next;
        Character rider = world.People.First(p => p.Id != witness.Id && p.Post == CharacterPost.Drifter && p.IsAlive
            && p.IsAdultAt(world.Day, world.DaysPerYear));
        rider.Region = departure;
        int player = CampaignWorld.HeroPlayerId(rider.Id);
        Submit(simulation, new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, CharacterId = rider.Id });

        int expiry = world.BanditRoadNoticeUntil(way, town)!.Value;
        int kind = Enumerable.Range(0, world.PasserList.Count).First(i => world.PasserList[i].Role == "courier");
        var warned = new Passer(91000, kind, way, town, next) { Start = world.Tick, Arrive = expiry + CampaignWorld.TicksPerDay };
        var unwarned = new Passer(91001, kind, way, town, next) { Start = expiry, Arrive = warned.Arrive };
        var passers = Assert.IsAssignableFrom<IList<Passer>>(world.Passers);
        passers.Add(warned);
        passers.Add(unwarned);
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, expiry + 1);
        Submit(simulation, new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Region = destination });
        Assert.Null(world.QuoteReportedRoadRetreat(rider));
        Assert.Null(world.PasserObstacle(rider, warned.Id, PasserAct.HearBanditWarning));
        Assert.NotNull(world.PasserObstacle(rider, unwarned.Id, PasserAct.HearBanditWarning));
        Submit(simulation, new MeetPasserCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = sequence++, Passer = warned.Id, Act = PasserAct.HearBanditWarning,
        });

        JournalEntry heard = Assert.Single(world.ExplorerOf(rider.Id)!.Journal, entry => entry.Kind == JournalKind.BanditRoadWarningRelayed);
        Assert.Equal((world.Day, town, reportedOn, way), (heard.Day, heard.Region, heard.BanditNewsDay, heard.Value));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.PasserNews && e.Amount == (int)PasserNewsKind.CarriedBanditWarning
            && e.People == town && e.Value == way && e.CharacterB == warned.Id);
        Assert.NotNull(world.PasserObstacle(rider, warned.Id, PasserAct.HearBanditWarning));
        Assert.Null(world.PasserObstacle(rider, warned.Id, PasserAct.News));

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon));
        copy.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(copy));
        Character restored = copy.CharacterById(rider.Id)!;
        var retreat = Assert.IsType<ReportedRoadRetreat>(copy.QuoteReportedRoadRetreat(restored));
        Assert.Equal(reportedOn, retreat.ReportDay);
        copy.Advance([new TurnBackOnRoadReportCommand
        {
            Tick = copy.Tick, PlayerId = player, Sequence = sequence, Way = retreat.Way,
            Departure = retreat.Departure, ReportDay = retreat.ReportDay,
        }]);
        Assert.Equal(departure, restored.TravelTo);
        Assert.Contains(copy.Events, e => e.Kind == CampaignEventKind.TurnedBackOnBanditReport && e.CharacterA == restored.Id);
        Assert.DoesNotContain(copy.ExplorerOf(restored.Id)!.Journal, item => item.Kind == JournalKind.BanditEncountered);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APostedHuntQuotesTheDirectRoadAndRejectsAChangedReward(bool fromFarEnd)
    {
        var (simulation, hero, sequence) = Hero(17);
        CampaignWorld world = simulation.World;
        int first = hero.Region;
        int second = world.LinksOf(first).First(next => world.WayBetween(first, next) >= 0 && world.CityAt(next) is not null);
        int index = world.WayBetween(first, second);
        Way way = world.Ways[index];
        way.Camp = 3;
        Assert.Empty(world.BanditHuntOffers(hero));
        int publisher = world.Regions[first].Owner;
        int start = fromFarEnd ? second : first;
        int target = fromFarEnd ? first : second;
        hero.Region = start;
        world.Factions[publisher].Silver = 100;
        Submit(simulation, new PostRewardCommand
        {
            Tick = world.Tick, PlayerId = publisher, Sequence = 0, Way = index, Silver = 12,
        });

        ulong before = Hash(world);
        BanditHuntOffer hunt = Assert.Single(world.BanditHuntOffers(hero));
        Assert.Equal(before, Hash(world));
        Assert.Equal((index, start, target, publisher, 12), (hunt.Way, hunt.Town, hunt.Destination, hunt.Court, hunt.Silver));
        Assert.Equal(world.BanditOdds(hero, index), hunt.FightChance);
        Assert.Equal(world.QuoteRoadDeparture(hero, target), hunt.Road);

        int player = CampaignWorld.HeroPlayerId(hero.Id);
        var travel = new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Region = target, BanditHunt = hunt };
        way.Reward = 0;
        Submit(simulation, travel);
        Assert.Equal(-1, hero.TravelTo);
        Assert.Empty(world.BanditHuntOffers(hero));
        way.Reward = 15;
        Submit(simulation, travel with { Tick = world.Tick, Sequence = sequence++ });
        Assert.Equal(-1, hero.TravelTo);

        var updated = Assert.IsType<BanditHuntOffer>(world.QuoteBanditHunt(hero, index));
        int departure = world.Tick, purse = hero.Silver;
        Submit(simulation, travel with { Tick = departure, Sequence = sequence, BanditHunt = updated });
        Assert.Equal(target, hero.TravelTo);
        Assert.Equal(departure + updated.Road.TravelTicks, hero.ArriveTick);
        Assert.Equal(purse - updated.Road.GateSilver - updated.Road.RationSilver, hero.Silver);
        Assert.NotNull(world.WayfarerOf(hero.Id));
        Assert.True(world.WayfarerOf(hero.Id)!.CampAt > world.Tick);
        Assert.Empty(world.BanditHuntOffers(hero));
        Assert.Equal(15, way.Reward);
    }

    [Theory]
    [InlineData(7UL)]
    [InlineData(29UL)]
    [InlineData(74UL)]
    public void ATravelWarningProtectsOnlyTravelersLeavingAfterItWasPostedFromThatTown(ulong seed)
    {
        var (simulation, hero, sequence) = Hero(seed);
        CampaignWorld world = simulation.World;
        int town = hero.Region;
        int way = world.WaysOf(town).First(index => index >= 0);
        int next = world.Ways[way].Other(town);
        world.Ways[way].Camp = 6;
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        explorer.AppendJournal(new JournalEntry(world.Day, JournalKind.BanditReport, town, -1, way));
        Assert.Null(world.QuoteBanditRoadNotice(hero, way));
        explorer.AppendJournal(new JournalEntry(world.Day, JournalKind.BanditEncountered, town, world.Ways[way].Gang, way));

        int posted = world.Tick;
        var notice = Assert.IsType<BanditRoadNotice>(world.QuoteBanditRoadNotice(hero, way));
        var traveler = new Passer(1, 0, way, town, next) { Start = posted + 1 };
        var alreadyLeft = new Passer(2, 0, way, town, next) { Start = posted - 1 };
        var fromOtherTown = new Passer(3, 0, way, next, town) { Start = posted + 1 };
        Assert.Equal(48, world.PasserRobberyOdds(traveler, 0, false));
        Submit(simulation, new PostBanditRoadNoticeCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence, Notice = notice,
        });

        Assert.Equal(24, world.PasserRobberyOdds(traveler, 0, false));
        Assert.Equal(48, world.PasserRobberyOdds(alreadyLeft, 0, false));
        Assert.Equal(48, world.PasserRobberyOdds(fromOtherTown, 0, false));
        Assert.Equal(0, world.PasserRobberyOdds(traveler, 0, true));
        Assert.Equal("busy", world.DailyObstacle(hero));
        Assert.Null(world.QuoteBanditRoadNotice(hero, way));
        Assert.Single(explorer.Journal, entry => entry.Kind == JournalKind.BanditRoadNoticePosted);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon));
        copy.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(copy));
        Assert.Equal(24, copy.PasserRobberyOdds(traveler, 0, false));
        int expiry = Assert.IsType<int>(copy.BanditRoadNoticeUntil(way, town));
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(copy, expiry);
        Assert.Null(copy.BanditRoadNoticeUntil(way, town));
        Assert.True(copy.PasserHeardBanditWarning(traveler));
        Assert.False(copy.PasserHeardBanditWarning(fromOtherTown));
        traveler.Start = expiry;
        Assert.Equal(48, copy.PasserRobberyOdds(traveler, 0, false));
        Assert.False(copy.PasserHeardBanditWarning(traveler));
        Assert.Null(copy.QuoteBanditRoadNotice(copy.CharacterById(hero.Id)!, way));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CargoSavedByAnExpiredWarningEarnsReputeOnlyWhenTheAuthorHearsInTown(bool renewWarning)
    {
        const ulong seed = 22;
        var (simulation, hero, sequence) = Hero(seed);
        CampaignWorld world = simulation.World;
        int town = world.CapitalOf(0);
        hero.Region = town;
        int wayIndex = world.WaysOf(town).First(index => index >= 0 && world.CityAt(world.Ways[index].Other(town)) is not null
            && world.Regions[world.Ways[index].Other(town)].Owner == world.Regions[town].Owner);
        Way way = world.Ways[wayIndex];
        int destination = way.Other(town);
        way.Camp = 8;
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        explorer.AppendJournal(new JournalEntry(world.Day, JournalKind.BanditEncountered, town, way.Gang, wayIndex));
        var notice = Assert.IsType<BanditRoadNotice>(world.QuoteBanditRoadNotice(hero, wayIndex));
        Submit(simulation, new PostBanditRoadNoticeCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence, Notice = notice,
        });

        int caravan = Enumerable.Range(0, world.PasserList.Count).First(i => world.PasserList[i].Role == "caravan");
        int goods = Enumerable.Range(0, world.CommodityList.Count).First(i => world.CommodityList[i].Kind == CommodityKind.Food);
        int expires = world.BanditRoadNoticeUntil(wayIndex, town)!.Value;
        int arrival = (expires / CampaignWorld.TicksPerDay + 1) * CampaignWorld.TicksPerDay - 1;
        var passer = new Passer(90000, caravan, wayIndex, town, destination)
        {
            Start = world.Tick + 1, Arrive = arrival, Goods = goods, Units = 3, Silver = 10,
        };
        Assert.IsAssignableFrom<IList<Passer>>(world.Passers).Add(passer);
        var tick = typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!;
        tick.SetValue(world, expires);
        typeof(CampaignWorld).GetMethod("ExpireBanditRoadNotices",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(world, null);
        Assert.Null(world.BanditRoadNoticeUntil(wayIndex, town));
        Assert.True(world.PasserHeardBanditWarning(passer));
        if (renewWarning)
        {
            tick.SetValue(world, expires + 2);
            explorer.AppendJournal(new JournalEntry(world.Day, JournalKind.BanditEncountered, town, way.Gang, wayIndex));
            var updated = Assert.IsType<BanditRoadNotice>(world.QuoteBanditRoadNotice(hero, wayIndex));
            Submit(simulation, new PostBanditRoadNoticeCommand
            {
                Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence + 1, Notice = updated,
            });
            var betweenNotices = new Passer(90001, caravan, wayIndex, town, destination) { Start = expires };
            var heardNewNotice = new Passer(90002, caravan, wayIndex, town, destination) { Start = world.Tick };
            Assert.False(world.PasserHeardBanditWarning(betweenNotices));
            Assert.True(world.PasserHeardBanditWarning(heardNewNotice));
        }

        hero.Region = Enumerable.Range(0, world.RegionCount).First(region => region != town && region != destination
            && world.CityAt(region) is not null);
        var onTheRoad = new SimWriter();
        world.Save(onTheRoad);
        var reloadedTrip = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon));
        reloadedTrip.Load(new SimReader(onTheRoad.WrittenMemory));
        Assert.Equal(Hash(world), Hash(reloadedTrip));
        world = reloadedTrip;
        passer = world.PasserById(passer.Id)!;
        explorer = world.ExplorerOf(hero.Id)!;
        Assert.True(world.PasserHeardBanditWarning(passer));
        int guards = world.PasserList[caravan].Guards;
        int before = world.PasserRobberyOdds(passer, guards, false, ignoreNotice: true);
        int after = world.PasserRobberyOdds(passer, guards, false);
        ulong roadSeed = Enumerable.Range(0, 100).Select(i => (ulong)i)
            .First(i => new DeterministicRandom(i).NextInt(100) is int roll && roll >= after && roll < before);
        typeof(CampaignWorld).GetField("_roadRandom", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .SetValue(world, new DeterministicRandom(roadSeed));
        tick.SetValue(world, arrival);
        world.Advance([]);
        Assert.Contains(world.Events, entry => entry.Kind == CampaignEventKind.MarketCargoPosted && entry.Value == passer.Id && entry.Amount == 3);
        Assert.Single(explorer.Journal, entry => entry.Kind == JournalKind.BanditRoadCargoNewsPending);
        Assert.DoesNotContain(explorer.Journal, entry => entry.Kind == JournalKind.BanditRoadCargoNewsHeard);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon));
        restored.Load(new SimReader(writer.WrittenMemory));
        var author = restored.CharacterById(hero.Id)!;
        int reputation = restored.ReputeIn(author.Id, town);
        author.TravelTo = town;
        author.ArriveTick = restored.Tick;
        restored.Advance([]);
        var journal = restored.ExplorerOf(author.Id)!.Journal;
        var news = Assert.Single(journal, entry => entry.Kind == JournalKind.BanditRoadCargoNewsHeard);
        Assert.Equal((town, 3, wayIndex), (news.Region, news.Site, news.Value));
        Assert.Single(restored.Events, entry => entry.Kind == CampaignEventKind.BanditRoadCargoNewsHeard
            && entry.CharacterA == author.Id && entry.Region == town && entry.Value == wayIndex && entry.Amount == 3);
        Assert.DoesNotContain(journal, entry => entry.Kind == JournalKind.BanditRoadCargoNewsPending);
        Assert.Equal(reputation + 2, restored.ReputeIn(author.Id, town));
        tick.SetValue(restored, restored.Tick + CampaignWorld.TicksPerHour - 1);
        restored.Advance([]);
        Assert.Single(journal, entry => entry.Kind == JournalKind.BanditRoadCargoNewsHeard);
        Assert.Equal(reputation + 2, restored.ReputeIn(author.Id, town));
    }

    [Fact]
    public void AClosedBountyUpdatesKnownRoadsOnlyAfterHearingTheNewsInTown()
    {
        const ulong seed = 7;
        var (simulation, hero, sequence) = Hero(seed);
        CampaignWorld world = simulation.World;
        int town = hero.Region;
        int destination = world.LinksOf(town).First(region => world.WayBetween(town, region) >= 0);
        int wayIndex = world.WayBetween(town, destination);
        Way way = world.Ways[wayIndex];
        way.Camp = 3;
        int court = world.Regions[town].Owner;
        world.Factions[court].Silver = 100;
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        explorer.Regions[destination] = RegionKnowledge.Known;
        var retreat = new JournalEntry(world.Day, JournalKind.BanditRetreat, town, world.Tick, wayIndex);
        explorer.AppendJournal(retreat);
        var offer = Assert.IsType<BanditComplaint>(world.QuoteBanditComplaint(hero, wayIndex));
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        Submit(simulation, new SubmitBanditComplaintCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = sequence, Complaint = offer,
        });
        Assert.Equal(offer.Silver, way.Reward);
        Assert.Equal(retreat, world.RecentBanditRetreat(hero));

        int distant = Enumerable.Range(0, world.RegionCount).First(region => region != town && region != destination
            && world.CityAt(region) is not null);
        hero.Region = distant;
        way.Camp = 0;
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, CampaignWorld.TicksPerDay - 1);
        simulation.Step();
        Assert.Equal(0, way.Reward);
        Assert.DoesNotContain(explorer.Journal, entry => entry.Kind == JournalKind.BanditClearanceHeard);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon));
        copy.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(copy));
        var restored = copy.CharacterById(hero.Id)!;
        restored.TravelTo = town;
        restored.ArriveTick = copy.Tick;
        copy.Advance([]);

        var journal = copy.ExplorerOf(restored.Id)!.Journal;
        var news = Assert.Single(journal, entry => entry.Kind == JournalKind.BanditClearanceHeard);
        Assert.Equal((town, -1, wayIndex), (news.Region, news.Site, news.Value));
        Assert.Null(copy.RecentBanditRetreat(restored));
        var routes = copy.RoadItineraries(restored, destination);
        Assert.NotEmpty(routes);
        Assert.All(routes, route => Assert.Equal(0, route.ReportedLegs));

        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(copy, copy.Tick + CampaignWorld.TicksPerHour - 2);
        copy.Advance([]);
        Assert.Single(journal, entry => entry.Kind == JournalKind.BanditClearanceHeard);
        journal.Add(new JournalEntry(copy.Day, JournalKind.BanditReport, town, -1, wayIndex));
        Assert.Equal(1, copy.RoadItineraries(restored, destination)[0].ReportedLegs);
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
                Explorer explorer = world.ExplorerOf(hero.Id)!;
                explorer.AppendJournal(new JournalEntry(e.Tick / CampaignWorld.TicksPerDay,
                    JournalKind.BanditReport, way.A, -1, w));
                hero.Region = world.CityAt(way.A) is not null ? way.A : way.B;
                hero.TravelTo = -1;
                int windowEnd = world.Tick + CampaignWorld.TicksPerHour;
                while (world.Tick < windowEnd)
                    simulation.Step();
                var notice = Assert.Single(explorer.Journal, entry => entry.Kind == JournalKind.BanditClearanceHeard
                    && entry.Value == w);
                Assert.Equal(e.CharacterA, notice.Site);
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

    [Fact]
    public void RidersStillArriveInPersonOrderAfterRetargetingAndReloading()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 13, Hanmoe, Cheonwon);
        CampaignWorld world = CampaignWorld.Create(setup);
        Character[] riders = world.People.Where(world.MayTravel).Take(4).ToArray();
        Assert.Equal(4, riders.Length);

        int from = Enumerable.Range(0, world.RegionCount).First(r =>
            !world.IsSea(r) && world.LinksOf(r).Count(n => !world.IsSea(n)) >= 2);
        int[] destinations = world.LinksOf(from).Where(n => !world.IsSea(n)).Take(2).ToArray();
        foreach (Character rider in riders.Reverse())
        {
            rider.Region = from;
            rider.TravelTo = destinations[0];
            rider.ArriveTick = world.Tick + 5;
        }

        riders[0].TravelTo = destinations[1];
        riders[1].TravelTo = -1;
        riders[1].ArriveTick = -1;
        riders[2].HeldBy = 0;

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(setup);
        copy.Load(new SimReader(writer.ToArray()));
        Assert.Equal(Hash(world), Hash(copy));

        for (int i = 0; i < 6; i++)
        {
            world.Advance([]);
            copy.Advance([]);
        }

        int[] expected = [riders[0].Id, riders[3].Id];
        Assert.Equal(expected, world.Events.Where(e => e.Kind == CampaignEventKind.Arrived).Select(e => e.CharacterA));
        Assert.Equal(expected, copy.Events.Where(e => e.Kind == CampaignEventKind.Arrived).Select(e => e.CharacterA));
        Assert.All(riders, rider => Assert.Equal(-1, rider.TravelTo));
        Assert.Equal(destinations[1], riders[0].Region);
        Assert.Equal(destinations[0], riders[3].Region);
        Assert.Equal(from, riders[1].Region);
        Assert.Equal(from, riders[2].Region);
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
