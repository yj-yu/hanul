using System.Text.Json.Nodes;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;
using static Hanul.Sim.Tests.CampaignTestTravel;

namespace Hanul.Sim.Tests;

public sealed class CampaignHaeinVerseTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly Lazy<ContentDatabase> BeforeVerses = new(() => ContentDatabase.Load(
        Directory.EnumerateFiles(Path.Combine(RepoPaths.ContentRoot, "core"), "*.json", SearchOption.AllDirectories)
            .Where(path => !Path.GetFileName(path).StartsWith("zz_haein_", StringComparison.Ordinal)
                && !Path.GetFileName(path).StartsWith("zz_two_bells_inherited_work_", StringComparison.Ordinal)
                && !Path.GetFileName(path).StartsWith("zz_two_bells_vigil_", StringComparison.Ordinal)
                && !Path.GetFileName(path).StartsWith("zz_two_bells_letter_", StringComparison.Ordinal)
                && !Path.GetFileName(path).StartsWith("zz_two_bells_moonwatch_", StringComparison.Ordinal)
                && !Path.GetFileName(path).StartsWith("zzz_years_first_signal_", StringComparison.Ordinal)
                && !Path.GetFileName(path).StartsWith("zz_moon_height_", StringComparison.Ordinal)
                && !Path.GetFileName(path).StartsWith("zz_inherited_work_ledger_", StringComparison.Ordinal)
                && Path.GetFileName(path) is not ("zz_two_bells_12_central_3.json" or "zz_two_bells_12_central_4.json"
                    or "zz_two_bells_12_shared_3.json" or "zz_two_bells_12_shared_4.json"
                    or "zz_two_bells_12_shared_5.json" or "zz_two_bells_12_shared_6.json"
                    or "zz_two_bells_13_work_petition.json" or "zz_two_bells_15_rope_work.json" or "zz_second_bell_work.json"
                    or "zz_moonwatch_open_reading.json"))
            .Where(CampaignKaramsarAshesTests.IsBeforeHarvestTermsOutcome)
            .Select(OlderFile)));
    private static readonly ContentId Scenario = ContentId.Parse("core:scenario/five_continents");
    private static readonly ContentId Opening = ContentId.Parse("core:saga/hi1_missing_verse");
    private static readonly ContentId Choice = Verse("03_answer");
    private static readonly ContentId Appendix = ContentId.Parse("core:lore/zz_haein_coast_appendix");

    [Theory]
    [InlineData(0, "namapalace", "corallagoon", "namapoint", "04_beat")]
    [InlineData(1, "corallagoon", "namapalace", "corallagoon", "04_signal")]
    public void TheCoastalAccountsSurviveAnOlderSaveAndCanSupplyRestorationEvidence(
        int option, string firstWitness, string secondWitness, string aftermath, string ending)
    {
        CampaignSetup setup = CampaignSetup.FromScenario(Content.Value, Scenario, 932);
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.FromScenario(BeforeVerses.Value, Scenario, 932));
        Character hero = world.People.First(person => person.IsAlive && person.Post == CharacterPost.Drifter
            && person.IsAdultAt(world.Day, world.DaysPerYear));
        int id = hero.Id;
        int player = CampaignWorld.HeroPlayerId(id);
        hero.Region = Region(world, "baramjae");
        hero.Silver = 3000;
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = id } });
        Until(world, 7, () => Entry(world, id, Bells("01_funeral")) >= 0);
        int funeral = Entry(world, id, Bells("01_funeral"));
        int funeralDay = world.SagaLog[funeral].Day;
        Answer(world, player, funeral, option);
        RideTo(world, hero, Region(world, "bluepoint"));
        Until(world, world.Day + 12, () => Entry(world, id, Opening) >= 0);
        Answer(world, player, Entry(world, id, Opening), option);

        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        Assert.Equal(option, world.SagaChosen(Entry(world, id, Opening)));
        int choicePlace = Region(world, "deeppalace");
        RideTo(world, hero, Region(world, firstWitness));
        WaitDay(world);
        Assert.True(Entry(world, id, Witness(firstWitness)) >= 0);
        Assert.Equal(-1, Entry(world, id, Witness(secondWitness)));
        RideTo(world, hero, choicePlace);
        WaitDay(world);
        Assert.Equal(-1, Entry(world, id, Choice));
        RideTo(world, hero, Region(world, "sea_blue_dawn_sea"));
        Assert.True(world.IsSea(hero.Region));
        RideTo(world, hero, Region(world, secondWitness));
        WaitDay(world);
        Assert.True(Entry(world, id, Witness(secondWitness)) >= 0);
        Assert.True(Knows(world, id, "zz_haein_nama_witness"));
        Assert.True(Knows(world, id, "zz_haein_coral_witness"));
        Assert.False(world.KnowsLore(world.LoreIndex(Appendix), -1, id));

        RideTo(world, hero, choicePlace);
        WaitDay(world);
        int hearing = Entry(world, id, Choice);
        Assert.True(hearing >= 0);
        int hearingDay = world.SagaLog[hearing].Day;
        Answer(world, player, hearing, option);
        world = Reload(world, setup);
        hero = world.CharacterById(id)!;

        RideTo(world, hero, Region(world, aftermath));
        Until(world, hearingDay + 20, () => world.Day >= hearingDay + 20);
        Assert.Equal(-1, Entry(world, id, Verse(ending)));
        Until(world, hearingDay + 23, () => Entry(world, id, Verse(ending)) >= 0);
        Assert.Equal(-1, Entry(world, id, Verse(option == 0 ? "04_signal" : "04_beat")));
        AgeRecord annals = WorldLegacy.Record(world, "haein", Scenario.Value, id, AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(Verse(ending), Assert.Single(annals.Decisions, decision => decision.Beat == Choice).EchoBeat);

        RideTo(world, hero, Region(world, "baramjae"));
        ContentId funeralAftermath = Bells(option == 0 ? "02_public_names" : "02_sealed_names");
        Until(world, Math.Max(world.Day + 2, funeralDay + 21), () => Entry(world, id, funeralAftermath) >= 0);
        ContentId restoration = Bells("04_restoration");
        Assert.Equal(-1, Entry(world, id, restoration));

        int archive = Region(world, "taegyeong");
        RideTo(world, hero, archive);
        world = Reload(world, setup);
        Until(world, Math.Max(world.Day + 2, funeralDay + 40), () => Entry(world, id, restoration) >= 0);
        int restore = Entry(world, id, restoration);
        int receipt = Entry(world, id, Verse("05_receipt"));
        Assert.InRange(receipt, 0, restore - 1);
        Assert.True(world.KnowsLore(world.LoreIndex(Appendix), -1, id));
        Assert.True(world.SagaWaits(restore));
        Assert.Equal(world.Regions[archive].Owner, world.SagaLog[restore].Court);
        Assert.False(Knows(world, id, "zz_two_bells_open_evidence"));
        Assert.False(Knows(world, id, "zz_two_bells_sealed_evidence"));
        Assert.False(Knows(world, id, "zz_two_bells_survey"));
        Assert.InRange(Entry(world, id, Bells("03_joint_test")), receipt + 1, restore - 1);
        int design = option == 1 ? 2 : 1;
        if (design == 2)
        {
            SagaEntry entry = world.SagaLog[restore];
            SagaBeatDef beat = world.SagaBeats[entry.Beat];
            SagaOption joint = beat.Options[2];
            int cost = joint.PersonalCost;
            BuildingDef work = world.BuildingList.Single(def => def.Wonder && def.Culture == world.Factions[entry.Court].Culture);
            int building = Enumerable.Range(0, world.BuildingList.Count).Single(index => world.BuildingList[index].Id == work.Id);
            int forecast = world.PreviewSagaBuildDays(entry, joint)!.Value;
            Assert.Equal(work.Days, forecast);
            Assert.Equal(work.Days - Math.Min(16, work.Days / 4), world.PreviewSagaBuildDays(entry, beat.Options[0]));
            Assert.Equal(work.Days + Math.Min(8, work.Days / 4), world.PreviewSagaBuildDays(entry, beat.Options[1]));
            world.CharacterById(id)!.Silver = cost - 1;
            Assert.Equal("personalSilver", world.SagaChoiceObstacle(entry, joint));
            world.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = restore, Option = 2 } });
            Assert.True(world.SagaWaits(restore));
            world.CharacterById(id)!.Silver = cost + 46;
            Answer(world, player, restore, design);
            Assert.Equal(46, world.CharacterById(id)!.Silver);
            Assert.Equal(forecast, world.BuildDays(entry.Court, building));
            world = Reload(world, setup);
            Assert.Equal(forecast, world.BuildDays(entry.Court, building));
            var visit = new SagaVisit(restore, archive, entry.Day + 12);
            Assert.Contains(visit, world.PromisedSagaVisits(id));
            Until(world, visit.EarliestDay, () => world.Day >= visit.EarliestDay);
            ContentId firstTest = Bells("05_parallel_record");
            Assert.Equal(-1, Entry(world, id, firstTest));
            Until(world, visit.EarliestDay + 2, () => Entry(world, id, firstTest) >= 0);
            Assert.DoesNotContain(visit, world.PromisedSagaVisits(id));
            AgeRecord tested = WorldLegacy.Record(world, "coastal-restoration", Scenario.Value, id,
                AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
            Assert.Equal(firstTest, Assert.Single(tested.Decisions, decision => decision.Beat == restoration).EchoBeat);
        }
        else
        {
            Answer(world, player, restore, design);
        }
        Assert.Equal(design, world.SagaChosen(restore));

        CheckConstructionTrial(world, setup, id, restore, option);
    }

    private static void CheckConstructionTrial(CampaignWorld world, CampaignSetup setup, int id, int restore, int option)
    {
        ContentId trialBeat = Verse("work_01_trial");
        int sponsor = world.SagaLog[restore].Court;
        int player = CampaignWorld.HeroPlayerId(id);
        int seat = world.CapitalOf(sponsor);
        Character hero = world.CharacterById(id)!;
        RideTo(world, hero, seat);
        WaitDay(world);
        Assert.Equal(-1, Entry(world, id, trialBeat));

        BuildingDef project = world.BuildingList.First(building => building.Wonder && building.Culture == world.Factions[sponsor].Culture);
        int building = Enumerable.Range(0, world.BuildingList.Count).Single(index => world.BuildingList[index].Id == project.Id);
        int doctrine = world.DoctrineIndexOf(project.Doctrine!.Value);
        world.RealmOfFaction(sponsor).Known[doctrine] = true;
        world.RealmOfFaction(sponsor).Doctrines.Add(doctrine);
        world.RealmOf(seat).Buildings.Clear();
        world.RealmOf(seat).Development = 10;
        world.Factions[sponsor].Silver = 5000;
        Assert.Equal(BuildCheck.Ok, world.CanBuild(sponsor, seat, building));
        world.Advance(new SimCommand[] { new BuildCommand { Tick = world.Tick, PlayerId = sponsor, Sequence = 0, Region = seat, Building = project.Id } });
        Assert.Equal(building, world.RealmOf(seat).Project);

        Until(world, world.Day + 2, () => Entry(world, id, trialBeat) >= 0);
        int trial = Entry(world, id, trialBeat);
        Assert.True(world.SagaWaits(trial));
        world = Reload(world, setup);
        SagaEntry entry = world.SagaLog[trial];
        Assert.Equal(sponsor, entry.Court);
        Assert.Equal(seat, entry.Region);
        var choice = world.SagaBeats[entry.Beat].Options[option];
        Assert.Null(world.SagaChoiceObstacle(entry, choice));

        if (option == 1)
        {
            CampaignWorld broke = Reload(world, setup);
            broke.Factions[sponsor].Silver = 0;
            Assert.Equal("silver", broke.SagaChoiceObstacle(entry, choice));
            int unchanged = broke.RealmOf(seat).ProjectDays;
            broke.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = broke.Tick, PlayerId = player, Sequence = 0, Entry = trial, Option = option } });
            Assert.True(broke.SagaWaits(trial));
            Assert.Equal(unchanged, broke.RealmOf(seat).ProjectDays);
            Until(broke, broke.Day + 8, () => !broke.SagaWaits(trial));
            Assert.Equal(2, broke.SagaChosen(trial));

            CampaignWorld cancelled = Reload(world, setup);
            cancelled.Advance(new SimCommand[] { new CancelBuildCommand { Tick = cancelled.Tick, PlayerId = sponsor, Sequence = 0, Region = seat } });
            Assert.Equal("work", cancelled.SagaChoiceObstacle(entry, choice));
            Answer(cancelled, player, trial, 2);
            Assert.Equal(-1, cancelled.RealmOf(seat).Project);
            int day = cancelled.SagaLog[trial].Day;
            Until(cancelled, day + 14, () => Entry(cancelled, id, Verse("work_02_filed")) >= 0);
        }

        int silver = world.Factions[sponsor].Silver;
        int before = world.RealmOf(seat).ProjectDays;
        int commissioned = world.WonderDaysNeeded(sponsor);
        Answer(world, player, trial, option);
        Assert.Equal(silver - (option == 0 ? 72 : 28), world.Factions[sponsor].Silver);
        Assert.Equal(before + (option == 0 ? 0 : 5), world.RealmOf(seat).ProjectDays);
        Assert.Equal(commissioned, world.WonderDaysNeeded(sponsor));
        Assert.Equal("workTerms", world.SagaChoiceObstacle(entry, choice));
        world = Reload(world, setup);
        Assert.Equal("workTerms", world.SagaChoiceObstacle(entry, choice));
        Assert.Equal(before + (option == 0 ? 0 : 5), world.RealmOf(seat).ProjectDays);

        RideTo(world, world.CharacterById(id)!, Region(world, option == 0 ? "bluepoint" : "corallagoon"));
        int trialDay = entry.Day;
        ContentId result = Verse(option == 0 ? "work_02_parallel" : "work_02_shared");
        Until(world, Math.Max(world.Day + 2, trialDay + 15), () => Entry(world, id, result) >= 0);
        Assert.True(world.SagaLog[Entry(world, id, result)].Day >= trialDay + 12);
        Assert.Equal(-1, Entry(world, id, Verse("work_02_filed")));
        AgeRecord annals = WorldLegacy.Record(world, "coastal-trial", Scenario.Value, id, AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(result, Assert.Single(annals.Decisions, decision => decision.Beat == trialBeat).EchoBeat);

        CheckFirstWater(world, setup, id, sponsor, seat, building, restore, option);
    }

    private static void CheckFirstWater(CampaignWorld world, CampaignSetup setup, int id, int sponsor, int seat,
        int building, int restore, int trialOption)
    {
        Character hero = world.CharacterById(id)!;
        int player = CampaignWorld.HeroPlayerId(id);
        string route = world.SagaChosen(restore) == 0 ? "central" : "shared";
        ContentId commission = Bells("11_" + route + "_commission");
        ContentId ledger = Bells("06_stoppage_ledger");
        bool joint = world.SagaChosen(restore) == 2;
        RideTo(world, hero, Region(world, "baeksugwan"));
        WaitDay(world);
        Assert.Equal(joint, Entry(world, id, ledger) >= 0);
        RideTo(world, hero, seat);
        Until(world, world.Day + 65, () => Entry(world, id, commission) >= 0);

        int hearing = Entry(world, id, commission);
        SagaEntry entry = world.SagaLog[hearing];
        SagaBeatDef beat = world.SagaBeats[entry.Beat];
        Assert.Contains(building, world.RealmOf(seat).Buildings);
        Assert.Equal(seat, entry.Region);
        Assert.Equal(sponsor, entry.Court);

        int enabled = trialOption == 0 ? 3 : 4;
        int excluded = trialOption == 0 ? 4 : 3;
        int[] known = joint ? [0, 1, 2, enabled, 5, 6] : [0, 1, 2, enabled];
        Assert.Equal(known, Enumerable.Range(0, beat.Options.Count).Where(option => world.SagaChoiceKnown(entry, beat.Options[option])));
        if (joint)
        {
            CheckStoppageWages(world, setup, id, hearing);
        }
        Assert.Equal("evidence", world.SagaChoiceObstacle(entry, beat.Options[excluded]));
        world = Reload(world, setup);
        world.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = hearing, Option = excluded } });
        Assert.True(world.SagaWaits(hearing));

        int order = world.RealmOf(seat).Order;
        int baseDays = world.WonderDaysNeeded(sponsor);
        SagaWonderTerms terms = Assert.IsType<SagaWonderTerms>(beat.Options[enabled].WonderTerms);
        Answer(world, player, hearing, enabled);
        Assert.Equal(Math.Clamp(order + terms.Order, 0, CampaignWorld.MaxOrder), world.RealmOf(seat).Order);
        Assert.Equal(baseDays + terms.Days, world.WonderDaysNeeded(sponsor));
        Assert.Equal("workTerms", world.SagaChoiceObstacle(entry, beat.Options[0]));

        world = Reload(world, setup);
        Assert.Equal(enabled, world.SagaChosen(hearing));
        Assert.Equal(baseDays + terms.Days, world.WonderDaysNeeded(sponsor));
        string destination = route == "shared" ? "baramjae" : trialOption == 0 ? "bluepoint" : "corallagoon";
        RideTo(world, world.CharacterById(id)!, Region(world, destination));
        ContentId outcome = Bells($"12_{route}_{enabled}");
        Until(world, Math.Max(world.Day + 2, entry.Day + 27), () => Entry(world, id, outcome) >= 0);
        Assert.Equal(-1, Entry(world, id, Bells($"12_{route}_{excluded}")));
        AgeRecord legacy = WorldLegacy.Record(world, "coastal-first-water", Scenario.Value, id, AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(outcome, Assert.Single(legacy.Decisions, decision => decision.Beat == commission).EchoBeat);
    }

    private static void CheckStoppageWages(CampaignWorld source, CampaignSetup setup, int id, int hearing)
    {
        SagaEntry entry = source.SagaLog[hearing];
        SagaBeatDef beat = source.SagaBeats[entry.Beat];
        int player = CampaignWorld.HeroPlayerId(id);
        foreach (int option in new[] { 5, 6 })
        {
            CampaignWorld world = Reload(source, setup);
            int cost = beat.Options[5].RegionalJudgment!.Cost;
            world.Factions[entry.Court].Silver = cost - 1;
            Assert.Equal("silver", world.SagaChoiceObstacle(entry, beat.Options[5]));
            Assert.Null(world.SagaChoiceObstacle(entry, beat.Options[6]));
            if (option == 5)
            {
                int order = world.RealmOf(entry.Region).Order;
                world.Advance(new SimCommand[] { new ChooseSagaCommand
                {
                    Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = hearing, Option = option,
                } });
                Assert.True(world.SagaWaits(hearing));
                Assert.Equal(order, world.RealmOf(entry.Region).Order);
                world.Factions[entry.Court].Silver = cost + 20;
            }

            int silver = world.Factions[entry.Court].Silver;
            int before = world.RealmOf(entry.Region).Order;
            int days = world.WonderDaysNeeded(entry.Court);
            Answer(world, player, hearing, option);
            int expectedCost = option == 5 ? cost : 0;
            Assert.Equal(silver - expectedCost, world.Factions[entry.Court].Silver);
            SagaWonderTerms terms = beat.Options[option].WonderTerms!;
            Assert.Equal(Math.Clamp(before + terms.Order, 0, CampaignWorld.MaxOrder), world.RealmOf(entry.Region).Order);
            Assert.Equal(days + terms.Days, world.WonderDaysNeeded(entry.Court));
            world = Reload(world, setup);
            int destination = Region(world, option == 5 ? "baeksugwan" : "baramjae");
            var visit = new SagaVisit(hearing, destination, entry.Day + 24);
            Assert.Contains(visit, world.PromisedSagaVisits(id));
            ContentId result = Bells($"12_shared_{option}");
            Character hero = world.CharacterById(id)!;
            Until(world, visit.EarliestDay, () => world.Day >= visit.EarliestDay);
            Assert.Equal(-1, Entry(world, id, result));
            RideTo(world, hero, destination);
            Until(world, world.Day + 2, () => Entry(world, id, result) >= 0);
            Assert.DoesNotContain(visit, world.PromisedSagaVisits(id));
            Assert.Equal(-1, Entry(world, id, Bells($"12_shared_{11 - option}")));
            AgeRecord saved = WorldLegacy.Record(world, "stoppage-wages", Scenario.Value, id,
                AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
            Assert.Equal(result, Assert.Single(saved.Decisions, item => item.Beat == beat.Id).EchoBeat);
            if (option == 5)
            {
                CheckWorkRiteAfterVictory(world, setup, id, entry.Court);
            }
        }
    }

    private static void CheckWorkRiteAfterVictory(CampaignWorld world, CampaignSetup setup, int id, int sponsor)
    {
        Character hero = world.CharacterById(id)!;
        ContentId testimony = Bells("13_work_petition");
        ContentId decision = Bells("14_the_second_rope");
        ContentId outcome = Bells("15_rope_work");
        Assert.Equal(-1, Entry(world, id, testimony));
        Until(world, world.Day + world.WonderDaysNeeded(sponsor) + 3, () => world.Victor >= 0);
        Assert.Equal(sponsor, world.Victor);
        Assert.Equal(VictoryKind.Heavenspire, world.VictoryKind);

        int home = Region(world, "baramjae");
        RideTo(world, hero, home);
        Until(world, world.Day + 2, () => Entry(world, id, decision) >= 0);
        int hearing = Entry(world, id, decision);
        Assert.InRange(Entry(world, id, testimony), 0, hearing - 1);
        SagaEntry entry = world.SagaLog[hearing];
        Assert.True(world.SagaChoiceKnown(entry, world.SagaBeats[entry.Beat].Options[2]));
        Answer(world, CampaignWorld.HeroPlayerId(id), hearing, 2);

        world = Reload(world, setup);
        var visit = new SagaVisit(hearing, home, entry.Day + 21);
        Assert.Contains(visit, world.PromisedSagaVisits(id));
        Until(world, visit.EarliestDay, () => world.Day >= visit.EarliestDay);
        Assert.Equal(-1, Entry(world, id, outcome));
        Until(world, visit.EarliestDay + 2, () => Entry(world, id, outcome) >= 0);
        Assert.Equal(-1, Entry(world, id, Bells("15_rope_public")));
        Assert.Equal(-1, Entry(world, id, Bells("15_rope_families")));
        Assert.DoesNotContain(visit, world.PromisedSagaVisits(id));

        AgeRecord saved = WorldLegacy.Record(world, "work-rite", Scenario.Value, id, AgeEnding.Heavenspire, new PlainLegacyNames(Content.Value));
        Assert.Equal(outcome, Assert.Single(saved.Decisions, item => item.Beat == decision).EchoBeat);
        CampaignWorld future = CampaignWorld.Create(setup.WithLegacy(WorldLegacy.FromBytes(new WorldLegacy(new[] { saved }).ToBytes())));
        var local = Assert.Single(future.LocalObservancesAt(home), item => item.Festival.Id.Name.StartsWith("zz_second_bell_", StringComparison.Ordinal));
        Assert.Equal(ContentId.Parse("core:festival/zz_second_bell_work"), local.Festival.Id);
    }

    private static ContentFile OlderFile(string path)
    {
        string relative = Path.GetRelativePath(RepoPaths.ContentRoot, path).Replace('\\', '/');
        byte[] bytes = File.ReadAllBytes(path);
        if (relative is "core/saga/zz_two_bells_04_restoration.json" or "core/saga/zz_two_bells_03_joint_test.json")
        {
            JsonObject restoration = JsonNode.Parse(bytes)!.AsObject();
            JsonArray evidence = restoration["when"]!["knowsAny"]!.AsArray();
            Assert.True(evidence.Remove(Assert.Single(evidence, node => node?.GetValue<string>() == Appendix.Value)));
            bytes = System.Text.Encoding.UTF8.GetBytes(restoration.ToJsonString());
        }
        else if (relative is "core/saga/zz_two_bells_11_central_commission.json" or "core/saga/zz_two_bells_11_shared_commission.json"
            or "core/saga/zz_two_bells_14_the_second_rope.json")
        {
            JsonObject commission = JsonNode.Parse(bytes)!.AsObject();
            JsonArray options = commission["options"]!.AsArray();
            foreach (JsonNode? option in options.Where(option => option?["requiresBeat"] is not null).ToArray())
            {
                options.Remove(option);
            }

            bytes = System.Text.Encoding.UTF8.GetBytes(commission.ToJsonString());
        }

        return new ContentFile(relative, bytes);
    }

    private static ContentId Witness(string name) => Verse(name == "namapalace" ? "02_nama" : "02_coral");
    private static ContentId Verse(string suffix) => ContentId.Parse("core:saga/zz_haein_" + suffix);
    private static ContentId Bells(string suffix) => ContentId.Parse("core:saga/zz_two_bells_" + suffix);
    private static int Region(CampaignWorld world, string id) => world.RegionIndexOf(ContentId.Parse("core:region/" + id));
    private static bool Knows(CampaignWorld world, int hero, string lore)
        => world.KnowsLore(world.LoreIndex(ContentId.Parse("core:lore/" + lore)), -1, hero);

    private static int Entry(CampaignWorld world, int hero, ContentId id)
        => Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(
            i => world.SagaLog[i].Hero == hero && world.SagaLog[i].Beat == world.BeatIndex(id), -1);

    private static void Until(CampaignWorld world, int lastDay, Func<bool> condition)
    {
        while (!condition() && world.Day < lastDay)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        Assert.True(condition(), $"condition unmet on day {world.Day}");
    }

    private static void WaitDay(CampaignWorld world)
    {
        int day = world.Day;
        Until(world, day + 1, () => world.Day > day);
    }

    private static void Answer(CampaignWorld world, int player, int entry, int option)
    {
        world.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = entry, Option = option } });
        Assert.Equal(option, world.SagaChosen(entry));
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
