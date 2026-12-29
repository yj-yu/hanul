using System.Text.Json.Nodes;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;
using static Hanul.Sim.Tests.CampaignTestTravel;

namespace Hanul.Sim.Tests;

public sealed partial class CampaignTwoBellsTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    private static readonly string[] Hearings = ["public_central", "public_shared", "sealed_central", "sealed_shared"];
    private static readonly Lazy<ContentDatabase> BeforeVigil = new(() => ContentDatabase.Load(
        Directory.EnumerateFiles(Path.Combine(RepoPaths.ContentRoot, "core"), "*.json", SearchOption.AllDirectories)
            .Where(path => !Path.GetFileName(path).StartsWith("zz_two_bells_vigil_", StringComparison.Ordinal)
                && !Path.GetFileName(path).StartsWith("zz_two_bells_letter_", StringComparison.Ordinal))
            .Select(path => new ContentFile(Path.GetRelativePath(RepoPaths.ContentRoot, path).Replace('\\', '/'), File.ReadAllBytes(path)))));
    private static readonly Lazy<ContentDatabase> EarlierContent = new(() => BeforeWaterDispute(includeHearing: false));
    private static readonly Lazy<ContentDatabase> PriorWaterContent = new(() => BeforeWaterDispute(includeHearing: true));

    private static ContentDatabase BeforeWaterDispute(bool includeHearing)
    {
        string pack = Path.Combine(RepoPaths.ContentRoot, "core");
        return ContentDatabase.Load(Directory.EnumerateFiles(pack, "*.json", SearchOption.AllDirectories)
            .Select(path => (Path: path, Relative: Path.GetRelativePath(RepoPaths.ContentRoot, path).Replace('\\', '/')))
            .Where(file => !IsWaterDispute(file.Relative)
                && !Path.GetFileName(file.Path).StartsWith("zzz_years_first_signal_", StringComparison.Ordinal)
                && !file.Relative.StartsWith("core/saga/zz_haein_inherited_", StringComparison.Ordinal)
                && !file.Relative.StartsWith("core/saga/zz_moon_height_", StringComparison.Ordinal)
                && !file.Relative.StartsWith("core/saga/zz_inherited_work_ledger_", StringComparison.Ordinal)
                && (includeHearing
                || (!file.Relative.StartsWith("core/saga/zz_two_bells_06_", StringComparison.Ordinal)
                    && file.Relative is not ("core/lore/zz_two_bells_signed_waters.json" or "core/lore/zz_two_bells_divided_waters.json"))))
            .Select(file =>
            {
                byte[] bytes = File.ReadAllBytes(file.Path);
                if (!includeHearing && file.Relative == "core/saga/zz_two_bells_04_restoration.json")
                {
                    JsonObject council = JsonNode.Parse(bytes)!.AsObject();
                    council.Remove("rememberedChoice");
                    bytes = System.Text.Encoding.UTF8.GetBytes(council.ToJsonString());
                }

                return new ContentFile(file.Relative, bytes);
            }));

        static bool IsWaterDispute(string path) => path.StartsWith("core/saga/zz_two_bells_", StringComparison.Ordinal)
                ? path == "core/saga/zz_two_bells_06_stoppage_ledger.json"
                    || string.CompareOrdinal(path, "core/saga/zz_two_bells_07_") >= 0
                : path is "core/books/zz_the_two_bells.json"
                    or "core/quests/zz_two_bells_signed_petition.json" or "core/quests/zz_two_bells_divided_petition.json"
                    or "core/lore/zz_two_bells_signed_hearing_evidence.json" or "core/lore/zz_two_bells_divided_hearing_evidence.json"
                    or "core/festivals/zz_second_bell_public.json" or "core/festivals/zz_second_bell_families.json"
                    or "core/festivals/zz_second_bell_work.json" or "core/festivals/zz_moonwatch_open_reading.json";
    }

    [Theory]
    [InlineData(0, 0, "public_names", "public_roll", "open_evidence", -16, "central")]
    [InlineData(0, 1, "public_names", "public_roll", "open_evidence", 8, "shared")]
    [InlineData(1, 0, "sealed_names", "sealed_roll", "sealed_evidence", -16, "central")]
    [InlineData(1, 1, "sealed_names", "sealed_roll", "sealed_evidence", 8, "shared")]
    public void FuneralAndRestorationChoicesCarryForwardIntoTheLaterHearing(
        int option, int rebuild, string branch, string contract, string evidence, int days, string aftermath)
    {
        CampaignSetup setup = Setup(711, EarlierContent.Value);
        (CampaignWorld world, Character hero) = Start(setup);
        AdvanceUntil(world, () => Entry(world, "01_funeral", hero) >= 0, 7);
        int funeral = Entry(world, "01_funeral", hero);
        int day = world.SagaLog[funeral].Day;
        Answer(world, hero, funeral, option);

        world = Reload(world, setup);
        int heroId = hero.Id;
        hero = world.CharacterById(heroId)!;
        Assert.Equal(option, world.SagaChosen(Entry(world, "01_funeral", hero)));
        AdvanceUntil(world, () => world.Day >= day + 18, 25);
        Assert.Equal(-1, Entry(world, "02_" + branch, hero));
        AdvanceUntil(world, () => Entry(world, "02_" + branch, hero) >= 0, day + 20);
        Assert.Equal(-1, Entry(world, option == 0 ? "02_sealed_names" : "02_public_names", hero));
        Assert.Equal(funeral, Assert.Single(world.SagaChoiceSources(Entry(world, "02_" + branch, hero))));
        int publicAccount = world.LoreIndex(ContentId.Parse("core:lore/black_moon_night_roll"));
        int sealedAccount = world.LoreIndex(ContentId.Parse("core:lore/black_moon_widows_oath"));
        Assert.Equal(option == 0, world.KnowsLore(publicAccount, -1, hero.Id));
        Assert.Equal(option == 1, world.KnowsLore(sealedAccount, -1, hero.Id));

        Mission mission = Assert.Single(world.Missions, m => m.Quest == Id("quest", contract));
        Assert.Equal(hero.Id, mission.OfferedTo);
        Assert.Equal(-1, world.ServiceOf(hero));
        Assert.Equal(world.Regions[hero.Region].Owner, mission.Faction);
        Assert.False(world.KnowsLore(world.LoreIndex(Id("lore", evidence)), -1, hero.Id));
        world.Advance(new SimCommand[] { new TakeMissionCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0,
            MissionId = mission.Id, CharacterId = hero.Id,
        }});
        Assert.Equal(MissionState.Taken, mission.State);
        RideTo(world, hero, mission.Region);
        AdvanceUntil(world, () => mission.State == MissionState.Done, world.Day + 2);
        Assert.True(world.KnowsLore(world.LoreIndex(Id("lore", evidence)), -1, hero.Id));

        int archive = world.RegionIndexOf(ContentId.Parse("core:region/taegyeong"));
        RideTo(world, hero, archive);
        AdvanceUntil(world, () => Entry(world, "04_restoration", hero) >= 0, day + 56);
        int restoration = Entry(world, "04_restoration", hero);
        Assert.Equal(-1, Entry(world, "03_late_survey", hero));
        int sponsor = world.SagaLog[restoration].Court;
        Assert.Equal(world.Regions[archive].Owner, sponsor);
        int building = Enumerable.Range(0, world.BuildingList.Count).First(b => world.BuildingList[b].Wonder
            && world.BuildingList[b].Culture == world.Factions[sponsor].Culture);
        BuildingDef project = world.BuildingList[building];
        Assert.Equal(project.Days, world.BuildDays(sponsor, building));
        SagaEntry council = world.SagaLog[restoration];
        Assert.Equal(world.SagaBeats[council.Beat].Text, world.SagaNarration(restoration));
        CampaignWorld updated = Reload(world, Setup(711, PriorWaterContent.Value));
        Assert.True(updated.SagaWaits(restoration));
        Assert.Contains(funeral, updated.SagaChoiceSources(restoration));
        Assert.Empty(updated.SagaChoiceSources(funeral));
        LocalizedText counsel = updated.SagaNarration(restoration);
        Assert.Contains(option == 0 ? "장례 뒤 군졸이 찾아갔던 집" : "아우의 이름이 깊이 파여", counsel.Ko);
        Assert.Contains(option == 0 ? "the houses the guards visited" : "for the child to trace", counsel.En);
        Assert.DoesNotContain(option == 0 ? "for the child to trace" : "the houses the guards visited", counsel.En);
        Assert.Equal(updated.SagaBeats[updated.SagaLog[restoration].Beat].RememberedChoice!.Passages[option].Text, counsel);
        Assert.Equal(updated.SagaBeats[updated.SagaLog[funeral].Beat].Text, updated.SagaNarration(funeral));
        Assert.Equal(-1, Entry(world, "03_joint_test", hero));
        Assert.Equal("evidence", world.SagaChoiceObstacle(council, world.SagaBeats[council.Beat].Options[2]));
        if (option == 0 && rebuild == 0)
        {
            CampaignSetup noticeSetup = Setup(711);
            PlayHarvestNoticeDesign(Reload(world, noticeSetup), noticeSetup, hero.Id, restoration, building);
        }
        Answer(world, hero, restoration, rebuild);

        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        int expected = project.Days + Math.Clamp(days, -project.Days / 4, project.Days / 4);
        Assert.Equal(expected, world.BuildDays(sponsor, building));
        int seat = world.CapitalOf(sponsor);
        int doctrine = world.DoctrineIndexOf(project.Doctrine!.Value);
        world.RealmOfFaction(sponsor).Known[doctrine] = true;
        world.RealmOfFaction(sponsor).Doctrines.Add(doctrine);
        world.RealmOf(seat).Buildings.Clear();
        world.RealmOf(seat).Development = 10;
        world.Factions[sponsor].Silver = 5000;
        Assert.Equal(BuildCheck.Ok, world.CanBuild(sponsor, seat, building));
        world.Advance(new SimCommand[] { new BuildCommand
        {
            Tick = world.Tick, PlayerId = sponsor, Sequence = 0, Region = seat, Building = project.Id,
        }});
        Assert.Equal(expected, world.RealmOf(seat).ProjectDays);
        CampaignSetup commissionSetup = Setup(711);
        if (option == 0 && rebuild == 0)
        {
            CampaignWorld signed = Reload(world, commissionSetup);
            Character witness = signed.CharacterById(heroId)!;
            ContentId appendix = ContentId.Parse("core:lore/zz_haein_coast_appendix");
            signed.TeachLore(-1, heroId, signed.LoreIndex(appendix), archive);
            AdvanceUntil(signed, () => signed.Day > world.Day, world.Day + 2);
            Assert.Equal(-1, Entry(signed, "03_joint_test", witness));
        }
        PlayCommission(Reload(world, commissionSetup), commissionSetup, heroId, sponsor, seat, building, aftermath, option);

        AgeRecord age = WorldLegacy.Record(world, "two-bells", "core:scenario/border_war", hero.Id,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(2, age.Decisions.Count);
        foreach (string moment in new[] { "01_funeral", "04_restoration" })
        {
            ContentId id = Id("saga", moment);
            AgeDecision saved = Assert.Single(age.Decisions, decision => decision.Beat == id);
            Assert.Equal(world.SagaBeats[world.BeatIndex(id)].Options[moment == "01_funeral" ? option : rebuild].Names, saved.Choice);
        }
        Assert.Equal(world.RegionData(archive).Id, age.Decisions[^1].Region);
        byte[] archiveBytes = new WorldLegacy(new[] { age }).ToBytes();
        Assert.Equal(3, BitConverter.ToInt32(archiveBytes, sizeof(uint)));
        WorldLegacy annals = WorldLegacy.FromBytes(archiveBytes);
        Assert.Equal(age.Decisions, annals.Ages[0].Decisions);
        Assert.Equal(archiveBytes, annals.ToBytes());
        CampaignWorld future = CampaignWorld.Create(setup.WithLegacy(annals));
        Assert.Equal(age.Decisions, future.Legacy!.Ages[0].Decisions);
        foreach (ContentId location in age.Decisions.Select(decision => decision.Region).Distinct())
        {
            AgeSite inscription = Assert.Single(future.AgeSites, site => site.Kind == AgeSiteKind.Inscription
                && future.RegionData(future.Sites[site.Site].Region).Id == location);
            Assert.Equal(location, future.Legacy.Ages[0].Decisions[inscription.Entry].Region);
        }

        CampaignWorld resumed = Reload(future, setup);
        Assert.Equal(future.AgeSites, resumed.AgeSites);

        int decisionDay = world.SagaLog[Entry(world, "04_restoration", hero)].Day;
        AdvanceUntil(world, () => world.Day >= decisionDay + 28, decisionDay + 29);
        Assert.Equal(-1, Entry(world, "05_" + aftermath, hero));
        AdvanceUntil(world, () => Entry(world, "05_" + aftermath, hero) >= 0, decisionDay + 30);
        Assert.Contains(restoration, world.SagaChoiceSources(Entry(world, "05_" + aftermath, hero)));
        Assert.Equal(-1, Entry(world, rebuild == 0 ? "05_shared" : "05_central", hero));

        // Resume a campaign that has both decisions but predates the four hearings.
        setup = Setup(711, PriorWaterContent.Value);
        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        Assert.Equal(option, world.SagaChosen(Entry(world, "01_funeral", hero)));
        Assert.Equal(rebuild, world.SagaChosen(Entry(world, "04_restoration", hero)));
        int baramjae = world.RegionIndexOf(ContentId.Parse("core:region/baramjae"));
        RideTo(world, hero, baramjae);
        AdvanceUntil(world, () => world.Day >= decisionDay + 56, decisionDay + 57);
        Assert.All(Hearings, name => Assert.Equal(-1, Entry(world, "06_" + name, hero)));

        string hearing = "06_" + Hearings[option * 2 + rebuild];
        AdvanceUntil(world, () => Entry(world, hearing, hero) >= 0, decisionDay + 58);
        Assert.Single(Hearings, name => Entry(world, "06_" + name, hero) >= 0);
        int response = option == rebuild ? 0 : 1;
        int hearingEntry = Entry(world, hearing, hero);
        Answer(world, hero, hearingEntry, response);

        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        Assert.Equal(response, world.SagaChosen(Entry(world, hearing, hero)));
        Assert.Equal(response == 0, world.KnowsLore(world.LoreIndex(Id("lore", "signed_waters")), -1, hero.Id));
        Assert.Equal(response == 1, world.KnowsLore(world.LoreIndex(Id("lore", "divided_waters")), -1, hero.Id));
        AgeRecord nextAge = WorldLegacy.Record(world, "two-bells", "core:scenario/border_war", hero.Id,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        AgeDecision lastWord = Assert.Single(nextAge.Decisions, decision => decision.Beat == Id("saga", hearing));
        Assert.Equal(world.RegionData(baramjae).Id, lastWord.Region);

        setup = Setup(711);
        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        Assert.Equal(response, world.SagaChosen(Entry(world, hearing, hero)));
        (world, hero) = PlayWaterDispute(world, setup, hero, response, answer: rebuild, takePetition: option == 0);
        PlayHouseholdAccount(world, setup, hero, funeralChoice: option, answer: rebuild);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, 1, 1)]
    [InlineData(1, 2, 0)]
    public void HearingAGuarantorAfterTheFuneralCanBringNewEvidenceToTheRestorationCouncil(
        int funeralChoice, int guarantee, int design)
    {
        CampaignSetup setup = Setup(711);
        (CampaignWorld world, Character hero) = Start(setup);
        int id = hero.Id;
        int taegyeong = world.RegionIndexOf(ContentId.Parse("core:region/taegyeong"));
        int baeksugwan = world.RegionIndexOf(ContentId.Parse("core:region/baeksugwan"));
        string branch = funeralChoice == 0 ? "public" : "sealed";
        string evidence = funeralChoice == 0 ? "gate_receipt" : "slate_rubbing";
        int origin = funeralChoice == 0 ? taegyeong : baeksugwan;
        int destination = funeralChoice == 0 ? baeksugwan : taegyeong;
        ContentId review = ContentId.Parse("core:lore/zz_guarantor_review");
        ContentId hearingBeat = ContentId.Parse("core:saga/zz_guarantor_03_guarantee");
        int Record(CampaignWorld current, string suffix) =>
            Enumerable.Range(0, current.SagaLog.Count).FirstOrDefault(i => current.SagaLog[i].Hero == id
                && current.SagaLog[i].Beat == current.BeatIndex(ContentId.Parse("core:saga/zz_guarantor_" + suffix)), -1);

        AdvanceUntil(world, () => Entry(world, "01_funeral", hero) >= 0, 7);
        int funeral = Entry(world, "01_funeral", hero);
        int firstDay = world.SagaLog[funeral].Day;
        Answer(world, hero, funeral, funeralChoice);
        AdvanceUntil(world, () => Entry(world, "02_" + branch + "_names", hero) >= 0, firstDay + 21);

        RideTo(world, hero, origin);
        AdvanceUntil(world, () => Record(world, "01_" + branch) >= 0, world.Day + 2);
        Assert.Equal(-1, Record(world, funeralChoice == 0 ? "01_sealed" : "01_public"));
        Assert.Equal(-1, Record(world, "02_" + branch));
        Mission delivery = Assert.Single(world.Missions, mission => mission.Quest == ContentId.Parse("core:quest/zz_guarantor_" + evidence));
        Assert.Equal(destination, delivery.Region);
        Assert.Equal(id, delivery.OfferedTo);
        world.Advance(new SimCommand[] { new TakeMissionCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 0,
            MissionId = delivery.Id, CharacterId = id,
        } });
        Assert.Equal(MissionState.Taken, delivery.State);

        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        delivery = Assert.Single(world.Missions, mission => mission.Id == delivery.Id);
        Assert.Equal(MissionState.Taken, delivery.State);
        RideTo(world, hero, destination);
        AdvanceUntil(world, () => delivery.State == MissionState.Done, world.Day + 2);
        Assert.True(world.KnowsLore(world.LoreIndex(ContentId.Parse("core:lore/zz_guarantor_" + evidence)), -1, id));
        AdvanceUntil(world, () => Record(world, "02_" + branch) >= 0, world.Day + 2);
        RideTo(world, hero, taegyeong);
        AdvanceUntil(world, () => Record(world, "03_guarantee") >= 0, world.Day + 2);
        int hearing = Record(world, "03_guarantee");
        SagaEntry sitting = world.SagaLog[hearing];
        int court = world.Regions[taegyeong].Owner;
        Assert.Equal(court, sitting.Court);
        Assert.Equal(-1, world.ServiceOf(hero));
        Assert.False(world.KnowsLore(world.LoreIndex(review), -1, id));
        Assert.Equal(-1, Entry(world, "04_restoration", hero));
        IReadOnlyList<SagaOption> choices = world.SagaBeats[sitting.Beat].Options;
        hero.Silver = 19;
        world.Factions[court].Silver = 41;
        Assert.Equal("personalSilver", world.SagaChoiceObstacle(sitting, choices[1]));
        Assert.Equal("silver", world.SagaChoiceObstacle(sitting, choices[0]));
        hero.Silver = 20;
        world.Factions[court].Silver = 42;
        world.RealmOf(taegyeong).Order = 50;
        Answer(world, hero, hearing, guarantee);
        Assert.Equal(42 - (guarantee == 0 ? 42 : 0), world.Factions[court].Silver);
        Assert.Equal(20 - (guarantee == 1 ? 20 : 0), hero.Silver);
        Assert.Equal(50 + (guarantee == 0 ? 4 : 0), world.RealmOf(taegyeong).Order);
        Assert.True(world.KnowsLore(world.LoreIndex(review), -1, id));

        AdvanceUntil(world, () => Entry(world, "04_restoration", hero) >= 0, firstDay + 57);
        Assert.Equal(-1, Entry(world, "03_late_survey", hero));
        foreach (string unused in new[] { "zz_two_bells_open_evidence", "zz_two_bells_sealed_evidence",
            "zz_two_bells_survey", "zz_star_well_accepted_warning", "zz_haein_coast_appendix" })
        {
            Assert.False(world.KnowsLore(world.LoreIndex(ContentId.Parse("core:lore/" + unused)), -1, id));
        }

        int restoration = Entry(world, "04_restoration", hero);
        Answer(world, hero, restoration, design);
        int deadline = Math.Max(sitting.Day + 31, world.SagaLog[restoration].Day + 28);
        AdvanceUntil(world, () => world.Day >= deadline - 1, deadline);
        Assert.Equal(-1, Record(world, "04_guarantee_" + guarantee));
        world = Reload(world, setup);
        AdvanceUntil(world, () => Record(world, "04_guarantee_" + guarantee) >= 0, deadline + 2);
        Assert.Single(Enumerable.Range(0, 3), option => Record(world, "04_guarantee_" + option) >= 0);
        string effect = design == 0 ? "05_central" : "05_shared";
        Assert.True(Entry(world, effect, world.CharacterById(id)!) >= 0);
        AgeRecord record = WorldLegacy.Record(world, "guarantor", "core:scenario/border_war", id,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(ContentId.Parse("core:saga/zz_guarantor_04_guarantee_" + guarantee),
            Assert.Single(record.Decisions, choice => choice.Beat == hearingBeat).EchoBeat);
        CheckTheNextAgesReturnWrit(setup, record, guarantee);
    }

    private static void CheckTheNextAgesReturnWrit(CampaignSetup setup, AgeRecord record, int answer)
    {
        var legacy = new WorldLegacy(new[] { record });
        CampaignSetup successor = setup.WithLegacy(WorldLegacy.FromBytes(legacy.ToBytes()));
        (CampaignWorld world, Character hero) = Start(successor);
        int id = hero.Id;
        int capital = world.RegionIndexOf(ContentId.Parse("core:region/taegyeong"));
        int county = world.RegionIndexOf(ContentId.Parse("core:region/cheonghahyeon"));
        int otherRoad = world.RegionIndexOf(ContentId.Parse("core:region/nakunseong"));
        int Find(CampaignWorld current, string suffix) =>
            Enumerable.Range(0, current.SagaLog.Count).FirstOrDefault(i => current.SagaLog[i].Hero == id
                && current.SagaLog[i].Beat == current.BeatIndex(ReturnBeat(suffix)), -1);

        RideTo(world, hero, capital);
        AdvanceUntil(world, () => world.Day >= 4, 5);
        Assert.Equal(-1, Find(world, "01_" + answer));
        AgeSite marker = Assert.Single(world.AgeSites, site => site.Kind == AgeSiteKind.Inscription && world.Sites[site.Site].Region == capital);
        AdvanceUntil(world, () => world.ExploreObstacle(hero, marker.Site) is null, world.Day + 8);
        world.Advance(new SimCommand[] { new ExploreSiteCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 0, Site = marker.Site, Press = true,
        } });
        Assert.Equal(SiteKnowledge.Visited, world.ExplorerOf(id)!.Sites[marker.Site]);
        AdvanceUntil(world, () => Find(world, "01_" + answer) >= 0, world.Day + 2);
        Assert.Single(Enumerable.Range(0, 3), option => Find(world, "01_" + option) >= 0);

        RideTo(world, hero, county);
        AdvanceUntil(world, () => Find(world, "02_choice") >= 0, world.Day + 2);
        int choice = Find(world, "02_choice");
        int day = world.SagaLog[choice].Day;
        int issuer = world.Regions[county].Owner;
        Assert.Equal(issuer, world.SagaLog[choice].Court);
        Assert.Equal(issuer, world.Regions[capital].Owner);
        world.Factions[issuer].Silver = 200;
        Answer(world, hero, choice, answer);
        if (answer < 2)
        {
            string track = answer == 0 ? "writ" : "letter";
            if (answer == 0)
            {
                CampaignWorld lostBeforeIssue = Reload(world, successor);
                lostBeforeIssue.ForceCapture(capital, issuer == 0 ? 1 : 0);
                AdvanceUntil(lostBeforeIssue, () => Find(lostBeforeIssue, "06_occupied") >= 0, lostBeforeIssue.Day + 4);
                Assert.DoesNotContain(lostBeforeIssue.Missions, item => item.Quest == ContentId.Parse("core:quest/zz_guarantor_return_writ"));
            }

            AdvanceUntil(world, () => Find(world, "03_" + track) >= 0, world.Day + 2);
            int posting = Find(world, "03_" + track);
            ContentId quest = ContentId.Parse("core:quest/zz_guarantor_return_" + track);
            Mission mission = Assert.Single(world.Missions, mission => mission.Quest == quest);
            Assert.Equal(issuer, mission.Faction);
            Assert.Equal(capital, mission.Region);
            if (answer == 0)
            {
                CampaignWorld lostBeforeTaking = Reload(world, successor);
                lostBeforeTaking.ForceCapture(capital, issuer == 0 ? 1 : 0);
                Assert.Equal(MissionState.Withdrawn, Assert.Single(lostBeforeTaking.Missions, item => item.Quest == quest).State);
                Assert.True(KnowsStoryLore(lostBeforeTaking, id, "zz_guarantor_closed_gate"));
            }

            int leg = world.WayBetween(county, capital);
            int detour = world.WayBetween(county, otherRoad);
            Assert.Null(world.TollObstacle(issuer, leg, 3));
            world.Advance(new SimCommand[] { new SetTollCommand { Tick = world.Tick, PlayerId = issuer, Sequence = 0, Way = leg, Rate = 3 } });
            Assert.Null(world.TollObstacle(issuer, detour, 2));
            world.Advance(new SimCommand[] { new SetTollCommand { Tick = world.Tick, PlayerId = issuer, Sequence = 0, Way = detour, Rate = 2 } });
            Assert.Equal(9, world.QuoteRoadDeparture(hero, capital)!.Value.GateSilver);

            world.Advance(new SimCommand[] { new TakeMissionCommand
            {
                Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 0,
                MissionId = mission.Id, CharacterId = id,
            } });
            Assert.Equal(MissionState.Taken, mission.State);
            int due = mission.DueDay;
            world = Reload(world, successor);
            hero = world.CharacterById(id)!;
            int expectedToll = answer == 0 ? 0 : 9;
            Assert.Equal(expectedToll, world.QuoteRoadDeparture(hero, capital)!.Value.GateSilver);
            Assert.Equal(expectedToll, world.RoadContinuation(hero, county, capital)!.Value.GateToll);
            Assert.Equal(6, world.HeroToll(hero, detour, otherRoad));
            Assert.Equal(9, world.HeroToll(hero, leg, county));
            Assert.Equal(expectedToll, world.HeroToll(hero, leg, capital, due * CampaignWorld.TicksPerDay));
            Assert.Equal(9, world.HeroToll(hero, leg, capital, (due + 1) * CampaignWorld.TicksPerDay));

            if (answer == 0)
            {
                CampaignWorld otherCourt = Reload(world, successor);
                Character witness = otherCourt.CharacterById(id)!;
                int fame = witness.Fame;
                int purse = witness.Silver;
                otherCourt.ForceCapture(capital, issuer == 0 ? 1 : 0);
                Assert.Equal(MissionState.Withdrawn, Assert.Single(otherCourt.Missions, item => item.Quest == quest).State);
                Assert.Equal(purse, witness.Silver);
                Assert.Equal(fame, witness.Fame);
                Assert.Equal(9, otherCourt.HeroToll(witness, leg, capital));
                Assert.True(KnowsStoryLore(otherCourt, id, "zz_guarantor_closed_gate"));
                Assert.False(KnowsStoryLore(otherCourt, id, "zz_guarantor_return_writ"));

                otherCourt = Reload(otherCourt, successor);
                otherCourt.ForceCapture(capital, issuer);
                Assert.Null(otherCourt.MissionOf(id));
                Assert.Equal(9, otherCourt.HeroToll(otherCourt.CharacterById(id)!, leg, capital));
                CheckClosedGateRefuge(otherCourt, successor, id, county);

                CampaignWorld tooLate = Reload(world, successor);
                AdvanceUntil(tooLate, () => Find(tooLate, "05_late_writ") >= 0, world.SagaLog[posting].Day + 26);
                Assert.Equal(-1, Find(tooLate, "04_0"));
                Assert.Equal(MissionState.Failed, Assert.Single(tooLate.Missions, item => item.Quest == quest).State);
                Assert.False(KnowsStoryLore(tooLate, id, "zz_guarantor_closed_gate"));
                Assert.Equal(-1, Find(tooLate, "06_occupied"));
            }

            int balance = hero.Silver;
            world.Advance(new SimCommand[] { new TravelCommand
            {
                Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 0, Region = capital,
            } });
            Assert.Equal(capital, hero.TravelTo);
            Assert.Equal(balance - expectedToll, hero.Silver);
            AdvanceUntil(world, () => Assert.Single(world.Missions, item => item.Quest == quest).State == MissionState.Done, due);
            Assert.Equal(9, world.HeroToll(hero, leg, capital));
        }

        AdvanceUntil(world, () => world.Day >= day + 15, day + 16);
        Assert.Equal(-1, Find(world, "04_" + answer));
        AdvanceUntil(world, () => Find(world, "04_" + answer) >= 0, day + 19);
        AgeRecord history = WorldLegacy.Record(world, "return-writ", "core:scenario/border_war", id,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(ReturnBeat("04_" + answer),
            Assert.Single(history.Decisions, item => item.Beat == ReturnBeat("02_choice")).EchoBeat);
    }

    private static bool KnowsStoryLore(CampaignWorld world, int id, string suffix) =>
        world.KnowsLore(world.LoreIndex(ContentId.Parse("core:lore/" + suffix)), -1, id);

    private static void CheckClosedGateRefuge(CampaignWorld world, CampaignSetup setup, int id, int county)
    {
        int pass = world.RegionIndexOf(ContentId.Parse("core:region/baeksugwan"));
        int tower = world.RegionIndexOf(ContentId.Parse("core:region/baramjae"));
        int Find(CampaignWorld current, string suffix) =>
            Enumerable.Range(0, current.SagaLog.Count).FirstOrDefault(i => current.SagaLog[i].Hero == id
                && current.SagaLog[i].Beat == current.BeatIndex(ReturnBeat(suffix)), -1);

        AdvanceUntil(world, () => Find(world, "06_occupied") >= 0, world.Day + 2);
        Assert.Equal(-1, Find(world, "05_late_writ"));
        RideTo(world, world.CharacterById(id)!, pass);
        AdvanceUntil(world, () => Find(world, "07_refuge") >= 0, world.Day + 3);
        int hearing = Find(world, "07_refuge");
        int day = world.SagaLog[hearing].Day;
        int court = world.Regions[pass].Owner;
        AgeRecord? publicKitchen = null;

        for (int choice = 0; choice < 3; choice++)
        {
            CampaignWorld path = Reload(world, setup);
            Character hero = path.CharacterById(id)!;
            path.Factions[court].Silver = 60;
            hero.Silver = 30;
            Answer(path, hero, hearing, choice);
            Assert.Equal(choice == 0 ? 26 : 60, path.Factions[court].Silver);
            Assert.Equal(choice == 1 ? 14 : 30, hero.Silver);
            if (choice == 0)
            {
                AdvanceUntil(path, () => Find(path, "08_petition") >= 0, path.Day + 3);
                ContentId quest = ContentId.Parse("core:quest/zz_guarantor_refuge_petition");
                Mission mission = Assert.Single(path.Missions, item => item.Quest == quest);
                Assert.Equal(tower, mission.Region);
                path.Advance(new SimCommand[] { new TakeMissionCommand
                {
                    Tick = path.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 0,
                    CharacterId = id, MissionId = mission.Id,
                } });
                Assert.Equal(MissionState.Taken, mission.State);

                CampaignWorld failed = Reload(path, setup);
                AdvanceUntil(failed, () => Find(failed, "10_refuge_late") >= 0, mission.DueDay + 5);
                Assert.Equal(-1, Find(failed, "09_refuge_0"));
                AgeRecord missed = WorldLegacy.Record(failed, "late-refuge", "core:scenario/border_war", id,
                    AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
                CheckInheritedKitchen(setup, missed, "late", 0, 30);
                RideTo(path, hero, tower);
                AdvanceUntil(path, () => mission.State == MissionState.Done, mission.DueDay);
                Assert.True(KnowsStoryLore(path, id, "zz_guarantor_refuge_receipt"));
            }
            else if (choice == 2)
            {
                RideTo(path, hero, county);
            }

            AdvanceUntil(path, () => path.Day >= day + 18, day + 19);
            Assert.Equal(-1, Find(path, "09_refuge_" + choice));
            AdvanceUntil(path, () => Find(path, "09_refuge_" + choice) >= 0, day + 22);
            Assert.Equal(-1, Find(path, "05_late_writ"));
            AgeRecord memory = WorldLegacy.Record(path, "closed-gate", "core:scenario/border_war", id,
                AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
            Assert.Equal(ReturnBeat("06_occupied"),
                Assert.Single(memory.Decisions, entry => entry.Beat == ReturnBeat("02_choice")).EchoBeat);
            Assert.Equal(ReturnBeat("09_refuge_" + choice),
                Assert.Single(memory.Decisions, entry => entry.Beat == ReturnBeat("07_refuge")).EchoBeat);
            if (choice == 0)
            {
                publicKitchen = memory;
                AgeRecord textOnly = memory with
                {
                    Decisions = memory.Decisions.Select(item => item with { EchoBeat = null }).ToArray(),
                };
                CheckInheritedKitchen(setup, textOnly, "public", 3, 18);
            }
            else if (choice == 1)
            {
                CheckInheritedKitchen(setup, memory, "private", 2, 12, publicKitchen);
            }
            else
            {
                CheckInheritedKitchen(setup, memory, "returned", 0, 30, publicKitchen);
            }
        }
    }

    private static void CheckInheritedKitchen(
        CampaignSetup setup, AgeRecord memory, string outcome, int grain, int reserve, AgeRecord? earlier = null)
    {
        AgeRecord[] ages = earlier is null ? [memory] : [earlier with { Number = memory.Number - 1 }, memory];
        var legacy = new WorldLegacy(ages);
        CampaignSetup inherited = setup.WithLegacy(WorldLegacy.FromBytes(legacy.ToBytes()));
        (CampaignWorld world, Character hero) = Start(inherited);
        int id = hero.Id;
        int pass = world.RegionIndexOf(ContentId.Parse("core:region/baeksugwan"));
        int county = world.RegionIndexOf(ContentId.Parse("core:region/cheonghahyeon"));
        hero.Region = pass;
        hero.Silver = 0;
        world.Advance(new SimCommand[] { new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 0, CharacterId = id, Needs = true,
        } });
        world.DailyOf(id)!.Rations = 0;
        world.Regions[pass].Food = grain + reserve;
        RoadDepartureQuote quote = world.QuoteRoadDeparture(hero, county)!.Value;
        Assert.Equal(grain > 0 ? 1 : 0, quote.GivenRations);
        Assert.Equal(0, quote.RationSilver);
        Assert.Equal(grain + reserve, world.Regions[pass].Food);

        if (grain > 0)
        {
            world.Regions[pass].Food--;
            Assert.Equal(0, world.QuoteRoadDeparture(hero, county)!.Value.GivenRations);
            world.Regions[pass].Food++;
            world.DailyOf(id)!.Rations = 1;
            Assert.Equal(0, world.QuoteRoadDeparture(hero, county)!.Value.GivenRations);
            world.DailyOf(id)!.Rations = 0;
            hero.Silver = 20;
            RoadDepartureQuote bought = world.QuoteRoadDeparture(hero, county)!.Value;
            Assert.Equal(outcome == "public" ? 1 : 0, bought.GivenRations);
            Assert.Equal((bought.Rations - bought.GivenRations) * CampaignWorld.MealPrice, bought.RationSilver);
            hero.Silver = 0;
        }

        CampaignWorld actual = Reload(world, inherited);
        Assert.Equal(quote, actual.QuoteRoadDeparture(actual.CharacterById(id)!, county)!.Value);
        actual.Advance(new SimCommand[] { new TravelCommand
        {
            Tick = actual.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 1, Region = county,
        } });
        Assert.Equal(county, actual.CharacterById(id)!.TravelTo);
        Assert.Equal(reserve, actual.Regions[pass].Food);
        Assert.Equal(quote.GivenRations, actual.DailyOf(id)!.Rations);
        Assert.Equal(0, actual.CharacterById(id)!.Silver);
        Assert.Equal(grain > 0 ? 1 : 0,
            actual.Events.Count(item => item.Kind == CampaignEventKind.RoadMealGiven && item.CharacterA == id));

        ContentId scene = ReturnBeat("11_kitchen_" + outcome);
        int Scene(CampaignWorld current) => Enumerable.Range(0, current.SagaLog.Count)
            .FirstOrDefault(i => current.SagaLog[i].Hero == id && current.SagaLog[i].Beat == current.BeatIndex(scene), -1);
        AdvanceUntil(world, () => world.Day >= 1, 2);
        Assert.Equal(-1, Scene(world));
        AgeSite inscription = Assert.Single(world.AgeSites, site => site.Kind == AgeSiteKind.Inscription && world.Sites[site.Site].Region == pass);
        AdvanceUntil(world, () => world.ExploreObstacle(hero, inscription.Site) is null, world.Day + 5);
        world.Advance(new SimCommand[] { new ExploreSiteCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 2, Site = inscription.Site, Press = true,
        } });
        AdvanceUntil(world, () => Scene(world) >= 0, world.Day + 2);
    }

    private static ContentId ReturnBeat(string suffix) => ContentId.Parse("core:saga/zz_guarantor_return_" + suffix);

    [Fact]
    public void TheBurialsSurfaceAtExcavationAndTheWorkCarriesItsBurialDecision()
    {
        CampaignSetup setup = Setup(711);
        (CampaignWorld world, Character hero) = Start(setup);
        int id = hero.Id;
        int worksite = world.RegionIndexOf(ContentId.Parse("core:region/taegyeong"));
        int village = world.RegionIndexOf(ContentId.Parse("core:region/baramjae"));
        ContentId burial = ContentId.Parse("core:saga/zz_graves_01_cut");
        int Find(CampaignWorld current, string suffix) =>
            Enumerable.Range(0, current.SagaLog.Count).FirstOrDefault(i => current.SagaLog[i].Hero == id
                && current.SagaLog[i].Beat == current.BeatIndex(ContentId.Parse("core:saga/zz_graves_" + suffix)), -1);

        AdvanceUntil(world, () => Entry(world, "01_funeral", hero) >= 0, 7);
        Answer(world, hero, Entry(world, "01_funeral", hero), 1);
        AdvanceUntil(world, () => Entry(world, "02_sealed_names", hero) >= 0, 25);
        RideTo(world, hero, worksite);
        AdvanceUntil(world, () => Entry(world, "04_restoration", hero) >= 0, 78);
        int restoration = Entry(world, "04_restoration", hero);
        Answer(world, hero, restoration, 1);

        int sponsor = world.SagaLog[restoration].Court;
        int building = Enumerable.Range(0, world.BuildingList.Count).First(b => world.BuildingList[b].Wonder
            && world.BuildingList[b].Culture == world.Factions[sponsor].Culture);
        BuildingDef project = world.BuildingList[building];
        int doctrine = world.DoctrineIndexOf(project.Doctrine!.Value);
        world.RealmOfFaction(sponsor).Known[doctrine] = true;
        world.RealmOfFaction(sponsor).Doctrines.Add(doctrine);
        world.RealmOf(worksite).Buildings.Clear();
        world.RealmOf(worksite).Development = 10;
        world.Factions[sponsor].Silver = 50_000;
        world.Advance(new SimCommand[] { new BuildCommand
        {
            Tick = world.Tick, PlayerId = sponsor, Sequence = 0, Region = worksite, Building = project.Id,
        } });
        int planned = world.BuildDays(sponsor, building);
        Assert.Equal(planned, world.RealmOf(worksite).ProjectDays);
        Assert.Equal(-1, Find(world, "01_cut"));

        CampaignWorld rushed = Reload(world, setup);
        Assert.True(rushed.CanHurry(sponsor, worksite));
        rushed.Advance(new SimCommand[] { new HurryBuildCommand
        {
            Tick = rushed.Tick, PlayerId = sponsor, Sequence = 0, Region = worksite,
        } });
        AdvanceUntil(rushed, () => Find(rushed, "04_without_survey") >= 0, rushed.Day + 3);
        Assert.Equal(-1, Find(rushed, "01_cut"));
        Assert.Contains(building, rushed.RealmOf(worksite).Buildings);

        AdvanceUntil(world, () => world.RealmOf(worksite).ProjectDays == planned - 7, world.Day + 9);
        Assert.Equal(-1, Find(world, "01_cut"));
        world = Reload(world, setup);
        AdvanceUntil(world, () => Find(world, "01_cut") >= 0, world.Day + 2);
        int hearing = Find(world, "01_cut");
        Assert.Equal(planned - 8, world.RealmOf(worksite).ProjectDays);
        SagaEntry entry = world.SagaLog[hearing];
        IReadOnlyList<SagaOption> choices = world.SagaBeats[entry.Beat].Options;
        Assert.Equal(sponsor, entry.Court);

        CampaignWorld lost = Reload(world, setup);
        lost.ForceCapture(worksite, sponsor == 0 ? 1 : 0);
        Assert.Equal("work", lost.SagaChoiceObstacle(entry, choices[0]));
        Assert.Null(lost.SagaChoiceObstacle(entry, choices[2]));
        CampaignWorld unaffordable = Reload(world, setup);
        unaffordable.Factions[sponsor].Silver = 20;
        Assert.Equal("silver", unaffordable.SagaChoiceObstacle(entry, choices[1]));

        AgeRecord? preserved = null;
        for (int answer = 0; answer < 3; answer++)
        {
            CampaignWorld path = Reload(world, setup);
            Character witness = path.CharacterById(id)!;
            int treasury = path.Factions[sponsor].Silver;
            int remaining = path.RealmOf(worksite).ProjectDays;
            Answer(path, witness, hearing, answer);
            Assert.Equal(treasury - (answer == 0 ? 56 : answer == 1 ? 34 : 0), path.Factions[sponsor].Silver);
            Assert.Equal(remaining + (answer == 0 ? 8 : answer == 1 ? 4 : 0), path.RealmOf(worksite).ProjectDays);
            int untilBuilt = path.Day + path.RealmOf(worksite).ProjectDays + 2;
            AdvanceUntil(path, () => Find(path, "02_completion") >= 0, untilBuilt);
            Assert.Equal(-1, Find(path, "04_without_survey"));
            int built = path.SagaLog[Find(path, "02_completion")].Day;
            if (answer == 1)
            {
                RideTo(path, witness, village);
            }

            AdvanceUntil(path, () => path.Day >= built + 16, built + 17);
            Assert.Equal(-1, Find(path, "03_" + answer));
            AdvanceUntil(path, () => Find(path, "03_" + answer) >= 0, built + 19);
            Assert.Single(Enumerable.Range(0, 3), option => Find(path, "03_" + option) >= 0);
            AgeRecord memory = WorldLegacy.Record(path, "two-burials", "core:scenario/border_war", id,
                AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
            Assert.Equal(ContentId.Parse("core:saga/zz_graves_03_" + answer),
                Assert.Single(memory.Decisions, decision => decision.Beat == burial).EchoBeat);
            if (answer == 0)
            {
                preserved = memory;
                CheckCampaignWithoutMemorialLayout(setup, memory);
            }

            CheckBurialMemorial(setup, memory, answer, answer == 0 ? null : preserved);
        }
    }

    private static void CheckBurialMemorial(CampaignSetup setup, AgeRecord memory, int burial, AgeRecord? earlier)
    {
        AgeRecord[] ages = earlier is null ? [memory] : [earlier, memory with { Number = earlier.Number + 1 }];
        var legacy = new WorldLegacy(ages);
        CampaignSetup inherited = setup.WithLegacy(WorldLegacy.FromBytes(legacy.ToBytes()));
        (CampaignWorld world, Character hero) = Start(inherited);
        int id = hero.Id;
        int capital = world.RegionIndexOf(ContentId.Parse("core:region/taegyeong"));
        int village = world.RegionIndexOf(ContentId.Parse("core:region/baramjae"));
        int intended = burial == 1 ? village : capital;
        ContentId hearingBeat = ContentId.Parse("core:saga/zz_graves_06_guests");
        int Event(CampaignWorld current, string suffix) =>
            Enumerable.Range(0, current.SagaLog.Count).FirstOrDefault(i => current.SagaLog[i].Hero == id
                && current.SagaLog[i].Beat == current.BeatIndex(ContentId.Parse("core:saga/zz_graves_" + suffix)), -1);
        AgeSite written = Assert.Single(world.AgeSites, mark => mark.Kind == AgeSiteKind.Inscription && world.Sites[mark.Site].Region == capital);
        RideTo(world, hero, capital);
        ReadMemorial(world, hero, written.Site);
        AdvanceUntil(world, () => world.Day >= 7, Math.Max(8, world.Day + 1));
        Assert.Equal(-1, Event(world, "06_guests"));

        if (burial == 2)
        {
            Assert.DoesNotContain(world.AgeSites, mark => mark.Kind == AgeSiteKind.Memorial);
            Assert.True(Event(world, "05_plan") >= 0);
            return;
        }

        AgeSite monument = Assert.Single(world.AgeSites, mark => mark.Kind == AgeSiteKind.Memorial);
        Assert.Equal(intended, world.Sites[monument.Site].Region);
        Assert.NotNull(world.MemorialOf(monument));
        Assert.True(monument.Site > written.Site);
        Assert.NotEqual(written.Site, monument.Site);
        if (world.LocationOf(hero) != intended)
        {
            Assert.Equal("far", world.MemorialRiteObstacle(hero, monument.Site));
        }
        RideTo(world, hero, intended);
        Assert.Equal("unread", world.MemorialRiteObstacle(hero, monument.Site));
        Assert.Equal("place", world.MemorialRiteObstacle(hero, written.Site));
        HonorMemorial(world, hero, monument.Site, prayer: false);
        Assert.Null(world.MemorialPrayerOf(hero, monument.Site));
        AdvanceUntil(world, () => world.Day >= 10, Math.Max(11, world.Day + 1));
        Assert.Equal(-1, Event(world, burial == 0 ? "05_path" : "05_vessels"));
        ReadMemorial(world, hero, monument.Site);
        world = Reload(world, inherited);
        hero = world.CharacterById(id)!;
        AgeSite stored = Assert.Single(world.AgeSites, mark => mark.Kind == AgeSiteKind.Memorial);
        Assert.Equal(monument, stored);
        Assert.Equal(SiteKnowledge.Visited, world.ExplorerOf(id)!.Sites[stored.Site]);

        bool prayed = burial == 1;
        void VerifyRite()
        {
            Assert.Null(world.MemorialRiteObstacle(hero, stored.Site, prayed));
            hero.Stress = 40;
            int piety = world.PietyOf(hero);
            HonorMemorial(world, hero, stored.Site, prayed);
            Assert.Equal(prayed, world.MemorialPrayerOf(hero, stored.Site));
            Assert.Equal(40 - (prayed ? CampaignWorld.PrayerMemorialCalm : CampaignWorld.SilentMemorialCalm), hero.Stress);
            Assert.Equal(piety + (prayed ? CampaignWorld.PrayerMemorialPiety : 0), world.PietyOf(hero));
            JournalEntry rite = Assert.Single(world.ExplorerOf(id)!.Journal, entry => entry.Kind == JournalKind.MemorialHonored);
            Assert.Equal(stored.Site, rite.Site);
            Assert.Equal(prayed ? 1 : 0, rite.Value);
            world = Reload(world, inherited);
            hero = world.CharacterById(id)!;
            Assert.Equal(prayed, world.MemorialPrayerOf(hero, stored.Site));
            Assert.Equal("honored", world.MemorialRiteObstacle(hero, stored.Site));
            HonorMemorial(world, hero, stored.Site, !prayed);
            Assert.Equal(prayed, world.MemorialPrayerOf(hero, stored.Site));
            Assert.Single(world.ExplorerOf(id)!.Journal, entry => entry.Kind == JournalKind.MemorialHonored);
        }

        if (prayed)
        {
            VerifyRite();
        }

        AdvanceUntil(world, () => Event(world, "06_guests") >= 0, world.Day + 2);
        int hearing = Event(world, "06_guests");
        Assert.Equal(-1, Event(world, "08_silence"));
        Assert.Equal(-1, Event(world, "08_prayer"));
        int court = world.Regions[intended].Owner;
        Assert.Equal(court, world.SagaLog[hearing].Court);
        int day = world.SagaLog[hearing].Day;
        world.Factions[court].Silver = 60;
        world.RealmOf(intended).Order = 50;
        Answer(world, hero, hearing, burial);
        Assert.Equal(burial == 0 ? 30 : 60, world.Factions[court].Silver);
        Assert.Equal(burial == 0 ? 54 : 50, world.RealmOf(intended).Order);
        RideTo(world, hero, burial == 0 ? village : capital);
        AdvanceUntil(world, () => world.Day > day + 18, day + 21);
        Assert.Equal(-1, Event(world, "07_" + burial));
        RideTo(world, hero, intended);
        AdvanceUntil(world, () => Event(world, "07_" + burial) >= 0, world.Day + 2);
        AgeRecord memoryOfGuests = WorldLegacy.Record(world, "memorial-guests", "core:scenario/border_war", id,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(ContentId.Parse("core:saga/zz_graves_07_" + burial),
            Assert.Single(memoryOfGuests.Decisions, choice => choice.Beat == hearingBeat).EchoBeat);

        if (!prayed)
        {
            AdvanceUntil(world, () => world.Day >= day + 28, day + 30);
            Assert.Equal(-1, Event(world, "08_silence"));
            Assert.Equal(-1, Event(world, "08_prayer"));
            Assert.Equal(-1, Event(world, "09_custom"));
            VerifyRite();
        }

        AdvanceUntil(world, () => Event(world, "09_custom") >= 0, world.Day + 2);
        int response = Event(world, prayed ? "08_prayer" : "08_silence");
        Assert.InRange(response, Event(world, "07_" + burial) + 1, Event(world, "09_custom") - 1);
        Assert.Equal(-1, Event(world, prayed ? "08_silence" : "08_prayer"));
        Assert.Equal(intended, world.SagaLog[response].Region);
        int custom = Event(world, "09_custom");
        Assert.Equal(intended, world.SagaLog[custom].Region);
        int customDay = world.SagaLog[custom].Day;
        Answer(world, hero, custom, burial);
        world = Reload(world, inherited);
        hero = world.CharacterById(id)!;
        Assert.Equal(-1, Event(world, "10_" + burial));
        int elsewhere = burial == 0 ? village : capital;
        RideTo(world, hero, elsewhere);
        AdvanceUntil(world, () => world.Day > customDay + 24, customDay + 27);
        Assert.Equal(-1, Event(world, "10_" + burial));
        RideTo(world, hero, intended);
        AdvanceUntil(world, () => Event(world, "10_" + burial) >= 0, world.Day + 2);
        Assert.Equal(-1, Event(world, "10_" + (1 - burial)));
        ContentId customBeat = ContentId.Parse("core:saga/zz_graves_09_custom");
        AgeRecord later = WorldLegacy.Record(world, "memorial-custom", "core:scenario/border_war", id,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        AgeDecision customMemory = Assert.Single(later.Decisions, choice => choice.Beat == customBeat);
        Assert.Equal(ContentId.Parse("core:saga/zz_graves_10_" + burial), customMemory.EchoBeat);
        Assert.Equal(world.RegionData(intended).Id, customMemory.Region);
        CheckInheritedMemorialCustom(setup, legacy, later, intended, elsewhere, carved: burial == 0);
    }

    private static void CheckInheritedMemorialCustom(CampaignSetup setup, WorldLegacy legacy, AgeRecord witnessed,
        int intended, int elsewhere, bool carved)
    {
        var annals = new WorldLegacy(legacy.Ages.Append(witnessed with { Number = legacy.Ages[^1].Number + 1 }));
        CampaignSetup next = setup.WithLegacy(WorldLegacy.FromBytes(annals.ToBytes()));
        (CampaignWorld opened, Character hero) = Start(next);
        int id = hero.Id;
        string chapter = carved ? "words" : "bench";
        string other = carved ? "bench" : "words";
        ContentId Beat(string suffix) => ContentId.Parse("core:saga/zz_graves_inherited_" + suffix);
        int Event(CampaignWorld world, string suffix) =>
            Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(i => world.SagaLog[i].Hero == id
                && world.SagaLog[i].Beat == world.BeatIndex(Beat(suffix)), -1);
        void ReadStone(CampaignWorld world, Character visitor, int region)
        {
            AgeSite stone = Assert.Single(world.AgeSites, mark =>
                mark.Kind == AgeSiteKind.Inscription && world.Sites[mark.Site].Region == region);
            ReadMemorial(world, visitor, stone.Site);
        }

        RideTo(opened, hero, intended);
        AdvanceUntil(opened, () => opened.Day >= 3, Math.Max(4, opened.Day + 1));
        Assert.Equal(-1, Event(opened, chapter));
        ReadStone(opened, hero, intended);
        AdvanceUntil(opened, () => Event(opened, chapter) >= 0, opened.Day + 2);
        Assert.Equal(-1, Event(opened, other));

        for (int option = 0; option < 2; option++)
        {
            CampaignWorld world = Reload(opened, next);
            hero = world.CharacterById(id)!;
            int decision = Event(world, chapter);
            SagaEntry entry = world.SagaLog[decision];
            Assert.Equal(intended, entry.Region);
            SagaOption paid = world.SagaBeats[entry.Beat].Options[0];
            if (carved)
            {
                Assert.Equal(world.Regions[intended].Owner, entry.Court);
                world.Factions[entry.Court].Silver = 0;
                Assert.Equal("silver", world.SagaChoiceObstacle(entry, paid));
                world.Factions[entry.Court].Silver = 60;
                world.RealmOf(intended).Order = 50;
            }
            else
            {
                hero.Silver = 0;
                Assert.Equal("personalSilver", world.SagaChoiceObstacle(entry, paid));
                hero.Silver = 60;
            }
            Answer(world, hero, decision, option);
            if (carved)
            {
                Assert.Equal(option == 0 ? 36 : 60, world.Factions[entry.Court].Silver);
                Assert.Equal(option == 0 ? 53 : 50, world.RealmOf(intended).Order);
            }
            else
            {
                Assert.Equal(option == 0 ? 48 : 60, hero.Silver);
            }

            string outcome = chapter + "_" + option;
            Assert.Equal(-1, Event(world, outcome));
            RideTo(world, hero, elsewhere);
            AdvanceUntil(world, () => world.Day >= entry.Day + 27, entry.Day + 29);
            Assert.Equal(-1, Event(world, outcome));
            world = Reload(world, next);
            hero = world.CharacterById(id)!;
            RideTo(world, hero, intended);
            AdvanceUntil(world, () => Event(world, outcome) >= 0, world.Day + 2);
            Assert.Equal(intended, world.SagaLog[Event(world, outcome)].Region);
            Assert.Equal(-1, Event(world, chapter + "_" + (1 - option)));
            AgeRecord record = WorldLegacy.Record(world, "memorial-custom-result-" + chapter + option,
                "core:scenario/border_war", id, AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
            Assert.Equal(Beat(outcome), Assert.Single(record.Decisions, choice => choice.Beat == Beat(chapter)).EchoBeat);
            if (carved)
            {
                CheckBlackMoonClothes(world, next, hero, intended, elsewhere, onTime: option == 0);
            }

            if (option == 0)
            {
                var renewed = new WorldLegacy(annals.Ages.Append(record with { Number = annals.Ages[^1].Number + 1 }));
                (CampaignWorld after, Character successor) = Start(setup.WithLegacy(renewed));
                RideTo(after, successor, intended);
                ReadStone(after, successor, intended);
                AdvanceUntil(after, () => after.Day >= 3, Math.Max(4, after.Day + 2));
                Assert.DoesNotContain(after.SagaLog, entry => entry.Hero == successor.Id && entry.Beat == after.BeatIndex(Beat(chapter)));
            }
        }
    }

    private static void CheckBlackMoonClothes(CampaignWorld world, CampaignSetup setup, Character hero,
        int home, int elsewhere, bool onTime)
    {
        int id = hero.Id;
        int pass = world.RegionIndexOf(ContentId.Parse("core:region/baeksugwan"));
        ContentId quest = ContentId.Parse("core:quest/zz_moon_carry_sleeve");
        ContentId Beat(string suffix) => ContentId.Parse("core:saga/zz_moon_carry_" + suffix);
        int Event(string suffix) => Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(i =>
            world.SagaLog[i].Hero == id && world.SagaLog[i].Beat == world.BeatIndex(Beat(suffix)), -1);

        AdvanceUntil(world, () => Event("01_sleeve") >= 0, world.Day + 2);
        Mission mission = Assert.Single(world.Missions, item => item.Quest == quest);
        Assert.Equal(id, mission.OfferedTo);
        Assert.Equal(pass, mission.Region);
        Assert.Equal(world.Regions[home].Owner, mission.Faction);
        Assert.Equal(MissionState.Open, mission.State);
        world.Advance(new SimCommand[] { new TakeMissionCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 0, MissionId = mission.Id, CharacterId = id,
        } });
        Assert.Equal(MissionState.Taken, mission.State);
        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        mission = Assert.Single(world.Missions, item => item.Quest == quest);
        Assert.Equal(mission.Id, world.MissionOf(id)!.Id);

        if (!onTime)
        {
            int due = mission.DueDay;
            AdvanceUntil(world, () => mission.State == MissionState.Failed, due + 2);
            Assert.Equal(-1, Event("03_late"));
        }
        RideTo(world, hero, pass);
        string arrival = onTime ? "02_arrived" : "03_late";
        AdvanceUntil(world, () => Event(arrival) >= 0, world.Day + 3);
        Assert.Equal(pass, world.SagaLog[Event(arrival)].Region);
        Assert.Equal(-1, Event(onTime ? "03_late" : "02_arrived"));
        Assert.Equal(onTime ? MissionState.Done : MissionState.Failed, mission.State);
        Assert.Equal(onTime, KnowsStoryLore(world, id, "zz_moon_carry_cloth"));

        RideTo(world, hero, elsewhere);
        AdvanceUntil(world, () => world.Day >= world.SagaLog[Event(arrival)].Day + 2,
            world.SagaLog[Event(arrival)].Day + 4);
        Assert.Equal(-1, Event("04_bell"));
        RideTo(world, hero, home);
        AdvanceUntil(world, () => Event("04_bell") >= 0, world.Day + 2);
        int rite = Event("04_bell");
        SagaEntry entry = world.SagaLog[rite];
        Assert.Equal(home, entry.Region);
        world.Factions[entry.Court].Silver = 60;
        world.RealmOf(home).Order = 50;
        hero.Stress = 40;
        int choice = onTime ? 0 : 1;
        Answer(world, hero, rite, choice);
        Assert.Equal(onTime ? 42 : 60, world.Factions[entry.Court].Silver);
        Assert.Equal(onTime ? 52 : 50, world.RealmOf(home).Order);
        Assert.Equal(onTime ? 40 : 37, hero.Stress);

        string outcome = "05_" + choice;
        Assert.Equal(-1, Event(outcome));
        RideTo(world, hero, elsewhere);
        AdvanceUntil(world, () => world.Day >= entry.Day + 22, entry.Day + 24);
        Assert.Equal(-1, Event(outcome));
        RideTo(world, hero, home);
        AdvanceUntil(world, () => Event(outcome) >= 0, world.Day + 2);
        Assert.Equal(-1, Event("05_" + (1 - choice)));
        AgeRecord age = WorldLegacy.Record(world, "moon-clothes-" + choice, "core:scenario/border_war", id,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        AgeDecision remembered = Assert.Single(age.Decisions, item => item.Beat == Beat("04_bell"));
        Assert.Equal(Beat(outcome), remembered.EchoBeat);
        CheckMoonHospitality(setup, age with { Number = 1, Decisions = [remembered] }, home, elsewhere, choice);
        if (!onTime)
        {
            var otherTown = remembered with { Region = world.RegionData(elsewhere).Id };
            CheckMoonHospitality(setup, age with { Number = 1, Decisions = [otherTown] }, elsewhere, home, choice);
        }
    }

    private static void CheckMoonHospitality(CampaignSetup setup, AgeRecord age, int home, int elsewhere, int choice)
    {
        var annals = new WorldLegacy([age]);
        CampaignSetup inherited = setup.WithLegacy(WorldLegacy.FromBytes(annals.ToBytes()));
        (CampaignWorld world, Character hero) = Start(inherited);
        int id = hero.Id;
        RideTo(world, hero, home);
        AgeSite stone = Assert.Single(world.AgeSites, mark => mark.Kind == AgeSiteKind.Inscription
            && world.Sites[mark.Site].Region == home);
        int scene = world.BeatIndex(ContentId.Parse("core:saga/zz_moon_carry_inherited_" + choice));
        int otherScene = world.BeatIndex(ContentId.Parse("core:saga/zz_moon_carry_inherited_" + (1 - choice)));
        Assert.DoesNotContain(world.SagaLog, entry => entry.Beat == scene);
        ReadMemorial(world, hero, stone.Site);
        AdvanceUntil(world, () => world.SagaLog.Any(entry => entry.Beat == scene && entry.Hero == id), world.Day + 2);
        Assert.DoesNotContain(world.SagaLog, entry => entry.Beat == otherScene && entry.Hero == id);
        Assert.Null(world.AgeRoadMealAt(elsewhere));

        world.Advance(new SimCommand[] { new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 0, CharacterId = id, Needs = true,
        } });
        int destination = world.LinksOf(home).First(region => world.TravelObstacle(hero, region) is null);
        int grain = choice == 0 ? 3 : 2;
        int reserve = choice == 0 ? 22 : 10;
        world.DailyOf(id)!.Rations = 0;
        world.Regions[home].Food = grain + reserve - 1;
        hero.Silver = 0;
        Assert.Equal(0, world.QuoteRoadDeparture(hero, destination)!.Value.GivenRations);
        world.Regions[home].Food++;
        world.DailyOf(id)!.Rations = 1;
        Assert.Equal(0, world.QuoteRoadDeparture(hero, destination)!.Value.GivenRations);
        world.DailyOf(id)!.Rations = 0;
        hero.Silver = CampaignWorld.MealPrice;
        RoadDepartureQuote withSilver = world.QuoteRoadDeparture(hero, destination)!.Value;
        Assert.Equal(choice == 0 ? 1 : 0, withSilver.GivenRations);
        Assert.Equal((withSilver.Rations - withSilver.GivenRations) * CampaignWorld.MealPrice, withSilver.RationSilver);

        hero.Silver = 0;
        RoadDepartureQuote offered = world.QuoteRoadDeparture(hero, destination)!.Value;
        Assert.Equal(1, offered.GivenRations);
        Assert.Equal(choice == 0 ? "종루 부엌" : "이웃집 부엌", offered.GivenRationSource!.Ko);
        Assert.Equal(grain + reserve, world.Regions[home].Food);
        CheckMoonKitchenShortage(world, inherited, id, home, elsewhere, choice);
        world = Reload(world, inherited);
        hero = world.CharacterById(id)!;
        Assert.Equal(offered, world.QuoteRoadDeparture(hero, destination)!.Value);
        world.Advance(new SimCommand[] { new TravelCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 0, Region = destination,
        } });
        Assert.Equal(destination, hero.TravelTo);
        Assert.Equal(1, world.DailyOf(id)!.Rations);
        Assert.Equal(reserve, world.Regions[home].Food);
        CampaignEvent meal = Assert.Single(world.Events, item => item.Kind == CampaignEventKind.RoadMealGiven && item.CharacterA == id);
        Assert.Equal(home, meal.Region);
    }

    private static void CheckMoonKitchenShortage(CampaignWorld source, CampaignSetup setup, int id,
        int home, int elsewhere, int choice)
    {
        CampaignWorld world = Reload(source, setup);
        Character hero = world.CharacterById(id)!;
        ContentId Beat(string suffix) => ContentId.Parse("core:saga/zz_moon_carry_shortage" + suffix);
        int Event(CampaignWorld current, string suffix) =>
            Enumerable.Range(0, current.SagaLog.Count).FirstOrDefault(i => current.SagaLog[i].Hero == id
                && current.SagaLog[i].Beat == current.BeatIndex(Beat(suffix)), -1);

        world.Regions[home].Food = 120;
        AdvanceUntil(world, () => world.Day >= 2, Math.Max(3, world.Day + 1));
        Assert.Equal(-1, Event(world, ""));
        int famine = Enumerable.Range(0, world.HardshipList.Count)
            .Single(i => world.HardshipList[i].Id == ContentId.Parse("core:hardship/famine"));
        world.BreakOut(home, famine);
        world.Regions[home].Food = 0;
        AdvanceUntil(world, () => Event(world, "") >= 0, world.Day + 2);
        int decision = Event(world, "");
        SagaEntry entry = world.SagaLog[decision];
        Assert.Equal(home, entry.Region);
        Assert.Equal(home, world.LocationOf(hero));
        SagaOption share = world.SagaBeats[entry.Beat].Options[0];
        DailyRecord pack = world.DailyOf(id)!;
        pack.Rations = 0;
        Assert.Equal("packedRations", world.SagaChoiceObstacle(entry, share));
        pack.Rations = 2;
        hero.Region = elsewhere;
        Assert.Equal("rationVisit", world.SagaChoiceObstacle(entry, share));
        hero.Region = home;
        LifeRecord life = world.LifeOrNew(hero);
        life.BusyUntil = Math.Max(life.BusyUntil, world.Tick + 1);
        Assert.Null(world.SagaChoiceObstacle(entry, share));
        int food = world.Regions[home].Food;
        Answer(world, hero, decision, choice);
        Assert.Equal(choice == 0 ? 1 : 2, pack.Rations);
        Assert.Equal(food, world.Regions[home].Food);
        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        Assert.Equal(choice == 0 ? 1 : 2, world.DailyOf(id)!.Rations);
        Assert.False(world.SagaWaits(decision));

        string outcome = "_" + choice;
        Assert.Equal(-1, Event(world, outcome));
        RideTo(world, hero, elsewhere);
        AdvanceUntil(world, () => world.Day > entry.Day + 13, entry.Day + 16);
        Assert.Equal(-1, Event(world, outcome));
        RideTo(world, hero, home);
        AdvanceUntil(world, () => Event(world, outcome) >= 0, world.Day + 2);
        Assert.Equal(-1, Event(world, "_" + (1 - choice)));
        AgeRecord memory = WorldLegacy.Record(world, "moon-kitchen-shortage-" + choice, "core:scenario/border_war", id,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(Beat(outcome), Assert.Single(memory.Decisions, item => item.Beat == Beat("")).EchoBeat);
    }

    private static void HonorMemorial(CampaignWorld world, Character hero, int site, bool prayer)
    {
        world.Advance(new SimCommand[] { new HonorMemorialCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, Site = site, Prayer = prayer,
        } });
    }

    private static void ReadMemorial(CampaignWorld world, Character hero, int site)
    {
        AdvanceUntil(world, () => world.ExploreObstacle(hero, site) is null, world.Day + 7);
        world.Advance(new SimCommand[] { new ExploreSiteCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, Site = site, Press = true,
        } });
        Assert.Equal(SiteKnowledge.Visited, world.ExplorerOf(hero.Id)!.Sites[site]);
    }

    private static void CheckCampaignWithoutMemorialLayout(CampaignSetup modern, AgeRecord memory)
    {
        string core = Path.Combine(RepoPaths.ContentRoot, "core");
        ContentDatabase before = ContentDatabase.Load(Directory.EnumerateFiles(core, "*.json", SearchOption.AllDirectories)
            .Where(path => !Path.GetFileName(path).StartsWith("zz_graves_05_", StringComparison.Ordinal)
                && !Path.GetFileName(path).StartsWith("zz_graves_inherited_", StringComparison.Ordinal)
                && !Path.GetFileName(path).StartsWith("zz_moon_carry_", StringComparison.Ordinal)
                && Path.GetFileName(path) is not ("zz_graves_06_guests.json" or "zz_graves_07_0.json" or "zz_graves_07_1.json"
                    or "zz_graves_08_silence.json" or "zz_graves_08_prayer.json" or "zz_graves_09_custom.json"
                    or "zz_graves_10_0.json" or "zz_graves_10_1.json"))
            .Select(path =>
            {
                string relative = Path.GetRelativePath(RepoPaths.ContentRoot, path).Replace('\\', '/');
                byte[] bytes = File.ReadAllBytes(path);
                if (relative is "core/saga/zz_graves_03_0.json" or "core/saga/zz_graves_03_1.json")
                {
                    JsonObject beat = JsonNode.Parse(bytes)!.AsObject();
                    Assert.True(beat["annalsEcho"]!.AsObject().Remove("memorial"));
                    bytes = System.Text.Encoding.UTF8.GetBytes(beat.ToJsonString());
                }

                return new ContentFile(relative, bytes);
            }));
        var legacy = new WorldLegacy(new[] { memory });
        (CampaignWorld old, Character hero) = Start(Setup(711, before).WithLegacy(legacy));
        int capital = old.RegionIndexOf(ContentId.Parse("core:region/taegyeong"));
        int id = hero.Id;
        RideTo(old, hero, capital);
        AgeSite written = Assert.Single(old.AgeSites, mark => mark.Kind == AgeSiteKind.Inscription && old.Sites[mark.Site].Region == capital);
        ReadMemorial(old, hero, written.Site);

        CampaignWorld loaded = Reload(old, modern.WithLegacy(legacy));
        Assert.Equal(old.Sites.Count, loaded.Sites.Count);
        Assert.Equal(old.AgeSites, loaded.AgeSites);
        Assert.Equal(SiteKnowledge.Visited, loaded.ExplorerOf(id)!.Sites[written.Site]);
        Assert.DoesNotContain(loaded.AgeSites, mark => mark.Kind == AgeSiteKind.Memorial);
    }

    private static void PlayCommission(CampaignWorld world, CampaignSetup setup, int heroId, int sponsor, int seat,
        int building, string design, int answer)
    {
        Character hero = world.CharacterById(heroId)!;
        Assert.Equal(-1, world.ServiceOf(hero));
        PlayMoonWatch(Reload(world, setup), setup, heroId, sponsor, seat, design, answer);
        RideTo(world, hero, seat);
        string commission = $"11_{design}_commission";
        AdvanceUntil(world, () => world.Day >= 44, 45);
        Assert.True(world.RealmOf(seat).ProjectDays > 0);
        Assert.Equal(-1, Entry(world, commission, hero));
        Assert.Equal(world.Victory.WonderDays, world.WonderDaysNeeded(sponsor));

        AdvanceUntil(world, () => Entry(world, commission, hero) >= 0, world.Day + 52);
        Assert.Contains(building, world.RealmOf(seat).Buildings);
        int entry = Entry(world, commission, hero);
        SagaEntry hearing = world.SagaLog[entry];
        Assert.Equal(sponsor, hearing.Court);
        Assert.Equal(seat, hearing.Region);
        string other = design == "central" ? "shared" : "central";
        Assert.Equal(-1, Entry(world, $"11_{other}_commission", hero));
        SagaBeatDef beat = world.SagaBeats[hearing.Beat];
        SagaWonderTerms terms = Assert.IsType<SagaWonderTerms>(beat.Options[answer].WonderTerms);
        Assert.Null(world.SagaChoiceObstacle(hearing, beat.Options[answer]));

        if (answer == 0)
        {
            PlayHarvestNoticeCommission(Reload(world, setup), setup, heroId, entry, design);
            if (design == "central")
            {
                AssertCommissionAfterCapture(Reload(world, setup), heroId, sponsor, seat, entry);
            }
        }

        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        int orderBefore = world.RealmOf(seat).Order;
        Answer(world, hero, entry, answer);
        Assert.Equal(Math.Clamp(orderBefore + terms.Order, 0, CampaignWorld.MaxOrder), world.RealmOf(seat).Order);
        int standing = world.Victory.WonderDays + terms.Days;
        Assert.Equal(standing, world.WonderDaysNeeded(sponsor));
        Assert.Equal("workTerms", world.SagaChoiceObstacle(hearing, beat.Options[1 - answer]));

        if (answer == 0 && design == "central")
        {
            CampaignWorld interrupted = Reload(world, setup);
            int rival = Enumerable.Range(0, interrupted.Factions.Count).First(faction => faction != sponsor);
            interrupted.ForceCapture(seat, rival);
            Assert.Equal(-1, interrupted.RealmOfFaction(sponsor).WonderDay);
            Assert.Equal(interrupted.Victory.WonderDays, interrupted.WonderDaysNeeded(sponsor));
            Assert.Equal(interrupted.Victory.WonderDays, interrupted.WonderDaysNeeded(rival));
            interrupted.ForceCapture(seat, sponsor);
            Assert.Equal(interrupted.Day, interrupted.RealmOfFaction(sponsor).WonderDay);
            Assert.Equal(standing, interrupted.WonderDaysNeeded(sponsor));
        }

        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        Assert.Equal(standing, world.WonderDaysNeeded(sponsor));
        int pass = world.RegionIndexOf(ContentId.Parse("core:region/baramjae"));
        RideTo(world, hero, pass);
        string ending = $"12_{design}_{answer}";
        AdvanceUntil(world, () => Entry(world, ending, hero) >= 0, hearing.Day + 26);
        Assert.Equal(-1, Entry(world, $"12_{design}_{1 - answer}", hero));
        AgeRecord witness = WorldLegacy.Record(world, "commission", "core:scenario/border_war", heroId,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(Id("saga", ending), Assert.Single(witness.Decisions, decision => decision.Beat == beat.Id).EchoBeat);

        int expectedVictoryDay = Math.Max(world.Victory.MinDay, world.RealmOfFaction(sponsor).WonderDay + standing);
        AdvanceUntil(world, () => world.Day >= expectedVictoryDay - 1, expectedVictoryDay);
        Assert.Equal(-1, world.Victor);
        Assert.Equal(-1, Entry(world, "14_the_second_rope", hero));
        AdvanceUntil(world, () => world.Victor >= 0, expectedVictoryDay + 2);
        Assert.Equal(sponsor, world.Victor);
        Assert.Equal(VictoryKind.Heavenspire, world.VictoryKind);
        Assert.Equal(expectedVictoryDay, world.VictoryDay);

        PlayVictoryAnnals(world, setup, hero.Id, design, answer);
    }

    private static void PlayHarvestNoticeDesign(CampaignWorld world, CampaignSetup setup, int heroId, int council, int building)
    {
        Character hero = world.CharacterById(heroId)!;
        SagaEntry entry = world.SagaLog[council];
        SagaOption notice = world.SagaBeats[entry.Beat].Options[4];
        Assert.Equal("evidence", world.SagaChoiceObstacle(entry, notice));
        ReadHarvestLettersAtTheArchive(world, hero);
        Assert.True(world.SagaChoiceKnown(entry, notice));
        hero.Silver = 31;
        Assert.Equal("personalSilver", world.SagaChoiceObstacle(entry, notice));
        hero.Silver = 32;
        Assert.Null(world.SagaChoiceObstacle(entry, notice));
        int duration = world.BuildDays(entry.Court, building);
        Answer(world, hero, council, 4);
        Assert.Equal(4, world.SagaChosen(council));
        Assert.Equal(0, hero.Silver);

        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        Assert.Equal(duration + 6, world.BuildDays(entry.Court, building));
        int pass = world.RegionIndexOf(ContentId.Parse("core:region/baramjae"));
        ContentId outcome = Id("saga", "harvest_01_notice");
        var visit = new SagaVisit(council, pass, entry.Day + 18);
        Assert.Contains(visit, world.PromisedSagaVisits(heroId));
        RideTo(world, hero, pass);
        Assert.Equal(-1, Entry(world, "harvest_01_notice", hero));
        AdvanceUntil(world, () => Entry(world, "harvest_01_notice", hero) >= 0, visit.EarliestDay + 2);
        Assert.DoesNotContain(visit, world.PromisedSagaVisits(heroId));
        AgeRecord age = WorldLegacy.Record(world, "harvest-notice", "core:scenario/border_war", heroId, AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(outcome, Assert.Single(age.Decisions, decision => decision.Beat == Id("saga", "04_restoration")).EchoBeat);

        RideTo(world, hero, entry.Region);
        AdvanceUntil(world, () => Entry(world, "05_shared", hero) >= 0, entry.Day + 31);
        Assert.Equal(-1, Entry(world, "05_central", hero));
    }

    private static void PlayHarvestNoticeCommission(CampaignWorld world, CampaignSetup setup, int heroId, int question, string design)
    {
        Character hero = world.CharacterById(heroId)!;
        SagaEntry entry = world.SagaLog[question];
        int answer = design == "central" ? 6 : 8;
        SagaOption notice = world.SagaBeats[entry.Beat].Options[answer];
        Assert.Equal("evidence", world.SagaChoiceObstacle(entry, notice));
        ReadHarvestLettersAtTheArchive(world, hero);
        Assert.True(world.SagaChoiceKnown(entry, notice));
        Assert.True(world.SagaWaits(question));
        SagaRegionalJudgment payment = Assert.IsType<SagaRegionalJudgment>(notice.RegionalJudgment);
        SagaWonderTerms terms = Assert.IsType<SagaWonderTerms>(notice.WonderTerms);
        world.Factions[entry.Court].Silver = payment.Cost - 1;
        Assert.Equal("silver", world.SagaChoiceObstacle(entry, notice));
        world.Factions[entry.Court].Silver = payment.Cost;
        int initialOrder = world.RealmOf(entry.Region).Order;
        int initialDays = world.WonderDaysNeeded(entry.Court);
        Assert.Null(world.SagaChoiceObstacle(entry, notice));
        Answer(world, hero, question, answer);
        Assert.Equal(answer, world.SagaChosen(question));
        Assert.Equal(0, world.Factions[entry.Court].Silver);
        Assert.Equal(Math.Clamp(initialOrder + terms.Order, 0, CampaignWorld.MaxOrder), world.RealmOf(entry.Region).Order);
        Assert.Equal(initialDays + terms.Days, world.WonderDaysNeeded(entry.Court));

        string place = design == "central" ? "baeksugwan" : "baramjae";
        int destination = world.RegionIndexOf(ContentId.Parse("core:region/" + place));
        string ending = "harvest_02_" + place;
        var visit = new SagaVisit(question, destination, entry.Day + 20);
        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        Assert.Contains(visit, world.PromisedSagaVisits(heroId));
        RideTo(world, hero, destination);
        AdvanceUntil(world, () => Entry(world, ending, hero) >= 0, visit.EarliestDay + 2);
        Assert.DoesNotContain(visit, world.PromisedSagaVisits(heroId));
        AgeRecord age = WorldLegacy.Record(world, "harvest-commission", "core:scenario/border_war", heroId, AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(Id("saga", ending), Assert.Single(age.Decisions, decision => decision.Beat == world.SagaBeats[entry.Beat].Id).EchoBeat);
    }

    private static void ReadHarvestLettersAtTheArchive(CampaignWorld world, Character hero)
    {
        int archive = world.RegionIndexOf(ContentId.Parse("core:region/taegyeong"));
        int evidence = world.LoreIndex(ContentId.Parse(CampaignKaramsarAshesTests.WinterNoticeEvidence));
        Assert.Equal(archive, hero.Region);
        Assert.Equal(-1, Entry(world, "03_harvest_notice", hero));
        Assert.False(world.KnowsLore(evidence, -1, hero.Id));
        // The border scenario omits Beltasar. Supply the winter record that a full campaign would carry into this meeting.
        int winter = world.BeatIndex(ContentId.Parse("core:saga/zz_karamsar_ashes_grain_05_winter_both"));
        typeof(CampaignWorld).GetMethod("FireBeat", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(world, new object?[] { winter, -1, hero, archive });
        AdvanceUntil(world, () => Entry(world, "03_harvest_notice", hero) >= 0, world.Day + 2);
        Assert.True(world.KnowsLore(evidence, -1, hero.Id));
    }

    private static void PlayMoonWatch(CampaignWorld world, CampaignSetup setup, int heroId, int sponsor, int seat,
        string design, int funeral)
    {
        Character hero = world.CharacterById(heroId)!;
        int home = world.RegionIndexOf(ContentId.Parse("core:region/baramjae"));
        int pass = world.RegionIndexOf(ContentId.Parse("core:region/baeksugwan"));
        string account = funeral == 0 ? "moonwatch_01_public" : "moonwatch_01_sealed";
        string other = funeral == 0 ? "moonwatch_01_sealed" : "moonwatch_01_public";
        const string witness = "moonwatch_02_observer";
        string commission = $"11_{design}_commission";
        int option = design == "central" ? 5 : 7;

        RideTo(world, hero, seat);
        AdvanceUntil(world, () => Entry(world, $"05_{design}", hero) >= 0, world.Day + 40);
        Assert.Equal(-1, Entry(world, account, hero));
        RideTo(world, hero, home);
        AdvanceUntil(world, () => Entry(world, account, hero) >= 0, world.Day + 45);
        Assert.Equal(-1, Entry(world, other, hero));
        Assert.Equal(-1, Entry(world, witness, hero));

        if (funeral == 0)
        {
            CampaignWorld withoutWitness = Reload(world, setup);
            Character visitor = withoutWitness.CharacterById(heroId)!;
            RideTo(withoutWitness, visitor, seat);
            AdvanceUntil(withoutWitness, () => Entry(withoutWitness, commission, visitor) >= 0, withoutWitness.Day + 55);
            SagaEntry hearingWithout = withoutWitness.SagaLog[Entry(withoutWitness, commission, visitor)];
            Assert.False(withoutWitness.SagaChoiceKnown(hearingWithout, withoutWitness.SagaBeats[hearingWithout.Beat].Options[option]));
        }

        RideTo(world, hero, pass);
        AdvanceUntil(world, () => Entry(world, witness, hero) >= 0, world.Day + 3);
        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        RideTo(world, hero, seat);
        AdvanceUntil(world, () => Entry(world, commission, hero) >= 0, world.Day + 54);
        int question = Entry(world, commission, hero);
        SagaEntry entry = world.SagaLog[question];
        SagaOption oversight = world.SagaBeats[entry.Beat].Options[option];
        Assert.True(world.SagaChoiceKnown(entry, oversight));
        int cost = design == "central" ? 28 : 20;
        int days = design == "central" ? 6 : 3;
        int order = design == "central" ? 12 : 9;
        world.Factions[sponsor].Silver = cost - 1;
        Assert.Equal("silver", world.SagaChoiceObstacle(entry, oversight));
        world.Factions[sponsor].Silver = cost;
        world.RealmOf(seat).Order = 50;
        Answer(world, hero, question, option);
        Assert.Equal(0, world.Factions[sponsor].Silver);
        Assert.Equal(50 + order, world.RealmOf(seat).Order);
        Assert.Equal(world.Victory.WonderDays + days, world.WonderDaysNeeded(sponsor));

        string outcome = $"moonwatch_03_{design}";
        int destination = design == "central" ? pass : home;
        var appointment = new SagaVisit(question, destination, entry.Day + 22);
        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        Assert.Contains(appointment, world.PromisedSagaVisits(heroId));
        AdvanceUntil(world, () => world.Day >= appointment.EarliestDay, appointment.EarliestDay + 1);
        Assert.Equal(-1, Entry(world, outcome, hero));
        RideTo(world, hero, destination);
        AdvanceUntil(world, () => Entry(world, outcome, hero) >= 0, world.Day + 3);
        Assert.DoesNotContain(appointment, world.PromisedSagaVisits(heroId));
        AgeRecord record = WorldLegacy.Record(world, "moonwatch", "core:scenario/border_war", heroId,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(Id("saga", outcome), Assert.Single(record.Decisions,
            decision => decision.Beat == Id("saga", commission)).EchoBeat);
    }

    private static void PlayVictoryAnnals(CampaignWorld world, CampaignSetup setup, int heroId, string design, int answer)
    {
        const string key = "the-second-rope";
        const string scenario = "core:scenario/border_war";
        var names = new PlainLegacyNames(Content.Value);
        CampaignSetup previous = Setup(711, BeforeVigil.Value);
        world = Reload(world, previous);
        DirectoryInfo directory = Directory.CreateTempSubdirectory("hanul-finished-age-");
        string path = Path.Combine(directory.FullName, "annals.hleg");

        try
        {
            Character hero = world.CharacterById(heroId)!;
            string introduction = $"13_{design}_victory";
            Assert.True(Entry(world, introduction, hero) >= 0);
            string other = design == "central" ? "shared" : "central";
            Assert.Equal(-1, Entry(world, $"13_{other}_victory", hero));
            const string hearing = "14_the_second_rope";
            int entry = Entry(world, hearing, hero);
            Assert.True(entry >= 0);
            CampaignWorld earlierSave = Reload(world, previous);

            var manuscript = ContentId.Parse("core:book/zz_the_two_bells");
            var temple = ContentId.Parse("core:structure/temple");
            Assert.NotEqual(world.BookIndex(manuscript), world.BookOnShelf(hero, temple).Book);

            if (design == "central" && answer == 0)
            {
                WorldLegacyFile.Record(path, _ => WorldLegacy.Record(world, key, scenario, heroId, AgeEnding.LaidDown, names));
            }

            (WorldLegacy first, AgeArchiveChange change) = Write(world);
            Assert.Equal(AgeArchiveChange.Recorded, change);
            AgeRecord atVictory = Assert.Single(first.Ages);
            Assert.Equal(AgeEnding.Heavenspire, atVictory.Ending);
            Assert.Equal(world.VictoryDay, atVictory.Days);
            Assert.DoesNotContain(atVictory.Decisions, choice => choice.Beat == Id("saga", hearing));

            Answer(world, hero, entry, answer);
            if (design == "central" && answer == 0)
            {
                CampaignWorld reading = Reload(world, previous);
                Character reader = reading.CharacterById(heroId)!;
                int book = reading.BookIndex(manuscript);
                Assert.True(book >= 0);
                Assert.False(reading.HasRead(heroId, book));
                Assert.Equal((book, false), reading.BookOnShelf(reader, temple));
                Character visitor = reading.People.First(person => person.Id != heroId && reading.MayTravel(person));
                visitor.Region = reader.Region;
                visitor.TravelTo = -1;
                Assert.Equal(reader.Region, reading.LocationOf(visitor));
                Assert.NotEqual(book, reading.BookOnShelf(visitor, temple).Book);

                int silver = reader.Silver;
                reading.Advance([new BrowseBooksCommand
                {
                    Tick = reading.Tick, PlayerId = CampaignWorld.HeroPlayerId(heroId), Sequence = 0, Structure = temple,
                }]);
                Assert.Equal(silver, reader.Silver);
                Assert.Contains(reading.Events, item => item.Kind == CampaignEventKind.BookRead && item.CharacterA == heroId && item.Value == book);
                Assert.True(Reload(reading, previous).HasRead(heroId, book));
            }

            (WorldLegacy withAnswer, change) = Write(world);
            Assert.Equal(AgeArchiveChange.Amended, change);
            AgeDecision opted = Assert.Single(Assert.Single(withAnswer.Ages).Decisions, choice => choice.Beat == Id("saga", hearing));
            Assert.Null(opted.Echo);

            world = Reload(world, previous);
            hero = world.CharacterById(heroId)!;
            string outcome = answer == 0 ? "15_rope_public" : "15_rope_families";
            if (answer == 0)
            {
                RideTo(world, hero, world.RegionIndexOf(ContentId.Parse("core:region/taegyeong")));
            }

            AdvanceUntil(world, () => Entry(world, outcome, hero) >= 0, world.SagaLog[entry].Day + 23);
            int town = world.RegionIndexOf(ContentId.Parse("core:region/baramjae"));
            Assert.Equal(ContentId.Parse(answer == 0 ? "core:festival/zz_second_bell_public" : "core:festival/zz_second_bell_families"),
                Assert.Single(world.LocalObservancesAt(town)).Festival.Id);
            if (design == "central" && answer == 0)
            {
                byte[] beforeRetry = File.ReadAllBytes(path);
                using (var writer = new FileStream(path + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    Assert.Throws<IOException>(() => Write(world));
                    Assert.Equal(beforeRetry, File.ReadAllBytes(path));
                }
            }

            (WorldLegacy finished, change) = Write(world);
            Assert.Equal(AgeArchiveChange.Amended, change);
            AgeRecord amended = Assert.Single(finished.Ages);
            Assert.Equal(atVictory.Number, amended.Number);
            Assert.Equal(atVictory.Days, amended.Days);
            Assert.Equal(atVictory.Ending, amended.Ending);
            Assert.Equal(atVictory.Realms, amended.Realms);
            Assert.Equal(atVictory.People, amended.People);
            AgeDecision witnessed = Assert.Single(amended.Decisions, choice => choice.Beat == Id("saga", hearing));
            Assert.Equal(Id("saga", outcome), witnessed.EchoBeat);

            byte[] primary = File.ReadAllBytes(path);
            byte[] backup = File.ReadAllBytes(path + ".bak");
            Assert.Equal(AgeArchiveChange.Unchanged, Write(world).Change);
            Assert.Equal(AgeArchiveChange.Unchanged, Write(earlierSave).Change);
            Character otherHero = earlierSave.CharacterById(heroId)!;
            Answer(earlierSave, otherHero, entry, 1 - answer);
            Assert.Equal(AgeArchiveChange.Unchanged, Write(earlierSave).Change);
            Assert.Equal(primary, File.ReadAllBytes(path));
            Assert.Equal(backup, File.ReadAllBytes(path + ".bak"));

            CampaignWorld future = CampaignWorld.Create(setup.WithLegacy(finished));
            int home = future.RegionIndexOf(ContentId.Parse("core:region/baramjae"));
            AgeSite inscription = Assert.Single(future.AgeSites, mark => mark.Kind == AgeSiteKind.Inscription && future.Sites[mark.Site].Region == home);
            Assert.Contains(future.InscribedDecisions(inscription), record => record.Decision == witnessed);
            if (answer == 1 && design == "central")
                PlayInheritedFamilyLetters(setup, finished);
            PlayVigil(world, setup, heroId, answer, path, key, scenario, atVictory, names);
        }
        finally
        {
            foreach (FileInfo file in directory.GetFiles())
            {
                file.Delete();
            }

            directory.Delete();
        }

        (WorldLegacy Archive, AgeArchiveChange Change) Write(CampaignWorld current) => WorldLegacyFile.RecordConclusion(
            path, current, key, scenario, heroId, WorldLegacy.EndingOf(current, lineEnded: false), names);
    }

    private static void PlayInheritedFamilyLetters(CampaignSetup setup, WorldLegacy legacy)
    {
        CampaignSetup inherited = setup.WithLegacy(WorldLegacy.FromBytes(legacy.ToBytes()));
        var (first, visitor) = Start(inherited);
        int home = visitor.Region, heroId = visitor.Id;
        int ferry = first.RegionIndexOf(ContentId.Parse("core:region/baeksugwan"));
        const string family = "inherited_families_";
        const string letter = family + "04_reply";
        AgeSite inscription = Assert.Single(first.AgeSites, mark => mark.Kind == AgeSiteKind.Inscription
            && first.Sites[mark.Site].Region == home);
        AdvanceUntil(first, () => first.Day >= 2, 3);
        Assert.Equal(-1, Entry(first, family + "01", visitor));
        ReadMemorial(first, visitor, inscription.Site);
        AdvanceUntil(first, () => Entry(first, family + "01", visitor) >= 0, first.Day + 2);

        SagaVisit festival = Assert.Single(first.PromisedSagaVisits(heroId), visit => visit.Festival >= 0
            && first.FestivalDefs[visit.Festival].Id == ContentId.Parse("core:festival/zz_second_bell_families"));
        Assert.Equal(home, festival.Region);
        AdvanceUntil(first, () => Entry(first, family + "02", visitor) >= 0, festival.EarliestDay + 1);
        int custom = Entry(first, family + "02", visitor);
        foreach (int original in new[] { 0, 1 })
        {
            CampaignWorld world = Reload(first, inherited);
            Character hero = world.CharacterById(heroId)!;
            Answer(world, hero, custom, original);
            int returnDay = world.SagaLog[custom].Day + 18;
            Assert.Contains(new SagaVisit(custom, ferry, returnDay), world.PromisedSagaVisits(heroId));
            AdvanceUntil(world, () => world.Day > returnDay, returnDay + 2);
            Assert.Equal(-1, Entry(world, letter, hero));
            RideTo(world, hero, ferry);
            AdvanceUntil(world, () => Entry(world, letter, hero) >= 0, world.Day + 3);
            Assert.True(Entry(world, family + $"03_{original}", hero) >= 0);
            Assert.Equal(-1, Entry(world, family + $"03_{1 - original}", hero));

            int question = Entry(world, letter, hero);
            SagaEntry scene = world.SagaLog[question];
            Assert.Equal(ferry, scene.Region);
            LocalizedText text = world.SagaNarration(question);
            Assert.Contains(original == 0 ? "횟수만 적어" : "편지를 대신 열어도", text.Ko);
            Assert.Contains(original == 0 ? "records only how often" : "nothing about who could open", text.En);
            Assert.Equal(world.Regions[ferry].Owner, scene.Court);

            foreach (int reply in new[] { 0, 1 })
            {
                CampaignWorld path = Reload(world, inherited);
                Character heir = path.CharacterById(heroId)!;
                SagaOption clerk = path.SagaBeats[scene.Beat].Options[0];
                path.Factions[scene.Court].Silver = 17;
                Assert.Equal("silver", path.SagaChoiceObstacle(scene, clerk));
                Assert.Null(path.SagaChoiceObstacle(scene, path.SagaBeats[scene.Beat].Options[1]));
                path.Factions[scene.Court].Silver = 18;
                path.RealmOf(ferry).Order = 50;
                Answer(path, heir, question, reply);
                Assert.Equal(reply == 0 ? 0 : 18, path.Factions[scene.Court].Silver);
                Assert.Equal(reply == 0 ? 52 : 50, path.RealmOf(ferry).Order);

                int destination = reply == 0 ? ferry : home;
                int delay = reply == 0 ? 10 : 20;
                string ending = family + (reply == 0 ? "05_ferry_reply" : "05_rope_reply");
                string alternate = family + (reply == 0 ? "05_rope_reply" : "05_ferry_reply");
                var appointment = new SagaVisit(question, destination, scene.Day + delay);
                path = Reload(path, inherited);
                heir = path.CharacterById(heroId)!;
                Assert.Contains(appointment, path.PromisedSagaVisits(heroId));
                AdvanceUntil(path, () => path.Day >= appointment.EarliestDay, appointment.EarliestDay + 1);
                Assert.Equal(-1, Entry(path, ending, heir));
                if (reply == 1)
                {
                    AdvanceUntil(path, () => path.Day > appointment.EarliestDay, appointment.EarliestDay + 2);
                    Assert.Equal(-1, Entry(path, ending, heir));
                    RideTo(path, heir, destination);
                }
                AdvanceUntil(path, () => Entry(path, ending, heir) >= 0, path.Day + 3);
                Assert.DoesNotContain(appointment, path.PromisedSagaVisits(heroId));
                Assert.Equal(-1, Entry(path, alternate, heir));

                var age = WorldLegacy.Record(path, "two-bells-replies", "core:scenario/border_war", heroId,
                    AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
                AgeDecision saved = Assert.Single(age.Decisions, decision => decision.Beat == Id("saga", letter));
                Assert.Equal(Id("saga", ending), saved.EchoBeat);
                var next = legacy.Ages.Append(age).ToArray();
                CampaignWorld future = CampaignWorld.Create(setup.WithLegacy(WorldLegacy.FromBytes(new WorldLegacy(next).ToBytes())));
                AgeSite memorial = Assert.Single(future.AgeSites, mark => mark.Kind == AgeSiteKind.Memorial && mark.Outcome == saved.EchoBeat);
                Assert.Equal(destination, future.Sites[memorial.Site].Region);
                Assert.Equal(reply == 0 ? "답장을 기다리는 표" : "아직 이름을 비워 둔 쪽지", future.MemorialOf(memorial)!.Names.Ko);
                Assert.DoesNotContain(future.AgeSites, mark => mark.Outcome == Id("saga", alternate));
            }
        }
    }

    private static void PlayVigil(CampaignWorld world, CampaignSetup setup, int heroId, int answer, string path,
        string key, string scenario, AgeRecord atVictory, PlainLegacyNames names)
    {
        world = Reload(world, setup);
        Character hero = world.CharacterById(heroId)!;
        int home = world.RegionIndexOf(ContentId.Parse("core:region/baramjae"));
        int capital = world.RegionIndexOf(ContentId.Parse("core:region/taegyeong"));
        const string hearing = "vigil_02_vigil";
        string remembered = answer == 0 ? "vigil_01_spoken" : "vigil_01_sealed";
        string other = answer == 0 ? "vigil_01_sealed" : "vigil_01_spoken";
        Assert.Equal(-1, Entry(world, hearing, hero));
        RideTo(world, hero, home);
        AdvanceUntil(world, () => Entry(world, hearing, hero) >= 0, world.Day + 3);
        int question = Entry(world, hearing, hero);
        Assert.InRange(Entry(world, remembered, hero), 0, question - 1);
        Assert.Equal(-1, Entry(world, other, hero));
        SagaEntry vigil = world.SagaLog[question];
        SagaOption funded = world.SagaBeats[vigil.Beat].Options[0];
        int localCourt = world.Regions[home].Owner;
        Assert.Equal(localCourt, vigil.Court);
        world.Factions[localCourt].Silver = 19;
        Assert.Equal("silver", world.SagaChoiceObstacle(vigil, funded));
        if (answer == 0)
        {
            world.Advance(new SimCommand[] { new ChooseSagaCommand
            {
                Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(heroId), Sequence = 0, Entry = question, Option = answer
            } });
            Assert.True(world.SagaWaits(question));
        }

        world.Factions[localCourt].Silver = 20;
        world.RealmOf(home).Order = 50;
        Answer(world, hero, question, answer);
        Assert.Equal(answer, world.SagaChosen(question));
        Assert.Equal(answer == 0 ? 0 : 20, world.Factions[localCourt].Silver);
        Assert.Equal(answer == 0 ? 53 : 50, world.RealmOf(home).Order);

        int destination = answer == 0 ? home : capital;
        string outcomeName = answer == 0 ? "vigil_03_shrine" : "vigil_03_letters";
        ContentId outcome = Id("saga", outcomeName);
        var appointment = new SagaVisit(question, destination, vigil.Day + 20);
        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        Assert.Contains(appointment, world.PromisedSagaVisits(heroId));
        RideTo(world, hero, destination == home ? capital : home);
        AdvanceUntil(world, () => world.Day >= appointment.EarliestDay, appointment.EarliestDay + 1);
        Assert.Equal(-1, Entry(world, outcomeName, hero));
        RideTo(world, hero, destination);
        AdvanceUntil(world, () => Entry(world, outcomeName, hero) >= 0, world.Day + 3);
        Assert.DoesNotContain(appointment, world.PromisedSagaVisits(heroId));
        Assert.Equal(-1, Entry(world, answer == 0 ? "vigil_03_letters" : "vigil_03_shrine", hero));
        (WorldLegacy archive, AgeArchiveChange change) = WorldLegacyFile.RecordConclusion(path, world, key, scenario, heroId,
            WorldLegacy.EndingOf(world, lineEnded: false), names);
        Assert.Equal(AgeArchiveChange.Amended, change);
        AgeRecord record = Assert.Single(archive.Ages);
        Assert.Equal(atVictory.Days, record.Days);
        Assert.Equal(atVictory.Ending, record.Ending);
        Assert.Equal(outcome, Assert.Single(record.Decisions, choice => choice.Beat == Id("saga", hearing)).EchoBeat);
        CampaignWorld successor = CampaignWorld.Create(setup.WithLegacy(WorldLegacy.FromBytes(archive.ToBytes())));
        AgeSite marker = Assert.Single(successor.AgeSites, site => site.Kind == AgeSiteKind.Memorial && site.Outcome == outcome);
        Assert.Equal(destination, successor.Sites[marker.Site].Region);
        bool shared = world.SagaChosen(Entry(world, "04_restoration", hero)) == 1;
        if (answer == 1)
        {
            PlayInhaLetter(world, setup, heroId, arrangeMeeting: shared);
        }
        else
        {
            if (!shared)
            {
                PlayShrineTools(Reload(world, setup), setup, heroId, option: 2);
            }

            PlayShrineTools(world, setup, heroId, option: shared ? 1 : 0);
        }
    }

    private static void PlayShrineTools(CampaignWorld world, CampaignSetup setup, int heroId, int option)
    {
        Character hero = world.CharacterById(heroId)!;
        int home = world.RegionIndexOf(ContentId.Parse("core:region/baramjae"));
        int capital = world.RegionIndexOf(ContentId.Parse("core:region/taegyeong"));
        int baeksu = world.RegionIndexOf(ContentId.Parse("core:region/baeksugwan"));
        const string hearing = "vigil_goods_01_claim";
        int witnessed = Entry(world, "vigil_03_shrine", hero);
        Assert.True(witnessed >= 0);
        Assert.Equal(-1, Entry(world, hearing, hero));
        AdvanceUntil(world, () => Entry(world, hearing, hero) >= 0, world.SagaLog[witnessed].Day + 7);
        int question = Entry(world, hearing, hero);
        SagaEntry entry = world.SagaLog[question];
        int sponsor = world.Regions[home].Owner;
        Assert.Equal(sponsor, entry.Court);
        IReadOnlyList<SagaOption> choices = world.SagaBeats[entry.Beat].Options;

        hero.Silver = 23;
        world.Regions[home].Food = 46;
        Assert.Equal("personalSilver", world.SagaChoiceObstacle(entry, choices[0]));
        Assert.Equal("judgmentGrain", world.SagaChoiceObstacle(entry, choices[1]));
        Assert.Null(world.SagaChoiceObstacle(entry, choices[2]));
        if (option == 2)
        {
            Answer(world, hero, question, option);
        }
        else
        {
            hero.Silver = 24;
            world.Regions[home].Food = 47;
            world.RealmOf(home).Order = 50;
            Answer(world, hero, question, option);
            Assert.Equal(option == 0 ? 0 : 24, hero.Silver);
            Assert.Equal(option == 1 ? 35 : 47, world.Regions[home].Food);
            Assert.Equal(option == 1 ? 52 : 50, world.RealmOf(home).Order);
        }

        int destination = option == 0 ? baeksu : home;
        string result = option switch
        {
            0 => "vigil_goods_02_paid",
            1 => "vigil_goods_02_shared",
            _ => "vigil_goods_02_borrowed"
        };
        var promise = new SagaVisit(question, destination, entry.Day + 15);
        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        Assert.Contains(promise, world.PromisedSagaVisits(heroId));
        hero.Silver = 200;
        RideTo(world, hero, capital);
        AdvanceUntil(world, () => world.Day >= promise.EarliestDay, promise.EarliestDay + 1);
        Assert.Equal(-1, Entry(world, result, hero));
        RideTo(world, hero, destination);
        AdvanceUntil(world, () => Entry(world, result, hero) >= 0, world.Day + 3);
        Assert.DoesNotContain(promise, world.PromisedSagaVisits(heroId));
        Assert.Single(new[] { "vigil_goods_02_paid", "vigil_goods_02_shared", "vigil_goods_02_borrowed" },
            candidate => Entry(world, candidate, hero) >= 0);
        AgeRecord annals = WorldLegacy.Record(world, "return-the-plane", "core:scenario/border_war", heroId,
            AgeEnding.Heavenspire, new PlainLegacyNames(Content.Value));
        Assert.Equal(Id("saga", result), Assert.Single(annals.Decisions, decision => decision.Beat == Id("saga", hearing)).EchoBeat);
        RideTo(world, hero, home);
        AdvanceUntil(world, () => Entry(world, "vigil_gate_01_hearing", hero) >= 0, world.SagaLog[witnessed].Day + 42);
    }

    [Theory]
    [InlineData(0, "kitchen", 12)]
    [InlineData(1, "fare", 16)]
    [InlineData(2, "companion", 10)]
    public void ShrineHospitalityLeavesGuestsFreeAndFollowsThroughInTheCampaign(int choice, string ending, int days)
    {
        CampaignSetup setup = Setup(711);
        (CampaignWorld world, Character hero) = Start(setup, needs: true);
        int id = hero.Id;
        int player = CampaignWorld.HeroPlayerId(id);
        int home = hero.Region;
        int harbour = world.RegionIndexOf(ContentId.Parse("core:region/maenaru"));
        int court = world.Regions[home].Owner;
        const string question = "vigil_gate_01_hearing";
        AdvanceUntil(world, () => world.Day >= 2, 3);

        // The full Two Bells campaign tests cover the hearings leading up to the shrine and its first visitor.
        void Witness(string prior) => typeof(CampaignWorld).GetMethod("FireBeat",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(world, new object?[] { world.BeatIndex(Id("saga", prior)), court, hero, home });

        Witness("vigil_03_shrine");
        int shrineDay = world.Day;
        AdvanceUntil(world, () => world.Day >= shrineDay + 25, shrineDay + 26);
        Assert.Equal(-1, Entry(world, question, hero));
        Witness("vigil_goods_02_borrowed");
        AdvanceUntil(world, () => world.Day >= shrineDay + 28, shrineDay + 29);
        Assert.Equal(-1, Entry(world, question, hero));
        AdvanceUntil(world, () => Entry(world, question, hero) >= 0, shrineDay + 31);
        int hearing = Entry(world, question, hero);
        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        SagaEntry meeting = world.SagaLog[hearing];
        IReadOnlyList<SagaOption> options = world.SagaBeats[meeting.Beat].Options;
        Assert.Equal(court, meeting.Court);
        hero.Silver = 15;
        world.Regions[home].Food = 39;
        Assert.Equal("judgmentGrain", world.SagaChoiceObstacle(meeting, options[0]));
        Assert.Equal("personalSilver", world.SagaChoiceObstacle(meeting, options[1]));
        Assert.Null(world.SagaChoiceObstacle(meeting, options[2]));
        Assert.Null(world.RoadMealAt(home));
        hero.Silver = 20;
        world.Regions[home].Food = 40;
        Answer(world, hero, hearing, choice);
        Assert.Equal(choice, world.SagaChosen(hearing));
        Assert.Equal(choice == 1 ? 4 : 20, hero.Silver);
        Assert.Equal(choice == 0 ? 30 : 40, world.Regions[home].Food);
        Assert.Null(world.RoadMealAt(home));

        int destination = choice == 1 ? harbour : home;
        int wrong = choice == 1 ? home : harbour;
        string result = "vigil_gate_02_" + ending;
        var visit = new SagaVisit(hearing, destination, meeting.Day + days);
        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        Assert.Contains(visit, world.PromisedSagaVisits(id));
        hero.Silver = 200;
        RideTo(world, hero, wrong);
        AdvanceUntil(world, () => world.Day >= visit.EarliestDay + 1, visit.EarliestDay + 2);
        Assert.Equal(-1, Entry(world, result, hero));
        RideTo(world, hero, destination);
        AdvanceUntil(world, () => Entry(world, result, hero) >= 0, world.Day + 3);
        Assert.DoesNotContain(visit, world.PromisedSagaVisits(id));
        Assert.Single(new[] { "kitchen", "fare", "companion" }, candidate => Entry(world, "vigil_gate_02_" + candidate, hero) >= 0);
        AgeRecord annals = WorldLegacy.Record(world, "vigil-gate", "core:scenario/border_war", id,
            AgeEnding.Heavenspire, new PlainLegacyNames(Content.Value));
        Assert.Equal(Id("saga", result), Assert.Single(annals.Decisions, decision => decision.Beat == Id("saga", question)).EchoBeat);

        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        if (choice != 0)
        {
            Assert.Null(world.RoadMealAt(home));
            return;
        }

        SagaRoadMeal meal = Assert.IsType<SagaRoadMeal>(world.RoadMealAt(home));
        Assert.Equal(30, meal.Reserve);
        Assert.Null(world.RoadMealAt(harbour));
        CampaignWorld next = CampaignWorld.Create(setup.WithLegacy(new WorldLegacy(new[] { annals })));
        Assert.Equal(meal, next.AgeRoadMealAt(home));

        WaitForWake(world, hero);

        DailyRecord daily = Assert.IsType<DailyRecord>(world.DailyOf(id));
        daily.Rations = 0;
        hero.Silver = 0;
        world.Regions[home].Food = meal.Reserve + meal.Grain - 1;
        Assert.Equal(0, Assert.IsType<RoadDepartureQuote>(world.QuoteRoadDeparture(hero, harbour)).GivenRations);
        world.Regions[home].Food++;
        RoadDepartureQuote quote = Assert.IsType<RoadDepartureQuote>(world.QuoteRoadDeparture(hero, harbour));
        Assert.Equal(1, quote.GivenRations);
        Assert.Equal(meal.Place, quote.GivenRationSource);
        world.ClearEvents();
        world.Advance(new SimCommand[] { new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Region = harbour } });
        CampaignEvent gift = Assert.Single(world.Events, item => item.Kind == CampaignEventKind.RoadMealGiven && item.CharacterA == id);
        Assert.Equal(meal.Place, gift.RoadMealSource);
        Assert.Equal(meal.Reserve, world.Regions[home].Food);
        Assert.Equal(1, daily.Rations);
    }

    private static void PlayInhaLetter(CampaignWorld world, CampaignSetup setup, int heroId, bool arrangeMeeting)
    {
        Character hero = world.CharacterById(heroId)!;
        int capital = world.RegionIndexOf(ContentId.Parse("core:region/taegyeong"));
        int origin = world.RegionIndexOf(ContentId.Parse("core:region/cheonghahyeon"));
        int home = world.RegionIndexOf(ContentId.Parse("core:region/baramjae"));
        int baeksu = world.RegionIndexOf(ContentId.Parse("core:region/baeksugwan"));
        int dolgol = world.RegionIndexOf(ContentId.Parse("core:region/dolgol"));
        ContentId outgoing = Id("quest", "letter_outbound");
        ContentId reply = Id("quest", "letter_reply");

        Assert.Equal(capital, hero.Region);
        AdvanceUntil(world, () => Entry(world, "letter_01_offer", hero) >= 0, world.Day + 3);
        Mission letter = Assert.Single(world.Missions, mission => mission.Quest == outgoing);
        Assert.Equal(heroId, letter.OfferedTo);
        Assert.Equal(origin, letter.Region);
        Assert.Equal(-1, Entry(world, "letter_02_answer", hero));

        if (!arrangeMeeting)
        {
            CampaignWorld expired = Reload(world, setup);
            Character waiting = expired.CharacterById(heroId)!;
            Take(expired, outgoing);
            AdvanceUntil(expired, () => Entry(expired, "letter_02_outbound_late", waiting) >= 0, letter.DueDay + 5);
            Assert.Equal(MissionState.Failed, Assert.Single(expired.Missions, mission => mission.Quest == outgoing).State);
            Assert.Equal(-1, Entry(expired, "letter_02_answer", waiting));
        }

        Take(world, outgoing);
        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        RideTo(world, hero, origin);
        AdvanceUntil(world, () => Entry(world, "letter_02_answer", hero) >= 0, world.Day + 3);
        Assert.Equal(MissionState.Done, Assert.Single(world.Missions, mission => mission.Quest == outgoing).State);
        int hearing = Entry(world, "letter_02_answer", hero);
        SagaEntry response = world.SagaLog[hearing];
        SagaOption visit = world.SagaBeats[response.Beat].Options[1];
        hero.Silver = 17;
        Assert.Equal("personalSilver", world.SagaChoiceObstacle(response, visit));
        hero.Silver = 18;
        Answer(world, hero, hearing, arrangeMeeting ? 1 : 0);
        Assert.Equal(arrangeMeeting ? 0 : 18, hero.Silver);
        hero.Silver = 200;
        string result;
        if (arrangeMeeting)
        {
            result = "letter_04_meeting";
            var appointment = new SagaVisit(hearing, baeksu, response.Day + 10, FromRegion: origin);
            world = Reload(world, setup);
            hero = world.CharacterById(heroId)!;
            Assert.Contains(appointment, world.PromisedSagaVisits(heroId));
            RideTo(world, hero, baeksu);
            Assert.Equal(-1, Entry(world, result, hero));
            RideTo(world, hero, dolgol);
            AdvanceUntil(world, () => world.Day >= appointment.EarliestDay, appointment.EarliestDay + 1);
            RideTo(world, hero, baeksu);
            Assert.Equal(-1, Entry(world, result, hero));
            RideTo(world, hero, origin);
            RideTo(world, hero, baeksu);
            AdvanceUntil(world, () => Entry(world, result, hero) >= 0, world.Day + 3);
            Assert.DoesNotContain(appointment, world.PromisedSagaVisits(heroId));
            Assert.DoesNotContain(world.Missions, mission => mission.Quest == reply);
        }
        else
        {
            result = "letter_04_reply";
            AdvanceUntil(world, () => Entry(world, "letter_03_return", hero) >= 0, world.Day + 3);
            Take(world, reply);
            int replyDue = Assert.Single(world.Missions, mission => mission.Quest == reply).DueDay;
            CampaignWorld delayed = Reload(world, setup);
            Character late = delayed.CharacterById(heroId)!;
            AdvanceUntil(delayed, () => delayed.Day > replyDue, replyDue + 2);
            RideTo(delayed, late, home);
            AdvanceUntil(delayed, () => Entry(delayed, "letter_04_reply_lost", late) >= 0, delayed.Day + 5);
            Assert.Equal(MissionState.Failed, Assert.Single(delayed.Missions, mission => mission.Quest == reply).State);
            Assert.Equal(-1, Entry(delayed, result, late));

            world = Reload(world, setup);
            hero = world.CharacterById(heroId)!;
            RideTo(world, hero, home);
            AdvanceUntil(world, () => Entry(world, result, hero) >= 0, world.Day + 3);
            Assert.Equal(MissionState.Done, Assert.Single(world.Missions, mission => mission.Quest == reply).State);
            Assert.Equal(-1, Entry(world, "letter_04_reply_lost", hero));
        }

        AgeRecord annals = WorldLegacy.Record(world, "inha-letter", "core:scenario/border_war", heroId,
            AgeEnding.Heavenspire, new PlainLegacyNames(Content.Value));
        Assert.Equal(Id("saga", result), Assert.Single(annals.Decisions,
            decision => decision.Beat == Id("saga", "letter_02_answer")).EchoBeat);

        void Take(CampaignWorld campaign, ContentId quest)
        {
            Mission mission = Assert.Single(campaign.Missions, item => item.Quest == quest);
            campaign.Advance(new SimCommand[] { new TakeMissionCommand
            {
                Tick = campaign.Tick, PlayerId = CampaignWorld.HeroPlayerId(heroId), Sequence = 0, CharacterId = heroId, MissionId = mission.Id
            } });
            Assert.Equal(MissionState.Taken, mission.State);
        }
    }

    private static void AssertCommissionAfterCapture(CampaignWorld world, int heroId, int sponsor, int seat, int entry)
    {
        int rival = Enumerable.Range(0, world.Factions.Count).First(faction => faction != sponsor);
        world.ForceCapture(seat, rival);
        SagaEntry hearing = world.SagaLog[entry];
        SagaBeatDef beat = world.SagaBeats[hearing.Beat];
        Assert.Equal("work", world.SagaChoiceObstacle(hearing, beat.Options[0]));
        Assert.Null(world.SagaChoiceObstacle(hearing, beat.Options[2]));
        world.Advance(new SimCommand[] { new ChooseSagaCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(heroId), Sequence = 0, Entry = entry, Option = 0,
        } });
        Assert.Equal(-1, world.SagaChosen(entry));
        AdvanceUntil(world, () => world.SagaChosen(entry) >= 0, hearing.Day + beat.Wait + 2);
        Assert.Equal(2, world.SagaChosen(entry));
        Assert.Equal(world.Victory.WonderDays, world.WonderDaysNeeded(sponsor));
        Assert.Equal(world.Victory.WonderDays, world.WonderDaysNeeded(rival));
    }

    private static (CampaignWorld, Character) PlayWaterDispute(CampaignWorld world, CampaignSetup setup, Character hero,
        int response, int answer, bool takePetition)
    {
        string track = response == 0 ? "signed" : "divided";
        string other = response == 0 ? "divided" : "signed";
        string noticeName = $"07_{track}_notice";
        AdvanceUntil(world, () => Entry(world, noticeName, hero) >= 0, world.Day + 2);
        int noticeDay = world.SagaLog[Entry(world, noticeName, hero)].Day;
        Assert.Equal(-1, Entry(world, $"07_{other}_notice", hero));

        Mission petition = Assert.Single(world.Missions, m => m.Quest == Id("quest", track + "_petition"));
        int destination = world.RegionIndexOf(ContentId.Parse(response == 0 ? "core:region/taegyeong" : "core:region/baeksugwan"));
        Assert.Equal(destination, petition.Region);
        Assert.Equal(hero.Id, petition.OfferedTo);
        int evidence = world.LoreIndex(Id("lore", track + "_hearing_evidence"));
        Assert.False(world.KnowsLore(evidence, -1, hero.Id));
        if (takePetition)
        {
            world.Advance(new SimCommand[] { new TakeMissionCommand
            {
                Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0,
                MissionId = petition.Id, CharacterId = hero.Id,
            } });
            Assert.Equal(MissionState.Taken, petition.State);
        }

        RideTo(world, hero, destination);
        string dispute = $"09_{track}_hearing";
        string late = $"08_{track}_late";
        if (takePetition)
        {
            AdvanceUntil(world, () => petition.State == MissionState.Done, world.Day + 2);
        }
        else
        {
            AdvanceUntil(world, () => world.Day >= noticeDay + 49, noticeDay + 50);
            Assert.Equal(-1, Entry(world, dispute, hero));
            Assert.False(world.KnowsLore(evidence, -1, hero.Id));
            AdvanceUntil(world, () => Entry(world, late, hero) >= 0, noticeDay + 52);
        }

        Assert.True(world.KnowsLore(evidence, -1, hero.Id));
        AdvanceUntil(world, () => Entry(world, dispute, hero) >= 0, world.Day + 2);
        int hearing = Entry(world, dispute, hero);
        int hearingDay = world.SagaLog[hearing].Day;
        world = Reload(world, setup);
        hero = world.CharacterById(hero.Id)!;
        int silverBefore = hero.Silver;
        int reputeBefore = world.ReputeIn(hero.Id, destination);
        Answer(world, hero, hearing, answer);
        if (response == 0 && answer == 1)
        {
            Assert.Equal(silverBefore - 35, hero.Silver);
        }
        else
        {
            Assert.Equal(reputeBefore + (answer == 0 ? 7 : 2), world.ReputeIn(hero.Id, destination));
        }

        string ending = $"10_{track}_{answer}";
        AdvanceUntil(world, () => world.Day >= hearingDay + 22, hearingDay + 23);
        Assert.Equal(-1, Entry(world, ending, hero));
        AdvanceUntil(world, () => Entry(world, ending, hero) >= 0, hearingDay + 25);
        Assert.Equal(-1, Entry(world, $"10_{track}_{1 - answer}", hero));
        Assert.Equal(-1, Entry(world, $"09_{other}_hearing", hero));

        AdvanceUntil(world, () => world.Day > noticeDay + 50, noticeDay + 52);
        Assert.Equal(!takePetition, Entry(world, late, hero) >= 0);
        AgeRecord age = WorldLegacy.Record(world, "two-bells-water", "core:scenario/border_war", hero.Id,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        AgeDecision decision = Assert.Single(age.Decisions, saved => saved.Beat == Id("saga", dispute));
        Assert.Equal(Id("saga", ending), decision.EchoBeat);
        return (world, hero);
    }

    private static void PlayHouseholdAccount(CampaignWorld world, CampaignSetup setup, Character hero,
        int funeralChoice, int answer)
    {
        string account = funeralChoice == 0 ? "public_receipt" : "sealed_wages";
        string other = funeralChoice == 0 ? "sealed_wages" : "public_receipt";
        string decisionName = "16_" + account;
        Assert.Equal(-1, Entry(world, decisionName, hero));

        int baramjae = world.RegionIndexOf(ContentId.Parse("core:region/baramjae"));
        RideTo(world, hero, baramjae);
        AdvanceUntil(world, () => Entry(world, decisionName, hero) >= 0, world.Day + 2);
        Assert.Equal(-1, Entry(world, "16_" + other, hero));
        int decision = Entry(world, decisionName, hero);
        int decisionDay = world.SagaLog[decision].Day;
        Assert.Empty(world.PromisedSagaVisits(hero.Id));
        Answer(world, hero, decision, answer);

        int destination = answer == 0 ? baramjae : world.RegionIndexOf(ContentId.Parse(
            funeralChoice == 0 ? "core:region/taegyeong" : "core:region/baeksugwan"));
        int waitDays = funeralChoice == 0 ? 24 : 26;
        var expected = new SagaVisit(decision, destination, decisionDay + waitDays);
        Assert.Equal(expected, Assert.Single(world.PromisedSagaVisits(hero.Id)));
        Assert.Empty(world.PromisedSagaVisits(-1));
        world = Reload(world, setup);
        hero = world.CharacterById(hero.Id)!;
        Assert.Equal(answer, world.SagaChosen(Entry(world, decisionName, hero)));
        Assert.Equal(expected, Assert.Single(world.PromisedSagaVisits(hero.Id)));
        string ending = $"17_{account}_{answer}";
        AdvanceUntil(world, () => world.Day >= decisionDay + waitDays, decisionDay + waitDays + 1);
        Assert.Equal(-1, Entry(world, ending, hero));
        Assert.Equal(expected, Assert.Single(world.PromisedSagaVisits(hero.Id)));

        if (destination != baramjae)
        {
            AdvanceUntil(world, () => world.Day > decisionDay + waitDays, decisionDay + waitDays + 2);
            Assert.Equal(-1, Entry(world, ending, hero));
            RideTo(world, hero, destination);
        }

        AdvanceUntil(world, () => Entry(world, ending, hero) >= 0, world.Day + 2);
        Assert.Equal(destination, world.SagaLog[Entry(world, ending, hero)].Region);
        Assert.Empty(world.PromisedSagaVisits(hero.Id));
        Assert.Equal(-1, Entry(world, $"17_{account}_{1 - answer}", hero));
        Assert.Equal(-1, Entry(world, $"17_{other}_0", hero));
        Assert.Equal(-1, Entry(world, $"17_{other}_1", hero));
        AgeRecord age = WorldLegacy.Record(world, "two-bells-household", "core:scenario/border_war", hero.Id,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        AgeDecision saved = Assert.Single(age.Decisions, item => item.Beat == Id("saga", decisionName));
        Assert.Equal(Id("saga", ending), saved.EchoBeat);

        if (funeralChoice == 1)
        {
            PlayInheritedWages(setup, age, answer);
        }
        else
        {
            PlayInheritedTransfer(setup, age, answer);
        }
    }

    private static void PlayInheritedTransfer(CampaignSetup setup, AgeRecord age, int precedent)
    {
        CampaignSetup inherited = setup.WithLegacy(WorldLegacy.FromBytes(new WorldLegacy(new[] { age }).ToBytes()));
        (CampaignWorld world, Character hero) = Start(inherited, needs: true);
        int heroId = hero.Id;
        int home = hero.Region;
        int baeksu = world.RegionIndexOf(ContentId.Parse("core:region/baeksugwan"));
        const string arc = "inherited_transfer_";
        string opening = arc + (precedent == 0 ? "01_cart" : "01_counterfoil");
        string otherOpening = arc + (precedent == 0 ? "01_counterfoil" : "01_cart");
        string notice = arc + "02_notice";
        string receipt = arc + "03_late";
        string hearing = arc + "04_hearing";
        AdvanceUntil(world, () => world.Day >= 3, 4);
        Assert.Equal(-1, Entry(world, opening, hero));
        Assert.Equal(-1, Entry(world, notice, hero));

        AgeSite marker = Assert.Single(world.AgeSites, mark => mark.Kind == AgeSiteKind.Inscription
            && world.Sites[mark.Site].Region == home);
        ReadMemorial(world, hero, marker.Site);
        AdvanceUntil(world, () => Entry(world, notice, hero) >= 0, world.Day + 2);
        Assert.True(Entry(world, opening, hero) >= 0);
        Assert.Equal(-1, Entry(world, otherOpening, hero));
        int noticeDay = world.SagaLog[Entry(world, notice, hero)].Day;
        int lore = world.LoreIndex(Id("lore", arc + "fodder"));
        Mission mission = Assert.Single(world.Missions, item => item.Quest == Id("quest", arc + "ledger"));
        Assert.Equal(heroId, mission.OfferedTo);
        Assert.Equal(baeksu, mission.Region);
        Assert.False(world.KnowsLore(lore, -1, heroId));

        if (precedent == 0)
        {
            world.Advance(new SimCommand[] { new TakeMissionCommand
            {
                Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(heroId), Sequence = 0,
                MissionId = mission.Id, CharacterId = heroId,
            } });
            Assert.Equal(MissionState.Taken, mission.State);
        }

        RideTo(world, hero, baeksu);
        if (precedent == 0)
        {
            AdvanceUntil(world, () => mission.State == MissionState.Done, world.Day + 2);
            Assert.Equal(-1, Entry(world, receipt, hero));
        }
        else
        {
            AdvanceUntil(world, () => world.Day >= noticeDay + 36, noticeDay + 37);
            Assert.False(world.KnowsLore(lore, -1, heroId));
            Assert.Equal(-1, Entry(world, hearing, hero));
            AdvanceUntil(world, () => Entry(world, receipt, hero) >= 0, noticeDay + 38);
        }

        Assert.True(world.KnowsLore(lore, -1, heroId));
        AdvanceUntil(world, () => Entry(world, hearing, hero) >= 0, world.Day + 2);
        int question = Entry(world, hearing, hero);
        SagaEntry entry = world.SagaLog[question];
        SagaBeatDef beat = world.SagaBeats[entry.Beat];
        world.DailyOf(heroId)!.Rations = 0;
        Assert.Equal("packedRations", world.SagaChoiceObstacle(entry, beat.Options[0]));
        Assert.Null(world.SagaChoiceObstacle(entry, beat.Options[1]));
        int answer = precedent;
        if (answer == 0)
        {
            world.DailyOf(heroId)!.Rations = 3;
        }

        Answer(world, hero, question, answer);
        Assert.Equal(answer == 0 ? 1 : 0, world.DailyOf(heroId)!.Rations);
        int destination = answer == 0 ? baeksu : home;
        var visit = new SagaVisit(question, destination, entry.Day + 20);
        world = Reload(world, inherited);
        hero = world.CharacterById(heroId)!;
        Assert.Contains(visit, world.PromisedSagaVisits(heroId));
        AdvanceUntil(world, () => world.Day >= visit.EarliestDay, visit.EarliestDay + 1);
        string ending = arc + $"05_{answer}";
        Assert.Equal(-1, Entry(world, ending, hero));
        if (destination != baeksu)
        {
            AdvanceUntil(world, () => world.Day > visit.EarliestDay, visit.EarliestDay + 2);
            Assert.Equal(-1, Entry(world, ending, hero));
            RideTo(world, hero, destination);
        }

        AdvanceUntil(world, () => Entry(world, ending, hero) >= 0, world.Day + 2);
        Assert.DoesNotContain(visit, world.PromisedSagaVisits(heroId));
        Assert.Equal(-1, Entry(world, arc + $"05_{1 - answer}", hero));
        Assert.Equal(precedent == 1, Entry(world, receipt, hero) >= 0);
        AgeRecord next = WorldLegacy.Record(world, "two-bells-transfer", "core:scenario/border_war", heroId,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(Id("saga", ending), Assert.Single(next.Decisions, item => item.Beat == Id("saga", hearing)).EchoBeat);
        CampaignWorld future = CampaignWorld.Create(setup.WithLegacy(new WorldLegacy(new[] { age, next })));
        Assert.Equal(answer == 1, future.AgeSites.Any(mark => mark.Kind == AgeSiteKind.Memorial
            && mark.Outcome == Id("saga", ending) && future.Sites[mark.Site].Region == home));
        if (answer == 1)
        {
            PlayInheritedBowl(setup, age, next);
        }
    }

    private static void PlayInheritedBowl(CampaignSetup setup, AgeRecord age, AgeRecord transfer)
    {
        var legacy = new WorldLegacy(new[] { age, transfer });
        CampaignSetup inherited = setup.WithLegacy(WorldLegacy.FromBytes(legacy.ToBytes()));
        (CampaignWorld opened, Character visitor) = Start(inherited);
        int home = visitor.Region;
        AgeSite bowl = Assert.Single(opened.AgeSites, mark => mark.Kind == AgeSiteKind.Memorial
            && mark.Outcome == Id("saga", "inherited_transfer_05_1"));
        Assert.Equal(home, opened.Sites[bowl.Site].Region);
        const string arc = "inherited_bowl_";
        string hearing = arc + "02_door";
        ReadMemorial(opened, visitor, bowl.Site);
        AdvanceUntil(opened, () => opened.Day >= 3, 4);
        Assert.Equal(-1, Entry(opened, hearing, visitor));
        Assert.Null(opened.MemorialPrayerOf(visitor, bowl.Site));

        foreach (bool prayer in new[] { true, false })
        {
            CampaignWorld world = Reload(opened, inherited);
            Character hero = world.CharacterById(visitor.Id)!;
            if (prayer)
            {
                world.ForceFaith(hero, world.FaithIndexOf(ContentId.Parse("core:faith/black_moon")));
            }
            Assert.Null(world.MemorialRiteObstacle(hero, bowl.Site, prayer));
            HonorMemorial(world, hero, bowl.Site, prayer);
            world = Reload(world, inherited);
            hero = world.CharacterById(visitor.Id)!;
            Assert.Equal(prayer, world.MemorialPrayerOf(hero, bowl.Site));
            AdvanceUntil(world, () => Entry(world, hearing, hero) >= 0, world.Day + 2);
            Assert.True(Entry(world, arc + (prayer ? "01_prayer" : "01_silence"), hero) >= 0);
            Assert.Equal(-1, Entry(world, arc + (prayer ? "01_silence" : "01_prayer"), hero));

            int question = Entry(world, hearing, hero);
            SagaEntry entry = world.SagaLog[question];
            SagaBeatDef beat = world.SagaBeats[entry.Beat];
            Assert.Equal(world.Regions[home].Owner, entry.Court);
            SagaRegionalJudgment grant = beat.Options[0].RegionalJudgment!;
            world.Regions[home].Food = grant.Grain + grant.GrainReserve - 1;
            Assert.Equal("judgmentGrain", world.SagaChoiceObstacle(entry, beat.Options[0]));
            Assert.Null(world.SagaChoiceObstacle(entry, beat.Options[1]));

            int answer = prayer ? 0 : 1;
            int before = world.Regions[home].Food;
            if (answer == 0)
            {
                before = ++world.Regions[home].Food;
            }
            Answer(world, hero, question, answer);
            Assert.Equal(before - (answer == 0 ? grant.Grain : 0), world.Regions[home].Food);
            var visit = new SagaVisit(question, home, entry.Day + 14);
            Assert.Contains(visit, world.PromisedSagaVisits(hero.Id));
            AdvanceUntil(world, () => world.Day >= visit.EarliestDay, visit.EarliestDay + 1);
            string ending = arc + $"03_{answer}";
            Assert.Equal(-1, Entry(world, ending, hero));
            AdvanceUntil(world, () => Entry(world, ending, hero) >= 0, visit.EarliestDay + 2);
            Assert.Equal(-1, Entry(world, arc + $"03_{1 - answer}", hero));
            Assert.DoesNotContain(visit, world.PromisedSagaVisits(hero.Id));

            AgeRecord next = WorldLegacy.Record(world, "two-bells-bowl", "core:scenario/border_war", hero.Id,
                AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
            Assert.Equal(Id("saga", ending), Assert.Single(next.Decisions, item => item.Beat == Id("saga", hearing)).EchoBeat);
            SagaBeatDef oldBowl = Content.Value.Saga.Single(item => item.Id == ContentId.Parse("core:saga/zz_moon_carry_05_1"));
            SagaBeatDef oldChoice = Content.Value.Saga.Single(item => item.Id == oldBowl.AnnalsEcho!.Beat);
            var oldMeal = new AgeDecision(oldChoice.Id, world.RegionData(home).Id, oldChoice.Names,
                oldChoice.Options[1].Names, oldBowl.AnnalsEcho!.Text, oldBowl.Id);
            AgeRecord competing = transfer with { Decisions = transfer.Decisions.Append(oldMeal).ToArray() };
            CampaignSetup kitchenSetup = setup.WithLegacy(new WorldLegacy(new[] { age, competing, next }));
            (CampaignWorld kitchen, Character traveler) = Start(kitchenSetup, needs: true);
            var meal = kitchen.AgeRoadMealAt(home);
            Assert.NotNull(meal);
            Assert.Equal(answer == 0 ? 3 : 2, meal.Grain);
            Assert.Equal(answer == 0 ? 24 : 12, meal.Reserve);
            Assert.Equal(answer == 1, meal.OnlyWithoutSilver);
            kitchen.DailyOf(traveler.Id)!.Rations = 0;
            int nearby = kitchen.LinksOf(home).First(region => !kitchen.IsSea(region));
            kitchen.Regions[home].Food = meal.Grain + meal.Reserve;
            Assert.Equal(answer == 0 ? 1 : 0, kitchen.QuoteRoadDeparture(traveler, nearby)!.Value.GivenRations);
            traveler.Silver = 0;
            kitchen.Regions[home].Food--;
            Assert.Equal(0, kitchen.QuoteRoadDeparture(traveler, nearby)!.Value.GivenRations);
            kitchen.Regions[home].Food++;
            Assert.Equal(1, kitchen.QuoteRoadDeparture(traveler, nearby)!.Value.GivenRations);
            kitchen.Advance(new SimCommand[] { new TravelCommand
            {
                Tick = kitchen.Tick, PlayerId = CampaignWorld.HeroPlayerId(traveler.Id), Sequence = 0, Region = nearby,
            } });
            Assert.Equal(nearby, traveler.TravelTo);
            Assert.Equal(meal.Reserve, kitchen.Regions[home].Food);
            Assert.Equal(1, kitchen.DailyOf(traveler.Id)!.Rations);
        }
    }

    private static void PlayInheritedWages(CampaignSetup setup, AgeRecord age, int precedent)
    {
        WorldLegacy legacy = WorldLegacy.FromBytes(new WorldLegacy(new[] { age }).ToBytes());
        CampaignSetup inherited = setup.WithLegacy(legacy);
        (CampaignWorld world, Character hero) = Start(inherited);
        int home = hero.Region;
        const string hearing = "inherited_wages_02_hearing";
        string opening = precedent == 0 ? "inherited_wages_01_home" : "inherited_wages_01_sealed";
        string alternative = precedent == 0 ? "inherited_wages_01_sealed" : "inherited_wages_01_home";
        AdvanceUntil(world, () => world.Day >= 3, 4);
        Assert.Equal(-1, Entry(world, opening, hero));
        Assert.Equal(-1, Entry(world, hearing, hero));

        AgeSite marker = Assert.Single(world.AgeSites, mark => mark.Kind == AgeSiteKind.Inscription
            && world.Sites[mark.Site].Region == home);
        Assert.Contains(world.InscribedDecisions(marker), item => item.Decision.EchoBeat == Id("saga", $"17_sealed_wages_{precedent}"));
        ReadMemorial(world, hero, marker.Site);
        AdvanceUntil(world, () => Entry(world, hearing, hero) >= 0, world.Day + 2);
        Assert.True(Entry(world, opening, hero) >= 0);
        Assert.Equal(-1, Entry(world, alternative, hero));

        int entryIndex = Entry(world, hearing, hero);
        SagaEntry entry = world.SagaLog[entryIndex];
        SagaBeatDef beat = world.SagaBeats[entry.Beat];
        int owner = world.Regions[home].Owner;
        Assert.Equal(owner, entry.Court);
        int cost = beat.Options[0].RegionalJudgment!.Cost;
        world.Factions[owner].Silver = cost - 1;
        Assert.Equal("silver", world.SagaChoiceObstacle(entry, beat.Options[0]));
        Assert.Null(world.SagaChoiceObstacle(entry, beat.Options[1]));

        int answer = 1 - precedent;
        int silver = answer == 0 ? cost + 20 : cost - 1;
        world.Factions[owner].Silver = silver;
        int order = world.RealmOf(home).Order = 50;
        Answer(world, hero, entryIndex, answer);
        Assert.Equal(answer == 0 ? silver - cost : silver, world.Factions[owner].Silver);
        Assert.Equal(answer == 0 ? order + beat.Options[0].RegionalJudgment!.Order : order, world.RealmOf(home).Order);
        int destination = answer == 0 ? world.RegionIndexOf(ContentId.Parse("core:region/baeksugwan")) : home;
        var visit = new SagaVisit(entryIndex, destination, entry.Day + 14);
        Assert.Contains(visit, world.PromisedSagaVisits(hero.Id));

        world = Reload(world, inherited);
        hero = world.CharacterById(hero.Id)!;
        Assert.Contains(visit, world.PromisedSagaVisits(hero.Id));
        AdvanceUntil(world, () => world.Day >= visit.EarliestDay, visit.EarliestDay + 1);
        string ending = $"inherited_wages_03_{answer}";
        Assert.Equal(-1, Entry(world, ending, hero));
        if (destination != home)
        {
            AdvanceUntil(world, () => world.Day > visit.EarliestDay, visit.EarliestDay + 2);
            Assert.Equal(-1, Entry(world, ending, hero));
            RideTo(world, hero, destination);
        }

        AdvanceUntil(world, () => Entry(world, ending, hero) >= 0, world.Day + 2);
        Assert.DoesNotContain(visit, world.PromisedSagaVisits(hero.Id));
        Assert.Equal(-1, Entry(world, $"inherited_wages_03_{1 - answer}", hero));
        AgeRecord next = WorldLegacy.Record(world, "two-bells-wages", "core:scenario/border_war", hero.Id,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(Id("saga", ending), Assert.Single(next.Decisions, item => item.Beat == Id("saga", hearing)).EchoBeat);

        string branch = answer == 0 ? "line" : "ferry";
        string otherBranch = answer == 0 ? "ferry" : "line";
        string followup = "inherited_wages_04_" + branch;
        int returnTown = answer == 0 ? home : world.RegionIndexOf(ContentId.Parse("core:region/baeksugwan"));
        int witnessed = Entry(world, ending, hero);
        var returnVisit = new SagaVisit(witnessed, returnTown, world.SagaLog[witnessed].Day);
        Assert.Contains(returnVisit, world.PromisedSagaVisits(hero.Id));
        Assert.Equal(-1, Entry(world, followup, hero));
        world = Reload(world, inherited);
        hero = world.CharacterById(hero.Id)!;
        Assert.Contains(returnVisit, world.PromisedSagaVisits(hero.Id));
        RideTo(world, hero, returnTown);
        AdvanceUntil(world, () => Entry(world, followup, hero) >= 0, world.Day + 2);
        Assert.DoesNotContain(returnVisit, world.PromisedSagaVisits(hero.Id));
        Assert.Equal(-1, Entry(world, "inherited_wages_04_" + otherBranch, hero));

        int choiceEntry = Entry(world, followup, hero);
        SagaEntry returnHearing = world.SagaLog[choiceEntry];
        int localCourt = world.Regions[returnTown].Owner;
        Assert.Equal(localCourt, returnHearing.Court);
        int witnessCost = answer == 0 ? 24 : 20;
        int gainedOrder = answer == 0 ? 3 : 2;
        for (int policy = 0; policy < 2; policy++)
        {
            CampaignWorld outcome = Reload(world, inherited);
            Character heir = outcome.CharacterById(hero.Id)!;
            outcome.Factions[localCourt].Silver = witnessCost - 1;
            IReadOnlyList<SagaOption> options = outcome.SagaBeats[returnHearing.Beat].Options;
            Assert.Equal("silver", outcome.SagaChoiceObstacle(returnHearing, options[0]));
            Assert.Null(outcome.SagaChoiceObstacle(returnHearing, options[1]));
            outcome.Factions[localCourt].Silver = 100;
            outcome.RealmOf(returnTown).Order = 50;
            Answer(outcome, heir, choiceEntry, policy);
            Assert.Equal(policy == 0 ? 100 - witnessCost : 100, outcome.Factions[localCourt].Silver);
            Assert.Equal(policy == 0 ? 50 + gainedOrder : 50, outcome.RealmOf(returnTown).Order);

            int days = policy == 0 ? 10 : 14;
            int resultDay = returnHearing.Day + days;
            var outcomeVisit = new SagaVisit(choiceEntry, returnTown, resultDay);
            Assert.Contains(outcomeVisit, outcome.PromisedSagaVisits(heir.Id));
            outcome = Reload(outcome, inherited);
            heir = outcome.CharacterById(heir.Id)!;
            Assert.Contains(outcomeVisit, outcome.PromisedSagaVisits(heir.Id));
            string result = $"inherited_wages_05_{branch}_{policy}";
            AdvanceUntil(outcome, () => outcome.Day >= resultDay - 1, resultDay);
            Assert.Equal(-1, Entry(outcome, result, heir));
            AdvanceUntil(outcome, () => Entry(outcome, result, heir) >= 0, resultDay + 2);
            Assert.DoesNotContain(outcomeVisit, outcome.PromisedSagaVisits(heir.Id));
            Assert.Equal(-1, Entry(outcome, $"inherited_wages_05_{branch}_{1 - policy}", heir));
            AgeRecord record = WorldLegacy.Record(outcome, "two-bells-wage-practice", "core:scenario/border_war", heir.Id,
                AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
            AgeDecision policyRecord = Assert.Single(record.Decisions, item => item.Beat == Id("saga", followup));
            Assert.Equal(Id("saga", result), policyRecord.EchoBeat);
        }
    }

    [Fact]
    public void ATimeoutUsesDispositionAndLateEvidenceKeepsTheHearingReachable()
    {
        (CampaignWorld world, Character hero) = Start(Setup(712));
        AdvanceUntil(world, () => Entry(world, "01_funeral", hero) >= 0, 7);
        int first = Entry(world, "01_funeral", hero);
        Soul nature = world.SoulOf(hero.Id)!;
        Array.Clear(nature.Facets);
        nature.Facets[(int)Facet.Honor] = 100;
        nature.Facets[(int)Facet.Courage] = 100;
        AdvanceUntil(world, () => world.SagaChosen(first) >= 0, 16);
        Assert.Equal(0, world.SagaChosen(first));
        AdvanceUntil(world, () => Entry(world, "02_public_names", hero) >= 0, 30);

        int archive = world.RegionIndexOf(ContentId.Parse("core:region/taegyeong"));
        RideTo(world, hero, archive);
        AdvanceUntil(world, () => world.Day >= 66, 67);
        Assert.Equal(-1, Entry(world, "04_restoration", hero));
        AdvanceUntil(world, () => Entry(world, "04_restoration", hero) >= 0, 79);
        Assert.True(world.BeatHappened(world.BeatIndex(Id("saga", "03_late_survey")), -1, hero.Id));
        Assert.True(world.KnowsLore(world.LoreIndex(Id("lore", "survey")), -1, hero.Id));
    }

    private static CampaignSetup Setup(ulong seed, ContentDatabase? content = null) => CampaignSetup.BorderWar(content ?? Content.Value, seed,
        ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));

    private static (CampaignWorld, Character) Start(CampaignSetup setup, bool needs = false)
    {
        CampaignWorld world = CampaignWorld.Create(setup);
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter
            && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        world.Advance(new SimCommand[] { new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id, Needs = needs,
        }});
        hero.Region = world.RegionIndexOf(ContentId.Parse("core:region/baramjae"));
        hero.Silver = 300;
        return (world, hero);
    }

    private static CampaignWorld Reload(CampaignWorld world, CampaignSetup setup)
    {
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        return restored;
    }

    private static ContentId Id(string kind, string suffix) => ContentId.Parse($"core:{kind}/zz_two_bells_{suffix}");

    private static int Entry(CampaignWorld world, string name, Character hero)
    {
        int beat = world.BeatIndex(Id("saga", name));
        return Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(i =>
            world.SagaLog[i].Beat == beat && world.SagaLog[i].Hero == hero.Id, -1);
    }

    private static void Answer(CampaignWorld world, Character hero, int entry, int option)
    {
        Assert.True(world.SagaWaits(entry));
        world.Advance(new SimCommand[] { new ChooseSagaCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, Entry = entry, Option = option,
        }});
        Assert.Equal(option, world.SagaChosen(entry));
    }

    private static void AdvanceUntil(CampaignWorld world, Func<bool> reached, int deadline)
    {
        while (world.Day < deadline && !reached())
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        Assert.True(reached(), $"deadline reached on day {world.Day}");
    }
}
