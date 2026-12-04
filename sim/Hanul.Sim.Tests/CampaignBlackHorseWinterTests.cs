using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignBlackHorseWinterTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Sky = ContentId.Parse("core:region/sky_lake");
    private static readonly ContentId Barrow = ContentId.Parse("core:region/white_barrow");
    private static readonly ContentId Beacon = ContentId.Parse("core:region/fire_rock");
    private static readonly ContentId Vale = ContentId.Parse("core:region/black_vale");
    private static readonly ContentId Winter = ContentId.Parse("core:saga/bh1_winter");

    [Theory]
    [InlineData(0, "01_open_sacks", "02_sacks_at_the_beacon", "05_the_high_lamp")]
    [InlineData(1, "01_scattered_tents", "02_roofs_at_the_beacon", "05_the_barrow_step")]
    public void SendingOrKeepingWinterFoodChangesWhatTheTravelerFindsInSpring(
        int answer, string spring, string reception, string ending)
    {
        ContentDatabase content = Content.Value;
        CampaignSetup board = CampaignSetup.FromScenario(content, CampaignSetup.DefaultScenario, 557);
        ContentId jargai = ContentId.Parse("core:culture/jargai");
        FactionSetup camp = board.Factions.Single(faction => faction.Culture == jargai && !faction.Minor);
        var clan = new FactionSetup(jargai, new LocalizedText { Ko = "검은말부", En = "Black Horse" }, Vale, [Vale, Beacon]);
        var setup = new CampaignSetup(content, board.Seed,
            [camp with { Holds = [Sky, Barrow] }, clan], [],
            board.Regions.Where(region => region.Id == Sky || region.Id == Barrow || region.Id == Beacon || region.Id == Vale).ToArray(),
            calendar: board.Calendar, drifters: 5) { Wars = "none" };
        CampaignWorld world = CampaignWorld.Create(setup);
        int origin = world.RegionIndexOf(Barrow);
        int receivingTown = world.RegionIndexOf(Beacon);
        int blackVale = world.RegionIndexOf(Vale);
        Character hero = world.People.First(person => person.Post == CharacterPost.Drifter && person.IsAdultAt(world.Day, world.DaysPerYear));
        hero.Region = receivingTown;
        int id = hero.Id;
        int player = CampaignWorld.HeroPlayerId(id);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = id }]);
        Through(world, 70);
        Assert.Equal(-1, Entry(world, -1, Winter));
        world.Regions[receivingTown].Food = world.FoodCap(receivingTown);
        Through(world, 72);
        Assert.True(world.WorldBeatHappened(world.BeatIndex(Beat("00_frozen_stores"))));
        Assert.True(world.Regions[receivingTown].Food <= world.FoodCap(receivingTown) - 18);
        Through(world, 73);
        Assert.Equal("winter", world.CurrentSeason?.Id);
        int decision = Entry(world, -1, Winter);
        Assert.True(decision >= 0);
        SagaEntry winter = world.SagaLog[decision];
        Assert.Equal(origin, winter.Region);
        SagaOption dispatch = world.SagaBeats[winter.Beat].Options[0];
        world.Regions[origin].Food = 23;
        world.Regions[receivingTown].Food = 4;
        Assert.Equal("judgmentGrain", world.SagaChoiceObstacle(winter, dispatch));
        world.Regions[origin].Food = 24;
        int road = world.WayBetween(origin, receivingTown);
        world.Ways[road].Camp = 0;
        world.CityAt(origin)!.Peril = 0;
        world.CityAt(receivingTown)!.Peril = 0;
        world.SetStance(0, 1, Stance.Peace);
        int room = world.FoodCap(receivingTown);
        world.Regions[receivingTown].Food = room - 11;
        Assert.Equal("grainCapacity", world.SagaChoiceObstacle(winter, dispatch));
        world.Regions[receivingTown].Food = room - 12;
        world.SetStance(0, 1, Stance.War);
        Assert.Equal("grainRoute", world.SagaChoiceObstacle(winter, dispatch));
        world.SetStance(0, 1, Stance.Peace);
        world.Ways[road].Camp = 4;
        Assert.Equal("grainRoute", world.SagaChoiceObstacle(winter, dispatch));
        world.Ways[road].Camp = 0;
        Assert.Null(world.SagaChoiceObstacle(winter, dispatch));
        Choose(world, 0, decision, answer);
        Assert.Equal(answer == 0 ? 12 : 24, world.Regions[origin].Food);
        Assert.Equal(answer == 0 ? room : room - 12, world.Regions[receivingTown].Food);

        var saved = new SimWriter();
        world.Save(saved);
        world = CampaignWorld.Create(setup);
        world.Load(new SimReader(saved.WrittenMemory));
        hero = world.CharacterById(id)!;
        Through(world, 95);
        Assert.Equal(-1, Entry(world, -1, Beat(spring)));
        Through(world, 97);
        Assert.Equal("spring", world.CurrentSeason?.Id);
        Assert.True(Entry(world, -1, Beat(spring)) >= 0);
        Assert.True(Entry(world, id, Beat(reception)) >= 0);
        Assert.Equal(-1, Entry(world, id, Beat(answer == 0 ? "02_roofs_at_the_beacon" : "02_sacks_at_the_beacon")));

        int departure = Entry(world, id, Beat("03_the_east_gate"));
        SagaVisit route = Assert.Single(world.PromisedSagaVisits(id), visit => visit.SourceEntry == departure);
        Assert.Equal(receivingTown, route.FromRegion);
        Assert.Equal(blackVale, route.Region);
        Through(world, route.EarliestDay - 1);
        hero.Silver = 100;
        CampaignTestTravel.RideTo(world, hero, blackVale);
        Through(world, world.Day);
        ContentId meeting = Beat("04_the_unmarked_sacks");
        int question = Entry(world, id, meeting);
        Assert.True(question >= 0);
        hero.Silver = 50;
        Choose(world, player, question, answer);
        Assert.Equal(answer == 0 ? 28 : 50, hero.Silver);
        SagaVisit followup = Assert.Single(world.PromisedSagaVisits(id), visit => visit.SourceEntry == question);
        int destination = answer == 0 ? receivingTown : origin;
        Assert.Equal(destination, followup.Region);
        CampaignTestTravel.RideTo(world, hero, destination);
        Through(world, followup.EarliestDay);
        ContentId outcome = Beat(ending);
        Assert.True(Entry(world, id, outcome) >= 0);

        AgeRecord age = WorldLegacy.Record(world, "black-horse-winter", CampaignSetup.DefaultScenario.Value, id,
            AgeEnding.LaidDown, new PlainLegacyNames(content));
        Assert.Equal(Beat(spring), Assert.Single(age.Decisions, record => record.Beat == Winter).EchoBeat);
        Assert.Equal(outcome, Assert.Single(age.Decisions, record => record.Beat == meeting).EchoBeat);
        var annals = new WorldLegacy(new[] { age });
        CampaignWorld next = CampaignWorld.Create(setup.WithLegacy(WorldLegacy.FromBytes(annals.ToBytes())));
        AgeSite memorial = Assert.Single(next.AgeSites, item => item.Kind == AgeSiteKind.Memorial && item.Outcome == outcome);
        Assert.Equal(destination, next.Sites[memorial.Site].Region);
    }

    private static ContentId Beat(string suffix) => ContentId.Parse("core:saga/zzz_zzz_zzz_zzzz_black_horse_" + suffix);

    private static int Entry(CampaignWorld world, int hero, ContentId id)
    {
        int beat = world.BeatIndex(id);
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
