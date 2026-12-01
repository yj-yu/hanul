using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// The wild ways between towns: laid over every land link from the ground of its two towns, worn by traffic and grown
/// back when left alone, halted on, hunted and gathered, sold at market, strewn by battles and haunted by spirit beasts;
/// hashed, saved and loaded, and drawing nothing from the world's random.
/// </summary>
public sealed class CampaignWildsTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId FiveContinents = ContentId.Parse("core:scenario/five_continents");

    [Fact]
    public void AWayLiesBetweenEveryTwoNeighbouringLandRegionsOfAKindTheirGroundCallsFor()
    {
        CampaignWorld a = CampaignWorld.Create(CampaignSetup.FromScenario(Content.Value, FiveContinents, 7));
        CampaignWorld b = CampaignWorld.Create(CampaignSetup.FromScenario(Content.Value, FiveContinents, 7));
        int links = 0;
        for (int r = 0; r < a.RegionCount; r++)
        {
            foreach (int n in a.LinksOf(r))
            {
                if (n > r && !a.IsSea(r) && !a.IsSea(n))
                {
                    links++;
                    int w = a.WayBetween(r, n);
                    Assert.True(w >= 0);
                    Assert.Equal(w, a.WayBetween(n, r));
                    WildDef kind = a.WildOf(a.Ways[w]);
                    string ta = a.RegionData(r).Terrain.ToString().ToLowerInvariant();
                    string tb = a.RegionData(n).Terrain.ToString().ToLowerInvariant();
                    Assert.True(kind.Fits.ContainsKey(ta) || kind.Fits.ContainsKey(tb), $"{kind.Id} between {ta} and {tb}");
                }
                else if (a.IsSea(r) || a.IsSea(n))
                {
                    Assert.Equal(-1, a.WayBetween(r, n));
                }
            }
        }

        Assert.Equal(links, a.Ways.Count);
        Assert.Equal(a.Ways.Select(w => w.Kind), b.Ways.Select(w => w.Kind));

        // Every kind of country turns up somewhere in the five continents.
        Assert.Equal(a.WildList.Count, a.Ways.Select(w => w.Kind).Distinct().Count());
    }

    [Fact]
    public void TheWaysDrawNothingFromTheWorldsRandom()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 3, Hanmoe, Cheonwon));
        RandomState before = world.Random.State;
        Assert.NotEmpty(world.Ways);
        Assert.Equal(before, world.Random.State);
    }

    [Fact]
    public void AHeroWhoStopsOnTheRoadArrivesLaterByTheHoursTheyStood()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(5);
        CampaignWorld world = simulation.World;
        int to = LandNeighbour(world, hero.Region);
        Submit(simulation, new TravelCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Region = to });
        Assert.Equal(to, hero.TravelTo);
        int due = hero.ArriveTick;
        Submit(simulation, new HaltOnWayCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Halt = true });
        Assert.True(world.IsHalted(hero));
        for (int i = 0; i < CampaignWorld.TicksPerHour * 3; i++)
        {
            simulation.Step();
        }

        Assert.Equal(to, hero.TravelTo);
        Assert.True(hero.ArriveTick > due, "standing on the road put the arrival off");
        int later = hero.ArriveTick;
        Submit(simulation, new HaltOnWayCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Halt = false });
        Assert.False(world.IsHalted(hero));
        while (hero.TravelTo >= 0 && world.Tick < later + CampaignWorld.TicksPerDay)
        {
            simulation.Step();
        }

        Assert.Equal(to, hero.Region);
        Assert.Equal(1, world.WayfarerOf(hero.Id)!.Crossings);
    }

    [Fact]
    public void CookingCollectedFoodConsumesItOnceAndKeepsTheTravellerStoppedUntilReady()
    {
        CampaignSetup setup = CampaignSetup.FromScenario(Content.Value, FiveContinents, 4);
        CampaignWorld world = CampaignWorld.Create(setup);
        var simulation = new Simulation<CampaignWorld>(world);
        Character hero = world.People.First(person => world.MayTravel(person));
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        int sequence = 0;
        Submit(simulation, new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = sequence++, CharacterId = hero.Id, Needs = true,
        });
        Way shore = world.Ways.First(way => world.WildOf(way).Id.Name == "coast_path");
        int road = world.WayBetween(shore.A, shore.B);
        hero.Region = shore.A;
        shore.Camp = 0;
        int shellfish = world.WildOf(shore).Gathers.ToList().FindIndex(gather => gather.Key == "shellfish");
        int fish = world.CommodityIndexOf(ContentId.Parse("core:commodity/fish"));
        int wood = world.CommodityIndexOf(ContentId.Parse("core:commodity/timber"));
        Assert.True(shellfish >= 0);
        while (!world.IsLowTide(world.Tick))
        {
            simulation.Step();
        }

        Submit(simulation, new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Region = shore.B });
        Assert.Empty(world.TrailMealIngredients(hero, road));
        Submit(simulation, new HaltOnWayCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Halt = true });
        Assert.True(world.IsHalted(hero));
        shore.Bounty = 1000;
        Submit(simulation, new GatherWildCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = sequence++, Way = road, Gather = shellfish,
        });
        while (world.IsBusy(hero))
        {
            simulation.Step();
        }

        var needs = world.DailyOf(hero.Id)!;
        var cargo = world.WayfarerOf(hero.Id)!;
        cargo.Satchel[wood] = 1;
        needs.Hunger = 50;
        needs.Fatigue = 40;
        int amount = cargo.Satchel[fish];
        Assert.True(amount > 0);
        int meals = needs.Meals;
        int silver = hero.Silver;
        Assert.Equal((fish, amount), Assert.Single(world.TrailMealIngredients(hero, road)));

        int start = world.Tick;
        var order = new CookTrailMealCommand
        {
            Tick = start, PlayerId = player, Sequence = sequence++, Way = road, Commodity = fish,
        };
        simulation.Submit(order with { Commodity = wood });
        simulation.Submit(order with { Sequence = sequence++ });
        simulation.Submit(order with { Sequence = sequence++ });
        simulation.Submit(new HaltOnWayCommand { Tick = start, PlayerId = player, Sequence = sequence++, Halt = false });
        simulation.Step();

        Assert.Equal(amount - 1, cargo.Satchel[fish]);
        Assert.Equal(1, cargo.Satchel[wood]);
        Assert.Equal(silver, hero.Silver);
        Assert.Equal(meals + 1, needs.Meals);
        Assert.Equal(0, needs.Hunger);
        Assert.Equal(40 - CampaignWorld.TrailMealRest, needs.Fatigue);
        Assert.True(world.IsHalted(hero));
        Assert.True(world.IsBusy(hero));
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.TrailMealCooked && e.CharacterA == hero.Id);

        var writer = new SimWriter();
        world.Save(writer);
        var resumed = CampaignWorld.Create(setup);
        resumed.Load(new SimReader(writer.ToArray()));
        Character loaded = resumed.CharacterById(hero.Id)!;
        Assert.True(resumed.IsBusy(loaded));
        Assert.True(resumed.IsHalted(loaded));
        Assert.Equal(hero.ArriveTick, loaded.ArriveTick);
        Assert.Equal(amount - 1, resumed.WayfarerOf(hero.Id)!.Satchel[fish]);
        Assert.Equal(Hash(world), Hash(resumed));

        while (world.IsBusy(hero))
        {
            simulation.Step();
        }
        Assert.Equal(start + CampaignWorld.TrailMealHours * CampaignWorld.TicksPerHour, world.Tick);
        Submit(simulation, new HaltOnWayCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Halt = false });
        Assert.False(world.IsHalted(hero));
    }

    [Fact]
    public void AHeroHeldByBanditsCanContinueWhenSomeoneElseClearsTheCamp()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(7);
        CampaignWorld world = simulation.World;
        int w = FirstWayFrom(world, hero.Region);
        Way way = world.Ways[w];
        int to = way.Other(hero.Region);
        way.Camp = 6;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        Submit(simulation, new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Region = to });
        Wayfarer wayfarer = world.WayfarerOf(hero.Id)!;
        int deadline = hero.ArriveTick + 1;
        while (!wayfarer.Held && hero.TravelTo >= 0 && world.Tick < deadline)
        {
            simulation.Step();
        }

        Assert.True(wayfarer.Held);
        Assert.True(world.IsHalted(hero));
        Submit(simulation, new HaltOnWayCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Halt = false });
        Assert.True(wayfarer.Held);
        Assert.True(world.IsHalted(hero));

        // Another actor clears the camp while the hero is waiting.
        way.Camp = 0;
        simulation.Step();
        Assert.False(wayfarer.Held);
        Assert.False(world.IsHalted(hero));
        Assert.Equal(to, hero.TravelTo);

        // A voluntary stop is still respected on the now-safe road.
        Submit(simulation, new HaltOnWayCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Halt = true });
        Assert.True(world.IsHalted(hero));
        simulation.Step();
        Assert.True(world.IsHalted(hero));
        Submit(simulation, new HaltOnWayCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, Halt = false });
        int arrivalDeadline = hero.ArriveTick + CampaignWorld.TicksPerHour;
        while (hero.TravelTo >= 0 && world.Tick < arrivalDeadline)
        {
            simulation.Step();
        }

        Assert.Equal(to, hero.Region);
        Assert.Equal(-1, hero.TravelTo);
    }

    [Fact]
    public void AHuntFillsTheSatchelAndTheCatchSellsIntoTheTownsMarket()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(6);
        CampaignWorld world = simulation.World;
        hero.Set(Ability.Valour, 100);
        int w = FirstWayFrom(world, hero.Region);
        Way way = world.Ways[w];
        way.Game = 1000;
        int beast = Beast(world, w, b => !b.Spirit && !b.Night && b.Seasons.Count == 0);
        WildCreatureDef def = world.WildOf(way).Creatures[beast];
        Assert.Null(world.HuntObstacle(hero, w, beast));
        int game = way.Game;
        int kills = 0;
        for (int tries = 0; tries < 6 && kills == 0; tries++)
        {
            Submit(simulation, new HuntWildCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Way = w, Beast = beast });
            kills = world.WayfarerOf(hero.Id)!.Kills;
            Assert.Equal("busy", world.HuntObstacle(hero, w, beast));
            while (world.IsBusy(hero))
            {
                simulation.Step();
            }
        }

        Assert.True(kills > 0, "a hunter of valour 100 brings something down in six tries");
        Assert.True(way.Game < game);
        Wayfarer wayfarer = world.WayfarerOf(hero.Id)!;
        int c = world.CommodityIndexOf(def.Commodity);
        int caught = wayfarer.Satchel[c];
        Assert.True(caught >= def.Units);

        City city = world.CityAt(hero.Region)!;
        long stock = city.Stock[c];
        int silver = hero.Silver;
        int worth = world.CatchWorth(hero);
        Assert.Null(world.SellCatchObstacle(hero));
        Submit(simulation, new SellCatchCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++ });
        Assert.Equal(0, wayfarer.Carried);
        Assert.Equal(silver + worth, hero.Silver);
        Assert.Equal(stock + (caught * 1000L), city.Stock[c]);
        Assert.Equal("empty", world.SellCatchObstacle(hero));
    }

    [Fact]
    public void GatheringThinsTheWayAndRareThingsGrowOnlyWhereNobodyWalks()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(7);
        CampaignWorld world = simulation.World;
        int w = FirstWayFrom(world, hero.Region);
        Way way = world.Ways[w];
        int gather = world.WildOf(way).Gathers.ToList().FindIndex(g => g.Seasons.Count == 0 && !g.Rare);
        Assert.True(gather >= 0);
        int bounty = way.Bounty;
        Submit(simulation, new GatherWildCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Way = w, Gather = gather });
        Assert.True(way.Bounty < bounty);
        Assert.True(world.WayfarerOf(hero.Id)!.Carried > 0);

        // A beaten path has lost its rare things; a way left to the wilds keeps them.
        int rareWay = Enumerable.Range(0, world.Ways.Count).FirstOrDefault(i => world.WildOf(world.Ways[i]).Gathers.Any(g => g.Rare), -1);
        Assert.True(rareWay >= 0);
        int rare = world.WildOf(world.Ways[rareWay]).Gathers.ToList().FindIndex(g => g.Rare);
        hero.Region = world.Ways[rareWay].A;
        while (world.IsBusy(hero))
        {
            simulation.Step();
        }

        world.Ways[rareWay].Worn = 900;
        world.Ways[rareWay].Bounty = 1000;
        Assert.Equal("rare", world.GatherObstacle(hero, rareWay, rare));
        world.Ways[rareWay].Worn = 50;
        Assert.Null(world.GatherObstacle(hero, rareWay, rare));
    }

    [Fact]
    public void TheHerdLeavesABeatenPathForTheQuietestWayNextDoor()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.FromScenario(Content.Value, FiveContinents, 9));
        var simulation = new Simulation<CampaignWorld>(world);
        int busy = Enumerable.Range(0, world.Ways.Count).First(i => Neighbours(world, i).Count >= 2);
        foreach (int n in Neighbours(world, busy))
        {
            world.Ways[n].Worn = 900;
            world.Ways[n].Game = 0;
        }

        int quiet = Neighbours(world, busy)[0];
        world.Ways[quiet].Worn = 0;
        world.Ways[busy].Worn = 1000;
        world.Ways[busy].Game = 1000;
        for (int i = 0; i < CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
        }

        Assert.True(world.Ways[busy].Game < 1000);
        Assert.True(world.Ways[quiet].Game > 0, "the game drifted to the quiet way");
        Assert.True(world.WayPace(world.Ways[busy]) < world.WayPace(world.Ways[quiet]), "the beaten path is quicker");
    }

    [Fact]
    public void ABattleStrewsTheWaysAroundItWithLeavingsThatFadeInAMonth()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(8);
        CampaignWorld world = simulation.World;
        int w = FirstWayFrom(world, hero.Region);
        Assert.Equal("remains", world.GatherObstacle(hero, w, -1));
        world.Ways[w].Remains = 1000;
        Assert.Null(world.GatherObstacle(hero, w, -1));
        Submit(simulation, new GatherWildCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Way = w, Gather = -1 });
        Wayfarer wayfarer = world.WayfarerOf(hero.Id)!;
        Assert.True(wayfarer.Satchel[world.CommodityIndexOf(world.WildOf(world.Ways[w]).Remains!.Commodity)] > 0);
        for (int i = 0; i < CampaignWorld.TicksPerDay * (CampaignWorld.RemainsDays + 1); i++)
        {
            simulation.Step();
        }

        Assert.Equal(0, world.Ways[w].Remains);
    }

    [Fact]
    public void SparingASpiritBeastBlessesTheHeroAndSlayingOneCursesTheWay()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(10);
        CampaignWorld world = simulation.World;
        hero.Set(Ability.Valour, 100);
        hero.Set(Ability.Wisdom, 100);
        hero.Set(Ability.Charm, 100);
        (int w, int spirit) = SpiritWay(simulation, hero);
        Assert.True(w >= 0, "some wild way has its spirit about");
        int fame = hero.Fame;
        Submit(simulation, new HuntWildCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Way = w, Beast = spirit, Spare = true });
        Wayfarer wayfarer = world.WayfarerOf(hero.Id)!;
        Assert.False(world.SpiritAbout(w), "a spirit met is gone for the season");
        if (wayfarer.Spared > 0)
        {
            Assert.True(wayfarer.BlessedUntil > world.Day);
            Assert.True(hero.Fame > fame);
        }

        while (world.IsBusy(hero))
        {
            simulation.Step();
        }

        (int w2, int spirit2) = SpiritWay(simulation, hero);
        Assert.True(w2 >= 0);
        Assert.Null(world.HuntObstacle(hero, w2, spirit2));
        int cap = world.GameCapacity(world.Ways[w2]);
        Submit(simulation, new HuntWildCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Way = w2, Beast = spirit2 });

        if (wayfarer.Slain > 0)
        {
            Assert.True(world.Ways[w2].CursedUntil > world.Day);
            Assert.True(world.GameCapacity(world.Ways[w2]) < cap);
        }

        Assert.True(wayfarer.Spared + wayfarer.Slain > 0, "a hero of 100 in everything meets at least one of two spirits");
    }

    [Fact]
    public void FreshCatchSpoilsByTheDayAndSaltKeepsItLonger()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int _) = Hero(12);
        CampaignWorld world = simulation.World;
        int meat = world.CommodityIndexOf(ContentId.Parse("core:commodity/meat"));
        int salt = world.CommodityIndexOf(ContentId.Parse("core:commodity/salt"));
        int w = FirstWayFrom(world, hero.Region);
        world.Ways[w].Remains = 1000;
        Wayfarer wayfarer = WayfarerOf(simulation, hero, w);
        Array.Clear(wayfarer.Satchel);
        wayfarer.Satchel[meat] = 20;
        StepDays(simulation, 1);
        int unsalted = wayfarer.Satchel[meat];
        Assert.True(unsalted < 20);
        wayfarer.Satchel[meat] = 20;
        wayfarer.Satchel[salt] = 1;
        StepDays(simulation, 1);
        Assert.True(wayfarer.Satchel[meat] > unsalted, "salt keeps the meat");
    }

    [Fact]
    public void TheWildsRoundTripThroughSaveAndLoadAndRunOnTheSame()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Hero(13);
        CampaignWorld world = simulation.World;
        int w = FirstWayFrom(world, hero.Region);
        world.Ways[w].Remains = 700;
        Submit(simulation, new GatherWildCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence++, Way = w, Gather = -1 });
        StepDays(simulation, 2);
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 13, Hanmoe, Cheonwon));
        copy.Load(new SimReader(writer.ToArray()));
        Assert.Equal(Hash(world), Hash(copy));
        Assert.Equal(world.WayfarerOf(hero.Id)!.Satchel, copy.WayfarerOf(hero.Id)!.Satchel);
        var twin = new Simulation<CampaignWorld>(copy);
        for (int i = 0; i < CampaignWorld.TicksPerDay * 3; i++)
        {
            simulation.Step();
            twin.Step();
        }

        Assert.Equal(Hash(world), Hash(copy));
    }

    private static Wayfarer WayfarerOf(Simulation<CampaignWorld> simulation, Character hero, int way)
    {
        CampaignWorld world = simulation.World;
        if (world.WayfarerOf(hero.Id) is { } found)
        {
            return found;
        }

        Submit(simulation, new GatherWildCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 900, Way = way, Gather = -1 });
        return world.WayfarerOf(hero.Id)!;
    }

    /// <summary>A way with a daytime spirit beast about, the hero put at its end; the ways are made wild and the seasons turned until one shows.</summary>
    private static (int Way, int Beast) SpiritWay(Simulation<CampaignWorld> simulation, Character hero)
    {
        CampaignWorld world = simulation.World;
        for (int day = 0; day < 400; day++)
        {
            for (int i = 0; i < world.Ways.Count; i++)
            {
                world.Ways[i].Worn = 0;
                world.Ways[i].Game = 1000;
            }

            for (int i = 0; i < world.Ways.Count; i++)
            {
                int beast = world.WildOf(world.Ways[i]).Creatures.ToList().FindIndex(b => b.Spirit && !b.Night && b.Seasons.Count == 0);
                if (beast >= 0 && world.SpiritAbout(i))
                {
                    hero.Region = world.Ways[i].A;
                    hero.TravelTo = -1;
                    return (i, beast);
                }
            }

            StepDays(simulation, 1);
        }

        return (-1, -1);
    }

    private static List<int> Neighbours(CampaignWorld world, int index)
    {
        Way way = world.Ways[index];
        var found = new List<int>();
        foreach (int end in new[] { way.A, way.B })
        {
            foreach (int n in world.LinksOf(end))
            {
                int other = world.WayBetween(end, n);
                if (other >= 0 && other != index && !found.Contains(other))
                {
                    found.Add(other);
                }
            }
        }

        return found;
    }

    private static int Beast(CampaignWorld world, int way, Func<WildCreatureDef, bool> fits) =>
        world.WildOf(world.Ways[way]).Creatures.ToList().FindIndex(b => fits(b));

    private static int FirstWayFrom(CampaignWorld world, int region)
    {
        foreach (int n in world.LinksOf(region))
        {
            int w = world.WayBetween(region, n);
            if (w >= 0)
            {
                return w;
            }
        }

        throw new InvalidOperationException("no way out of the region");
    }

    private static int LandNeighbour(CampaignWorld world, int region) => world.LinksOf(region).First(n => !world.IsSea(n));

    private static (Simulation<CampaignWorld> Simulation, Character Hero, int Sequence) Hero(ulong seed)
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));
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
