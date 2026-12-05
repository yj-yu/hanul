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
/// Event chains: an answer schedules the next step for the same person, chain-only steps are never drawn alone, a
/// step waits on its day and is dropped when its person dies, and the schedule survives save, load and hashing.
/// </summary>
public sealed class CampaignChainTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId Theft = ContentId.Parse("core:event/vault_theft");
    private static readonly ContentId Trail = ContentId.Parse("core:event/vault_theft_trail");
    private static readonly ContentId Confession = ContentId.Parse("core:event/vault_theft_confession");

    [Fact]
    public void ChainOnlyStepsAreNeverDrawnAndEveryOneIsReachable()
    {
        CampaignWorld world = Border(61).World;
        IReadOnlyList<CourtEventDef> all = world.CourtEventDefs;
        Assert.Contains(all, d => d.ChainOnly);
        Assert.DoesNotContain(world.CourtOnlyEventDefs, d => d.ChainOnly);
        Assert.DoesNotContain(world.RoadEventDefs, d => d.ChainOnly);
        foreach (CourtEventDef step in all.Where(d => d.ChainOnly))
        {
            Assert.Contains(all, d => d.Options.Any(o => o.Next?.Event == step.Id));
        }
    }

    [Theory]
    [InlineData("core:event/road_old_soldier", 0, "core:event/zz_road_soldier_last_in_line", 3)]
    [InlineData("core:event/road_old_soldier", 1, "core:event/zz_road_soldier_back_foot", 3)]
    [InlineData("core:event/road_old_soldier", 2, null, 0)]
    [InlineData("core:event/road_lost_child", 0, "core:event/zz_road_waymark_child_escort", 2)]
    [InlineData("core:event/road_lost_child", 1, "core:event/zz_road_waymark_child_ferryman", 2)]
    [InlineData("core:event/road_lost_child", 2, null, 0)]
    public void ATravellerOnlySeesTheFollowUpToTheirActualChoice(string eventId, int option, string? followUp, int days)
    {
        var setup = CampaignSetup.BorderWar(Content.Value, 81, Hanmoe, Cheonwon);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Character hero = world.People.First(world.MayTravel);
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        int sequence = 0;
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, CharacterId = hero.Id });
        simulation.Step();

        var first = ContentId.Parse(eventId);
        world.FireChainStep(Content.Value.GetCourtEvent(first), hero, new ScheduledCourtEvent(first, hero.Id, -1, -1, world.Day));
        Choose(simulation, first, option, ref sequence, player);
        if (followUp is null)
        {
            Assert.DoesNotContain(world.ScheduledCourtEvents, step => step.Subject == hero.Id);
            return;
        }

        var expected = ContentId.Parse(followUp);
        ScheduledCourtEvent next = Assert.Single(world.ScheduledCourtEvents);
        Assert.Equal(new ScheduledCourtEvent(expected, hero.Id, -1, -1, world.Day + days), next);
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));

        simulation = new Simulation<CampaignWorld>(restored);
        int deadline = next.Day + 3;
        while (restored.Day < deadline && !restored.PendingCourtEvents.Any(p => p.EventId == expected && p.Subject == hero.Id))
        {
            foreach (PendingCourtEvent other in restored.PendingCourtEvents.Where(p => p.Subject == hero.Id).ToArray())
            {
                Choose(simulation, other.EventId, 0, ref sequence, player);
            }

            StepDays(simulation, 1);
        }

        Assert.Contains(restored.PendingCourtEvents, p => p.EventId == expected && p.Subject == hero.Id);
        Choose(simulation, expected, 1, ref sequence, player);
        Assert.DoesNotContain(restored.ScheduledCourtEvents, step => step.EventId == expected);
    }

    [Fact]
    public void ARulerWhoLooksIntoATheftFollowsTheTrailToAConfession()
    {
        Simulation<CampaignWorld> simulation = Border(62);
        CampaignWorld world = simulation.World;
        Character ruler = world.RulerOf(0)!;
        int sequence = 0;
        world.FireChainStep(Content.Value.GetCourtEvent(Theft), ruler, new ScheduledCourtEvent(Theft, ruler.Id, -1, 0, world.Day));
        Choose(simulation, Theft, 0, ref sequence);
        ScheduledCourtEvent next = Assert.Single(world.ScheduledCourtEvents, step => step.Subject == ruler.Id);
        Assert.Equal(Trail, next.EventId);
        Assert.Equal(ruler.Id, next.Subject);
        Assert.Equal(world.Day + 4, next.Day);

        StepDays(simulation, 2);
        Assert.DoesNotContain(world.PendingCourtEvents, p => p.EventId == Trail);
        AwaitStep(simulation, Trail, ruler, ref sequence);
        Assert.DoesNotContain(world.ScheduledCourtEvents, step => step.Subject == ruler.Id);

        Choose(simulation, Trail, 0, ref sequence);
        AwaitStep(simulation, Confession, ruler, ref sequence);
        int treasury = world.Factions[0].Silver;
        Choose(simulation, Confession, 0, ref sequence);
        Assert.True(world.Factions[0].Silver <= treasury, "forgiveness paid the court");
        Assert.DoesNotContain(world.ScheduledCourtEvents, step => step.Subject == ruler.Id);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AStepForSomeoneWhoDiedIsDroppedAndOneForAnUnansweredPersonWaits()
    {
        Simulation<CampaignWorld> simulation = Border(63);
        CampaignWorld world = simulation.World;
        Character ruler = world.RulerOf(0)!;
        int sequence = 0;
        world.FireChainStep(Content.Value.GetCourtEvent(Theft), ruler, new ScheduledCourtEvent(Theft, ruler.Id, -1, 0, world.Day));
        Choose(simulation, Theft, 1, ref sequence);
        Assert.Single(world.ScheduledCourtEvents, step => step.Subject == ruler.Id);

        // An open event keeps the step waiting past its day.
        world.FireChainStep(Content.Value.GetCourtEvent(Confession), ruler, new ScheduledCourtEvent(Confession, ruler.Id, -1, 0, world.Day));
        StepDays(simulation, 3);
        Assert.Single(world.ScheduledCourtEvents, step => step.Subject == ruler.Id);
        Assert.DoesNotContain(world.PendingCourtEvents, p => p.EventId == Trail);

        world.Die(ruler, world.Day, CampaignEventKind.CharacterDied, 0);
        StepDays(simulation, 1);
        Assert.DoesNotContain(world.ScheduledCourtEvents, step => step.Subject == ruler.Id);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AScheduledStepSurvivesSaveLoadAndHashing()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 64, Hanmoe, Cheonwon);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Character ruler = world.RulerOf(1)!;
        int sequence = 0;
        world.FireChainStep(Content.Value.GetCourtEvent(Theft), ruler, new ScheduledCourtEvent(Theft, ruler.Id, -1, 1, world.Day));
        Choose(simulation, Theft, 0, ref sequence, player: 1);
        Assert.Single(world.ScheduledCourtEvents);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(world.ScheduledCourtEvents[0], restored.ScheduledCourtEvents[0]);
    }

    [Fact]
    public void FortyDaysOfBorderWarWithChainsLeaveNoContradictions()
    {
        Simulation<CampaignWorld> simulation = Border(65);
        CampaignWorld world = simulation.World;
        var commanders = new List<CampaignAi> { new(0, 0), new(1, 1) };
        int sequence = 0;
        for (int ran = 0; ran < 40 * CampaignWorld.TicksPerDay; ran++)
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
                foreach (ScheduledCourtEvent step in world.ScheduledCourtEvents)
                {
                    Assert.True(world.People[step.Subject].IsAlive, "a step waits for the dead");
                    Assert.True(Content.Value.GetCourtEvent(step.EventId).ChainOnly || step.EventId.Value.StartsWith("core:event/", StringComparison.Ordinal));
                }
            }
        }
    }

    /// <summary>Steps day by day until the chain step is offered, answering any other event the court draws meanwhile, which would hold the step back.</summary>
    private static void AwaitStep(Simulation<CampaignWorld> simulation, ContentId step, Character ruler, ref int sequence)
    {
        CampaignWorld world = simulation.World;
        for (int day = 0; day < 10 && !world.PendingCourtEvents.Any(p => p.EventId == step && p.Subject == ruler.Id); day++)
        {
            foreach (PendingCourtEvent other in world.PendingCourtEvents.Where(p => p.Subject == ruler.Id && p.EventId != step).ToList())
            {
                Choose(simulation, other.EventId, 0, ref sequence);
            }

            StepDays(simulation, 1);
        }

        Assert.Contains(world.PendingCourtEvents, p => p.EventId == step && p.Subject == ruler.Id);
    }

    private static void Choose(Simulation<CampaignWorld> simulation, ContentId eventId, int option, ref int sequence, int player = 0)
    {
        CampaignWorld world = simulation.World;
        PendingCourtEvent pending = world.PendingCourtEvents.Single(p => p.EventId == eventId);
        simulation.Submit(new ChooseCourtEventCommand { Tick = world.Tick, PlayerId = player, Sequence = sequence++, EventId = pending.Id, Option = option });
        simulation.Step();
        Assert.DoesNotContain(world.PendingCourtEvents, p => p.Id == pending.Id);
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
