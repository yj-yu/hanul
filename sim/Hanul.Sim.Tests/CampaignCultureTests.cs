using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignCultureTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    private static int _sequence;

    private static Simulation<CampaignWorld> Border(ulong seed = 7) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));

    private static ContentId Tradition(string name) => ContentId.Parse($"core:tradition/{name}");

    private static void Submit(Simulation<CampaignWorld> simulation, int player, SimCommand command)
    {
        simulation.Submit(command with { Tick = simulation.World.Tick, PlayerId = player, Sequence = _sequence++ });
        simulation.Step();
    }

    [Fact]
    public void EveryCourtStartsWithTheTraditionsOfItsCulture()
    {
        CampaignWorld world = Border().World;
        Assert.True(world.TraditionList.Count >= 30, "the world should have many traditions");
        for (int f = 0; f < world.Factions.Count; f++)
        {
            IReadOnlyList<int> kept = world.TraditionsOf(f);
            Assert.Equal(3, kept.Count);
            Assert.All(kept, t => Assert.Contains(world.Factions[f].Culture, world.TraditionList[t].StartCultures));
            Assert.Equal(0, world.CultureAgeOf(f));
            Assert.Equal(3, world.TraditionSlotsOf(f));
        }
    }

    [Fact]
    public void ATraditionActsOnTheRealmWhileItIsKept()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        int rites = world.TraditionIndexOf(Tradition("ancestral_rites"));
        Assert.True(world.Keeps(0, rites));
        int authority = world.RealmStatOf(0, RealmStat.Authority);
        Submit(simulation, 0, new DropTraditionCommand { Tradition = Tradition("ancestral_rites"), Tick = 0, PlayerId = 0, Sequence = 0 });
        Assert.False(world.Keeps(0, rites));
        Assert.Equal(authority - 1, world.RealmStatOf(0, RealmStat.Authority));
    }

    [Fact]
    public void AdoptingATraditionTakesAFreeSlotAndTheRulersRenown()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        Character ruler = world.RulerOf(0)!;
        int hearth = world.TraditionIndexOf(Tradition("open_hearth"));
        Assert.Equal(TraditionBlock.Slots, world.TraditionObstacle(0, hearth));

        Submit(simulation, 0, new DropTraditionCommand { Tradition = Tradition("ancestral_rites"), Tick = 0, PlayerId = 0, Sequence = 0 });
        ruler.Fame = 0;
        Assert.Equal(TraditionBlock.Renown, world.TraditionObstacle(0, hearth));
        Submit(simulation, 0, new AdoptTraditionCommand { Tradition = Tradition("open_hearth"), Tick = 0, PlayerId = 0, Sequence = 0 });
        Assert.False(world.Keeps(0, hearth));

        ruler.Fame = 300;
        int cost = world.TraditionCostOf(0, hearth);
        Submit(simulation, 0, new AdoptTraditionCommand { Tradition = Tradition("open_hearth"), Tick = 0, PlayerId = 0, Sequence = 0 });
        Assert.True(world.Keeps(0, hearth));
        Assert.Equal(300 - cost, ruler.Fame);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.TraditionAdopted && e.Value == hearth);

        // The slots are full again, and a tradition of the steppe needs steppe land as well.
        int riders = world.TraditionIndexOf(Tradition("horse_lords"));
        Assert.Equal(TraditionBlock.Ground, world.TraditionObstacle(0, riders));
        Assert.Equal(TraditionBlock.Slots, world.TraditionObstacle(0, world.TraditionIndexOf(Tradition("great_moot"))));
    }

    [Fact]
    public void LearningDoctrinesOpensANewAgeWithMoreSlots()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        int needed = world.AgeList[1].Doctrines;
        world.ForceDoctrines(0, needed);
        Assert.Equal(1, world.AgeEarnedBy(0));
        Assert.Equal(0, world.CultureAgeOf(0));
        for (int d = 0; d < CampaignWorld.CultureMonth; d++)
        {
            for (int t = 0; t < CampaignWorld.TicksPerDay; t++)
            {
                simulation.Step();
            }
        }

        Assert.Equal(1, world.CultureAgeOf(0));
        Assert.Equal(world.AgeList[1].Slots, world.TraditionSlotsOf(0));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.AgeReached && e.Faction == 0 && e.Value == 1);
    }

    [Fact]
    public void ACourtComesToAcceptTheForeignLandItRules()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        int region = Enumerable.Range(0, world.Regions.Count).First(r => !world.IsSea(r) && world.RegionData(r).Culture == Cheonwon && world.CapitalOf(1) != r);
        world.Regions[region].Owner = 0;
        Assert.Equal(CampaignWorld.ForeignCultureOrder, world.OrderBreakdownOf(region).Culture);
        Assert.Contains(Cheonwon, world.ForeignCulturesOf(0));

        for (int d = 0; d < CampaignWorld.CultureMonth; d++)
        {
            for (int t = 0; t < CampaignWorld.TicksPerDay; t++)
            {
                simulation.Step();
            }
        }

        if (world.Regions[region].Owner == 0)
        {
            Assert.True(world.AcceptanceOf(0, Cheonwon) > 0, "a month of rule should bring some acceptance");
        }

        world.ForceAcceptance(0, Cheonwon, CampaignWorld.FullAcceptance);
        world.Regions[region].Owner = 0;
        Assert.Equal(CampaignWorld.AcceptedCultureOrder, world.OrderBreakdownOf(region).Culture);
        Assert.Equal(CampaignWorld.FullAcceptance, world.AcceptanceOf(0, Hanmoe));
    }

    [Fact]
    public void AGovernorBornToTheLandSpeedsItsAcceptance()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        int region = Enumerable.Range(0, world.Regions.Count).First(r => !world.IsSea(r) && world.RegionData(r).Culture == Cheonwon && world.CapitalOf(1) != r);
        world.Regions[region].Owner = 0;
        while (world.Day % CampaignWorld.CultureMonth != CampaignWorld.CultureMonth - 2)
        {
            simulation.Step();
        }

        var writer = new SimWriter();
        world.Save(writer);
        var kin = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 7, Hanmoe, Cheonwon)));
        kin.World.Load(new SimReader(writer.ToArray()));

        foreach (CampaignWorld w in new[] { world, kin.World })
        {
            w.Regions[region].Owner = 0;
            foreach (Character person in w.People.Where(p => p.Governs == region))
            {
                person.Governs = -1;
            }
        }

        Character native = kin.World.People.First(p => p.IsAlive && p.Culture == Cheonwon && p.Governs < 0);
        native.Governs = region;
        Assert.True(kin.World.GovernedByKin(region));
        Assert.False(world.GovernedByKin(region));

        for (int t = 0; t < 2 * CampaignWorld.TicksPerDay; t++)
        {
            simulation.Step();
            kin.Step();
        }

        Assert.True(kin.World.AcceptanceOf(0, Cheonwon) > world.AcceptanceOf(0, Cheonwon), $"a native governor should speed acceptance ({kin.World.AcceptanceOf(0, Cheonwon)} vs {world.AcceptanceOf(0, Cheonwon)}, owner {world.Regions[region].Owner}/{kin.World.Regions[region].Owner}, day {world.Day}, held {world.RegionsHeld(0)})");
    }

    [Fact]
    public void ACourtSendsANativeToGovernANewlyHeldLand()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        int region = Enumerable.Range(0, world.Regions.Count).First(r => !world.IsSea(r) && world.RegionData(r).Culture == Cheonwon && world.CapitalOf(1) != r);
        world.Regions[region].Owner = 0;
        foreach (Character person in world.People.Where(p => p.Governs == region))
        {
            person.Governs = -1;
            person.Post = CharacterPost.Courtier;
        }

        Character native = world.People.First(p => p.IsAlive && p.Culture == Cheonwon && p.Post == CharacterPost.Courtier);
        native.Faction = 0;
        while (world.Tick % CampaignWorld.TicksPerDay != CampaignWorld.TicksPerHour * CampaignAi.CourtHour)
        {
            simulation.Step();
        }

        var ai = new CampaignAi(0, 0);
        AppointCommand? appoint = ai.Think(world).OfType<AppointCommand>().FirstOrDefault(c => c.Post == CharacterPost.Governor && c.Target == region);
        Assert.NotNull(appoint);
        Assert.True(world.CharacterById(appoint!.CharacterId)!.Culture == Cheonwon || native.Get(Ability.Governance) + native.Get(Ability.Wisdom) + 20
            < world.CharacterById(appoint.CharacterId)!.Get(Ability.Governance) + world.CharacterById(appoint.CharacterId)!.Get(Ability.Wisdom),
            "a native courtier is preferred unless another is far abler");
    }

    [Fact]
    public void ANativeGovernorOfAForeignCourtBowsToTheConqueror()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        int region = Enumerable.Range(0, world.Regions.Count).First(r => !world.IsSea(r) && world.Regions[r].Owner == 0 && world.RegionData(r).Culture == Hanmoe && world.CapitalOf(0) != r);
        world.Regions[region].Owner = 1;
        foreach (Character person in world.People.Where(p => p.Governs == region))
        {
            person.Governs = -1;
            person.Post = CharacterPost.Courtier;
        }

        Character native = world.People.First(p => p.IsAlive && p.Culture == Hanmoe && p.Post == CharacterPost.Courtier && p.Faction == 0 && !world.IsHero(p.Id)
            && world.RulerOf(0) is { } lord && p.Spouse != lord.Id && world.HouseOf(p) != world.HouseOf(lord));
        native.Faction = 1;
        native.Post = CharacterPost.Governor;
        native.Governs = region;
        native.Loyalty = 90;
        Assert.False(world.SubmitsToConqueror(native, region, 0), "a loyal governor holds to their lord");
        native.Loyalty = 30;
        Assert.True(world.SubmitsToConqueror(native, region, 0));

        world.ForceCapture(region, 0);
        if (native.Post == CharacterPost.Prisoner)
        {
            return; // taken in the fall, three times in ten
        }

        Assert.Equal(0, native.Faction);
        Assert.Equal(region, native.Governs);
        Assert.Equal(CharacterPost.Governor, native.Post);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.GovernorSubmitted && e.CharacterA == native.Id && e.Value == 1);
        WorldInvariants.Check(world, world.Day);
    }

    [Theory]
    [InlineData(5UL)]
    [InlineData(42UL)]
    public void TheWaysOfTheCulturesSurviveASnapshotAndAiCourtsTakeUpTraditions(ulong seed)
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.WorldWar(Content.Value, seed)));
        CampaignWorld world = simulation.World;
        var commanders = Enumerable.Range(0, world.Factions.Count).Select(f => new CampaignAi(f, f)).ToArray();
        for (int f = 0; f < world.Factions.Count; f++)
        {
            world.ForceDoctrines(f, world.AgeList[1].Doctrines);
            if (world.RulerOf(f) is { } ruler)
            {
                ruler.Fame += 200;
            }
        }

        int adopted = 0;
        for (int day = 0; day < 70; day++)
        {
            Run(simulation, commanders, 1);
            adopted += world.Events.Count(e => e.Kind == CampaignEventKind.TraditionAdopted);
            world.ClearEvents();
        }

        Assert.True(adopted >= 2, $"courts with a new slot and renown should take up traditions ({adopted})");
        WorldInvariants.Check(world, world.Day);

        var writer = new SimWriter();
        world.Save(writer);
        var copy = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.WorldWar(Content.Value, seed)));
        copy.World.Load(new SimReader(writer.ToArray()));
        Assert.Equal(Hash(world), Hash(copy.World));
        for (int f = 0; f < world.Factions.Count; f++)
        {
            Assert.Equal(world.TraditionsOf(f), copy.World.TraditionsOf(f));
            Assert.Equal(world.CultureAgeOf(f), copy.World.CultureAgeOf(f));
        }
    }

    private static void Run(Simulation<CampaignWorld> simulation, CampaignAi[] commanders, int days)
    {
        CampaignWorld world = simulation.World;
        int sequence = 0;
        for (int t = 0; t < days * CampaignWorld.TicksPerDay; t++)
        {
            foreach (PendingBattle battle in world.PendingBattles.ToArray())
            {
                simulation.Submit(CampaignBattles.FightHeadless(world, battle, 12000, -1, sequence++));
            }

            foreach (CampaignAi ai in commanders)
            {
                foreach (SimCommand command in ai.Think(world))
                {
                    simulation.Submit(command);
                }
            }

            simulation.Step();
        }
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
