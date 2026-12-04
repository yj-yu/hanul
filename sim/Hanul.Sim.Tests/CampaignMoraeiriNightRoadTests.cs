using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignMoraeiriNightRoadTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Drywell = ContentId.Parse("core:region/drywell");
    private static readonly ContentId Nightcairn = ContentId.Parse("core:region/nightcairn");
    private static readonly ContentId Redwell = ContentId.Parse("core:region/redwell");

    [Theory]
    [InlineData(0, CampaignWorld.NightBegins, 0, "03_the_kettle")]
    [InlineData(1, CampaignWorld.NightEnds, -1, "03_voice_for_the_road")]
    public void OnlyARecordedNightDepartureOpensTheMeetingAndItsTwoCustoms(
        int answer, int hour, int offset, string ending)
    {
        ContentDatabase content = Content.Value;
        CampaignSetup board = CampaignSetup.FromScenario(content, CampaignSetup.DefaultScenario, 891);
        ContentId moraeiri = ContentId.Parse("core:culture/moraeiri_pack");
        FactionSetup pack = board.Factions.Single(faction => faction.Culture == moraeiri && !faction.Minor);
        var setup = new CampaignSetup(content, board.Seed,
            [pack with { Seat = Drywell, Holds = [Drywell, Nightcairn, Redwell] }], [],
            board.Regions.Where(region => region.Id == Drywell || region.Id == Nightcairn || region.Id == Redwell).ToArray(),
            calendar: board.Calendar, drifters: 4) { Wars = "none" };
        CampaignWorld world = CampaignWorld.Create(setup);
        int dry = world.RegionIndexOf(Drywell);
        int night = world.RegionIndexOf(Nightcairn);
        int red = world.RegionIndexOf(Redwell);
        Character hero = world.People.First(person => person.Post == CharacterPost.Drifter && person.IsAdultAt(world.Day, world.DaysPerYear));
        hero.Region = dry;
        hero.Silver = 300;
        int id = hero.Id;
        int player = CampaignWorld.HeroPlayerId(id);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = id, Needs = true }]);
        Through(world, 11);
        int initial = Entry(world, id, ContentId.Parse("core:saga/mi1_stars"));
        Assert.True(initial >= 0);
        Choose(world, player, initial, answer);
        Through(world, world.Day);
        int invitation = Entry(world, id, Beat("01_drywell_invitation"));
        Assert.True(invitation >= 0);
        SagaVisit visit = Assert.Single(world.PromisedSagaVisits(id), item => item.SourceEntry == invitation);
        Assert.Equal(dry, visit.FromRegion);
        Assert.Equal(night, visit.Region);
        Assert.True(visit.DepartAtNight);
        ContentId hearing = Beat("02_between_the_stones");

        int daylight = ToHour(world, visit.EarliestDay, CampaignWorld.NightEnds);
        Assert.False(CampaignWorld.IsNightAt(daylight));
        StartLeg(world, hero, night);
        FinishLeg(world, hero, night);
        Through(world, world.Day);
        Assert.Equal(daylight, world.RecentRoadLegs(id)[0].Departure);
        Assert.Equal(-1, Entry(world, id, hearing));
        StartLeg(world, hero, dry);
        FinishLeg(world, hero, dry);

        int inDark = ToHour(world, world.Day, hour, offset);
        Assert.True(CampaignWorld.IsNightAt(inDark));
        StartLeg(world, hero, night);
        var writer = new SimWriter();
        world.Save(writer);
        world = CampaignWorld.Create(setup);
        world.Load(new SimReader(writer.WrittenMemory));
        hero = world.CharacterById(id)!;
        FinishLeg(world, hero, night);
        Through(world, world.Day);
        Assert.Equal(inDark, world.RecentRoadLegs(id)[0].Departure);
        int decision = Entry(world, id, hearing);
        Assert.True(decision >= 0);
        Assert.Null(world.RoadMealAt(night));
        hero.Silver = 30;
        Choose(world, player, decision, answer);
        Assert.Equal(answer == 0 ? 6 : 30, hero.Silver);
        SagaVisit followup = Assert.Single(world.PromisedSagaVisits(id), item => item.SourceEntry == decision);
        Through(world, followup.EarliestDay - 1);
        if (answer == 1)
        {
            StartLeg(world, hero, red);
            FinishLeg(world, hero, red);
        }

        Through(world, world.Day);
        ContentId outcome = Beat(ending);
        Assert.True(Entry(world, id, outcome) >= 0);
        Assert.Equal(answer == 0, world.RoadMealAt(night) is { OnlyWithoutSilver: true });
        if (answer == 0)
        {
            world.Regions[night].Food = 24;
            hero.Silver = 1;
            PrepareForTravel(world, hero, red);
            world.DailyOf(id)!.Rations = 0;
            Assert.Equal(0, world.QuoteRoadDeparture(hero, red)!.Value.GivenRations);
            hero.Silver = 0;
            Assert.Equal(1, world.QuoteRoadDeparture(hero, red)!.Value.GivenRations);
            StartLeg(world, hero, red);
            Assert.Equal(20, world.Regions[night].Food);
            Assert.Contains(world.Events, ev => ev.Kind == CampaignEventKind.RoadMealGiven && ev.CharacterA == id);
        }

        AgeRecord age = WorldLegacy.Record(world, "moraeiri-night-road", CampaignSetup.DefaultScenario.Value, id,
            AgeEnding.LaidDown, new PlainLegacyNames(content));
        Assert.Equal(outcome, Assert.Single(age.Decisions, item => item.Beat == hearing).EchoBeat);
        var annals = new WorldLegacy(new[] { age });
        CampaignWorld next = CampaignWorld.Create(setup.WithLegacy(WorldLegacy.FromBytes(annals.ToBytes())));
        Assert.Equal(answer == 0, next.AgeRoadMealAt(night) is { OnlyWithoutSilver: true });
        AgeSite memorial = Assert.Single(next.AgeSites, item => item.Kind == AgeSiteKind.Memorial && item.Outcome == outcome);
        Assert.Equal(answer == 0 ? night : red, next.Sites[memorial.Site].Region);
    }

    private static int ToHour(CampaignWorld world, int day, int hour, int offset = 0)
    {
        int tick = day * CampaignWorld.TicksPerDay + hour * CampaignWorld.TicksPerHour + offset;
        if (tick < world.Tick)
        {
            tick += CampaignWorld.TicksPerDay;
        }

        while (world.Tick < tick)
        {
            world.Advance([]);
        }

        return tick;
    }

    private static void PrepareForTravel(CampaignWorld world, Character hero, int to)
    {
        world.Ways[world.WayBetween(hero.Region, to)].Camp = 0;
        DailyRecord daily = world.DailyOf(hero.Id)!;
        daily.Fatigue = 0;
        daily.SleepUntil = 0;
    }

    private static void StartLeg(CampaignWorld world, Character hero, int to)
    {
        PrepareForTravel(world, hero, to);
        Assert.Null(world.TravelObstacle(hero, to));
        world.Advance([new TravelCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, Region = to }]);
        Assert.Equal(to, hero.TravelTo);
    }

    private static void FinishLeg(CampaignWorld world, Character hero, int to)
    {
        int deadline = world.Day + 12;
        while (hero.TravelTo >= 0 && world.Day < deadline)
        {
            world.Advance([]);
        }

        Assert.Equal(to, hero.Region);
        Assert.True(hero.TravelTo < 0);
    }

    private static ContentId Beat(string suffix) => ContentId.Parse("core:saga/zzz_zzz_zzz_zzzzzz_moraeiri_night_road_" + suffix);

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
            world.Advance([]);
        }
    }
}
