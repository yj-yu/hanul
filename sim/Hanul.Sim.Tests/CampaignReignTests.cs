using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>The reign: rulers' dilemmas, the seasons of life, the realm's character and the estates' view of the ruler.</summary>
public sealed class CampaignReignTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void RulersMeetDilemmasThatFitThemAndTheirAnswersSurviveASave()
    {
        var simulation = new Simulation<CampaignWorld>(Border(41));
        CampaignWorld world = simulation.World;
        Assert.NotEmpty(world.DilemmaDefs);
        Assert.DoesNotContain(world.CourtOnlyEventDefs, d => d.Dilemma);
        for (int i = 0; i < 160 * CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
        }

        Assert.NotEmpty(world.DilemmaMarks);
        foreach (DilemmaMark mark in world.DilemmaMarks)
        {
            Assert.True(world.CourtEventDefs[mark.Event].Dilemma);
        }

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = Border(41);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(world.DilemmaMarks.Count, restored.DilemmaMarks.Count);
        Assert.Equal(world.EthosOf(0, Facet.Courage), restored.EthosOf(0, Facet.Courage));
    }

    [Fact]
    public void ARulerAnswersADilemmaByTheirNatureAndIsShapedByIt()
    {
        CampaignWorld world = Border(42);
        Character ruler = world.RulerOf(0)!;
        Soul soul = world.SoulOf(ruler.Id)!;
        CourtEventDef lean = world.DilemmaDefs.First(d => d.Id.Name == "dilemma_lean_year");
        var pending = new PendingCourtEvent(9000, lean.Id, ruler.Id, -1, 0, world.Day, world.Day + 6);

        Array.Clear(soul.Facets);
        soul.Facets[(int)Facet.Compassion] = 90;
        Assert.Equal(0, world.CourtEventAiChoice(pending)); // open the granaries
        soul.Facets[(int)Facet.Compassion] = -90;
        soul.Facets[(int)Facet.Honor] = 40;
        Assert.Equal(1, world.CourtEventAiChoice(pending)); // the dues are the dues
    }

    [Fact]
    public void TheEstatesWeighTheRulersNature()
    {
        CampaignWorld world = Border(43);
        Character ruler = world.RulerOf(0)!;
        Soul soul = world.SoulOf(ruler.Id)!;
        int commoners = world.BlocList.ToList().FindIndex(b => b.Id.Name == "commoners");
        int soldiers = world.BlocList.ToList().FindIndex(b => b.Id.Name == "soldiers");
        Array.Clear(soul.Facets);
        soul.Facets[(int)Facet.Compassion] = 100;
        soul.Facets[(int)Facet.Courage] = -100;
        Assert.True(world.BlocBreakdownOf(0, commoners).Nature > 0);
        Assert.True(world.BlocBreakdownOf(0, soldiers).Nature < 0);
        soul.Facets[(int)Facet.Compassion] = -100;
        soul.Facets[(int)Facet.Courage] = 100;
        Assert.True(world.BlocBreakdownOf(0, commoners).Nature < 0);
        Assert.True(world.BlocBreakdownOf(0, soldiers).Nature > 0);
        Assert.InRange(world.BlocBreakdownOf(0, soldiers).Nature, -CampaignWorld.MaxNatureApproval, CampaignWorld.MaxNatureApproval);
    }

    [Fact]
    public void TheRealmTakesOnItsRulersCharacterAndRewardsWhatIsMarked()
    {
        var simulation = new Simulation<CampaignWorld>(Border(44));
        CampaignWorld world = simulation.World;
        Character ruler = world.RulerOf(0)!;
        Soul soul = world.SoulOf(ruler.Id)!;
        simulation.Step();
        for (int i = 0; i < CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
        }

        int before = world.EthosOf(0, Facet.Courage);
        soul.Facets[(int)Facet.Courage] = 100;
        for (int i = 0; i < 95 * CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
        }

        Assert.True(world.EthosOf(0, Facet.Courage) >= before + 2, $"courage ethos {before} -> {world.EthosOf(0, Facet.Courage)}");
        Assert.Equal(Soul.FacetCount, CampaignWorld.EthosMarks.Length);
    }

    [Fact]
    public void LifeStagesFollowAge()
    {
        CampaignWorld world = Border(45);
        Character person = world.People.First(p => p.IsAlive && p.AgeAt(world.Day, world.DaysPerYear) >= 25 && p.AgeAt(world.Day, world.DaysPerYear) < 50);
        Assert.Equal(LifeStage.Prime, world.LifeStageOf(person));
        Assert.All(world.DilemmaDefs, d => Assert.Equal(CourtEventSubject.Ruler, d.Subject));
    }

    [Fact]
    public void RulersVowAmbitionsAndAKeptVowIsRewarded()
    {
        var simulation = new Simulation<CampaignWorld>(Border(46));
        CampaignWorld world = simulation.World;
        Assert.NotEmpty(world.AmbitionDefs);
        for (int i = 0; i < 70 * CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
        }

        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.AmbitionVowed);
        Assert.Contains(Enumerable.Range(0, world.Factions.Count), f => world.AmbitionOf(f) is not null);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = Border(46);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));

        // A ruler sworn to fill the coffers who fills them keeps the vow and is lifted by it.
        int wealth = world.AmbitionDefs.ToList().FindIndex(a => a.Kind == AmbitionKind.Wealth);
        Character ruler = world.RulerOf(0)!;
        world.VowNow(0, wealth);
        Assert.Equal(AmbitionKind.Wealth, world.AmbitionKindOf(0));
        world.Factions[0].Silver += world.AmbitionDefs[wealth].Amount + 10;
        ruler.Stress = 50;
        for (int i = 0; i < 9 * CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
        }

        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.AmbitionKept && e.Faction == 0);
        Assert.Null(world.AmbitionOf(0));
        Assert.True(ruler.Stress < 50, $"stress {ruler.Stress}");
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }

    private static CampaignWorld Border(ulong seed) => CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon));
}
