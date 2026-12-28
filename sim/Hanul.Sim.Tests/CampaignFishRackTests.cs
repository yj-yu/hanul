using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignFishRackTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly CampaignSaveHeader Header = new(CampaignSetup.BorderWarScenario.Value, "core:culture/hanmoe",
        "core:culture/cheonwon", 6, -1, -1, Content.Value.Version, "Fish rack", "", "", 0);

    [Fact]
    public void TheLastSaltAndTheFeeAreCheckedAgainAtHandoff()
    {
        var (world, hero, city, order) = Evening(3);
        int salt = world.CommodityIndexOf(ContentId.Parse("core:commodity/salt"));
        long treasury = city.Coffer;
        city.Stock[salt] = 999;
        Assert.Null(world.FishRackFor(hero));
        world.Advance([order]);
        Assert.False(world.CityOrderApplied(order));
        Assert.Equal(999, city.Stock[salt]);
        Assert.Equal(10, hero.Silver);

        city.Stock[salt] = 1000;
        hero.Silver = 0;
        Assert.Null(world.FishRackFor(hero));
        DryFishCommand unpaid = order with { Tick = world.Tick, Sequence = 3 };
        world.Advance([unpaid]);
        Assert.False(world.CityOrderApplied(unpaid));
        Assert.Null(world.FishRackOf(hero.Id));
        Assert.Equal(3, world.WayfarerOf(hero.Id)!.Carried);
        Assert.Equal(1000, city.Stock[salt]);
        Assert.Equal(treasury, city.Coffer);
    }

    [Fact]
    public void AnUnextendedSaveAndReplayGiveOneIdenticalCappedOrder()
    {
        var (world, hero, city, order) = Evening(8);
        int salt = world.CommodityIndexOf(ContentId.Parse("core:commodity/salt"));
        long treasury = city.Coffer;
        CampaignWorld copy = Reload(world, hero.Id);
        Assert.Null(copy.FishRackOf(hero.Id));
        Assert.Equal(6, order.Offer.Units);
        DryFishCommand forged = order with { Offer = order.Offer with { Units = 8 } };
        DryFishCommand first = order with { Sequence = 3 };
        DryFishCommand duplicate = order with { Sequence = 4 };
        foreach (CampaignWorld run in new[] { world, copy })
        {
            run.Advance([forged, first, duplicate]);
            Assert.False(run.CityOrderApplied(forged));
            Assert.True(run.CityOrderApplied(first));
            Assert.False(run.CityOrderApplied(duplicate));
            Assert.Equal(order.Offer, run.FishRackOf(hero.Id));
            Assert.Equal(2, run.WayfarerOf(hero.Id)!.Carried);
            Assert.Equal(9, run.CharacterById(hero.Id)!.Silver);
            Assert.Equal(treasury + 100, run.CityAt(city.Region)!.Coffer);
            Assert.Equal(1000, run.CityAt(city.Region)!.Stock[salt]);
            Assert.Null(run.FishRackFor(run.CharacterById(hero.Id)!));
        }
        Assert.Equal(Hash(world), Hash(copy));
    }

    [Fact]
    public void APreRackSnapshotHasNoPhantomBatchAndAnIncompleteTailCannotBeLostSilently()
    {
        var (world, hero, _, order) = Evening(3);
        world.Advance([order]);
        byte[] file = CampaignSaveFile.Write(Header with { HeroId = hero.Id }, new CampaignSaveExtras([], []), world);
        int tag = file.AsSpan().LastIndexOf("FSH1"u8);
        Assert.True(tag > 0);
        byte[] legacy = file[..tag];
        var restored = CampaignSaveFile.Restore(Content.Value, legacy);
        Assert.Null(restored.World.FishRackOf(hero.Id));
        Assert.Equal(legacy, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
        Assert.NotEqual(Hash(world), Hash(restored.World));
        Assert.Throws<InvalidDataException>(() => CampaignSaveFile.Restore(Content.Value, file[..^1]));
        // One FSH1 row consists of a tag, length, hero, region, owner, day and remaining units.
        file.AsSpan(tag + 6 * sizeof(int), sizeof(int)).Clear();
        Assert.Throws<InvalidDataException>(() => CampaignSaveFile.Restore(Content.Value, file));
    }

    [Fact]
    public void AReturnAtDawnLeavesTheOverflowAtThisGateEvenAfterReload()
    {
        var (evening, owner, city, order) = Evening(3);
        evening.Advance([order]);
        FishRack rack = order.Offer;
        Assert.Equal(CampaignWorld.TicksPerDay + 6 * CampaignWorld.TicksPerHour, rack.ReadyTick);
        CampaignWorld world = Reload(evening, owner.Id);
        Character hero = world.CharacterById(owner.Id)!;
        DailyRecord pack = world.DailyOf(hero.Id)!;
        pack.Rations = CampaignWorld.MaxRations - 1;
        int sequence = 3;
        Clock(world, rack.ReadyTick - 1);
        Collect(rack, 0, false);
        Assert.Equal(rack.ReadyTick, world.Tick);
        Assert.Equal(1, world.FishRackPickup(hero));
        hero.Region = world.Cities.First(c => c.Region != city.Region).Region;
        Collect(rack, 0, false);
        Assert.Equal(CampaignWorld.MaxRations - 1, pack.Rations);
        hero.Region = city.Region;
        Collect(rack, 1, true);
        Assert.Equal(CampaignWorld.MaxRations, pack.Rations);
        FishRack rest = rack with { Units = 2 };
        Assert.Equal(rest, world.FishRackOf(hero.Id));
        Collect(rest, 0, false);

        world = Reload(world, hero.Id);
        hero = world.CharacterById(owner.Id)!;
        pack = world.DailyOf(hero.Id)!;
        pack.Rations = 0;
        Collect(rack, 2, false); // A stale claim for all three cannot consume the remaining two.
        Collect(rest, 2, true);
        Collect(rest, 0, false);
        Assert.Equal(2, pack.Rations);
        Assert.Null(world.FishRackOf(hero.Id));

        void Collect(FishRack claim, int available, bool accepted)
        {
            Assert.Equal(available, world.FishRackPickup(hero));
            var command = new CollectFishCommand
            {
                Tick = world.Tick, Sequence = sequence++, PlayerId = order.PlayerId, Rack = claim,
            };
            world.Advance([command]);
            Assert.Equal(accepted, world.CityOrderApplied(command));
        }
    }

    private static (CampaignWorld World, Character Hero, City City, DryFishCommand Order) Evening(int fish)
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, Header));
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0
            && !world.IsSea(p.Region) && world.CityAt(p.Region) is not null && p.IsAdultAt(world.Day, world.DaysPerYear));
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance([new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id, Needs = true,
        }]);
        int way = world.LinksOf(hero.Region).Select(n => world.WayBetween(hero.Region, n)).First(w => w >= 0);
        world.Ways[way].Remains = 1000;
        world.Advance([new GatherWildCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 1, Way = way, Gather = -1,
        }]);
        Clock(world, 21 * CampaignWorld.TicksPerHour + 5);
        int[] bag = world.WayfarerOf(hero.Id)!.Satchel;
        Array.Clear(bag);
        bag[world.CommodityIndexOf(ContentId.Parse("core:commodity/fish"))] = fish;
        hero.Silver = 10;
        City city = world.CityAt(hero.Region)!;
        city.Peril = 0;
        city.Stock[world.CommodityIndexOf(ContentId.Parse("core:commodity/salt"))] = 2000;
        FishRack offer = Assert.IsType<FishRack>(world.FishRackFor(hero));
        return (world, hero, city, new DryFishCommand { Tick = world.Tick, PlayerId = player, Sequence = 2, Offer = offer });
    }

    private static void Clock(CampaignWorld world, int tick) =>
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, tick);

    private static CampaignWorld Reload(CampaignWorld world, int hero)
    {
        byte[] bytes = CampaignSaveFile.Write(Header with { HeroId = hero }, new CampaignSaveExtras([], []), world);
        var restored = CampaignSaveFile.Restore(Content.Value, bytes);
        Assert.Equal(bytes, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
        Assert.Equal(Hash(world), Hash(restored.World));
        return restored.World;
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
