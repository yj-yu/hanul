using System.IO.Compression;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Hanul.Sim.Numerics;
using Xunit;
using Session = Hanul.Sim.Tests.PassCommandTests.Session;

namespace Hanul.Sim.Tests;

public sealed class HeirSealTests
{
    // The pre-seal campaign has 157 days of family history, a shared hearth and an unanswered letter.
    private static Session AtSupper()
    {
        string path = Path.Combine(RepoPaths.RepoRoot, "sim", "Hanul.Sim.Tests", "Fixtures", "Baeksu-565200.hsav.gz");
        using var compressed = new GZipStream(File.OpenRead(path), CompressionMode.Decompress);
        using var bytes = new MemoryStream();
        compressed.CopyTo(bytes);
        return PassCommandTests.Load(bytes.ToArray());
    }

    private const int Letter = 41;
    private static void Reply(Session run, int option)
    {
        var w = run.World;
        w.Advance([new ChooseSagaCommand { Tick = w.Tick, PlayerId = CampaignWorld.HeroPlayerId(run.Hero),
            Sequence = 1, Entry = Letter, Option = option }]);
        Assert.Equal(option, w.SagaChosen(Letter));
    }

    [Fact]
    public void AFamilySealRequiresBothAnAcceptedLetterAndTrustBetweenTheParents()
    {
        var run = AtSupper();
        Assert.True(run.World.SagaWaits(Letter));
        Assert.Null(run.World.HeirSealFor(run.Hero));
        Reply(run, 1);
        Assert.Null(run.World.HeirSealFor(run.Hero));

        run = AtSupper();
        Reply(run, 0);
        var w = run.World;
        var offer = Assert.IsType<HeirSealOffer>(w.HeirSealFor(run.Hero));
        Assert.Equal(new HeirSealOffer(run.Hero, 1, Letter, 0, 17, 56, 19, 3, 9, w.Day), offer);
        var sender = w.CharacterById(offer.From)!;
        var host = w.CharacterById(offer.To)!;
        sender.Spouse = host.Spouse = -1;
        Assert.Null(w.HeirSealFor(run.Hero));
        sender.Spouse = host.Id;
        host.Spouse = sender.Id;
        Assert.Equal(offer, w.HeirSealFor(run.Hero));
        host.ChangeRelation(sender.Id, -100 - host.RelationWith(sender.Id));
        Assert.Null(w.HeirSealFor(run.Hero));
    }

