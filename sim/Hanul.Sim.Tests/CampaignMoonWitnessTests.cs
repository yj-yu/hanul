using System.Reflection;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignMoonWitnessTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string Scenario = "core:scenario/border_war";
    private static readonly ContentId Hearing = Moon("04_witness_roll");
    private static readonly ContentId Festival = ContentId.Parse("core:festival/zz_moonwatch_open_reading");

    [Theory]
    [InlineData("central", 0, "two_books")]
    [InlineData("shared", 1, "reply")]
    [InlineData("shared", 2, "gauge")]
    public void OnlyAWitnessedCommissionAndASettledRiteOpenThePostVictoryAppeal(string design, int option, string result)
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 711,
            ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));
        CampaignWorld world = CampaignWorld.Create(setup);
        int seat = Region(world, "taegyeong");
        int pass = Region(world, "baeksugwan");
        int river = Region(world, "baramjae");
        int sponsor = world.Regions[seat].Owner;
        Character hero = Claim(world, seat);
        int id = hero.Id;

        // Start after the funeral investigation. Play the design, the commissioning and both later decisions normally.
        ContentId restoration = Bells("04_restoration");
        Invoke(world, "SagaDaily");
        Fire(world, restoration, sponsor, hero);
        Answer(world, id, Entry(world, id, restoration), design == "central" ? 0 : 1);
        Morning(world, world.Day + 28);
        int project = Enumerable.Range(0, world.BuildingList.Count).Single(index =>
            world.BuildingList[index].Wonder && world.BuildingList[index].Culture == world.Factions[sponsor].Culture);
        Invoke(world, "Complete", seat, project);
        Fire(world, Moon("02_observer"), sponsor, hero);
        Invoke(world, "SagaDaily");
        int commission = Entry(world, id, Bells($"11_{design}_commission"));
        Assert.True(commission >= 0);
        world.Factions[sponsor].Silver = 200;
        int watchOption = design == "central" ? 5 : 7;
        Answer(world, id, commission, watchOption);
        Assert.Equal(watchOption, world.SagaChosen(commission));

        ContentId witness = Moon("03_" + design);
        int witnessDay = world.SagaLog[commission].Day + 22;
        Morning(world, witnessDay);
        hero.Region = design == "central" ? pass : river;
        Invoke(world, "SagaDaily");
        Assert.True(Entry(world, id, witness) >= 0);
        Assert.Equal(VictoryKind.None, world.VictoryKind);
        Assert.Equal(-1, Entry(world, id, Hearing));

        int victory = Math.Max(world.Victory.MinDay, world.RealmOfFaction(sponsor).WonderDay + world.WonderDaysNeeded(sponsor));
        Morning(world, victory);
        Invoke(world, "CheckVictory");
        Assert.Equal(VictoryKind.Heavenspire, world.VictoryKind);
        Assert.Equal(sponsor, world.Victor);
        hero.Region = river;
        Invoke(world, "SagaDaily");
        int rite = Entry(world, id, Bells("14_the_second_rope"));
        Assert.True(rite >= 0);
        hero.Region = pass;
        Invoke(world, "SagaDaily");
        Assert.Equal(-1, Entry(world, id, Hearing));
        hero.Region = river;
        Answer(world, id, rite, option == 0 ? 0 : 1);
        hero.Region = pass;
        Invoke(world, "SagaDaily");
        int question = Entry(world, id, Hearing);
        Assert.True(question >= 0);

        const string key = "moon-witness";
        var names = new PlainLegacyNames(Content.Value);
        var annals = new WorldLegacy();
        Assert.Equal(AgeArchiveChange.Recorded, annals.RecordConclusion(world, key, Scenario, id, AgeEnding.Heavenspire, names));
        Assert.DoesNotContain(annals.Ages[0].Decisions, item => item.Beat == Hearing);
        world = Reload(world, setup);
        SagaEntry hearing = world.SagaLog[question];
        int keeper = world.Regions[pass].Owner;
        Assert.Equal(keeper, hearing.Court);
        SagaOption funded = world.SagaBeats[hearing.Beat].Options[0];
        world.Factions[keeper].Silver = 31;
        Assert.Equal("silver", world.SagaChoiceObstacle(hearing, funded));
        world.Factions[keeper].Silver = 40;
        world.RealmOf(pass).Order = 50;
        Answer(world, id, question, option);
        Assert.Equal(option, world.SagaChosen(question));
        Assert.Equal(option == 0 ? 8 : 40, world.Factions[keeper].Silver);
        Assert.Equal(option == 0 ? 56 : 50, world.RealmOf(pass).Order);
        Assert.Equal(victory, world.VictoryDay);

        world = Reload(world, setup);
        var visit = new SagaVisit(question, pass, hearing.Day + 14);
        Assert.Contains(visit, world.PromisedSagaVisits(id));
        Morning(world, visit.EarliestDay - 1);
        Invoke(world, "SagaDaily");
        ContentId outcome = Moon("05_" + result);
        Assert.Equal(-1, Entry(world, id, outcome));
        Morning(world, visit.EarliestDay);
        Invoke(world, "SagaDaily");
        Assert.True(Entry(world, id, outcome) >= 0);
        Assert.Equal(AgeArchiveChange.Amended, annals.RecordConclusion(world, key, Scenario, id, AgeEnding.Heavenspire, names));
        Assert.Equal(victory, annals.Ages[0].Days);
        Assert.Equal(outcome, Assert.Single(annals.Ages[0].Decisions, item => item.Beat == Hearing).EchoBeat);

        CampaignSetup next = setup.WithLegacy(WorldLegacy.FromBytes(annals.ToBytes()));
        CampaignWorld successor = CampaignWorld.Create(next);
        if (option == 0)
        {
            AttendSuccessorReading(successor, next, pass);
        }
        else
        {
            Assert.DoesNotContain(successor.LocalObservancesAt(pass), occasion => occasion.Festival.Id == Festival);
        }
    }

    private static void AttendSuccessorReading(CampaignWorld world, CampaignSetup setup, int pass)
    {
        var reading = Assert.Single(world.LocalObservancesAt(pass), occasion => occasion.Festival.Id == Festival);
        int index = Enumerable.Range(0, world.FestivalDefs.Count).Single(i => world.FestivalDefs[i].Id == reading.Festival.Id);
        Character keeper = Claim(world, pass);
        int id = keeper.Id;
        AgeSite stone = Assert.Single(world.AgeSites, site => site.Kind == AgeSiteKind.Inscription && world.Sites[site.Site].Region == pass);
        world.Advance(new SimCommand[] { new ExploreSiteCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 0, Site = stone.Site, Press = true } });
        while (world.Day == 0)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        ContentId invitation = Moon("06_open_reading_notice");
        int notice = Entry(world, id, invitation);
        Assert.True(notice >= 0);
        SagaVisit visit = Assert.Single(world.PromisedSagaVisits(id), offer => offer.Festival == index);
        Assert.Equal(notice, visit.SourceEntry);
        Assert.Equal(pass, visit.Region);
        world = Reload(world, setup);
        ContentId ceremony = Moon("07_open_reading");
        Assert.Equal(-1, Entry(world, id, ceremony));

        int host = world.Regions[pass].Owner;
        world.Factions[host].Silver = 1_000;
        world.CharacterById(id)!.Stress = 50;
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, (visit.EarliestDay + 1) * CampaignWorld.TicksPerDay - 1);
        world.Advance(Array.Empty<SimCommand>());
        CampaignEvent kept = Assert.Single(world.Events, item => item.Kind == CampaignEventKind.FestivalKept && item.Value == index);
        Assert.Equal(reading.Festival.Cost, kept.Amount);
        Assert.Equal(pass, kept.Region);
        Assert.True(world.CharacterById(id)!.Stress <= 50 - reading.Festival.Calm);
        Assert.True(Entry(world, id, ceremony) >= 0);
    }

    private static Character Claim(CampaignWorld world, int region)
    {
        Character hero = world.People.First(person => world.MayTravel(person) && person.IsAdultAt(world.Day, world.DaysPerYear));
        hero.Region = region;
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id } });
        return hero;
    }

    private static void Fire(CampaignWorld world, ContentId beat, int court, Character hero) =>
        Invoke(world, "FireBeat", world.BeatIndex(beat), court, hero, hero.Region);

    private static void Answer(CampaignWorld world, int hero, int entry, int option) =>
        world.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero), Sequence = 0, Entry = entry, Option = option } });

    private static int Entry(CampaignWorld world, int hero, ContentId beat) => Enumerable.Range(0, world.SagaLog.Count)
        .FirstOrDefault(i => world.SagaLog[i].Hero == hero && world.SagaLog[i].Beat == world.BeatIndex(beat), -1);

    private static CampaignWorld Reload(CampaignWorld world, CampaignSetup setup)
    {
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        return restored;
    }

    private static void Invoke(CampaignWorld world, string method, params object[] args) =>
        typeof(CampaignWorld).GetMethod(method, PrivateInstance)!.Invoke(world, args);

    private static void Morning(CampaignWorld world, int day) =>
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, day * CampaignWorld.TicksPerDay);

    private static ContentId Moon(string suffix) => Bells("moonwatch_" + suffix);
    private static ContentId Bells(string suffix) => ContentId.Parse("core:saga/zz_two_bells_" + suffix);
    private static int Region(CampaignWorld world, string suffix) => world.RegionIndexOf(ContentId.Parse("core:region/" + suffix));
}
