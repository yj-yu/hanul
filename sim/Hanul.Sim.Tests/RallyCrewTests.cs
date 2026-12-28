using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class RallyCrewTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly CampaignSaveHeader Header = new(CampaignSetup.BorderWarScenario.Value, "core:culture/hanmoe",
        "core:culture/cheonwon", 211, -1, -1, Content.Value.Version, "Market watch", "", "", 0);
    private const int Hour = CampaignWorld.TicksPerHour;
    private const int Start = 9 * Hour - 1;

    [Fact]
    public void AWorkingPairSurvivesLunchAndReloadUntilTheReleaseTick()
    {
        var (world, report, expected) = Morning(won: true);
        Assert.Equal(expected, Assert.IsType<RallyCrew>(world.OpeningRallyCrew(report)));
        At(world, 12 * Hour);
        Assert.Null(world.OpeningRallyCrew(report));
        Assert.True(world.CanKeepRallyCrew(report, expected));

        var header = Header with { HeroId = report.Offer.Hero, Tick = world.Tick };
        var lunch = new SavedSharedBreak(header.HeroId, expected.Town, 1, world.Tick, 7, 1,
            null, new(7, 8), new(9, 10), "smithy");
        var prior = new CampaignSaveExtras([], []) { SharedBreaks = [lunch] };
        byte[] legacy = CampaignSaveFile.Write(header, prior, world);
        var old = CampaignSaveFile.Restore(Content.Value, legacy);
        Assert.Equal(56, old.Header.Version);
        Assert.Empty(old.Extras.RallyCrews);

        byte[] bytes = CampaignSaveFile.Write(header, prior with { RallyCrews = [expected, expected] }, world);
        var saved = CampaignSaveFile.Restore(Content.Value, bytes);
        Assert.Equal(57, saved.Header.Version);
        Assert.Equal(lunch, Assert.Single(saved.Extras.SharedBreaks));
        var crew = Assert.Single(saved.Extras.RallyCrews);
        Assert.Equal(expected, crew);
        Assert.Equal(bytes, CampaignSaveFile.Write(saved.Header, saved.Extras, saved.World));
        Assert.Equal(legacy, CampaignSaveFile.Write(saved.Header, saved.Extras with { RallyCrews = [] }, saved.World));

        var receipt = new SavedRiceHandoff(header.HeroId, expected.Town, report.Offer.Day, expected.Giver, expected.Receiver);
        var direct = CampaignSaveFile.Write(header, saved.Extras with { RiceHandoff = receipt }, world);
        Assert.Equal(CampaignSaveFile.Write(header, prior with { RiceHandoff = receipt }, world), direct);
        var handoff = CampaignSaveFile.Restore(Content.Value, direct);
        Assert.Equal(receipt, handoff.Extras.RiceHandoff);
        Assert.Empty(handoff.Extras.RallyCrews);

        var copy = saved.World;
        Assert.True(copy.CanKeepRallyCrew(report, crew));
        At(copy, crew.Until - 1);
        copy.Advance([]);
        var receiver = copy.People[crew.Receiver];
        Assert.False(copy.IsWorkingMarketShift(receiver));
        Assert.True(copy.CanKeepRallyCrew(report, crew));
        receiver.Region = copy.Cities.First(c => c.Region != crew.Town).Region;
        Assert.NotNull(copy.RecentMarketDelivery(receiver, crew.Town));
        Assert.False(copy.CanKeepRallyCrew(report, crew));
        receiver.Region = crew.Town;
        Assert.True(copy.CanKeepRallyCrew(report, crew));
        At(copy, crew.Until + 1);
        Assert.False(copy.CanKeepRallyCrew(report, crew));
        // The workers are off duty but yesterday's sacks stay for one full day.
        At(copy, crew.Until + CampaignWorld.TicksPerDay - 1);
        Assert.True(copy.HasRallyCrew(header.HeroId, crew));
        var finished = CampaignSaveFile.Write(header with { Tick = copy.Tick }, saved.Extras, copy);
        Assert.Equal(crew, Assert.Single(CampaignSaveFile.Restore(Content.Value, finished).Extras.RallyCrews));
        At(copy, crew.Until + CampaignWorld.TicksPerDay);
        Assert.Null(copy.OpeningRallyCrew(report));
        Assert.False(copy.HasRallyCrew(header.HeroId, crew));
        var tomorrow = header with { Tick = copy.Tick };
        Assert.Equal(CampaignSaveFile.Write(tomorrow, prior, copy), CampaignSaveFile.Write(tomorrow, saved.Extras, copy));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyTheWinningCartsActualShiftCanBeSaved(bool won)
    {
        var (world, report, pair) = Morning(won);
        Assert.Equal(won, world.OpeningRallyCrew(report).HasValue);
        Assert.Equal(won, world.CanKeepRallyCrew(report, pair));
        Assert.False(world.CanKeepRallyCrew(report with { Offer = report.Offer with { Day = 1 } }, pair));
        var header = Header with { HeroId = report.Offer.Hero, Tick = world.Tick };
        var extras = new CampaignSaveExtras([], []);
        byte[] prior = CampaignSaveFile.Write(header, extras, world);
        RallyCrew[] invalid = [pair with { Giver = pair.Receiver, Receiver = pair.Giver },
            pair with { Receiver = report.Offer.Hero }, pair with { Start = pair.Start + 1 },
            pair with { Until = pair.Until + 1 }, pair with { Town = pair.Town + 1 }];
        foreach (var wrong in invalid) Assert.False(world.CanKeepRallyCrew(report, wrong));
        Assert.Equal(prior, CampaignSaveFile.Write(header, extras with { RallyCrews = won ? invalid : [pair] }, world));
    }

    // As in CampaignMarketCrewTests, keep just two eligible locals and advance the actual hiring step.
    private static (CampaignWorld World, RallyReport Report, RallyCrew Pair) Morning(bool won)
    {
        var world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, Header));
        var city = world.Cities.First(c => c.Region % 3 == 0);
        int elsewhere = world.Cities.First(c => c != city).Region;
        var people = world.People.Where(world.MayTravel).ToArray();
        foreach (var person in people)
        {
            person.Region = elsewhere;
            person.TravelTo = -1;
        }
        var hero = people[0];
        hero.Region = people[1].Region = people[2].Region = city.Region;
        city.Coffer = 20_000;
        city.Peril = city.Hard = 0;
        world.Regions[city.Region].Recruits = 15;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance([new ClaimHeroCommand { Tick = 0, PlayerId = player, Sequence = 0, CharacterId = hero.Id }]);
        var offer = Assert.IsType<RallyOffer>(world.QuoteRally(hero));
        world.Advance([new ResolveRallyCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 1, Offer = offer, Won = won, Losses = 2,
        }]);
        var report = Assert.IsType<RallyReport>(world.RallyAt(city.Region));
        At(world, Start);
        Assert.Null(world.OpeningRallyCrew(report));
        if (won) Assert.Equal(report, Assert.Single(world.RalliesBeforeMarket(hero.Id)));
        else Assert.Empty(world.RalliesBeforeMarket(hero.Id));
        world.Advance([]);
        Assert.Empty(world.RalliesBeforeMarket(hero.Id));
        var load = Assert.IsType<MarketDelivery>(world.RecentMarketDelivery(people[1], city.Region));
        Assert.Equal(people[2].Id, load.Partner);
        return (world, report, new RallyCrew(city.Region, Start, load.Until, people[1].Id, people[2].Id));
    }

    private static void At(CampaignWorld world, int tick) =>
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, tick);
}
