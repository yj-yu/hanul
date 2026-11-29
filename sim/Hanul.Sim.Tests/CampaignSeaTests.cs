using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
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
    public void TheFiveContinentsHoldThreeHundredRegionsAndTwentyRealms()
    {
        CampaignWorld world = CampaignWorld.Create(Setup(1));
        Assert.Equal(300, world.RegionCount);
        Assert.Equal(20, world.Factions.Count);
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
