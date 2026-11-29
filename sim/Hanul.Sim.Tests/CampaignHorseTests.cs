using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Horses: a hero buys the best line the local fair sells and rides faster for it, a stallion and a mare paired give a
/// foal with their gifts after the days of waiting, a hero with a grown horse rides in a court's race on its day, and a
/// stable survives save and load. Every test runs the world invariants.
/// </summary>
public sealed class CampaignHorseTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void AHeroBuysTheBestLineTheFairSellsAndRidesFasterForIt()
    {
        Simulation<CampaignWorld> simulation = Border(81);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        hero.Silver = 1000;
        int from = world.LocationOf(hero);
        int to = world.LinksOf(from).First(r => !world.IsSea(r));
        int walking = world.MountedTicks(hero, from, to, world.TravelTicks(from, to));
        List<int> sold = world.BreedsSoldAt(from);
        Assert.NotEmpty(sold);
        int best = world.BestBreedFor(hero);
        Assert.Contains(best, sold);

        simulation.Submit(new BuyHorseCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1 });
        simulation.Step();
        Horse horse = Assert.Single(world.StableOf(hero.Id));
        Assert.Equal(world.BreedDefs[best].Id, horse.Breed);
        Assert.Equal(world.BreedDefs[best].Speed, horse.Speed);
        Assert.False(horse.Mare);
        Assert.True(world.IsGrown(horse, world.Day));
        Assert.Same(horse, world.MountOf(hero.Id));
        Assert.Equal(1000 - world.BreedDefs[best].Price, hero.Silver);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.HorseBought && e.CharacterA == hero.Id && e.Value == best);
        int riding = world.MountedTicks(hero, from, to, world.TravelTicks(from, to));
        Assert.True(riding < walking, $"riding takes {riding} ticks against {walking} on foot");
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void APairedStallionAndMareGiveAFoalWithTheirGiftsAfterTheDays()
    {
        Simulation<CampaignWorld> simulation = Border(82);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        hero.Silver = 2000;
        int line = world.BreedsSoldAt(world.LocationOf(hero))[0];
        Assert.Equal("pair", world.BreedObstacle(hero));
        Horse stallion = world.BuyHorse(hero, line, mare: false);
        Horse mare = world.BuyHorse(hero, line, mare: true);
        Assert.Null(world.BreedObstacle(hero));
        int purse = hero.Silver;

        simulation.Submit(new BreedHorsesCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1 });
        simulation.Step();
        Assert.Equal(purse - CampaignWorld.BreedFee, hero.Silver);
        Assert.Equal(world.Day + CampaignWorld.FoalDays, mare.FoalDue);
        Assert.Equal(stallion.Id, mare.FoalSire);
        Assert.Equal("pair", world.BreedObstacle(hero));

        StepDays(simulation, CampaignWorld.FoalDays + 1);
        Horse foal = world.StableOf(hero.Id).Single(h => h.Generation == 1);
        Assert.Equal(stallion.Id, foal.Sire);
        Assert.Equal(mare.Id, foal.Dam);
        Assert.Equal(mare.Breed, foal.Breed);
        Assert.InRange(foal.Speed, ((stallion.Speed + mare.Speed) / 2) - 4, ((stallion.Speed + mare.Speed) / 2) + 8);
        Assert.InRange(foal.Stamina, ((stallion.Stamina + mare.Stamina) / 2) - 4, ((stallion.Stamina + mare.Stamina) / 2) + 8);
        Assert.False(world.IsGrown(foal, world.Day));
        Assert.Equal(-1, mare.FoalDue);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.FoalBorn && e.CharacterA == hero.Id && e.ArmyA == foal.Id && e.Amount == foal.Worth);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AHeroWithAGrownHorseRidesInACourtsRaceOnItsDay()
    {
        Simulation<CampaignWorld> simulation = Border(83);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        hero.Silver = 2000;
        int seat = world.CapitalOf(0);
        hero.Region = seat;
        Horse horse = world.BuyHorse(hero, world.BestBreedFor(hero), mare: false);
        world.Factions[0].Silver = 5000;
        int raceDay = Enumerable.Range(world.Day + 1, CampaignWorld.RaceEvery).First(d => world.IsRaceDay(0, d));

        CampaignEvent? race = null;
        for (int day = world.Day; day <= raceDay && race is null; day++)
        {
            StepDays(simulation, 1);
            race = world.Events.FirstOrDefault(e => e.Kind == CampaignEventKind.HorseRaceRun && e.CharacterA == hero.Id && e.Faction == 0);
        }

        Assert.NotNull(race);
        List<(int Breed, int Speed, int Stamina)> field = world.RaceFieldOf(0, raceDay);
        Assert.Equal(CampaignWorld.RaceField, field.Count);
        int score = CampaignWorld.RaceScore(horse.Speed, horse.Stamina, raceDay, horse.Id);
        int place = 1 + Enumerable.Range(0, field.Count).Count(i => CampaignWorld.RaceScore(field[i].Speed, field[i].Stamina, raceDay, 1000 + i) > score);
        Assert.Equal(place, race!.Value);
        Assert.Equal(horse.Id, race.ArmyA);
        Assert.Equal(seat, race.Region);
        Assert.Equal(place switch { 1 => CampaignWorld.RacePrize, 2 => CampaignWorld.RaceSecondPrize, _ => 0 }, race.Amount);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AStableIsDeterministicAndSurvivesSaveLoad()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 84, Hanmoe, Cheonwon);
        var one = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        var two = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        foreach (var simulation in new[] { one, two })
        {
            CampaignWorld world = simulation.World;
            Character hero = Claim(simulation);
            hero.Silver = 2000;
            int line = world.BreedsSoldAt(world.LocationOf(hero))[0];
            world.BuyHorse(hero, line, mare: false);
            world.BuyHorse(hero, line, mare: true);
            simulation.Submit(new BreedHorsesCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1 });
            StepDays(simulation, CampaignWorld.FoalDays + 2);
        }

        Assert.Equal(Hash(one.World), Hash(two.World));
        Assert.Equal(3, one.World.Horses.Count);
        var writer = new SimWriter();
        one.World.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(one.World), Hash(restored));
        Assert.Equal(one.World.Horses.Count, restored.Horses.Count);
        for (int i = 0; i < restored.Horses.Count; i++)
        {
            Assert.Equal(one.World.Horses[i].Speed, restored.Horses[i].Speed);
            Assert.Equal(one.World.Horses[i].Owner, restored.Horses[i].Owner);
            Assert.Equal(one.World.Horses[i].Generation, restored.Horses[i].Generation);
        }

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