    [Fact]
    public void DepartureCommitsOnlyTheFirstLegAndDoesNotSpendOrReserveRice()
    {
        var run = AtSupper();
        Reply(run, 0);
        var replay = run.Reload();
        var w = run.World;
        int hero = run.Hero;
        var o = Assert.IsType<HeirSealOffer>(w.HeirSealFor(hero));
        var carry = new CarryHeirSealCommand { Offer = o, Tick = w.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero), Sequence = 2 };
        var forged = carry with { PlayerId = CampaignWorld.HeroPlayerId(1), Sequence = 1 };
        var twice = carry with { Sequence = 3 };
        var army = w.ArmyById(o.Army)!;
        var stock = w.CityAt(o.Destination)!.Stock.ToArray();
        var before = (army.Food, w.CharacterById(hero)!.Silver, w.GrainHearthDays(hero, o.Home), w.Regions[o.Home].Food);
        w.Advance([forged, carry, twice]);
        Assert.False(w.CityOrderApplied(forged));
        Assert.True(w.CityOrderApplied(carry));
        Assert.False(w.CityOrderApplied(twice));
        Assert.Equal((ArmyState.Marching, o.Home, o.Destination), (army.State, army.EdgeFrom, army.EdgeTo));
        Assert.Equal(before, (army.Food, w.CharacterById(hero)!.Silver, w.GrainHearthDays(hero, o.Home), w.Regions[o.Home].Food));
        Assert.Equal(stock, w.CityAt(o.Destination)!.Stock);
        Assert.Null(w.HeirRiceFor(hero));
        replay.World.Advance([carry]);
        Assert.Equal(replay.Hash(), run.Hash());
        Assert.Equal(new HeirSeal(o, false, 0, 0), run.Reload().World.SealCarriedBy(hero));
    }

    [Theory]
    [InlineData(0, true, 0)]
    [InlineData(1, false, 1)]
    [InlineData(4, false, 3)]
    [InlineData(4, true, 0)]
    public void DeliveryCanUseOnlySurplusAndThePrintCanAlwaysBeGivenAlone(int surplus, bool letterOnly, int received)
    {
        var run = AtSupper();
        Reply(run, 0);
        int hero = run.Hero, player = CampaignWorld.HeroPlayerId(hero);
        var o = Assert.IsType<HeirSealOffer>(run.World.HeirSealFor(hero));
        run.World.Advance([new CarryHeirSealCommand { Offer = o, Tick = run.World.Tick, PlayerId = player, Sequence = 2 }]);

        // Model arrival on a fresh, unhashed market. No AI march or economic time skip.
        run = PassCommandTests.Load(run.Save());
        var w = run.World;
        var army = w.ArmyById(o.Army)!;
        army.Path.Clear();
        army.Node = o.Destination;
        army.EdgeFrom = army.EdgeTo = army.Pursuing = -1;
        army.Progress = Fix64.Zero;
        army.State = ArmyState.Idle;
        army.Food -= Fix64.One;
        var bearer = w.CharacterById(hero)!;
        bearer.Region = o.Destination;
        var host = w.CharacterById(o.To)!;
        int goodwill = host.RelationWith(hero), silver = bearer.Silver, reserve = w.Regions[o.Destination].Food;
        var food = army.Food;
        var city = w.CityAt(o.Destination)!;
        int rice = w.CommodityIndexOf(ContentId.Parse("core:commodity/rice"));
        long unit = (long)army.Strength * CampaignWorld.SoldierGrain, coffer = city.Coffer;
        city.Stock[rice] = city.Desired[rice] + unit * surplus;
        var quote = Assert.IsType<HeirRiceOffer>(w.HeirRiceFor(hero));
        Assert.Equal(Math.Min(3, surplus), quote.Bags);
        Assert.Equal(quote.Bags * unit, quote.Grain);
        if (quote.Bags > 0) Assert.True(quote.Silver > 0);
        var give = new ReceiveHeirRiceCommand { Offer = quote, Tick = w.Tick, PlayerId = player, Sequence = 5, LetterOnly = letterOnly };
        var invalid = give with { Sequence = 3, LetterOnly = false, Offer = quote with { Grain = quote.Grain + unit } };
        var denied = give with { Sequence = 4, LetterOnly = false, PlayerId = surplus == 0 ? player : CampaignWorld.HeroPlayerId(1) };
        var twice = give with { Sequence = 6 };
        w.Advance([invalid, denied, give, twice]);
        Assert.False(w.CityOrderApplied(invalid));
        Assert.False(w.CityOrderApplied(denied));
        Assert.True(w.CityOrderApplied(give));
        Assert.False(w.CityOrderApplied(twice));
        int paid = letterOnly ? 0 : quote.Silver;
        Assert.Equal(silver - paid, bearer.Silver);
        Assert.Equal(coffer + 100L * paid, city.Coffer);
        Assert.Equal(city.Desired[rice] + unit * (surplus - received), city.Stock[rice]);
        Assert.Equal(reserve, w.Regions[o.Destination].Food);
        Assert.Equal(food + Fix64.FromInt(received), army.Food);
        Assert.Equal(goodwill + 4, host.RelationWith(hero));
        var restored = run.Reload().World;
        Assert.Equal(new HeirSeal(o, true, received, paid), restored.SealCarriedBy(hero));
        Assert.Null(restored.HeirRiceFor(hero));
        Assert.Contains(restored.PromisedSagaVisits(hero), visit => visit.SourceEntry == Letter && visit.Region == o.Archive);
    }
}
