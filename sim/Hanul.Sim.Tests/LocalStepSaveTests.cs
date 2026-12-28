using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class LocalStepSaveTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    private static (CampaignWorld World, CampaignSaveHeader Header, Character Hero) Opening()
    {
        var header = new CampaignSaveHeader(CampaignSetup.BorderWarScenario.Value, "core:culture/hanmoe",
            "core:culture/cheonwon", 7, -1, -1, Content.Value.Version, "광장", "", "", 0);
        var world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header).WithHero(new HeroSetup
        {
            GivenName = "다온", FamilyName = "솔내", Abilities = [55, 50, 45, 55, 45],
            Culture = ContentId.Parse(header.Right), Origin = ContentId.Parse("core:region/bukgwan"),
        }));
        return (world, header with { HeroId = world.CreatedHero }, world.People[world.CreatedHero]);
    }

    [Theory]
    [InlineData(SavedLocalScene.Field, false)]
    [InlineData(SavedLocalScene.Street, false)]
    [InlineData(SavedLocalScene.Street, true)]
    [InlineData(SavedLocalScene.Room, false)]
    [InlineData(SavedLocalScene.Room, true)]
    public void OpeningFeetRoundTripWithoutClaimingTheHeroOrReplacingTheHost(SavedLocalScene scene, bool fromField)
    {
        var (world, header, hero) = Opening();
        var neighbour = world.People.First(p => p.Id != hero.Id && p.Region == hero.Region
            && p.IsAlive && p.IsAdultAt(world.Day, world.DaysPerYear) && p.Post == CharacterPost.Drifter
            && p.Follows < 0 && p.TravelTo < 0 && p.HeldBy < 0 && p.Army < 0 && !world.IsOfficer(p) && !world.IsJailed(p));
        var host = new SavedHostStop(hero.Id, neighbour.Id, hero.Region, world.Day, 1, 2, 2, "tavern");
        var extras = new CampaignSaveExtras(["광장  Square"], []) { HostStop = host };
        var step = new SavedLocalStep(hero.Id, hero.Region, world.Tick, scene,
            scene == SavedLocalScene.Field ? 0UL : ulong.MaxValue, 133 * 16 + 11, 71 * 16 + 7,
            scene == SavedLocalScene.Room ? world.TownPlanOf(hero.Region).Lots[0].Id : -1, FromField: fromField,
            OutdoorTurn: fromField ? -900 : 315, RoomTurn: scene == SavedLocalScene.Room ? -1800 : 0);
        var before = new StateHasher();
        world.WriteHash(before);
        byte[] legacy = CampaignSaveFile.Write(header, extras, world);
        var old = CampaignSaveFile.Restore(Content.Value, legacy);
        Assert.Equal(42, old.Header.Version);
        Assert.Null(old.Extras.LocalStep);
        Assert.Equal(legacy, CampaignSaveFile.Write(old.Header, old.Extras, old.World));

        byte[] bytes = CampaignSaveFile.Write(header, extras with { LocalStep = step }, world);
        var loaded = CampaignSaveFile.Restore(Content.Value, bytes);
        Assert.Equal(55, loaded.Header.Version);
        Assert.Equal(step, loaded.Extras.LocalStep);
        Assert.Equal(host, loaded.Extras.HostStop);
        Assert.Empty(loaded.World.Heroes);
        var after = new StateHasher();
        loaded.World.WriteHash(after);
        Assert.Equal(before.Finish(), after.Finish());
        Assert.Equal(bytes, CampaignSaveFile.Write(loaded.Header, loaded.Extras, loaded.World));
        Assert.Equal(legacy, CampaignSaveFile.Write(loaded.Header, loaded.Extras with { LocalStep = null }, loaded.World));
        Assert.False((step with { Hero = neighbour.Id }).Fits(world, neighbour.Id));
        world.Advance([]);
        Assert.False((step with { Tick = world.Tick }).Fits(world, hero.Id));
    }

    [Fact]
    public void StaleOrDamagedFeetLeaveTheOriginalSaveIntact()
    {
        var (world, header, hero) = Opening();
        var field = new SavedLocalStep(hero.Id, hero.Region, world.Tick, SavedLocalScene.Field, 0, 888, 999);
        var extras = new CampaignSaveExtras(["First walk"], []);
        byte[] plain = CampaignSaveFile.Write(header, extras, world);
        Assert.Equal(1, CampaignSaveFile.ReadHeader(plain).Version);
        byte[] bytes = CampaignSaveFile.Write(header, extras with { LocalStep = field }, world);
        var encoded = new SimWriter();
        field.Write(encoded);
        int offset = bytes.AsSpan().IndexOf(encoded.WrittenMemory.Span);
        Assert.True(offset >= 0);
        SavedLocalStep[] invalid =
        [
            field with { Hero = -1 }, field with { Tick = 1 }, field with { Region = world.RegionCount },
            field with { Scene = (SavedLocalScene)255 }, field with { Layout = 1 }, field with { Door = 0 },
            field with { FromField = true },
            field with { OutdoorTurn = 1800 }, field with { RoomTurn = 90 },
            field with { X16 = -1 }, field with { Y16 = 600 * 16 },
            field with { Scene = SavedLocalScene.Street, X16 = world.TownPlanOf(hero.Region).Width * 256 },
            field with { Scene = SavedLocalScene.Room }, field with { Scene = SavedLocalScene.Room, Door = 1, Y16 = int.MaxValue },
        ];
        foreach (var bad in invalid) Assert.False(bad.Fits(world, hero.Id));
        var stale = field with { Tick = 1 };
        Assert.Equal(plain, CampaignSaveFile.Write(header, extras with { LocalStep = stale }, world));

        // A bad scene still occupies the entire record before the world snapshot.
        var damaged = field with { Scene = (SavedLocalScene)255 };
        var patch = new SimWriter();
        damaged.Write(patch);
        patch.WrittenMemory.Span.CopyTo(bytes.AsSpan(offset));
        var loaded = CampaignSaveFile.Restore(Content.Value, bytes);
        Assert.Null(loaded.Extras.LocalStep);
        Assert.Equal(plain, CampaignSaveFile.Write(loaded.Header, loaded.Extras, loaded.World));
    }

    [Fact]
    public void OnlyAnIndependentAwakeHeroCanResumeAtThisPlaceAndTick()
    {
        var (world, header, hero) = Opening();
        world.Advance([new ClaimHeroCommand
        {
            Tick = 0, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id, Needs = true,
        }]);
        var step = new SavedLocalStep(hero.Id, hero.Region, world.Tick, SavedLocalScene.Street, 1, 888, 999);
        bool Fits() => step.Fits(world, hero.Id);
        Assert.True(Fits());
        byte[] bytes = CampaignSaveFile.Write(header, new CampaignSaveExtras([], []) { LocalStep = step }, world);
        Assert.Equal(step, CampaignSaveFile.Restore(Content.Value, bytes).Extras.LocalStep);
        Assert.False(step.Fits(world, -1));
        int away = world.LandRegions.First(region => region != hero.Region);
        Assert.False((step with { Region = away }).Fits(world, hero.Id));
        hero.TravelTo = away;
        Assert.False(Fits());
        hero.TravelTo = -1;
        hero.HeldBy = 0;
        Assert.False(Fits());
        hero.HeldBy = -1;
        var post = hero.Post;
        hero.Post = CharacterPost.Prisoner;
        Assert.False(Fits());
        hero.Post = post;
        var life = world.LifeOrNew(hero);
        life.JailedUntil = world.Tick + 1;
        Assert.False(Fits());
        life.JailedUntil = world.Tick;
        var day = world.DailyOf(hero.Id)!;
        day.SleepUntil = world.Tick + 1;
        Assert.False(Fits());
        day.SleepUntil = world.Tick;
        hero.Follows = world.People.First(p => p.Id != hero.Id).Id;
        Assert.False(Fits());
        hero.Follows = -1;
        var army = world.Armies[0];
        hero.Army = army.Id;
        Assert.False(Fits());
        hero.Army = -1;
        var soul = world.SoulOf(hero.Id)!;
        soul.Officer = army.Id;
        Assert.False(Fits());
        soul.Officer = -1;
        ((List<PendingBattle>)world.PendingBattles).Add(new(90, world.Armies[1].Id, army.Id, away, world.Tick));
        Assert.True(Fits());
        army.General = hero.Id;
        Assert.False(Fits());
    }
}
