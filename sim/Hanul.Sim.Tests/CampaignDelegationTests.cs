using Hanul.Shared.Orders;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>Delegation and spoken orders: armies handed to the court's AI, and sentences read into orders.</summary>
public sealed class CampaignDelegationTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void OnlyTheArmiesHandedOverAreCommandedByTheAi()
    {
        var simulation = new Simulation<CampaignWorld>(Border(41));
        CampaignWorld world = simulation.World;
        List<Army> mine = Mine(world, 0);
        Assert.True(mine.Count >= 2, "need two armies");
        Army handed = mine[0];
        simulation.Submit(new DelegateArmyCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, ArmyId = handed.Id, Delegated = true });
        simulation.Step();
        Assert.True(handed.Delegated);

        // Another court cannot hand over or take back someone else's army.
        simulation.Submit(new DelegateArmyCommand { Tick = world.Tick, PlayerId = 1, Sequence = 0, ArmyId = handed.Id, Delegated = false });
        simulation.Step();
        Assert.True(handed.Delegated);

        CampaignAi ai = CampaignAi.ForDelegated(0, 0);
        var touched = new HashSet<int>();
        for (int i = 0; i < 6 * CampaignWorld.TicksPerDay; i++)
        {
            foreach (SimCommand command in ai.Think(world))
            {
                Assert.True(command is ArmyMoveCommand or ArmyHaltCommand or ArmyRaidCommand or ArmyPursueCommand or ArmyMergeCommand, command.GetType().Name);
                touched.Add(command switch
                {
                    ArmyMoveCommand m => m.ArmyId,
                    ArmyHaltCommand h => h.ArmyId,
                    ArmyRaidCommand r => r.ArmyId,
                    ArmyPursueCommand p => p.ArmyId,
                    ArmyMergeCommand g => g.ArmyId,
                    _ => -1,
                });
                simulation.Submit(command);
            }

            simulation.Step();
        }

        Assert.All(touched, id => Assert.Equal(handed.Id, id));
    }

    [Fact]
    public void CourtAppointmentsRequireTheirOwnDelegation()
    {
        const int faction = 0;
        var simulation = new Simulation<CampaignWorld>(Border(41));
        CampaignWorld world = simulation.World;
        int courtTick = CampaignAi.CourtHour * CampaignWorld.TicksPerHour;
        while (world.Tick < courtTick)
            simulation.Step();

        Army army = Mine(world, faction).First(candidate => candidate.State == ArmyState.Idle && candidate.Node >= 0
            && world.Regions[candidate.Node].Owner == faction);
        army.General = -1;
        CampaignAi aide = CampaignAi.ForDelegated(faction, faction);
        Assert.DoesNotContain(aide.Think(world), order => order is AppointCommand);
        aide.Delegation = CampaignDelegation.Realm | CampaignDelegation.Diplomacy;
        Assert.DoesNotContain(aide.Think(world), order => order is AppointCommand);
        aide.Delegation = CampaignDelegation.Court;
        var orders = aide.Think(world).ToArray();
        Assert.Contains(orders, order => order is AppointCommand
            { Post: CharacterPost.General, Target: var target } && target == army.Id);
        Assert.All(orders, order => Assert.Equal(faction, order.PlayerId));
        Assert.DoesNotContain(orders, order => order is ArmyMoveCommand);
    }

    [Fact]
    public void AppointedStewardsWeighTheSamePublicOrderDifferentlyAndExplainTheTax()
    {
        const int faction = 0;
        var sim = new Simulation<CampaignWorld>(Border(41));
        CampaignWorld world = sim.World;
        int court = CampaignAi.CourtHour * CampaignWorld.TicksPerHour;
        while (world.Tick < court)
            sim.Step();
        for (int site = 0; site < world.RegionCount; site++)
        {
            if (world.Regions[site].Owner == faction)
                world.RealmOf(site).Order = 40;
        }
        world.RealmOfFaction(faction).Tax = TaxLevel.High;

        CampaignAi cautious = CampaignAi.ForDelegated(faction, faction);
        cautious.Delegation = CampaignDelegation.Realm;
        cautious.Steward = new AdvisorProfile(56, -14, 85);
        TaxCommand cut = Assert.Single(cautious.Think(world).OfType<TaxCommand>());
        Assert.Equal(TaxLevel.Low, cut.Level);
        Assert.Equal(new StewardAdvice(StewardAdviceKind.Tax, court, -1, 40, cautious.Steward.Value.LowTaxOrder, cut.Level),
            cautious.LatestStewardAdvice);

        CampaignAi bold = CampaignAi.ForDelegated(faction, faction);
        bold.Delegation = CampaignDelegation.Realm;
        bold.Steward = new AdvisorProfile(81, 13, 49);
        TaxCommand steady = Assert.Single(bold.Think(world).OfType<TaxCommand>());
        Assert.Equal(TaxLevel.Normal, steady.Level);
        Assert.Equal(TaxLevel.Normal, bold.LatestStewardAdvice?.Tax);
    }

    [Fact]
    public void SkillTemperAndLoyaltyAllChangeThePolicy()
    {
        var neutral = new AdvisorProfile(50, 0, 50);
        Assert.NotEqual(neutral.RetreatMorale, (neutral with { Skill = 82 }).RetreatMorale);
        Assert.NotEqual(neutral.RetreatMorale, (neutral with { Temper = -8 }).RetreatMorale);
        Assert.NotEqual(neutral.RetreatMorale, (neutral with { Loyalty = 85 }).RetreatMorale);
        Assert.NotEqual(neutral.LowTaxOrder, (neutral with { Skill = 82 }).LowTaxOrder);
        Assert.NotEqual(neutral.LowTaxOrder, (neutral with { Temper = -8 }).LowTaxOrder);
        Assert.NotEqual(neutral.LowTaxOrder, (neutral with { Loyalty = 85 }).LowTaxOrder);
    }

    [Fact]
    public void AHandedOverArmySurvivesASaveAndChangesTheHash()
    {
        var simulation = new Simulation<CampaignWorld>(Border(42));
        CampaignWorld world = simulation.World;
        Army army = Mine(world, 0)[0];
        simulation.Submit(new DelegateArmyCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, ArmyId = army.Id, Delegated = true });
        simulation.Step();
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = Border(42);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Army copy = restored.Armies.First(a => a.Id == army.Id);
        Assert.True(copy.Delegated);
        copy.Delegated = false;
        Assert.NotEqual(Hash(world), Hash(restored));
    }

    [Fact]
    public void PlainSentencesBecomeOrders()
    {
        CampaignWorld world = Border(43);
        List<Army> mine = Mine(world, 0);
        Army first = mine[0];
        int target = Enumerable.Range(0, world.RegionCount).First(r => world.Regions[r].Owner == 1);
        string place = world.RegionData(target).Names.Ko;
        string general = world.CharacterById(first.General)!.Name;
        IEnumerable<string> Regions(int r) => new[] { world.RegionData(r).Names.Ko, world.RegionData(r).Names.En };
        IEnumerable<string> People(int p) => world.CharacterById(p) is { } c ? new[] { c.Name } : Array.Empty<string>();

        List<Order> march = OrderParser.Parse(world, 0, $"{general}, {place}(으)로 진군하라", Regions, People);
        Order order = Assert.Single(march);
        Assert.Equal(OrderVerb.March, order.Verb);
        Assert.Equal(first.Id, order.ArmyId);
        Assert.Equal(target, order.Region);

        List<Order> english = OrderParser.Parse(world, 0, $"Attack {world.RegionData(target).Names.En}!", Regions, People);
        Assert.Equal(target, Assert.Single(english).Region);

        List<Order> halt = OrderParser.Parse(world, 0, "모두 멈춰라", Regions, People);
        Assert.Equal(mine.Count(a => a.State != ArmyState.InBattle), halt.Count);
        Assert.All(halt, o => Assert.Equal(OrderVerb.Halt, o.Verb));

        List<Order> handed = OrderParser.Parse(world, 0, "나머지는 알아서 해", Regions, People);
        Assert.Equal(mine.Count, handed.Count);
        Assert.All(handed, o => Assert.Equal(OrderVerb.Delegate, o.Verb));

        Assert.Empty(OrderParser.Parse(world, 0, "오늘 날씨 좋네", Regions, People));

        int sequence = 5;
        List<SimCommand> commands = OrderParser.Commands(world, order, playerId: 0, ref sequence);
        ArmyMoveCommand move = Assert.IsType<ArmyMoveCommand>(Assert.Single(commands));
        Assert.Equal(world.RegionData(target).Id, move.Target);
        Assert.Equal(6, sequence);
    }

    [Theory]
    [InlineData("I am afraid of the weather")]
    [InlineData("Our troops are unstoppable")]
    [InlineData("We are awaiting news")]
    [InlineData("That was a mistake")]
    public void EnglishWordFragmentsDoNotBecomeArmyOrders(string text)
    {
        CampaignWorld world = Border(43);
        Assert.Empty(OrderParser.Parse(world, 0, text, _ => Array.Empty<string>(), _ => Array.Empty<string>()));
    }

    [Theory]
    [InlineData("All armies, HALT!", OrderVerb.Halt)]
    [InlineData("Please raid.", OrderVerb.Raid)]
    [InlineData("Afraid? Raid!", OrderVerb.Raid)]
    [InlineData("Take back.", OrderVerb.Recall)]
    [InlineData("모두 멈춰라", OrderVerb.Halt)]
    public void WholeEnglishWordsAndKoreanStemsStillBecomeOrders(string text, OrderVerb verb)
    {
        CampaignWorld world = Border(43);
        List<Order> orders = OrderParser.Parse(world, 0, text, _ => Array.Empty<string>(), _ => Array.Empty<string>());
        Assert.NotEmpty(orders);
        Assert.All(orders, order => Assert.Equal(verb, order.Verb));
    }

    [Fact]
    public void SmallArmiesDoesNotSelectEveryArmy()
    {
        CampaignWorld world = Border(43);
        List<Army> mine = Mine(world, 0);
        Assert.True(mine.Count >= 2);
        IEnumerable<string> Regions(int r) => r == 0 ? new[] { "Testhaven" } : Array.Empty<string>();

        Order single = Assert.Single(OrderParser.Parse(world, 0, "Small armies, march to Testhaven", Regions, _ => Array.Empty<string>()));
        Assert.Equal(OrderVerb.March, single.Verb);
        Assert.Equal(0, single.Region);
        List<Order> all = OrderParser.Parse(world, 0, "All armies, march to Testhaven", Regions, _ => Array.Empty<string>());
        Assert.Equal(mine.Select(a => a.Id), all.Select(o => o.ArmyId));
    }

    [Fact]
    public void EnglishPlaceFragmentsDoNotTriggerAnImplicitMarch()
    {
        CampaignWorld world = Border(43);
        IEnumerable<string> Regions(int r) => r == 0 ? new[] { "West" } : Array.Empty<string>();

        Assert.Empty(OrderParser.Parse(world, 0, "We are westward bound", Regions, _ => Array.Empty<string>()));
        Order march = Assert.Single(OrderParser.Parse(world, 0, "March to West!", Regions, _ => Array.Empty<string>()));
        Assert.Equal(OrderVerb.March, march.Verb);
        Assert.Equal(0, march.Region);
    }

    [Fact]
    public void EnglishNameFragmentsDoNotNarrowAnArmyOrder()
    {
        CampaignWorld world = Border(43);
        List<Army> mine = Mine(world, 0);
        Assert.True(mine.Count >= 2);
        IEnumerable<string> People(int p) => p == mine[0].General ? new[] { "Ash" } : Array.Empty<string>();

        List<Order> all = OrderParser.Parse(world, 0, "All armies ashore, halt!", _ => Array.Empty<string>(), People);
        Assert.Equal(mine.Select(a => a.Id), all.Select(o => o.ArmyId));
        Order named = Assert.Single(OrderParser.Parse(world, 0, "Ash, halt!", _ => Array.Empty<string>(), People));
        Assert.Equal(mine[0].Id, named.ArmyId);
        Assert.Equal(OrderVerb.Halt, named.Verb);
    }

    [Theory]
    [InlineData("Do not attack West!")]
    [InlineData("Don't raid")]
    [InlineData("DON’T delegate")]
    [InlineData("Never halt")]
    [InlineData("We can't attack West")]
    [InlineData("West 공격 마라")]
    [InlineData("West 공격하면 안 돼")]
    [InlineData("Don't halt, march to West")]
    [InlineData("West 공격하지 마")]
    [InlineData("전군 멈추지마")]
    [InlineData("약탈하지 말라")]
    [InlineData("약탈 말고 West로 진군")]
    public void NegatedOrMixedOrdersDoNotIssueCommands(string text)
    {
        CampaignWorld world = Border(43);
        IEnumerable<string> Regions(int r) => r == 0 ? new[] { "West" } : Array.Empty<string>();
        Assert.Empty(OrderParser.Parse(world, 0, text, Regions, _ => Array.Empty<string>(), out bool prohibited));
        Assert.True(prohibited);
    }

    [Theory]
    [InlineData("March to West", false)]
    [InlineData("East Legion West", false)]
    [InlineData("East Legion halt and raid", false)]
    [InlineData("Imaginary Legion, march to West", false)]
    [InlineData("East Legion, march to West", true)]
    [InlineData("All armies, march to West", true)]
    public void AModelOrderMustNameItsArmyAndARecognizedVerb(string text, bool accepted)
    {
        CampaignWorld world = Border(43);
        Army first = Mine(world, 0)[0];
        IEnumerable<string> Regions(int r) => r == 0 ? new[] { "West" } : Array.Empty<string>();
        IEnumerable<string> Names(int general) => general == first.General ? new[] { "East Legion" } : Array.Empty<string>();
        List<Order> orders = OrderParser.Parse(world, 0, text, Regions, Names, out bool prohibited, requireAddress: true);
        Assert.False(prohibited);
        Assert.Equal(accepted, orders.Count > 0);
        Assert.All(orders, order => Assert.Equal(OrderVerb.March, order.Verb));
    }

    [Fact]
    public void NegationInsideAnActualPlaceNameDoesNotBlockMarch()
    {
        CampaignWorld world = Border(43);
        IEnumerable<string> Regions(int r) => r == 0 ? new[] { "Never Rest" } : Array.Empty<string>();
        Order march = Assert.Single(OrderParser.Parse(world, 0, "March to Never Rest!", Regions, _ => Array.Empty<string>()));
        Assert.Equal(OrderVerb.March, march.Verb);
        Assert.Equal(0, march.Region);
    }

    private static List<Army> Mine(CampaignWorld world, int faction) =>
        world.Armies.Where(a => a.IsAlive && a.Faction == faction && !a.Militia && !a.Free && a.General >= 0 && !world.IsHero(a.General)).OrderBy(a => a.Id).ToList();

    private static CampaignWorld Border(ulong seed) => CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon));

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
