using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Hanul.Sim.Hashing;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class GuestGrainTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Theory]
    [InlineData("spring", false, 1)]
    [InlineData("spring", true, 2)]
    [InlineData("winter", false, 2)]
    [InlineData("winter", true, 3)]
    public void OnlyTheCurrentOfferCanMoveMilitaryGrainAndItCanSettleOnlyOnce(string season, bool sponsor, int sacks)
    {
        var board = CampaignSetup.BorderWar(Content.Value, 3,
            ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));
        var setup = new CampaignSetup(board.Content, board.Seed, board.Factions, board.Armies, board.Regions,
            board.LevyPercent, board.Calendar, board.Calendar!.IndexOf(season), board.Drifters)
        {
            Wars = board.Wars, Victory = board.Victory, OpeningRegency = board.OpeningRegency,
        };
        CampaignWorld world = CampaignWorld.Create(setup);
        world.SetStance(0, 1, Stance.Peace);
        Army army = world.Armies.First(a => a.Faction == 0 && !a.Militia);
        Character hero = world.CharacterById(army.General)!;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        int region = world.RegionIndexOf(ContentId.Parse("core:region/cheonghahyeon"));
        army.Node = region;
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id }]);
        hero.Silver = 100;
        RegionState town = world.Regions[region];
        City city = world.CityAt(region)!;
        Assert.Null(world.SupplyAtArmyCamp(army, region));
        int basic = sacks - (sponsor ? 1 : 0);
        int reserve = Math.Clamp(world.FoodCap(region) / 5, 1, CampaignWorld.MaxFoodDays);
        town.Food = 15;
        army.Food = world.MarchRationsNeeded(CampaignWorld.TicksPerDay - world.Tick);
        Assert.Null(world.GuestGrainFor(hero.Id));
        army.Food -= Fix64.One;
        Assert.Equal(1, Assert.IsType<GuestGrainOffer>(world.GuestGrainFor(hero.Id)).BasicBags);
        army.Food = Fix64.FromFraction(1, 4);
        town.Food = reserve + basic - 1;
        Assert.Null(world.GuestGrainFor(hero.Id));
        town.Food++;
        var last = Assert.IsType<GuestGrainOffer>(world.GuestGrainFor(hero.Id));
        Assert.False(last.CanSponsor);
        town.Food = 15;
        var first = Assert.IsType<GuestGrainOffer>(world.GuestGrainFor(hero.Id));
        Character governor = world.GovernorOf(region)!;
        Assert.Equal(governor.Id, first.Governor);
        int silver = hero.Silver;
        long coffer = city.Coffer;
        long[] market = city.Stock.ToArray();
        int governorRelation = governor.RelationWith(hero.Id);
        int heroRelation = hero.RelationWith(governor.Id);

        var forged = Order(first, 1) with { PlayerId = CampaignWorld.HeroPlayerId(governor.Id) };
        world.Advance([forged]);
        Assert.False(world.CityOrderApplied(forged));
        Assert.Equal(15, town.Food);

        // Another recipient draws a sack before the command arrives. There is still
        // enough to sell, but the governor must not honour the old inventory quote.
        town.Food--;
        var stale = Order(first, 2);
        world.Advance([stale]);
        Assert.False(world.CityOrderApplied(stale));
        Assert.Equal(14, town.Food);
        Assert.Equal(Fix64.FromFraction(1, 4), army.Food);
        Assert.Equal(silver, hero.Silver);
        Assert.Equal(coffer, city.Coffer);
        Assert.Equal(0, world.GratitudeOf(hero.Id, region));

        var current = Assert.IsType<GuestGrainOffer>(world.GuestGrainFor(hero.Id));
        Assert.True(current.CanSponsor);
        var kindness = world.KindnessDefs[current.Kindness];
        Assert.Equal("feed_orphans", kindness.Id.Name);
        Assert.Equal(kindness.Cost, current.SponsorCost);
        Assert.Equal(basic, current.BasicBags);
        Assert.Equal(sacks, current.Bags(sponsor));
        Assert.Equal(current.Price * sacks + (sponsor ? kindness.Cost : 0), current.Cost(sponsor));
        var purchase = Order(current, 3);
        var duplicate = Order(current, 4);
        world.Advance([purchase, duplicate]);
        Assert.True(world.CityOrderApplied(purchase));
        Assert.False(world.CityOrderApplied(duplicate));
        Assert.Equal(silver - current.Price * sacks - (sponsor ? kindness.Cost : 0), hero.Silver);
        Assert.Equal(coffer + 100L * current.Price * sacks, city.Coffer);
        Assert.Equal(14 - sacks, town.Food);
        Assert.Equal(Fix64.FromFraction(1, 4) + Fix64.FromInt(sacks), army.Food);
        Assert.Equal(market, city.Stock);
        Assert.Equal(sponsor ? kindness.Gratitude : 0, world.GratitudeOf(hero.Id, region));
        Assert.Equal(sponsor ? "soon" : null, world.KindnessObstacle(hero, current.Kindness));
        Assert.Equal(governorRelation + (sponsor ? 4 : 0), governor.RelationWith(hero.Id));
        Assert.Equal(heroRelation + (sponsor ? 4 : 0), hero.RelationWith(governor.Id));
        Assert.Equal(sponsor, world.SoulOf(governor.Id)!.Memories.Contains(
            new Memory(current.Day, MemoryKind.MetHero, hero.Id, region, 4)));
        Assert.Equal(sponsor, world.SoulOf(hero.Id)!.Memories.Contains(
            new Memory(current.Day, MemoryKind.Met, governor.Id, region, 4)));
        Assert.Null(world.GuestGrainFor(hero.Id));

        Assert.Equal(sponsor ? world.MonthDays : 0, world.GrainHearthDays(hero.Id, region));
        var saved = new SimWriter();
        world.Save(saved);
        var restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(saved.WrittenMemory));
        Assert.Equal(world.GrainHearthDays(hero.Id, region), restored.GrainHearthDays(hero.Id, region));
        Assert.Equal(0, restored.GrainHearthDays(governor.Id, region));
        var expected = new StateHasher();
        var actual = new StateHasher();
        world.WriteHash(expected);
        restored.WriteHash(actual);
        Assert.Equal(expected.Finish(), actual.Finish());

        GuestGrainCommand Order(GuestGrainOffer offer, int sequence) => new()
        {
            Tick = world.Tick, PlayerId = player, Sequence = sequence, Offer = offer, Sponsor = sponsor,
        };
    }
}
