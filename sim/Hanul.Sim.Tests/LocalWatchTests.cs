using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class LocalWatchTests
{
    [Fact]
    public void AResidentTakesTheOtherRoadOnceEvenWhenSavedBeforeTheDecision()
    {
        var content = ContentDatabase.LoadDirectory(RepoPaths.ContentRoot);
        var header = new CampaignSaveHeader("core:scenario/five_continents", "core:culture/hanmoe",
            "core:culture/cheonwon", 9133407439609915232UL, -1, -1, content.Version, "Watch", "", "", 0);
        var setup = CampaignSaveFile.SetupFor(content, header).WithHero(new HeroSetup
        {
            GivenName = "다온", FamilyName = "솔내", Abilities = [55, 50, 45, 55, 45],
            Culture = ContentId.Parse(header.Right), Origin = ContentId.Parse("core:region/asashima"),
        });
        var world = CampaignWorld.Create(setup);
        var hero = world.CharacterById(world.CreatedHero)!;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        int port = world.RegionIndexOf(ContentId.Parse("core:region/yukisaki"));
        var offer = Assert.IsType<RallyOffer>(world.QuoteRally(hero));
        var captain = world.LocalWatchCaptain(offer.Town, hero.Id);
        Assert.NotNull(captain);
        int before = world.Regions[offer.Town].Recruits;
        world.Advance([
            new ClaimHeroCommand { Tick = 0, PlayerId = player, Sequence = 0, CharacterId = hero.Id, Needs = true },
            new TravelCommand { Tick = 0, PlayerId = player, Sequence = 1, Region = port, MarketGuide = true },
        ]);
        Assert.Equal(port, hero.TravelTo);
        Assert.NotEqual(port, offer.To);
        while (world.Tick < 6 * CampaignWorld.TicksPerHour) world.Advance([]);
        Assert.Null(world.RallyAt(offer.Town));
        Assert.Equal(before, world.Regions[offer.Town].Recruits);

        CampaignWorld RoundTrip()
        {
            var bytes = CampaignSaveFile.Write(header with { Tick = world.Tick, HeroId = hero.Id }, new CampaignSaveExtras([], []), world);
            var restored = CampaignSaveFile.Restore(content, bytes);
            Assert.Equal(53, restored.Header.Version);
            Assert.Equal(bytes, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
            return restored.World;
        }

        var copy = RoundTrip();
        var refused = RoundTrip();
        refused.CharacterById(captain.Id)!.Stress = 80;
        refused.Advance([]);
        Assert.Null(refused.RallyAt(offer.Town));
        Assert.Equal(before, refused.Regions[offer.Town].Recruits);

        world.Advance([]);
        copy.Advance([]);
        var result = Assert.IsType<RallyReport>(world.RallyAt(offer.Town));
        Assert.True(result.Local && result.Won);
        Assert.Equal(captain.Id, result.Offer.Hero);
        Assert.Equal(offer.Way, result.Offer.Way);
        Assert.True(result.Losses > 0 && result.Grain > 0);
        Assert.Equal(before - result.Losses, world.Regions[offer.Town].Recruits);
        var a = new StateHasher();
        var b = new StateHasher();
        world.WriteHash(a);
        copy.WriteHash(b);
        Assert.Equal(a.Finish(), b.Finish());
        var settled = RoundTrip();
        settled.Advance([]);
        Assert.Equal(result, settled.RallyAt(offer.Town));
        Assert.Equal(before - result.Losses, settled.Regions[offer.Town].Recruits);

        var receipt = new SavedRiceHandoff(hero.Id, offer.Town, settled.Day, captain.Id, -1);
        Assert.True(receipt.Fits(settled, hero.Id));
        Assert.False((receipt with { Giver = -1 }).Fits(settled, hero.Id));
        Assert.False((receipt with { Receiver = captain.Id }).Fits(settled, hero.Id));
        Assert.False((receipt with { Day = settled.Day + 1 }).Fits(settled, hero.Id));
        Assert.False(receipt.Fits(refused, hero.Id));
        Assert.False(settled.WatchMealServed(result));
    }
}
