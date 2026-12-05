using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignWaveSwordTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Asashima = ContentId.Parse("core:region/asashima");
    private static readonly ContentId Bluepoint = ContentId.Parse("core:region/bluepoint");
    private static readonly ContentId Kasumino = ContentId.Parse("core:region/kasumino");
    private static readonly ContentId BlueDawn = ContentId.Parse("core:region/sea_blue_dawn_sea");
    private static readonly ContentId WaveSchool = ContentId.Parse("core:dojo/amanagi_wave_school");

    [Theory]
    [InlineData(0, true, 0)]
    [InlineData(1, false, 1)]
    public void ARealBoutAndARealVoyageLeadToTheTwoShrineStories(int courtOption, bool win, int answer)
    {
        ContentDatabase content = Content.Value;
        CampaignSetup board = CampaignSetup.FromScenario(content, CampaignSetup.DefaultScenario, 301);
        ContentId amanagi = ContentId.Parse("core:culture/amanagi");
        ContentId haein = ContentId.Parse("core:culture/haein_tidecourt");
        FactionSetup court = board.Factions.Single(f => f.Culture == amanagi && !f.Minor);
        FactionSetup island = board.Factions.Single(f => f.Culture == haein && !f.Minor);
        var setup = new CampaignSetup(content, board.Seed,
            [court, island with { Seat = Bluepoint, Holds = [Bluepoint] }], [],
            board.Regions.Where(region => region.Id == Asashima || region.Id == Bluepoint || region.Id == Kasumino || region.Id == BlueDawn).ToArray(),
            calendar: board.Calendar, drifters: 4) { Wars = "none" };
        CampaignWorld world = CampaignWorld.Create(setup);
        int home = world.RegionIndexOf(Asashima);
        int foreign = world.RegionIndexOf(Bluepoint);
        int sea = world.RegionIndexOf(BlueDawn);
        Assert.True(world.IsSea(sea));
        Character hero = world.People.First(person => person.Post == CharacterPost.Drifter && person.IsAdultAt(world.Day, world.DaysPerYear));
        hero.Region = home;
        int id = hero.Id;
        int player = CampaignWorld.HeroPlayerId(id);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = id }]);
        Through(world, 40);
        int council = Entry(world, -1, ContentId.Parse("core:saga/is1_renji_asks"));
        Assert.True(council >= 0);
        world.Factions[0].Silver = 100;
        Choose(world, 0, council, courtOption);
        Assert.Equal(courtOption == 0 ? 55 : 100, world.Factions[0].Silver);
        Through(world, 56);
        ContentId invitation = Beat(courtOption == 0 ? "01_after_return" : "01_after_invitation");
        Assert.True(Entry(world, id, invitation) >= 0);
        Assert.Equal(-1, Entry(world, id, Beat(courtOption == 0 ? "01_after_invitation" : "01_after_return")));

        int dojo = Assert.Single(world.DojosAt(home), index => world.DojoDefs[index].Id == WaveSchool);
        hero.Raise(Ability.Valour, -100);
        hero.Raise(Ability.Valour, 40);
        hero.Silver = 300;
        world.Advance([new TrainAtDojoCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Dojo = dojo }]);
        DojoCourse course = Assert.IsType<DojoCourse>(world.CourseOf(id));
        Through(world, course.DueDay);
        Assert.Null(world.CourseOf(id));
        Assert.True(hero.Valour > 40);
        Assert.Equal(-1, Entry(world, id, Beat("03_to_sea")));
        if (win)
        {
            hero.Raise(Ability.Valour, 100);
            for (int attempt = 0; attempt < 31 && world.ChallengerScore(hero, dojo, world.Day) <= world.MasterScore(hero, dojo, world.Day); attempt++)
            {
                Through(world, world.Day);
            }
            Assert.True(world.ChallengerScore(hero, dojo, world.Day) > world.MasterScore(hero, dojo, world.Day));
        }

        world.Advance([new ChallengeHallCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Dojo = dojo }]);
        Assert.Equal(win, world.HallChallengeOf(id, WaveSchool)?.Won);
        Through(world, world.Day);
        Assert.True(Entry(world, id, Beat(win ? "02_after_win" : "02_after_loss")) >= 0);
        Assert.Equal(-1, Entry(world, id, Beat(win ? "02_after_loss" : "02_after_win")));
        int departure = Entry(world, id, Beat("03_to_sea"));
        SagaVisit passage = Assert.Single(world.PromisedSagaVisits(id), visit => visit.SourceEntry == departure);
        Assert.Equal(home, passage.FromRegion);
        Assert.Equal(sea, passage.ViaRegion);
        Assert.Equal(foreign, passage.Region);

        var writer = new SimWriter();
        world.Save(writer);
        world = CampaignWorld.Create(setup);
        world.Load(new SimReader(writer.WrittenMemory));
        hero = world.CharacterById(id)!;
        WaitAndSail(world, hero, passage);
        ContentId meeting = Beat("04_bluepoint");
        int choice = Entry(world, id, meeting);
        Assert.True(choice >= 0);
        hero.Silver = 30;
        Choose(world, player, choice, answer);
        Assert.Equal(answer == 0 ? 10 : 30, hero.Silver);

        SagaVisit next = Assert.Single(world.PromisedSagaVisits(id), visit => visit.SourceEntry == choice);
        if (answer == 0)
        {
            hero.Silver = 300;
            Assert.Equal(sea, next.ViaRegion);
            WaitAndSail(world, hero, next);
        }
        else
        {
            Through(world, next.EarliestDay);
        }

        ContentId outcome = Beat(answer == 0 ? "05_back_together" : "05_shrine_story");
        Assert.True(Entry(world, id, outcome) >= 0);
        AgeRecord age = WorldLegacy.Record(world, "wave-sword", CampaignSetup.DefaultScenario.Value, id,
            AgeEnding.LaidDown, new PlainLegacyNames(content));
        Assert.Equal(outcome, Assert.Single(age.Decisions, decision => decision.Beat == meeting).EchoBeat);
        var annals = new WorldLegacy(new[] { age });
        CampaignWorld later = CampaignWorld.Create(setup.WithLegacy(WorldLegacy.FromBytes(annals.ToBytes())));
        AgeSite memorial = Assert.Single(later.AgeSites, marker => marker.Kind == AgeSiteKind.Memorial && marker.Outcome == outcome);
        Assert.Equal(answer == 0 ? home : foreign, later.Sites[memorial.Site].Region);
    }

    private static void WaitAndSail(CampaignWorld world, Character hero, SagaVisit visit)
    {
        Through(world, visit.EarliestDay - 1);
        CampaignTestTravel.RideTo(world, hero, visit.ViaRegion);
        CampaignTestTravel.RideTo(world, hero, visit.Region);
        Through(world, world.Day);
    }

    private static ContentId Beat(string name) => ContentId.Parse("core:saga/zzz_zzz_zzz_wave_sword_" + name);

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
