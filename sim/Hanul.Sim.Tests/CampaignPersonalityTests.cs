using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>AI personality: the court's and the generals' choices weighed by temperament, and the stress of acting against it.</summary>
public sealed class CampaignPersonalityTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void PersonalityFollowsTheTemperament()
    {
        CampaignWorld world = Border(31);
        Character person = world.People.First(p => p.IsAlive);
        Soul soul = world.SoulOf(person.Id)!;
        Array.Clear(soul.Facets);
        AiPersonality plain = world.PersonalityOf(person);
        soul.Facets[(int)Facet.Courage] = 90;
        soul.Facets[(int)Facet.Compassion] = -80;
        AiPersonality hard = world.PersonalityOf(person);
        Assert.True(hard.Boldness > plain.Boldness + 50);
        Assert.True(hard.Compassion < plain.Compassion - 50);
        Assert.True(hard.Vengefulness > plain.Vengefulness);
        Assert.Equal(AiPersonality.Plain, world.PersonalityOf(null));
    }

    [Fact]
    public void ABoldGeneralRidesInAtOddsATimidOneWillNotFace()
    {
        CampaignWorld world = Border(32);
        Army army = world.Armies.First(a => a.IsAlive && a.General >= 0 && !a.Militia);
        Soul soul = world.SoulOf(army.General)!;
        int hostile = army.Strength * 100 / 115; // the army brings 15% more men
        Array.Clear(soul.Facets);
        soul.Facets[(int)Facet.Courage] = 100;
        soul.Facets[(int)Facet.Ambition] = 100;
        bool boldBalks = CampaignAi.Outmatched(world, army, hostile);
        soul.Facets[(int)Facet.Courage] = -100;
        soul.Facets[(int)Facet.Ambition] = -100;
        bool timidBalks = CampaignAi.Outmatched(world, army, hostile);
        Assert.False(boldBalks);
        Assert.True(timidBalks);
    }

    [Fact]
    public void ActingAgainstOnesNatureCostsStress()
    {
        var simulation = new Simulation<CampaignWorld>(Border(33));
        CampaignWorld world = simulation.World;
        Character ruler = world.RulerOf(0)!;
        Soul soul = world.SoulOf(ruler.Id)!;
        Array.Clear(soul.Facets);
        soul.Facets[(int)Facet.Compassion] = 90;
        soul.Facets[(int)Facet.Honor] = 80;
        ruler.Stress = 0;
        world.AgainstNature(ruler, NatureAct.Murder);
        Assert.True(ruler.Stress >= 15, $"stress {ruler.Stress}");

        soul.Facets[(int)Facet.Compassion] = -90;
        soul.Facets[(int)Facet.Honor] = -50;
        ruler.Stress = 0;
        world.AgainstNature(ruler, NatureAct.Murder);
        Assert.Equal(0, ruler.Stress);

        // A miser sending silver away feels it.
        Array.Clear(soul.Facets);
        soul.Facets[(int)Facet.Ambition] = 100;
        soul.Facets[(int)Facet.Temperance] = -100;
        soul.Facets[(int)Facet.Compassion] = -100;
        world.Factions[0].Silver = 500;
        simulation.Submit(new DiplomacyCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, Target = 1, Action = DiplomaticAction.SendGift, Silver = 100 });
        simulation.Step();
        Assert.True(ruler.Stress > 0, $"stress {ruler.Stress}, greed {world.PersonalityOf(ruler).Greed}");
    }

    [Fact]
    public void DreadSettlesAtWhatTheNatureWarrantsAndCowsTheTimid()
    {
        var simulation = new Simulation<CampaignWorld>(Border(34));
        CampaignWorld world = simulation.World;
        Character ruler = world.RulerOf(0)!;
        Soul soul = world.SoulOf(ruler.Id)!;
        Array.Clear(soul.Facets);
        soul.Facets[(int)Facet.Compassion] = -100;
        soul.Facets[(int)Facet.Temperance] = -100;
        soul.Dread = 0;
        int baseline = world.DreadBaseline(ruler);
        Assert.True(baseline >= 30, $"baseline {baseline}");
        for (int i = 0; i < 12 * CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
        }

        Assert.InRange(soul.Dread, 2, baseline);

        Character subject = world.People.First(p => p.IsAlive && p.Id != ruler.Id);
        Soul meek = world.SoulOf(subject.Id)!;
        Array.Clear(meek.Facets);
        meek.Facets[(int)Facet.Courage] = -100;
        soul.Dread = 80;
        Assert.True(world.FearOf(subject, ruler) >= CampaignWorld.TerrifiedMargin);
        meek.Facets[(int)Facet.Courage] = 100;
        meek.Facets[(int)Facet.Ambition] = 100;
        Assert.True(world.FearOf(subject, ruler) < CampaignWorld.IntimidatedMargin);
    }

    private static CampaignWorld Border(ulong seed) => CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon));
}
