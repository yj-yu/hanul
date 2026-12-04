using System.Text.Json.Nodes;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;
using static Hanul.Sim.Tests.CampaignTestTravel;

namespace Hanul.Sim.Tests;

public sealed class CampaignAshisleRestorationTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly Lazy<ContentDatabase> BeforeMillRelief = new(() => ContentDatabase.Load(
        Directory.EnumerateFiles(Path.Combine(RepoPaths.ContentRoot, "core"), "*.json", SearchOption.AllDirectories)
            .Where(path =>
            {
                string name = Path.GetFileNameWithoutExtension(path);
                return Path.GetFileName(Path.GetDirectoryName(path)) != "saga"
                    || !name.StartsWith("zz_ashisle_roll_", StringComparison.Ordinal)
                    || string.CompareOrdinal(name, "zz_ashisle_roll_04_mill") < 0;
            })
            .Select(path => new ContentFile(Path.GetRelativePath(RepoPaths.ContentRoot, path).Replace('\\', '/'), File.ReadAllBytes(path)))));
    private static readonly ContentId Scenario = ContentId.Parse("core:scenario/five_continents");
    private static readonly ContentId Ashisle = Region("ashisle");
    private static readonly ContentId Baramjae = Region("baramjae");
    private static readonly ContentId Taegyeong = Region("taegyeong");
    private static readonly ContentId Restoration = Saga("zz_two_bells_04_restoration");
    private static readonly ContentId Ledger = ContentId.Parse("core:quest/zz_ashisle_roll_courier");
    private static readonly ContentId Proof = ContentId.Parse("core:lore/zz_ashisle_roll_tide_clause");

    [Theory]
    [InlineData(0, "common", 0, "grain")]
    [InlineData(1, "local", 1, "sacks")]
    [InlineData(0, "common", 2, "neighbors")]
    public void TheInheritedTableChangesRestorationAndTheMillRelief(int funeralAnswer, string precedent, int relief, string aftermath)
    {
        CampaignSetup previous = Setup(BeforeMillRelief.Value, precedent);
        CampaignSetup setup = Setup(Content.Value, precedent);
        CampaignWorld world = CampaignWorld.Create(previous);
        int shore = world.RegionIndexOf(Ashisle);
        int home = world.RegionIndexOf(Baramjae);
        int capital = world.RegionIndexOf(Taegyeong);
        Character hero = world.People.First(person => person.IsAlive && person.Post == CharacterPost.Drifter
            && person.IsAdultAt(world.Day, world.DaysPerYear));
        hero.Region = home;
        hero.Silver = 3000;
        int id = hero.Id;
        int player = CampaignWorld.HeroPlayerId(id);
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = id } });
        int funeral = WaitFor(world, id, Saga("zz_two_bells_01_funeral"), 7);
        int funeralDay = world.SagaLog[funeral].Day;
        Answer(world, player, funeral, funeralAnswer);
        WaitFor(world, id, Saga(funeralAnswer == 0 ? "zz_two_bells_02_public_names" : "zz_two_bells_02_sealed_names"), 22);

        RideTo(world, hero, shore);
        ContentId found = Saga("zz_ashisle_roll_01_" + precedent);
        Assert.Equal(-1, Entry(world, id, found));
        Assert.DoesNotContain(world.Missions, mission => mission.Quest == Ledger);
        AgeSite marker = Assert.Single(world.AgeSites, marker => marker.Kind == AgeSiteKind.Inscription && world.Sites[marker.Site].Region == shore);
        Until(world, () => world.ExploreObstacle(hero, marker.Site) is null, 2);
        world.Advance(new SimCommand[] { new ExploreSiteCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Site = marker.Site, Press = true } });
        WaitFor(world, id, found, 3);
        Assert.Equal(-1, Entry(world, id, Saga("zz_ashisle_roll_01_" + (precedent == "common" ? "local" : "common"))));
        Mission letter = Assert.Single(world.Missions, mission => mission.Quest == Ledger);
        Assert.Equal(id, letter.OfferedTo);
        Assert.Equal(world.Regions[shore].Owner, letter.Faction);
        Assert.NotEqual(letter.Faction, world.Regions[capital].Owner);
        Assert.Equal(capital, letter.Region);
        Assert.False(world.KnowsLore(world.LoreIndex(Proof), -1, id));

        world.Advance(new SimCommand[] { new TakeMissionCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = id, MissionId = letter.Id } });
        Assert.Equal(MissionState.Taken, letter.State);
        int deadline = letter.DueDay;
        world = Reload(world, previous);
        hero = world.CharacterById(id)!;
        RideTo(world, hero, capital);
        int receipt = WaitFor(world, id, Saga("zz_ashisle_roll_02_receipt"), 4);
        Assert.True(world.Day < deadline);
        Assert.Equal(MissionState.Done, Assert.Single(world.Missions, mission => mission.Id == letter.Id).State);
        Assert.True(world.KnowsLore(world.LoreIndex(Proof), -1, id));
        int council = WaitFor(world, id, Restoration, Math.Max(5, funeralDay + 38 - world.Day));
        Assert.True(receipt < council);
        SagaEntry offer = world.SagaLog[council];
        SagaOption design = world.SagaBeats[offer.Beat].Options[3];
        Assert.Equal(5, design.GreatWorkDays);
        Assert.True(world.SagaChoiceKnown(offer, design));
        hero.Silver = 35;
        Assert.Equal("personalSilver", world.SagaChoiceObstacle(offer, design));
        Answer(world, player, council, 3);
        Assert.True(world.SagaWaits(council));
        hero.Silver = 36;
        Answer(world, player, council, 3);
        Assert.Equal(3, world.SagaChosen(council));
        Assert.Equal(0, hero.Silver);
        hero.Silver = 500;

        int sponsor = world.Regions[capital].Owner;
        Assert.Equal(sponsor, offer.Court);
        int tower = Enumerable.Range(0, world.BuildingList.Count).Single(i => world.BuildingList[i].Wonder
            && world.BuildingList[i].Culture == world.Factions[sponsor].Culture);
        BuildingDef work = world.BuildingList[tower];
        Assert.Equal(work.Days + 5, world.BuildDays(sponsor, tower));
        Assert.Equal(work.Days + 5, world.PreviewSagaBuildDays(offer, design));
        var visit = new SagaVisit(council, home, offer.Day + 18);
        world = Reload(world, previous);
        hero = world.CharacterById(id)!;
        Assert.Contains(visit, world.PromisedSagaVisits(id));

        ContentId doctrine = work.Doctrine!.Value;
        int theory = Enumerable.Range(0, world.DoctrineList.Count).Single(i => world.DoctrineList[i].Id == doctrine);
        world.RealmOfFaction(sponsor).Known[theory] = true;
        world.RealmOf(capital).Development = 8;
        world.Factions[sponsor].Silver = 2500;
        Assert.Equal(BuildCheck.Ok, world.CanBuild(sponsor, capital, tower));
        world.Advance(new SimCommand[] { new BuildCommand { Tick = world.Tick, PlayerId = sponsor, Sequence = 0, Region = capital, Building = work.Id } });
        Assert.Equal(tower, world.RealmOf(capital).Project);
        Assert.Equal(work.Days + 5, world.RealmOf(capital).ProjectDays);

        RideTo(world, hero, home);
        ContentId result = Saga("zz_ashisle_roll_03_first_reply");
        Assert.Equal(-1, Entry(world, id, result));
        WaitFor(world, id, result, 19);
        Assert.DoesNotContain(visit, world.PromisedSagaVisits(id));

        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        Assert.Equal(3, world.SagaChosen(council));
        ContentId mill = Saga("zz_ashisle_roll_04_mill");
        Assert.Equal(-1, Entry(world, id, mill));
        int question = WaitFor(world, id, mill, 2);
        SagaEntry hearing = world.SagaLog[question];
        IReadOnlyList<SagaOption> reliefOptions = world.SagaBeats[hearing.Beat].Options;
        Assert.Equal(home, hearing.Region);
        Assert.Equal(sponsor, hearing.Court);
        world.Regions[home].Food = 65;
        world.Factions[sponsor].Silver = 41;
        Assert.Equal("judgmentGrain", world.SagaChoiceObstacle(hearing, reliefOptions[0]));
        Assert.Equal("silver", world.SagaChoiceObstacle(hearing, reliefOptions[1]));
        Assert.Null(world.SagaChoiceObstacle(hearing, reliefOptions[2]));
        if (relief < 2)
        {
            Answer(world, player, question, relief);
            Assert.True(world.SagaWaits(question));
        }

        world.Regions[home].Food = 66;
        world.Factions[sponsor].Silver = 42;
        world.RealmOf(home).Order = 50;
        Answer(world, player, question, relief);
        Assert.Equal(relief, world.SagaChosen(question));
        Assert.Equal(relief == 0 ? 50 : 66, world.Regions[home].Food);
        Assert.Equal(relief == 1 ? 0 : 42, world.Factions[sponsor].Silver);
        Assert.Equal(relief == 0 ? 55 : relief == 1 ? 52 : 50, world.RealmOf(home).Order);

        var millVisit = new SagaVisit(question, home, hearing.Day + 24);
        ContentId millOutcome = Saga("zz_ashisle_roll_05_mill_" + aftermath);
        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        Assert.Contains(millVisit, world.PromisedSagaVisits(id));
        RideTo(world, hero, capital);
        WaitFor(world, id, Saga("zz_two_bells_05_shared"), 18);
        Assert.Equal(-1, Entry(world, id, Saga("zz_two_bells_05_central")));
        Until(world, () => world.RealmOf(capital).Buildings.Contains(tower), work.Days);
        WaitFor(world, id, Saga("zz_two_bells_11_shared_commission"), 4);
        Assert.Equal(-1, Entry(world, id, millOutcome));
        RideTo(world, hero, home);
        WaitFor(world, id, millOutcome, 25);
        Assert.DoesNotContain(millVisit, world.PromisedSagaVisits(id));
        foreach (string other in new[] { "grain", "sacks", "neighbors" }.Where(name => name != aftermath))
        {
            Assert.Equal(-1, Entry(world, id, Saga("zz_ashisle_roll_05_mill_" + other)));
        }

        AgeRecord age = WorldLegacy.Record(world, "ashisle-restoration", Scenario.Value, id, AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(result, Assert.Single(age.Decisions, decision => decision.Beat == Restoration).EchoBeat);
        Assert.Equal(millOutcome, Assert.Single(age.Decisions, decision => decision.Beat == mill).EchoBeat);
        var legacy = new WorldLegacy(new[] { age });
        CampaignWorld successor = CampaignWorld.Create(setup.WithLegacy(WorldLegacy.FromBytes(legacy.ToBytes())));
        if (relief == 0)
        {
            SagaRoadMeal meal = Assert.IsType<SagaRoadMeal>(successor.AgeRoadMealAt(home));
            Assert.True(meal.OnlyWithoutSilver);
            Character traveler = successor.People.First(person => person.IsAlive && person.Post == CharacterPost.Drifter
                && person.IsAdultAt(successor.Day, successor.DaysPerYear));
            traveler.Region = home;
            int heir = traveler.Id;
            int heirPlayer = CampaignWorld.HeroPlayerId(heir);
            successor.Advance(new SimCommand[] { new ClaimHeroCommand
            {
                Tick = successor.Tick, PlayerId = heirPlayer, Sequence = 0, CharacterId = heir, Needs = true
            } });
            traveler.Silver = 0;
            successor.DailyOf(heir)!.Rations = 0;
            successor.Regions[home].Food = meal.Grain + meal.Reserve;
            int destination = successor.LinksOf(home).First();
            successor.Advance(new SimCommand[] { new TravelCommand
            {
                Tick = successor.Tick, PlayerId = heirPlayer, Sequence = 0, Region = destination
            } });
            Assert.Contains(successor.Events, entry => entry.Kind == CampaignEventKind.RoadMealGiven && entry.CharacterA == heir);
            Assert.Equal(50, successor.Regions[home].Food);
        }
        else
        {
            Assert.Null(successor.AgeRoadMealAt(home));
            Assert.Equal(relief == 1, successor.AgeSites.Any(marker => marker.Kind == AgeSiteKind.Memorial
                && marker.Outcome == millOutcome && successor.Sites[marker.Site].Region == home));
        }
    }

    [Theory]
    [InlineData(0, "guarantee")]
    [InlineData(1, "account")]
    [InlineData(2, "wait")]
    public void SawolsMillstoneLetsTheNextAgeAskForWitnessesWithoutNamingTheGuests(int answer, string aftermath)
    {
        ContentDatabase content = Content.Value;
        ContentId mill = Saga("zz_ashisle_roll_04_mill");
        ContentId oldOutcome = Saga("zz_ashisle_roll_05_mill_sacks");
        Assert.True(content.TryGetSagaBeat(mill, out SagaBeatDef? oldHearing));
        Assert.True(content.TryGetSagaBeat(oldOutcome, out SagaBeatDef? oldResult));
        var oldDecision = new AgeDecision(mill, Baramjae, oldHearing!.Names, oldHearing.Options[1].Names,
            oldResult!.AnnalsEcho!.Text, oldOutcome);
        var age = new AgeRecord(1, "sawols-sacks", Scenario.Value, 90, AgeEnding.LaidDown, new LocalizedText { Ko = "", En = "" },
            Array.Empty<AgeRealm>(), Array.Empty<AgePerson>(), Array.Empty<AgeRelic>(), Array.Empty<AgeField>())
        {
            Decisions = new[] { oldDecision }
        };
        var annals = new WorldLegacy(new[] { age });
        CampaignSetup setup = Setup(content, "local").WithLegacy(WorldLegacy.FromBytes(annals.ToBytes()));
        CampaignWorld world = CampaignWorld.Create(setup);
        int home = world.RegionIndexOf(Baramjae);
        int baeksu = world.RegionIndexOf(Region("baeksugwan"));
        int dolgol = world.RegionIndexOf(Region("dolgol"));
        Character hero = world.People.First(person => person.IsAlive && person.Post == CharacterPost.Drifter
            && person.IsAdultAt(world.Day, world.DaysPerYear));
        hero.Region = home;
        hero.Silver = 500;
        int id = hero.Id;
        int player = CampaignWorld.HeroPlayerId(id);
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = id } });
        AgeSite marker = Assert.Single(world.AgeSites, site => site.Kind == AgeSiteKind.Memorial && site.Outcome == oldOutcome);
        Assert.Equal(home, world.Sites[marker.Site].Region);
        ContentId stone = Saga("zz_ashisle_roll_06_stone");
        ContentId evidence = Saga("zz_ashisle_roll_07_witness");
        ContentId hearingId = Saga("zz_ashisle_roll_08_sacks_hearing");

        RideTo(world, hero, baeksu);
        Assert.Equal(-1, Entry(world, id, evidence));
        RideTo(world, hero, home);
        Assert.Equal(-1, Entry(world, id, stone));
        Assert.Equal(-1, Entry(world, id, hearingId));
        Until(world, () => world.ExploreObstacle(hero, marker.Site) is null, 3);
        world.Advance(new SimCommand[] { new ExploreSiteCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 0, Site = marker.Site, Press = true
        } });
        int notice = WaitFor(world, id, stone, 3);
        bool broughtWitness = answer == 1;
        Answer(world, player, notice, broughtWitness ? 0 : 1);
        if (broughtWitness)
        {
            var trip = new SagaVisit(notice, baeksu, world.SagaLog[notice].Day + 1);
            Assert.Contains(trip, world.PromisedSagaVisits(id));
            world = Reload(world, setup);
            hero = world.CharacterById(id)!;
            Assert.Contains(trip, world.PromisedSagaVisits(id));
            Assert.Equal(-1, Entry(world, id, hearingId));
            RideTo(world, hero, baeksu);
            WaitFor(world, id, evidence, 3);
            Assert.DoesNotContain(trip, world.PromisedSagaVisits(id));
            Assert.Equal(-1, Entry(world, id, hearingId));
            RideTo(world, hero, home);
        }

        int hearing = WaitFor(world, id, hearingId, 3);
        SagaEntry entry = world.SagaLog[hearing];
        IReadOnlyList<SagaOption> options = world.SagaBeats[entry.Beat].Options;
        Assert.Equal(broughtWitness, world.SagaChoiceKnown(entry, options[1]));
        if (!broughtWitness)
        {
            Assert.Equal(-1, Entry(world, id, evidence));
            Answer(world, player, hearing, 1);
            Assert.True(world.SagaWaits(hearing));
        }

        int court = world.Regions[home].Owner;
        Assert.Equal(court, entry.Court);
        hero.Silver = 17;
        world.Factions[court].Silver = 7;
        Assert.Equal("personalSilver", world.SagaChoiceObstacle(entry, options[0]));
        Assert.Equal(broughtWitness ? "silver" : "evidence", world.SagaChoiceObstacle(entry, options[1]));
        Assert.Null(world.SagaChoiceObstacle(entry, options[2]));
        hero.Silver = 18;
        world.Factions[court].Silver = 8;
        Answer(world, player, hearing, answer);
        Assert.Equal(answer, world.SagaChosen(hearing));
        Assert.Equal(answer == 0 ? 0 : 18, hero.Silver);
        Assert.Equal(answer == 1 ? 0 : 8, world.Factions[court].Silver);

        var appointment = new SagaVisit(hearing, home, entry.Day + 12);
        ContentId outcome = Saga("zz_ashisle_roll_09_sacks_" + aftermath);
        Assert.Contains(appointment, world.PromisedSagaVisits(id));
        hero.Silver = 100;
        RideTo(world, hero, dolgol);
        Until(world, () => world.Day >= appointment.EarliestDay, 13);
        Assert.Equal(-1, Entry(world, id, outcome));
        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        Assert.Contains(appointment, world.PromisedSagaVisits(id));
        RideTo(world, hero, home);
        WaitFor(world, id, outcome, 3);
        Assert.DoesNotContain(appointment, world.PromisedSagaVisits(id));
        foreach (string other in new[] { "guarantee", "account", "wait" }.Where(name => name != aftermath))
        {
            Assert.Equal(-1, Entry(world, id, Saga("zz_ashisle_roll_09_sacks_" + other)));
        }

        AgeRecord result = WorldLegacy.Record(world, "a-sack-returned", Scenario.Value, id, AgeEnding.LaidDown, new PlainLegacyNames(content));
        Assert.Equal(outcome, Assert.Single(result.Decisions, decision => decision.Beat == hearingId).EchoBeat);
    }

    [Theory]
    [InlineData(0, "sealed_guarantee", "guarantee", false)]
    [InlineData(1, "tide_for_the_dead", "grave", false)]
    [InlineData(2, "letter_unsealed", "letters", true)]
    public void TheSurvivorsDispatchChangesADesignOrAnActiveWork(int coastalAnswer, string ending, string copy, bool afterDesign)
    {
        CampaignSetup setup = Setup(Content.Value, "common");
        var world = CampaignWorld.Create(setup);
        int shore = world.RegionIndexOf(Ashisle);
        int home = world.RegionIndexOf(Baramjae);
        int capital = world.RegionIndexOf(Taegyeong);
        Character hero = world.People.First(person => person.IsAlive && person.Post == CharacterPost.Drifter
            && person.IsAdultAt(world.Day, world.DaysPerYear));
        hero.Region = home;
        hero.Silver = 3000;
        int id = hero.Id;
        int player = CampaignWorld.HeroPlayerId(id);
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = id } });
        int funeral = WaitFor(world, id, Saga("zz_two_bells_01_funeral"), 7);
        bool publicNames = afterDesign || coastalAnswer == 0;
        Answer(world, player, funeral, publicNames ? 0 : 1);
        WaitFor(world, id, Saga(publicNames ? "zz_two_bells_02_public_names" : "zz_two_bells_02_sealed_names"), 22);
        int council = -1;
        ContentId receipt = Saga("zz_ashisle_roll_02_receipt");
        ContentId dispatch = ContentId.Parse("core:quest/zz_ashisle_return_dispatch");
        ContentId carriedProof = ContentId.Parse("core:lore/zz_ashisle_return_dispatch");
        if (afterDesign)
        {
            Mission funeralRoll = Assert.Single(world.Missions, mission => mission.Quest == ContentId.Parse("core:quest/zz_two_bells_public_roll"));
            Take(world, funeralRoll.Id);
            RideTo(world, hero, capital);
            council = WaitFor(world, id, Restoration, 23);
            Assert.False(world.SagaChoiceKnown(world.SagaLog[council], world.SagaBeats[world.SagaLog[council].Beat].Options[3]));
            Answer(world, player, council, 0);
        }

        RideTo(world, hero, shore);
        Assert.DoesNotContain(world.Missions, mission => mission.Quest == dispatch);
        // The coastal campaign test plays all earlier rescue scenes. Start from its final hearing here.
        var fire = typeof(CampaignWorld).GetMethod("FireBeat", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        ContentId returnRegister = Saga("zz_hookisle_vow_13_return_register");
        fire.Invoke(world, new object[] { world.BeatIndex(returnRegister), world.Regions[shore].Owner, hero, shore });
        int returning = Entry(world, id, returnRegister);
        world.Factions[world.Regions[shore].Owner].Silver = 150;
        world.Regions[shore].Food = 48;
        Answer(world, player, returning, coastalAnswer);
        Assert.Equal(coastalAnswer, world.SagaChosen(returning));
        ContentId conclusion = Saga("zz_hookisle_vow_14_" + ending);
        WaitFor(world, id, conclusion, 16);
        ContentId opening = Saga("zz_ashisle_roll_01_return_" + copy);
        WaitFor(world, id, opening, 2);

        Mission letter = Assert.Single(world.Missions, mission => mission.Quest == dispatch);
        Assert.Equal(id, letter.OfferedTo);
        Assert.Equal(world.Regions[shore].Owner, letter.Faction);
        Assert.Equal(capital, letter.Region);
        Assert.NotEqual(letter.Faction, world.Regions[capital].Owner);
        Assert.False(world.KnowsLore(world.LoreIndex(carriedProof), -1, id));
        Assert.False(world.KnowsLore(world.LoreIndex(Proof), -1, id));
        Assert.Equal(-1, Entry(world, id, Saga("zz_ashisle_roll_01_common")));
        Assert.Equal(-1, Entry(world, id, Saga("zz_ashisle_roll_01_local")));
        Assert.Single(world.SagaLog, e => e.Hero == id
            && world.SagaBeats[e.Beat].Id.Value.StartsWith("core:saga/zz_ashisle_roll_01_return_", StringComparison.Ordinal));

        if (coastalAnswer == 0)
        {
            CampaignWorld withoutLetter = Reload(world, setup);
            RideTo(withoutLetter, withoutLetter.CharacterById(id)!, capital);
            Until(withoutLetter, () => withoutLetter.Day > world.Day + 35, 36);
            Assert.False(withoutLetter.KnowsLore(withoutLetter.LoreIndex(carriedProof), -1, id));
            Assert.Equal(-1, Entry(withoutLetter, id, receipt));
        }

        Take(world, letter.Id);
        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        Assert.Equal(MissionState.Taken, Assert.Single(world.Missions, mission => mission.Id == letter.Id).State);
        RideTo(world, hero, capital);
        Until(world, () => world.KnowsLore(world.LoreIndex(carriedProof), -1, id), 2);
        Assert.Equal(MissionState.Done, Assert.Single(world.Missions, mission => mission.Id == letter.Id).State);
        Assert.False(world.KnowsLore(world.LoreIndex(Proof), -1, id));

        if (!afterDesign)
        {
            int acknowledged = WaitFor(world, id, receipt, 3);
            council = WaitFor(world, id, Restoration, 25);
            Assert.True(acknowledged < council);
        }
        else
        {
            Assert.Equal(-1, Entry(world, id, receipt));
            Assert.Equal(0, world.SagaChosen(council));
        }
        SagaEntry design = world.SagaLog[council];
        int sponsor = design.Court;
        int tower = Enumerable.Range(0, world.BuildingList.Count).Single(i => world.BuildingList[i].Wonder
            && world.BuildingList[i].Culture == world.Factions[sponsor].Culture);
        BuildingDef work = world.BuildingList[tower];
        if (!afterDesign)
        {
            SagaOption waterReport = world.SagaBeats[design.Beat].Options[3];
            Assert.True(world.SagaChoiceKnown(design, waterReport));
            Assert.Equal(work.Days + 5, world.PreviewSagaBuildDays(design, waterReport));
            Answer(world, player, council, 3);
            Assert.Equal(3, world.SagaChosen(council));
        }
        Assert.Equal(world.PreviewSagaBuildDays(design, world.SagaBeats[design.Beat].Options[afterDesign ? 0 : 3]),
            world.BuildDays(sponsor, tower));

        ContentId doctrine = work.Doctrine!.Value;
        int theory = Enumerable.Range(0, world.DoctrineList.Count).Single(i => world.DoctrineList[i].Id == doctrine);
        world.RealmOfFaction(sponsor).Known[theory] = true;
        world.RealmOf(capital).Development = 8;
        world.Factions[sponsor].Silver = 2500;
        Assert.Equal(BuildCheck.Ok, world.CanBuild(sponsor, capital, tower));
        world.Advance(new SimCommand[] { new BuildCommand { Tick = world.Tick, PlayerId = sponsor, Sequence = 0, Region = capital, Building = work.Id } });
        int initialDays = world.RealmOf(capital).ProjectDays;
        ContentId hearingId = Saga("zz_ashisle_return_01_late_hearing");
        Assert.Equal(-1, Entry(world, id, hearingId));
        int hearing = WaitFor(world, id, hearingId, 5);
        Assert.InRange(initialDays - world.RealmOf(capital).ProjectDays, 3, 4);
        SagaEntry signed = world.SagaLog[hearing];
        Assert.Equal(sponsor, signed.Court);

        if (afterDesign)
        {
            for (int option = 0; option < 2; option++)
            {
                CampaignWorld branch = Reload(world, setup);
                int days = branch.RealmOf(capital).ProjectDays;
                branch.Factions[sponsor].Silver = 25;
                var options = branch.SagaBeats[signed.Beat].Options;
                Assert.Equal("silver", branch.SagaChoiceObstacle(signed, options[0]));
                if (option == 0)
                {
                    Answer(branch, player, hearing, option);
                    Assert.True(branch.SagaWaits(hearing));
                }
                branch.Factions[sponsor].Silver = 100;
                Answer(branch, player, hearing, option);
                Assert.Equal(option, branch.SagaChosen(hearing));
                Assert.Equal(option == 0 ? 74 : 100, branch.Factions[sponsor].Silver);
                Assert.Equal(days + (option == 0 ? 4 : 0), branch.RealmOf(capital).ProjectDays);
                int earliest = signed.Day + 14;
                ContentId outcome = Saga(option == 0 ? "zz_ashisle_return_02_paid_watch" : "zz_ashisle_return_02_open_ledger");
                Assert.Contains(new SagaVisit(hearing, capital, earliest), branch.PromisedSagaVisits(id));
                branch = Reload(branch, setup);
                Until(branch, () => branch.Day == earliest, 14);
                Assert.Equal(-1, Entry(branch, id, outcome));
                WaitFor(branch, id, outcome, 2);
                AgeRecord annals = WorldLegacy.Record(branch, "ashisle-dispatch", Scenario.Value, id, AgeEnding.LaidDown,
                    new PlainLegacyNames(Content.Value));
                Assert.Equal(outcome, Assert.Single(annals.Decisions, decision => decision.Beat == hearingId).EchoBeat);
                Assert.Equal(0, branch.SagaChosen(council));
            }
        }

        void Take(CampaignWorld current, int mission)
        {
            current.Advance(new SimCommand[] { new TakeMissionCommand
            {
                Tick = current.Tick, PlayerId = player, Sequence = 0, CharacterId = id, MissionId = mission
            } });
            Assert.Equal(MissionState.Taken, Assert.Single(current.Missions, item => item.Id == mission).State);
        }
    }

    private static CampaignSetup Setup(ContentDatabase content, string precedent)
    {
        CampaignSetup full = CampaignSetup.FromScenario(content, Scenario, 811);
        var route = new[]
        {
            "ashisle", "sea_misty_dawn_sea", "sea_blue_dawn_sea", "sea_western_dawn_sea_2", "sea_northern_spice_sea",
            "changgangjin", "chandrapura", "kalatirtha", "namgyojin", "taegyeong", "cheonghahyeon", "baeksugwan", "dolgol", "baramjae"
        }.Select(Region).ToHashSet();
        FactionSetup shore = full.Factions.Single(faction => faction.Culture.Name == "black_sails") with
        {
            Seat = Ashisle, Holds = new[] { Ashisle }
        };
        FactionSetup court = full.Factions.First(faction => faction.Culture.Name == "cheonwon") with
        {
            Seat = Taegyeong, Holds = new[] { Taegyeong, Baramjae }
        };
        var setup = new CampaignSetup(content, full.Seed, new[] { shore, court }, Array.Empty<ArmyPlacement>(),
            full.Regions.Where(region => route.Contains(region.Id)).ToArray(), calendar: full.Calendar, drifters: 2)
        {
            Wars = "none", Victory = new VictoryRules { ConquestPercent = 100, Prosperity = 1000, WonderDays = 90 }
        };
        ContentId sourceId = Saga("zz_ashisle_tide_02_comparison");
        ContentId resultId = Saga("zz_ashisle_tide_03_" + precedent);
        Assert.True(content.TryGetSagaBeat(sourceId, out SagaBeatDef? source));
        Assert.True(content.TryGetSagaBeat(resultId, out SagaBeatDef? result));
        int option = precedent == "common" ? 0 : 1;
        var decision = new AgeDecision(sourceId, Ashisle, source!.Names, source.Options[option].Names, result!.AnnalsEcho!.Text, resultId);
        var age = new AgeRecord(1, "sea-table", Scenario.Value, 120, AgeEnding.Heavenspire, new LocalizedText { Ko = "", En = "" },
            Array.Empty<AgeRealm>(), Array.Empty<AgePerson>(), Array.Empty<AgeRelic>(), Array.Empty<AgeField>()) { Decisions = new[] { decision } };
        return setup.WithLegacy(new WorldLegacy(new[] { age }));
    }

    private static void Answer(CampaignWorld world, int player, int entry, int option) =>
        world.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Entry = entry, Option = option } });

    private static CampaignWorld Reload(CampaignWorld world, CampaignSetup setup)
    {
        var save = new SimWriter();
        world.Save(save);
        CampaignWorld copy = CampaignWorld.Create(setup);
        copy.Load(new SimReader(save.WrittenMemory));
        return copy;
    }

    private static void Until(CampaignWorld world, Func<bool> condition, int days)
    {
        int deadline = world.Tick + days * CampaignWorld.TicksPerDay;
        while (!condition() && world.Tick < deadline)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
        Assert.True(condition(), $"condition unmet on day {world.Day}");
    }

    private static int WaitFor(CampaignWorld world, int hero, ContentId beat, int days)
    {
        Until(world, () => Entry(world, hero, beat) >= 0, days);
        return Entry(world, hero, beat);
    }

    private static int Entry(CampaignWorld world, int hero, ContentId beat)
        => Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(i =>
            world.SagaLog[i].Beat == world.BeatIndex(beat) && world.SagaLog[i].Hero == hero, -1);

    internal static bool IsBeforeInheritedTableChoicesFile(string path)
        // The kitchen chain follows restoration option 3, which this earlier content snapshot removes.
        => !Path.GetFileName(path).StartsWith("zz_two_bells_kitchen_", StringComparison.Ordinal);

    internal static ContentFile WithoutInheritedTableChoices(ContentFile file)
    {
        if (file.RelativePath == "core/saga/zz_two_bells_04_restoration.json")
        {
            JsonObject beat = JsonNode.Parse(file.Bytes.Span)!.AsObject();
            JsonArray options = beat["options"]!.AsArray();
            options.RemoveAt(4);
            options.RemoveAt(3);
            JsonArray evidence = beat["when"]!["knowsAny"]!.AsArray();
            Assert.True(evidence.Remove(Assert.Single(evidence, node => node?.GetValue<string>() == Proof.Value)));
            Assert.True(evidence.Remove(Assert.Single(evidence, node => node?.GetValue<string>() == "core:lore/zz_ashisle_return_dispatch")));
            Assert.True(evidence.Remove(Assert.Single(evidence, node => node?.GetValue<string>() == CampaignKaramsarAshesTests.WinterNoticeEvidence)));
            return file with { Bytes = System.Text.Encoding.UTF8.GetBytes(beat.ToJsonString()) };
        }

        if (file.RelativePath is "core/saga/zz_two_bells_05_shared.json" or "core/saga/zz_two_bells_06_public_shared.json"
            or "core/saga/zz_two_bells_06_sealed_shared.json" or "core/saga/zz_two_bells_11_shared_commission.json")
        {
            JsonObject beat = JsonNode.Parse(file.Bytes.Span)!.AsObject();
            JsonArray choices = beat["when"]!["choseAny"]!.AsArray();
            Assert.True(choices.Remove(Assert.Single(choices, node => node?["beat"]?.GetValue<string>() == Restoration.Value
                && node?["option"]?.GetValue<int>() == 3)));
            Assert.True(choices.Remove(Assert.Single(choices, node => node?["beat"]?.GetValue<string>() == Restoration.Value
                && node?["option"]?.GetValue<int>() == 4)));
            if (file.RelativePath == "core/saga/zz_two_bells_11_shared_commission.json")
            {
                RemoveHarvestCommission(beat);
            }
            return file with { Bytes = System.Text.Encoding.UTF8.GetBytes(beat.ToJsonString()) };
        }

        if (file.RelativePath == "core/saga/zz_two_bells_11_central_commission.json")
        {
            JsonObject beat = JsonNode.Parse(file.Bytes.Span)!.AsObject();
            RemoveHarvestCommission(beat);
            return file with { Bytes = System.Text.Encoding.UTF8.GetBytes(beat.ToJsonString()) };
        }

        return file;
    }

    private static void RemoveHarvestCommission(JsonObject beat)
    {
        JsonArray options = beat["options"]!.AsArray();
        Assert.True(options.Remove(Assert.Single(options, option =>
            option?["requiresBeat"]?.GetValue<string>() == CampaignKaramsarAshesTests.WinterNoticeHearing)));
    }

    private static ContentId Region(string name) => ContentId.Parse("core:region/" + name);
    private static ContentId Saga(string name) => ContentId.Parse("core:saga/" + name);
}
