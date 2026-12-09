using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignReinforcementPriorityTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId Solbeol = ContentId.Parse("core:region/solbeol");
    private static readonly ContentId Baramjae = ContentId.Parse("core:region/baramjae");
    private static readonly ContentId Spears = ContentId.Parse("core:unit/hanmoe_spear");

    [Fact]
    public void ARealRetreatUsesTheSameRecruitsForTheChosenUnitOnce()
    {
        var (setup, control) = AfterSolbeol();
        CampaignWorld normal = control.World;
        var preferred = Load(setup, Save(normal));
        CampaignWorld choice = preferred.World;
        int town = normal.RegionIndexOf(Baramjae);
        int newDay = CampaignWorld.TicksPerDay;
        int[] survivors = Counts(normal);
        int[] normalAfter = [survivors[0] + 3, survivors[1], survivors[2], survivors[3]];
        int[] preferredAfter = [survivors[0], survivors[1] + 3, survivors[2], survivors[3]];
        Assert.Equal(0, normal.Regions[town].Recruits);
        Assert.Equal(Hash(normal), Hash(choice));

        Submit(preferred, Spears);
        preferred.Advance();
        control.Advance();
        Assert.Equal(Spears, choice.ReinforcementPriorityOf(0));
        Assert.Equal(Counts(normal), Counts(choice));
        Assert.NotEqual(Hash(normal), Hash(choice));

        byte[] saved = Save(choice);
        var replay = Load(setup, saved);
        Assert.Equal(saved, Save(replay.World));
        Assert.Equal(Hash(choice), Hash(replay.World));

        ToTick(control, newDay);
        ToTick(preferred, newDay);
        ToTick(replay, newDay);
        Assert.Equal(Hash(choice), Hash(replay.World));
        Assert.Equal(normalAfter, Counts(normal));
        Assert.Equal(preferredAfter, Counts(choice));
        Assert.Equal(normal.Armies[0].Strength, choice.Armies[0].Strength);
        Assert.Equal(normal.Armies[0].Food, choice.Armies[0].Food);
        Assert.Equal(normal.Regions[town].Food, choice.Regions[town].Food);
        Assert.Equal(normal.Regions[town].Recruits, choice.Regions[town].Recruits);
        Assert.Equal(survivors, choice.Armies[0].Squads.Select(squad => squad.Veterans));
        Assert.Null(choice.ReinforcementPriorityOf(0));
        Assert.Equal(3, Assert.Single(choice.Events, e => e.Kind == CampaignEventKind.ReinforcementPriorityApplied).Amount);

        AdvanceToNextBattle(control, town);
        AdvanceToNextBattle(preferred, town);
        var controlBattle = Assert.Single(normal.PendingBattles);
        var chosenBattle = Assert.Single(choice.PendingBattles);
        var controlField = CampaignBattles.Setup(normal, controlBattle, CampaignBattles.SeedFor(normal.Seed, controlBattle));
        var chosenField = CampaignBattles.Setup(choice, chosenBattle, CampaignBattles.SeedFor(choice.Seed, chosenBattle));
        Assert.Equal(normalAfter[1], controlField.Armies[0].Squads.Single(s => s.UnitType == Spears).Soldiers);
        Assert.Equal(preferredAfter[1], chosenField.Armies[0].Squads.Single(s => s.UnitType == Spears).Soldiers);
    }

    [Theory]
    [InlineData("manual")]
    [InlineData("moving")]
    [InlineData("battle")]
    [InlineData("ownership")]
    public void AChoiceThatWasValidCanBeWithdrawnOrLoseEligibility(string change)
    {
        var (_, run) = AfterSolbeol();
        CampaignWorld world = run.World;
        Army army = world.Armies[0];
        int original = army.Node;
        int[] survivors = Counts(world);
        Submit(run, Spears, playerId: 1);
        Submit(run, Spears, region: world.RegionIndexOf(Solbeol), sequence: 1);
        Submit(run, ContentId.Parse("core:unit/cheonwon_archer"), sequence: 2);
        run.Advance();
        Assert.Null(world.ReinforcementPriorityOf(army.Id));

        Submit(run, Spears);
        run.Advance();
        Assert.Equal(Spears, world.ReinforcementPriorityOf(army.Id));

        switch (change)
        {
            case "manual":
                Submit(run, null);
                run.Advance();
                break;
            case "moving":
                run.Submit(new ArmyMoveCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, ArmyId = army.Id, Target = Solbeol });
                run.Advance();
                Assert.Equal(ArmyState.Marching, army.State);
                break;
            case "battle":
                AdvanceToNextBattle(run, original);
                Assert.Equal(ArmyState.InBattle, army.State);
                break;
            case "ownership":
                world.Regions[original].Owner = 1;
                run.Advance();
                break;
        }

        Assert.Null(world.ReinforcementPriorityOf(army.Id));
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.ReinforcementPriorityCancelled);
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.ReinforcementPriorityApplied);
        Assert.Equal(survivors, Counts(world));
    }

    private static (CampaignSetup, Simulation<CampaignWorld>) AfterSolbeol()
    {
        ContentDatabase content = Content.Value;
        var factions = new[]
        {
            new FactionSetup(Hanmoe, content.GetCulture(Hanmoe).Names),
            new FactionSetup(Cheonwon, content.GetCulture(Cheonwon).Names),
        };
        // The regional field and retreat destination stay fixed for this campaign test.
        var start = new CampaignSetup(content, 2, factions, new[]
        {
            new ArmyPlacement(0, Solbeol, CampaignSetup.StandardArmy(content, Hanmoe, 1), FoodDays: 4),
            new ArmyPlacement(1, Solbeol, CampaignSetup.StandardArmy(content, Cheonwon, 1), FoodDays: 5),
        }, content.GetScenario(CampaignSetup.BorderWarScenario).Regions!.Select(content.GetRegion).ToArray());
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(start));
        CampaignWorld world = simulation.World;
        simulation.Advance();
        var pending = Assert.Single(world.PendingBattles);
        // Exercise the actual encounter/result/retreat pipeline, not the battle AI's
        // current balance. A host may report either winner; this fixture needs A to lose.
        Assert.Equal(0, pending.ArmyA);
        Assert.Equal(1, pending.ArmyB);
        var survivorsA = world.Armies[0].Squads.Select(squad => squad.Count / 2).ToArray();
        var survivorsB = world.Armies[1].Squads.Select(squad => squad.Count - 1).ToArray();
        Assert.Equal(4, survivorsA.Length);
        Assert.All(survivorsA, survivors => Assert.True(survivors > 0));
        simulation.Submit(new BattleResultCommand
        {
            Tick = world.Tick,
            PlayerId = 0,
            Sequence = 0,
            BattleId = pending.Id,
            Winner = 1,
            SurvivorsA = survivorsA,
            SurvivorsB = survivorsB,
        });
        simulation.Advance();

        int home = world.RegionIndexOf(Baramjae);
        Army army = world.Armies[0];
        while (world.Tick < CampaignWorld.TicksPerDay && (army.Node != home || army.State != ArmyState.Idle))
        {
            simulation.Advance();
        }

        Assert.Equal(home, army.Node);
        Assert.Equal(ArmyState.Idle, army.State);
        Assert.True(world.Tick < CampaignWorld.TicksPerDay - 5);
        return (start, simulation);
    }

    private static void AdvanceToNextBattle(Simulation<CampaignWorld> run, int region)
    {
        CampaignWorld world = run.World;
        // Place the opposing army on the same node so the real encounter scan opens a second battle.
        world.Armies[1].Node = region;
        world.Armies[1].Path.Clear();
        world.Armies[1].State = ArmyState.Idle;
        world.Armies[1].GraceTicks = 0;
        world.Armies[0].GraceTicks = 0;
        run.Advance();
        Assert.Single(world.PendingBattles);
    }

    private static int[] Counts(CampaignWorld world) => world.Armies[0].Squads.Select(squad => squad.Count).ToArray();

    private static void Submit(Simulation<CampaignWorld> run, ContentId? unit, int playerId = 0, int? region = null, int sequence = 0) =>
        run.Submit(new ArmyReinforcementPriorityCommand
        {
            Tick = run.World.Tick, PlayerId = playerId, Sequence = sequence, ArmyId = 0, Region = region ?? run.World.Armies[0].Node, Unit = unit,
        });

    private static void ToTick(Simulation<CampaignWorld> run, int tick)
    {
        while (run.World.Tick < tick)
        {
            run.Advance();
        }
    }

    private static byte[] Save(CampaignWorld world)
    {
        var writer = new SimWriter();
        world.Save(writer);
        return writer.ToArray();
    }

    private static Simulation<CampaignWorld> Load(CampaignSetup setup, byte[] snapshot)
    {
        CampaignWorld world = CampaignWorld.Create(setup);
        world.Load(new SimReader(snapshot));
        return new Simulation<CampaignWorld>(world);
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}