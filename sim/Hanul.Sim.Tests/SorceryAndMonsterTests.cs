using Hanul.Sim.Battle;
using Hanul.Sim.Battle.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>Sorcerer circles and monsters: spells marked before they land, what each kind does, monsters' nerve and reach, and exact replay.</summary>
public sealed class SorceryAndMonsterTests
{
    private const ulong Seed = 23;
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Eldmark = ContentId.Parse("core:culture/eldmark");
    private static readonly string[] OldCultures = { "hanmoe", "cheonwon", "amanagi", "karamsar", "eldmark", "jargai", "mahadipa" };

    [Fact]
    public void EveryOldCultureFieldsACircleAndAMonster()
    {
        foreach (string name in OldCultures)
        {
            IReadOnlyList<UnitType> units = Content.Value.UnitsOf(ContentId.Parse("core:culture/" + name));
            UnitType circle = Assert.Single(units, u => u.Role == UnitRole.Support);
            Assert.NotNull(circle.Spell);
            Assert.True(circle.Stats.IsRanged, $"{circle.Id} should keep its distance like archers");
            UnitType beast = Assert.Single(units, u => u.Role == UnitRole.Unique);
            Assert.True((beast.Traits & UnitTraits.Monster) != 0, $"{beast.Id} is not tagged as a monster");
            Assert.Equal(2, beast.Sprite.Scale);
            Assert.True(beast.Stats.Cleave > 0);
        }
    }

    [Fact]
    public void AFireballIsMarkedBeforeItLandsAndBurnsTheSquadUnderIt()
    {
        Simulation<BattleWorld> sim = Duel("core:unit/eldmark_fire_alchemists", "core:unit/hanmoe_infantry", gap: 14);
        PendingSpell? marked = null;
        for (int t = 0; t < SimClock.BattleTicksPerSecond * 3 && marked is null; t++)
        {
            sim.Step();
            marked = sim.World.Spells.FirstOrDefault();
        }

        Assert.NotNull(marked);
        Assert.Equal(SpellKind.Fire, marked!.Kind);
        Assert.Equal(40, marked.LandTick - marked.CastTick);
        int before = SideHp(sim.World, 1);
        while (sim.World.Tick <= marked.LandTick)
        {
            Assert.Equal(before, SideHp(sim.World, 1));
            sim.Step();
        }

        Assert.Empty(sim.World.Spells);
        Assert.True(SideHp(sim.World, 1) < before - 300, $"the fireball only took {before - SideHp(sim.World, 1)} hp");
    }

    [Fact]
    public void AThunderboltThrowsTheSquadItHitsIntoDisorder()
    {
        Simulation<BattleWorld> sim = Duel("core:unit/cheonwon_thunder_daoists", "core:unit/hanmoe_infantry", gap: 12);
        Squad target = sim.World.Squads[1];
        for (int t = 0; t < SimClock.BattleTicksPerSecond * 4 && target.DisorderTicks == 0; t++)
        {
            sim.Step();
        }

        Assert.True(target.DisorderTicks > 0);
        Assert.True(sim.World.Squads[0].SpellCasts >= 1);
    }

    [Fact]
    public void AWardTakesAThirdOffTheHarmAFriendTakes()
    {
        int plain = LossesInMelee(ward: false);
        int warded = LossesInMelee(ward: true);
        Assert.True(warded * 4 < plain * 3, $"warded lost {warded} hp, unwarded {plain}");
    }

    [Fact]
    public void AHealingRiteMendsTheWounded()
    {
        var setup = new BattleSetup(
            Content.Value,
            Seed,
            new ArmySetup(0, Hanmoe, new[]
            {
                new SquadSetup(ContentId.Parse("core:unit/hanmoe_shaman_circle"), 20, FixVec2.FromInts(60, 100), Fix64.Zero),
                new SquadSetup(ContentId.Parse("core:unit/hanmoe_infantry"), 40, FixVec2.FromInts(66, 100), Fix64.Zero),
            }),
            new ArmySetup(1, Eldmark, new[]
            {
                new SquadSetup(ContentId.Parse("core:unit/eldmark_infantry"), 10, FixVec2.FromInts(180, 180), Fix64.Pi),
            }));
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        Squad hurt = sim.World.Squads[1];
        for (int i = hurt.FirstSoldier; i < hurt.FirstSoldier + hurt.SoldierCount; i++)
        {
            sim.World.SetHpForTests(i, 40);
        }

        int before = SquadHp(sim.World, hurt);
        sim.Run(SimClock.BattleTicksPerSecond * 2);
        Assert.True(sim.World.Squads[0].SpellCasts >= 1);
        Assert.True(SquadHp(sim.World, hurt) >= before + 40 * 30, $"the rite mended only {SquadHp(sim.World, hurt) - before} hp");
    }

