using System.IO.Compression;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Numerics;
using Xunit;
using Session = Hanul.Sim.Tests.PassCommandTests.Session;

namespace Hanul.Sim.Tests;

public sealed class ArchiveMealTests
{
    // Actual arrival at Taegyeong. Reuse the family's history without replaying 159 days.
    private static Session AtDawn()
    {
        string path = Path.Combine(RepoPaths.RepoRoot, "sim", "Hanul.Sim.Tests", "Fixtures", "Taegyeong-573334.hsav.gz");
        using var compressed = new GZipStream(File.OpenRead(path), CompressionMode.Decompress);
        using var bytes = new MemoryStream();
        compressed.CopyTo(bytes);
        return PassCommandTests.Load(bytes.ToArray());
    }

    private static ArchiveMealCommand Order(Session run, ArchiveMealOffer offer, bool kitchen) => new()
    {
        Tick = run.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(run.Hero), Sequence = 1,
        Offer = offer, Kitchen = kitchen,
    };

    [Fact]
    public void TheArchiveOpensAfterTheLastRationOfThePromisedDay()
    {
        var run = AtDawn();
        var w = run.World;
        var q = Assert.IsType<ArchiveMealOffer>(w.ArchiveMealFor(run.Hero));
        var seal = Assert.IsType<HeirSeal>(w.SealCarriedBy(run.Hero));
        Assert.True(seal.Served);
        Assert.Equal((run.Hero, 1, 9, 82, 56, 61), (q.Hero, q.Army, q.Region, q.Patron, q.Child, q.Strength));
        Assert.Equal((seal.Offer.Child, seal.Offer.Archive), (q.Child, q.Region));
        Assert.Null(w.ArchiveReceiptFor(run.Hero));
        var visit = Assert.Single(w.PromisedSagaVisits(run.Hero), v => v.SourceEntry == seal.Offer.Entry && v.Region == q.Region);
        // DailyUpkeep charges the departing day before SagaDaily records its events.
        Assert.Equal((159, 161, 162), (q.Day, visit.EarliestDay, q.DueDay));
        Assert.Equal(q.DueDay, w.ArchiveBellDay(run.Hero));
        var needed = w.MarchRationsNeeded(q.DueDay * CampaignWorld.TicksPerDay - w.Tick);
        Assert.Equal(Fix64.FromInt(3), needed);
        Assert.Equal(Fix64.FromFraction(3, 4), needed - w.ArmyById(q.Army)!.Food);
        Assert.Equal(w.CommodityIndexOf(ContentId.Parse("core:commodity/rice")), q.Rice);
        Assert.Equal((long)q.Strength * CampaignWorld.SoldierGrain, q.Grain);
        Assert.True(q.Silver > 0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BothDestinationsUseOnePrivatePaymentAndKeepTheOriginalPromise(bool kitchen)
    {
        var run = AtDawn();
        var replay = run.Reload();
        var w = run.World;
        int hero = run.Hero;
        var q = Assert.IsType<ArchiveMealOffer>(w.ArchiveMealFor(hero));
        var patron = w.CharacterById(q.Patron)!;
        var city = w.CityAt(q.Region)!;
        var army = w.ArmyById(q.Army)!;
        long[] stock = city.Stock.ToArray();
        long coffer = city.Coffer;
        int silver = patron.Silver, goodwill = patron.RelationWith(hero);
        var untouched = (w.CharacterById(hero)!.Silver, w.Regions[q.Region].Food, w.SealCarriedBy(hero));
        var visits = w.PromisedSagaVisits(hero).ToArray();
        var food = army.Food;

        var issue = Order(run, q, kitchen);
        var second = issue with { Sequence = 2, Kitchen = !kitchen };
        w.Advance([issue, second]);
        Assert.True(w.CityOrderApplied(issue));
        Assert.False(w.CityOrderApplied(second));
        Assert.Equal(silver - q.Silver, patron.Silver);
        Assert.Equal(coffer + 100L * q.Silver, city.Coffer);
        stock[q.Rice] -= q.Grain;
        Assert.Equal(stock, city.Stock);
        Assert.True(city.Stock[q.Rice] >= city.Desired[q.Rice]);
        Assert.Equal(untouched, (w.CharacterById(hero)!.Silver, w.Regions[q.Region].Food, w.SealCarriedBy(hero)));
        Assert.Equal(kitchen ? food : food + Fix64.One, army.Food);
        Assert.Equal(goodwill + 3, patron.RelationWith(hero));
        Assert.Equal(q.Day, w.SoulOf(q.Patron)!.LastWith(hero, MemoryKind.MetHero));
        Assert.Equal(q.Day, w.SoulOf(hero)!.LastWith(q.Patron, MemoryKind.Met));
        Assert.Equal(visits, w.PromisedSagaVisits(hero));
        Assert.Null(w.ArchiveMealFor(hero));

        replay.World.Advance([issue]);
        Assert.Equal(replay.Hash(), run.Hash());
        var restored = run.Reload().World;
        var receipt = Assert.IsType<ArchiveReceipt>(restored.ArchiveReceiptFor(hero));
        Assert.Equal((q.Patron, q.Day, q.DueDay, q.Strength, kitchen),
            (receipt.Patron, receipt.Day, receipt.DueDay, receipt.Strength, receipt.Kitchen));
        Assert.Null(restored.ArchiveMealFor(hero));
        var duplicate = second with { Tick = restored.Tick };
        restored.Advance([duplicate]);
        Assert.False(restored.CityOrderApplied(duplicate));
        Assert.Equal(receipt, restored.ArchiveReceiptFor(hero));
        Assert.Equal(silver - q.Silver, restored.CharacterById(q.Patron)!.Silver);
        Assert.Equal(stock, restored.CityAt(q.Region)!.Stock);
    }

    [Fact]
    public void AChangedPriceOrIdentityCannotRedirectTheMeal()
    {
        var run = AtDawn();
        var control = run.Reload();
        var w = run.World;
        var q = Assert.IsType<ArchiveMealOffer>(w.ArchiveMealFor(run.Hero));
        var cmd = Order(run, q, true);
        ArchiveMealCommand[] forged =
        [
            cmd with { PlayerId = -1, Offer = q with { Hero = -1 } },
            cmd with { PlayerId = CampaignWorld.HeroPlayerId(q.Patron) },
            cmd with { Sequence = 2, Offer = q with { Hero = q.Patron } },
            cmd with { Sequence = 3, Offer = q with { Patron = run.Hero } },
            cmd with { Sequence = 4, Offer = q with { Silver = q.Silver + 1 } },
            cmd with { Sequence = 5, Offer = q with { Grain = q.Grain - 1 } },
            cmd with { Sequence = 6, Offer = q with { Child = -1 } },
            cmd with { Sequence = 7, Offer = q with { DueDay = q.DueDay - 1 } },
        ];
        w.Advance(forged);
        control.World.Advance([]);
        Assert.All(forged, order => Assert.False(w.CityOrderApplied(order)));
        Assert.Null(w.ArchiveReceiptFor(run.Hero));
        Assert.Equal(control.Hash(), run.Hash());
    }

    [Fact]
    public void TrustHouseholdAndSurplusAreCheckedAgainAtPayment()
    {
        Check((w, q) => w.CharacterById(q.Patron)!.ChangeRelation(q.Hero, -100));
        Check((w, q) => w.CharacterById(q.Patron)!.ChangeRelation(w.SealCarriedBy(q.Hero)!.Value.Offer.To, -100));
        Check((w, q) => w.CharacterById(q.Patron)!.House = -1);
        Check((w, q) => w.CharacterById(q.Child)!.House = -1);
        Check((w, q) => w.CharacterById(w.SealCarriedBy(q.Hero)!.Value.Offer.To)!.House = -1);
        Check((w, q) => w.CharacterById(q.Patron)!.Silver = q.Silver - 1);
        Check((w, q) => w.ArmyById(q.Army)!.Food = w.MarchRationsNeeded(q.DueDay * CampaignWorld.TicksPerDay - w.Tick));
        Check((w, q) =>
        {
            var city = w.CityAt(q.Region)!;
            city.Stock[q.Rice] = city.Desired[q.Rice] + q.Grain - 1;
        });

        static void Check(Action<CampaignWorld, ArchiveMealOffer> change)
        {
            var run = AtDawn();
            var w = run.World;
            var q = Assert.IsType<ArchiveMealOffer>(w.ArchiveMealFor(run.Hero));
            var patron = w.CharacterById(q.Patron)!;
            var city = w.CityAt(q.Region)!;
            var army = w.ArmyById(q.Army)!;
            var stale = Order(run, q, false);
            change(w, q);
            Assert.Null(w.ArchiveMealFor(run.Hero));
            var before = (patron.Silver, patron.RelationWith(run.Hero), city.Stock[q.Rice], city.Coffer, army.Food);
            w.Advance([stale]);
            Assert.False(w.CityOrderApplied(stale));
            Assert.Null(w.ArchiveReceiptFor(run.Hero));
            Assert.Equal(before, (patron.Silver, patron.RelationWith(run.Hero), city.Stock[q.Rice], city.Coffer, army.Food));
        }
    }
}
