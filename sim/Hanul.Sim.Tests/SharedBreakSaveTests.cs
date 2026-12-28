using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class SharedBreakSaveTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private const int Noon = 12 * CampaignWorld.TicksPerHour;
    private const int Day = CampaignWorld.TicksPerDay;

    // Only the clock is needed after the ordinary hero claim.
    private static void At(CampaignWorld world, int tick) =>
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, tick);

    private static (CampaignWorld World, CampaignSaveHeader Header, SavedSharedBreak Guest) AtLunch()
    {
        var header = new CampaignSaveHeader(CampaignSetup.BorderWarScenario.Value, "core:culture/hanmoe",
            "core:culture/cheonwon", 7, -1, -1, Content.Value.Version, "점심  Lunch", "", "", Noon + 1);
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
        At(world, header.Tick);
        return (world, header with { HeroId = hero.Id }, new(hero.Id, hero.Region, ulong.MaxValue, Noon,
            14, 2, new BowlHome(4, 5), new(7, 8), new(9, 10), "smithy"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SharedBreakRoundTripsWithoutChangingTheWorldOrEarlierSaves(bool inRoom)
    {
        var (world, header, guest) = AtLunch();
        var before = new StateHasher();
        world.WriteHash(before);
        var extras = new CampaignSaveExtras(["함께한 점심  Lunch together"], []);
        if (inRoom)
        {
            extras = extras with
            {
                InnLunch = new(guest.Hero, guest.Region, guest.Layout, Noon, 1000, guest.Serial, guest.Look,
                    guest.Home, guest.Work, guest.Inn),
                LocalStep = new(guest.Hero, guest.Region, world.Tick, SavedLocalScene.Room, guest.Layout,
                    1600, 1800, 1, FromField: true, RoomTurn: 45),
            };
        }

        byte[] legacy = CampaignSaveFile.Write(header, extras, world);
        var old = CampaignSaveFile.Restore(Content.Value, legacy);
        Assert.Equal(inRoom ? 55 : 1, old.Header.Version);
        Assert.Empty(old.Extras.SharedBreaks);
        Assert.Equal(legacy, CampaignSaveFile.Write(old.Header, old.Extras, old.World));

        byte[] bytes = CampaignSaveFile.Write(header, extras with { SharedBreaks = [guest] }, world);
        var loaded = CampaignSaveFile.Restore(Content.Value, bytes);
        Assert.Equal(56, loaded.Header.Version);
        Assert.Equal(guest, Assert.Single(loaded.Extras.SharedBreaks));
        Assert.Equal(extras.LocalStep, loaded.Extras.LocalStep);
        Assert.Equal(extras.InnLunch, loaded.Extras.InnLunch);
        Assert.Equal(bytes, CampaignSaveFile.Write(loaded.Header, loaded.Extras, loaded.World));
        Assert.Equal(legacy, CampaignSaveFile.Write(loaded.Header, loaded.Extras with { SharedBreaks = [] }, loaded.World));
        var after = new StateHasher();
        loaded.World.WriteHash(after);
        Assert.Equal(before.Finish(), after.Finish());
    }

    [Fact]
    public void LatestMeetingWinsAndOnlyTheLastEightWorkersRemainInEncounterOrder()
    {
        var (world, header, guest) = AtLunch();
        var later = guest with { Look = 5, Tick = Noon + 1, Trade = "market" };
        var another = guest with { Home = null, Layout = 9 };
        var tied = guest with { Serial = 23, Tick = Noon + 1 };
        var list = SavedSharedBreak.Normalize(world, guest.Hero, [later, another, tied, guest]);
        Assert.Equal(new[] { another, later, tied }, list);
        Assert.Equal(list, SavedSharedBreak.Remember(world, guest.Hero, list, later));
        var many = Enumerable.Range(0, 10).Select(i => guest with { Serial = i }).ToArray();
        var extras = new CampaignSaveExtras([], []) { SharedBreaks = many };
        var loaded = CampaignSaveFile.Restore(Content.Value, CampaignSaveFile.Write(header, extras, world));
        Assert.Equal(many[2..], loaded.Extras.SharedBreaks);
        At(world, Day + Noon);
        var tomorrow = guest with { Tick = world.Tick, Trade = "harbour" };
        Assert.Equal(new[] { another, tied, tomorrow }, SavedSharedBreak.Remember(world, guest.Hero, list, tomorrow));
        var updated = CampaignSaveFile.Write(header, extras with { SharedBreaks = [later, tomorrow, guest] }, world);
        Assert.Equal(tomorrow, Assert.Single(CampaignSaveFile.Restore(Content.Value, updated).Extras.SharedBreaks));
    }

    [Fact]
    public void SharedBreakKeepsTheExistingOneByteWorkplaceCodesAlongsideTheMeeting()
    {
        var (world, _, guest) = AtLunch();
        string[] trades = ["tavern", "market", "smithy", "temple", "school", "office", "harbour", "barracks"];
        for (int i = 0; i < trades.Length; i++)
        {
            var worker = guest with { Trade = trades[i] };
            Assert.True(worker.Fits(world, guest.Hero));
            var writer = new SimWriter();
            worker.Write(writer);
            // Five scalar ints, three door pairs, the contact and meeting tick, layout, home flag and trade.
            Assert.Equal(13 * sizeof(int) + sizeof(ulong) + 2, writer.WrittenMemory.Length);
            Assert.Equal((byte)(i + 2), writer.WrittenMemory.Span[^1]);
            var reader = new SimReader(writer.WrittenMemory);
            Assert.Equal(worker, SavedSharedBreak.Read(reader));
            Assert.True(reader.EndOfData);
        }
        Assert.Throws<InvalidDataException>(() => (guest with { Trade = "plaza" }).Write(new SimWriter()));
    }

    [Fact]
    public void AcceptedIntroductionSurvivesAnotherGreetingAndOnlyAnExplicitReplacementOrCancellationChangesIt()
    {
        var (world, _, guest) = AtLunch();
        int contact = world.People.First(p => p.IsAlive && p.Id != guest.Hero).Id;
        var other = guest with { Serial = 25 };
        int close = 17 * CampaignWorld.TicksPerHour;
        At(world, close);
        var accepted = guest with { Contact = contact, MeetingTick = close };
        var booked = SavedSharedBreak.Arrange([guest, other], guest, contact, close);
        Assert.Equal(new[] { accepted, other }, booked);
        Assert.Equal(booked, SavedSharedBreak.Remember(world, guest.Hero, booked, guest));
        Assert.Equal(booked, SavedSharedBreak.Arrange(booked, other with { Look = 8 }, contact, close));
        Assert.Equal(booked, SavedSharedBreak.Arrange(booked, other, guest.Hero, close));
        Assert.Equal(booked, SavedSharedBreak.Arrange(booked, other, contact, Noon));
        Assert.Equal(booked, SavedSharedBreak.Arrange(booked, other, contact, 2 * Day));

        var next = SavedSharedBreak.Arrange(booked, other, contact, close);
        var replacement = other with { Contact = contact, MeetingTick = close };
        Assert.Equal(new[] { guest, replacement }, next);
        Assert.Equal(next, SavedSharedBreak.Normalize(world, guest.Hero, [accepted, replacement]));
        Assert.Equal(next, SavedSharedBreak.Arrange(next, accepted, -1, -1));
        Assert.Equal(new[] { guest, other }, SavedSharedBreak.Arrange(next, other, -1, -1));
        Assert.Equal(new[] { accepted, other }, booked);
    }

    [Fact]
    public void AFullBookKeepsTheAcceptedWorkerAndTheSevenNewestOtherNeighbours()
    {
        var (world, _, guest) = AtLunch();
        int contact = world.People.First(p => p.IsAlive && p.Id != guest.Hero).Id;
        At(world, Day + Noon);
        var booked = SavedSharedBreak.Arrange([guest], guest, contact, Day + Noon);
        var others = Enumerable.Range(21, SavedSharedBreak.Limit)
            .Select(serial => guest with { Serial = serial, Tick = Noon + 1 }).ToArray();
        var entries = booked;
        foreach (var other in others)
        {
            entries = SavedSharedBreak.Remember(world, guest.Hero, entries, other);
        }
        Assert.Equal(booked.Concat(others.Skip(1)), entries);
    }

    [Fact]
    public void OnlyMatchingShiftsCanReserveFutureMeetingsEvenAfterAnotherLunch()
    {
        var (world, header, guest) = AtLunch();
        // This crew takes the morning shift the day after our first lunch.
        var city = world.Cities.First(c => (c.Region + 1) % 3 == 0);
        int elsewhere = world.Cities.First(c => c != city).Region;
        var candidates = world.People.Where(p => world.MayTravel(p) && !world.IsHero(p.Id)).ToArray();
        foreach (var person in candidates)
        {
            person.Region = elsewhere;
            person.TravelTo = -1;
        }
        var first = candidates[0];
        first.Region = candidates[1].Region = city.Region;
        city.Coffer = 20_000;
        city.Peril = city.Hard = 0;
        At(world, Day + 9 * CampaignWorld.TicksPerHour - 1);
        world.Advance([]);
        var shift = Assert.IsType<MarketDelivery>(world.RecentMarketDelivery(first, city.Region));
        guest = guest with { Region = city.Region };
        var booked = SavedSharedBreak.Arrange([guest], guest, first.Id, shift.Until);
        var promised = Assert.Single(booked);
        Assert.Equal(first.Id, promised.Contact);
        Assert.Equal(guest, Assert.Single(SavedSharedBreak.Normalize(world, guest.Hero,
            [promised with { MeetingTick = shift.Until + 1 }])));
        Assert.Equal(guest, Assert.Single(SavedSharedBreak.Normalize(world, guest.Hero,
            [promised with { Contact = candidates[2].Id }])));
        var extras = new CampaignSaveExtras([], []) { SharedBreaks = booked };
        var bytes = CampaignSaveFile.Write(header with { Tick = world.Tick }, extras, world);
        var loaded = CampaignSaveFile.Restore(Content.Value, bytes);
        Assert.Equal(booked, loaded.Extras.SharedBreaks);
        Assert.Equal(bytes, CampaignSaveFile.Write(loaded.Header, loaded.Extras, loaded.World));

        At(world, Day + Noon);
        var second = guest with { Tick = world.Tick };
        var remembered = Assert.Single(SavedSharedBreak.Remember(world, guest.Hero, booked, second));
        Assert.Equal(promised with { Tick = world.Tick }, remembered);
        var replacement = second with { Trade = "barracks" };
        Assert.Equal(replacement, Assert.Single(SavedSharedBreak.Remember(world, guest.Hero, booked, replacement)));
    }

    [Fact]
    public void IntroductionSavesAtClosingAndExpiresAtMidnightWithoutForgettingLunch()
    {
        var (world, header, guest) = AtLunch();
        int contact = world.People.First(p => p.IsAlive && p.Id != guest.Hero).Id;
        int close = 17 * CampaignWorld.TicksPerHour;
        var booked = SavedSharedBreak.Arrange([guest], guest, contact, close);
        var extras = new CampaignSaveExtras([], []) { SharedBreaks = booked };
        foreach (int tick in new[] { close, Day - 1 })
        {
            At(world, tick);
            var bytes = CampaignSaveFile.Write(header with { Tick = tick }, extras, world);
            var loaded = CampaignSaveFile.Restore(Content.Value, bytes);
            Assert.Equal(56, loaded.Header.Version);
            Assert.Equal(booked, loaded.Extras.SharedBreaks);
            Assert.Equal(bytes, CampaignSaveFile.Write(loaded.Header, loaded.Extras, loaded.World));
        }
        At(world, Day);
        Assert.Equal(guest, Assert.Single(SavedSharedBreak.Normalize(world, guest.Hero, booked)));
        At(world, 2 * Day);
        Assert.Empty(SavedSharedBreak.Normalize(world, guest.Hero, booked));
    }

    [Fact]
    public void InvalidContactOrDateClearsOnlyThePromiseEvenWhenReadFromDamagedBytes()
    {
        var (world, header, guest) = AtLunch();
        int contact = world.People.First(p => p.IsAlive && p.Id != guest.Hero).Id;
        int close = 17 * CampaignWorld.TicksPerHour;
        var valid = guest with { Contact = contact, MeetingTick = close };
        SavedSharedBreak[] broken =
        [
            valid with { Contact = -1 }, valid with { Contact = int.MaxValue }, valid with { Contact = guest.Hero },
            valid with { MeetingTick = -1 }, valid with { MeetingTick = Noon }, valid with { MeetingTick = Noon - 1 },
            valid with { MeetingTick = Day + Noon }, valid with { MeetingTick = int.MaxValue },
        ];
        foreach (var item in broken)
        {
            Assert.Equal(guest, Assert.Single(SavedSharedBreak.Normalize(world, guest.Hero, [item])));
        }

        var other = guest with { Serial = 24, Home = null };
        var extras = new CampaignSaveExtras([], []) { SharedBreaks = [guest, other] };
        byte[] clean = CampaignSaveFile.Write(header, extras, world);
        var writer = new SimWriter();
        guest.Write(writer);
        int offset = clean.AsSpan().IndexOf(writer.WrittenMemory.Span);
        Assert.True(offset > 0);
        byte[] damaged = clean.ToArray();
        writer.Reset();
        (valid with { Contact = int.MaxValue }).Write(writer);
        writer.WrittenMemory.Span.CopyTo(damaged.AsSpan(offset));
        var loaded = CampaignSaveFile.Restore(Content.Value, damaged);
        Assert.Equal(extras.SharedBreaks, loaded.Extras.SharedBreaks);
        Assert.Equal(clean, CampaignSaveFile.Write(loaded.Header, loaded.Extras, loaded.World));
        world.People[contact].DeathDay = world.Day;
        Assert.Equal(guest, Assert.Single(SavedSharedBreak.Normalize(world, guest.Hero, [valid])));
    }

    [Fact]
    public void OnlyValidNoonMeetingsStayThroughTheFollowingDayEvenWhileAway()
    {
        var (world, header, guest) = AtLunch();
        int hero = guest.Hero;
        Assert.False(guest.Fits(world, -1));
        Assert.False((guest with { Tick = world.Tick + 1 }).Fits(world, hero));
        At(world, 2 * Day - 1);
        var plan = world.TownPlanOf(guest.Region);
        SavedSharedBreak[] invalid =
        [
            guest with { Hero = -1 }, guest with { Region = world.RegionCount },
            guest with { Tick = -1 }, guest with { Tick = Noon - 1 }, guest with { Tick = 13 * CampaignWorld.TicksPerHour },
            guest with { Look = -1 }, guest with { Serial = ushort.MaxValue + 1 },
            guest with { Home = new BowlHome(0, -1) }, guest with { Work = new(plan.Width, 0) },
            guest with { Inn = new(0, plan.Height) }, guest with { Inn = guest.Work },
            guest with { Trade = "home" }, guest with { Trade = "plaza" }, guest with { Trade = "yard" },
            guest with { Trade = "Smithy" }, guest with { Trade = "" },
        ];
        Assert.Empty(SavedSharedBreak.Normalize(world, hero, invalid));
        var plain = new CampaignSaveExtras([], []);
        Assert.Equal(CampaignSaveFile.Write(header, plain, world),
            CampaignSaveFile.Write(header, plain with { SharedBreaks = invalid }, world));
        world.People[hero].TravelTo = world.RegionCount - 1;
        Assert.True(guest.Fits(world, hero));
        Assert.True((guest with { Tick = Noon + CampaignWorld.TicksPerHour - 1 }).Fits(world, hero));
        At(world, 2 * Day);
        Assert.False(guest.Fits(world, hero));
        world.People[hero].DeathDay = world.Day;
        Assert.False((guest with { Tick = Day + Noon }).Fits(world, hero));
    }

    [Fact]
    public void BadRecordIsDroppedWithoutLosingTheNextOneAndCorruptFramingIsRejected()
    {
        var (world, header, guest) = AtLunch();
        var other = guest with { Serial = 24, Home = null };
        var extras = new CampaignSaveExtras([], []) { SharedBreaks = [guest, other] };
        byte[] bytes = CampaignSaveFile.Write(header, extras, world);
        var record = new SimWriter();
        guest.Write(record);
        int offset = bytes.AsSpan().IndexOf(record.WrittenMemory.Span);
        Assert.True(offset > 0);
        int code = offset + record.WrittenMemory.Length - 1;
        foreach (byte invalid in new byte[] { 0, 1, 10, 255 })
        {
            bytes[code] = invalid;
            var damaged = CampaignSaveFile.Restore(Content.Value, bytes);
            Assert.Equal(other, Assert.Single(damaged.Extras.SharedBreaks));
        }
        record.Reset();
        (guest with { Tick = Noon - 1 }).Write(record);
        record.WrittenMemory.Span.CopyTo(bytes.AsSpan(offset));
        var loaded = CampaignSaveFile.Restore(Content.Value, bytes);
        Assert.Equal(other, Assert.Single(loaded.Extras.SharedBreaks));
        Assert.Equal(CampaignSaveFile.Write(header, extras with { SharedBreaks = [other] }, world),
            CampaignSaveFile.Write(loaded.Header, loaded.Extras, loaded.World));
        Assert.Throws<InvalidDataException>(() => CampaignSaveFile.Restore(Content.Value, bytes[..offset]));
        bytes[offset - 1] = SavedSharedBreak.Limit + 1;
        Assert.Throws<InvalidDataException>(() => CampaignSaveFile.Restore(Content.Value, bytes));
        bytes[offset - 1] = 2;
        bytes[offset + 5 * sizeof(int) + sizeof(ulong)] = 2;
        Assert.Throws<InvalidDataException>(() => CampaignSaveFile.Restore(Content.Value, bytes));
    }
}