    [Fact]
    public void DreadShakesMenButPassesMonstersBy()
    {
        Simulation<BattleWorld> men = Duel("core:unit/jargai_howling_shamans", "core:unit/hanmoe_infantry", gap: 14);
        Simulation<BattleWorld> beasts = Duel("core:unit/jargai_howling_shamans", "core:unit/hanmoe_sangun_tigers", gap: 14, count: 6);
        men.Run(SimClock.BattleTicksPerSecond * 3);
        beasts.Run(SimClock.BattleTicksPerSecond * 3);

        Assert.True(men.World.Squads[1].Morale < Fix64.FromInt(60), $"men kept morale {men.World.Squads[1].Morale}");
        Assert.Equal(Fix64.FromInt(75), beasts.World.Squads[1].Morale);
        Assert.Equal(0, beasts.World.Squads[0].SpellCasts);
    }

    [Fact]
    public void ACommanderPointsTheSpellWhereHeWants()
    {
        Simulation<BattleWorld> sim = Duel("core:unit/eldmark_fire_alchemists", "core:unit/hanmoe_infantry", gap: 40);
        FixVec2 spot = FixVec2.FromInts(70, 108);
        sim.Submit(new SquadCastCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = 0, Target = spot });
        PendingSpell? marked = null;
        for (int t = 0; t < SimClock.BattleTicksPerSecond * 2 && marked is null; t++)
        {
            sim.Step();
            marked = sim.World.Spells.FirstOrDefault();
        }

