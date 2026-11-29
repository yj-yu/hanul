using System.Diagnostics;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;
using Xunit.Abstractions;

namespace Hanul.Sim.Tests;

/// <summary>
/// Long wars with every court run by the AI, checked afterwards against <see cref="WorldInvariants"/>: the way a
/// new system proves it does not contradict the old ones.
/// </summary>
public sealed class CampaignInvariantTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private readonly ITestOutputHelper _output;

    public CampaignInvariantTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Theory]
    [InlineData(3ul)]
    [InlineData(11ul)]
    public void DaysOfWorldWarLeaveNoContradictions(ulong seed)
    {
        ContentDatabase content = Content.Value;
        CampaignSetup setup = CampaignSetup.WorldWar(content, seed);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        WorldInvariants.Check(world, world.Day);

        var commanders = new List<CampaignAi>();
        for (int f = 0; f < world.Factions.Count; f++)
        {
            commanders.Add(new CampaignAi(f, f));
        }

        var bands = new BandsAi();
        int sequence = 0;
        int battles = 0;
        var clock = Stopwatch.StartNew();
        for (int ran = 0; ran < 3 * CampaignWorld.TicksPerDay; ran++)
        {
            foreach (PendingBattle pending in world.PendingBattles.ToList())
            {
                simulation.Submit(CampaignBattles.FightHeadless(world, pending, maxTicks: 6000, playerId: -1, sequence++));
                battles++;
            }

            foreach (CampaignAi ai in commanders)
            {
                foreach (SimCommand command in ai.Think(world))
                {
                    simulation.Submit(command);
                }
            }

            foreach (SimCommand command in bands.Think(world))
            {
                simulation.Submit(command);
            }

            simulation.Step();
            if (ran % CampaignWorld.TicksPerDay == CampaignWorld.TicksPerDay - 1)
            {
                WorldInvariants.Check(world, world.Day);
            }

            world.ClearEvents();
        }

        _output.WriteLine($"seed {seed}: {battles} battles, {world.Items.Count} items, {world.People.Count} people in {clock.ElapsedMilliseconds} ms");
        WorldInvariants.Check(world, world.Day);
    }

    /// <summary>
    /// A fortnight of the border war with outlaws loose from the first day and drifters rich enough to raise bands: the
    /// roads, the courts and the villagers must agree about who fights whom, who is paid and who is held.
    /// </summary>
    [Theory]
    [InlineData(2ul)]
    [InlineData(9ul)]
    public void DaysOfBorderWarWithBandsLeaveNoContradictions(ulong seed)
    {
        ContentDatabase content = Content.Value;
        CampaignSetup setup = CampaignSetup.BorderWar(content, seed, ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        int loosed = 0;
        for (int r = 0; r < world.RegionCount && loosed < 3; r++)
        {
            if (!world.Armies.Any(a => a.IsAlive && a.Node == r) && world.SpawnOutlaws(r) is not null)
            {
                loosed++;
            }
        }

        foreach (Character drifter in world.People.Where(p => p.Post == CharacterPost.Drifter))
        {
            drifter.Silver += 200;
            drifter.Fame += 15;
        }

        var commanders = new List<CampaignAi>();
        for (int f = 0; f < world.Factions.Count; f++)
        {
            commanders.Add(new CampaignAi(f, f));
        }

        var bands = new BandsAi();
        int sequence = 0;
        int battles = 0;
        int raised = 0;
        int scattered = 0;
        int contracts = 0;
        var clock = Stopwatch.StartNew();
        for (int ran = 0; ran < 14 * CampaignWorld.TicksPerDay; ran++)
        {
            foreach (PendingBattle pending in world.PendingBattles.ToList())
            {
                simulation.Submit(CampaignBattles.FightHeadless(world, pending, maxTicks: 6000, playerId: -1, sequence++));
                battles++;
            }

            foreach (CampaignAi ai in commanders)
            {
                foreach (SimCommand command in ai.Think(world))
                {
                    simulation.Submit(command);
                }
            }

            foreach (SimCommand command in bands.Think(world))
            {
                simulation.Submit(command);
            }

            simulation.Step();
            foreach (CampaignEvent e in world.Events)
            {
                switch (e.Kind)
                {
                    case CampaignEventKind.BandRaised:
                        raised++;
                        break;
                    case CampaignEventKind.OutlawsScattered:
                        scattered++;
                        break;
                    case CampaignEventKind.ContractSigned:
                        contracts++;
                        break;
                    default:
                        break;
                }
            }

            if (ran % CampaignWorld.TicksPerDay == CampaignWorld.TicksPerDay - 1)
            {
                WorldInvariants.Check(world, world.Day);
            }

            world.ClearEvents();
        }

        _output.WriteLine($"seed {seed}: {battles} battles, {raised} bands raised, {contracts} contracts, {scattered} outlaw bands scattered, {world.Armies.Count(a => a.IsAlive && a.Outlaw)} outlaw bands left in {clock.ElapsedMilliseconds} ms");
        Assert.True(loosed > 0, "no room for outlaws");
        Assert.True(raised > 0, "no drifter raised a band in a fortnight");
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void YearsOfCourtLifeLeaveNoContradictions()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.WorldWar(Content.Value, 5));
        int lastDay = 6 * world.DaysPerYear;
        for (int day = 1; day <= lastDay; day++)
        {
            world.PeopleDaily(day);
            if (day % 32 == 0)
            {
                WorldInvariants.Check(world, day);
            }
        }

        WorldInvariants.Check(world, lastDay);
        Assert.Contains(world.People, p => !p.IsAlive);
        Assert.Contains(world.People, p => p.BirthDay > 0);
        Assert.Contains(world.Items, i => i.Owner >= 0 && world.People[i.Owner].Deeds.Exists(d => d.Kind == Hanul.Sim.Campaign.People.DeedKind.GotItem));
    }
}
