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
/// Spreading legends: a paid legend is first told where its subject stands, reaches a neighbouring town every few
/// days, pays renown while it lives and once more when it is complete; a stronger legend takes towns from a weaker one
/// and never the other way round; the courts' AI has its rulers' legends told; and it all survives save and load.
/// </summary>
public sealed class CampaignLegendSpreadTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId Bridge = ContentId.Parse("core:legend/lone_bridge");
    private static readonly ContentId RiceCake = ContentId.Parse("core:legend/rice_cake_debt");

    [Fact]
    public void ALegendSpreadsTownByTownAndPaysItsSubjectUntilItIsComplete()
    {
        var simulation = Border(301);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        hero.Fame = 100;
        hero.Silver = 5000;
        LegendDef def = world.LegendDefs[world.LegendIndexOf(Bridge)];
        int origin = world.LocationOf(hero);
        simulation.Submit(new TellLegendCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, Legend = Bridge });
        simulation.Step();

        SpreadLegend legend = Assert.Single(world.SpreadLegends);
        Assert.Equal(5000 - def.Cost, hero.Silver);
        Assert.Equal(origin, legend.Origin);
        Assert.Same(legend, world.LegendAt(origin));
        Assert.Equal("busy", world.LegendObstacle(hero, def, hero.Silver));

        int fame = hero.Fame;
        StepDays(simulation, def.SpreadDays * (def.Regions + 1) + 1);
        Assert.True(legend.Complete);
        Assert.Equal(def.Regions, legend.Regions.Count);
        Assert.Equal(legend.Regions.Count, legend.Regions.Distinct().Count());
        for (int i = 1; i < legend.Regions.Count; i++)
        {
            Assert.Contains(legend.Regions.Take(i), r => world.LinksOf(r).Contains(legend.Regions[i]));
            Assert.Same(legend, world.LegendAt(legend.Regions[i]));
        }

        Assert.True(hero.Fame >= fame + def.CompleteFame);
        Assert.Null(world.SpreadingLegendOf(hero.Id));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AStrongerLegendTakesTownsFromAWeakerOneAndNotTheOtherWayRound()
    {
        var simulation = Border(302);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        hero.Fame = 0;
        Character famous = world.People.First(p => p.IsAlive && p.Id != hero.Id && p.IsAdultAt(world.Day, world.DaysPerYear) && p.Region >= 0);
        famous.Fame = 400;
        famous.Region = world.LocationOf(hero);
        LegendDef folk = world.LegendDefs[world.LegendIndexOf(RiceCake)];
        LegendDef bridge = world.LegendDefs[world.LegendIndexOf(Bridge)];
        SpreadLegend weak = world.StartLegend(hero, folk, -1);
        StepDays(simulation, folk.SpreadDays * 3 + 1);
        int before = weak.Regions.Count;
        Assert.True(before >= 3);

        world.ClearEvents();
        SpreadLegend strong = world.StartLegend(famous, bridge, -1);
        Assert.True(strong.Strength >= weak.Strength + CampaignWorld.LegendHold);
        Assert.Same(strong, world.LegendAt(strong.Origin));
        var displaced = new List<CampaignEvent>(world.Events.Where(e => e.Kind == CampaignEventKind.LegendDisplaced));
        for (int day = 0; day < bridge.SpreadDays * 6; day++)
        {
            StepDays(simulation, 1);
            displaced.AddRange(world.Events.Where(e => e.Kind == CampaignEventKind.LegendDisplaced));
            world.ClearEvents();
        }

        Assert.Contains(displaced, e => e.CharacterA == famous.Id && e.CharacterB == hero.Id);
        Assert.DoesNotContain(displaced, e => e.CharacterA == hero.Id && e.CharacterB == famous.Id);
        foreach (int region in strong.Regions)
        {
            Assert.DoesNotContain(region, weak.Regions);
        }
    }

    [Fact]
    public void ALegendNeedsRenownSilverAndAHouseForALineage()
    {
        var simulation = Border(303);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        hero.Fame = 0;
        hero.Silver = 0;
        LegendDef bridge = world.LegendDefs[world.LegendIndexOf(Bridge)];
        LegendDef folk = world.LegendDefs[world.LegendIndexOf(RiceCake)];
        Assert.Equal("fame", world.LegendObstacle(hero, bridge, 10_000));
        Assert.Equal("silver", world.LegendObstacle(hero, folk, 0));
        if (world.HouseOf(hero) is null)
        {
            Assert.All(world.LegendDefs.Where(d => d.Theme == LegendTheme.Lineage && d.MinFame == 0), d => Assert.Equal("house", world.LegendObstacle(hero, d, 10_000)));
        }

        simulation.Submit(new TellLegendCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, Legend = RiceCake });
        simulation.Step();
        Assert.Empty(world.SpreadLegends);
    }

    [Fact]
    public void TheCourtsHaveTheirRulersLegendsToldAndItAllSurvivesSaveAndLoad()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 304, Hanmoe, Cheonwon));
        var simulation = new Simulation<CampaignWorld>(world);
        var commanders = Enumerable.Range(0, world.Factions.Count).Select(f => new CampaignAi(f, f)).ToList();
        foreach (Faction faction in world.Factions)
        {
            faction.Silver += 5000;
            if (world.CharacterById(faction.Ruler) is { } ruler)
            {
                ruler.Fame = Math.Max(ruler.Fame, 60);
            }
        }

        int sequence = 0;
        for (int ran = 0; ran < 70 * CampaignWorld.TicksPerDay; ran++)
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

            simulation.Step();
            world.ClearEvents();
        }

        Assert.NotEmpty(world.SpreadLegends);
        Assert.All(world.SpreadLegends, l => Assert.True(l.Strength > 0 && l.Regions.Count > 0));

        var writer = new SimWriter();
        world.Save(writer);
        var restored = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 304, Hanmoe, Cheonwon));
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(world.SpreadLegends.Count, restored.SpreadLegends.Count);
        for (int r = 0; r < world.RegionCount; r++)
        {
            Assert.Equal(world.LegendAt(r)?.Id, restored.LegendAt(r)?.Id);
        }
    }

    private static Character Claim(Simulation<CampaignWorld> simulation)
    {
        CampaignWorld world = simulation.World;
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id });
        simulation.Step();
        return hero;
    }

    private static Simulation<CampaignWorld> Border(ulong seed) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));

    private static void StepDays(Simulation<CampaignWorld> simulation, int days)
    {
        for (int i = 0; i < days * CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
        }
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
