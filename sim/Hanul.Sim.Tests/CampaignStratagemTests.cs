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
/// Living rumours and stratagems: talk runs along roads and rides with armies, swells the farther it goes, and planted
/// talk works on the towns it reaches until someone sees through it; cunning drives plots that halt armies, burn their
/// food, turn generals and lay ambushes that tip the next battle; the AI uses all of it; and all of it hashes and saves.
/// </summary>
public sealed class CampaignStratagemTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void ContentGivesEveryStratagemAndTwistsOfEveryLevelAndTone()
    {
        CampaignWorld world = Border(1).World;
        foreach (WileKind kind in Enum.GetValues<WileKind>())
        {
            StratagemDef? def = world.StratagemOf(kind);
            Assert.NotNull(def);
            Assert.Equal(kind <= WileKind.Unrest, def!.Ploy);
        }

        for (int level = 1; level <= CampaignWorld.MaxTwist; level++)
        {
            foreach (TwistTone tone in Enum.GetValues<TwistTone>())
            {
                Assert.Contains(world.RumourTwists, t => t.Level == level && t.Tone == tone);
            }
        }
    }

    [Fact]
    public void TalkRunsAlongTheRoadsAndSwellsTheFartherItGoes()
    {
        Simulation<CampaignWorld> simulation = Border(2);
        CampaignWorld world = simulation.World;
        (int origin, int road) = RoadPair(world);
        Rumour rumour = world.StartRumour(RumourKind.Glory, -1, -1, origin, -1, 6)!;
        Assert.True(world.RumourKnownAt(rumour, origin));
        Assert.False(world.RumourKnownAt(rumour, road));
        Assert.Equal(0, world.TwistAt(rumour, origin));

        StepDays(simulation, CampaignWorld.RumourSpreadDays + 1);
        Assert.True(world.RumourKnownAt(rumour, road), "talk did not travel the road");

        rumour.Swell = 100;
        int far = Enumerable.Range(0, world.RegionCount).Where(r => world.Hops(origin, r) < 100).MaxBy(r => world.Hops(origin, r));
        Assert.Equal(1, world.TwistAt(rumour, road));
        Assert.Equal(Math.Min(CampaignWorld.MaxTwist, world.Hops(origin, far)), world.TwistAt(rumour, far));
        StepDays(simulation, CampaignWorld.RumourDays + 1);
        Assert.DoesNotContain(rumour, world.Rumours);
    }

    [Fact]
    public void AMarchingArmyCarriesFreshTalkAheadOfItself()
    {
        Simulation<CampaignWorld> simulation = Border(3);
        CampaignWorld world = simulation.World;
        Army army = world.Armies.First(a => a.IsAlive && !a.Militia && a.Node >= 0 && a.Faction == 0);
        int target = Enumerable.Range(0, world.RegionCount).Where(r => world.Hops(army.Node, r) is >= 3 and < 100 && world.Regions[r].Owner == 0)
            .DefaultIfEmpty(-1).First();
        if (target < 0)
        {
            target = Enumerable.Range(0, world.RegionCount).First(r => world.Hops(army.Node, r) is >= 2 and < 100);
        }

        simulation.Submit(new ArmyMoveCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, ArmyId = army.Id, Target = world.RegionData(target).Id });
        simulation.Step();
        Assert.NotEmpty(army.Path);
        int start = army.Node >= 0 ? army.Node : army.EdgeFrom;
        Rumour rumour = world.StartRumour(RumourKind.Stranger, -1, -1, start, -1, 6)!;

        // A day later the ring has not spread yet (it spreads every other day), but the army has carried it on.
        StepDays(simulation, 1);
        Assert.Equal(1, world.Day - rumour.Day);
        Assert.True(rumour.Regions.Count > 1, "the army carried nothing");
        Assert.Contains(rumour.Regions, r => world.Hops(start, r) == 1);
    }

    [Fact]
    public void ASlanderSinksTheSubjectsNameWhereverItIsTold()
    {
        Simulation<CampaignWorld> simulation = Border(4);
        CampaignWorld world = simulation.World;
        Character planter = Courtier(world, 0);
        Sharpen(planter);
        planter.Silver = 500;
        Character subject = Courtier(world, 1);
        subject.Fame = 40;
        subject.Set(Ability.Wisdom, 1);
        Assert.True(world.CunningOf(planter) >= world.StratagemOf(WileKind.Slander)!.Cunning);
        simulation.Submit(new StratagemCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, OwnerId = planter.Id, Kind = WileKind.Slander, Target = subject.Id });
        simulation.Step();
        // The court gave the order, so the treasury paid and the courtier's purse is untouched.
        Assert.Equal(500, planter.Silver);
        Rumour rumour = Assert.Single(world.Rumours, r => r.Kind == RumourKind.Slander);
        Assert.Equal(planter.Id, rumour.Planter);
        Assert.True(world.SeesThrough(planter, rumour));

        StepDays(simulation, 16);
        Assert.True(rumour.Regions.Count > 2 || rumour.Debunked, "the slander went nowhere");
        Assert.True(subject.Fame < 40 || rumour.Debunked, $"fame {subject.Fame}");
    }

    [Fact]
    public void APlantedRumourIsPaidForAndCannotBeRepeatedAtOnce()
    {
        Simulation<CampaignWorld> simulation = Border(5);
        CampaignWorld world = simulation.World;
        Character ruler = world.RulerOf(0)!;
        Sharpen(ruler);
        Character subject = world.RulerOf(1)!;
        int treasury = world.Factions[0].Silver = 1000;
        simulation.Submit(new StratagemCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, OwnerId = ruler.Id, Kind = WileKind.Slander, Target = subject.Id });
        simulation.Step();
        Assert.Contains(world.Rumours, r => r.Kind == RumourKind.Slander && r.Planter == ruler.Id);
        Assert.True(world.Factions[0].Silver < treasury, "the court did not pay");
        Assert.Equal("cooldown", world.StratagemObstacle(ruler, WileKind.Praise, ruler.Id, court: 0));

        // Someone of dull wits cannot try what asks for cunning.
        Character dull = Courtier(world, 0);
        dull.Set(Ability.Wisdom, 1);
        dull.Set(Ability.Charm, 1);
        dull.Silver = 500;
        Assert.Equal("cunning", world.StratagemObstacle(dull, WileKind.Provoke, 1, 0));
    }

    [Fact]
    public void AProvocationSoursTheInsultedCourt()
    {
        Simulation<CampaignWorld> simulation = Border(6);
        CampaignWorld world = simulation.World;
        Character planter = Courtier(world, 0);
        Sharpen(planter);
        planter.Silver = 500;
        PlantAtTheBorder(world, planter, 1);
        int before = world.OpinionOf(1, 0);
        simulation.Submit(new StratagemCommand { Tick = world.Tick, PlayerId = 1, Sequence = 0, OwnerId = planter.Id, Kind = WileKind.Provoke, Target = 1, Other = 0 });
        simulation.Step();
        Assert.DoesNotContain(world.Rumours, r => r.Kind == RumourKind.Provoke);

        // A court acts through its own people: the court's player may order any grown member of it, and no one else's.
        simulation.Submit(new StratagemCommand { Tick = world.Tick, PlayerId = 0, Sequence = 1, OwnerId = planter.Id, Kind = WileKind.Provoke, Target = 1, Other = 0 });
        simulation.Step();
        Rumour rumour = Assert.Single(world.Rumours, r => r.Kind == RumourKind.Provoke);
        Assert.Equal(1, rumour.Target);
        Assert.Equal(0, rumour.Faction);
        StepDays(simulation, 14);
        Assert.True(rumour.Effect > 0 || rumour.Debunked, "the tale never reached the insulted court");
        if (!rumour.Debunked)
        {
            Assert.True(world.OpinionOf(1, 0) < before + 5, $"opinion {before} -> {world.OpinionOf(1, 0)}");
        }

        Assert.InRange(rumour.Effect, 0, CampaignWorld.MaxProvocation);
    }

    [Fact]
    public void UnrestShakesTheOrderOfTheTargetCourtsTowns()
    {
        Simulation<CampaignWorld> simulation = Border(7);
        CampaignWorld world = simulation.World;
        Character planter = Courtier(world, 0);
        Sharpen(planter);
        planter.Silver = 500;
        PlantAtTheBorder(world, planter, 1);
        world.BeginStratagem(planter, WileKind.Unrest, 1, -1, -1);
        Rumour rumour = Assert.Single(world.Rumours, r => r.Kind == RumourKind.Unrest);
        StepDays(simulation, 12);
        Assert.True(rumour.Effect > 0 || rumour.Debunked, "no town of the court heard it");
        Assert.InRange(rumour.Effect, 0, CampaignWorld.MaxUnrest);
    }

    [Fact]
    public void FalseOrdersHaltAnArmyThatThenTakesNoNewOrders()
    {
        for (ulong seed = 10; seed < 30; seed++)
        {
            Simulation<CampaignWorld> simulation = Border(seed);
            CampaignWorld world = simulation.World;
            if (!world.AtWar(0, 1))
            {
                continue;
            }

            (Army foe, Character general) = FieldArmy(world, 1);
            general.Set(Ability.Wisdom, 1);
            general.Set(Ability.Charm, 1);
            Character plotter = Courtier(world, 0);
            Sharpen(plotter);
            plotter.Silver = 500;
            plotter.Region = foe.Node;
            Assert.Null(world.StratagemObstacle(plotter, WileKind.FalseOrders, foe.Id));
            Assert.True(world.StratagemOdds(plotter, WileKind.FalseOrders, foe.Id) >= 80);
            world.BeginStratagem(plotter, WileKind.FalseOrders, foe.Id, -1, -1);
            Plot plot = Assert.Single(world.Plots);
            var events = new List<CampaignEvent>();
            for (int day = 0; day <= plot.Days + 1 && world.Plots.Count > 0; day++)
            {
                plotter.Region = foe.Node >= 0 ? foe.Node : plotter.Region;
                StepDays(simulation, 1, events);
            }

            if (!events.Any(e => e.Kind == CampaignEventKind.StratagemSucceeded))
            {
                continue;
            }

            Assert.True(world.IsDazed(foe));
            Assert.Empty(foe.Path);
            int away = Enumerable.Range(0, world.RegionCount).First(r => world.Hops(foe.Node, r) is >= 1 and < 100);
            simulation.Submit(new ArmyMoveCommand { Tick = world.Tick, PlayerId = 1, Sequence = 0, ArmyId = foe.Id, Target = world.RegionData(away).Id });
            simulation.Step();
            Assert.Empty(foe.Path);
            Assert.Contains(world.Rumours, r => r.Kind == RumourKind.Misled);
            return;
        }

        Assert.Fail("false orders never worked");
    }

    [Fact]
    public void FiredSuppliesHalveAnArmysFoodAndSetTonguesWagging()
    {
        for (ulong seed = 30; seed < 50; seed++)
        {
            Simulation<CampaignWorld> simulation = Border(seed);
            CampaignWorld world = simulation.World;
            if (!world.AtWar(0, 1))
            {
                continue;
            }

            (Army foe, Character general) = FieldArmy(world, 1);
            general.Set(Ability.Wisdom, 1);
            Character plotter = Courtier(world, 0);
            Sharpen(plotter);
            plotter.Silver = 500;
            plotter.Region = foe.Node;
            Assert.Null(world.StratagemObstacle(plotter, WileKind.Sabotage, foe.Id));
            Assert.True(world.StratagemOdds(plotter, WileKind.Sabotage, foe.Id) >= 80, $"odds {world.StratagemOdds(plotter, WileKind.Sabotage, foe.Id)}");
            world.BeginStratagem(plotter, WileKind.Sabotage, foe.Id, -1, -1);
            var events = new List<CampaignEvent>();
            for (int day = 0; day <= world.StratagemOf(WileKind.Sabotage)!.Days + 1 && world.Plots.Count > 0; day++)
            {
                plotter.Region = foe.Node >= 0 ? foe.Node : plotter.Region;
                foe.Food = Numerics.Fix64.FromInt(20);
                StepDays(simulation, 1, events);
            }

            Assert.Empty(world.Plots);
            if (!events.Any(e => e.Kind == CampaignEventKind.StratagemSucceeded))
            {
                continue;
            }

            Assert.True(foe.Food.FloorToInt() <= 10, $"food {foe.Food.FloorToInt()}");
            Assert.Contains(world.Rumours, r => r.Kind == RumourKind.Burned);
            return;
        }

        Assert.Fail("the supplies never burned");
    }

    [Fact]
    public void AnAmbushLiftsTheLayersSpiritAndShakesTheFoesAndTheSharperGeneralFindsAnOpening()
    {
        for (ulong seed = 50; seed < 70; seed++)
        {
            Simulation<CampaignWorld> simulation = Border(seed);
            CampaignWorld world = simulation.World;
            if (!world.AtWar(0, 1))
            {
                continue;
            }

            (Army mine, Character general) = FieldArmy(world, 0);
            (Army foe, Character theirs) = FieldArmy(world, 1);
            Sharpen(general);
            general.Silver = 500;
            theirs.Set(Ability.Wisdom, 1);
            theirs.Set(Ability.Charm, 1);
            int region = mine.Node;
            Assert.Null(world.StratagemObstacle(general, WileKind.Ambush, region));
            int before = world.SpiritOf(mine, 1, region).Wiles;
            Assert.Equal(0, before);
            Assert.True(world.SpiritOf(mine, 1, region, foe).Wiles >= 2, "the sharper general found no opening");
            Assert.Equal(0, world.SpiritOf(foe, 0, region, mine).Wiles);

            world.BeginStratagem(general, WileKind.Ambush, region, -1, -1);
            var events = new List<CampaignEvent>();
            StepDays(simulation, world.StratagemOf(WileKind.Ambush)!.Days + 1, events);
            if (!events.Any(e => e.Kind == CampaignEventKind.StratagemSucceeded) || mine.Node != region)
            {
                continue;
            }

            Assert.NotNull(world.AmbushOf(0, region));
            Assert.Equal(CampaignWorld.AmbushSpirit, world.SpiritOf(mine, 1, region).Wiles);
            Assert.Equal(-CampaignWorld.AmbushShock, world.SpiritOf(foe, 0, region).Wiles);
            return;
        }

        Assert.Fail("no ambush was ever laid");
    }

    [Fact]
    public void AWaveringGeneralIsWonOverAndDiscordCoolsAnother()
    {
        bool defected = false;
        bool discord = false;
        for (ulong seed = 70; seed < 100 && !(defected && discord); seed++)
        {
            Simulation<CampaignWorld> simulation = Border(seed);
            CampaignWorld world = simulation.World;
            Character ruler = world.RulerOf(0)!;
            Sharpen(ruler);
            world.Factions[0].Silver = 1000;
            List<Character> theirs = world.People.Where(p => p.IsAlive && p.Faction == 1 && p.Post is CharacterPost.Courtier or CharacterPost.General
                && p.IsAdultAt(world.Day, world.DaysPerYear) && !p.HasTrait(CharacterTrait.Loyal) && !world.People.Any(k => k.Id == world.RulerOf(1)!.Id && (k.Id == p.Father || k.Id == p.Mother || p.Id == k.Father || p.Id == k.Mother))).ToList();
            if (theirs.Count < 2)
            {
                continue;
            }

            Character turncoat = theirs[0];
            Character doubter = theirs[1];
            foreach (Character person in new[] { turncoat, doubter })
            {
                person.Set(Ability.Wisdom, 1);
                person.Loyalty = CampaignWorld.LeavingLoyalty + 15;
            }

            int lord = world.RulerOf(1)!.Id;
            int liked = doubter.RelationWith(lord);
            simulation.Submit(new StratagemCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, OwnerId = ruler.Id, Kind = WileKind.Defect, Target = turncoat.Id });
            simulation.Submit(new StratagemCommand { Tick = world.Tick, PlayerId = 0, Sequence = 1, OwnerId = ruler.Id, Kind = WileKind.Discord, Target = doubter.Id });
            simulation.Step();
            if (world.Plots.Count != 2)
            {
                continue;
            }

            var events = new List<CampaignEvent>();
            for (int day = 0; day < 30 && world.Plots.Count > 0; day++)
            {
                turncoat.Loyalty = Math.Max(turncoat.Loyalty, CampaignWorld.LeavingLoyalty + 15);
                StepDays(simulation, 1, events);
            }

            if (events.Any(e => e.Kind == CampaignEventKind.Defected && e.CharacterA == turncoat.Id))
            {
                Assert.Equal(0, turncoat.Faction);
                defected = true;
            }

            if (events.Any(e => e.Kind == CampaignEventKind.StratagemSucceeded && e.Value == (int)WileKind.Discord))
            {
                Assert.True(doubter.RelationWith(lord) < liked, "discord did not cool the bond");
                discord = true;
            }
        }

        Assert.True(defected, "nobody was ever won over");
        Assert.True(discord, "discord never took");
    }

    [Fact]
    public void AiCourtsAtWarUseStratagemsAndTheWorldStaysWhole()
    {
        Simulation<CampaignWorld> simulation = Border(9);
        CampaignWorld world = simulation.World;
        var commanders = new List<CampaignAi> { new(0, 0), new(1, 1) };
        int sequence = 0;
        var events = new List<CampaignEvent>();
        for (int ran = 0; ran < 150 * CampaignWorld.TicksPerDay; ran++)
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
            events.AddRange(world.Events);
            world.ClearEvents();
        }

        Assert.Contains(events, e => e.Kind is CampaignEventKind.RumourPlanted or CampaignEventKind.StratagemStarted);
        foreach (Plot plot in world.Plots)
        {
            Assert.True(world.CharacterById(plot.Owner)!.IsAlive);
        }

        foreach (Rumour rumour in world.Rumours)
        {
            Assert.Contains(rumour.Region, rumour.Regions);
            Assert.True(rumour.Regions.SequenceEqual(rumour.Regions.OrderBy(r => r)), "told regions out of order");
            Assert.InRange(rumour.Swell, 0, 100);
        }

        Assert.All(world.Factions, f => Assert.True(f.Silver >= 0, $"{f.Index} silver {f.Silver}"));
    }

    [Fact]
    public void StratagemsAndPlantedTalkSaveLoadAndHashTheSame()
    {
        Simulation<CampaignWorld> simulation = Border(11);
        CampaignWorld world = simulation.World;
        Character planter = Courtier(world, 0);
        Sharpen(planter);
        planter.Silver = 900;
        world.BeginStratagem(planter, WileKind.Slander, world.RulerOf(1)!.Id, -1, -1);
        Character other = Courtier(world, 1);
        world.BeginStratagem(world.RulerOf(0)!, WileKind.Discord, other.Id, -1, -1);
        StepDays(simulation, 3);
        Assert.NotEmpty(world.Plots);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 11, Hanmoe, Cheonwon));
        copy.Load(new SimReader(writer.ToArray()));
        Assert.Equal(Hash(world), Hash(copy));
        Assert.Equal(world.Plots.Count, copy.Plots.Count);
        Assert.Equal(world.Rumours.Sum(r => r.Regions.Count), copy.Rumours.Sum(r => r.Regions.Count));

        var twin = new Simulation<CampaignWorld>(copy);
        StepDays(simulation, 20);
        StepDays(twin, 20);
        Assert.Equal(Hash(world), Hash(copy));
    }

    // ---------------------------------------------------------------- helpers

    private static (int Origin, int Road) RoadPair(CampaignWorld world)
    {
        for (int r = 0; r < world.RegionCount; r++)
        {
            foreach (int to in world.LinksOf(r))
            {
                if (world.IsRoad(r, to))
                {
                    return (r, to);
                }
            }
        }

        throw new InvalidOperationException("no road in the scenario");
    }

    /// <summary>Puts the planter in their own court's region nearest the other court, so the talk soon crosses the border.</summary>
    private static void PlantAtTheBorder(CampaignWorld world, Character planter, int other)
    {
        int best = -1;
        int hops = int.MaxValue;
        for (int r = 0; r < world.RegionCount; r++)
        {
            if (world.Regions[r].Owner != planter.Faction)
            {
                continue;
            }

            for (int t = 0; t < world.RegionCount; t++)
            {
                if (world.Regions[t].Owner == other && world.Hops(r, t) < hops)
                {
                    hops = world.Hops(r, t);
                    best = r;
                }
            }
        }

        planter.Region = best;
    }

    private static void Sharpen(Character person)
    {
        person.Set(Ability.Wisdom, 100);
        person.Set(Ability.Charm, 100);
    }

    private static Character Courtier(CampaignWorld world, int faction) =>
        world.People.First(p => p.IsAlive && p.Faction == faction && p.Post == CharacterPost.Courtier && p.IsAdultAt(world.Day, world.DaysPerYear));

    private static (Army Army, Character General) FieldArmy(CampaignWorld world, int faction)
    {
        Army army = world.Armies.Where(a => a.IsAlive && a.Faction == faction && !a.Militia && a.General >= 0 && a.Node >= 0)
            .OrderByDescending(a => a.Strength).ThenBy(a => a.Id).First();
        return (army, world.People[army.General]);
    }

    private static Simulation<CampaignWorld> Border(ulong seed) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));

    private static void StepDays(Simulation<CampaignWorld> simulation, int days, List<CampaignEvent>? events = null)
    {
        for (int i = 0; i < days * CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
            events?.AddRange(simulation.World.Events);
            simulation.World.ClearEvents();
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
