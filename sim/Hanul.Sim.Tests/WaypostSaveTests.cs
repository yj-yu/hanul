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

    private static (CampaignWorld World, CampaignSaveHeader Header, SavedLocalStep Feet) Opening(string origin = "baeksugwan")
    {
        var header = new CampaignSaveHeader(CampaignSetup.BorderWarScenario.Value, "core:culture/hanmoe",
            "core:culture/cheonwon", 7, -1, -1, Content.Value.Version, "백수관", "", "", 0);
        var world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, header).WithHero(new HeroSetup
        {
            GivenName = "다온", FamilyName = "솔내", Abilities = [55, 50, 45, 55, 45],
            Culture = ContentId.Parse(header.Right), Origin = ContentId.Parse($"core:region/{origin}"),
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
    public void SearchAtTheSignWaitsForConsentAndNeverAssignsACompanionToAPersonalPin()
    {
        var (world, header, feet) = Opening("bukgwan");
        var hero = world.People[feet.Hero];
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        var offer = Assert.IsType<RallyOffer>(world.QuoteRally(hero));
        world.Advance([new ClaimHeroCommand
        {
            Tick = 0, PlayerId = player, Sequence = 0, CharacterId = hero.Id, Needs = true,
        }]);
        world.Advance([new ResolveRallyCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 1, Offer = offer, Won = false, Losses = 2,
        }]);
        var map = Assert.IsType<Explorer>(world.ExplorerOf(hero.Id));
        map.Regions[offer.To] = RegionKnowledge.Known;
        feet = feet with { Tick = world.Tick };
        header = header with { Tick = world.Tick };
        var lead = new SavedSignGuide(SavedGuideKind.Search, new SearchNeighbour(10, 1).Key);
        var pin = new SavedWaypost(offer.To);
        var invited = pin with { Guide = lead };
        ulong before = WorldHash(world);
        byte[] Save(SavedWaypost? post) => CampaignSaveFile.Write(header,
            new CampaignSaveExtras([], []) { LocalStep = feet with { Waypost = post } }, world);
        byte[] plain = Save(pin);
        var original = CampaignSaveFile.Restore(Content.Value, plain);
        Assert.Equal(58, original.Header.Version);
        Assert.Equal(pin, original.Extras.LocalStep?.Waypost);
        foreach (bool atlas in new[] { false, true })
        foreach (bool landed in new[] { false, true })
        foreach (var foot in new (int X16, int Y16)?[] { null, (542 * 16 + 7, 349 * 16 + 11) })
        {
            var post = pin with { Guide = lead with { OnAtlas = atlas, Landed = landed, SearchFoot = foot } };
            var bytes = Save(post);
            Assert.Equal(plain.Length + (foot == null ? 5 : 9), bytes.Length);
            var saved = CampaignSaveFile.Restore(Content.Value, bytes);
            Assert.Equal(61, saved.Header.Version);
            Assert.Equal(feet with { Waypost = post }, saved.Extras.LocalStep);
            Assert.Null(saved.Extras.RoadPlan);
            Assert.Null(saved.Extras.SearchWatch);
            Assert.Equal(-1, saved.World.People[hero.Id].TravelTo);
            Assert.Equal(before, WorldHash(saved.World));
            Assert.Equal(bytes, CampaignSaveFile.Write(saved.Header, saved.Extras, saved.World));
            Assert.Equal(plain, CampaignSaveFile.Write(saved.Header,
                saved.Extras with { LocalStep = feet with { Waypost = pin } }, saved.World));
        }
        // Bad feet do not turn an invitation into an ordinary paid exit.
        Assert.Equal(Save(invited), Save(pin with { Guide = lead with { SearchFoot = (-1, 100) } }));
        Assert.Equal(Save(invited), Save(pin with { Guide = lead with { SearchFoot = (10, 600 * 16) } }));
        var bare = Save(null);
        var placed = invited with { Guide = lead with { SearchFoot = (7333, 5888) } };
        Assert.Equal(bare, Save(placed with { Region = hero.Region }));
        Assert.Equal(bare, Save(placed with { Returning = true }));
        Assert.Equal(bare, Save(invited with { Returning = true }));
        Assert.Equal(bare, Save(pin with { Guide = lead with { Person = hero.Id } }));
        Assert.Equal(bare, Save(pin with { Guide = lead with { Person = -2 } }));
        Assert.Equal(before, WorldHash(world));
        world.Ways[offer.Way].Remains = 0;
        Assert.Equal(feet, (feet with { Waypost = invited }).Resolve(world, hero.Id));
        var atlasPost = pin with { Guide = lead with { OnAtlas = true } };
        Assert.Null((feet with { Waypost = atlasPost }).Resolve(world, hero.Id));
    }

    [Fact]
    public void ASearchRideKeepsItsBearerOnlyOnTheAcceptedLegWithoutCreatingAHalt()
    {
        var (world, header, feet) = Opening("bukgwan");
        var hero = world.People[feet.Hero];
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        var offer = Assert.IsType<RallyOffer>(world.QuoteRally(hero));
        world.Advance([new ClaimHeroCommand
        {
            Tick = 0, PlayerId = player, Sequence = 0, CharacterId = hero.Id, Needs = true,
        }]);
        world.Advance([new ResolveRallyCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 1, Offer = offer, Won = false, Losses = 2,
        }]);
        Assert.IsType<Explorer>(world.ExplorerOf(hero.Id)).Regions[offer.To] = RegionKnowledge.Known;
        world.Ways[offer.Way].Camp = 0;
        var party = new SavedSearchLeg(hero.Id, offer.Way, world.Tick, new SearchNeighbour(10, 1).Key);
        byte[] Save(SavedSearchLeg? leg, SavedRoadFooting? stop = null) => CampaignSaveFile.Write(
            header with { Tick = world.Tick }, new CampaignSaveExtras([], []) { SearchLeg = leg, RoadFooting = stop }, world);
        Assert.Equal(Save(null), Save(party));
        world.Advance([new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = 2, Region = offer.To }]);
        Assert.Equal(offer.To, hero.TravelTo);
        var before = WorldHash(world);
        var plain = Save(null);
        Assert.Equal(plain, Save(party with { Departure = party.Departure + 1 }));
        Assert.Equal(plain, Save(party with { Way = -1 }));
        Assert.Equal(plain, Save(party with { Searcher = hero.Id }));
        Assert.Equal(plain, Save(party with { Searcher = -2 }));
        foreach (var leg in new[] { party, party with { AtSite = true } })
        {
            byte[] bytes = Save(leg);
            var saved = CampaignSaveFile.Restore(Content.Value, bytes);
            Assert.Equal(61, saved.Header.Version);
            Assert.Equal(leg, saved.Extras.SearchLeg);
            Assert.Null(saved.Extras.LocalStep);
            Assert.Null(saved.Extras.RoadFooting);
            Assert.Null(saved.Extras.SearchWatch);
            Assert.Null(saved.World.RoadHaltStamp(saved.World.People[hero.Id]));
            Assert.Equal(before, WorldHash(saved.World));
            Assert.Equal(bytes, CampaignSaveFile.Write(saved.Header, saved.Extras, saved.World));

            var encoded = new SimWriter();
            leg.Write(encoded);
            int at = bytes.AsSpan().IndexOf(encoded.WrittenMemory.Span);
            Assert.True(at >= 0);
            var stale = new SimWriter();
            (leg with { Departure = leg.Departure + 1 }).Write(stale);
            stale.WrittenMemory.Span.CopyTo(bytes.AsSpan(at));
            var read = CampaignSaveFile.Restore(Content.Value, bytes);
            Assert.Null(read.Extras.SearchLeg);
            Assert.Equal(before, WorldHash(read.World));
            Assert.Equal(plain, CampaignSaveFile.Write(read.Header, read.Extras, read.World));
        }
        // Local walking starts while the campaign is paused. A save must
        // not step the world or mistake the rider's paid distance for the
        // position of the wreck.
        var (start, distance) = world.PendingHaltStamp(hero)!.Value;
        var offRoad = new SavedRoadFooting(hero.Id, party.Way, start, distance, 580 * 16, 361 * 16,
            SavedRoadFooting.NoGather, party.Searcher, 0, 0) { PendingHalt = true };
        Assert.Equal(plain, Save(null, offRoad with { Walked = distance + 1 }));
        Assert.Equal(plain, Save(null, offRoad with { ReturnAfterWork = world.Tick + 1 }));
        Assert.Equal(plain, Save(null, offRoad with { Gather = -1 }));
        foreach (var presence in new[] { offRoad, offRoad with { Searcher = -1 } })
        {
            SavedSearchLeg? lamp = presence.Searcher == -1 ? null : party with { AtSite = true };
            var haltedBytes = Save(lamp, presence);
            var restored = CampaignSaveFile.Restore(Content.Value, haltedBytes);
            Assert.Equal(61, restored.Header.Version);
            Assert.Equal(presence, restored.Extras.RoadFooting);
            Assert.Equal(lamp, restored.Extras.SearchLeg);
            Assert.Equal(before, WorldHash(restored.World));
            Assert.Equal(haltedBytes, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
            restored.World.Advance([new HaltOnWayCommand { Tick = restored.World.Tick, PlayerId = player, Sequence = 3 }]);
            Assert.False(presence.Fits(restored.World, hero.Id));
            Assert.True((presence with { PendingHalt = false }).Fits(restored.World, hero.Id));
        }
        world.Advance([new HaltOnWayCommand { Tick = world.Tick, PlayerId = player, Sequence = 3 }]);
        var (departure, walked) = world.RoadHaltStamp(hero)!.Value;
        var halt = new SavedRoadFooting(hero.Id, party.Way, departure, walked, 300, 350,
            SavedRoadFooting.NoGather, party.Searcher, 0, 0);
        Assert.Equal(Save(null, halt), Save(party, halt));
        var paused = CampaignSaveFile.Restore(Content.Value, Save(party, halt));
        Assert.Equal(halt, paused.Extras.RoadFooting);
        Assert.Null(paused.Extras.SearchLeg);
        var waiting = party with { AtSite = true };
        var waitingBytes = Save(waiting, halt);
        var atWreck = CampaignSaveFile.Restore(Content.Value, waitingBytes);
        Assert.Equal(halt, atWreck.Extras.RoadFooting);
        Assert.Equal(waiting, atWreck.Extras.SearchLeg);
        Assert.Equal(waitingBytes, CampaignSaveFile.Write(atWreck.Header, atWreck.Extras, atWreck.World));
        world.Advance([new HaltOnWayCommand { Tick = world.Tick, PlayerId = player, Sequence = 4, Halt = false }]);
        Assert.Equal(Save(party), Save(party, halt));
        Assert.Equal(party, CampaignSaveFile.Restore(Content.Value, Save(party, halt)).Extras.SearchLeg);
        world.Ways[offer.Way].Remains = 0;
        Assert.Equal(Save(null), Save(party));
    }

    [Fact]
    public void AnAcceptedTipDoesNotCountAsARideAndAStaleSpeakerCannotSurviveARead()
    {
        var (world, header, feet) = Opening();
        world.Advance([new ClaimHeroCommand
        {
            Tick = 0, PlayerId = CampaignWorld.HeroPlayerId(feet.Hero), Sequence = 0, CharacterId = feet.Hero, Needs = true,
        }]);
        int to = Region(world, "dolgol");
        var map = Assert.IsType<Explorer>(world.ExplorerOf(feet.Hero));
        map.Regions[to] = RegionKnowledge.Known;
        header = header with { Tick = world.Tick };
        feet = feet with { Tick = world.Tick };
        int speaker = world.People.First(p => p.IsAlive && p.Id != feet.Hero).Id;
        var report = new SavedStreetNews(0, feet.Hero, speaker, RumorKind.Wealth, to, -1, world.RegionIncome(to), -1);
        var extras = new CampaignSaveExtras([], []) { StreetNews = report };
        foreach (var lead in new[]
        {
            new SavedSignGuide(SavedGuideKind.Market), new SavedSignGuide(SavedGuideKind.News, speaker),
            new SavedSignGuide(SavedGuideKind.MarketTip, speaker, Landed: true),
            new SavedSignGuide(SavedGuideKind.InnTip, OnAtlas: true),
        })
        {
            var step = feet with { Waypost = new(to) { Guide = lead } };
            byte[] bytes = CampaignSaveFile.Write(header, extras with { LocalStep = step }, world);
            var saved = CampaignSaveFile.Restore(Content.Value, bytes);
            Assert.Equal(61, saved.Header.Version);
            Assert.Equal(step, saved.Extras.LocalStep);
            Assert.Null(saved.Extras.MarketLeg);
            Assert.Null(saved.Extras.NewsLeg);
            if (lead.Kind is SavedGuideKind.MarketTip or SavedGuideKind.InnTip)
            {
                var alone = CampaignSaveFile.Write(header, new CampaignSaveExtras([], []) { LocalStep = step }, world);
                Assert.Equal(step, CampaignSaveFile.Restore(Content.Value, alone).Extras.LocalStep);
                var bad = step with { Waypost = new(to) { Guide = lead with { Person = -2, OnAtlas = false } } };
                Assert.Equal(feet, bad.Resolve(world, feet.Hero, null));
            }
            var noBearer = step with { Waypost = new(to) { Guide = lead with { SearchFoot = (7333, 5888) } } };
            Assert.Equal(bytes, CampaignSaveFile.Write(header, extras with { LocalStep = noBearer }, world));
            Assert.Equal(report, saved.Extras.StreetNews);
            Assert.Equal(bytes, CampaignSaveFile.Write(saved.Header, saved.Extras, saved.World));
            if (lead.Kind != SavedGuideKind.News) continue;
            var lost = CampaignSaveFile.Write(header, new CampaignSaveExtras([], []) { LocalStep = step }, world);
            Assert.Equal(feet, CampaignSaveFile.Restore(Content.Value, lost).Extras.LocalStep);

            // Substitute another valid character after writing. Read through
            // the record and snapshot, then drop just the mismatched lead.
            var encoded = new SimWriter();
            step.Write(encoded, includeGuide: true);
            int at = bytes.AsSpan().IndexOf(encoded.WrittenMemory.Span);
            Assert.True(at >= 0);
            var other = world.People.First(p => p.IsAlive && p.Id != feet.Hero && p.Id != speaker);
            var wrong = new SimWriter();
            (lead with { Person = other.Id }).Write(wrong);
            wrong.WrittenMemory.Span.CopyTo(bytes.AsSpan(at + encoded.WrittenMemory.Length - wrong.WrittenMemory.Length));
            var read = CampaignSaveFile.Restore(Content.Value, bytes);
            Assert.Equal(feet, read.Extras.LocalStep);
            Assert.Equal(report, read.Extras.StreetNews);
            Assert.Equal(WorldHash(world), WorldHash(read.World));
        }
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
