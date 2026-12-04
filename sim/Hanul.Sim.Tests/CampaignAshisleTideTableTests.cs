using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;
using static Hanul.Sim.Tests.CampaignTestTravel;

namespace Hanul.Sim.Tests;

public sealed class CampaignAshisleTideTableTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly Lazy<ContentDatabase> BeforeTideSurvey = new(() => ContentDatabase.Load(
        Directory.EnumerateFiles(Path.Combine(RepoPaths.ContentRoot, "core"), "*.json", SearchOption.AllDirectories)
            .Where(path => !Path.GetFileName(path).StartsWith("zz_ashisle_tide_", StringComparison.Ordinal)
                && !Path.GetFileName(path).StartsWith("zz_ashisle_roll_", StringComparison.Ordinal)
                && !Path.GetFileName(path).StartsWith("zzz_z_ashisle_guest_rite_", StringComparison.Ordinal)
                && !Path.GetFileName(path).StartsWith("zzz_zz_unknown_mariner_", StringComparison.Ordinal))
            .Select(path => new ContentFile(Path.GetRelativePath(RepoPaths.ContentRoot, path).Replace('\\', '/'), File.ReadAllBytes(path)))
            .Where(file => CampaignKaramsarAshesTests.IsBeforeHarvestTermsFile(file.RelativePath))
            .Where(file => CampaignAshisleRestorationTests.IsBeforeInheritedTableChoicesFile(file.RelativePath))
            .Select(CampaignAshisleRestorationTests.WithoutInheritedTableChoices)));
    private static readonly ContentId Scenario = ContentId.Parse("core:scenario/five_continents");
    private static readonly ContentId Ashisle = ContentId.Parse("core:region/ashisle");
    private static readonly ContentId Hookisle = ContentId.Parse("core:region/hookisle");
    private static readonly ContentId BlackVale = ContentId.Parse("core:region/black_vale");

    [Theory]
    [InlineData(0, "03_landing")]
    [InlineData(1, "03_burial")]
    public void TheRestoredSkyNeedsBothActualTidesBeforeAshisleChoosesItsTable(int answer, string inherited)
    {
        CampaignSetup setup = Setup(Content.Value, inherited);
        CampaignWorld world = CampaignWorld.Create(Setup(BeforeTideSurvey.Value, inherited));
        int shore = world.RegionIndexOf(Ashisle);
        int harbour = world.RegionIndexOf(Hookisle);
        int rivalSeat = world.RegionIndexOf(BlackVale);
        int sponsor = world.Regions[shore].Owner;
        Character hero = world.People.First(person => person.IsAlive && person.Post == CharacterPost.Drifter
            && person.IsAdultAt(world.Day, world.DaysPerYear));
        hero.Region = shore;
        hero.Silver = 300;
        int id = hero.Id;
        int player = CampaignWorld.HeroPlayerId(id);
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = id } });

        AgeSite memorial = Assert.Single(world.AgeSites, site => site.Kind == AgeSiteKind.Memorial);
        Visit(world, hero, memorial.Site);
        TickUntil(world, () => world.Day >= 2, 3);
        Assert.True(Entry(world, id, "core:saga/zz_hookisle_vow_04_" + (answer == 0 ? "landing_read" : "burial_read")) >= 0);
        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        Assert.Equal(SiteKnowledge.Visited, world.ExplorerOf(id)!.Sites[memorial.Site]);
        Assert.Equal(-1, Entry(world, id, Tide("01_request").Value));

        CampaignWorld conquered = Reload(world, setup);
        conquered.ForceCapture(rivalSeat, sponsor);
        TickUntil(conquered, () => conquered.VictoryKind == VictoryKind.Conquest, 2);
        TickUntil(conquered, () => conquered.Day >= world.Day + 2, 3);
        Assert.Equal(-1, Entry(conquered, id, Tide("01_request").Value));

        ContentId haven = ContentId.Parse("core:building/black_haven");
        int building = world.BuildingIndexOf(haven);
        ContentId doctrine = world.BuildingList[building].Doctrine!.Value;
        int doctrineIndex = Enumerable.Range(0, world.DoctrineList.Count).Single(i => world.DoctrineList[i].Id == doctrine);
        world.RealmOfFaction(sponsor).Known[doctrineIndex] = true;
        world.Factions[sponsor].Silver = 2000;
        Assert.Equal(BuildCheck.Ok, world.CanBuild(sponsor, harbour, building));
        world.Advance(new SimCommand[] { new BuildCommand
        {
            Tick = world.Tick, PlayerId = sponsor, Sequence = 0, Region = harbour, Building = haven
        } });
        TickUntil(world, () => world.RealmOf(harbour).Buildings.Contains(building), 56);
        TickUntil(world, () => world.VictoryKind == VictoryKind.Heavenspire, 4);
        TickUntil(world, () => Entry(world, id, Tide("01_request").Value) >= 0, 3);
        Assert.Equal(-1, Entry(world, id, Tide("02_comparison").Value));

        TickUntil(world, () => world.IsLowTide(world.Tick) && world.SearchObstacle(hero) is null, 2);
        Assert.Equal(-1, Entry(world, id, Tide("01_ebb").Value));
        Search(world, player);
        Assert.True(Entry(world, id, Tide("01_ebb").Value) >= 0);
        int nextDay = world.Day + 1;
        TickUntil(world, () => world.Day >= nextDay, 2);
        Assert.Equal(-1, Entry(world, id, Tide("01_flood").Value));
        Assert.Equal(-1, Entry(world, id, Tide("02_comparison").Value));

        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        TickUntil(world, () => world.IsHighTide(world.Tick) && world.SearchObstacle(hero) is null, 2);
        Search(world, player);
        Assert.True(Entry(world, id, Tide("01_flood").Value) >= 0);
        TickUntil(world, () => Entry(world, id, Tide("02_comparison").Value) >= 0, 3);
        int question = Entry(world, id, Tide("02_comparison").Value);
        Assert.True(world.SagaWaits(question));

        SagaEntry offered = world.SagaLog[question];
        int owner = world.Regions[shore].Owner;
        world.Factions[owner].Silver = 100;
        world.Advance(new SimCommand[] { new ChooseSagaCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = question, Option = answer
        } });
        Assert.Equal(answer, world.SagaChosen(question));
        Assert.Equal(answer == 0 ? 100 : 76, world.Factions[owner].Silver);
        var visit = new SagaVisit(question, answer == 0 ? harbour : shore, offered.Day + (answer == 0 ? 12 : 16));
        Assert.Contains(visit, world.PromisedSagaVisits(id));
        RideTo(world, hero, visit.Region);
        string outcome = answer == 0 ? "03_common" : "03_local";
        TickUntil(world, () => Entry(world, id, Tide(outcome).Value) >= 0, 22);
        Assert.Equal(-1, Entry(world, id, Tide(answer == 0 ? "03_local" : "03_common").Value));
        AgeRecord record = WorldLegacy.Record(world, "ashisle-tide", Scenario.Value, id, AgeEnding.Heavenspire, new PlainLegacyNames(Content.Value));
        Assert.Equal(Tide(outcome), Assert.Single(record.Decisions, item => item.Beat == Tide("02_comparison")).EchoBeat);
        PlayGuestShrines(world, setup, id, shore, harbour, answer);
    }

    private static void PlayGuestShrines(CampaignWorld world, CampaignSetup setup, int id, int shore, int harbour, int tideAnswer)
    {
        ContentId charter = Shrine("01_waiting_step");
        int player = CampaignWorld.HeroPlayerId(id);
        Character visitor = world.CharacterById(id)!;
        RideTo(world, visitor, shore);
        TickUntil(world, () => Entry(world, id, charter.Value) >= 0, 3);
        int question = Entry(world, id, charter.Value);
        LocalizedText remembered = world.SagaNarration(question);
        Assert.Contains(tideAnswer == 0 ? "같은 물때표" : "물때 표식에 새 띠", remembered.Ko);
        Assert.Contains(tideAnswer == 0 ? "shared a tide table" : "holds the cord", remembered.En);
        SagaEntry hearing = world.SagaLog[question];
        int owner = world.Regions[shore].Owner;
        Assert.Equal(owner, hearing.Court);
        int tide = world.FaithIndexOf(ContentId.Parse("core:faith/tide_hymns"));
        int mandate = world.FaithIndexOf(ContentId.Parse("core:faith/mandate"));
        int blackMoon = world.FaithIndexOf(ContentId.Parse("core:faith/black_moon"));
        string[] outcomes = ["02_shared", "02_net_shed", "02_step"];
        var recorded = new List<AgeRecord>();
        for (int option = 0; option < outcomes.Length; option++)
        {
            CampaignWorld branch = Reload(world, setup);
            Character hero = branch.CharacterById(id)!;
            var options = branch.SagaBeats[hearing.Beat].Options;
            branch.Factions[owner].Silver = 43;
            hero.Silver = 15;
            Assert.Equal("silver", branch.SagaChoiceObstacle(hearing, options[0]));
            Assert.Equal("personalSilver", branch.SagaChoiceObstacle(hearing, options[1]));
            Assert.Null(branch.SagaChoiceObstacle(hearing, options[2]));
            branch.Factions[owner].Silver = 100;
            hero.Silver = 100;
            branch.Advance(new SimCommand[]
            {
                new ChooseSagaCommand { Tick = branch.Tick, PlayerId = player, Sequence = 0, Entry = question, Option = option },
            });
            Assert.Equal(option, branch.SagaChosen(question));
            Assert.Equal(option == 0 ? 56 : 100, branch.Factions[owner].Silver);
            Assert.Equal(option == 1 ? 84 : 100, hero.Silver);
            AssertGuestSites(branch, -1);

            int destination = option == 1 ? harbour : shore;
            var visit = new SagaVisit(question, destination, hearing.Day + (option == 0 ? 7 : option == 1 ? 11 : 5));
            Assert.Contains(visit, branch.PromisedSagaVisits(id));
            RideTo(branch, hero, destination);
            ContentId outcome = Shrine(outcomes[option]);
            Assert.Equal(-1, Entry(branch, id, outcome.Value));
            TickUntil(branch, () => Entry(branch, id, outcome.Value) >= 0, 14);
            Assert.DoesNotContain(visit, branch.PromisedSagaVisits(id));
            Assert.Single(outcomes, stage => Entry(branch, id, Shrine(stage).Value) >= 0);
            branch = Reload(branch, setup);
            AssertGuestSites(branch, option);

            hero = branch.CharacterById(id)!;
            branch.ForceFaith(hero, mandate);
            hero.Silver = 100;
            Assert.Equal(option == 0 ? null : "site", branch.PilgrimageObstacle(hero, destination, hero: true));
            branch.ForceFaith(hero, tide);
            Assert.Equal(option == 2 ? "site" : null, branch.PilgrimageObstacle(hero, destination, hero: true));
            Assert.Equal("site", branch.PilgrimageObstacle(hero, destination, hero: false));

            int piety = branch.PietyOf(hero);
            ContentId castaway = Mariner("01_key");
            Assert.Equal(-1, Entry(branch, id, castaway.Value));
            branch.Advance(new SimCommand[]
            {
                new PilgrimageCommand { Tick = branch.Tick, PlayerId = player, Sequence = 0, Site = branch.RegionData(destination).Id },
            });
            Assert.Equal(option == 2 ? 100 : 100 - CampaignWorld.PilgrimageSilver, hero.Silver);
            Assert.Equal(piety + (option == 2 ? 0 : branch.PilgrimagePietyOf(tide)), branch.PietyOf(hero));
            Assert.Equal(tide, branch.FaithOf(hero));
            Assert.Equal(blackMoon, branch.FaithOfRegion(destination));
            Assert.Equal(option == 2 ? "site" : "recent", branch.PilgrimageObstacle(hero, destination, hero: true));
            int mariner = Entry(branch, id, castaway.Value);
            Assert.Equal(option != 2, mariner >= 0);
            if (mariner >= 0)
            {
                PlayMariner(Reload(branch, setup), setup, id, mariner, destination, option == 1 ? shore : harbour, tide);
            }

            var legacy = new WorldLegacy();
            Assert.Equal(AgeArchiveChange.Recorded, legacy.RecordConclusion(branch, "ashisle-guest", Scenario.Value,
                id, AgeEnding.Heavenspire, new PlainLegacyNames(Content.Value)));
            Assert.Equal(outcome, Assert.Single(legacy.Ages[0].Decisions, item => item.Beat == charter).EchoBeat);
            recorded.Add(legacy.Ages[0]);
            CampaignWorld successor = CampaignWorld.Create(setup.WithLegacy(WorldLegacy.FromBytes(legacy.ToBytes())));
            AssertGuestSites(successor, option);
        }

        var laterCharter = new WorldLegacy([recorded[0], recorded[1] with { Number = 2 }, recorded[2] with { Number = 3 }]);
        AssertGuestSites(CampaignWorld.Create(setup.WithLegacy(laterCharter)), 2);

        void AssertGuestSites(CampaignWorld state, int choice)
        {
            Assert.Equal(choice == 0, state.PilgrimageSitesOf(tide).Contains(shore));
            Assert.Equal(choice == 0, state.PilgrimageSitesOf(mandate).Contains(shore));
            Assert.Equal(choice == 1, state.PilgrimageSitesOf(tide).Contains(harbour));
            Assert.DoesNotContain(harbour, state.PilgrimageSitesOf(mandate));
            Assert.DoesNotContain(shore, state.HolySitesOf(tide));
            Assert.DoesNotContain(harbour, state.HolySitesOf(tide));
            Assert.DoesNotContain(shore, state.HolySitesOf(mandate));
            Assert.Contains(shore, state.HolySitesOf(blackMoon));
        }
    }

    private static void PlayMariner(CampaignWorld world, CampaignSetup setup, int id, int hearing, int site, int nearby, int tide)
    {
        int player = CampaignWorld.HeroPlayerId(id);
        SagaEntry opening = world.SagaLog[hearing];
        Assert.Equal(site, opening.Region);
        Assert.True(world.SagaWaits(hearing));
        for (int choice = 0; choice < 2; choice++)
        {
            bool waited = choice == 0;
            CampaignWorld branch = Reload(world, setup);
            Character pilgrim = branch.CharacterById(id)!;
            SagaOption pay = branch.SagaBeats[opening.Beat].Options[0];
            pilgrim.Silver = 17;
            Assert.Equal("personalSilver", branch.SagaChoiceObstacle(opening, pay));
            pilgrim.Silver = 40;
            branch.Advance(new SimCommand[]
            {
                new ChooseSagaCommand { Tick = branch.Tick, PlayerId = player, Sequence = 0, Entry = hearing, Option = choice },
            });
            Assert.Equal(choice, branch.SagaChosen(hearing));
            Assert.Equal(waited ? 22 : 40, pilgrim.Silver);
            ContentId outcome = Mariner(waited ? "02_waited" : "02_buried");
            ContentId alternative = Mariner(waited ? "02_buried" : "02_waited");
            var visit = new SagaVisit(hearing, site, opening.Day + (waited ? 8 : 5));
            Assert.Contains(visit, branch.PromisedSagaVisits(id));
            branch = Reload(branch, setup);
            pilgrim = branch.CharacterById(id)!;

            RideTo(branch, pilgrim, nearby);
            TickUntil(branch, () => branch.Day >= visit.EarliestDay + 1, 10);
            Assert.Equal(-1, Entry(branch, id, outcome.Value));
            RideTo(branch, pilgrim, site);
            TickUntil(branch, () => Entry(branch, id, outcome.Value) >= 0, 3);
            Assert.Equal(-1, Entry(branch, id, alternative.Value));
            Assert.DoesNotContain(visit, branch.PromisedSagaVisits(id));

            var legacy = new WorldLegacy();
            Assert.Equal(AgeArchiveChange.Recorded, legacy.RecordConclusion(branch, "unknown-mariner", Scenario.Value, id,
                AgeEnding.Heavenspire, new PlainLegacyNames(Content.Value)));
            Assert.Equal(outcome, Assert.Single(legacy.Ages[0].Decisions, item => item.Beat == Mariner("01_key")).EchoBeat);
            CampaignWorld successor = CampaignWorld.Create(setup.WithLegacy(WorldLegacy.FromBytes(legacy.ToBytes())));
            AgeSite stone = Assert.Single(successor.AgeSites, marker => marker.Kind == AgeSiteKind.Memorial && marker.Outcome == outcome);
            Assert.Equal(site, successor.Sites[stone.Site].Region);

            Character heir = successor.People.First(person => person.IsAlive && person.Post == CharacterPost.Drifter
                && person.IsAdultAt(successor.Day, successor.DaysPerYear));
            heir.Region = site;
            int heirPlayer = CampaignWorld.HeroPlayerId(heir.Id);
            successor.Advance(new SimCommand[]
            {
                new ClaimHeroCommand { Tick = successor.Tick, PlayerId = heirPlayer, Sequence = 0, CharacterId = heir.Id },
            });
            ContentId reunion = Mariner(waited ? "03_two_keys" : "03_far_side");
            Assert.Equal(-1, Entry(successor, heir.Id, reunion.Value));
            Visit(successor, heir, stone.Site);
            TickUntil(successor, () => Entry(successor, heir.Id, reunion.Value) >= 0, 3);
            Assert.Equal(-1, Entry(successor, heir.Id, Mariner("01_key").Value));

            successor.ForceFaith(heir, tide);
            heir.Silver = 100;
            Assert.Null(successor.PilgrimageObstacle(heir, site, hero: true));
            successor.Advance(new SimCommand[]
            {
                new PilgrimageCommand { Tick = successor.Tick, PlayerId = heirPlayer, Sequence = 0, Site = successor.RegionData(site).Id },
            });
            Assert.True(Entry(successor, heir.Id, Mariner("01_key").Value) >= 0);
        }
    }

    private static ContentId Mariner(string suffix) => ContentId.Parse("core:saga/zzz_zz_unknown_mariner_" + suffix);

    private static ContentId Shrine(string suffix) => ContentId.Parse("core:saga/zzz_z_ashisle_guest_rite_" + suffix);

    private static CampaignSetup Setup(ContentDatabase db, string inherited)
    {
        CampaignSetup full = CampaignSetup.FromScenario(db, Scenario, 811);
        FactionSetup host = full.Factions.Single(faction => faction.Culture.Name == "black_sails") with
        {
            Seat = Hookisle, Holds = new[] { Hookisle, Ashisle }
        };
        FactionSetup rival = full.Factions.Single(faction => faction.Culture.Name == "jargai") with
        {
            Seat = BlackVale, Holds = new[] { BlackVale }
        };
        ContentId sourceId = ContentId.Parse("core:saga/zz_hookisle_vow_02_vow");
        ContentId echoId = ContentId.Parse("core:saga/zz_hookisle_vow_" + inherited);
        Assert.True(db.TryGetSagaBeat(sourceId, out SagaBeatDef? source));
        Assert.True(db.TryGetSagaBeat(echoId, out SagaBeatDef? echo));
        int option = inherited == "03_burial" ? 0 : 1;
        var decision = new AgeDecision(sourceId, Ashisle, source!.Names, source.Options[option].Names, echo!.AnnalsEcho!.Text, echoId);
        var age = new AgeRecord(1, "ashisle-test", Scenario.Value, 100, AgeEnding.LaidDown, new LocalizedText { Ko = "", En = "" },
            Array.Empty<AgeRealm>(), Array.Empty<AgePerson>(), Array.Empty<AgeRelic>(), Array.Empty<AgeField>()) { Decisions = new[] { decision } };
        var setup = new CampaignSetup(db, full.Seed, new[] { host, rival }, Array.Empty<ArmyPlacement>(),
            full.Regions.Where(region => region.Id == Ashisle || region.Id == Hookisle || region.Id == BlackVale).ToArray(),
            calendar: full.Calendar, drifters: 2)
        {
            Victory = new VictoryRules { MinDay = 1, ConquestPercent = 100, Prosperity = 1000, WonderDays = 2 }
        };
        return setup.WithLegacy(new WorldLegacy(new[] { age }));
    }

    private static void Visit(CampaignWorld world, Character hero, int site)
    {
        TickUntil(world, () => world.ExploreObstacle(hero, site) is null, 2);
        world.Advance(new SimCommand[] { new ExploreSiteCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, Site = site, Press = true
        } });
    }

    private static void TickUntil(CampaignWorld world, Func<bool> condition, int days)
    {
        int latest = world.Tick + days * CampaignWorld.TicksPerDay;
        while (world.Tick < latest && !condition())
        {
            world.Advance(Array.Empty<SimCommand>());
        }
        Assert.True(condition(), $"condition unmet on day {world.Day}");
    }

    private static CampaignWorld Reload(CampaignWorld world, CampaignSetup setup)
    {
        var save = new SimWriter();
        world.Save(save);
        CampaignWorld copy = CampaignWorld.Create(setup);
        copy.Load(new SimReader(save.WrittenMemory));
        return copy;
    }

    private static ContentId Tide(string suffix) => ContentId.Parse("core:saga/zz_ashisle_tide_" + suffix);

    private static void Search(CampaignWorld world, int player) =>
        world.Advance(new SimCommand[] { new SearchRegionCommand { Tick = world.Tick, PlayerId = player, Sequence = 0 } });

    private static int Entry(CampaignWorld world, int hero, string name)
    {
        int beat = world.BeatIndex(ContentId.Parse(name));
        return Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(i => world.SagaLog[i].Beat == beat && world.SagaLog[i].Hero == hero, -1);
    }
}
