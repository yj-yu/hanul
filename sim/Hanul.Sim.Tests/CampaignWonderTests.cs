using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>Circles and beasts on campaign: who can call them, what they cost, and that recruits never make them up.</summary>
public sealed class CampaignWonderTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void ACircleAnswersThePiousRulerAndJoinsTheArmy()
    {
        (Simulation<CampaignWorld> simulation, Army army) = Start();
        CampaignWorld world = simulation.World;
        Character ruler = world.RulerOf(0)!;
        world.AddPiety(ruler, -world.PietyOf(ruler));
        Assert.Equal(WonderObstacle.Piety, world.WonderObstacleOf(army, beasts: false));

        world.AddPiety(ruler, CampaignWorld.CirclePiety + 5);
        int price = world.WonderPrice(army, beasts: false);
        int silver = world.Factions[0].Silver;
        Assert.Null(world.WonderObstacleOf(army, beasts: false));
        simulation.Submit(new HireWondersCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, ArmyId = army.Id });
        simulation.Step();

        UnitType circle = world.WonderUnitOf(0, beasts: false)!;
        Assert.Equal(UnitRole.Support, circle.Role);
        Assert.Contains(army.Squads, s => s.Unit == circle.Id && s.Count == CampaignWorld.CircleMen);
        Assert.Equal(5, world.PietyOf(ruler));
        Assert.True(world.Factions[0].Silver <= silver - price + world.WagesOf(0) + 50, "the circle was not paid for");
        Assert.Equal(WonderObstacle.AlreadyFull, world.WonderObstacleOf(army, beasts: false));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.WondersHired && e.ArmyA == army.Id && e.Value == 0 && e.Amount == price);
    }

    [Fact]
    public void BeastsFollowOnlyAFamousGeneral()
    {
        (Simulation<CampaignWorld> simulation, Army army) = Start();
        CampaignWorld world = simulation.World;
        Character general = world.CharacterById(army.General)!;
        general.Fame = CampaignWorld.BeastFame - 1;
        Assert.Equal(WonderObstacle.Fame, world.WonderObstacleOf(army, beasts: true));

        general.Fame = CampaignWorld.BeastFame;
        simulation.Submit(new HireWondersCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, ArmyId = army.Id, Beasts = true });
        simulation.Step();
        UnitType beasts = world.WonderUnitOf(0, beasts: true)!;
        Assert.Contains(army.Squads, s => s.Unit == beasts.Id && s.Count == CampaignWorld.BeastCount);
        Assert.Equal(CampaignWorld.BeastFame, general.Fame);
    }

    [Fact]
    public void LostBeastsAreNotMadeUpFromRecruitsButCanBeHiredAgainAndCostWages()
    {
        (Simulation<CampaignWorld> simulation, Army army) = Start();
        CampaignWorld world = simulation.World;
        world.CharacterById(army.General)!.Fame = 100;
        int wages = world.WagesOf(0);
        simulation.Submit(new HireWondersCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, ArmyId = army.Id, Beasts = true });
        simulation.Step();
        UnitType beasts = world.WonderUnitOf(0, beasts: true)!;
        Assert.True(world.WagesOf(0) >= wages + CampaignWorld.BeastCount * beasts.Stats.Upkeep / CampaignWorld.WonderWageDivisor);

        int at = army.Squads.FindIndex(s => s.Unit == beasts.Id);
        army.Squads[at] = army.Squads[at] with { Count = 1 };
        world.Regions[army.Node].Recruits = 500;
        simulation.Run(CampaignWorld.TicksPerDay * 2);
        Assert.Equal(1, army.Squads[at].Count);

        Assert.Equal(CampaignWorld.BeastCount - 1, world.WondersWanting(army, beasts: true));
        Assert.Equal((CampaignWorld.BeastCount - 1) * beasts.Stats.Cost / CampaignWorld.WonderPriceDivisor, world.WonderPrice(army, beasts: true));
        simulation.Submit(new HireWondersCommand { Tick = world.Tick, PlayerId = 0, Sequence = 1, ArmyId = army.Id, Beasts = true });
        simulation.Step();
        Assert.Equal(CampaignWorld.BeastCount, army.Squads[at].Count);
    }

    private static (Simulation<CampaignWorld> Simulation, Army Army) Start()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 7, Hanmoe, Cheonwon)));
        CampaignWorld world = simulation.World;
        world.Factions[0].Silver = 5000;
        Army army = world.Armies.First(a => a.Faction == 0 && a.General >= 0 && a.Node >= 0 && world.Regions[a.Node].Owner == 0);
        return (simulation, army);
    }
}
