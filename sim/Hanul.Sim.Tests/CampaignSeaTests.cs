using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>The five-continent world: sea lanes, ships, fog, discovery, trade and the long run with every court on the AI.</summary>
public sealed class CampaignSeaTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId FiveContinents = ContentId.Parse("core:scenario/five_continents");

    private static CampaignSetup Setup(ulong seed) => CampaignSetup.FromScenario(Content.Value, FiveContinents, seed);

    [Fact]
    public void TheFiveContinentsHoldThreeHundredAndEighteenRegionsAndTwentyRealms()
    {
        CampaignWorld world = CampaignWorld.Create(Setup(1));
        Assert.Equal(318, world.RegionCount);
        Assert.Equal(20, world.Factions.Count(f => !f.Minor));
        Assert.True(world.HasSea);
        int sea = Enumerable.Range(0, world.RegionCount).Count(world.IsSea);
        Assert.InRange(sea, 30, 60);
        Assert.Equal(world.RegionCount - sea, world.LandRegions.Count);
    }

    [Fact]
    public void TheWorldWarStaysOnTheHanulContinentWithoutSea()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.WorldWar(Content.Value, 1));
        Assert.Equal(60, world.RegionCount);
        Assert.False(world.HasSea);
        Assert.Equal(7, world.Factions.Count);
    }

    [Fact]
    public void CourtsStartKnowingOnlyTheirOwnContinent()
    {
        CampaignSetup setup = Setup(1);
        CampaignWorld world = CampaignWorld.Create(setup);
        int hanmoe = CampaignSetup.FactionOf(setup, ContentId.Parse("core:culture/hanmoe"));
        int dawnland = Index(world, "core:continent/saebyeok");
        Assert.True(world.Knows(hanmoe, world.CapitalOf(hanmoe)));
        for (int r = 0; r < world.RegionCount; r++)
        {
            if (world.ContinentOf(r) == dawnland)
            {
                Assert.False(world.Knows(hanmoe, r), $"Hanmoe already knows {world.RegionData(r).Id}");
            }
        }

        Assert.False(world.HasSeenContinent(hanmoe, dawnland));
    }

    [Fact]
    public void FarWatersStayShutUntilTheirAgeOfDiscovery()
    {
        CampaignWorld world = CampaignWorld.Create(Setup(1));
        int late = -1;
        for (int r = 0; r < world.RegionCount; r++)
        {
            if (world.IsSea(r) && world.RegionData(r).OpensDay > 0)
            {
                late = r;
                break;
            }
        }

        Assert.True(late >= 0, "the world has no late lane");
        Assert.False(world.SeaOpen(late));
        int harbour = world.LinksOf(late).First(l => !world.IsSea(l));
        Army army = world.Armies.First(a => a.Faction >= 0 && a.IsAlive);
        Assert.False(world.CanEnter(army, harbour, late));
    }

    [Fact]
    public void AnArmySailsOnBorrowedShipsAndBringsThemHome()
    {
        CampaignSetup setup = Setup(3);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        int amanagi = CampaignSetup.FactionOf(setup, ContentId.Parse("core:culture/amanagi"));
        int isles = Index(world, "core:continent/baramseom");
        world.Factions[amanagi].Silver = 100_000;
        int sequence = 0;

        // Navigators chart the waters until an isle of the Windward chain is in sight.
        int target = -1;
        for (int round = 0; round < 12 && target < 0; round++)
        {
            for (int r = 0; r < world.RegionCount; r++)
            {
                if (world.WorthExploring(amanagi, r))
                {
                    simulation.Submit(new ExploreCommand { Tick = world.Tick, PlayerId = amanagi, Sequence = sequence++, Region = world.RegionData(r).Id });
                }
            }

            simulation.Step();
            for (int r = 0; r < world.RegionCount && target < 0; r++)
            {
                if (!world.IsSea(r) && world.ContinentOf(r) == isles && world.Knows(amanagi, r))
                {
                    target = r;
                }
            }
        }

        Assert.True(target >= 0, "the navigators never sighted the isles");
        Army army = world.Armies.First(a => a.Faction == amanagi && a.IsAlive && a.Node == world.CapitalOf(amanagi));
        Assert.NotNull(world.MarchCost(army, army.Node, target));
        int shipsBefore = world.Factions[amanagi].Ships;
        int need = CampaignWorld.ShipsNeeded(army);
        simulation.Submit(new ArmyMoveCommand { Tick = world.Tick, PlayerId = amanagi, Sequence = sequence++, ArmyId = army.Id, Target = world.RegionData(target).Id });

        bool sailed = false;
        for (int t = 0; t < 6 * CampaignWorld.TicksPerDay && army.IsAlive; t++)
        {
            simulation.Step();
            if (army.AtSea && !sailed)
            {
                sailed = true;
                Assert.Equal(need, army.Ships);
                Assert.True(world.Factions[amanagi].Ships <= shipsBefore - need + 2 * world.PortsHeld(amanagi));
            }

            if (sailed && army.Node == target)
            {
                break;
            }

            foreach (PendingBattle pending in world.PendingBattles.ToList())
            {
                simulation.Submit(CampaignBattles.FightHeadless(world, pending, maxTicks: 3000, playerId: -1, sequence++));
            }
        }

        Assert.True(sailed, "the army never put to sea");
        if (army.IsAlive && army.Node >= 0 && !world.IsSea(army.Node))
        {
            Assert.Equal(0, army.Ships);
        }

        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void RealmsAtPeaceTradeTheGoodsTheOtherLacks()
    {
        CampaignWorld world = CampaignWorld.Create(Setup(5));
        int trading = 0;
        for (int f = 0; f < world.Factions.Count; f++)
        {
            Assert.True(world.HeldGoods(f).Count > 0, $"{world.Factions[f].Names.En} holds no goods");
            for (int p = 0; p < world.Factions.Count; p++)
            {
                if (world.Trades(f, p))
                {
                    trading++;
                    Assert.False(world.AtWar(f, p));
                    Assert.NotEmpty(world.ImportsOf(f));
                }
            }
        }

        Assert.True(trading > 0, "nobody trades");
    }

    [Fact]
    public void DaysOfTheFiveContinentsLeaveNoContradictionsAndSurviveASave()
    {
        CampaignSetup setup = Setup(7);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        var commanders = Enumerable.Range(0, world.Factions.Count).Select(f => new CampaignAi(f, f)).ToList();
        var bands = new BandsAi();
        int sequence = 0;
        var kinds = new HashSet<CampaignEventKind>();
        for (int ran = 0; ran < 3 * CampaignWorld.TicksPerDay; ran++)
        {
            foreach (PendingBattle pending in world.PendingBattles.ToList())
            {
                simulation.Submit(CampaignBattles.FightHeadless(world, pending, maxTicks: 3000, playerId: -1, sequence++));
            }

            foreach (CampaignAi ai in commanders)
            {
                foreach (SimCommand command in ai.Think(world))
                {
                    simulation.Submit(command);
                }
            }

            foreach (SimCommand command in bands.Think(world))
            {
                simulation.Submit(command);
            }

            simulation.Step();
            foreach (CampaignEvent e in world.Events)
            {
                kinds.Add(e.Kind);
            }

            world.ClearEvents();
            if (ran % CampaignWorld.TicksPerDay == CampaignWorld.TicksPerDay - 1)
            {
                WorldInvariants.Check(world, world.Day);
            }
        }

        Assert.Contains(CampaignEventKind.SeaExplored, kinds);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        for (int f = 0; f < world.Factions.Count; f++)
        {
            Assert.Equal(world.KnownCount(f), restored.KnownCount(f));
            Assert.Equal(world.Factions[f].Ships, restored.Factions[f].Ships);
            Assert.Equal(world.TradeIncome(f), restored.TradeIncome(f));
        }
    }

    [Fact]
    public void AFleetOnStationShutsItsSeaToEnemyTradeAndIsVictualledFromItsHarbour()
    {
        CampaignWorld world = CampaignWorld.Create(Setup(5));
        (int faction, int port, int sea) = OwnHarbour(world);
        int enemy = (faction + 1) % world.Factions.Count;
        world.SetStance(faction, enemy, Stance.War);
        Army fleet = Afloat(world, faction, sea);
        fleet.Food = Fix64.One;

        Assert.True(world.OnStation(fleet));
        Assert.Equal(sea, world.SeaZone(fleet));
        Assert.True(world.SupplyPort(fleet) >= 0);
        Assert.True(world.Blockaded(enemy, sea));
        Assert.False(world.Blockaded(faction, sea));

        var simulation = new Simulation<CampaignWorld>(world);
        for (int t = 0; t < CampaignWorld.TicksPerDay; t++)
        {
            simulation.Step();
        }

        Assert.True(fleet.Food > Fix64.One, "the harbour sent out no victuals");
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AFleetOnStationCatchesAnEnemyCrossingItsSea()
    {
        CampaignWorld world = CampaignWorld.Create(Setup(5));
        (int faction, _, int sea) = OwnHarbour(world);
        int enemy = Enumerable.Range(0, world.Factions.Count).First(f => f != faction && world.Armies.Any(a => a.Faction == f && a.IsAlive && !a.Militia));
        world.SetStance(faction, enemy, Stance.War);
        Afloat(world, faction, sea);
        int onward = world.LinksOf(sea).First(world.IsSea);
        Army crossing = Afloat(world, enemy, sea);
        crossing.Node = -1;
        crossing.EdgeFrom = sea;
        crossing.EdgeTo = onward;
        crossing.Progress = Fix64.FromInt(3);
        crossing.Path.Add(onward);
        crossing.State = ArmyState.Marching;
        Assert.Equal(sea, world.SeaZone(crossing));

        var simulation = new Simulation<CampaignWorld>(world);
        bool fought = false;
        for (int t = 0; t < 6 * CampaignWorld.TicksPerHour && !fought; t++)
        {
            simulation.Step();
            fought = world.Events.Any(e => e.Kind == CampaignEventKind.NavalBattle);
        }

        Assert.True(fought, "the fleet on station let the enemy slip past");
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ACourtRaisesAFleetOnStationForSilverAndShips()
    {
        CampaignWorld world = CampaignWorld.Create(Setup(5));
        (int faction, _, int sea) = OwnHarbour(world);
        world.Factions[faction].Silver = CampaignWorld.FleetCost;
        world.Factions[faction].Ships = 10;
        Assert.True(world.CanRaiseFleet(faction, sea));
        int armies = world.Armies.Count;

        var simulation = new Simulation<CampaignWorld>(world);
        simulation.Submit(new RaiseFleetCommand { Tick = 0, PlayerId = faction, Sequence = 0, Region = world.RegionData(sea).Id });
        simulation.Step();

        Assert.Equal(armies + 1, world.Armies.Count);
        Army fleet = world.Armies[^1];
        Assert.True(world.OnStation(fleet));
        Assert.Equal(sea, fleet.Node);
        Assert.Equal(0, world.Factions[faction].Silver);
        Assert.Equal(10 - fleet.Ships, world.Factions[faction].Ships);
        Assert.False(world.CanRaiseFleet(faction, sea));
        WorldInvariants.Check(world, world.Day);
    }

    private static (int Faction, int Port, int Sea) OwnHarbour(CampaignWorld world)
    {
        for (int r = 0; r < world.RegionCount; r++)
        {
            int owner = world.Regions[r].Owner;
            if (world.IsSea(r) || owner < 0 || !world.RegionData(r).Port)
            {
                continue;
            }

            foreach (int s in world.LinksOf(r))
            {
                if (world.IsSea(s) && world.Knows(owner, s) && world.SeaOpen(s) && world.LinksOf(s).Any(world.IsSea))
                {
                    return (owner, r, s);
                }
            }
        }

        throw new InvalidOperationException("no harbour on the sea");
    }

    /// <summary>Puts the court's first field army at rest afloat on the sea, with the ships it needs.</summary>
    private static Army Afloat(CampaignWorld world, int faction, int sea)
    {
        Army army = world.Armies.First(a => a.Faction == faction && a.IsAlive && !a.Militia && !a.AtSea);
        army.Node = sea;
        army.State = ArmyState.Idle;
        army.Path.Clear();
        army.Ships = CampaignWorld.ShipsNeeded(army);
        return army;
    }

    [Fact]
    public void TwoRunsOfTheFiveContinentsAgreeTickForTick()
    {
        Assert.Equal(RunHash(11, CampaignWorld.TicksPerDay), RunHash(11, CampaignWorld.TicksPerDay));
    }

    private static ulong RunHash(ulong seed, int ticks)
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(Setup(seed)));
        CampaignWorld world = simulation.World;
        var commanders = Enumerable.Range(0, world.Factions.Count).Select(f => new CampaignAi(f, f)).ToList();
        int sequence = 0;
        for (int ran = 0; ran < ticks; ran++)
        {
            foreach (PendingBattle pending in world.PendingBattles.ToList())
            {
                simulation.Submit(CampaignBattles.FightHeadless(world, pending, maxTicks: 2000, playerId: -1, sequence++));
            }

            foreach (CampaignAi ai in commanders)
            {
                foreach (SimCommand command in ai.Think(world))
                {
                    simulation.Submit(command);
                }
            }

            simulation.Step();
            world.ClearEvents();
        }

        return simulation.LastHash;
    }

    private static int Index(CampaignWorld world, string continent)
    {
        ContentId id = ContentId.Parse(continent);
        for (int i = 0; i < world.ContinentList.Count; i++)
        {
            if (world.ContinentList[i] == id)
            {
                return i;
            }
        }

        throw new KeyNotFoundException(continent);
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
