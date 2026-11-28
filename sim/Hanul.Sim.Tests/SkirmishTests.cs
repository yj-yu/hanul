using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>Shoot-and-fall-back: only ranged squads clearly faster than the enemy back away from it.</summary>
public class SkirmishTests
{
    private const ulong Seed = 31;
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Fact]
    public void HorseArchersFallBackFromSlowerInfantryAndKeepShooting()
    {
        Simulation<BattleWorld> sim = ArchersAgainstInfantry("core:unit/karamsar_archer", "core:culture/karamsar", "core:unit/amanagi_infantry", "core:culture/amanagi");
        Squad archers = sim.World.Squads[0];
        bool skirmished = false;
        for (int second = 0; second < 20; second++)
        {
            sim.Run(SimClock.BattleTicksPerSecond);
            skirmished |= archers.Skirmishing;
        }

        Assert.True(skirmished, "the horse archers never backed away");
        Assert.True(archers.Anchor.X < Fix64.FromInt(80), $"anchor stayed at x={archers.Anchor.X.ToDouble():F1}");
        Assert.Equal(40, archers.Alive);

        int infantryHp = sim.World.Soldiers.ToArray().Where(s => s.Side == 1).Sum(s => s.Hp);
        int startHp = 60 * Content.Value.GetUnit(ContentId.Parse("core:unit/amanagi_infantry")).Stats.Hp;
        Assert.True(infantryHp < startHp - 500, $"infantry only lost {startHp - infantryHp} hp while being kited");
    }

    [Fact]
    public void FootArchersCannotOutrunInfantryAndStandTheirGround()
    {
        Simulation<BattleWorld> sim = ArchersAgainstInfantry("core:unit/hanmoe_archer", "core:culture/hanmoe", "core:unit/cheonwon_infantry", "core:culture/cheonwon");
        Squad archers = sim.World.Squads[0];
        for (int second = 0; second < 20; second++)
        {
            sim.Run(SimClock.BattleTicksPerSecond);
            Assert.False(archers.Skirmishing, $"foot archers backed away at {second}s");
            if (archers.IsFighting)
            {
                Assert.True(archers.Anchor.X >= Fix64.FromInt(89), $"anchor drifted back to x={archers.Anchor.X.ToDouble():F1} at {second}s");
            }
        }

        Assert.True(archers.Alive < 40, "the infantry never caught the foot archers");
    }

    private static Simulation<BattleWorld> ArchersAgainstInfantry(string archerUnit, string archerCulture, string infantryUnit, string infantryCulture)
    {
        var setup = new BattleSetup(
            Content.Value,
            Seed,
            new ArmySetup(0, ContentId.Parse(archerCulture), new[] { new SquadSetup(ContentId.Parse(archerUnit), 40, FixVec2.FromInts(90, 100), Fix64.Zero) }),
            new ArmySetup(1, ContentId.Parse(infantryCulture), new[] { new SquadSetup(ContentId.Parse(infantryUnit), 60, FixVec2.FromInts(100, 100), Fix64.Pi) }));
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        sim.Submit(new SquadOrderCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = 0, Order = SquadOrderKind.Attack });
        sim.Submit(new SquadOrderCommand { Tick = 0, PlayerId = 1, Sequence = 0, SquadId = 1, Order = SquadOrderKind.Attack });
        return sim;
    }
}
