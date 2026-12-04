using System.Text.Json.Nodes;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;
using static Hanul.Sim.Tests.CampaignTestTravel;

namespace Hanul.Sim.Tests;

public sealed class CampaignStarWellWarningTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.Load(
        StarWellReleaseFiles().Select(path =>
            new ContentFile(Path.GetRelativePath(RepoPaths.ContentRoot, path).Replace('\\', '/'), File.ReadAllBytes(path)))));
    private static readonly Lazy<ContentDatabase> BeforeLetters = new(() => ContentDatabase.Load(
        StarWellReleaseFiles().Where(IsBeforeLettersFile).Select(BeforeLettersFile)));

    private static IEnumerable<string> StarWellReleaseFiles() =>
        Directory.EnumerateFiles(Path.Combine(RepoPaths.ContentRoot, "core"), "*.json", SearchOption.AllDirectories)
            // The later spillway release sorts after the Star Well hardship. Keep the two historical snapshots in release order.
            .Where(path => !Path.GetFileName(path).StartsWith("zzz_workshop_spillway", StringComparison.Ordinal));
    private static readonly ContentId Scenario = ContentId.Parse("core:scenario/five_continents");
    private static readonly ContentId Warning = ContentId.Parse("core:lore/zz_star_well_accepted_warning");
    private static readonly ContentId Compare = Star("03_compare");

    [Theory]
    [InlineData(0, "beltasar", "04_signed")]
    [InlineData(1, "zaigan", "04_roles")]
    public void ArchiveReadingAndAWitnessedDecisionCanReachTheRestorationCouncil(int option, string destination, string outcome)
    {
        CampaignSetup setup = CampaignSetup.FromScenario(Content.Value, Scenario, 932);
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.FromScenario(BeforeLetters.Value, Scenario, 932));
        Character hero = world.People.First(person => person.IsAlive && person.Post == CharacterPost.Drifter
            && person.IsAdultAt(world.Day, world.DaysPerYear));
        int id = hero.Id;
        int player = CampaignWorld.HeroPlayerId(id);
        int pass = Region(world, "baramjae");
        int well = Region(world, "mirzavan");
        int records = Region(world, "zaigan");
        hero.Region = pass;
        hero.Silver = 750;
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = id } });
        AdvanceTo(world, 5);
        int funeral = Entry(world, id, Bell("01_funeral"));
        Assert.True(funeral >= 0);
        int funeralDay = world.SagaLog[funeral].Day;
        Answer(world, player, funeral, option);
        RideTo(world, hero, Region(world, "nurdos"));
        WaitDay(world);
        RideTo(world, hero, Region(world, "beltasar"));
        WaitDay(world);
        RideTo(world, hero, Region(world, "safigan"));
        WaitDay(world);
        RideTo(world, hero, well);
        int site = Assert.Single(world.Sites, item => world.LandmarkOf(item)?.Id == ContentId.Parse("core:landmark/star_well")).Id;
        if (option == 0)
        {
            Visit(world, player, site);
            Assert.Equal(SiteKnowledge.Visited, world.ExplorerOf(id)!.Sites[site]);
        }

        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        if (option == 1)
        {
            WaitDay(world);
            Assert.Equal(-1, Entry(world, id, Star("01_needle")));
            Visit(world, player, site);
        }
        Assert.Equal(SiteKnowledge.Visited, world.ExplorerOf(id)!.Sites[site]);
        WaitDay(world);
        Assert.True(Entry(world, id, Star("01_needle")) >= 0);
        RideTo(world, hero, records);
        WaitDay(world);
        Assert.Equal(-1, Entry(world, id, Star("02_zaigan")));
        Assert.Equal(-1, Entry(world, id, Compare));
        Read(world, hero, "market", "zaigan_log");
        WaitDay(world);
        Assert.True(Entry(world, id, Star("02_zaigan")) >= 0);
        RideTo(world, hero, well);
        WaitDay(world);
        Assert.Equal(-1, Entry(world, id, Compare));
        Read(world, hero, "palace", "well_roll");
        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        WaitDay(world);
        int hearing = Entry(world, id, Compare);
        Assert.True(hearing >= 0);
        int day = world.SagaLog[hearing].Day;
        Answer(world, player, hearing, option);
        RideTo(world, hero, Region(world, destination));
        AdvanceTo(world, day + 14);
        Assert.Equal(-1, Entry(world, id, Star(outcome)));
        AdvanceTo(world, day + 17);
        Assert.True(Entry(world, id, Star(outcome)) >= 0);
        Assert.Equal(-1, Entry(world, id, Star(option == 0 ? "04_roles" : "04_signed")));
        AgeRecord age = WorldLegacy.Record(world, "three-warnings", Scenario.Value, id, AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(Star(outcome), Assert.Single(age.Decisions, item => item.Beat == Compare).EchoBeat);

        RideTo(world, hero, pass);
        WaitDay(world);
        Assert.True(Entry(world, id, Bell(option == 0 ? "02_public_names" : "02_sealed_names")) >= 0);
        RideTo(world, hero, Region(world, "taegyeong"));
        AdvanceTo(world, Math.Max(world.Day + 2, funeralDay + 38));
        int receipt = Entry(world, id, Star("05_received"));
        int restoration = Entry(world, id, Bell("04_restoration"));
        Assert.InRange(receipt, 0, restoration - 1);
        Assert.True(world.KnowsLore(world.LoreIndex(Warning), -1, id));
        foreach (string other in new[] { "zz_two_bells_open_evidence", "zz_two_bells_sealed_evidence", "zz_two_bells_survey", "zz_haein_coast_appendix" })
        {
            Assert.False(world.KnowsLore(world.LoreIndex(ContentId.Parse("core:lore/" + other)), -1, id));
        }
        Assert.True(world.SagaWaits(restoration));

        Assert.InRange(Entry(world, id, Bell("03_joint_test")), receipt + 1, restoration - 1);
        SagaEntry council = world.SagaLog[restoration];
        Assert.True(world.SagaChoiceKnown(council, world.SagaBeats[council.Beat].Options[2]));
        CheckConstructionWarning(world, setup, id, restoration, option);
    }

    private static void CheckConstructionWarning(CampaignWorld world, CampaignSetup setup, int id, int restoration, int option)
    {
        int player = CampaignWorld.HeroPlayerId(id);
        Answer(world, player, restoration, 1 - option);
        int sponsor = world.SagaLog[restoration].Court;
        int seat = world.CapitalOf(sponsor);
        ContentId warning = Star("06_new_warning");
        Assert.Equal(-1, Entry(world, id, warning));
        BuildingDef project = world.BuildingList.First(building => building.Wonder && building.Culture == world.Factions[sponsor].Culture);
        int building = Enumerable.Range(0, world.BuildingList.Count).Single(index => world.BuildingList[index].Id == project.Id);
        int doctrine = world.DoctrineIndexOf(project.Doctrine!.Value);
        world.RealmOfFaction(sponsor).Known[doctrine] = true;
        world.RealmOfFaction(sponsor).Doctrines.Add(doctrine);
        world.RealmOf(seat).Buildings.Clear();
        world.RealmOf(seat).Development = 10;
        world.Factions[sponsor].Silver = 10_000;
        Assert.Equal(BuildCheck.Ok, world.CanBuild(sponsor, seat, building));
        world.Advance(new SimCommand[] { new BuildCommand { Tick = world.Tick, PlayerId = sponsor, Sequence = 0, Region = seat, Building = project.Id } });
        WaitDay(world);
        int hearing = Entry(world, id, warning);
        Assert.True(hearing >= 0);
        int date = world.SagaLog[hearing].Day;
        Assert.True(world.CanHurry(sponsor, seat));
        Answer(world, player, hearing, option);
        world = Reload(world, setup);

        int remaining = world.RealmOf(seat).ProjectDays;
        if (option == 0)
        {
            Assert.Equal(date + 10 - world.Day, world.ConstructionHoldDays(seat));
            Assert.False(world.CanHurry(sponsor, seat));
            int silver = world.Factions[sponsor].Silver;
            world.Advance(new SimCommand[] { new HurryBuildCommand { Tick = world.Tick, PlayerId = sponsor, Sequence = 0, Region = seat } });
            Assert.Equal(remaining, world.RealmOf(seat).ProjectDays);
            Assert.Equal(silver, world.Factions[sponsor].Silver);
            WaitDay(world);
            Assert.Equal(remaining, world.RealmOf(seat).ProjectDays);

            CampaignWorld timedOut = Reload(world, setup);
            AdvanceTo(timedOut, date + 10);
            Assert.Equal(0, timedOut.ConstructionHoldDays(seat));
            Assert.Equal(remaining, timedOut.RealmOf(seat).ProjectDays);
            Assert.Equal(-1, Entry(timedOut, id, Star("08_return_pause")));
            WaitDay(timedOut);
            Assert.Equal(remaining - 1, timedOut.RealmOf(seat).ProjectDays);
        }
        else
        {
            Assert.Equal(0, world.ConstructionHoldDays(seat));
            WaitDay(world);
            Assert.Equal(remaining - 1, world.RealmOf(seat).ProjectDays);
        }

        string route = option == 0 ? "pause" : "continue";
        Character hero = world.CharacterById(id)!;
        RideTo(world, hero, Region(world, option == 0 ? "hwagungwan" : "beltasar"));
        WaitDay(world);
        Assert.True(Entry(world, id, Star("07_" + route)) >= 0);
        RideTo(world, hero, seat);
        WaitDay(world);
        ContentId reply = Star("08_return_" + route);
        Assert.True(Entry(world, id, reply) >= 0);
        if (option == 0)
        {
            Assert.True(world.Day < date + 10);
            Assert.Equal(remaining, world.RealmOf(seat).ProjectDays);
            Assert.Equal(-1, Entry(world, id, Star("08_return_continue")));
        }

        world = Reload(world, setup);
        Assert.Equal(0, world.ConstructionHoldDays(seat));
        int afterReply = world.RealmOf(seat).ProjectDays;
        WaitDay(world);
        Assert.Equal(afterReply - 1, world.RealmOf(seat).ProjectDays);
        AgeRecord age = WorldLegacy.Record(world, "warning-reply", Scenario.Value, id, AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(reply, Assert.Single(age.Decisions, record => record.Beat == warning).EchoBeat);

        CheckFirstWater(world, setup, id, sponsor, seat, building, option);
    }

    private static void CheckFirstWater(
        CampaignWorld world, CampaignSetup setup, int id, int sponsor, int seat, int building, int option)
    {
        ContentId rations = ContentId.Parse("core:hardship/zz_star_well_late_rations");
        ContentId opening = Star("09_rations");
        ContentId hearing = Star("10_verify");
        Assert.Equal(BeforeLetters.Value.Hardships.Select(def => def.Id),
            world.HardshipList.Take(world.HardshipList.Count - 1).Select(def => def.Id));
        while (!world.RealmOf(seat).Buildings.Contains(building))
        {
            Assert.Equal(-1, Entry(world, id, opening));
            Assert.False(world.SuffersHardship(seat, rations));
            Assert.True(world.RealmOf(seat).ProjectDays > 0);
            WaitDay(world);
        }

        int completion = world.RealmOfFaction(sponsor).WonderDay;
        AdvanceTo(world, completion + 3);
        int opened = Entry(world, id, opening);
        Assert.True(opened >= 0);
        Assert.InRange(world.SagaLog[opened].Day, completion, completion + 1);
        int entry = Entry(world, id, hearing);
        Assert.True(entry >= 0);
        SagaEntry decision = world.SagaLog[entry];
        Assert.Equal(world.SagaLog[opened].Day + 1, decision.Day);
        Assert.Equal(seat, decision.Region);
        Assert.Equal(sponsor, decision.Court);
        Assert.True(world.HardshipPrices(seat) >= 116);
        Hardship Before(CampaignWorld current) => Assert.Single(current.HardshipsIn(seat),
            active => current.HardshipList[active.Def].Id == rations);

        SagaBeatDef beat = world.SagaBeats[decision.Beat];
        Assert.Equal(option == 0, world.SagaChoiceKnown(decision, beat.Options[0]));
        Assert.True(world.SagaChoiceKnown(decision, beat.Options[1]));
        Hardship delayed = Before(world);
        int player = CampaignWorld.HeroPlayerId(id);
        CampaignWorld blocked = Reload(world, setup);
        blocked.Factions[sponsor].Silver = 0;
        Assert.Equal("silver", blocked.SagaChoiceObstacle(blocked.SagaLog[entry], beat.Options[option]));
        blocked.Regions[seat].Owner = (sponsor == 0 ? 1 : 0);
        Assert.Equal("held", blocked.SagaChoiceObstacle(blocked.SagaLog[entry], beat.Options[option]));
        Assert.Null(blocked.SagaChoiceObstacle(blocked.SagaLog[entry], beat.Options[2]));
        Answer(blocked, player, entry, 2);
        Assert.Equal(delayed, Before(blocked));

        world.Factions[sponsor].Silver = 120;
        world.RealmOf(seat).Order = 50;
        Answer(world, player, entry, option);
        Assert.Equal(120 - (option == 0 ? 52 : 22), world.Factions[sponsor].Silver);
        Assert.Equal(50 + (option == 0 ? 5 : 2), world.RealmOf(seat).Order);
        Hardship relieved = delayed with { Until = delayed.Until - (option == 0 ? 10 : 5), Relieved = sponsor };
        Assert.Equal(relieved, Before(world));

        world = Reload(world, setup);
        Assert.Equal(relieved, Before(world));
        Assert.Equal(option, world.SagaChosen(entry));
        Assert.Contains(world.SagaLog, log => log.Hero == id && world.SagaBeats[log.Beat].Options.Any(choice => choice.WonderTerms is not null));
        Character hero = world.CharacterById(id)!;
        string destination = option == 0 ? "hwagungwan" : "beltasar";
        RideTo(world, hero, Region(world, destination));
        AdvanceTo(world, decision.Day + 17);
        Assert.Equal(-1, Entry(world, id, Star("11_" + option)));
        AdvanceTo(world, decision.Day + 19);
        Assert.False(world.SuffersHardship(seat, rations));
        Assert.Single(world.SagaLog, log => log.Beat == world.BeatIndex(opening) && log.Region == seat);
        Assert.Single(Enumerable.Range(0, 3), answer => Entry(world, id, Star("11_" + answer)) >= 0);
        AgeRecord age = WorldLegacy.Record(world, "first-water", Scenario.Value, id, AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(Star("11_" + option), Assert.Single(age.Decisions, record => record.Beat == hearing).EchoBeat);
    }

    private static void Read(CampaignWorld world, Character hero, string venue, string title)
    {
        ContentId shelf = ContentId.Parse("core:structure/" + venue);
        int book = world.BookIndex(ContentId.Parse("core:book/zz_star_well_" + title));
        Assert.Equal((book, false), world.BookOnShelf(hero, shelf));
        WaitUntilAccessible(world, () => world.BrowseObstacle(hero, shelf));
        world.Advance(new SimCommand[] { new BrowseBooksCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, Structure = shelf
        }});
        Assert.True(world.HasRead(hero.Id, book));
    }

    internal static bool IsBeforeLettersFile(string path)
    {
        string name = Path.GetFileName(path);
        return CampaignKaramsarAshesTests.IsBeforeHarvestTermsFile(path)
            && CampaignAshisleRestorationTests.IsBeforeInheritedTableChoicesFile(path)
            && !name.StartsWith("zz_star_well_", StringComparison.Ordinal)
            && !name.StartsWith("zz_hookisle_vow_", StringComparison.Ordinal)
            && !name.StartsWith("zz_geumeum_road_", StringComparison.Ordinal)
            && !name.StartsWith("zz_ashisle_tide_", StringComparison.Ordinal)
            && !name.StartsWith("zzz_z_ashisle_guest_rite_", StringComparison.Ordinal)
            && !name.StartsWith("zzz_zz_unknown_mariner_", StringComparison.Ordinal)
            && !name.StartsWith("zz_ashisle_roll_", StringComparison.Ordinal)
            && name is not ("zz_zz_ashpoint_ladle.json" or "zz_ashisle_buried_incense.json");
    }

    internal static ContentFile BeforeLettersFile(string path)
    {
        string relative = Path.GetRelativePath(RepoPaths.ContentRoot, path).Replace('\\', '/');
        byte[] bytes = File.ReadAllBytes(path);
        if (relative is "core/saga/zz_two_bells_04_restoration.json" or "core/saga/zz_two_bells_03_joint_test.json")
        {
            JsonObject restoration = JsonNode.Parse(bytes)!.AsObject();
            JsonArray evidence = restoration["when"]!["knowsAny"]!.AsArray();
            Assert.True(evidence.Remove(Assert.Single(evidence, node => node?.GetValue<string>() == Warning.Value)));
            bytes = System.Text.Encoding.UTF8.GetBytes(restoration.ToJsonString());
        }

        return CampaignAshisleRestorationTests.WithoutInheritedTableChoices(new ContentFile(relative, bytes));
    }

    private static ContentId Star(string suffix) => ContentId.Parse("core:saga/zz_star_well_" + suffix);
    private static ContentId Bell(string suffix) => ContentId.Parse("core:saga/zz_two_bells_" + suffix);
    private static int Region(CampaignWorld world, string id) => world.RegionIndexOf(ContentId.Parse("core:region/" + id));
    private static int Entry(CampaignWorld world, int hero, ContentId beat)
        => Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(
            i => world.SagaLog[i].Hero == hero && world.SagaLog[i].Beat == world.BeatIndex(beat), -1);

    private static void Visit(CampaignWorld world, int player, int site)
    {
        Character hero = world.CharacterById(CampaignWorld.HeroOf(player))!;
        WaitUntilAccessible(world, () => world.ExploreObstacle(hero, site));
        world.Advance(new SimCommand[] { new ExploreSiteCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Site = site, Press = true } });
    }

    private static void WaitUntilAccessible(CampaignWorld world, Func<string?> obstacle)
    {
        int deadline = world.Day + 7;
        while (obstacle() is "encounter" or "busy" or "browsed" && world.Day < deadline)
        {
            WaitDay(world);
        }

        Assert.Null(obstacle());
    }

    private static void Answer(CampaignWorld world, int player, int entry, int option)
    {
        world.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = entry, Option = option } });
        Assert.Equal(option, world.SagaChosen(entry));
    }

    private static void WaitDay(CampaignWorld world) => AdvanceTo(world, world.Day + 1);

    private static void AdvanceTo(CampaignWorld world, int day)
    {
        while (world.Day < day)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }

    private static CampaignWorld Reload(CampaignWorld world, CampaignSetup setup)
    {
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.ToArray()));
        return restored;
    }
}
