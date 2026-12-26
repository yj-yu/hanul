using System.IO.Compression;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Hanul.Sim.Numerics;
using Xunit;
using Session = Hanul.Sim.Tests.PassCommandTests.Session;

namespace Hanul.Sim.Tests;

public sealed class SideHearthTests
{
    // Actual campaign save just after filing the keeper's testimony.
    private static Session AtSideDoor()
    {
        string path = Path.Combine(RepoPaths.RepoRoot, "sim", "Hanul.Sim.Tests", "Fixtures", "Taegyeong-583203-filed.hsav.gz");
        using var compressed = new GZipStream(File.OpenRead(path), CompressionMode.Decompress);
        using var bytes = new MemoryStream();
        compressed.CopyTo(bytes);
        return PassCommandTests.Load(bytes.ToArray());
    }

    private static CookSideHearthCommand Cook(Session run, SideHearthOffer offer, bool shared) => new()
    {
        Tick = run.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(run.Hero), Sequence = 1,
        Offer = offer, Shared = shared,
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheLastBundleChangesWhoCanMakeTheJourney(bool shared)
    {
        var run = AtSideDoor();
        var replay = run.Reload();
        var w = run.World;
        var q = Assert.IsType<SideHearthOffer>(w.SideHearthFor(run.Hero));
        Assert.Equal((run.Hero, 1, 9, 45, 21, 61), (q.Hero, q.Army, q.Region, q.Entry, q.Host, q.Strength));
        Assert.Equal(2, w.SagaChosen(q.Entry));
        Assert.Equal((92, 48, 3, true), (q.Child, q.Parent, q.From, q.WillRide));
        Assert.Equal(q.Parent, w.CharacterById(q.Child)!.Father);
        Assert.Equal(w.CommodityIndexOf(ContentId.Parse("core:commodity/rice")), q.Rice);
        Assert.Equal(2L * q.Strength * CampaignWorld.SoldierGrain, q.Grain);
        Assert.True(q.Silver > 0);
        Assert.Null(w.EmberFor(q.Hero));
        var city = w.CityAt(q.Region)!;
        var army = w.ArmyById(q.Army)!;
        var food = army.Food;
        int purse = w.CharacterById(q.Hero)!.Silver, reserve = w.Regions[q.Region].Food;
        long coffer = city.Coffer;
        long[] stock = city.Stock.ToArray();
        var first = Cook(run, q, shared);
        var second = first with { Shared = !shared, Sequence = 2 };
        w.Advance([first, second]);
        Assert.True(w.CityOrderApplied(first));
        Assert.False(w.CityOrderApplied(second));
        replay.World.Advance([first]);
        Assert.Equal(replay.Hash(), run.Hash());
        stock[q.Rice] -= q.Grain;
        Assert.Equal(stock, city.Stock);
        Assert.True(city.Stock[q.Rice] >= city.Desired[q.Rice]);
        Assert.Equal(coffer + q.Silver * 100L, city.Coffer);
        Assert.Equal(purse - q.Silver, w.CharacterById(q.Hero)!.Silver);
        Assert.Equal(reserve, w.Regions[q.Region].Food);
        Assert.Equal(food + Fix64.FromInt(shared ? 1 : 2), army.Food);
        // Baeksu via Cheongha crosses two midnights. No need to run two days of AI.
        var march = Assert.IsType<ArmyMarchForecast>(w.ForecastMarch(army, [q.From, 0], true));
        Assert.Equal(Fix64.FromInt(2), march.RationsNeeded);
        Assert.Equal(shared, march.FirstShortfallTick.HasValue);

        var restored = run.Reload().World;
        var ember = Assert.IsType<HearthEmber>(restored.EmberFor(q.Hero));
        Assert.Equal((shared, shared ? EmberStage.Riding : EmberStage.Packed), (ember.Shared, ember.Stage));
        Assert.Equal((q.Child, q.Parent, q.From, q.Region), (ember.Child, ember.Parent, ember.From, ember.Region));
        var parent = restored.CharacterById(q.Parent)!;
        Assert.Equal(q.From, parent.Region);
        Assert.Equal(shared ? q.Region : -1, parent.TravelTo);
        Assert.Equal(shared, restored.MayTravel(parent));
        Assert.Null(restored.SideHearthFor(q.Hero));
        var duplicate = second with { Tick = restored.Tick };
        restored.Advance([duplicate]);
        Assert.False(restored.CityOrderApplied(duplicate));
        Assert.Equal(ember, restored.EmberFor(q.Hero));
        Assert.Equal(stock, restored.CityAt(q.Region)!.Stock);
        Assert.Equal(purse - q.Silver, restored.CharacterById(q.Hero)!.Silver);
        Assert.Equal(shared ? q.Region : -1, parent.TravelTo);
    }

    [Fact]
    public void AParentUnderStrainCanStayHomeWhileTheKitchenStillReceivesTheRice()
    {
        var run = AtSideDoor();
        var w = run.World;
        var previous = Assert.IsType<SideHearthOffer>(w.SideHearthFor(run.Hero));
        var parent = w.CharacterById(previous.Parent)!;
        parent.Stress = 90;
        var q = Assert.IsType<SideHearthOffer>(w.SideHearthFor(run.Hero));
        Assert.Equal(previous with { WillRide = false }, q);
        var stale = Cook(run, previous, true);
        var current = stale with { Sequence = 2, Offer = q };
        w.Advance([stale, current]);
        Assert.False(w.CityOrderApplied(stale));
        Assert.True(w.CityOrderApplied(current));
        Assert.Equal(-1, parent.TravelTo);
        Assert.Equal(EmberStage.Lit, run.Reload().World.EmberFor(run.Hero)!.Value.Stage);
    }

    [Fact]
    public void ACancelledRideAfterReloadCannotCountAsAReunion()
    {
        var run = AtSideDoor();
        var q = Assert.IsType<SideHearthOffer>(run.World.SideHearthFor(run.Hero));
        run.World.Advance([Cook(run, q, true)]);
        var resumed = run.Reload();
        var w = resumed.World;
        var parent = w.CharacterById(q.Parent)!;
        Assert.Equal(q.Region, parent.TravelTo);
        int before = parent.RelationWith(q.Child);
        parent.TravelTo = parent.ArriveTick = -1;
        w.Advance([]);
        Assert.Equal(q.From, parent.Region);
        Assert.Equal(before, parent.RelationWith(q.Child));
        Assert.Equal(EmberStage.Missed, resumed.Reload().World.EmberFor(q.Hero)!.Value.Stage);
    }

    [Fact]
    public void AFalsePriceOrSubstitutedFamilyCannotLightTheHearth()
    {
        var run = AtSideDoor();
        var control = run.Reload();
        var w = run.World;
        var q = Assert.IsType<SideHearthOffer>(w.SideHearthFor(run.Hero));
        var cmd = Cook(run, q, true);
        CookSideHearthCommand[] forged =
        [
            cmd with { PlayerId = CampaignWorld.HeroPlayerId(q.Parent) },
            cmd with { Sequence = 2, Offer = q with { Silver = 0 } },
            cmd with { Sequence = 3, Offer = q with { Grain = q.Grain / 2 } },
            cmd with { Sequence = 4, Offer = q with { Parent = q.Host } },
            cmd with { Sequence = 5, Offer = q with { Child = 63 } },
            cmd with { Sequence = 6, Offer = q with { WillRide = false } },
        ];
        w.Advance(forged);
        control.World.Advance([]);
        Assert.All(forged, order => Assert.False(w.CityOrderApplied(order)));
        Assert.Null(w.EmberFor(q.Hero));
        Assert.Equal(control.Hash(), run.Hash());
    }

    [Theory]
    [InlineData("parent")]
    [InlineData("rice")]
    [InlineData("silver")]
    public void TheOldOfferCannotSpendAfterCircumstancesChange(string change)
    {
        var run = AtSideDoor();
        var w = run.World;
        var q = Assert.IsType<SideHearthOffer>(w.SideHearthFor(run.Hero));
        var stale = Cook(run, q, true);
        var hero = w.CharacterById(q.Hero)!;
        var parent = w.CharacterById(q.Parent)!;
        var city = w.CityAt(q.Region)!;
        var army = w.ArmyById(q.Army)!;
        switch (change)
        {
            case "parent": parent.Region = q.Region; break;
            case "rice": city.Stock[q.Rice] = city.Desired[q.Rice] + q.Grain - 1; break;
            case "silver": hero.Silver = q.Silver - 1; break;
            default: throw new ArgumentOutOfRangeException(nameof(change));
        }
        var before = (hero.Silver, city.Stock[q.Rice], city.Coffer, army.Food, parent.TravelTo);
        w.Advance([stale]);
        Assert.False(w.CityOrderApplied(stale));
        Assert.Null(w.EmberFor(q.Hero));
        Assert.Equal(before, (hero.Silver, city.Stock[q.Rice], city.Coffer, army.Food, parent.TravelTo));
    }
}
