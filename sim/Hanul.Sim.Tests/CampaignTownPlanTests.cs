using System.Text;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;
using Xunit.Abstractions;

namespace Hanul.Sim.Tests;

public sealed class CampaignTownPlanTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private readonly ITestOutputHelper _output;
    private static int _sequence;

    public CampaignTownPlanTests(ITestOutputHelper output)
    {
        _output = output;
    }

    private static Simulation<CampaignWorld> Border(ulong seed = 7) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));

    private static T Cmd<T>(CampaignWorld world, int player, T command)
        where T : SimCommand => command with { Tick = world.Tick, PlayerId = player, Sequence = _sequence++ };

    private static void Days(Simulation<CampaignWorld> simulation, int days)
    {
        for (int t = 0; t < days * CampaignWorld.TicksPerDay; t++)
        {
            simulation.Step();
        }
    }

    private static string Dump(CampaignWorld world, TownPlan plan)
    {
        var text = new StringBuilder();
        int[] occupied = plan.Occupancy(world.StructureList);
        for (int y = 0; y < plan.Height; y++)
        {
            for (int x = 0; x < plan.Width; x++)
            {
                int lot = occupied[y * plan.Width + x];
                if (lot > 0)
                {
                    TownLot standing = plan.LotById(lot - 1)!;
                    StructureDef def = world.StructureList[standing.Structure];
                    char c = def.Venue is { } venue ? (venue == "office" ? 'Q' : char.ToUpperInvariant(venue[0])) : def.Decor ? (def.Shape == StructureShape.Tree ? 't' : def.Shape == StructureShape.Field ? ',' : '*') : 'h';
                    text.Append(c);
                    continue;
                }

                text.Append(plan[x, y] switch
                {
                    TownTile.Road => '=',
                    TownTile.Lane => '-',
                    TownTile.Plaza => '#',
                    TownTile.Wall => '|',
                    TownTile.Tower => 'O',
                    TownTile.Gate => 'G',
                    TownTile.Water => '~',
                    TownTile.Bridge => 'b',
                    _ => '.',
                });
            }

            text.AppendLine();
        }

        return text.ToString();
    }

    [Fact]
    public void TownsAreDrawnTheSameEveryTime()
    {
        CampaignWorld a = Border().World;
        CampaignWorld b = Border().World;
        for (int r = 0; r < a.RegionCount; r++)
        {
            if (a.RegionData(r).Kind != RegionKind.Land)
            {
                continue;
            }

            Assert.Equal(Dump(a, a.TownPlanOf(r)), Dump(b, b.TownPlanOf(r)));
        }
    }

    [Fact]
    public void EveryCultureDrawsAWholeTown()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.FromScenario(Content.Value, ContentId.Parse("core:scenario/five_continents"), 11));
        var seen = new HashSet<ContentId>();
        for (int r = 0; r < world.RegionCount; r++)
        {
            Region data = world.RegionData(r);
            if (data.Kind != RegionKind.Land || !seen.Add(data.Culture))
            {
                continue;
            }

            TownPlan plan = world.TownPlanOf(r);
            _output.WriteLine($"{data.Id} ({data.Culture}, tier {world.TownTier(r)}, {plan.Lots.Count} lots)");
            _output.WriteLine(Dump(world, plan));
            AssertWhole(world, plan, r);
        }

        Assert.True(seen.Count >= 20, $"only {seen.Count} cultures on the map");
    }

    [Fact]
    public void EveryLayoutDrawsAWholeTownAtEverySize()
    {
        CampaignWorld world = Border().World;
        int seat = world.CapitalOf(0);
        foreach (int dev in new[] { 1, 3, 6, 10 })
        {
            world.RealmOf(seat).Development = dev;
            TownPlan plan = world.GenerateTown(seat);
            _output.WriteLine($"development {dev}: {plan.Width}x{plan.Height}, {plan.Lots.Count} lots");
            _output.WriteLine(Dump(world, plan));
            AssertWhole(world, plan, seat);
        }
    }

    private static void AssertWhole(CampaignWorld world, TownPlan plan, int region)
    {
        // Every venue the town needs stands, every door opens on a street, and every street joins the square.
        var venues = new HashSet<string>();
        foreach (TownLot lot in plan.Lots)
        {
            StructureDef def = world.StructureList[lot.Structure];
            if (def.Venue is { } venue)
            {
                venues.Add(venue);
            }

            if (!def.Decor)
            {
                (int w, int h) = TownPlan.Footprint(def.Width, def.Depth, lot.Facing);
                (int dx, int dy) = TownPlan.DoorTile(lot.X, lot.Y, w, h, lot.Facing);
                Assert.True(plan.InBounds(dx, dy) && TownPlan.IsStreet(plan[dx, dy]), $"{def.Id} at {lot.X},{lot.Y} has no street at its door");
            }
        }

        foreach (string needed in new[] { "tavern", "market", "office", "temple" })
        {
            Assert.Contains(needed, venues);
        }

        var seen = new bool[plan.Tiles.Length];
        var stack = new Stack<int>();
        stack.Push(plan.CenterY * plan.Width + plan.CenterX);
        while (stack.Count > 0)
        {
            int i = stack.Pop();
            if (seen[i] || !TownPlan.IsStreet(plan.Tiles[i]))
            {
                continue;
            }

            seen[i] = true;
            int x = i % plan.Width;
            int y = i / plan.Width;
            if (x > 0)
            {
                stack.Push(i - 1);
            }

            if (x < plan.Width - 1)
            {
                stack.Push(i + 1);
            }

            if (y > 0)
            {
                stack.Push(i - plan.Width);
            }

            if (y < plan.Height - 1)
            {
                stack.Push(i + plan.Width);
            }
        }

        int loose = 0;
        for (int i = 0; i < plan.Tiles.Length; i++)
        {
            if (TownPlan.IsStreet(plan.Tiles[i]) && !seen[i])
            {
                loose++;
            }
        }

        Assert.True(loose == 0, $"{loose} street tiles of {world.RegionData(region).Id} do not join the square");
    }

    [Fact]
    public void TheCourtRearrangesItsOwnTownAndPaysForIt()
    {
        Simulation<CampaignWorld> sim = Border();
        CampaignWorld world = sim.World;
        int seat = world.CapitalOf(0);
        int house = world.StructureIndexOf(ContentId.Parse("core:structure/house"));
        TownPlan before = world.TownPlanOf(seat);
        Assert.Null(world.KeptTownPlan(seat));

        // Find a free lot for a house facing a street.
        (int x, int y, Facing f) = FreeSpot(world, seat, house);
        world.Factions[0].Silver = 5000;
        int silver = world.Factions[0].Silver;
        Assert.Null(world.BuildObstacle(0, seat, house, x, y, f));
        Assert.Equal(TownObstacle.Owner, world.BuildObstacle(1, seat, house, x, y, f));
        sim.Submit(Cmd(world, 0, new BuildInTownCommand { Tick = 0, PlayerId = 0, Sequence = 0, Region = seat, Structure = world.StructureList[house].Id, X = x, Y = y, Facing = f }));
        sim.Step();
        TownPlan? kept = world.KeptTownPlan(seat);
        Assert.NotNull(kept);
        Assert.Equal(before.Lots.Count + 1, kept!.Lots.Count);
        Assert.True(world.Factions[0].Silver <= silver - world.StructureList[house].Cost + 50);

        // Clear the old homes to make room, then move the tavern and turn it; the venue cannot be pulled down.
        foreach (TownLot home in kept.Lots.Where(l => world.StructureList[l.Structure].Weight > 0 && l.Id != kept.Lots[^1].Id).ToList())
        {
            sim.Submit(Cmd(world, 0, new ClearInTownCommand { Tick = 0, PlayerId = 0, Sequence = 0, Region = seat, Lot = home.Id }));
        }

        sim.Step();
        TownLot tavern = kept.Lots.First(l => world.StructureList[l.Structure].Venue == "tavern");
        Assert.Equal(TownObstacle.Fixed, world.ClearObstacle(0, seat, tavern.Id));
        (int tx, int ty, Facing tf) = FreeSpot(world, seat, tavern.Structure, tavern.Id);
        sim.Submit(Cmd(world, 0, new MoveInTownCommand { Tick = 0, PlayerId = 0, Sequence = 0, Region = seat, Lot = tavern.Id, X = tx, Y = ty, Facing = tf }));
        sim.Step();
        Assert.Equal((tx, ty, tf), (tavern.X, tavern.Y, tavern.Facing));
        Assert.True(tavern.ByHand);

        // Pull the new house down again.
        TownLot built = kept.Lots[^1];
        Assert.Null(world.ClearObstacle(0, seat, built.Id));
        sim.Submit(Cmd(world, 0, new ClearInTownCommand { Tick = 0, PlayerId = 0, Sequence = 0, Region = seat, Lot = built.Id }));
        sim.Step();
        Assert.Null(kept.LotById(built.Id));
    }

    [Fact]
    public void AKeptTownSurvivesSaveAndLoadAndKeepsTheHash()
    {
        Simulation<CampaignWorld> sim = Border();
        CampaignWorld world = sim.World;
        int seat = world.CapitalOf(0);
        int well = world.StructureIndexOf(ContentId.Parse("core:structure/well"));
        (int x, int y, Facing f) = FreeSpot(world, seat, well);
        sim.Submit(Cmd(world, 0, new BuildInTownCommand { Tick = 0, PlayerId = 0, Sequence = 0, Region = seat, Structure = world.StructureList[well].Id, X = x, Y = y, Facing = f }));
        Days(sim, 9);
        Assert.NotNull(world.KeptTownPlan(seat));

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 7, Hanmoe, Cheonwon));
        copy.Load(new SimReader(writer.ToArray()));
        var a = new StateHasher();
        var b = new StateHasher();
        world.WriteHash(a);
        copy.WriteHash(b);
        Assert.Equal(a.Finish(), b.Finish());
        Assert.Equal(Dump(world, world.TownPlanOf(seat)), Dump(copy, copy.TownPlanOf(seat)));
    }

    [Fact]
    public void TownGrowthKeepsTheOldStreetsAndManagedLots()
    {
        Simulation<CampaignWorld> sim = Border();
        CampaignWorld world = sim.World;
        int seat = world.CapitalOf(0);
        City city = world.CityAt(seat)!;
        city.Tier = 1;
        int well = world.StructureIndexOf(ContentId.Parse("core:structure/well"));
        (int x, int y, Facing facing) = FreeSpot(world, seat, well);
        sim.Submit(Cmd(world, 0, new BuildInTownCommand
        {
            Tick = 0, PlayerId = 0, Sequence = 0, Region = seat, Structure = world.StructureList[well].Id, X = x, Y = y, Facing = facing,
        }));
        sim.Step();
        TownPlan previous = world.KeptTownPlan(seat)!;
        int wellId = previous.Lots[^1].Id;

        city.People[0] = 125000;
        city.Tier = 5;
        Days(sim, 9);
        TownPlan grown = world.KeptTownPlan(seat)!;
        Assert.True(grown.Width > previous.Width + 16);
        Assert.Equal((previous.CenterX, previous.CenterY, previous.Height), (grown.CenterX, grown.CenterY, grown.Height));
        for (int row = 0; row < previous.Height; row++)
        {
            Assert.Equal(previous.Tiles.AsSpan(row * previous.Width, previous.Width).ToArray(),
                grown.Tiles.AsSpan(row * grown.Width, previous.Width).ToArray());
        }
        TownLot oldWell = grown.LotById(wellId)!;
        Assert.True(oldWell.ByHand);
        Assert.Equal((x, y, facing), (oldWell.X, oldWell.Y, oldWell.Facing));
        Assert.Contains(grown.Lots, lot => lot.X >= previous.Width && !lot.ByHand);
        int exit = Enumerable.Range(1, grown.Height - 2)
            .First(row => grown[grown.Width - 1, row] == TownTile.Road);
        for (int roadX = previous.Width - 1; roadX < grown.Width; roadX++)
        {
            Assert.True(TownPlan.IsStreet(grown[roadX, exit]));
        }

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld copy = Border().World;
        copy.Load(new SimReader(writer.ToArray()));
        Assert.Equal(Dump(world, grown), Dump(copy, copy.TownPlanOf(seat)));
    }

    [Fact]
    public void AnExpandedCoastalTownCarriesItsShoreIntoTheNewDistrict()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.FromScenario(Content.Value, ContentId.Parse("core:scenario/five_continents"), 11));
        int region = Enumerable.Range(0, world.RegionCount)
            .First(r => world.RegionData(r).Port && world.CityAt(r) is not null);
        City city = world.CityAt(region)!;
        city.Tier = 1;
        TownPlan original = world.TownPlanOf(region);
        city.Tier = 2;
        TownPlan grown = world.TownPlanOf(region);
        Assert.Equal(original.Width + 16, grown.Width);
        Assert.Contains(Enumerable.Range(0, original.Height), y => original[original.Width - 1, y] == TownTile.Water);
        for (int y = 0; y < original.Height; y++)
        {
            if (original[original.Width - 1, y] == TownTile.Water)
            {
                for (int x = original.Width; x < grown.Width; x++)
                {
                    Assert.Equal(TownTile.Water, grown[x, y]);
                }
            }
        }
        Assert.Contains(grown.Lots, lot => lot.X >= original.Width);
        Assert.Equal(Dump(world, grown), Dump(world, world.GenerateTown(region)));
    }

    [Fact]
    public void AKeptTownRaisesWhatTheRealmBuilds()
    {
        Simulation<CampaignWorld> sim = Border();
        CampaignWorld world = sim.World;
        int seat = world.CapitalOf(0);
        int tree = world.StructureIndexOf(ContentId.Parse("core:structure/tree"));
        (int x, int y, Facing f) = FreeSpot(world, seat, tree);
        sim.Submit(Cmd(world, 0, new BuildInTownCommand { Tick = 0, PlayerId = 0, Sequence = 0, Region = seat, Structure = world.StructureList[tree].Id, X = x, Y = y, Facing = f }));
        sim.Step();
        TownPlan kept = world.KeptTownPlan(seat)!;
        int stable = world.StructureIndexOf(ContentId.Parse("core:structure/stable"));
        int stables = kept.Lots.Count(l => l.Structure == stable);

        // The realm raises a stud farm; within a few days a stable stands for it.
        int stud = -1;
        for (int b = 0; b < world.BuildingList.Count; b++)
        {
            if (world.BuildingList[b].Id.Value == "core:building/stud_farm")
            {
                stud = b;
            }
        }

        world.RealmOf(seat).Buildings.Add(stud);
        Days(sim, 5);
        Assert.Equal(stables + 1, kept.Lots.Count(l => l.Structure == stable));
    }

    private static (int X, int Y, Facing F) FreeSpot(CampaignWorld world, int region, int structure, int ignore = -1)
    {
        TownPlan plan = world.TownPlanOf(region);
        foreach (Facing f in new[] { Facing.South, Facing.North, Facing.East, Facing.West })
        {
            for (int y = 0; y < plan.Height; y++)
            {
                for (int x = 0; x < plan.Width; x++)
                {
                    string? why = ignore >= 0 ? world.MoveObstacle(0, region, ignore, x, y, f) : world.BuildObstacle(0, region, structure, x, y, f);
                    if (why is null && (ignore < 0 || (x, y) != (plan.LotById(ignore)!.X, plan.LotById(ignore)!.Y)))
                    {
                        return (x, y, f);
                    }
                }
            }
        }

        var reasons = new Dictionary<string, int>();
        for (int y = 0; y < plan.Height; y++)
        {
            for (int x = 0; x < plan.Width; x++)
            {
                string w = world.BuildObstacle(0, region, structure, x, y, Facing.South) ?? "ok";
                reasons[w] = reasons.GetValueOrDefault(w) + 1;
            }
        }

        throw new InvalidOperationException("no free spot: " + string.Join(", ", reasons.Select(p => $"{p.Key} {p.Value}")));
    }
}
