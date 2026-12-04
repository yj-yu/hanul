using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignRidbruckWitnessTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Mirzavan = ContentId.Parse("core:region/mirzavan");
    private static readonly ContentId Ridbruck = ContentId.Parse("core:region/ridbruck");
    private static readonly ContentId Loengard = ContentId.Parse("core:region/loengard");
    private static readonly ContentId Nurdos = ContentId.Parse("core:region/nurdos");

    [Theory]
    [InlineData(0, "01_after_riders", 1)]
    [InlineData(1, "01_after_truce", 0)]
    [InlineData(2, "01_after_copies", 1)]
    public void AnUnaffiliatedTravellerHearsTheActualCourtOutcomeThenCrossesTheBridge(int courtAnswer, string conversation, int answer)
    {
        ContentDatabase content = Content.Value;
        CampaignSetup board = CampaignSetup.FromScenario(content, CampaignSetup.DefaultScenario, 157);
        ContentId karamsar = ContentId.Parse("core:culture/karamsar");
        ContentId eldmark = ContentId.Parse("core:culture/eldmark");
        FactionSetup shah = board.Factions.Single(f => f.Culture == karamsar && !f.Minor);
        FactionSetup west = board.Factions.Single(f => f.Culture == eldmark && !f.Minor);
        var setup = new CampaignSetup(content, board.Seed, [shah, west], [],
            board.Regions.Where(region => region.Id == Mirzavan || region.Id == Ridbruck || region.Id == Loengard || region.Id == Nurdos).ToArray(),
            calendar: board.Calendar, drifters: 3) { Wars = "neighbours" };
        CampaignWorld world = CampaignWorld.Create(setup);
        int bridge = world.RegionIndexOf(Ridbruck);
        int east = world.RegionIndexOf(Mirzavan);
        Character hero = world.People.First(person => person.Post == CharacterPost.Drifter && person.IsAdultAt(world.Day, world.DaysPerYear));
        hero.Region = bridge;
        int id = hero.Id;
        int player = CampaignWorld.HeroPlayerId(id);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = id }]);
        Assert.Equal(-1, world.ServiceOf(hero));

        Through(world, 40);
        ContentId invitation = ContentId.Parse("core:saga/hf1_nurdal");
        int hearing = Entry(world, -1, invitation);
        Assert.True(hearing >= 0);
        world.Factions[0].Silver = 140;
        Choose(world, 0, hearing, courtAnswer);
        Through(world, 57);
        ContentId source = Beat(conversation);
        Assert.Equal(-1, Entry(world, id, source));

        var writer = new SimWriter();
        world.Save(writer);
        world = CampaignWorld.Create(setup);
        world.Load(new SimReader(writer.WrittenMemory));
        hero = world.CharacterById(id)!;
        Through(world, 58);
        Assert.True(Entry(world, id, source) >= 0);
        Assert.Single(new[] { "01_after_riders", "01_after_truce", "01_after_copies" },
            opening => Entry(world, id, Beat(opening)) >= 0);
        int route = Entry(world, id, Beat("02_outbound"));
        Assert.True(route >= 0);
        SagaVisit notice = Assert.Single(world.PromisedSagaVisits(id), visit => visit.SourceEntry == route);
        Assert.Equal(bridge, notice.FromRegion);
        Assert.Equal(east, notice.Region);
        ContentId decision = Beat("03_arrive");
        Assert.Equal(-1, Entry(world, id, decision));

        Through(world, notice.EarliestDay - 1);
        if (courtAnswer == 2)
        {
            CampaignTestTravel.RideTo(world, hero, world.RegionIndexOf(Nurdos));
            CampaignTestTravel.RideTo(world, hero, east);
            Through(world, world.Day);
            Assert.Equal(-1, Entry(world, id, decision));
            CampaignTestTravel.RideTo(world, hero, bridge);
        }

        CampaignTestTravel.RideTo(world, hero, east);
        Through(world, world.Day);
        Assert.Equal(-1, world.ServiceOf(hero));
        int question = Entry(world, id, decision);
        Assert.True(question >= 0);
        hero.Silver = 15;
        world.Advance([new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = question, Option = 0 }]);
        Assert.True(world.SagaWaits(question));
        hero.Silver = 16;
        Choose(world, player, question, answer);
        Assert.Equal(answer == 0 ? 0 : 16, hero.Silver);

        SagaVisit next = Assert.Single(world.PromisedSagaVisits(id), visit => visit.SourceEntry == question);
        int destination = answer == 0 ? east : bridge;
        Assert.Equal(destination, next.Region);
        if (hero.Region != destination)
        {
            CampaignTestTravel.RideTo(world, hero, destination);
        }

        ContentId result = Beat(answer == 0 ? "04_at_the_scales" : "04_at_the_bridge");
        Through(world, next.EarliestDay - 1);
        Assert.Equal(-1, Entry(world, id, result));
        Through(world, next.EarliestDay);
        Assert.True(Entry(world, id, result) >= 0);
        AgeRecord age = WorldLegacy.Record(world, "river-witness", CampaignSetup.DefaultScenario.Value, id,
            AgeEnding.LaidDown, new PlainLegacyNames(content));
        Assert.Equal(result, Assert.Single(age.Decisions, record => record.Beat == decision).EchoBeat);
        var history = new WorldLegacy(new[] { age });
        CampaignWorld later = CampaignWorld.Create(setup.WithLegacy(WorldLegacy.FromBytes(history.ToBytes())));
        AgeSite memorial = Assert.Single(later.AgeSites, marker => marker.Kind == AgeSiteKind.Memorial && marker.Outcome == result);
        Assert.Equal(destination, later.Sites[memorial.Site].Region);
    }

    private static ContentId Beat(string name) => ContentId.Parse("core:saga/zzz_zzz_zzz_ridbruck_" + name);

    private static int Entry(CampaignWorld world, int hero, ContentId name)
    {
        int beat = world.BeatIndex(name);
        return Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(index =>
            world.SagaLog[index].Hero == hero && world.SagaLog[index].Beat == beat, -1);
    }

    private static void Choose(CampaignWorld world, int player, int entry, int option)
    {
        world.Advance([new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = entry, Option = option }]);
        Assert.Equal(option, world.SagaChosen(entry));
    }

    private static void Through(CampaignWorld world, int day)
    {
        while (world.Day <= day)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }
}