        Assert.NotNull(marked);
        Assert.Equal(spot, marked!.Target);
        Assert.False(sim.World.Squads[0].CastOrdered);
    }

    [Fact]
    public void AMonsterBlowCatchesTheMenBesideItsTarget()
    {
        int plain = KillsBy("core:unit/eldmark_moss_trolls", cleave: false);
        int sweeping = KillsBy("core:unit/eldmark_moss_trolls", cleave: true);
        Assert.True(sweeping > plain, $"with cleave {sweeping} hp taken, without {plain}");
    }

    [Fact]
    public void AFriendsRoutDoesNotShakeAMonster()
    {
        var setup = new BattleSetup(
            Content.Value,
            Seed,
            new ArmySetup(0, Eldmark, new[]
            {
                new SquadSetup(ContentId.Parse("core:unit/eldmark_infantry"), 30, FixVec2.FromInts(100, 100), Fix64.Zero),
                new SquadSetup(ContentId.Parse("core:unit/eldmark_moss_trolls"), 6, FixVec2.FromInts(96, 104), Fix64.Zero),
                new SquadSetup(ContentId.Parse("core:unit/eldmark_spear"), 30, FixVec2.FromInts(96, 96), Fix64.Zero),
            }),
            new ArmySetup(1, Hanmoe, new[]
            {
                new SquadSetup(ContentId.Parse("core:unit/hanmoe_infantry"), 60, FixVec2.FromInts(160, 100), Fix64.Pi),
            }));
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        sim.Run(1);
        sim.World.Squads[0].Morale = Fix64.Zero;
        Fix64 trolls = sim.World.Squads[1].Morale;
        Fix64 spears = sim.World.Squads[2].Morale;
        sim.Run(BattleWorld.MoraleCheckInterval);

        Assert.Equal(SquadState.Routing, sim.World.Squads[0].State);
        Assert.True(sim.World.Squads[2].Morale < spears);
        Assert.True(sim.World.Squads[1].Morale >= trolls);
    }

    [Fact]
    public void BattlesWithSorceryReplayExactlyFromASave()
    {
        BattleSetup setup = BattleSetup.Skirmish(Content.Value, Seed, Eldmark, Hanmoe, wonders: true);
        var a = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        var ai = new[] { new BattleAi(0, playerId: 0, 3), new BattleAi(1, playerId: 1, 4) };
        while (a.World.Spells.Count == 0 && a.World.Tick < SimClock.BattleTicks(120))
        {
            Drive(a, ai, null);
        }

        Assert.NotEmpty(a.World.Spells);
        var writer = new SimWriter();
        a.World.Save(writer);
        var resumed = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        resumed.World.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(a.World.Spells.Count, resumed.World.Spells.Count);
        for (int t = 0; t < SimClock.BattleTicks(40) && !a.World.IsOver; t++)
        {
            Drive(a, ai, resumed);
        }

        Assert.Equal(a.LastHash, resumed.LastHash);
        Assert.Equal(Run(setup), Run(setup));
    }

    [Fact]
    public void ArmiesWithoutWondersFightAsBefore()
    {
        BattleSetup plain = BattleSetup.Skirmish(Content.Value, Seed, Eldmark, Hanmoe);
        Assert.DoesNotContain(plain.Armies.SelectMany(a => a.Squads), s => Content.Value.GetUnit(s.UnitType).Role is UnitRole.Support or UnitRole.Unique);
        BattleSetup wonders = BattleSetup.Skirmish(Content.Value, Seed, Eldmark, Hanmoe, wonders: true);
        Assert.Equal(plain.Armies[0].Squads.Count + 2, wonders.Armies[0].Squads.Count);
    }

    /// <summary>One squad of each side facing across <paramref name="gap"/> tiles, no generals, nobody ordered to move.</summary>
    private static Simulation<BattleWorld> Duel(string left, string right, int gap, int count = 60)
    {
        UnitType l = Content.Value.GetUnit(ContentId.Parse(left));
        UnitType r = Content.Value.GetUnit(ContentId.Parse(right));
        var setup = new BattleSetup(
            Content.Value,
            Seed,
            new ArmySetup(0, l.Culture, new[] { new SquadSetup(l.Id, 20, FixVec2.FromInts(60, 100), Fix64.Zero) }),
            new ArmySetup(1, r.Culture, new[] { new SquadSetup(r.Id, count, FixVec2.FromInts(60 + gap, 100), Fix64.Pi) }));
        return new Simulation<BattleWorld>(BattleWorld.Create(setup));
    }

    /// <summary>Hp an Eldmark line loses in ten seconds of melee against Hanmoe foot, with or without a ward over it.</summary>
    private static int LossesInMelee(bool ward)
    {
        var setup = new BattleSetup(
            Content.Value,
            Seed,
            new ArmySetup(0, Eldmark, new[] { new SquadSetup(ContentId.Parse("core:unit/eldmark_infantry"), 40, FixVec2.FromInts(100, 100), Fix64.Zero) }),
            new ArmySetup(1, Hanmoe, new[] { new SquadSetup(ContentId.Parse("core:unit/hanmoe_infantry"), 40, FixVec2.FromInts(102, 100), Fix64.Pi) }));
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        int before = SquadHp(sim.World, sim.World.Squads[0]);
        for (int t = 0; t < SimClock.BattleTicks(10); t++)
        {
            if (ward)
            {
                sim.World.Squads[0].WardTicks = 100;
            }

            sim.Step();
        }

        return before - SquadHp(sim.World, sim.World.Squads[0]);
    }

    /// <summary>Hp six trolls take from a Hanmoe block in ten seconds, with their cleave as drawn or taken away.</summary>
    private static int KillsBy(string unit, bool cleave)
    {
        ContentDatabase content = Content.Value;
        UnitType troll = content.GetUnit(ContentId.Parse(unit));
        var setup = new BattleSetup(
            content,
            Seed,
            new ArmySetup(0, troll.Culture, new[] { new SquadSetup(troll.Id, 6, FixVec2.FromInts(100, 100), Fix64.Zero) }),
            new ArmySetup(1, Hanmoe, new[] { new SquadSetup(ContentId.Parse("core:unit/hanmoe_infantry"), 60, FixVec2.FromInts(103, 100), Fix64.Pi) }));
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        if (!cleave)
        {
            // The same trolls with their cleave struck out: swap the unit type the squad points at for a copy.
            UnitType plain = troll with { Stats = troll.Stats with { Cleave = 0 } };
            ReplaceUnit(sim.World, troll, plain);
        }

        int before = SideHp(sim.World, 1);
        sim.Run(SimClock.BattleTicks(10));
        return before - SideHp(sim.World, 1);
    }

    private static void ReplaceUnit(BattleWorld world, UnitType from, UnitType to)
    {
        System.Reflection.FieldInfo field = typeof(BattleWorld).GetField("_unitTypes", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var types = (UnitType[])field.GetValue(world)!;
        for (int i = 0; i < types.Length; i++)
        {
            if (types[i].Id == from.Id)
            {
                types[i] = to;
            }
        }
    }

    private static int SideHp(BattleWorld world, int side)
    {
        int hp = 0;
        foreach (Soldier s in world.Soldiers)
        {
            if (s.Side == side && s.IsAlive)
            {
                hp += s.Hp;
            }
        }

        return hp;
    }

    private static int SquadHp(BattleWorld world, Squad squad)
    {
        int hp = 0;
        for (int i = squad.FirstSoldier; i < squad.FirstSoldier + squad.SoldierCount; i++)
        {
            if (world.Soldiers[i].IsAlive)
            {
                hp += world.Soldiers[i].Hp;
            }
        }

        return hp;
    }

    private static void Drive(Simulation<BattleWorld> a, BattleAi[] ai, Simulation<BattleWorld>? b)
    {
        foreach (BattleAi side in ai)
        {
            foreach (SimCommand command in side.Think(a.World))
            {
                a.Submit(command);
                b?.Submit(command);
            }
        }

        a.Step();
        b?.Step();
    }

    private static ulong Run(BattleSetup setup)
    {
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        var ai = new[] { new BattleAi(0, playerId: 0, 3), new BattleAi(1, playerId: 1, 4) };
        for (int t = 0; t < SimClock.BattleTicks(90) && !sim.World.IsOver; t++)
        {
            Drive(sim, ai, null);
        }

        return sim.LastHash;
    }
}
