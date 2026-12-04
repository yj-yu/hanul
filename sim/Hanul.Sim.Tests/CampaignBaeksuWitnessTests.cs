
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;
using static Hanul.Sim.Tests.CampaignTestTravel;

namespace Hanul.Sim.Tests;

public sealed class CampaignBaeksuWitnessTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly Lazy<ContentDatabase> BeforeThreshold = new(() => ContentDatabase.Load(
        Directory.EnumerateFiles(Path.Combine(RepoPaths.ContentRoot, "core"), "*.json", SearchOption.AllDirectories)
            .Where(path => !Path.GetFileName(path).StartsWith("zz_baeksu_departure_", StringComparison.Ordinal)
                && !Path.GetFileName(path).StartsWith("zz_moon_height_", StringComparison.Ordinal)
                && !Path.GetFileName(path).StartsWith("zz_yeonseo_walk_", StringComparison.Ordinal)
                && !Path.GetFileName(path).StartsWith("zz_baeksu_threshold_", StringComparison.Ordinal)
                && !Path.GetFileName(path).StartsWith("zz_baeksu_inherited_oath_", StringComparison.Ordinal))
            .Select(path => new ContentFile(Path.GetRelativePath(RepoPaths.ContentRoot, path).Replace('\\', '/'), File.ReadAllBytes(path)))));
    private static readonly ContentId Oath = ContentId.Parse("core:book/oath_by_the_threshold");
    private static readonly ContentId Ledger = ContentId.Parse("core:book/night_sluice_roll");
    private static readonly ContentId Testimony = ContentId.Parse("core:lore/black_moon_returned_worker");
    private static readonly ContentId Hearing = ContentId.Parse("core:saga/zz_baeksu_witness_01_register");
    private static readonly ContentId Named = ContentId.Parse("core:saga/zz_baeksu_witness_02_named");
    private static readonly ContentId Held = ContentId.Parse("core:saga/zz_baeksu_witness_02_held");

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void BothAccountsOpenTheHearingAndItsAnswerSurvivesIntoTheAftermath(int option, bool ledgerFirst)
    {
        CampaignSetup setup = Setup(Content.Value);
        CampaignSetup oldSetup = Setup(BeforeThreshold.Value);
        CampaignWorld world = CampaignWorld.Create(oldSetup);
        Character hero = world.People.First(person => person.IsAlive && person.Post == CharacterPost.Drifter
            && person.Region >= 0 && person.IsAdultAt(world.Day, world.DaysPerYear));
        int heroId = hero.Id;
        int player = CampaignWorld.HeroPlayerId(heroId);
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = heroId } });
        int pass = world.RegionIndexOf(ContentId.Parse("core:region/baeksugwan"));
        int neighbour = world.RegionIndexOf(ContentId.Parse("core:region/dolgol"));
        hero.Region = pass;
        int testimony = world.LoreIndex(Testimony);
        world.GainBook(hero, world.BookIndex(ledgerFirst ? Ledger : Oath), BookWay.Read, pass);

        AdvanceToDay(world, 15);
        Assert.Equal(-1, Entry(world, heroId, Hearing));
        Assert.False(world.KnowsLore(testimony, -1, heroId));

        hero.Region = neighbour;
        world.GainBook(hero, world.BookIndex(ledgerFirst ? Oath : Ledger), BookWay.Read, neighbour);
        AdvanceToDay(world, 16);
        Assert.Equal(-1, Entry(world, heroId, Hearing));
        Assert.Null(world.TravelObstacle(hero, pass));
        world.Advance(new SimCommand[] { new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Region = pass } });
        int travelDeadline = world.Day + 9;
        while (Entry(world, heroId, Hearing) < 0 && world.Day < travelDeadline)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        int hearing = Entry(world, heroId, Hearing);
        Assert.True(hearing >= 0);
        Assert.Equal(pass, world.SagaLog[hearing].Region);
        Assert.True(world.KnowsLore(testimony, -1, heroId));
        int day = world.SagaLog[hearing].Day;
        world = Reload(world, oldSetup);
        Assert.True(world.SagaWaits(hearing));
        world.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 2, Entry = hearing, Option = option } });
        Assert.Equal(option, world.SagaChosen(hearing));
        world = Reload(world, oldSetup);
        Assert.Equal(option, world.SagaChosen(hearing));

        const string scenario = "core:scenario/border_war";
        var names = new PlainLegacyNames(Content.Value);
        AgeRecord beforeReunion = WorldLegacy.Record(world, "before-baeksu", scenario, heroId, AgeEnding.LaidDown, names);
        Assert.Null(Assert.Single(beforeReunion.Decisions, decision => decision.Beat == Hearing).Echo);
        byte[] oldBytes = new WorldLegacy(new[] { beforeReunion }).ToBytes();
        Assert.Equal(3, BitConverter.ToInt32(oldBytes, sizeof(uint)));
        Assert.Equal(oldBytes, WorldLegacy.FromBytes(oldBytes).ToBytes());

        AdvanceToDay(world, day + 29);
        Assert.Equal(-1, Entry(world, heroId, Named));
        Assert.Equal(-1, Entry(world, heroId, Held));
        AdvanceToDay(world, day + 32);
        Assert.True(Entry(world, heroId, option == 0 ? Named : Held) >= 0);
        Assert.Equal(-1, Entry(world, heroId, option == 0 ? Held : Named));

        AgeRecord age = WorldLegacy.Record(world, "baeksu", scenario, heroId, AgeEnding.LaidDown, names);
        AgeDecision recorded = Assert.Single(age.Decisions, decision => decision.Beat == Hearing);
        Assert.Equal(world.SagaBeats[world.BeatIndex(Hearing)].Options[option].Names, recorded.Choice);
        int aftermath = world.BeatIndex(option == 0 ? Named : Held);
        Assert.Equal(world.SagaBeats[aftermath].AnnalsEcho!.Text, recorded.Echo);
        Assert.Equal(option == 0 ? Named : Held, recorded.EchoBeat);

        WorldLegacy history = WorldLegacy.FromBytes(oldBytes);
        history.Add(age);
        byte[] revisedBytes = history.ToBytes();
        Assert.Equal(5, BitConverter.ToInt32(revisedBytes, sizeof(uint)));
        WorldLegacy carried = WorldLegacy.FromBytes(revisedBytes);
        Assert.Null(Assert.Single(carried.Ages[0].Decisions, decision => decision.Beat == Hearing).Echo);
        Assert.Equal(recorded, Assert.Single(carried.Ages[1].Decisions, decision => decision.Beat == Hearing));
        Assert.Equal(revisedBytes, carried.ToBytes());

        AgeRecord textOnlyAge = age with { Decisions = age.Decisions.Select(decision => decision with { EchoBeat = null }).ToArray() };
        byte[] textOnlyBytes = new WorldLegacy(new[] { beforeReunion, textOnlyAge }).ToBytes();
        Assert.Equal(4, BitConverter.ToInt32(textOnlyBytes, sizeof(uint)));
        WorldLegacy textOnly = WorldLegacy.FromBytes(textOnlyBytes);
        Assert.Equal(textOnlyBytes, textOnly.ToBytes());

        AssertNextAge(setup, carried, recorded, heroId, pass, neighbour, option, option);
        AssertNextAge(setup, textOnly, recorded with { EchoBeat = null }, heroId, pass, neighbour, option, 1 - option);

        CampaignWorld oldWorld = CampaignWorld.Create(setup.WithLegacy(WorldLegacy.FromBytes(oldBytes)));
        AgeSite oldMarker = Assert.Single(oldWorld.AgeSites, site => site.Kind == AgeSiteKind.Inscription && oldWorld.Sites[site.Site].Region == pass);
        Assert.Equal(CampaignWorld.AgeRuinKind, oldWorld.KindOf(oldWorld.Sites[oldMarker.Site]).Id);

        ContentId threshold = Threshold("saga", "01_door");
        Assert.Equal(-1, world.BeatIndex(threshold));
        CampaignWorld reopened = Reload(world, setup);
        AdvanceToDay(reopened, reopened.Day + 2);
        int question = Entry(reopened, heroId, threshold);
        Assert.True(question >= 0);
        Assert.True(reopened.SagaWaits(question));
        reopened.Advance(new SimCommand[] { new ChooseSagaCommand
        {
            Tick = reopened.Tick, PlayerId = player, Sequence = 3, Entry = question, Option = option,
        } });
        Assert.Equal(option, reopened.SagaChosen(question));

        AssertThresholdRoute(Reload(reopened, setup), setup, heroId, pass, option, takeLetter: true);
        AssertThresholdRoute(Reload(reopened, setup), setup, heroId, pass, option, takeLetter: false);
    }

    private static CampaignSetup Setup(ContentDatabase content) => CampaignSetup.BorderWar(content, 711,
        ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));

    private static ContentId Threshold(string kind, string suffix) => ContentId.Parse($"core:{kind}/zz_baeksu_threshold_{suffix}");

    private static void AssertThresholdRoute(CampaignWorld world, CampaignSetup setup, int heroId, int pass, int option, bool takeLetter)
    {
        string route = option == 0 ? "private" : "public";
        string other = option == 0 ? "public" : "private";
        ContentId notice = Threshold("saga", $"02_{route}_notice");
        ContentId late = Threshold("saga", $"03_{route}_late");
        ContentId ending = Threshold("saga", $"04_{route}_return");
        ContentId otherEnding = Threshold("saga", $"04_{other}_return");
        ContentId letter = Threshold("quest", $"{route}_letter");
        int evidence = world.LoreIndex(Threshold("lore", $"{route}_answer"));

        AdvanceToDay(world, world.Day + 2);
        int noticeEntry = Entry(world, heroId, notice);
        Assert.True(noticeEntry >= 0);
        int noticeDay = world.SagaLog[noticeEntry].Day;
        Assert.Equal(-1, Entry(world, heroId, Threshold("saga", $"02_{other}_notice")));
        Assert.False(world.KnowsLore(evidence, -1, heroId));
        Mission mission = Assert.Single(world.Missions, mission => mission.Quest == letter);
        int destination = world.RegionIndexOf(ContentId.Parse(option == 0 ? "core:region/baramjae" : "core:region/taegyeong"));
        Assert.Equal(destination, mission.Region);
        Assert.Equal(heroId, mission.OfferedTo);
        if (takeLetter)
        {
            world.Advance(new SimCommand[] { new TakeMissionCommand
            {
                Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(heroId), Sequence = 4, MissionId = mission.Id, CharacterId = heroId,
            } });
            Assert.Equal(MissionState.Taken, mission.State);
        }

        Character person = world.CharacterById(heroId)!;
        person.Silver = 300;
        RideTo(world, person, destination);
        if (takeLetter)
        {
            AdvanceToDay(world, world.Day + 1);
            Assert.Equal(MissionState.Done, mission.State);
        }
        else
        {
            AdvanceToDay(world, noticeDay + 46);
            Assert.Equal(-1, Entry(world, heroId, late));
            Assert.False(world.KnowsLore(evidence, -1, heroId));
            AdvanceToDay(world, noticeDay + 49);
        }

        Assert.Equal(!takeLetter, Entry(world, heroId, late) >= 0);
        Assert.True(world.KnowsLore(evidence, -1, heroId));
        Assert.Equal(-1, Entry(world, heroId, ending));
        world = Reload(world, setup);
        person = world.CharacterById(heroId)!;
        RideTo(world, person, pass);
        AdvanceToDay(world, Math.Max(world.Day + 2, noticeDay + 20));
        Assert.True(Entry(world, heroId, ending) >= 0);
        Assert.Equal(-1, Entry(world, heroId, otherEnding));
        AgeRecord age = WorldLegacy.Record(world, "baeksu-threshold", "core:scenario/border_war", heroId,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        AgeDecision decision = Assert.Single(age.Decisions, saved => saved.Beat == Threshold("saga", "01_door"));
        Assert.Equal(ending, decision.EchoBeat);
        Assert.NotNull(decision.Echo);
        if (takeLetter)
        {
            AssertDeparture(Reload(world, setup), setup, heroId, pass, option);
            if (option == 1)
            {
                AssertDeparture(Reload(world, setup), setup, heroId, pass, 2);
            }
        }
    }


    private static void PlayTheWalk(CampaignWorld world, CampaignSetup setup, int id, int earlierAnswer, int departureDay)
    {
        ContentId path = Walk("02_two_paths");
        int dolgol = RegionIndex("dolgol");
        int baramjae = RegionIndex("baramjae");
        int huinmoe = RegionIndex("huinmoe");
        int pass = RegionIndex("baeksugwan");
        Character hero = world.CharacterById(id)!;
        Assert.Equal(-1, Entry(world, id, path));
        RideTo(world, hero, dolgol);
        int invitationDay = Math.Max(world.Day + 1, departureDay + 24);
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, invitationDay * CampaignWorld.TicksPerDay - 1);
        AdvanceToDay(world, invitationDay + 1);
        int invitation = Entry(world, id, path);
        Assert.True(invitation >= 0);

        string[] memories = ["01_company", "01_guarantor", "01_latch"];
        Assert.Single(memories, memory => Entry(world, id, Walk(memory)) >= 0);
        Assert.True(Entry(world, id, Walk(memories[earlierAnswer])) >= 0);
        int route = earlierAnswer == 1 ? 1 : 0;
        int destination = route == 0 ? baramjae : huinmoe;
        string suffix = route == 0 ? "falls" : "pool";
        ContentId arrival = Walk("03_" + suffix);
        ContentId sight = Walk("04_" + suffix);
        Choose(world, invitation, route);
        var travel = new SagaVisit(invitation, destination, world.SagaLog[invitation].Day + 1, FromRegion: dolgol);
        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        Assert.Contains(travel, world.PromisedSagaVisits(id));
        AdvanceToDay(world, travel.EarliestDay);
        if (earlierAnswer == 0)
        {
            CampaignWorld wrongRoad = Reload(world, setup);
            Character traveler = wrongRoad.CharacterById(id)!;
            RideTo(wrongRoad, traveler, huinmoe);
            RideTo(wrongRoad, traveler, baramjae);
            AdvanceToDay(wrongRoad, wrongRoad.Day + 1);
            Assert.Equal(-1, Entry(wrongRoad, id, arrival));
            Assert.Contains(travel, wrongRoad.PromisedSagaVisits(id));
        }

        RideTo(world, hero, destination);
        AdvanceToDay(world, world.Day + 1);
        int guide = Entry(world, id, arrival);
        Assert.True(guide >= 0);
        Assert.Equal(-1, Entry(world, id, sight));
        Assert.DoesNotContain(travel, world.PromisedSagaVisits(id));
        SagaVisit place = Assert.Single(world.PromisedSagaVisits(id), visit => visit.SourceEntry == guide);
        Assert.True(place.Site >= 0);
        ContentId landmark = ContentId.Parse("core:landmark/" + (route == 0 ? "sky_ladder_falls" : "sky_pool"));
        Assert.Equal(landmark, world.LandmarkOf(world.Sites[place.Site])!.Id);
        Assert.Equal(SiteKnowledge.Found, world.ExplorerOf(id)!.Sites[place.Site]);
        int deadline = world.Day + 2;
        while (!world.CanVisitSagaLandmark(id, place) && world.Day < deadline)
        {
            if (world.EncounterOf(id) is { } encounter)
            {
                var replies = world.SceneOf(encounter).Options;
                int reply = Enumerable.Range(0, replies.Count)
                    .FirstOrDefault(i => world.AnswerObstacle(hero, replies[i]) is null, -1);
                if (reply >= 0)
                {
                    world.Advance(new SimCommand[] { new AnswerEncounterCommand
                    {
                        Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 0, Option = reply
                    } });
                    continue;
                }
            }
            world.Advance(Array.Empty<SimCommand>());
        }
        Assert.True(world.CanVisitSagaLandmark(id, place), world.ExploreObstacle(hero, place.Site));
        world.Advance(new SimCommand[] { new ExploreSiteCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 0, Site = place.Site, Press = true
        } });
        Assert.Equal(SiteKnowledge.Visited, world.ExplorerOf(id)!.Sites[place.Site]);
        AdvanceToDay(world, world.Day + 1);
        int sightSeen = Entry(world, id, sight);
        Assert.True(sightSeen >= 0);
        Assert.DoesNotContain(place, world.PromisedSagaVisits(id));
        Assert.Contains(new SagaVisit(sightSeen, dolgol, world.SagaLog[sightSeen].Day), world.PromisedSagaVisits(id));

        RideTo(world, hero, dolgol);
        AdvanceToDay(world, world.Day + 1);
        ContentId supper = Walk("05_return");
        int decision = Entry(world, id, supper);
        Assert.True(decision >= 0);
        int answer = earlierAnswer == 0 ? 0 : 1;
        world.Advance(new SimCommand[] { new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 0, CharacterId = id, Needs = true
        } });
        DailyRecord pack = Assert.IsType<DailyRecord>(world.DailyOf(id));
        pack.Rations = 1;
        SagaEntry offer = world.SagaLog[decision];
        Assert.Equal("packedRations", world.SagaChoiceObstacle(offer, world.SagaBeats[offer.Beat].Options[0]));
        pack.Rations = 3;
        Choose(world, decision, answer);
        Assert.Equal(answer == 0 ? 1 : 3, pack.Rations);

        int endRegion = answer == 0 ? dolgol : pass;
        var reunion = new SagaVisit(decision, endRegion, offer.Day + (answer == 0 ? 13 : 15));
        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        Assert.Contains(reunion, world.PromisedSagaVisits(id));
        ContentId ending = Walk(answer == 0 ? "06_dry_bench" : "06_evening");
        AdvanceToDay(world, reunion.EarliestDay - 1);
        Assert.Equal(-1, Entry(world, id, ending));
        RideTo(world, hero, endRegion);
        AdvanceToDay(world, Math.Max(world.Day, reunion.EarliestDay) + 1);
        Assert.True(Entry(world, id, ending) >= 0);
        Assert.DoesNotContain(reunion, world.PromisedSagaVisits(id));
        AgeRecord age = WorldLegacy.Record(world, "yeonseo-walk", "core:scenario/border_war", id, AgeEnding.LaidDown,
            new PlainLegacyNames(Content.Value));
        Assert.Equal(arrival, Assert.Single(age.Decisions, item => item.Beat == path).EchoBeat);
        Assert.Equal(ending, Assert.Single(age.Decisions, item => item.Beat == supper).EchoBeat);

        int RegionIndex(string suffix) => world.RegionIndexOf(ContentId.Parse("core:region/" + suffix));
        void Choose(CampaignWorld campaign, int entry, int option)
        {
            campaign.Advance(new SimCommand[] { new ChooseSagaCommand
            {
                Tick = campaign.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 0, Entry = entry, Option = option
            } });
            Assert.Equal(option, campaign.SagaChosen(entry));
        }
    }

    private static ContentId Walk(string suffix) => ContentId.Parse("core:saga/zz_yeonseo_walk_" + suffix);

    private static ContentId Departure(string suffix) => ContentId.Parse("core:saga/zz_baeksu_departure_" + suffix);

    private static void AssertDeparture(CampaignWorld world, CampaignSetup setup, int id, int pass, int answer)
    {
        int dolgol = world.RegionIndexOf(ContentId.Parse("core:region/dolgol"));
        int cheongha = world.RegionIndexOf(ContentId.Parse("core:region/cheonghahyeon"));
        int player = CampaignWorld.HeroPlayerId(id);
        AdvanceToDay(world, world.Day + 2);
        ContentId opening = Departure("01_latch");
        int question = Entry(world, id, opening);
        Assert.True(question >= 0);
        SagaEntry entry = world.SagaLog[question];
        Character hero = world.CharacterById(id)!;
        Assert.Equal(world.Regions[pass].Owner, entry.Court);
        var keeper = world.Factions[entry.Court];
        var options = world.SagaBeats[entry.Beat].Options;
        hero.Silver = 17;
        keeper.Silver = 23;
        Assert.Equal("personalSilver", world.SagaChoiceObstacle(entry, options[0]));
        Assert.Equal("silver", world.SagaChoiceObstacle(entry, options[1]));
        Assert.Null(world.SagaChoiceObstacle(entry, options[2]));
        hero.Silver = 80;
        keeper.Silver = 80;
        world.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 6, Entry = question, Option = answer } });
        Assert.Equal(answer, world.SagaChosen(question));
        Assert.Equal(answer == 0 ? 62 : 80, hero.Silver);
        Assert.Equal(answer == 1 ? 56 : 80, keeper.Silver);
        int destination = answer == 0 ? dolgol : answer == 1 ? cheongha : pass;
        int earliest = entry.Day + (answer == 0 ? 5 : answer == 1 ? 7 : 10);
        var visit = new SagaVisit(question, destination, earliest, FromRegion: answer < 2 ? pass : -1);
        Assert.Contains(visit, world.PromisedSagaVisits(id));

        ContentId[] endings = [Departure("02_same_road"), Departure("02_keepers_roll"), Departure("02_empty_hook")];
        if (answer < 2)
        {
            CampaignWorld early = Reload(world, setup);
            RideTo(early, early.CharacterById(id)!, destination);
            AdvanceToDay(early, Math.Max(early.Day + 2, earliest + 1));
            Assert.Equal(-1, Entry(early, id, endings[answer]));
            Assert.Contains(visit, early.PromisedSagaVisits(id));
        }
        world = Reload(world, setup);
        AdvanceToDay(world, earliest);
        Assert.Equal(-1, Entry(world, id, endings[answer]));
        RideTo(world, world.CharacterById(id)!, destination);
        AdvanceToDay(world, world.Day + 2);
        foreach (ContentId result in endings)
        {
            Assert.Equal(result == endings[answer], Entry(world, id, result) >= 0);
        }
        Assert.DoesNotContain(visit, world.PromisedSagaVisits(id));
        PlayTheWalk(Reload(world, setup), setup, id, answer, entry.Day);

        AgeRecord age = WorldLegacy.Record(world, "baeksu-departure", "core:scenario/border_war", id,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        Assert.Equal(endings[answer], Assert.Single(age.Decisions, decision => decision.Beat == opening).EchoBeat);
        var legacy = new WorldLegacy(new[] { age });
        CampaignSetup inherited = setup.WithLegacy(WorldLegacy.FromBytes(legacy.ToBytes()));
        CampaignWorld next = CampaignWorld.Create(inherited);
        AgeSite[] shelters = next.AgeSites.Where(site => site.Kind == AgeSiteKind.Memorial && site.Outcome == endings[0]).ToArray();
        ContentId watch = ContentId.Parse("core:festival/zz_baeksu_departure_watch");
        int festival = Enumerable.Range(0, next.FestivalDefs.Count).Single(index => next.FestivalDefs[index].Id == watch);
        Assert.Equal(answer == 1, next.LocalObservancesAt(pass).Any(item => item.Festival.Id == watch));

        Character successor = next.CharacterById(id)!;
        successor.Region = answer == 0 ? dolgol : pass;
        next.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = next.Tick, PlayerId = player, Sequence = 0, CharacterId = id } });
        if (answer == 0)
        {
            AgeSite shelter = Assert.Single(shelters);
            Assert.Equal(dolgol, next.Sites[shelter.Site].Region);
            Assert.Equal(-1, Entry(next, id, Departure("03_knot")));
            VisitSite(next, shelter.Site);
            AdvanceToDay(next, next.Day + 1);
            Assert.True(Entry(next, id, Departure("03_knot")) >= 0);
        }
        else
        {
            Assert.Empty(shelters);
            if (answer == 2)
            {
                return;
            }

            AgeSite marker = Assert.Single(next.AgeSites, site => site.Kind == AgeSiteKind.Inscription
                && next.InscribedDecisions(site).Any(item => item.Decision.Beat == opening));
            VisitSite(next, marker.Site);
            AdvanceToDay(next, next.Day + 1);
            int notice = Entry(next, id, Departure("03_winter_notice"));
            Assert.True(notice >= 0);
            SagaVisit ceremony = Assert.Single(next.PromisedSagaVisits(id), item => item.Festival == festival);
            Assert.Equal(notice, ceremony.SourceEntry);
            Assert.Equal(pass, ceremony.Region);
            next = Reload(next, inherited);
            Assert.Equal(-1, Entry(next, id, Departure("03_winter_watch")));
            int host = next.Regions[pass].Owner;
            CampaignWorld unfunded = Reload(next, inherited);
            unfunded.Factions[host].Silver = 0;
            // Evaluate the unfunded observance before daily taxes can pay for it.
            typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(unfunded, ceremony.EarliestDay * CampaignWorld.TicksPerDay);
            const System.Reflection.BindingFlags methods = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            typeof(CampaignWorld).GetMethod("FestivalsDaily", methods)!.Invoke(unfunded, new object[] { ceremony.EarliestDay });
            typeof(CampaignWorld).GetMethod("SagaDaily", methods)!.Invoke(unfunded, null);
            Assert.Contains(unfunded.Events, e => e.Kind == CampaignEventKind.LocalObservanceMissed && e.Value == festival);
            Assert.Equal(-1, Entry(unfunded, id, Departure("03_winter_watch")));
            next.Factions[host].Silver = 1000;
            // Skip the intervening seasons and evaluate the actual observance tick.
            typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(next, (ceremony.EarliestDay + 1) * CampaignWorld.TicksPerDay - 1);
            next.Advance(Array.Empty<SimCommand>());
            Assert.Contains(next.Events, e => e.Kind == CampaignEventKind.FestivalKept && e.Value == festival && e.Amount == 12);
            Assert.True(Entry(next, id, Departure("03_winter_watch")) >= 0);
        }

        void VisitSite(CampaignWorld current, int site)
        {
            Assert.Null(current.ExploreObstacle(current.CharacterById(id)!, site));
            current.Advance(new SimCommand[] { new ExploreSiteCommand
            {
                Tick = current.Tick, PlayerId = player, Sequence = 1, Site = site, Press = true
            } });
            Assert.Equal(SiteKnowledge.Visited, current.ExplorerOf(id)!.Sites[site]);
        }
    }

    private static void AssertNextAge(CampaignSetup setup, WorldLegacy carried, AgeDecision recorded,
        int heroId, int pass, int neighbour, int oldOption, int newOption)
    {
        int player = CampaignWorld.HeroPlayerId(heroId);
        ContentId named = ContentId.Parse("core:saga/zz_baeksu_precedent_named_01");
        ContentId held = ContentId.Parse("core:saga/zz_baeksu_precedent_held_01");
        ContentId opener = oldOption == 0 ? named : held;
        ContentId otherOpener = oldOption == 0 ? held : named;
        string strand = oldOption == 0 ? "named" : "held";
        ContentId consequence = ContentId.Parse($"core:saga/zz_baeksu_precedent_{strand}_02_{newOption}");
        ContentId otherConsequence = ContentId.Parse($"core:saga/zz_baeksu_precedent_{strand}_02_{1 - newOption}");

        CampaignWorld next = CampaignWorld.Create(setup.WithLegacy(carried));
        AgeSite marker = Assert.Single(next.AgeSites, site => site.Kind == AgeSiteKind.Inscription && next.Sites[site.Site].Region == pass);
        AgeRecord inscribed = next.AgeOf(marker.Age)!;
        Assert.Equal(recorded.Region, inscribed.Decisions[marker.Entry].Region);
        Assert.Contains(recorded, inscribed.Decisions);
        Site stone = next.Sites[marker.Site];
        Assert.Equal(CampaignWorld.AgeInscriptionKind, next.KindOf(stone).Id);
        Assert.Equal(0, next.RoomsOf(stone));

        Character traveller = next.People.First(person => person.Id == heroId);
        traveller.Region = neighbour;
        next.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = next.Tick, PlayerId = player, Sequence = 0, CharacterId = heroId } });
        Explorer explorer = next.ExplorerOf(heroId)!;
        Assert.Equal(SiteKnowledge.Unknown, explorer.Sites[stone.Id]);
        next.Advance(new SimCommand[] { new TravelCommand { Tick = next.Tick, PlayerId = player, Sequence = 1, Region = pass } });
        while (traveller.TravelTo >= 0 && next.Day < 9)
        {
            next.Advance(Array.Empty<SimCommand>());
        }

        Assert.Equal(SiteKnowledge.Found, explorer.Sites[stone.Id]);
        AdvanceToDay(next, next.Day + 2);
        Assert.Equal(-1, Entry(next, heroId, opener));
        Assert.Equal(-1, Entry(next, heroId, otherOpener));

        next.Advance(new SimCommand[] { new ExploreSiteCommand { Tick = next.Tick, PlayerId = player, Sequence = 2, Site = stone.Id, Press = true } });
        Assert.Equal(SiteKnowledge.Visited, explorer.Sites[stone.Id]);
        Assert.Equal(-1, explorer.DelveSite);
        Assert.Empty(next.BooksOf(heroId));

        CampaignWorld resumed = Reload(next, setup);
        Assert.Equal(next.AgeSites, resumed.AgeSites);
        Assert.Equal(SiteKnowledge.Visited, resumed.ExplorerOf(heroId)!.Sites[stone.Id]);
        Assert.Contains(recorded, resumed.AgeOf(marker.Age)!.Decisions);
        AdvanceToDay(resumed, resumed.Day + 2);
        int entry = Entry(resumed, heroId, opener);
        Assert.True(entry >= 0);
        Assert.Equal(-1, Entry(resumed, heroId, otherOpener));
        Assert.True(resumed.SagaWaits(entry));
        resumed.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = resumed.Tick, PlayerId = player, Sequence = 3, Entry = entry, Option = newOption } });
        Assert.Equal(newOption, resumed.SagaChosen(entry));

        int delay = oldOption == 0 ? 24 : 29;
        int hearingDay = resumed.SagaLog[entry].Day;
        AdvanceToDay(resumed, hearingDay + delay - 1);
        Assert.Equal(-1, Entry(resumed, heroId, consequence));
        resumed = Reload(resumed, setup);
        AdvanceToDay(resumed, hearingDay + delay + 2);
        Assert.True(Entry(resumed, heroId, consequence) >= 0);
        Assert.Equal(-1, Entry(resumed, heroId, otherConsequence));
        Assert.Equal(-1, Entry(resumed, heroId, otherOpener));

        AgeRecord later = WorldLegacy.Record(resumed, "next-baeksu", "core:scenario/border_war", heroId,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        AgeDecision decision = Assert.Single(later.Decisions, decision => decision.Beat == opener);
        Assert.Equal(consequence, decision.EchoBeat);
        Assert.Equal(resumed.SagaBeats[resumed.BeatIndex(consequence)].AnnalsEcho!.Text, decision.Echo);
    }

    private static int Entry(CampaignWorld world, int hero, ContentId id)
    {
        int beat = world.BeatIndex(id);
        return Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(index =>
            world.SagaLog[index].Beat == beat && world.SagaLog[index].Hero == hero, -1);
    }

    private static void AdvanceToDay(CampaignWorld world, int day)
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
        restored.Load(new SimReader(writer.WrittenMemory));
        return restored;
    }
}
