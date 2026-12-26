using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignFoxRoadTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly CampaignSaveHeader Header = new(CampaignSetup.BorderWarScenario.Value, "core:culture/hanmoe",
        "core:culture/cheonwon", 7, -1, -1, Content.Value.Version, "Fox road", "", "", 0);

    [Fact]
    public void FirstSignPredictsTheCostWithoutRegisteringTheHeroEarly()
    {
        var world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, Header));
        var hero = world.People.First(p => world.MayTravel(p) && world.CityAt(p.Region) is not null);
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        hero.Silver = 100;
        ulong before = Hash(world);
        int to = world.TravelLinksOf(hero.Region).First(t => world.FoxWaitsAt(hero, t));
        var fare = Assert.IsType<RoadDepartureQuote>(world.QuoteRoadDeparture(hero, to, initialClaim: true));
        Assert.True(fare.Rations > 0);
        Assert.Null(world.QuoteFoxRoad(hero, to));
        Assert.False(world.IsHero(hero.Id));
        Assert.Equal(before, Hash(world));

        world.Advance([
            new ClaimHeroCommand { Tick = 0, PlayerId = player, Sequence = 0, CharacterId = hero.Id, Needs = true },
            new TravelCommand { Tick = 0, PlayerId = player, Sequence = 1, Region = to },
        ]);
        Assert.Equal(to, hero.TravelTo);
        Assert.Equal(100 - fare.RationSilver - fare.GateSilver, hero.Silver);
        Assert.Equal(fare.Rations, world.DailyOf(hero.Id)!.Rations);
        Assert.Equal(fare.TravelTicks, hero.ArriveTick);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnlyFollowingTheFoxCostsAMealAndLeavesItsMarkAfterReload(bool follow)
    {
        var (world, hero, offer) = AtSign();
        var regular = Assert.IsType<RoadDepartureQuote>(world.QuoteRoadDeparture(hero, offer.To));
        Assert.Equal(Math.Max(CampaignWorld.TicksPerHour, regular.TravelTicks - regular.TravelTicks / 3), offer.Road.TravelTicks);
        Assert.True(offer.Road.TravelTicks < regular.TravelTicks);
        var fare = follow ? offer.Road : regular;
        int silver = hero.Silver;
        Depart(world, hero, offer.To, follow ? offer : null);
        Assert.Equal(offer.To, hero.TravelTo);
        Assert.Equal(silver - fare.RationSilver - fare.GateSilver, hero.Silver);
        Assert.Equal(1 + fare.Rations - (follow ? 1 : 0), world.DailyOf(hero.Id)!.Rations);
        Assert.Equal(follow, world.OnFoxRoad(hero));
        Assert.Null(world.QuoteFoxRoad(hero, offer.To));

        CampaignWorld resumed = Reload(world, hero.Id);
        Assert.Equal(follow, resumed.OnFoxRoad(resumed.CharacterById(hero.Id)!));
        int end = hero.ArriveTick;
        while (world.Tick <= end)
        {
            world.Advance([]);
            resumed.Advance([]);
        }
        Assert.Equal(offer.To, hero.Region);
        Assert.False(world.OnFoxRoad(hero));
        var leg = Assert.Single(world.RecentRoadLegs(hero.Id));
        Assert.Equal((fare.TravelTicks, follow), (leg.ExpectedTicks, leg.FoxRoad));
        Assert.Equal(Hash(world), Hash(resumed));
        Assert.Equal(leg, Assert.Single(Reload(resumed, hero.Id).RecentRoadLegs(hero.Id)));
    }

    [Fact]
    public void AChangedFareOrAnEmptyBagCannotSilentlyStartANormalRide()
    {
        var (world, hero, offer) = AtSign();
        int silver = hero.Silver;
        Depart(world, hero, offer.To, offer with { From = offer.To });
        Assert.Equal((-1, silver, 1), (hero.TravelTo, hero.Silver, world.DailyOf(hero.Id)!.Rations));
        Depart(world, hero, offer.To, offer with { Road = offer.Road with { TravelTicks = 1 } });
        Assert.Equal((-1, silver, 1), (hero.TravelTo, hero.Silver, world.DailyOf(hero.Id)!.Rations));
        world.DailyOf(hero.Id)!.Rations = 0;
        Depart(world, hero, offer.To, offer);
        Assert.Equal((-1, silver, 0), (hero.TravelTo, hero.Silver, world.DailyOf(hero.Id)!.Rations));
    }

    [Fact]
    public void TheFoxLeavesAtDawnEvenIfTheRiderAlreadyHasAnOffer()
    {
        var (world, hero, offer) = AtSign();
        while (world.Tick < 6 * CampaignWorld.TicksPerHour)
            world.Advance([]);

        Assert.NotNull(world.QuoteRoadDeparture(hero, offer.To));
        Assert.False(world.FoxWaitsAt(hero, offer.To));
        Assert.Null(world.QuoteFoxRoad(hero, offer.To));
        Depart(world, hero, offer.To, offer);
        Assert.Equal((-1, 1), (hero.TravelTo, world.DailyOf(hero.Id)!.Rations));
    }

    private static (CampaignWorld, Character, FoxRoadOffer) AtSign()
    {
        var world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, Header));
        var hero = world.People.First(p => world.MayTravel(p) && world.CityAt(p.Region) is not null);
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        hero.Silver = 100;
        world.Advance([new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id, Needs = true,
        }]);
        int to = world.LinksOf(hero.Region).Where(next => world.WayBetween(hero.Region, next) is >= 0 and var way
            && world.WildOf(world.Ways[way]) is { Sea: false, Tidal: false } && world.Ways[way].Camp == 0
            && world.RideTicks(hero, hero.Region, next) > CampaignWorld.TicksPerHour)
            .MinBy(next => world.RideTicks(hero, hero.Region, next));
        Assert.True(world.FoxWaitsAt(hero, to));
        Assert.Null(world.QuoteFoxRoad(hero, to));
        world.Advance([new PackCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Meals = 1 }]);
        Assert.Equal(1, world.DailyOf(hero.Id)!.Rations);
        return (world, hero, Assert.IsType<FoxRoadOffer>(world.QuoteFoxRoad(hero, to)));
    }

    private static void Depart(CampaignWorld world, Character hero, int to, FoxRoadOffer? offer) =>
        world.Advance([new TravelCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = world.Tick, Region = to, FoxRoad = offer,
        }]);

    private static CampaignWorld Reload(CampaignWorld world, int id)
    {
        byte[] bytes = CampaignSaveFile.Write(Header with { HeroId = id, Tick = world.Tick }, new CampaignSaveExtras([], []), world);
        var copy = CampaignSaveFile.Restore(Content.Value, bytes);
        Assert.Equal(bytes, CampaignSaveFile.Write(copy.Header, copy.Extras, copy.World));
        Assert.Equal(Hash(world), Hash(copy.World));
        return copy.World;
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hash = new StateHasher();
        world.WriteHash(hash);
        return hash.Finish();
    }
}
