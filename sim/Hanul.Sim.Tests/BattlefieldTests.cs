using Hanul.Sim.Battle;
using Hanul.Sim.Battle.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public class BattlefieldTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Karamsar = ContentId.Parse("core:culture/karamsar");

    [Theory]
    [InlineData(BattleWeather.Clear)]
    [InlineData(BattleWeather.Rain)]
    [InlineData(BattleWeather.Fog)]
    public void RangedPositionForecastUsesTheBattleWeatherAndTheShootersFooting(BattleWeather weather)
    {
        BattleWorld world = BattleWorld.Create(BattleSetup.Skirmish(Content.Value, 71, Hanmoe, Karamsar, weather: weather));
        Squad bow = world.Squads.First(squad => world.UnitTypeOf(squad).Stats.IsRanged);
        Squad melee = world.Squads.First(squad => !world.UnitTypeOf(squad).Stats.IsRanged);
        Fix64 range = world.UnitTypeOf(bow).Stats.Range;
        Fix64 weatherRange = WeatherRules.RangeFactor(weather);

        Assert.Equal(range * weatherRange, world.RangedReachAt(bow, Ground.Open));
        Assert.Equal(range * weatherRange, world.RangedReachAt(bow, Ground.Forest));
        Assert.Equal(range * Battlefield.RangeFactor(Ground.Hill) * weatherRange, world.RangedReachAt(bow, Ground.Hill));
        Assert.Equal(world.RangedReachAt(bow, Ground.Hill), world.RangedReachAt(bow, Ground.Wall));
        Assert.Null(world.RangedReachAt(melee, Ground.Hill));
    }

    [Theory]
    [InlineData(BattleWeather.Clear)]
    [InlineData(BattleWeather.Rain)]
    [InlineData(BattleWeather.Fog)]
    public void AHighFiringPositionCanReachVisibleEnemiesWithoutEnteringTheirRange(BattleWeather weather)
    {
        const int size = 200;
        var archer = ContentId.Parse("core:unit/hanmoe_archer");
        var infantry = ContentId.Parse("core:unit/hanmoe_infantry");
        FixVec2 enemyPost = FixVec2.FromInts(110, 100);
        var left = new ArmySetup(0, Hanmoe,
            [new SquadSetup(archer, 16, FixVec2.FromInts(70, 100), Fix64.Zero)]);
        var right = new ArmySetup(1, Hanmoe,
            [
                new SquadSetup(archer, 16, enemyPost, Fix64.Pi),
                new SquadSetup(infantry, 16, enemyPost, Fix64.Pi),
                new SquadSetup(archer, 16, enemyPost, Fix64.Pi),
            ]);
        byte[] cells = Battlefield.Flat(size).Cells.ToArray();
        for (int y = 0; y < 98; y++)
            cells[y * size + 110] = (byte)Ground.Hill;
        var field = Battlefield.FromCells(size, Terrain.Plain, cells);
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, 71, left, right, field: field, weather: weather));
        Squad bow = world.Squads[0], enemyBow = world.Squads[1], hiddenBow = world.Squads[3];
        hiddenBow.Hidden = true;

        Fix64 flatReach = world.RangedReachAt(bow, Ground.Open)!.Value;
        Fix64 distance = flatReach * Fix64.FromFraction(11, 10);
        FixVec2 low = enemyPost - new FixVec2(distance, Fix64.Zero);
        FixVec2 high = enemyPost - new FixVec2(Fix64.Zero, distance);
        FixVec2 nearer = enemyPost - new FixVec2(flatReach * Fix64.FromFraction(3, 4), Fix64.Zero);
        Assert.Equal(Ground.Hill, world.GroundAt(high));

        var before = new SimWriter();
        world.Save(before);
        Assert.Equal(default, world.PreviewRangedExchange(bow, low));
        Assert.Equal(new RangedExchange(2, 0), world.PreviewRangedExchange(bow, high));
        Assert.Equal(new RangedExchange(2, 1), world.PreviewRangedExchange(bow, nearer));
        Assert.Equal(default, world.PreviewRangedExchange(bow, enemyPost));
        var after = new SimWriter();
        world.Save(after);
        Assert.Equal(before.WrittenMemory.ToArray(), after.WrittenMemory.ToArray());

        enemyBow.BlindTicks = 1;
        Assert.Equal(new RangedExchange(2, 0), world.PreviewRangedExchange(bow, nearer));
        enemyBow.BlindTicks = 0;
        bow.BlindTicks = 1;
        Assert.Equal(new RangedExchange(0, 1), world.PreviewRangedExchange(bow, nearer));
        bow.BlindTicks = 0;
        enemyBow.State = SquadState.Routing;
        Assert.Equal(new RangedExchange(2, 0), world.PreviewRangedExchange(bow, nearer));
    }

    [Theory]
    [InlineData(BattleWeather.Clear)]
    [InlineData(BattleWeather.Fog)]
    public void ALongMarchCanCrossFireEvenWhenBothEndpointsAreSafe(BattleWeather weather)
    {
        var bowType = ContentId.Parse("core:unit/hanmoe_archer");
        FixVec2 centre = FixVec2.FromInts(100, 100);
        var left = new ArmySetup(0, Hanmoe, [new SquadSetup(bowType, 16, FixVec2.FromInts(45, 100), Fix64.Zero)]);
        var right = new ArmySetup(1, Hanmoe,
            [new SquadSetup(bowType, 16, centre, Fix64.Pi), new SquadSetup(bowType, 16, centre, Fix64.Pi)]);
        var world = BattleWorld.Create(new BattleSetup(Content.Value, 87, left, right, field: Battlefield.Flat(200), weather: weather));
        Squad marching = world.Squads[0], first = world.Squads[1], second = world.Squads[2];
        Fix64 reach = world.RangedReachAt(first, Ground.Open)!.Value;
        Fix64 margin = reach + Fix64.FromInt(4);
        FixVec2 from = centre - new FixVec2(margin, Fix64.Zero);
        FixVec2 to = centre + new FixVec2(margin, Fix64.Zero);
        var threats = new EngineRouteThreats();
        var spans = new List<EngineRouteThreats.Span>();
        Assert.Equal(0, world.PreviewRangedExchange(marching, from).ReturnFire);
        Assert.Equal(0, world.PreviewRangedExchange(marching, to).ReturnFire);

        threats.ObserveMarchArchers(world, marching.Side);
        Fix64 exposure = threats.CollectMarchExposedSpans(from, [to], spans);
        Assert.Equal(2, spans.Count);
        Assert.True(spans[0].To.X < centre.X && spans[1].From.X > centre.X);
        Fix64 expected = (reach - Fix64.FromInt(2)) * 2;
        Assert.True(Fix64.Abs(exposure - expected) <= Fix64.FromFraction(1, 10));

        var saved = new SimWriter();
        world.Save(saved);
        MarchDetour detour = Assert.IsType<MarchDetour>(
            world.PreviewMarchDetour(marching, from, [to], threats, spans, exposure));
        Assert.Equal(to, detour.Destination);
        Assert.True(detour.ExtraDistance > Fix64.Zero);
        Assert.True(world.CanFollowMarchDetour(marching, from, detour));
        var detourSpans = new List<EngineRouteThreats.Span>();
        Fix64 detourExposure = threats.CollectMarchExposedSpans(from,
            [detour.Entry, detour.Exit, detour.Destination], detourSpans);
        Assert.True(detourExposure < exposure);
        Assert.Equal(exposure - detourExposure, detour.ExposureReduction);
        var afterPreview = new SimWriter();
        world.Save(afterPreview);
        Assert.Equal(saved.WrittenMemory.ToArray(), afterPreview.WrittenMemory.ToArray());
        Assert.False(world.CanFollowMarchDetour(marching, from,
            detour with { Entry = FixVec2.FromInts(-1, 100) }));

        second.Hidden = true;
        threats.ObserveMarchArchers(world, marching.Side);
        Assert.Equal(exposure, threats.CollectMarchExposedSpans(from, [to], spans));
        first.BlindTicks = 1;
        threats.ObserveMarchArchers(world, marching.Side);
        Assert.Equal(Fix64.Zero, threats.CollectMarchExposedSpans(from, [to], spans));
        Assert.Empty(spans);
    }

    [Fact]
    public void ForestBornSoldiersKeepTheirPaceInTheWoodsAndHalfTheCoverAgainstThem()
    {
        Assert.True(Battlefield.SpeedFactor(Ground.Forest, UnitTraits.None, mounted: false) < Fix64.One);
        Assert.Equal(Fix64.One, Battlefield.SpeedFactor(Ground.Forest, UnitTraits.ForestBorn, mounted: false));
        Fix64 plain = Battlefield.CoverFactor(Ground.Open, Ground.Forest, UnitTraits.None);
        Fix64 forestBorn = Battlefield.CoverFactor(Ground.Open, Ground.Forest, UnitTraits.ForestBorn);
        Assert.Equal(plain / Fix64.FromInt(2), forestBorn);
        Assert.Equal(Battlefield.CoverFactor(Ground.Open, Ground.Open, UnitTraits.None), Battlefield.CoverFactor(Ground.Open, Ground.Open, UnitTraits.ForestBorn));
    }

    [Fact]
    public void WaterAndMarshFolkCrossWetGroundAtFullPaceAndStrikeHarderThere()
    {
        Assert.True(Battlefield.SpeedFactor(Ground.Water, UnitTraits.None, mounted: false) < Fix64.One);
        Assert.Equal(Fix64.One, Battlefield.SpeedFactor(Ground.Water, UnitTraits.Amphibious, mounted: false));
        Assert.Equal(Fix64.One, Battlefield.SpeedFactor(Ground.Ford, UnitTraits.Amphibious, mounted: true));
        Assert.Equal(Fix64.One, Battlefield.SpeedFactor(Ground.Marsh, UnitTraits.MarshBorn, mounted: false));
        Assert.True(Battlefield.SpeedFactor(Ground.Water, UnitTraits.MarshBorn, mounted: false) < Fix64.One);
        Assert.True(Battlefield.TraitFooting(UnitTraits.Amphibious, Ground.Water) > 0);
        Assert.True(Battlefield.TraitFooting(UnitTraits.MarshBorn, Ground.Marsh) > 0);
        Assert.Equal(0, Battlefield.TraitFooting(UnitTraits.Amphibious, Ground.Open));
        Assert.Equal(0, Battlefield.TraitFooting(UnitTraits.None, Ground.Marsh));
    }

    [Fact]
    public void SwiftSoldiersRunFasterOnOpenGroundAndElusiveOnesAreHarderToHit()
    {
        Assert.True(Battlefield.SpeedFactor(Ground.Open, UnitTraits.Swift, mounted: false) > Fix64.One);
        Assert.True(Battlefield.SpeedFactor(Ground.Road, UnitTraits.Swift, mounted: false) > Battlefield.SpeedFactor(Ground.Road, UnitTraits.None, mounted: false));
        Assert.Equal(Battlefield.SpeedFactor(Ground.Forest, UnitTraits.None, mounted: false), Battlefield.SpeedFactor(Ground.Forest, UnitTraits.Swift, mounted: false));
        Fix64 plain = Battlefield.CoverFactor(Ground.Open, Ground.Open, UnitTraits.None);
        Assert.True(Battlefield.CoverFactor(Ground.Open, Ground.Open, UnitTraits.Elusive) < plain);
    }

    [Fact]
    public void GiantsAreAlwaysHitAndStoneFootedSoldiersStandFirmOnAHill()
    {
        Assert.Equal(Fix64.One, Battlefield.CoverFactor(Ground.Open, Ground.Forest, UnitTraits.Giant));
        Assert.Equal(Fix64.One, Battlefield.CoverFactor(Ground.Hill, Ground.Hill, UnitTraits.Giant));
        Assert.True(Battlefield.TraitFooting(UnitTraits.StoneFooted, Ground.Hill) > 0);
        Assert.Equal(0, Battlefield.TraitFooting(UnitTraits.StoneFooted, Ground.Open));
    }

    [Fact]
    public void TheSameSeedDrawsTheSameField()
    {
        Battlefield a = Battlefield.Generate(123, Terrain.River);
        Battlefield b = Battlefield.Generate(123, Terrain.River);
        Assert.True(a.Cells.SequenceEqual(b.Cells));
        Assert.Equal(a.Checksum, b.Checksum);
        Assert.NotEqual(a.Checksum, Battlefield.Generate(124, Terrain.River).Checksum);
        Assert.NotEqual(a.Checksum, Battlefield.Generate(123, Terrain.Forest).Checksum);
    }

    [Fact]
    public void EveryTerrainDrawsAFieldWithFeaturesAndTheFlatFieldHasNone()
    {
        foreach (Terrain terrain in Enum.GetValues<Terrain>())
        {
            Battlefield field = Battlefield.Generate(7, terrain);
            Assert.False(field.IsFlat);
            Assert.Equal(terrain, field.Terrain);
            Assert.True(field.Count(Ground.Road) > 200, $"{terrain} has no road across the field.");
            Battlefield small = Battlefield.Generate(7, terrain, 40);
            Assert.Equal(40, small.Size);
        }

        Assert.True(Battlefield.Flat(200).IsFlat);
    }

    [Fact]
    public void RiverFieldsHaveWaterDownTheMiddleAndFordsAcrossIt()
    {
        Battlefield field = Battlefield.Generate(99, Terrain.River);
        Assert.True(field.Count(Ground.Water) > 600);
        Assert.True(field.Count(Ground.Ford) > 40);
        for (int y = 0; y < field.Size; y++)
        {
            bool wet = false;
            for (int x = field.Size * 40 / 100; x < field.Size * 60 / 100; x++)
            {
                wet |= field.At(x, y) is Ground.Water or Ground.Ford;
            }

            Assert.True(wet, $"Row {y} has no river.");
        }

        Battlefield coast = Battlefield.Generate(99, Terrain.Coast);
        Assert.True(coast.Count(Ground.Water) > 800);
    }

    [Fact]
    public void DeploymentZonesStayClearOfWaterAndTrees()
    {
        foreach (Terrain terrain in Enum.GetValues<Terrain>())
        {
            for (ulong seed = 1; seed <= 6; seed++)
            {
                Battlefield field = Battlefield.Generate(seed, terrain);
                foreach ((int x0, int x1) in new[] { (58, 82), (118, 142) })
                {
                    for (int y = 62; y <= 138; y++)
                    {
                        for (int x = x0; x <= x1; x++)
                        {
                            Ground ground = field.At(x, y);
                            Assert.True(ground is Ground.Open or Ground.Road or Ground.Hill, $"{terrain} seed {seed}: {ground} at {x},{y} in a deployment zone.");
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void WoodsAndMudSlowMountsMoreThanMen()
    {
        Assert.Equal(Fix64.One, Battlefield.SpeedFactor(Ground.Open, mounted: true));
        Assert.True(Battlefield.SpeedFactor(Ground.Forest, mounted: true) < Battlefield.SpeedFactor(Ground.Forest, mounted: false));
        Assert.True(Battlefield.SpeedFactor(Ground.Marsh, mounted: true) < Battlefield.SpeedFactor(Ground.Marsh, mounted: false));
        Assert.True(Battlefield.SpeedFactor(Ground.Water, mounted: false) < Battlefield.SpeedFactor(Ground.Ford, mounted: false));
        Assert.True(Battlefield.SpeedFactor(Ground.Road, mounted: false) > Fix64.One);
        Assert.True(Battlefield.AllowsCharge(Ground.Open));
        Assert.True(Battlefield.AllowsCharge(Ground.Road));
        Assert.False(Battlefield.AllowsCharge(Ground.Forest));
        Assert.False(Battlefield.AllowsCharge(Ground.Water));
    }

    [Fact]
    public void HeightAndCoverChangeBlowsAndArrows()
    {
        Assert.Equal(1, Battlefield.MeleeBonus(Ground.Hill, Ground.Open));
        Assert.Equal(-1, Battlefield.MeleeBonus(Ground.Open, Ground.Hill));
        Assert.Equal(0, Battlefield.MeleeBonus(Ground.Hill, Ground.Hill));
        Assert.Equal(-2, Battlefield.MeleeBonus(Ground.Water, Ground.Open));
        Assert.Equal(-3, Battlefield.MeleeBonus(Ground.Water, Ground.Hill));
        Assert.Equal(Fix64.One, Battlefield.CoverFactor(Ground.Open, Ground.Open));
        Assert.True(Battlefield.CoverFactor(Ground.Open, Ground.Forest) < Fix64.One);
        Assert.True(Battlefield.CoverFactor(Ground.Open, Ground.Hill) < Fix64.One);
        Assert.Equal(Fix64.One, Battlefield.CoverFactor(Ground.Hill, Ground.Hill));
        Assert.True(Battlefield.RangeFactor(Ground.Hill) > Fix64.One);

        UnitType infantry = Content.Value.UnitsOf(Hanmoe).First(u => u.Role == UnitRole.Infantry);
        int level = BattleWorld.MeleeDamage(infantry, infantry, charging: false, roll: 2);
        Assert.Equal(level + 1, BattleWorld.MeleeDamage(infantry, infantry, charging: false, roll: 2, footing: 1));
    }

    [Fact]
    public void TheFlatFieldLeavesTheBenchmarkUnchanged()
    {
        BattleSetup plain = BattleSetup.Skirmish(Content.Value, 42, Hanmoe, Karamsar);
        BattleSetup explicitFlat = BattleSetup.Skirmish(Content.Value, 42, Hanmoe, Karamsar, terrain: null);
        Assert.True(plain.Field.IsFlat);
        Assert.Equal(Run(plain, 300), Run(explicitFlat, 300));
    }

    [Fact]
    public void BattlesOnADrawnFieldAreDeterministic()
    {
        BattleSetup a = BattleSetup.Skirmish(Content.Value, 42, Hanmoe, Karamsar, terrain: Terrain.River);
        BattleSetup b = BattleSetup.Skirmish(Content.Value, 42, Hanmoe, Karamsar, terrain: Terrain.River);
        Assert.False(a.Field.IsFlat);
        Assert.Equal(Run(a, 600), Run(b, 600));
        Assert.NotEqual(Run(a, 600), Run(BattleSetup.Skirmish(Content.Value, 42, Hanmoe, Karamsar), 600));
    }

    [Fact]
    public void ASnapshotOfADrawnFieldRestoresAndRefusesAnotherField()
    {
        BattleSetup setup = BattleSetup.Skirmish(Content.Value, 5, Hanmoe, Karamsar, terrain: Terrain.Jungle);
        var reference = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        var ai = new[] { new BattleAi(0, playerId: 0, 1), new BattleAi(1, playerId: 1, 2) };
        for (int tick = 0; tick < 400; tick++)
        {
            Drive(reference, ai);
        }

        var writer = new SimWriter();
        reference.World.Save(writer);

        var resumed = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        resumed.World.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(reference.World.Tick, resumed.World.Tick);
        for (int tick = 0; tick < 200; tick++)
        {
            foreach (BattleAi commander in ai)
            {
                foreach (SimCommand command in commander.Think(reference.World))
                {
                    reference.Submit(command);
                    resumed.Submit(command);
                }
            }

            Assert.Equal(reference.Step(), resumed.Step());
        }

        BattleSetup elsewhere = BattleSetup.Skirmish(Content.Value, 5, Hanmoe, Karamsar, terrain: Terrain.Desert);
        BattleWorld other = BattleWorld.Create(elsewhere);
        Assert.Throws<InvalidDataException>(() => other.Load(new SimReader(writer.WrittenMemory)));
    }

    [Fact]
    public void WadingSoldiersCrossSlowerThanMarchingOnes()
    {
        Battlefield wet = Battlefield.Generate(3, Terrain.River);
        BattleSetup setup = BattleSetup.Skirmish(Content.Value, 3, Hanmoe, Karamsar, terrain: Terrain.River);
        BattleWorld world = BattleWorld.Create(setup);
        Squad infantry = world.Squads.First(q => q.Side == 0 && world.UnitTypeOf(q).Role == UnitRole.Infantry);
        FixVec2 start = infantry.Anchor;
        int row = start.Y.FloorToInt();
        int riverX = -1;
        for (int x = wet.Size * 40 / 100; x < wet.Size * 60 / 100 && riverX < 0; x++)
        {
            if (wet.At(x, row) == Ground.Water && wet.At(x + 1, row) == Ground.Water && wet.At(x + 2, row) == Ground.Water)
            {
                riverX = x + 1;
            }
        }

        Assert.True(riverX > 0, "No river on the squad's row.");

        // Ordered into the middle of the river, the squad walks the bank and then wades the last leg.
        world.Advance(new SimCommand[]
        {
            new SquadOrderCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = infantry.Id, Order = SquadOrderKind.MoveTo, TargetPosition = new FixVec2(Fix64.FromInt(riverX) + Fix64.Half, start.Y) },
        });
        Fix64 onLand = Fix64.Zero;
        Fix64 inWater = Fix64.Zero;
        int landTicks = 0;
        int waterTicks = 0;
        FixVec2 previous = world.Squads[infantry.Id].Anchor;
        for (int tick = 1; tick < 2400 && world.Squads[infantry.Id].Order == SquadOrderKind.MoveTo; tick++)
        {
            Ground footing = wet.At(previous);
            world.Advance(Array.Empty<SimCommand>());
            FixVec2 now = world.Squads[infantry.Id].Anchor;
            Fix64 step = FixVec2.Distance(previous, now);
            if (footing == Ground.Water)
            {
                inWater += step;
                waterTicks++;
            }
            else if (footing == Ground.Open)
            {
                onLand += step;
                landTicks++;
            }

            previous = now;
        }

        Assert.True(waterTicks > 0, "The squad never waded.");
        Assert.True(landTicks > 0);
        Assert.True(inWater / waterTicks < onLand / landTicks / 2, $"Wading {inWater / waterTicks} vs marching {onLand / landTicks}.");
    }

    private static ulong Run(BattleSetup setup, int ticks)
    {
        var simulation = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        var ai = new[] { new BattleAi(0, playerId: 0, 1), new BattleAi(1, playerId: 1, 2) };
        ulong hash = 0;
        for (int tick = 0; tick < ticks; tick++)
        {
            hash = Drive(simulation, ai);
        }

        return hash;
    }

    private static ulong Drive(Simulation<BattleWorld> simulation, BattleAi[] ai)
    {
        foreach (BattleAi commander in ai)
        {
            foreach (SimCommand command in commander.Think(simulation.World))
            {
                simulation.Submit(command);
            }
        }

        return simulation.Step();
    }
}
