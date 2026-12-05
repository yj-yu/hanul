using Hanul.Shared.Actions;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignLineageReliefTests
{
    [Theory]
    [InlineData("handoff")]
    [InlineData("ordinary retirement")]
    [InlineData("stale successor")]
    [InlineData("stale mission")]
    [InlineData("heir left town")]
    public void PublicReliefOnlyPassesByTheExplicitSameTownHandoff(string choice)
    {
        ContentDatabase content = ContentDatabase.LoadDirectory(RepoPaths.ContentRoot);
        var setup = CampaignSetup.BorderWar(content, 520, ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Character elder = world.People.First(world.MayTravel);
        Character successor = world.People.First(person => person.Id != elder.Id && world.MayTravel(person));
        int playerId = CampaignWorld.HeroPlayerId(elder.Id);
        int destination = world.CapitalOf(0);
        int from = world.LinksOf(destination).First(world.HasTown);
        elder.Region = successor.Region = from;
        elder.Silver = 400;
        successor.Post = CharacterPost.Companion;
        successor.Follows = elder.Id;
        successor.Loyalty = 60;
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = playerId, Sequence = 0, CharacterId = elder.Id, Needs = false });
        simulation.Step();
        simulation.Submit(new NameSuccessorCommand { Tick = world.Tick, PlayerId = playerId, Sequence = 1, CharacterId = successor.Id });
        simulation.Step();
        Assert.Equal(successor.Id, world.HeirOf(elder));
        world.Factions[0].Silver = 600;
        int flood = Enumerable.Range(0, world.HardshipList.Count).Single(i => world.HardshipList[i].Id.Name == "flood");
        world.BreakOut(destination, flood);
        Assert.True(world.Suffers(destination, flood));
        while (world.Tick <= CampaignWorld.TicksPerDay)
        {
            simulation.Step();
        }

        Mission market = Assert.Single(world.Missions, mission => mission.Kind == MissionKind.DeliverRelief && mission.Region == destination);
        simulation.Submit(new TakeMissionCommand { Tick = world.Tick, PlayerId = playerId, Sequence = 2, CharacterId = elder.Id, MissionId = market.Id });
        simulation.Step();
        Assert.Equal(MissionState.Taken, market.State);
        int availableBy = world.Tick + CampaignWorld.TicksPerDay;
        while (world.IsBusy(elder) && world.Tick < availableBy)
        {
            simulation.Step();
        }
        Assert.True(world.ReliefHandoffOf(elder) == (market.Id, successor.Id),
            $"retire={world.RetireObstacle(elder)} heir={world.HeirOf(elder)} wanted={successor.Id} elder={elder.Post}/{elder.Region}/{elder.TravelTo} "
            + $"heir={successor.Post}/{successor.Region}/{successor.Follows}/{successor.TravelTo} busy={world.IsBusy(elder)}/{world.IsBusy(successor)} "
            + $"encounter={world.EncounterOf(elder.Id)}/{world.EncounterOf(successor.Id)} mission={market.Assignee}/{market.OfferedTo}/{market.DueDay} "
            + $"crisis={world.ReliefCrisisOf(market)} oath={world.OathOf(elder.Id)}");
        var advisor = new ActionAdvisor(ActionCatalog.Build(world, ActionContent.LoadDirectory(RepoPaths.ContentRoot)));
        var context = new ActionContext { World = world, Actor = elder };
        ActionOption option = Assert.Single(advisor.Options(context), item => item.Entry.Builtin?.Verb == "retire_with_relief");
        Assert.Equal((market.Id, successor.Id), option.ReliefHandoff);
        Assert.True(option.Open);
        RetirementQuote quote = Assert.IsType<RetirementQuote>(world.QuoteRetirement(elder, transferRelief: true));
        Assert.True(quote.TransfersRelief);
        Assert.Equal(market.Id, quote.Mission);
        Assert.Equal(market.DueDay, quote.DueDay);
        Assert.Equal(market.Region, quote.Destination);

        if (choice == "heir left town")
        {
            successor.Region = destination;
            successor.TravelTo = from;
            successor.ArriveTick = world.Tick + 200;
            Assert.Null(world.ReliefHandoffOf(elder));
            Assert.DoesNotContain(advisor.Options(context), item => item.Entry.Builtin?.Verb == "retire_with_relief");
        }

        int originalDeadline = market.DueDay;
        simulation.Submit(new RetireCommand
        {
            Tick = world.Tick, PlayerId = playerId, Sequence = 3,
            ReliefMissionId = choice == "ordinary retirement" ? -1 : choice == "stale mission" ? market.Id + 999 : market.Id,
            SuccessorId = choice == "stale successor" ? elder.Id : successor.Id,
        });
        simulation.Step();
        if (choice != "handoff")
        {
            Assert.Equal(elder.Id, market.Assignee);
            Assert.Equal(choice == "ordinary retirement", world.IsHero(successor.Id));
            Assert.Equal(choice != "ordinary retirement", world.IsHero(elder.Id));
            return;
        }

        Assert.True(world.IsHero(successor.Id));
        Assert.False(world.IsHero(elder.Id));
        Assert.Null(world.MissionOf(elder.Id));
        Assert.Same(market, world.MissionOf(successor.Id));
        Assert.Equal(originalDeadline, market.DueDay);
        Assert.Equal(MissionState.Taken, market.State);
        Assert.Contains(world.Events, ev => ev.Kind == CampaignEventKind.StoryInherited && ev.CharacterA == successor.Id
            && ev.CharacterB == elder.Id && (ev.Amount & CampaignWorld.InheritedRelief) != 0);

        var save = new SimWriter();
        world.Save(save);
        CampaignWorld loaded = CampaignWorld.Create(setup);
        loaded.Load(new SimReader(save.WrittenMemory));
        Assert.Equal(Hash(world), Hash(loaded));
        Assert.Equal(successor.Id, loaded.MissionById(market.Id)!.Assignee);
        var replay = new Simulation<CampaignWorld>(loaded);
        var travel = new TravelCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(successor.Id), Sequence = 4, Region = destination };
        simulation.Submit(travel);
        replay.Submit(travel);

        int limit = world.Tick + 4 * CampaignWorld.TicksPerDay;
        while (market.State == MissionState.Taken && world.Tick < limit)
        {
            simulation.Step();
            replay.Step();
        }
        Assert.Equal(destination, successor.Region);
        Assert.Equal(MissionState.Done, market.State);
        CampaignEvent payment = Assert.Single(world.Events, ev => ev.Kind == CampaignEventKind.MissionDone && ev.CharacterA == successor.Id);
        Assert.Equal(market.RewardSilver, payment.Amount);
        Assert.Equal(Hash(world), Hash(loaded));
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
