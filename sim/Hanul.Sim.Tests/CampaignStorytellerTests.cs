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
/// The storyteller: tension reads a court's strain, relief weighs up under strain and trouble in a calm, a long calm
/// raises outlaws on the border (never under the gentle teller), and its state survives save, load and hashing.
/// </summary>
public sealed class CampaignStorytellerTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void EveryCourtEventCarriesAToneAndBothMoodsExist()
    {
        Assert.Contains(Content.Value.CourtEvents, d => d.Tone == CourtEventTone.Relief && d.Subject != CourtEventSubject.Road);
        Assert.Contains(Content.Value.CourtEvents, d => d.Tone == CourtEventTone.Trouble && d.Subject != CourtEventSubject.Road);
    }

    [Fact]
    public void AStrainedCourtIsOfferedReliefAndACalmOneTrouble()
    {
        Simulation<CampaignWorld> simulation = Border(51);
        CampaignWorld world = simulation.World;
        CourtEventDef relief = Content.Value.CourtEvents.First(d => d.Tone == CourtEventTone.Relief && !d.Artifact);
        CourtEventDef trouble = Content.Value.CourtEvents.First(d => d.Tone == CourtEventTone.Trouble && !d.Artifact);
        CourtEventDef neutral = Content.Value.CourtEvents.First(d => d.Tone == CourtEventTone.Neutral && !d.Artifact);

        world.RulerOf(0)!.Stress = 100;
        StepDays(simulation, 1);
        Assert.True(world.TensionOf(0) >= CampaignWorld.HighTension, $"tension {world.TensionOf(0)} under a broken ruler at war");
        Assert.Equal(relief.Weight * 3, world.StoryWeight(0, relief));
        Assert.True(world.StoryWeight(0, trouble) < trouble.Weight);
        Assert.Equal(neutral.Weight, world.StoryWeight(0, neutral));

        // Peace and a calm ruler: trouble comes looking.
        world.RulerOf(0)!.Stress = 0;
        world.SetStance(0, 1, Stance.Peace);
        StepDays(simulation, 1);
        Assert.True(world.TensionOf(0) <= CampaignWorld.LowTension, $"tension {world.TensionOf(0)} at peace");
        Assert.Equal(trouble.Weight * 3, world.StoryWeight(0, trouble));
        Assert.Equal(relief.Weight, world.StoryWeight(0, relief));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ALongCalmRaisesOutlawsOnTheBorderButNotUnderTheGentleTeller()
    {
        foreach (Storyteller teller in new[] { Storyteller.Balanced, Storyteller.Harsh, Storyteller.Gentle })
        {
            CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 52, Hanmoe, Cheonwon);
            CampaignWorld world = CampaignWorld.Create(setup);
            world.SetStoryteller(teller);
            world.SetStance(0, 1, Stance.Peace);
            var simulation = new Simulation<CampaignWorld>(world);
            world.RulerOf(0)!.Stress = 0;
            world.RulerOf(1)!.Stress = 0;
            int limit = teller == Storyteller.Harsh ? CampaignWorld.HarshQuietDays : CampaignWorld.BalancedQuietDays;
            StepDays(simulation, limit + 2);
            bool broken = world.Events.Any(e => e.Kind == CampaignEventKind.CalmBroken);
            if (teller == Storyteller.Gentle)
            {
                Assert.False(broken, "the gentle teller broke the calm");
                continue;
            }

            CampaignEvent e = world.Events.First(e => e.Kind == CampaignEventKind.CalmBroken);
            Assert.True(e.Faction is 0 or 1);
            Assert.Equal(e.Faction, world.Regions[e.Region].Owner);
            Assert.NotEqual(world.CapitalOf(e.Faction), e.Region);
            Assert.True(e.ArmyA < 0 || world.ArmyById(e.ArmyA)!.Outlaw);
            Assert.True(world.QuietDaysOf(e.Faction) < limit);
            WorldInvariants.Check(world, world.Day);
        }
    }

    [Fact]
    public void TheStorytellerSurvivesSaveLoadAndHashing()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 53, Hanmoe, Cheonwon);
        CampaignWorld world = CampaignWorld.Create(setup);
        world.SetStoryteller(Storyteller.Harsh);
        var simulation = new Simulation<CampaignWorld>(world);
        StepDays(simulation, 3);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(Storyteller.Harsh, restored.StorytellerKind);
        Assert.Equal(world.TensionOf(0), restored.TensionOf(0));
        Assert.Equal(world.QuietDaysOf(1), restored.QuietDaysOf(1));

        restored.SetStoryteller(Storyteller.Gentle);
        Assert.NotEqual(Hash(world), Hash(restored));
    }

    [Fact]
    public void ThirtyDaysOfBorderWarUnderTheHarshTellerLeaveNoContradictions()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 54, Hanmoe, Cheonwon));
        world.SetStoryteller(Storyteller.Harsh);
        var simulation = new Simulation<CampaignWorld>(world);
        var commanders = new List<CampaignAi> { new(0, 0), new(1, 1) };
        int sequence = 0;
        for (int ran = 0; ran < 30 * CampaignWorld.TicksPerDay; ran++)
        {
            foreach (PendingBattle pending in world.PendingBattles.ToList())
            {
                simulation.Submit(CampaignBattles.FightHeadless(world, pending, maxTicks: 6000, playerId: -1, sequence++));
            }

            foreach (CampaignAi ai in commanders)
            {
                foreach (SimCommand command in ai.Think(world))
                {
                    simulation.Submit(command);
                }
            }

            simulation.Step();
            if (ran % CampaignWorld.TicksPerDay == CampaignWorld.TicksPerDay - 1)
            {
                WorldInvariants.Check(world, world.Day);
                for (int f = 0; f < world.Factions.Count; f++)
                {
                    Assert.InRange(world.TensionOf(f), 0, 100);
                }
            }
        }

        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CourtEventFired);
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
