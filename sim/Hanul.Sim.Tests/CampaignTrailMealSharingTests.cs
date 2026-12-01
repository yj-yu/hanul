using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignTrailMealSharingTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Fact]
    public void AStoppedRiderCanShareTwoRealPortionsOnceAndTheirBondSurvivesAReplay()
    {
        var (setup, world, hero, companion, food, way) = StoppedWithCompany(4);
        int heroRegard = hero.RelationWith(companion.Id);
        int companionRegard = companion.RelationWith(hero.Id);
        int loyalty = companion.Loyalty;
        int meals = world.DailyOf(hero.Id)!.Meals;
        byte[] before = Save(world);
        CampaignWorld replay = CampaignWorld.Create(setup);
        replay.Load(new SimReader(before));
        Assert.Equal(before, Save(replay));

        SimCommand[] command = { Meal(world, hero, way, food, companion.Id), Meal(world, hero, way, food, companion.Id, 1) };
        world.Advance(command);
        replay.Advance(command);
        Assert.Equal(Hash(world), Hash(replay));
        Assert.Equal(Save(world), Save(replay));
        Assert.Equal(2, world.WayfarerOf(hero.Id)!.Satchel[food]);
        Assert.Equal(meals + 1, world.DailyOf(hero.Id)!.Meals);
        Assert.Equal(heroRegard + CampaignWorld.SharedTrailMealRegard, hero.RelationWith(companion.Id));
        Assert.Equal(companionRegard + CampaignWorld.SharedTrailMealRegard, companion.RelationWith(hero.Id));
        Assert.Equal(loyalty + CampaignWorld.SharedTrailMealLoyalty, companion.Loyalty);
        Assert.Equal(companion.Id, Assert.Single(world.Events, e => e.Kind == CampaignEventKind.TrailMealCooked).CharacterB);
        Assert.True(world.IsBusy(hero));
        Assert.True(world.IsHalted(hero));
    }

    [Fact]
    public void MissingPortionsAndStaleCompanyCannotSpendFoodAndSoloCookingStillUsesOne()
    {
        var (_, world, hero, companion, food, way) = StoppedWithCompany(1);
        var cargo = world.WayfarerOf(hero.Id)!;
        int oldRegard = companion.RelationWith(hero.Id);
        world.Advance(new SimCommand[] { Meal(world, hero, way, food, companion.Id) });
        Assert.Equal(1, cargo.Satchel[food]);
        Assert.False(world.IsBusy(hero));
        Assert.Equal(oldRegard, companion.RelationWith(hero.Id));

        cargo.Satchel[food] = 2;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance(new SimCommand[]
        {
            new DismissCompanionCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = companion.Id },
            Meal(world, hero, way, food, companion.Id, 1),
        });
        Assert.Equal(2, cargo.Satchel[food]);
        Assert.False(world.IsBusy(hero));

        world.Advance(new SimCommand[] { Meal(world, hero, way, food, -1) });
        Assert.Equal(1, cargo.Satchel[food]);
        Assert.Equal(-1, Assert.Single(world.Events, e => e.Kind == CampaignEventKind.TrailMealCooked).CharacterB);
    }

    private static (CampaignSetup Setup, CampaignWorld World, Character Hero, Character Companion, int Food, int Way) StoppedWithCompany(int units)
    {
        for (ulong seed = 13; seed < 29; seed++)
        {
            CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, seed,
                ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));
            CampaignWorld world = CampaignWorld.Create(setup);
            Character hero = world.People.First(p => world.MayTravel(p) && world.HasTown(p.Region));
            int player = CampaignWorld.HeroPlayerId(hero.Id);
            hero.Silver = 400;
            hero.Fame = 50;
            hero.Set(Ability.Charm, 80);
            world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0,
                CharacterId = hero.Id, Needs = true } });
            Character? companion = null;
            foreach (Character local in world.People.Where(p => p.Id != hero.Id && p.Region == hero.Region && world.MayTravel(p)))
            {
                local.ChangeRelation(hero.Id, 45);
                if (world.CompanionObstacle(hero, local) is not null)
                {
                    continue;
                }

                world.Advance(new SimCommand[] { new HireCompanionCommand { Tick = world.Tick, PlayerId = player, Sequence = 0,
                    CharacterId = local.Id } });
                if (local.Post == CharacterPost.Companion && local.Follows == hero.Id)
                {
                    companion = local;
                    break;
                }
            }

            if (companion is null)
            {
                continue;
            }

            int to = world.LinksOf(hero.Region).First(region => world.HasTown(region) && world.WayBetween(hero.Region, region) >= 0);
            world.Advance(new SimCommand[] { new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Region = to } });
            Assert.Equal(to, hero.TravelTo);
            world.Advance(new SimCommand[] { new HaltOnWayCommand { Tick = world.Tick, PlayerId = player, Sequence = 0 } });
            Assert.True(world.IsHalted(hero));
            int food = world.CommodityIndexOf(ContentId.Parse("core:commodity/fish"));
            world.WayfarerOf(hero.Id)!.Satchel[food] = units;
            world.DailyOf(hero.Id)!.Fatigue = 30;
            world.DailyOf(hero.Id)!.Hunger = 35;
            int way = world.WayOfTraveller(hero);
            Assert.True(way >= 0);
            return (setup, world, hero, companion, food, way);
        }

        throw new InvalidOperationException("No real companion accepted a join command in the test seeds.");
    }

    private static SimCommand Meal(CampaignWorld world, Character hero, int way, int food, int companion, int sequence = 0) =>
        new CookTrailMealCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence,
            Way = way, Commodity = food, ShareWith = companion };

    private static byte[] Save(CampaignWorld world)
    {
        var writer = new SimWriter();
        world.Save(writer);
        return writer.ToArray();
    }

    private static ulong Hash(CampaignWorld world)
    {
        var h = new StateHasher();
        world.WriteHash(h);
        return h.Finish();
    }
}
