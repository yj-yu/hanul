using Hanul.Sim.Battle;
using Hanul.Sim.Battle.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>Flank and rear attacks, what formations give and cost, battle weather and riders that ride round a pinned enemy.</summary>
public class TacticsTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Karamsar = ContentId.Parse("core:culture/karamsar");
    private static readonly ContentId HanmoeInfantry = ContentId.Parse("core:unit/hanmoe_infantry");
    private static readonly ContentId HanmoeCavalry = ContentId.Parse("core:unit/hanmoe_cavalry");
    private static readonly ContentId KaramsarInfantry = ContentId.Parse("core:unit/karamsar_infantry");

    [Fact]
    public void ABlowLandsOnTheFrontTheFlankOrTheRearOfASquad()
    {
        // A squad at the origin facing +x.
        FixVec2 target = FixVec2.Zero;
        Fix64 cos = Fix64.One;
        Fix64 sin = Fix64.Zero;

        Assert.Equal(StrikeAspect.Front, Flanking.AspectOf(FixVec2.FromInts(1, 0), target, cos, sin, FormationKind.Line));
        Assert.Equal(StrikeAspect.Front, Flanking.AspectOf(FixVec2.FromInts(2, 1), target, cos, sin, FormationKind.Line));
        Assert.Equal(StrikeAspect.Flank, Flanking.AspectOf(FixVec2.FromInts(0, 1), target, cos, sin, FormationKind.Line));
        Assert.Equal(StrikeAspect.Flank, Flanking.AspectOf(FixVec2.FromInts(-1, -2), target, cos, sin, FormationKind.Line));
        Assert.Equal(StrikeAspect.Rear, Flanking.AspectOf(FixVec2.FromInts(-1, 0), target, cos, sin, FormationKind.Line));
        Assert.Equal(StrikeAspect.Rear, Flanking.AspectOf(FixVec2.FromInts(-2, 1), target, cos, sin, FormationKind.Column));
    }

    [Fact]
    public void ASquareHasNoFlankOrRear()
    {
        Assert.Equal(StrikeAspect.Front, Flanking.AspectOf(FixVec2.FromInts(-1, 0), FixVec2.Zero, Fix64.One, Fix64.Zero, FormationKind.Square));
        Assert.Equal(StrikeAspect.Front, Flanking.AspectOf(FixVec2.FromInts(0, 1), FixVec2.Zero, Fix64.One, Fix64.Zero, FormationKind.Square));
    }

    [Fact]
    public void BlowsInTheSideAndBackHurtMoreAndOpenOrderBleeds()
    {
        UnitType infantry = Content.Value.GetUnit(HanmoeInfantry);
        int front = BattleWorld.MeleeDamage(infantry, infantry, charging: false, roll: 1);

        Assert.Equal(front + Flanking.FlankBonus, BattleWorld.MeleeDamage(infantry, infantry, false, 1, aspect: StrikeAspect.Flank));
        Assert.Equal(front + Flanking.RearBonus, BattleWorld.MeleeDamage(infantry, infantry, false, 1, aspect: StrikeAspect.Rear));
        Assert.Equal(front + Flanking.OpenOrderPenalty, BattleWorld.MeleeDamage(infantry, infantry, false, 1, targetFormation: FormationKind.Loose));
        Assert.Equal(front + Flanking.OpenOrderPenalty, BattleWorld.MeleeDamage(infantry, infantry, false, 1, targetFormation: FormationKind.Column));
        Assert.Equal(front, BattleWorld.MeleeDamage(infantry, infantry, false, 1, targetFormation: FormationKind.Square));
    }

    [Fact]
    public void MudSnowAndSquaresTakeTheWeightOutOfACharge()
    {
        UnitType horse = Content.Value.GetUnit(HanmoeCavalry);
        UnitType footman = Content.Value.GetUnit(KaramsarInfantry);
        int standing = BattleWorld.MeleeDamage(horse, footman, charging: false, roll: 0);
        int full = BattleWorld.MeleeDamage(horse, footman, charging: true, roll: 0);
        Assert.Equal(standing + horse.Stats.Charge, full);

        Assert.Equal(2, WeatherRules.ChargeDivisor(BattleWeather.Rain));
        Assert.Equal(2, WeatherRules.ChargeDivisor(BattleWeather.Snow));
        Assert.Equal(1, WeatherRules.ChargeDivisor(BattleWeather.Fog));
        Assert.Equal(2, Flanking.ChargeDivisor(FormationKind.Square));
        Assert.Equal(standing + horse.Stats.Charge / 2, BattleWorld.MeleeDamage(horse, footman, true, 0, chargeDivisor: 2));
        Assert.Equal(standing + horse.Stats.Charge / 4, BattleWorld.MeleeDamage(horse, footman, true, 0, chargeDivisor: 4));
    }

    [Fact]
    public void AClearSkyChangesNothingAndBadWeatherShortensBowsAndSlowsRiders()
    {
        Assert.Equal(Fix64.One, WeatherRules.RangeFactor(BattleWeather.Clear));
        Assert.Equal(Fix64.One, WeatherRules.HitFactor(BattleWeather.Clear));
        Assert.Equal(Fix64.One, WeatherRules.SpeedFactor(BattleWeather.Clear, mounted: true));
        Assert.Equal(1, WeatherRules.ChargeDivisor(BattleWeather.Clear));

        foreach (BattleWeather weather in new[] { BattleWeather.Rain, BattleWeather.Fog, BattleWeather.Snow })
        {
            Assert.True(WeatherRules.RangeFactor(weather) < Fix64.One, $"{weather} keeps full range");
        }

        Assert.True(WeatherRules.RangeFactor(BattleWeather.Fog) < WeatherRules.RangeFactor(BattleWeather.Rain));
        Assert.True(WeatherRules.SpeedFactor(BattleWeather.Snow, mounted: true) < WeatherRules.SpeedFactor(BattleWeather.Snow, mounted: false));
        Assert.True(WeatherRules.SpeedFactor(BattleWeather.Rain, mounted: true) < Fix64.One);
        Assert.Equal(Fix64.One, WeatherRules.SpeedFactor(BattleWeather.Rain, mounted: false));
    }

    [Fact]
    public void TheSeasonSetsTheOddsOfTheSky()
    {
        Calendar calendar = Content.Value.Calendars.First();
        Season summer = calendar.Seasons.First(s => s.Id == "summer");
        Season winter = calendar.Seasons.First(s => s.Id == "winter");
        var summerSkies = new int[4];
        var winterSkies = new int[4];
        for (ulong seed = 1; seed <= 400; seed++)
        {
            summerSkies[(int)WeatherRules.Draw(seed, summer.Weather)]++;
            winterSkies[(int)WeatherRules.Draw(seed, winter.Weather)]++;
        }

        Assert.Equal(0, summerSkies[(int)BattleWeather.Snow]);
        Assert.True(summerSkies[(int)BattleWeather.Rain] > 100, $"summer rained {summerSkies[(int)BattleWeather.Rain]} times in 400");
        Assert.True(winterSkies[(int)BattleWeather.Snow] > 100, $"winter snowed {winterSkies[(int)BattleWeather.Snow]} times in 400");
        Assert.Equal(0, winterSkies[(int)BattleWeather.Rain]);
        Assert.Equal(BattleWeather.Clear, WeatherRules.Draw(7, null));
        Assert.Equal(BattleWeather.Clear, WeatherRules.Draw(7, new WeatherOdds()));
        Assert.Equal(WeatherRules.Draw(99, winter.Weather), WeatherRules.Draw(99, winter.Weather));
    }

    [Fact]
    public void ASquadStruckFromBehindBleedsAndBreaksSoonerThanOneStruckInTheFace()
    {
        (BattleWorld facing, Squad facingDefender) = Duel(defenderFacing: Fix64.Pi);
        (BattleWorld turned, Squad turnedDefender) = Duel(defenderFacing: Fix64.Zero);
        int facingBroke = -1;
        int turnedBroke = -1;
        for (int tick = 0; tick < 2400 && (facingBroke < 0 || turnedBroke < 0); tick++)
        {
            facing.Advance(Array.Empty<SimCommand>());
            turned.Advance(Array.Empty<SimCommand>());
            facingBroke = facingBroke < 0 && facingDefender.State == SquadState.Routing ? tick : facingBroke;
            turnedBroke = turnedBroke < 0 && turnedDefender.State == SquadState.Routing ? tick : turnedBroke;
        }

        Assert.Equal(0, facingDefender.RearHits);
        Assert.True(turnedDefender.RearHits > 0, "Nobody struck the turned squad from behind.");
        Assert.True(turnedBroke >= 0, "The turned squad never broke.");
        Assert.True(facingBroke < 0 || turnedBroke < facingBroke, $"turned broke at {turnedBroke}, facing at {facingBroke}");
    }

    [Fact]
    public void RidersSwingRoundAPinnedEnemyAndStrikeItsSideOrBack()
    {
        var left = new ArmySetup(0, Hanmoe, new[]
        {
            new SquadSetup(HanmoeInfantry, 60, FixVec2.FromInts(96, 100), Fix64.Zero),
            new SquadSetup(HanmoeCavalry, 30, FixVec2.FromInts(84, 128), Fix64.Zero),
        });
        var right = new ArmySetup(1, Karamsar, new[]
        {
            // Twice as many: it holds the infantry long enough for the riders to come round.
            new SquadSetup(KaramsarInfantry, 120, FixVec2.FromInts(104, 100), Fix64.Pi),
        });
        var simulation = new Simulation<BattleWorld>(BattleWorld.Create(new BattleSetup(Content.Value, 11, left, right)));
        var ai = new[] { new BattleAi(0, playerId: 0, 3), new BattleAi(1, playerId: 1, 4) };
        bool rodeWide = false;
        var log = new List<string>();
        Squad riders = simulation.World.Squads[1];
        Squad pinned = simulation.World.Squads[2];
        for (int tick = 0; tick < SimClock.BattleTicksPerSecond * 50 && !simulation.World.IsOver; tick++)
        {
            foreach (BattleAi commander in ai)
            {
                foreach (SimCommand command in commander.Think(simulation.World))
                {
                    simulation.Submit(command);
                }
            }

            simulation.Step();
            rodeWide |= riders.Order == SquadOrderKind.MoveTo;
            if (tick % 40 == 0)
            {
                log.Add($"t={tick} riders {riders.Order} {riders.State} @({riders.Anchor.X.FloorToInt()},{riders.Anchor.Y.FloorToInt()}) a={riders.Alive} pinned {pinned.State} @({pinned.Anchor.X.FloorToInt()},{pinned.Anchor.Y.FloorToInt()}) f={pinned.Facing.ToDouble():F2} a={pinned.Alive} fl={pinned.FlankHits} re={pinned.RearHits}");
            }
        }

        Assert.True(rodeWide, "The riders charged straight in.");
        Assert.True(pinned.RearHits + pinned.FlankHits > 0, string.Join("\n", log));
    }

    [Fact]
    public void WeatherIsPartOfTheStateAndASnapshotRefusesAnotherSky()
    {
        BattleSetup rain = BattleSetup.Skirmish(Content.Value, 8, Hanmoe, Karamsar, weather: BattleWeather.Rain);
        BattleSetup clear = BattleSetup.Skirmish(Content.Value, 8, Hanmoe, Karamsar);
        var a = new Simulation<BattleWorld>(BattleWorld.Create(rain));
        var b = new Simulation<BattleWorld>(BattleWorld.Create(clear));
        Assert.NotEqual(a.Step(), b.Step());

        var ai = new[] { new BattleAi(0, playerId: 0, 1), new BattleAi(1, playerId: 1, 2) };
        for (int tick = 0; tick < 500; tick++)
        {
            Drive(a, ai);
        }

        var writer = new SimWriter();
        a.World.Save(writer);
        var resumed = new Simulation<BattleWorld>(BattleWorld.Create(rain));
        resumed.World.Load(new SimReader(writer.WrittenMemory));
        for (int tick = 0; tick < 200; tick++)
        {
            foreach (BattleAi commander in ai)
            {
                foreach (SimCommand command in commander.Think(a.World))
                {
                    a.Submit(command);
                    resumed.Submit(command);
                }
            }

            Assert.Equal(a.Step(), resumed.Step());
        }

        Assert.Equal(a.World.Squads.Sum(q => q.FlankHits), resumed.World.Squads.Sum(q => q.FlankHits));
        Assert.Throws<InvalidDataException>(() => BattleWorld.Create(clear).Load(new SimReader(writer.WrittenMemory)));
    }

    /// <summary>An attacking squad marching on a defender that holds, either facing it or with its back turned.</summary>
    private static (BattleWorld World, Squad Defender) Duel(Fix64 defenderFacing)
    {
        var left = new ArmySetup(0, Hanmoe, new[] { new SquadSetup(HanmoeInfantry, 60, FixVec2.FromInts(90, 100), Fix64.Zero) });
        var right = new ArmySetup(1, Karamsar, new[] { new SquadSetup(KaramsarInfantry, 60, FixVec2.FromInts(100, 100), defenderFacing) });
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, 21, left, right));
        world.Advance(new SimCommand[]
        {
            new SquadOrderCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = 0, Order = SquadOrderKind.Attack, TargetSquadId = 1 },
        });
        return (world, world.Squads[1]);
    }

    private static void Drive(Simulation<BattleWorld> simulation, BattleAi[] ai)
    {
        foreach (BattleAi commander in ai)
        {
            foreach (SimCommand command in commander.Think(simulation.World))
            {
                simulation.Submit(command);
            }
        }

        simulation.Step();
    }
}
