using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class EscortPostSaveTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    private static (CampaignWorld World, CampaignSaveHeader Header, SavedLocalStep Feet, SavedEscortPost Post) Opening()
    {
        var header = new CampaignSaveHeader(CampaignSetup.BorderWarScenario.Value, "core:culture/hanmoe",
            "core:culture/cheonwon", 7, -1, -1, Content.Value.Version, "수레 호위", "", "", 0);
        var world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header).WithHero(new HeroSetup
        {
            GivenName = "다온", FamilyName = "솔내", Abilities = [55, 50, 45, 55, 45],
            Culture = ContentId.Parse(header.Right), Origin = ContentId.Parse("core:region/bukgwan"),
        }));
        var hero = world.People[world.CreatedHero];
        var offer = Assert.IsType<RallyOffer>(world.QuoteRally(hero));
        var feet = new SavedLocalStep(hero.Id, hero.Region, 0, SavedLocalScene.Field, 0, 7781, 5669, OutdoorTurn: -712);
        var post = new SavedEscortPost(offer, true, feet.X16, feet.Y16, feet.X16 - 76 * 16, feet.Y16,
            feet.X16 - 102 * 16, feet.Y16, feet.X16 - 175 * 16, feet.Y16, 102 * 16,
            Enumerable.Range(0, 40).Select(i => (feet.X16 - i * 112, feet.Y16)).ToArray());
        return (world, header with { HeroId = hero.Id }, feet, post);
    }

    private static ulong Hash(CampaignWorld world)
    {
        var state = new StateHasher();
        world.WriteHash(state);
        return state.Finish();
    }

    [Fact]
    public void LegacyLocalRecordsKeepTheirExactBytes()
    {
        // Fixed samples from the v55 and v58 layout, independent of the current writer.
        const string prefix = "07000000" + "09000000" + "0D000000" + "01" + "0000000000000000"
            + "34120000" + "57130000" + "FFFFFFFF";
        var feet = new SavedLocalStep(7, 9, 13, SavedLocalScene.Field, 0, 0x1234, 0x1357, OutdoorTurn: -123);
        foreach (var (post, data) in new[] { (false, prefix + "0285FFFFFF"), (true, prefix + "1A85FFFFFF08000000FFFFFFFF") })
        {
            var bytes = Convert.FromHexString(data);
            var reader = new SimReader(bytes);
            var loaded = SavedLocalStep.Read(reader, allowWaypost: post);
            Assert.True(reader.EndOfData);
            Assert.Equal(post ? feet with { Waypost = new(8, Returning: true) } : feet, loaded);
            var writer = new SimWriter();
            loaded.Write(writer);
            Assert.Equal(bytes, writer.ToArray());
        }
    }

    [Fact]
    public void ReadyOrHaltedColumnRoundTripsWithoutDispatchOrChangingOlderSaves()
    {
        var (world, header, feet, post) = Opening();
        ulong before = Hash(world);
        var extras = new CampaignSaveExtras([], [], AnnalsRunId: Guid.Parse("123cafe0-bcad-11ef-8c01-0242ac120002"));
        byte[] Save(SavedLocalStep? step) => CampaignSaveFile.Write(header, extras with { LocalStep = step }, world);
        var signed = feet with { Waypost = new(post.Offer.To) };
        foreach (var (version, bytes) in new[] { (3, Save(null)), (55, Save(feet)), (58, Save(signed)) })
        {
            var old = CampaignSaveFile.Restore(Content.Value, bytes);
            Assert.Equal(version, old.Header.Version);
            Assert.Equal(bytes, CampaignSaveFile.Write(old.Header, old.Extras, old.World));
        }
        // Mid-walk stops with the file. During a detour the player may be far from its head.
        foreach (var (step, expected) in new[] { (feet, post), (feet, post with { Ready = false, Trail = [] }),
                     (feet with { X16 = 811 }, post with { Ready = false }),
                     (feet, post with { Ready = false, OnAtlas = true, Travel16 = 133 }) })
        {
            byte[] bytes = Save(step with { Escort = expected });
            var saved = CampaignSaveFile.Restore(Content.Value, bytes);
            Assert.Equal(59, saved.Header.Version);
            var loaded = Assert.IsType<SavedLocalStep>(saved.Extras.LocalStep);
            var escort = Assert.IsType<SavedEscortPost>(loaded.Escort);
            Assert.Equal(step, loaded with { Escort = null });
            Assert.Equal(expected.Trail, escort.Trail);
            Assert.Equal(expected, escort with { Trail = expected.Trail });
            Assert.Null(saved.World.RallyAt(feet.Region));
            Assert.Empty(saved.World.Heroes);
            Assert.Equal(before, Hash(saved.World));
            Assert.Equal(bytes, CampaignSaveFile.Write(saved.Header, saved.Extras, saved.World));
            Assert.Equal(Save(step), CampaignSaveFile.Write(saved.Header, saved.Extras with { LocalStep = step }, saved.World));
        }
        Assert.Equal(before, Hash(world));
    }

    [Fact]
    public void StaleOffersConflictsAndBadCoordinatesLoseOnlyTheEscort()
    {
        var (world, header, feet, post) = Opening();
        var offer = post.Offer;
        foreach (var invalid in new[]
        {
            post with { Offer = offer with { Hero = -1 } }, post with { Offer = offer with { Town = offer.To } },
            post with { Offer = offer with { To = offer.Town } }, post with { Offer = offer with { Way = -1 } },
            post with { Offer = offer with { Day = offer.Day + 1 } }, post with { Offer = offer with { Guards = offer.Guards - 1 } },
            post with { HeadX16 = feet.X16 + 1 }, post with { Ready = false, HeadY16 = -1 },
            post with { CartX16 = 960 * 16 }, post with { FlagY16 = 600 * 16 },
            post with { JoinX16 = -1 }, post with { Travel16 = -1 }, post with { Travel16 = 1633 },
            post with { OnAtlas = true },
            post with { Trail = [(0, int.MaxValue)] }, post with { Trail = [.. post.Trail, (1, 2)] },
        }) Assert.Equal(feet, (feet with { Escort = invalid }).Resolve(world, feet.Hero));
        var selected = feet with { Escort = post };
        var plan = new CampaignRoadPlan(feet.Hero, feet.Region, [offer.To], null);
        Assert.Equal(feet, selected.Resolve(world, feet.Hero, plan));
        var signed = feet with { Waypost = new(offer.To) };
        Assert.Equal(signed, (signed with { Escort = post }).Resolve(world, feet.Hero));
        var room = feet with { Scene = SavedLocalScene.Room, Door = 0 };
        Assert.Equal(room, (room with { Escort = post }).Resolve(world, feet.Hero));

        // Damage the trail after validation. The crew count and the world that follow it must still line up.
        byte[] Save(SavedLocalStep step) => CampaignSaveFile.Write(header, new CampaignSaveExtras([], []) { LocalStep = step }, world);
        var broken = selected with { Escort = post with { Trail = [.. post.Trail.SkipLast(1), (-1, 0)] } };
        Assert.Equal(Save(feet), Save(broken));
        var bytes = Save(selected);
        var encoded = new SimWriter();
        selected.Write(encoded);
        int offset = bytes.AsSpan().IndexOf(encoded.WrittenMemory.Span);
        Assert.True(offset >= 0);
        Assert.Throws<InvalidDataException>(() => SavedLocalStep.Read(new SimReader(encoded.WrittenMemory), allowWaypost: true));
        encoded.Reset();
        broken.Write(encoded);
        encoded.WrittenMemory.Span.CopyTo(bytes.AsSpan(offset));
        var restored = CampaignSaveFile.Restore(Content.Value, bytes);
        Assert.Equal(feet, restored.Extras.LocalStep);
        Assert.Equal(Save(feet), CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
        encoded.Reset();
        (post with { Trail = [.. post.Trail, (1, 2)] }).Write(encoded);
        Assert.Throws<InvalidDataException>(() => SavedEscortPost.Read(new SimReader(encoded.WrittenMemory), ready: true));
        world.Regions[offer.Town].Recruits = 0;
        Assert.Equal(feet, selected.Resolve(world, feet.Hero));
    }
}
