using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignRallyTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly CampaignSaveHeader Header = new(CampaignSetup.BorderWarScenario.Value, "core:culture/hanmoe",
        "core:culture/cheonwon", 7, -1, -1, Content.Value.Version, "Rally", "", "", 0);

    [Theory]
    [InlineData(CharacterPost.Ruler)]
    [InlineData(CharacterPost.Governor)]
    public void LocalCommandCostsRecruitsWithoutLeavingOffice(CharacterPost post)
    {
        var world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, Header));
        var hero = post == CharacterPost.Ruler ? world.RulerOf(1)!
            : world.GovernorOf(world.RegionIndexOf(ContentId.Parse("core:region/nakunseong")))!;
        Assert.Equal(post, hero.Post);
        ulong start = Hash(world);
        var offer = Assert.IsType<RallyOffer>(world.QuoteRally(hero));
        Assert.Equal(start, Hash(world));
        Assert.Equal(hero.Faction, world.Regions[offer.Town].Owner);
        Assert.False(world.MayTravel(hero));
        world.Advance([new ClaimHeroCommand
        {
            Tick = 0, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id, Needs = true,
        }]);
        Assert.Equal(offer, world.QuoteRally(hero));
        var copy = Reload(world, hero.Id);
        int recruits = world.Regions[offer.Town].Recruits;
        long stock = Staples(world, offer.Town);
        var loss = Result(world, offer, won: false, losses: 4);
        world.Advance([loss]);
        copy.Advance([loss]);
        Assert.Equal(Hash(world), Hash(copy));
        Assert.Equal(offer.Town, hero.Region);
        Assert.Equal(post, hero.Post);
        Assert.False(world.MayTravel(hero));
        Assert.Equal(-1, hero.Army);
        Assert.Equal(recruits - 4, world.Regions[offer.Town].Recruits);
        Assert.Equal(stock, Staples(world, offer.Town));
        Assert.True(world.Ways[offer.Way].Remains > 0);
        Assert.Equal(new RallyReport(offer, false, 4, 0), world.RallyAt(offer.Town));
        Assert.Null(world.QuoteRally(hero));
    }

    [Fact]
    public void LocalCommandRequiresThePostAtHomeAndAValidCartRoad()
    {
        var world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, Header));
        var hero = world.RulerOf(1)!;
        var first = Assert.IsType<RallyOffer>(world.QuoteRally(hero));
        hero.HeldBy = 0;
        Assert.Null(world.QuoteRally(hero));
        hero.HeldBy = -1;
        hero.Army = world.Armies.First(a => a.Faction == hero.Faction).Id;
        Assert.Null(world.QuoteRally(hero));
        hero.Army = -1;
        hero.Region = world.CapitalOf(0);
        Assert.Null(world.QuoteRally(hero));
        hero.Region = first.Town;
        Assert.Equal(first, world.QuoteRally(hero));
        world.SetStance(0, 1, Stance.War);
        world.Regions[first.To].Owner = 0;
        world.Ways[first.Way].Camp = 5;
        Assert.NotEqual(first.Way, world.QuoteRally(hero)?.Way);
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(true, 1)]
    [InlineData(true, 2)]
    [InlineData(false, 0)]
    [InlineData(false, 2)]
    public void TheCartAndMissingGuardsAreAccountedForOnceEvenAfterReload(bool won, int damage)
    {
        var (world, offer) = AtGate();
        var copy = Reload(world, offer.Hero);
        int recruits = world.Regions[offer.Town].Recruits;
        long grain = Staples(world, offer.Town);
        int camp = world.Ways[offer.Way].Camp;
        var order = Result(world, offer, won, losses: 3) with { CartDamage = damage };
        world.Advance([order]);
        copy.Advance([order]);
        Assert.Equal(Hash(world), Hash(copy));

        var report = Assert.IsType<RallyReport>(world.RallyAt(offer.Town));
        Assert.Equal((offer, won, 3), (report.Offer, report.Won, report.Losses));
        Assert.Equal(recruits - 3, world.Regions[offer.Town].Recruits);
        Assert.Equal(won ? Math.Max(1, offer.Guards / 5 - damage) : 0, report.Grain);
        Assert.Equal(won && damage > 0, world.HasDamagedRally());
        Assert.Equal(grain + 1000L * report.Grain, Staples(world, offer.Town));
        if (won) Assert.Equal(0, world.Ways[offer.Way].Camp);
        else Assert.True(world.Ways[offer.Way].Camp > camp);

        var resumed = Reload(world, offer.Hero);
        Assert.Equal(report, resumed.RallyAt(offer.Town));
        Assert.Equal(grain + 1000L * report.Grain, Staples(resumed, offer.Town));
        Assert.Null(resumed.QuoteRally(resumed.CharacterById(offer.Hero)!));
        resumed.Advance([Result(resumed, offer, !won, losses: 0)]);
        world.Advance([]);
        Assert.Equal(Hash(world), Hash(resumed));
    }

    [Fact]
    public void AThreatOnAnotherRoadRedirectsTheCartAndInvalidatesTheOldOrder()
    {
        var (world, offer) = AtGate();
        var hero = world.CharacterById(offer.Hero)!;
        int road = world.WaysOf(offer.Town).First(i => i >= 0 && i != offer.Way
            && !world.WildOf(world.Ways[i]).Sea && world.TravelObstacle(hero, world.Ways[i].Other(offer.Town)) == null);
        world.Ways[road].Camp = 3;
        var redirected = Assert.IsType<RallyOffer>(world.QuoteRally(hero));
        Assert.Equal(road, redirected.Way);
        world.Advance([Result(world, offer, true, losses: 0)]);
        Assert.Null(world.RallyAt(offer.Town));
        Assert.Equal(3, world.Ways[road].Camp);

        world.Advance([Result(world, redirected, true, losses: 0)]);
        var resumed = Reload(world, offer.Hero);
        Assert.Equal(0, resumed.Ways[road].Camp);
        Assert.Equal(redirected, resumed.RallyAt(offer.Town)?.Offer);
    }

    [Fact]
    public void DefeatLeavesTracesButNoNewCampOnAHighway()
    {
        var (world, first) = AtGate();
        world.Ways[first.Way].Paved = true;
        var offer = Assert.IsType<RallyOffer>(world.QuoteRally(world.CharacterById(first.Hero)!));
        Assert.Equal(first.Way, offer.Way);
        world.Advance([Result(world, offer, false, losses: 0)]);
        var way = Reload(world, offer.Hero).Ways[offer.Way];
        Assert.Equal(0, way.Camp);
        Assert.True(way.Remains > 0);
    }

    [Fact]
    public void InvalidOutcomesLeaveTheWholeCampaignUnchanged()
    {
        var (world, offer) = AtGate();
        var control = Reload(world, offer.Hero);
        var order = Result(world, offer, true, losses: 0);
        world.Advance([
            order with { PlayerId = CampaignWorld.HeroPlayerId(offer.Hero - 1) },
            order with { Sequence = 2, Offer = offer with { To = offer.Town } },
            order with { Sequence = 3, Offer = offer with { Day = offer.Day - 1 } },
            order with { Sequence = 4, Losses = -1 },
            order with { Sequence = 5, Losses = offer.Guards + 1 },
            order with { Sequence = 6, CartDamage = -1 },
            order with { Sequence = 7, CartDamage = 3 },
        ]);
        control.Advance([]);
        Assert.Equal(Hash(control), Hash(world));
        Assert.Null(world.RallyAt(offer.Town));
        Assert.Equal(offer, world.QuoteRally(world.CharacterById(offer.Hero)!));
    }

    private static (CampaignWorld World, RallyOffer Offer) AtGate()
    {
        var setup = CampaignSaveFile.SetupFor(Content.Value, Header).WithHero(new HeroSetup
        {
            GivenName = "다온", FamilyName = "솔내", Abilities = [55, 50, 45, 55, 45],
            Culture = ContentId.Parse(Header.Right), Origin = ContentId.Parse("core:region/bukgwan"),
        });
        var world = CampaignWorld.Create(setup);
        var hero = world.CharacterById(world.CreatedHero)!;
        ulong before = Hash(world);
        var offer = Assert.IsType<RallyOffer>(world.QuoteRally(hero));
        Assert.Equal(before, Hash(world));
        world.Advance([new ClaimHeroCommand
        {
            Tick = 0, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id, Needs = true,
        }]);
        Assert.Equal(offer, world.QuoteRally(hero));
        return (world, offer);
    }

    private static ResolveRallyCommand Result(CampaignWorld world, RallyOffer offer, bool won, int losses) => new()
    {
        Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(offer.Hero), Sequence = 1,
        Offer = offer, Won = won, Losses = losses,
    };

    private static long Staples(CampaignWorld world, int town) => Enumerable.Range(0, world.CommodityList.Count)
        .Where(i => world.CommodityList[i].Kind == CommodityKind.Staple)
        .Sum(i => world.CityAt(town)!.Stock[i]);

    private static CampaignWorld Reload(CampaignWorld world, int hero)
    {
        var bytes = CampaignSaveFile.Write(Header with { HeroId = hero, Tick = world.Tick }, new CampaignSaveExtras([], []), world);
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
