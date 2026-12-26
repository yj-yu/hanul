using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignNewsLegTests
{
    [Fact]
    public void AConfirmedRideCanBeSavedButTheReportAloneDoesNotStartGuidance()
    {
        var content = ContentDatabase.LoadDirectory(RepoPaths.ContentRoot);
        var setup = CampaignSetup.BorderWar(content, 711, ContentId.Parse("core:culture/hanmoe"),
            ContentId.Parse("core:culture/cheonwon"));
        var world = CampaignWorld.Create(setup);
        var hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter
            && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id }]);
        int from = hero.Region;
        int to = world.TravelLinksOf(from).First(r => world.TravelObstacle(hero, r) == null);
        world.Advance([new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Region = to }]);
        Assert.Equal(to, hero.TravelTo);

        var header = new CampaignSaveHeader(CampaignSetup.BorderWarScenario.ToString(), "core:culture/hanmoe", "core:culture/cheonwon",
            711, -1, hero.Id, content.Version, "A confirmed ride", "", "", world.Tick);
        int speaker = world.People.First(p => p.IsAlive && p.Id != hero.Id).Id;
        var report = new SavedStreetNews(world.Tick - 1, hero.Id, speaker, RumorKind.Wealth, to, -1, world.RegionIncome(to), -1);
        var heard = new CampaignSaveExtras([], []) { StreetNews = report };
        var leg = new SavedNewsLeg(from, to, -1);
        byte[] baseline = CampaignSaveFile.Write(header, heard, world);
        var plain = CampaignSaveFile.Restore(content, baseline);
        Assert.Equal(38, plain.Header.Version);
        Assert.Null(plain.Extras.NewsLeg);
        foreach (var wrong in new[] { leg with { Army = 99 }, leg with { To = from }, leg with { ArrivalTick = world.Tick } })
            Assert.Equal(baseline, CampaignSaveFile.Write(header, heard with { NewsLeg = wrong }, world));

        byte[] saved = CampaignSaveFile.Write(header, heard with { NewsLeg = leg }, world);
        var restored = CampaignSaveFile.Restore(content, saved);
        Assert.Equal(39, restored.Header.Version);
        Assert.Equal(leg, restored.Extras.NewsLeg);
        Assert.Equal(saved, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
    }
}
