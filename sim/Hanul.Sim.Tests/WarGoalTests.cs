using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>War goals and war score: what each side fights for, how the tally moves, and the terms the winner can press.</summary>
public sealed class WarGoalTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void EverySideOfAWarNamesABorderRegionOfTheOtherAsItsGoal()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 7, Hanmoe, Cheonwon));
        Assert.True(world.AtWar(0, 1));
        for (int side = 0; side < 2; side++)
        {
            int other = 1 - side;
            int goal = world.WarGoalOf(side, other);
            Assert.True(goal >= 0, "a war with no goal");
            Assert.Equal(other, world.Regions[goal].Owner);
            Assert.NotEqual(world.CapitalOf(other), goal);
            Assert.Equal(0, world.WarScoreOf(side, other));
        }

        Assert.Equal(-1, world.WarGoalOf(0, 0));
    }

    [Fact]
    public void TakingTheGoalScoresMoreThanOtherLand()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 7, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;
        int goal = world.WarGoalOf(0, 1);
        int other = Enumerable.Range(0, world.Regions.Count).First(r => world.Regions[r].Owner == 1 && r != goal && r != world.CapitalOf(1));

        world.ForceCapture(other, 0);
        Assert.Equal(CampaignWorld.RegionWarScore, world.WarScoreOf(0, 1));
        Assert.Equal(-CampaignWorld.RegionWarScore, world.WarScoreOf(1, 0));

        world.ForceCapture(goal, 0);
        int afterGoal = world.WarScoreOf(0, 1);
        Assert.Equal(CampaignWorld.RegionWarScore * 2 + CampaignWorld.RegionWarScore / 2, afterGoal);
        Assert.True(world.HoldsWarGoal(0, 1));
    }

    [Fact]
    public void ACrushedCourtGivesUpTheGoalRegionAndTheWarEnds()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 7, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;
        int goal = world.WarGoalOf(0, 1);
        int sequence = 0;

        world.AddWarScore(0, 1, 40);
        simulation.Submit(new DiplomacyCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, Target = 1, Action = DiplomaticAction.DemandCession });
        simulation.Step();
        DiplomaticOffer early = Assert.Single(world.Offers);
        Assert.False(world.WouldAccept(early), "a fresh war at forty is not lost yet");
        simulation.Submit(new AnswerOfferCommand { Tick = world.Tick, PlayerId = 1, Sequence = sequence++, OfferId = early.Id, Accept = false });
        simulation.Step();

        world.AddWarScore(0, 1, CampaignWorld.MaxWarScore);
        Assert.Equal(CampaignWorld.MaxWarScore, world.WarScoreOf(0, 1));
        simulation.Submit(new DiplomacyCommand { Tick = world.Tick, PlayerId = 0, Sequence = sequence++, Target = 1, Action = DiplomaticAction.DemandCession });
        simulation.Step();
        DiplomaticOffer offer = Assert.Single(world.Offers);
        Assert.True(world.WouldAccept(offer));

        simulation.Submit(new AnswerOfferCommand { Tick = world.Tick, PlayerId = 1, Sequence = sequence++, OfferId = offer.Id, Accept = true });
        simulation.Step();
        Assert.Equal(0, world.Regions[goal].Owner);
        Assert.False(world.AtWar(0, 1));
        Assert.True(world.AtTruce(0, 1));
        Assert.Equal(0, world.WarScoreOf(0, 1));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.RegionCeded && e.Region == goal && e.Faction == 0 && e.Value == 1);
    }

    [Fact]
    public void ABeatenCourtPaysTributeForPeace()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 7, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;
        world.Factions[1].Silver = 600;
        world.Factions[0].Silver = 100;
        world.AddWarScore(0, 1, CampaignWorld.MaxWarScore);
        int asked = world.TributeAsked(0, 1);
        Assert.InRange(asked, 1, CampaignWorld.MaxTribute);

        simulation.Submit(new DiplomacyCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, Target = 1, Action = DiplomaticAction.DemandTribute });
        simulation.Step();
        DiplomaticOffer offer = Assert.Single(world.Offers);
        Assert.Equal(asked, offer.Silver);
        simulation.Submit(new AnswerOfferCommand { Tick = world.Tick, PlayerId = 1, Sequence = 1, OfferId = offer.Id, Accept = world.WouldAccept(offer) });
        simulation.Step();
        Assert.False(world.AtWar(0, 1));
        Assert.Equal(100 + asked, world.Factions[0].Silver);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.TributePaid && e.Faction == 1 && e.Value == 0 && e.Amount == asked);
    }

    [Fact]
    public void TheSideBehindCannotPressTermsAndTheSideAheadHearsPeaceLater()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 7, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;
        world.SetWeariness(0, 100);
        var plea = new DiplomaticOffer(-1, 1, 0, DiplomaticAction.OfferPeace, 0, -1, world.Day, world.Day + 3);
        bool even = world.WouldAccept(plea);

        world.AddWarScore(0, 1, 60);
        simulation.Submit(new DiplomacyCommand { Tick = world.Tick, PlayerId = 1, Sequence = 0, Target = 0, Action = DiplomaticAction.DemandTribute });
        simulation.Step();
        Assert.Empty(world.Offers);
        Assert.True(even, "a weary court at an even score takes peace");
        Assert.False(world.WouldAccept(plea), "a court well ahead holds out for terms");
    }

    [Fact]
    public void TheWarScoreAndGoalsSurviveSaveAndLoadAndFeedTheHash()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 7, Hanmoe, Cheonwon);
        CampaignWorld world = CampaignWorld.Create(setup);
        world.AddWarScore(0, 1, 23);
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(23, restored.WarScoreOf(0, 1));
        Assert.Equal(world.WarGoalOf(1, 0), restored.WarGoalOf(1, 0));
        Assert.Equal(Hash(world), Hash(restored));

        restored.AddWarScore(0, 1, 1);
        Assert.NotEqual(Hash(world), Hash(restored));
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
