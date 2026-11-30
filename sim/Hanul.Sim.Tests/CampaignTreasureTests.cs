using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Treasure maps: pieces of a land's treasure come from peddlers and scattered outlaws, the hiding place is fixed with
/// the first piece and shows once the map is whole, digging there yields the silver and item and nowhere else does,
/// and maps survive save and load. Every test runs the world invariants.
/// </summary>
public sealed class CampaignTreasureTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void AHeroBuysAPieceOfTheLandsTreasureAtMostOnceASpell()
    {
        Simulation<CampaignWorld> simulation = Border(111);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        hero.Silver = 500;
        int region = world.LocationOf(hero);
        int treasure = world.TreasureFor(hero.Id, region, world.Day);
        Assert.True(treasure >= 0, "no treasure on held land");
        TreasureDef def = world.TreasureDefs[treasure];
        ContentId culture = world.Factions[world.Regions[region].Owner].Culture;
        Assert.True(def.Cultures.Count == 0 || def.Cultures.Contains(culture), $"{def.Id} is not hidden in {culture}");

        simulation.Submit(new BuyMapPieceCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1 });
        simulation.Step();
        Assert.Equal(500 - CampaignWorld.MapPieceFee, hero.Silver);
        TreasureMap map = Assert.Single(world.MapsOf(hero.Id));
        Assert.Equal(def.Id, map.Treasure);
        Assert.Equal(1, map.Pieces);
        Assert.False(world.IsWhole(map));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.MapPieceFound && e.CharacterA == hero.Id && e.Value == treasure && e.Amount == 1 && e.ArmyA == 1);
        Assert.Equal("soon", world.MapPieceObstacle(hero));

        simulation.Submit(new BuyMapPieceCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 2 });
        simulation.Step();
        Assert.Equal(500 - CampaignWorld.MapPieceFee, hero.Silver);
        Assert.Equal(1, world.MapsOf(hero.Id)[0].Pieces);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AWholeMapShowsItsSpotAndDiggingThereYieldsTheTreasure()
    {
        Simulation<CampaignWorld> simulation = Border(112);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        int region = world.LocationOf(hero);
        int treasure = world.TreasureFor(hero.Id, region, world.Day);
        TreasureDef def = world.TreasureDefs[treasure];
        TreasureMap first = world.GainMapPiece(hero, region, bought: false)!;
        int spot = first.Spot;
        Assert.False(world.IsSea(spot));
        Assert.Equal("none", world.DigObstacle(hero, treasure));
        for (int i = 1; i < def.Pieces; i++)
        {
            TreasureMap next = world.GainMapPiece(hero, region, bought: false)!;
            Assert.Equal(spot, next.Spot);
        }

        TreasureMap whole = Assert.Single(world.MapsOf(hero.Id));
        Assert.True(world.IsWhole(whole));
        Assert.Null(world.GainMapPiece(hero, region, bought: false));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.MapPieceFound && e.CharacterA == hero.Id && e.Amount == def.Pieces && e.Region == spot);

        hero.Region = spot == region ? world.LinksOf(region).First(r => !world.IsSea(r)) : region;
        Assert.Equal("place", world.DigObstacle(hero, treasure));
        hero.Region = spot;
        Assert.Null(world.DigObstacle(hero, treasure));
        int silver = hero.Silver;
        int items = world.Items.Count;
        simulation.Submit(new DigTreasureCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, Treasure = treasure });
        simulation.Step();
        Assert.Equal(silver + def.Silver, hero.Silver);
        Assert.Empty(world.MapsOf(hero.Id));
        CampaignEvent dug = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.TreasureDug && e.CharacterA == hero.Id);
        Assert.Equal(treasure, dug.Value);
        Assert.Equal(spot, dug.Region);
        if (def.Item is { } id)
        {
            Assert.Equal(items + 1, world.Items.Count);
            Item item = world.Items[dug.ArmyB];
            Assert.Equal(id, item.Def);
            Assert.Equal(hero.Id, item.Owner);
        }

        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AHeroPiecesTogetherAtMostThreeMapsAndEveryHeldLandHidesATreasure()
    {
        Simulation<CampaignWorld> simulation = Border(113);
        CampaignWorld world = simulation.World;
        for (int r = 0; r < world.RegionCount; r++)
        {
            bool held = !world.IsSea(r) && world.Regions[r].Owner >= 0;
            Assert.Equal(held, world.TreasureFor(3, r, 9) >= 0);
        }

        Character hero = Claim(simulation);
        var lands = Enumerable.Range(0, world.RegionCount).Where(r => !world.IsSea(r) && world.Regions[r].Owner >= 0).ToList();
        var seen = new HashSet<int>();
        foreach (int r in lands)
        {
            int t = world.TreasureFor(hero.Id, r, world.Day);
            if (seen.Add(t))
            {
                world.GainMapPiece(hero, r, bought: false);
            }

            if (seen.Count > CampaignWorld.MaxTreasureMaps)
            {
                break;
            }
        }

        Assert.True(world.MapsOf(hero.Id).Count <= CampaignWorld.MaxTreasureMaps);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void TreasureMapsAreDeterministicAndSurviveSaveLoad()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 114, Hanmoe, Cheonwon);
        var one = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        var two = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        foreach (var simulation in new[] { one, two })
        {
            Character hero = Claim(simulation);
            hero.Silver = 500;
            simulation.Submit(new BuyMapPieceCommand { Tick = simulation.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1 });
            StepDays(simulation, 2);
        }

        Assert.Equal(Hash(one.World), Hash(two.World));
        var writer = new SimWriter();
        one.World.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(one.World), Hash(restored));
        int heroId = one.World.People.First(p => one.World.IsHero(p.Id)).Id;
        Assert.NotEmpty(one.World.MapsOf(heroId));
        Assert.Equal(one.World.MapsOf(heroId), restored.MapsOf(heroId));
        Assert.Equal(one.World.LastPieceBuyDay(heroId), restored.LastPieceBuyDay(heroId));
        WorldInvariants.Check(one.World, one.World.Day);
    }

    private static Character Claim(Simulation<CampaignWorld> simulation)
    {
        CampaignWorld world = simulation.World;
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && !world.IsSea(p.Region)
            && world.Regions[p.Region].Owner >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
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
