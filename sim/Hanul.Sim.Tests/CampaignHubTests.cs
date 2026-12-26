using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// The town as hub: a part of the day done at once from its door, and a sworn hero taking the field at the head of one
/// of the court's armies from the barracks, ordering it and handing it back.
/// </summary>
public sealed class CampaignHubTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    private static HeroSetup Hero() => new()
    {
        GivenName = "다온",
        FamilyName = "솔내",
        Culture = Cheonwon,
        Sex = Sex.Male,
        Age = 20,
        Abilities = new[] { 55, 50, 45, 55, 45 },
        TraitA = CharacterTrait.Brave,
        TraitB = CharacterTrait.Wanderer,
        Silver = 400,
    };

    [Fact]
    public void OpeningDoorPreviewsTheQueuedClaimButCannotIssueOrdersForAnUnclaimedHero()
    {
        var world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 7, Hanmoe, Cheonwon));
        var ruler = world.RulerOf(1)!;
        var army = FirstIdleArmy(world, ruler.Faction);
        ruler.Region = army.Node;
        var serve = new AgendaSlot(AgendaKind.Serve);
        Assert.Equal("post", world.ActNowObstacle(ruler, serve, pendingClaim: true));
        Assert.Null(world.TakeFieldObstacle(ruler, army, pendingClaim: true));
        Assert.False(world.IsHero(ruler.Id));
        Assert.Equal("self", world.ActNowObstacle(ruler, serve));
        Assert.Equal("self", world.TakeFieldObstacle(ruler, army));
        int previous = army.General;
        world.Advance([new TakeFieldCommand
        {
            Tick = 0, PlayerId = CampaignWorld.HeroPlayerId(ruler.Id), Sequence = 0, ArmyId = army.Id,
        }]);
        Assert.Equal(previous, army.General);
        Assert.Equal(-1, ruler.Army);
        Assert.Equal("self", world.TakeFieldObstacle(ruler, army, pendingClaim: true));
    }

    [Fact]
    public void ServingFromTheOfficeDoorPaysMeritAtOnceAndKeepsTheHeroBusy()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Start(401);
        CampaignWorld world = simulation.World;
        var serve = new AgendaSlot(AgendaKind.Serve);
        Assert.Equal("court", world.ActNowObstacle(hero, serve));
        int court = world.Regions[hero.Region].Owner;
        Submit(simulation, hero, ref sequence, (t, p, q) => new EnterServiceCommand { Tick = t, PlayerId = p, Sequence = q, Faction = court });
        StepHours(simulation, 9 - world.Tick % CampaignWorld.TicksPerDay / CampaignWorld.TicksPerHour);
        Assert.Null(world.ActNowObstacle(hero, serve));

        int merit = hero.Merit;
        int silver = hero.Silver;
        Submit(simulation, hero, ref sequence, (t, p, q) => new ActNowCommand { Tick = t, PlayerId = p, Sequence = q, Slot = serve });
        Assert.True(hero.Merit > merit, "serving at the office earned no merit");
        Assert.True(hero.Silver >= silver, "serving at the office cost silver");
        Assert.Equal("busy", world.ActNowObstacle(hero, serve));

        merit = hero.Merit;
        Submit(simulation, hero, ref sequence, (t, p, q) => new ActNowCommand { Tick = t, PlayerId = p, Sequence = q, Slot = serve });
        Assert.Equal(merit, hero.Merit);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ASwornHeroTakesTheFieldFromTheBarracksOrdersTheArmyAndHandsItBack()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Start(402);
        CampaignWorld world = simulation.World;
        int court = world.Regions[hero.Region].Owner;
        Army army = FirstIdleArmy(world, court);
        Assert.Equal("court", world.TakeFieldObstacle(hero, army));

        Submit(simulation, hero, ref sequence, (t, p, q) => new EnterServiceCommand { Tick = t, PlayerId = p, Sequence = q, Faction = court });
        army = FirstIdleArmy(world, court);
        if (world.LocationOf(hero) != army.Node)
        {
            Assert.Equal("place", world.TakeFieldObstacle(hero, army));
            hero.Region = army.Node;
        }

        int previous = army.General;
        if (world.CharacterById(previous) is { IsAlive: true })
        {
            Assert.Equal("merit", world.TakeFieldObstacle(hero, army));
            hero.Merit = 1000;
        }

        Assert.Null(world.TakeFieldObstacle(hero, army));
        Submit(simulation, hero, ref sequence, (t, p, q) => new TakeFieldCommand { Tick = t, PlayerId = p, Sequence = q, ArmyId = army.Id });
        Assert.Equal(hero.Id, army.General);
        Assert.Equal(army.Id, hero.Army);
        Assert.Equal(CharacterPost.General, hero.Post);
        if (world.CharacterById(previous) is { } before)
        {
            Assert.Equal(-1, before.Army);
        }

        int target = world.LinksOf(army.Node)[0];
        Submit(simulation, hero, ref sequence, (t, p, q) => new ArmyMoveCommand { Tick = t, PlayerId = p, Sequence = q, ArmyId = army.Id, Target = world.RegionData(target).Id });
        Assert.NotEqual(ArmyState.Idle, army.State);
        Submit(simulation, hero, ref sequence, (t, p, q) => new ArmyHaltCommand { Tick = t, PlayerId = p, Sequence = q, ArmyId = army.Id });
        StepHours(simulation, 30);
        if (army.Node >= 0 && army.State != ArmyState.InBattle)
        {
            Submit(simulation, hero, ref sequence, (t, p, q) => new StandDownCommand { Tick = t, PlayerId = p, Sequence = q });
            Assert.Equal(-1, hero.Army);
            Assert.NotEqual(hero.Id, army.General);
            Assert.Equal(army.Node, world.LocationOf(hero));
            Assert.Equal(CharacterPost.Courtier, hero.Post);
        }

        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void APlayedHeroAtCourtMayRideToTheCourtsArmiesButAGovernorMayNot()
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Start(404);
        CampaignWorld world = simulation.World;
        int court = world.Regions[hero.Region].Owner;
        Submit(simulation, hero, ref sequence, (t, p, q) => new EnterServiceCommand { Tick = t, PlayerId = p, Sequence = q, Faction = court });
        Assert.Equal(court, hero.Faction);
        Assert.True(world.MayTravel(hero), $"a sworn hero ({hero.Post}) may not ride");
        int next = world.LinksOf(hero.Region)[0];
        Submit(simulation, hero, ref sequence, (t, p, q) => new TravelCommand { Tick = t, PlayerId = p, Sequence = q, Region = next });
        Assert.Equal(next, hero.TravelTo);

        hero.Governs = hero.Region;
        Assert.False(world.MayTravel(hero));
        hero.Governs = -1;
    }

    [Fact]
    public void TwoRunsThroughTheHubHashAlike()
    {
        Assert.Equal(Run(403), Run(403));
    }

    private static ulong Run(ulong seed)
    {
        (Simulation<CampaignWorld> simulation, Character hero, int sequence) = Start(seed);
        CampaignWorld world = simulation.World;
        int court = world.Regions[hero.Region].Owner;
        Submit(simulation, hero, ref sequence, (t, p, q) => new EnterServiceCommand { Tick = t, PlayerId = p, Sequence = q, Faction = court });
        StepHours(simulation, 9);
        Submit(simulation, hero, ref sequence, (t, p, q) => new ActNowCommand { Tick = t, PlayerId = p, Sequence = q, Slot = new AgendaSlot(AgendaKind.Serve) });
        StepHours(simulation, 7);
        Submit(simulation, hero, ref sequence, (t, p, q) => new ActNowCommand { Tick = t, PlayerId = p, Sequence = q, Slot = new AgendaSlot(AgendaKind.Visit) });
        foreach (Army army in world.MusterAt(world.LocationOf(hero), court))
        {
            Submit(simulation, hero, ref sequence, (t, p, q) => new TakeFieldCommand { Tick = t, PlayerId = p, Sequence = q, ArmyId = army.Id });
        }

        StepHours(simulation, 48);
        Submit(simulation, hero, ref sequence, (t, p, q) => new StandDownCommand { Tick = t, PlayerId = p, Sequence = q });
        StepHours(simulation, 24);
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }

    private static Army FirstIdleArmy(CampaignWorld world, int faction)
    {
        foreach (Army army in world.Armies)
        {
            if (army.IsAlive && !army.Militia && !army.Free && army.Faction == faction && army.Node >= 0 && army.State == ArmyState.Idle
                && world.Regions[army.Node].Owner == faction && !world.IsHero(army.General))
            {
                return army;
            }
        }

        throw new InvalidOperationException("the court has no idle army at home");
    }

    private static (Simulation<CampaignWorld> Simulation, Character Hero, int Sequence) Start(ulong seed)
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon).WithHero(Hero())));
        Character hero = simulation.World.CharacterById(simulation.World.CreatedHero)!;
        int sequence = 0;
        Submit(simulation, hero, ref sequence, (t, p, q) => new ClaimHeroCommand { Tick = t, PlayerId = p, Sequence = q, CharacterId = hero.Id, Needs = true });
        return (simulation, hero, sequence);
    }

    private static void Submit(Simulation<CampaignWorld> simulation, Character hero, ref int sequence, Func<int, int, int, SimCommand> make)
    {
        CampaignWorld world = simulation.World;
        simulation.Submit(make(world.Tick, CampaignWorld.HeroPlayerId(hero.Id), sequence++));
        simulation.Step();
    }

    private static void StepHours(Simulation<CampaignWorld> simulation, int hours)
    {
        for (int i = 0; i < Math.Max(0, hours) * CampaignWorld.TicksPerHour; i++)
        {
            simulation.Step();
        }
    }
}
