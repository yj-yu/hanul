using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>War beasts that break run through whoever stands behind them; ordinary routers only run.</summary>
public class TrampleTests
{
    private const ulong Seed = 17;
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Fact]
    public void RoutingElephantsTrampleTheirOwnLevies()
    {
        Simulation<BattleWorld> sim = ElephantsBreakingThroughLevies("core:unit/mahadipa_cavalry");
        int before = LevyHp(sim.World);
        sim.Run(SimClock.BattleTicksPerSecond * 8);

        Assert.Equal(SquadState.Routing, sim.World.Squads[0].State);
        int lost = before - LevyHp(sim.World);
        Assert.True(lost > 300, $"the levies behind the elephants only lost {lost} hp");
    }

    [Fact]
    public void RoutingRidersLeaveTheirOwnLeviesAlone()
    {
        Simulation<BattleWorld> sim = ElephantsBreakingThroughLevies("core:unit/mahadipa_infantry");
        int before = LevyHp(sim.World);
        sim.Run(SimClock.BattleTicksPerSecond * 8);

        Assert.Equal(SquadState.Routing, sim.World.Squads[0].State);
        Assert.Equal(before, LevyHp(sim.World));
    }

    /// <summary>A Mahadipa squad between the enemy and its own levies, with its morale knocked out so it breaks at once.</summary>
    private static Simulation<BattleWorld> ElephantsBreakingThroughLevies(string breakingUnit)
    {
        ContentId mahadipa = ContentId.Parse("core:culture/mahadipa");
        var setup = new BattleSetup(
            Content.Value,
            Seed,
            new ArmySetup(0, mahadipa, new[]
            {
                new SquadSetup(ContentId.Parse(breakingUnit), 30, FixVec2.FromInts(100, 100), Fix64.Zero),
                new SquadSetup(ContentId.Parse("core:unit/mahadipa_spear"), 60, FixVec2.FromInts(93, 100), Fix64.Zero),
            }),
            new ArmySetup(1, ContentId.Parse("core:culture/cheonwon"), new[]
            {
                new SquadSetup(ContentId.Parse("core:unit/cheonwon_infantry"), 60, FixVec2.FromInts(106, 100), Fix64.Pi),
            }));
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        sim.Run(1);
        sim.World.Squads[0].Morale = Fix64.Zero;
        return sim;
    }

    private static int LevyHp(BattleWorld world)
    {
        Squad levies = world.Squads[1];
        int hp = 0;
        for (int i = levies.FirstSoldier; i < levies.FirstSoldier + levies.SoldierCount; i++)
        {
            hp += world.Soldiers[i].Hp;
        }

        return hp;
    }
}
