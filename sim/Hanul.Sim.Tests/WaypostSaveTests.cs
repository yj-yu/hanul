using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class WaypostSaveTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    private static (CampaignWorld World, CampaignSaveHeader Header, SavedLocalStep Feet) Opening()
    {
        var header = new CampaignSaveHeader(CampaignSetup.BorderWarScenario.Value, "core:culture/hanmoe",
            "core:culture/cheonwon", 7, -1, -1, Content.Value.Version, "백수관", "", "", 0);
        var world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header).WithHero(new HeroSetup
        {
            GivenName = "다온", FamilyName = "솔내", Abilities = [55, 50, 45, 55, 45],
            Culture = ContentId.Parse(header.Right), Origin = ContentId.Parse("core:region/baeksugwan"),
        }));
        var hero = world.People[world.CreatedHero];
        var feet = new SavedLocalStep(hero.Id, hero.Region, world.Tick, SavedLocalScene.Field, 0,
            485 * 16 + 3, 354 * 16 + 9, OutdoorTurn: -721);
        return (world, header with { HeroId = hero.Id }, feet);
    }

    private static int Region(CampaignWorld world, string name) => world.RegionIndexOf(ContentId.Parse($"core:region/{name}"));

    private static ulong WorldHash(CampaignWorld world)
    {
        var hash = new StateHasher();
        world.WriteHash(hash);
        return hash.Finish();
    }

    [Fact]
    public void OpeningWalkKeepsTheSignAndBypassWithoutStartingAJourney()
    {
        var (world, header, feet) = Opening();
        int via = Region(world, "dolgol"), pass = Region(world, "baramjae");
        var hero = world.People[feet.Hero];
        Assert.Equal("seasonal_crossing", world.TravelObstacle(hero, pass));
        Assert.True(world.CanMarkCrossingBypass(hero, via, pass));
        ulong before = WorldHash(world);
        var extras = new CampaignSaveExtras([], []) { LocalStep = feet };
        byte[] legacy = CampaignSaveFile.Write(header, extras, world);
        var old = CampaignSaveFile.Restore(Content.Value, legacy);
        Assert.Equal(55, old.Header.Version);
        Assert.Equal(feet, old.Extras.LocalStep);

        // A closed ice road still has a sign on this bank. On the bypass,
        // Dolgol is the sign to follow and Baramjae remains the original goal.
        SavedWaypost[] walks = [new(via), new(via, Returning: true), new(pass), new(via, pass)];
        foreach (var post in walks)
        {
            var step = feet with { Waypost = post };
            byte[] bytes = CampaignSaveFile.Write(header, extras with { LocalStep = step }, world);
            var saved = CampaignSaveFile.Restore(Content.Value, bytes);
            Assert.Equal(58, saved.Header.Version);
            Assert.Equal(step, saved.Extras.LocalStep);
            Assert.Null(saved.Extras.RoadPlan);
            Assert.Empty(saved.World.Heroes);
            Assert.Equal(-1, saved.World.People[feet.Hero].TravelTo);
            Assert.Equal(before, WorldHash(saved.World));
            Assert.Equal(bytes, CampaignSaveFile.Write(saved.Header, saved.Extras, saved.World));
            Assert.Equal(legacy, CampaignSaveFile.Write(saved.Header, saved.Extras with { LocalStep = feet }, saved.World));
        }
        Assert.Equal(before, WorldHash(world));
    }

    [Fact]
    public void StaleWaypostIsRemovedOnWriteAndReadWithoutLosingTheFeet()
    {
        var (world, header, feet) = Opening();
        int via = Region(world, "dolgol"), pass = Region(world, "baramjae");
        int far = world.LandRegions.First(r => r != feet.Region && !world.TravelLinksOf(feet.Region).Contains(r));
        SavedWaypost[] invalid =
        [
            new(-1), new(world.RegionCount), new(feet.Region), new(far),
            new(via, -2), new(via, world.RegionCount), new(Region(world, "bukgwan"), pass), new(via, pass, true),
        ];
        foreach (var post in invalid)
        {
            var step = feet with { Waypost = post };
            Assert.True(step.Fits(world, header.HeroId));
            Assert.Equal(feet, step.Resolve(world, header.HeroId));
        }

        var signed = feet with { Waypost = new(via) };
        Assert.Null((signed with { Tick = world.Tick + 1 }).Resolve(world, header.HeroId));
        var street = feet with { Scene = SavedLocalScene.Street, Layout = 19, X16 = 888, Y16 = 999 };
        Assert.Equal(street, (street with { Waypost = new(via) }).Resolve(world, header.HeroId));

        var extras = new CampaignSaveExtras([], []) { LocalStep = feet };
        byte[] legacy = CampaignSaveFile.Write(header, extras, world);
        var stale = feet with { Waypost = new(far) };
        Assert.Equal(legacy, CampaignSaveFile.Write(header, extras with { LocalStep = stale }, world));

        // Overwrite a real v58 record after the writer has validated it. The
        // two following counts and the snapshot must still be read in place.
        byte[] bytes = CampaignSaveFile.Write(header, extras with { LocalStep = signed }, world);
        var encoded = new SimWriter();
        signed.Write(encoded);
        Assert.Throws<InvalidDataException>(() => SavedLocalStep.Read(new SimReader(encoded.WrittenMemory), allowWaypost: false));
        int offset = bytes.AsSpan().IndexOf(encoded.WrittenMemory.Span);
        Assert.True(offset >= 0);
        var patch = new SimWriter();
        stale.Write(patch);
        patch.WrittenMemory.Span.CopyTo(bytes.AsSpan(offset));
        var restored = CampaignSaveFile.Restore(Content.Value, bytes);
        Assert.Equal(58, restored.Header.Version);
        Assert.Equal(feet, restored.Extras.LocalStep);
        Assert.Equal(legacy, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
    }

    [Fact]
    public void UnknownCrossingStillHasAPostAndAPinnedRouteKeepsPriority()
    {
        var (world, header, feet) = Opening();
        int via = Region(world, "dolgol"), pass = Region(world, "baramjae");
        world.Advance([new ClaimHeroCommand
        {
            Tick = 0, PlayerId = CampaignWorld.HeroPlayerId(feet.Hero), Sequence = 0, CharacterId = feet.Hero, Needs = true,
        }]);
        feet = feet with { Tick = world.Tick };
        header = header with { Tick = world.Tick };
        var map = Assert.IsType<Explorer>(world.ExplorerOf(feet.Hero));
        map.Regions[pass] = map.Regions[via] = RegionKnowledge.Unknown;
        var sign = feet with { Waypost = new(pass) };
        Assert.Equal(sign, sign.Resolve(world, feet.Hero));
        Assert.Equal(feet, (feet with { Waypost = new(via) }).Resolve(world, feet.Hero));

        map.Regions[via] = RegionKnowledge.Known;
        var plan = new CampaignRoadPlan(feet.Hero, feet.Region, [via], null);
        var extras = new CampaignSaveExtras([], [], plan) { LocalStep = sign };
        var saved = CampaignSaveFile.Restore(Content.Value, CampaignSaveFile.Write(header, extras, world));
        Assert.Equal(55, saved.Header.Version);
        Assert.Equal(feet, saved.Extras.LocalStep);
        Assert.Equal(via, Assert.Single(Assert.IsType<CampaignRoadPlan>(saved.Extras.RoadPlan).Stops));
    }
}
