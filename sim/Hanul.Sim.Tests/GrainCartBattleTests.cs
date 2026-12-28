using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class GrainCartBattleTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Fact]
    public void HoldingTheCartWinsAtThirtySecondsWithBothSidesStillStanding()
    {
        var world = BattleWorld.Create(Field(guardX: 68, raiderX: 140));
        Assert.True(world.GuardCart);
        Advance(world, SimClock.BattleTicks(30) - 1);
        Assert.False(world.IsOver);
        Assert.Equal(0, world.CartDangerTicks);
        Assert.Equal(0, world.CartDamage);
        world.Advance([]);
        Assert.Equal(0, world.Winner);
        Assert.True(world.CanStillFight(0) && world.CanStillFight(1));
    }

    [Theory]
    [InlineData(60, 140)] // The entire escort left the cart.
    [InlineData(69, 85)]  // A guard is nearby, but a raider alone reached the cart.
    public void SavingInDangerPreservesTheFiveSecondDeadline(int guardX, int raiderX)
    {
        var setup = Field(guardX, raiderX);
        var world = BattleWorld.Create(setup);
        Advance(world, SimClock.BattleTicks(2) - 1);
        Assert.Equal(0, world.CartDamage);
        world.Advance([]);
        Assert.Equal(SimClock.BattleTicks(2), world.CartDangerTicks);
        Assert.Equal(1, world.CartDamage);
        var saved = new SimWriter();
        world.Save(saved);
        var copy = BattleWorld.Create(Field(guardX, raiderX, guardCart: false));
        copy.Load(new SimReader(saved.WrittenMemory));
        Assert.True(copy.GuardCart);
        Assert.Equal(world.CartDangerTicks, copy.CartDangerTicks);
        Assert.Equal(world.CartDamage, copy.CartDamage);
        Assert.Equal(world.Tick, copy.Tick);

        int remaining = SimClock.BattleTicks(5) - world.Tick;
        Advance(world, remaining - 1);
        Advance(copy, remaining - 1);
        Assert.False(world.IsOver);
        Assert.False(copy.IsOver);
        Assert.Equal(2, copy.CartDamage);
        Assert.Equal(new Simulation<BattleWorld>(world).Step(), new Simulation<BattleWorld>(copy).Step());
        Assert.Equal(1, world.Winner);
        Assert.Equal(1, copy.Winner);
    }

    [Fact]
    public void RegainingCoverInterruptsTheTimerButDoesNotRecoverLostSacks()
    {
        var world = BattleWorld.Create(Field(guardX: 60, raiderX: 140, general: true));
        void BreakCover(int ticks)
        {
            world.Generals[0].Position = FixVec2.FromInts(62, 100);
            Advance(world, ticks);
            world.Generals[0].Position = BattleWorld.CartPosition;
            world.Advance([]);
            Assert.Equal(0, world.CartDangerTicks);
        }

        BreakCover(SimClock.BattleTicks(2) - 1);
        BreakCover(1);
        Assert.Equal(0, world.CartDamage);
        BreakCover(SimClock.BattleTicks(2));
        Assert.Equal(1, world.CartDamage);
        BreakCover(SimClock.BattleTicks(4));
        Assert.Equal(2, world.CartDamage);
        Advance(world, BattleWorld.CartHoldTicks - world.Tick);
        Assert.Equal(0, world.Winner);
        Assert.Equal(2, world.CartDamage);
    }

    [Fact]
    public void AClockOnlySnapshotDoesNotInventPastDamage()
    {
        var field = Field(guardX: 60, raiderX: 140);
        var world = BattleWorld.Create(field);
        Advance(world, SimClock.BattleTicks(2));
        var saved = new SimWriter();
        world.Save(saved);
        // No skill casts in this field. Replace the final CRT2 clock and
        // sack count with the clock-only record used by pre-damage builds.
        byte[] legacy = saved.WrittenMemory.Span[..^1].ToArray();
        "CRT1"u8.CopyTo(legacy.AsSpan(legacy.Length - 8));
        var copy = BattleWorld.Create(field);
        copy.Load(new SimReader(legacy));
        Assert.Equal(0, copy.CartDamage);
        Assert.Equal(world.CartDangerTicks, copy.CartDangerTicks);
        var again = new SimWriter();
        copy.Save(again);
        Assert.Equal(legacy, again.WrittenMemory.ToArray());
        Assert.NotEqual(new Simulation<BattleWorld>(world).Step(), new Simulation<BattleWorld>(copy).Step());
    }

    [Fact]
    public void AGeneralCanContestTheCartWhileTheSquadIsAway()
    {
        var world = BattleWorld.Create(Field(guardX: 60, raiderX: 85, general: true));
        Advance(world, SimClock.BattleTicks(5));
        Assert.False(world.IsOver);
        Assert.Equal(0, world.CartDangerTicks);
    }

    [Fact]
    public void AnOrdinaryFieldHasNeitherCartDeadline()
    {
        var ordinary = BattleWorld.Create(Field(guardX: 60, raiderX: 85, guardCart: false));
        var saved = new SimWriter();
        ordinary.Save(saved);
        var world = BattleWorld.Create(Field(guardX: 60, raiderX: 85));
        Advance(world, SimClock.BattleTicks(2));
        Assert.Equal(1, world.CartDamage);
        world.Load(new SimReader(saved.WrittenMemory));
        Assert.False(world.GuardCart);
        Assert.Equal(0, world.CartDamage);
        Advance(world, SimClock.BattleTicks(30) + 1);
        Assert.False(world.IsOver);
        Assert.Equal(0, world.CartDangerTicks);
    }

    // A single holding infantryman per side keeps combat and movement out of the timer tests.
    private static BattleSetup Field(int guardX, int raiderX, bool guardCart = true, bool general = false) => new(
        Content.Value, 7,
        new ArmySetup(0, ContentId.Parse("core:culture/cheonwon"),
            [new SquadSetup(ContentId.Parse("core:unit/cheonwon_infantry"), 1, FixVec2.FromInts(guardX, 100), Fix64.Zero)]),
        new ArmySetup(1, ContentId.Parse("core:culture/hanmoe"),
            [new SquadSetup(ContentId.Parse("core:unit/hanmoe_infantry"), 1, FixVec2.FromInts(raiderX, 100), Fix64.Pi)]),
        generals: general ? [new GeneralSetup(0, 0, FixVec2.FromInts(77, 100), Fix64.Zero)] : null)
        { GuardCart = guardCart };

    private static void Advance(BattleWorld world, int ticks)
    {
        for (int i = 0; i < ticks; i++) world.Advance([]);
    }
}
