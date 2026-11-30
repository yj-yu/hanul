using Hanul.Sim.Battle;
using Hanul.Sim.Battle.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>Encirclement and death ground, the feigned retreat's disorder, the crane's wings and the fish-scale wedge.</summary>
public class StratagemTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Karamsar = ContentId.Parse("core:culture/karamsar");
    private static readonly ContentId HanmoeInfantry = ContentId.Parse("core:unit/hanmoe_infantry");
    private static readonly ContentId HanmoeCavalry = ContentId.Parse("core:unit/hanmoe_cavalry");
    private static readonly ContentId KaramsarInfantry = ContentId.Parse("core:unit/karamsar_infantry");

    [Fact]
    public void EightDirectionsCoverTheCompass()
    {
        Assert.Equal(0, Stratagems.Octant(FixVec2.FromInts(5, 1)));
        Assert.Equal(1, Stratagems.Octant(FixVec2.FromInts(3, 3)));
        Assert.Equal(2, Stratagems.Octant(FixVec2.FromInts(0, 4)));
        Assert.Equal(3, Stratagems.Octant(FixVec2.FromInts(-2, 2)));
        Assert.Equal(4, Stratagems.Octant(FixVec2.FromInts(-6, 0)));
        Assert.Equal(5, Stratagems.Octant(FixVec2.FromInts(-1, -1)));
        Assert.Equal(6, Stratagems.Octant(FixVec2.FromInts(1, -7)));
        Assert.Equal(7, Stratagems.Octant(FixVec2.FromInts(4, -4)));
        Assert.Equal(Encirclement.None, Stratagems.Judge(4));
        Assert.Equal(Encirclement.Encircled, Stratagems.Judge(5));
        Assert.Equal(Encirclement.Trapped, Stratagems.Judge(8));
    }

    [Fact]
    public void ASquadWithNoWayOutFightsToTheLastWhileAGapLetsItBreak()
    {
        BattleWorld trapped = Surround(sides: 8);
        BattleWorld gapped = Surround(sides: 7);
        bool sawTrapped = false;
        bool sawEncircled = false;
        bool trappedRouted = false;
        int gappedRoutTick = -1;
        for (int tick = 0; tick < SimClock.BattleTicksPerSecond * 90; tick++)
        {
            trapped.Advance(Array.Empty<SimCommand>());
            gapped.Advance(Array.Empty<SimCommand>());
            Squad inner = trapped.Squads[0];
            sawTrapped |= inner.Encirclement == Encirclement.Trapped;
            trappedRouted |= inner.State == SquadState.Routing && inner.Encirclement == Encirclement.Trapped;
            sawEncircled |= gapped.Squads[0].Encirclement == Encirclement.Encircled;
            if (gappedRoutTick < 0 && gapped.Squads[0].State == SquadState.Routing)
            {
                gappedRoutTick = tick;
            }
        }

        Assert.True(sawTrapped, "The ring never closed.");
        Assert.True(sawEncircled, "The gapped ring never counted as an encirclement.");
        Assert.False(trappedRouted, "Men with nowhere to run ran.");
        Assert.True(gappedRoutTick > 0, "The encircled squad never broke for its way out.");
        Assert.True(trapped.Squads[0].TimesEncircled > 0);
    }

    [Fact]
    public void ChasingAFallingBackEnemyStringsTheChasersOutAndTheyPayForIt()
    {
        UnitType infantry = Content.Value.GetUnit(HanmoeInfantry);
        int steady = BattleWorld.MeleeDamage(infantry, infantry, charging: false, roll: 1);
        Assert.Equal(steady + Stratagems.DisorderBonus, BattleWorld.MeleeDamage(infantry, infantry, false, 1, situation: Stratagems.DisorderBonus));

        var left = new ArmySetup(0, Hanmoe, new[] { new SquadSetup(HanmoeInfantry, 30, FixVec2.FromInts(100, 100), Fix64.Zero) });
        var right = new ArmySetup(1, Karamsar, new[] { new SquadSetup(KaramsarInfantry, 30, FixVec2.FromInts(110, 100), Fix64.Pi) });
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, 4, left, right));
        world.Advance(new SimCommand[]
        {
            new SquadOrderCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = 0, Order = SquadOrderKind.Retreat },
            new SquadOrderCommand { Tick = 0, PlayerId = 1, Sequence = 0, SquadId = 1, Order = SquadOrderKind.Attack, TargetSquadId = 0 },
        });
        for (int tick = 1; tick < SimClock.BattleTicksPerSecond * 2; tick++)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        Assert.True(world.Squads[1].DisorderTicks > 0, "Chasing a withdrawing squad left the chasers in order.");
        Assert.Equal(0, world.Squads[0].DisorderTicks);

        // The feigning squad wheels about and its blows land on men still strung out.
        world.Advance(new SimCommand[]
        {
            new SquadOrderCommand { Tick = world.Tick, PlayerId = 0, Sequence = 1, SquadId = 0, Order = SquadOrderKind.Attack, TargetSquadId = 1 },
        });
        for (int tick = 0; tick < SimClock.BattleTicksPerSecond * 6; tick++)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        Assert.True(world.Squads[1].DisorderedHits > 0, "No blow caught the pursuers in disorder.");
    }

    [Fact]
    public void TheCraneThrowsItsWingsForwardAndTheWedgeLeadsWithAPoint()
    {
        int craneWidth = FormationLayout.WidthFor(FormationKind.Crane, 40);
        Assert.Equal(20, craneWidth);
        FixVec2 centre = FormationLayout.LocalSlot(FormationKind.Crane, craneWidth, 10);
        FixVec2 wing = FormationLayout.LocalSlot(FormationKind.Crane, craneWidth, 0);
        Assert.True(wing.X > centre.X + Fix64.FromInt(3), "The crane's wings do not reach forward.");

        int wedgeWidth = FormationLayout.WidthFor(FormationKind.Wedge, 25);
        Assert.Equal(new FixVec2(Fix64.Zero, Fix64.Zero), FormationLayout.LocalSlot(FormationKind.Wedge, wedgeWidth, 0));
        Assert.Equal(new FixVec2(-Fix64.One, -Fix64.One), FormationLayout.LocalSlot(FormationKind.Wedge, wedgeWidth, 1));
        Assert.Equal(new FixVec2(-Fix64.FromInt(2), Fix64.FromInt(2)), FormationLayout.LocalSlot(FormationKind.Wedge, wedgeWidth, 8));

        UnitType rider = Content.Value.GetUnit(HanmoeCavalry);
        UnitType foot = Content.Value.GetUnit(KaramsarInfantry);
        int line = BattleWorld.MeleeDamage(rider, foot, charging: true, roll: 1);
        int wedge = BattleWorld.MeleeDamage(rider, foot, true, 1, attackerFormation: FormationKind.Wedge);
        Assert.Equal(line + Stratagems.WedgePointBonus + rider.Stats.Charge * 3 / 2 - rider.Stats.Charge, wedge);
        Assert.Equal(
            BattleWorld.MeleeDamage(foot, rider, false, 1, aspect: StrikeAspect.Flank) + Stratagems.WedgeSideExposure,
            BattleWorld.MeleeDamage(foot, rider, false, 1, aspect: StrikeAspect.Flank, targetFormation: FormationKind.Wedge));
        Assert.Equal(
            BattleWorld.MeleeDamage(foot, foot, false, 1) + Stratagems.CraneCentreExposure,
            BattleWorld.MeleeDamage(foot, foot, false, 1, targetFormation: FormationKind.Crane));
    }

    [Fact]
    public void BattlesWithStratagemsReplayExactlyFromASave()
    {
        BattleSetup setup = BattleSetup.Skirmish(Content.Value, 21, ContentId.Parse("core:culture/jargai"), Hanmoe);
        var a = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        var ai = new[] { new BattleAi(0, playerId: 0, 1), new BattleAi(1, playerId: 1, 2) };
        for (int tick = 0; tick < SimClock.BattleTicksPerSecond * 40; tick++)
        {
            foreach (BattleAi commander in ai)
            {
                foreach (SimCommand command in commander.Think(a.World))
                {
                    a.Submit(command);
                }
            }

            a.Step();
        }

        var writer = new SimWriter();
        a.World.Save(writer);
        var resumed = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        resumed.World.Load(new SimReader(writer.WrittenMemory));
        for (int tick = 0; tick < SimClock.BattleTicksPerSecond * 40 && !a.World.IsOver; tick++)
        {
            Assert.Equal(a.Step(), resumed.Step());
        }

        Assert.Contains(a.World.Squads, q => q.Formation is FormationKind.Wedge or FormationKind.Crane);

        while (!a.World.IsOver && a.World.Tick < 12000)
        {
            foreach (BattleAi commander in ai)
            {
                foreach (SimCommand command in commander.Think(a.World))
                {
                    a.Submit(command);
                }
            }

            a.Step();
        }

        // The winner's report grades it above the loser's and lists the flank blows it landed.
        int winner = a.World.Winner;
        Assert.InRange(winner, 0, 1);
        BattleReport won = BattleReport.For(a.World, winner);
        BattleReport lost = BattleReport.For(a.World, 1 - winner);
        Assert.True(won.Score > lost.Score);
        Assert.True("SABCD".IndexOf(won.Grade) <= "SABCD".IndexOf(lost.Grade));
        Assert.Contains(won.Stratagems, t => t.Kind == StratagemKind.Flank);
    }

    [Fact]
    public void FireArrowsSetTheWoodsAlightUnlessItRains()
    {
        BattleWorld clear = WoodsUnderFire(BattleWeather.Clear);
        BattleWorld rain = WoodsUnderFire(BattleWeather.Rain);
        Assert.True(clear.Fires.Burning.Count + clear.Fires.Burnt.Count > 5, "Fire arrows into dry woods lit nothing.");
        Assert.Equal(0, rain.Fires.Burning.Count + rain.Fires.Burnt.Count);
        Assert.True(clear.Squads[1].Alive < rain.Squads[1].Alive, "The burning woods hurt nobody.");
        Assert.True(clear.Squads[0].FireArrows);

        // Burnt-out woods are open ground: no cover, no hiding.
        int burnt = clear.Fires.Burnt.Count > 0 ? clear.Fires.Burnt[0] : -1;
        if (burnt >= 0)
        {
            FixVec2 ash = FixVec2.FromInts(burnt % 200, burnt / 200);
            Assert.Equal(Ground.Open, clear.GroundAt(ash));
        }
    }

    /// <summary>Hanmoe archers shooting fire arrows into a karamsar squad standing in a wood, for 40 seconds.</summary>
    private static BattleWorld WoodsUnderFire(BattleWeather weather)
    {
        var cells = new byte[200 * 200];
        for (int y = 88; y <= 112; y++)
        {
            for (int x = 112; x <= 128; x++)
            {
                cells[y * 200 + x] = (byte)Ground.Forest;
            }
        }

        Battlefield wood = Battlefield.FromCells(200, Terrain.Forest, cells);
        var left = new ArmySetup(0, Hanmoe, new[] { new SquadSetup(ContentId.Parse("core:unit/hanmoe_archer"), 40, FixVec2.FromInts(110, 100), Fix64.Zero) });
        var right = new ArmySetup(1, Karamsar, new[] { new SquadSetup(KaramsarInfantry, 40, FixVec2.FromInts(118, 100), Fix64.Pi) });
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, 5, left, right, field: wood, weather: weather));
        world.Advance(new SimCommand[]
        {
            new SquadFireCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = 0, Fire = true },
            new SquadOrderCommand { Tick = 0, PlayerId = 0, Sequence = 1, SquadId = 0, Order = SquadOrderKind.Hold },
        });
        for (int tick = 1; tick < SimClock.BattleTicksPerSecond * 40; tick++)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        return world;
    }

    /// <summary>A hanmoe squad of 20 ringed, on all eight sides or on seven with the east left open, by karamsar squads of 8.</summary>
    private static BattleWorld Surround(int sides)
    {
        var inner = new SquadSetup(HanmoeInfantry, 20, FixVec2.FromInts(100, 100), Fix64.Zero, FormationKind.Square);
        var ring = new List<SquadSetup>();
        int[][] offsets =
        {
            new[] { -5, 0 }, new[] { -4, 4 }, new[] { 0, 5 }, new[] { 4, 4 }, new[] { 0, -5 }, new[] { -4, -4 }, new[] { 4, -4 }, new[] { 5, 0 },
        };
        for (int k = 0; k < sides; k++)
        {
            FixVec2 at = FixVec2.FromInts(100 + offsets[k][0], 100 + offsets[k][1]);
            FixVec2 inward = FixVec2.FromInts(100, 100) - at;
            ring.Add(new SquadSetup(KaramsarInfantry, 8, at, inward.Angle(), FormationKind.Square));
        }

        var left = new ArmySetup(0, Hanmoe, new[] { inner });
        var right = new ArmySetup(1, Karamsar, ring.ToArray());
        return BattleWorld.Create(new BattleSetup(Content.Value, 9, left, right));
    }
}
