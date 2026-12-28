using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class InnLunchTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private const int Noon = 12 * CampaignWorld.TicksPerHour;

    private static (CampaignWorld World, CampaignSaveHeader Header, SavedInnLunch Lunch) AtNoon()
    {
        var header = new CampaignSaveHeader(CampaignSetup.BorderWarScenario.Value, "core:culture/hanmoe",
            "core:culture/cheonwon", 7, -1, -1, Content.Value.Version, "Lunch", "", "", Noon);
        var setup = CampaignSaveFile.SetupFor(Content.Value, header).WithHero(new HeroSetup
        {
            GivenName = "다온", FamilyName = "솔내", Abilities = [55, 50, 45, 55, 45],
            Culture = ContentId.Parse(header.Right), Origin = ContentId.Parse("core:region/bukgwan"),
        });
        var world = CampaignWorld.Create(setup);
        var hero = world.People[world.CreatedHero];
        world.Advance([new ClaimHeroCommand
        {
            Tick = 0, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id, Needs = true,
        }]);
        while (world.Tick < Noon)
        {
            world.Advance([]);
        }
        var lunch = new SavedInnLunch(hero.Id, hero.Region, ulong.MaxValue, Noon, 1_237, 14, 2,
            new BowlHome(4, 5), new(7, 8), new(9, 10));
        return (world, header with { HeroId = hero.Id }, lunch);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LunchRoundTripsWithoutChangingEarlierSavesOrTheWorld(bool withHousehold)
    {
        var (world, header, guest) = AtNoon();
        var lunch = withHousehold ? guest : guest with { Home = null };
        var extras = new CampaignSaveExtras([], []);
        if (withHousehold)
        {
            var bearer = new SavedBowlBearer(guest.Home!.Value, guest.Serial, guest.Look, guest.Work, true);
            extras = extras with { BowlRound = new(guest.Hero, guest.Region, world.Day, guest.Layout, bearer, null, true) };
        }
        var before = CampaignSaveFile.Write(header, extras, world);
        var legacy = CampaignSaveFile.Restore(Content.Value, before);
        Assert.Equal(withHousehold ? 45 : 1, legacy.Header.Version);
        Assert.Null(legacy.Extras.InnLunch);

        var bytes = CampaignSaveFile.Write(header, extras with { InnLunch = lunch }, world);
        var restored = CampaignSaveFile.Restore(Content.Value, bytes);
        Assert.Equal(46, restored.Header.Version);
        Assert.Equal(lunch, restored.Extras.InnLunch);
        Assert.Equal(extras.BowlRound, restored.Extras.BowlRound);
        Assert.Equal(bytes, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
        Assert.Equal(before, CampaignSaveFile.Write(restored.Header, restored.Extras with { InnLunch = null }, restored.World));

        // A stale entry in a version 46 file must leave earlier extras and the snapshot intact.
        var encoded = new SimWriter();
        lunch.Write(encoded);
        int offset = bytes.AsSpan().IndexOf(encoded.WrittenMemory.Span);
        Assert.True(offset >= 0);
        encoded.Reset();
        (lunch with { Tick = Noon + 1 }).Write(encoded);
        encoded.WrittenMemory.Span.CopyTo(bytes.AsSpan(offset));
        var stale = CampaignSaveFile.Restore(Content.Value, bytes);
        Assert.Null(stale.Extras.InnLunch);
        Assert.Equal(before, CampaignSaveFile.Write(stale.Header, stale.Extras, stale.World));
    }

    [Fact]
    public void BreakUsesElapsedTimeAndCampaignMinutesAwayButEndsAtOne()
    {
        var (world, header, lunch) = AtNoon();
        lunch = lunch with { ElapsedMs = 399 };
        Assert.False((lunch with { Tick = Noon - 1 }).Fits(world, lunch.Hero));
        Assert.False((lunch with { Tick = Noon + 1 }).Fits(world, lunch.Hero));
        Assert.Equal(399, lunch.ElapsedAt(Noon));
        Assert.Equal(799, lunch.ElapsedAt(Noon + 1));
        Assert.Equal(36_000, lunch.ElapsedAt(int.MaxValue));
        for (int i = 0; i < 89; i++)
        {
            world.Advance([]);
        }
        Assert.Equal(35_999, lunch.ElapsedAt(world.Tick));
        Assert.True(lunch.Fits(world, lunch.Hero));
        Assert.False((lunch with { ElapsedMs = 400 }).Fits(world, lunch.Hero));
        world.Advance([]);
        Assert.False(lunch.Fits(world, lunch.Hero));
        var plain = new CampaignSaveExtras([], []);
        header = header with { Tick = world.Tick };
        Assert.Equal(CampaignSaveFile.Write(header, plain, world),
            CampaignSaveFile.Write(header, plain with { InnLunch = lunch }, world));

        lunch = lunch with { Tick = world.Tick };
        while (world.Tick < Noon + CampaignWorld.TicksPerHour - 1)
        {
            world.Advance([]);
        }
        Assert.True(lunch.Fits(world, lunch.Hero));
        world.Advance([]);
        Assert.False(lunch.Fits(world, lunch.Hero));
    }

    [Fact]
    public void GuestCanStayWhileHeroTravelsButInvalidGuestsAreDiscarded()
    {
        var (world, _, lunch) = AtNoon();
        world.People[lunch.Hero].TravelTo = world.RegionCount - 1;
        Assert.True(lunch.Fits(world, lunch.Hero));
        Assert.False(lunch.Fits(world, -1));
        Assert.False((lunch with { Region = -1 }).Fits(world, lunch.Hero));
        Assert.False((lunch with { Look = -1 }).Fits(world, lunch.Hero));
        Assert.False((lunch with { Serial = -1 }).Fits(world, lunch.Hero));
        Assert.False((lunch with { ElapsedMs = -1 }).Fits(world, lunch.Hero));
        Assert.False((lunch with { Home = new BowlHome(0, -1) }).Fits(world, lunch.Hero));
        Assert.False((lunch with { Work = new(-1, 0) }).Fits(world, lunch.Hero));
        Assert.False((lunch with { Inn = new(world.TownPlanOf(lunch.Region).Width, 0) }).Fits(world, lunch.Hero));
    }
}
