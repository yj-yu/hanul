using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignFishSupperTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly CampaignSaveHeader Header = new(CampaignSetup.BorderWarScenario.Value, "core:culture/hanmoe",
        "core:culture/cheonwon", 7, -1, -1, Content.Value.Version, "Fish supper", "", "", 0);

    [Fact]
    public void AFamilyReservesOnlyItsShareAndRemembersTheDonorOnceAfterServing()
    {
        var (world, hero, city, fish) = AtGate(5);
        long stock = city.Stock[fish];
        int tick = world.Tick;
        Assert.Equal(0, world.CatchWorth(hero));
        Sell(world, hero);
        var meal = Assert.IsType<FishSupper>(world.FishSupperAt(city.Region));
        Assert.Equal(hero.Id, meal.Hero);
        Assert.Equal(tick + CampaignWorld.TicksPerHour / 2, meal.ServeTick);
        Assert.Equal(world.RulerOf(1)!.Spouse, meal.Cook);
        Assert.Equal(3, meal.Units);
        Assert.Equal(CharacterPost.Child, world.CharacterById(meal.Guest)!.Post);
        Assert.True(world.CharacterById(meal.Kin)!.IsAdultAt(world.Day, world.DaysPerYear));
        Assert.Equal(stock + 2000, city.Stock[fish]);
        Assert.Equal(0, world.WayfarerOf(hero.Id)!.Carried);

        // A second gift goes into the market instead of replacing a family's reservation.
        world.WayfarerOf(hero.Id)!.Satchel[fish] = 2;
        Sell(world, hero);
        Assert.Equal(stock + 4000, city.Stock[fish]);
        Assert.Equal(meal, world.FishSupperAt(city.Region));
        CampaignWorld restored = Reload(world, hero.Id);
        foreach (var run in new[] { world, restored })
        {
            Clock(run, meal.ServeTick - 2);
            run.Advance([]);
            Assert.Equal(meal, run.FishSupperAt(city.Region));
            foreach (int id in new[] { meal.Cook, meal.Guest, meal.Kin })
                Assert.Empty(Gifts(run, id, hero.Id));
            run.Advance([]);
            Assert.Equal(meal with { Served = true }, run.FishSupperAt(city.Region));
            Assert.Equal(stock + 4000, run.CityAt(city.Region)!.Stock[fish]);
        }
        Assert.Equal(Hash(world), Hash(restored));

        var tomorrow = Reload(restored, hero.Id);
        Clock(tomorrow, meal.ServeTick + CampaignWorld.TicksPerDay);
        tomorrow.Advance([]);
        Assert.Equal(meal with { Served = true }, tomorrow.FishSupperAt(city.Region));
        foreach (int id in new[] { meal.Cook, meal.Guest, meal.Kin })
            Assert.Equal(new Memory(meal.ServeTick / CampaignWorld.TicksPerDay, MemoryKind.ReceivedRoadFood,
                hero.Id, city.Region, fish), Assert.Single(Gifts(tomorrow, id, hero.Id)));
        Clock(tomorrow, meal.EndTick - 1);
        tomorrow.Advance([]);
        Assert.Null(tomorrow.FishSupperAt(city.Region));
        Assert.Single(Gifts(tomorrow, meal.Cook, hero.Id));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnyoneWhoLeavesBeforeSupperHasTheirShareReturnedToMarket(bool cookLeaves)
    {
        var (world, hero, city, fish) = AtGate(3);
        long stock = city.Stock[fish];
        Sell(world, hero);
        var meal = Assert.IsType<FishSupper>(world.FishSupperAt(city.Region));
        Assert.Equal(3, meal.Units);
        int absent = cookLeaves ? meal.Cook : meal.Guest;
        world.CharacterById(absent)!.Region = world.Cities.First(c => c.Region != city.Region).Region;
        Clock(world, meal.ServeTick - 1);
        world.Advance([]);
        world.Advance([]);
        Assert.Equal(stock + (cookLeaves ? 3000 : 1000), city.Stock[fish]);
        Assert.Empty(Gifts(world, absent, hero.Id));
        if (cookLeaves)
        {
            Assert.Null(world.FishSupperAt(city.Region));
            Assert.Empty(Gifts(world, meal.Guest, hero.Id));
            Assert.Empty(Gifts(world, meal.Kin, hero.Id));
        }
        else
        {
            Assert.Equal(meal with { Served = true, Guest = meal.Kin, Kin = -1, Units = 2 },
                world.FishSupperAt(city.Region));
            Assert.Single(Gifts(world, meal.Kin, hero.Id));
        }
    }

    [Fact]
    public void PaidFishAndFreeNonFishStayEntirelyAtMarket()
    {
        var (world, hero, city, fish) = AtGate(3);
        city.Price[fish] = 10000;
        int price = world.CatchWorth(hero);
        int silver = hero.Silver;
        long stock = city.Stock[fish];
        Assert.True(price > 0);
        Sell(world, hero);
        Assert.Equal(silver + price, hero.Silver);
        Assert.Equal(stock + 3000, city.Stock[fish]);
        Assert.Null(world.FishSupperAt(city.Region));

        int salt = world.CommodityIndexOf(ContentId.Parse("core:commodity/salt"));
        stock = city.Stock[salt];
        world.WayfarerOf(hero.Id)!.Satchel[salt] = 1;
        Assert.Equal(0, world.CatchWorth(hero));
        Sell(world, hero);
        Assert.Equal(stock + 1000, city.Stock[salt]);
        Assert.Null(world.FishSupperAt(city.Region));
    }

    [Fact]
    public void APreSupperSaveHasNoTableAndAPrematureServedFlagIsInvalid()
    {
        var (world, hero, city, _) = AtGate(2);
        Sell(world, hero);
        var meal = Assert.IsType<FishSupper>(world.FishSupperAt(city.Region));
        Assert.Equal(2, meal.Units);
        Assert.Equal(CharacterPost.Child, world.CharacterById(meal.Guest)!.Post);
        Assert.Equal(-1, meal.Kin);
        byte[] file = Save(world, hero.Id);
        int tag = file.AsSpan().LastIndexOf("FSP1"u8);
        Assert.True(tag > 0);
        byte[] legacy = file[..tag];
        var old = CampaignSaveFile.Restore(Content.Value, legacy);
        Assert.Null(old.World.FishSupperAt(city.Region));
        Assert.Equal(legacy, CampaignSaveFile.Write(old.Header, old.Extras, old.World));
        Assert.NotEqual(Hash(world), Hash(old.World));
        Assert.Throws<InvalidDataException>(() => CampaignSaveFile.Restore(Content.Value, file[..^1]));
        file[tag + 9 * sizeof(int)] = 1; // tag, block length, seven fields, then Served
        Assert.Throws<InvalidDataException>(() => CampaignSaveFile.Restore(Content.Value, file));
    }

    private static IEnumerable<Memory> Gifts(CampaignWorld world, int person, int hero) =>
        world.SoulOf(person)!.Memories.Where(m => m.Kind == MemoryKind.ReceivedRoadFood && m.Other == hero);

    private static void Sell(CampaignWorld world, Character hero) =>
        world.Advance([new SellCatchCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = world.Tick,
        }]);

    // Generate the same court as the Taegyeong crossing, including an adult and a minor sibling.
    private static (CampaignWorld World, Character Hero, City City, int Fish) AtGate(int units)
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, Header));
        Character hero = world.People.First(p => p.Post == CharacterPost.Drifter && p.IsAlive);
        hero.Region = world.CapitalOf(1);
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance([new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id, Needs = true,
        }]);
        int way = world.LinksOf(hero.Region).Select(r => world.WayBetween(hero.Region, r))
            .First(w => w >= 0 && world.WildOf(world.Ways[w]).Remains != null);
        world.Ways[way].Remains = 1000;
        world.Advance([new GatherWildCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 1, Way = way, Gather = -1,
        }]);
        Clock(world, 21 * CampaignWorld.TicksPerHour + 5);
        int fish = world.CommodityIndexOf(ContentId.Parse("core:commodity/fish"));
        int[] bag = world.WayfarerOf(hero.Id)!.Satchel;
        Array.Clear(bag);
        bag[fish] = units;
        City city = world.CityAt(hero.Region)!;
        city.Peril = 0;
        return (world, hero, city, fish);
    }

    private static void Clock(CampaignWorld world, int tick) =>
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, tick);

    private static byte[] Save(CampaignWorld world, int hero) =>
        CampaignSaveFile.Write(Header with { HeroId = hero, Tick = world.Tick }, new CampaignSaveExtras([], []), world);

    private static CampaignWorld Reload(CampaignWorld world, int hero)
    {
        byte[] file = Save(world, hero);
        var copy = CampaignSaveFile.Restore(Content.Value, file);
        Assert.Equal(file, CampaignSaveFile.Write(copy.Header, copy.Extras, copy.World));
        Assert.Equal(Hash(world), Hash(copy.World));
        return copy.World;
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hash = new StateHasher();
        hash.Add(world.Tick);
        world.WriteHash(hash);
        return hash.Finish();
    }
}
