using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class ShiftWalkTests
{
    private const int Hour = CampaignWorld.TicksPerHour;
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    private static (CampaignWorld World, CampaignSaveHeader Header, SavedShiftWalk Walk) AtNoon()
    {
        var header = new CampaignSaveHeader(CampaignSetup.BorderWarScenario.Value, "core:culture/hanmoe",
            "core:culture/cheonwon", 7, -1, -1, Content.Value.Version, "Walk", "", "", 12 * Hour);
        var world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header).WithHero(new HeroSetup
        {
            GivenName = "다온", FamilyName = "솔내", Abilities = [55, 50, 45, 55, 45],
            Culture = ContentId.Parse(header.Right), Origin = ContentId.Parse("core:region/bukgwan"),
        }));
        var hero = world.People[world.CreatedHero];
        world.Advance([new ClaimHeroCommand
        {
            Tick = 0, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id, Needs = true,
        }]);
        while (world.Tick < header.Tick)
        {
            world.Advance([]);
        }
        var walk = new SavedShiftWalk(hero.Id, hero.Region, ulong.MaxValue, world.Tick, 14, 2, new BowlHome(4, 5),
            new(7, 8), new(11, 8), new BowlHome(9, 8), 8 * 256 + 231, 8 * 256 + 192, 0, false, "tavern");
        return (world, header with { HeroId = hero.Id }, walk);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WalkAndRestRoundTripWithoutChangingTheWorldOrEarlierSaves(bool resting)
    {
        var (world, header, walk) = AtNoon();
        var extras = new CampaignSaveExtras([], []);
        if (resting)
        {
            var bearer = new SavedBowlBearer(walk.Home!.Value, walk.Serial, walk.Look, walk.Work, true);
            extras = extras with { BowlRound = new(walk.Hero, walk.Region, world.Day, walk.Layout, bearer, null, true) };
            walk = walk with { Next = null, X256 = walk.Stop.X * 256 + 128, WaitMs = 18_000 };
        }
        else
        {
            walk = walk with { Returning = true, Venue = "smithy", Home = null };
        }
        var before = new StateHasher();
        world.WriteHash(before);
        var legacy = CampaignSaveFile.Write(header, extras, world);
        Assert.Equal(resting ? 45 : 1, CampaignSaveFile.ReadHeader(legacy).Version);
        var bytes = CampaignSaveFile.Write(header, extras with { ShiftWalk = walk }, world);
        var restored = CampaignSaveFile.Restore(Content.Value, bytes);
        Assert.Equal(47, restored.Header.Version);
        Assert.Equal(walk, restored.Extras.ShiftWalk);
        Assert.Null(restored.Extras.InnLunch);
        Assert.Equal(extras.BowlRound, restored.Extras.BowlRound);
        Assert.Equal(bytes, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
        var after = new StateHasher();
        restored.World.WriteHash(after);
        Assert.Equal(before.Finish(), after.Finish());

        // Discard an unrecognised venue without losing the bowl round or touching the snapshot.
        var encoded = new SimWriter();
        walk.Write(encoded);
        int offset = bytes.AsSpan().IndexOf(encoded.WrittenMemory.Span);
        Assert.True(offset >= 0);
        bytes[offset + encoded.WrittenMemory.Length - 1] = byte.MaxValue;
        var damaged = CampaignSaveFile.Restore(Content.Value, bytes);
        Assert.Null(damaged.Extras.ShiftWalk);
        Assert.Equal(legacy, CampaignSaveFile.Write(damaged.Header, damaged.Extras, damaged.World));
        Assert.Equal(legacy, CampaignSaveFile.Write(header, extras with { ShiftWalk = walk with { WaitMs = -1 } }, world));
    }

    [Fact]
    public void ASeatedGuestTakesPrecedenceOnlyWhileLunchIsValid()
    {
        var (world, header, walk) = AtNoon();
        var lunch = new SavedInnLunch(walk.Hero, walk.Region, walk.Layout, walk.Tick, 300, walk.Serial, walk.Look,
            walk.Home, walk.Work, new(11, 9));
        var extras = new CampaignSaveExtras([], []) { InnLunch = lunch, ShiftWalk = walk };
        var seated = CampaignSaveFile.Restore(Content.Value, CampaignSaveFile.Write(header, extras, world));
        Assert.Equal(46, seated.Header.Version);
        Assert.Equal(lunch, seated.Extras.InnLunch);
        Assert.Null(seated.Extras.ShiftWalk);
        var stale = extras with { InnLunch = lunch with { ElapsedMs = SavedInnLunch.DurationMs } };
        var outside = CampaignSaveFile.Restore(Content.Value, CampaignSaveFile.Write(header, stale, world));
        Assert.Equal(47, outside.Header.Version);
        Assert.Null(outside.Extras.InnLunch);
        Assert.Equal(walk, outside.Extras.ShiftWalk);
    }

    [Fact]
    public void InvalidPositionsAndExpiredShiftsCannotReturn()
    {
        var (world, header, walk) = AtNoon();
        var plan = world.TownPlanOf(walk.Region);
        Assert.False(walk.Fits(world, -1));
        SavedShiftWalk[] invalid =
        [
            walk with { Region = -1 }, walk with { Serial = -1 }, walk with { Look = 65_536 },
            walk with { Tick = world.Tick + 1 }, walk with { Tick = world.Tick - 1 },
            walk with { Work = new(-1, 0) }, walk with { Home = new BowlHome(0, -1) },
            walk with { Stop = new(0, plan.Height) }, walk with { Next = new BowlHome(plan.Width, 0) },
            walk with { X256 = -1 }, walk with { Y256 = plan.Height * 256 }, walk with { WaitMs = 18_001 },
            walk with { Next = null }, walk with { Venue = "" }, walk with { Venue = "unknown" },
            walk with { Venue = "home" }, walk with { Venue = "smithy" }, walk with { Venue = "plaza", Returning = true },
        ];
        foreach (var bad in invalid)
        {
            Assert.False(bad.Fits(world, header.HeroId));
        }

        AdvanceTo(13 * Hour - 1);
        Assert.True(walk.Fits(world, walk.Hero));
        world.Advance([]);
        Assert.False(walk.Fits(world, walk.Hero));
        AdvanceTo(17 * Hour);
        Assert.False(walk.Fits(world, walk.Hero));
        var evening = walk with { Tick = world.Tick, Venue = "home" };
        Assert.True(evening.Fits(world, walk.Hero));
        Assert.False((evening with { Venue = "tavern" }).Fits(world, walk.Hero));
        Assert.False((evening with { Returning = true, Venue = "smithy" }).Fits(world, walk.Hero));
        AdvanceTo(19 * Hour + Hour / 2 - 1);
        Assert.True(evening.Fits(world, walk.Hero));
        world.Advance([]);
        Assert.False(evening.Fits(world, walk.Hero));

        void AdvanceTo(int tick)
        {
            while (world.Tick < tick)
            {
                world.Advance([]);
            }
        }
    }
}
