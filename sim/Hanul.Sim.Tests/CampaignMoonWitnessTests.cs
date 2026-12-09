using System.Reflection;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;
using static Hanul.Sim.Tests.CampaignTestTravel;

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

        // Play the opening funeral choice, then stage the design hearing and finished work.
        ContentId funeral = Bells("01_funeral");
        int funeralOption = option == 0 ? 0 : 1;
        hero.Region = pass;
        Morning(world, 3);
        Invoke(world, "SagaDaily");
        int funeralEntry = Entry(world, id, funeral);
        Assert.True(funeralEntry >= 0);
        Answer(world, id, funeralEntry, funeralOption);
        Assert.Equal(-1, Entry(world, id, Moon("03_public_names_reused")));
        Assert.Equal(-1, Entry(world, id, Moon("03_sealed_names_reused")));
        hero.Region = seat;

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
        if (option == 0)
        {
            CampaignWorld uncommissioned = Reload(world, setup);
            Character visitor = uncommissioned.CharacterById(id)!;
            visitor.Region = pass;
            Fire(uncommissioned, ContentId.Parse("core:saga/zz_baeksu_departure_02_same_road"), sponsor, visitor);
            Invoke(uncommissioned, "SagaDaily");
            Assert.Equal(-1, Entry(uncommissioned, id, Sky("01_request")));
        }
        world.Factions[sponsor].Silver = 200;
        int watchOption = design == "central" ? 5 : 7;
        Answer(world, id, commission, watchOption);
        Assert.Equal(watchOption, world.SagaChosen(commission));
        AssertSkyInquiry(Reload(world, setup), setup, id, seat, pass, river, option);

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
        AssertFamiliesCanAnswerInTheirOwnNames(Reload(world, setup), setup, id, question, victory, pass, river, funeralOption);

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


    private static void AssertFamiliesCanAnswerInTheirOwnNames(CampaignWorld world, CampaignSetup setup, int id,
        int question, int victory, int pass, int river, int funeralOption)
    {
        int selected = 3 + funeralOption;
        ContentId invitation = Moon(funeralOption == 0 ? "03_public_names_reused" : "03_sealed_names_reused");
        int evidence = Entry(world, id, invitation);
        Assert.True(evidence >= 0);
        Assert.Equal(-1, Entry(world, id, Moon(funeralOption == 0 ? "03_sealed_names_reused" : "03_public_names_reused")));
        SagaEntry hearing = world.SagaLog[question];
        var options = world.SagaBeats[hearing.Beat].Options;
        Assert.True(world.SagaChoiceKnown(hearing, options[selected]));
        Assert.False(world.SagaChoiceKnown(hearing, options[funeralOption == 0 ? 4 : 3]));
        Assert.Equal("evidence", world.SagaChoiceObstacle(hearing, options[funeralOption == 0 ? 4 : 3]));
        Character hero = world.CharacterById(id)!;
        world.Factions[hearing.Court].Silver = funeralOption == 0 ? 23 : 17;
        hero.Silver = 100;
        Assert.Equal("silver", world.SagaChoiceObstacle(hearing, options[selected]));
        world.Factions[hearing.Court].Silver = 200;
        if (funeralOption == 1)
        {
            hero.Silver = 15;
            Assert.Equal("personalSilver", world.SagaChoiceObstacle(hearing, options[selected]));
            hero.Silver = 100;
        }

        world.RealmOf(pass).Order = 50;
        Answer(world, id, question, selected);
        Assert.Equal(selected, world.SagaChosen(question));
        Assert.Equal(funeralOption == 0 ? 176 : 182, world.Factions[hearing.Court].Silver);
        Assert.Equal(funeralOption == 0 ? 100 : 84, hero.Silver);
        Assert.Equal(funeralOption == 0 ? 55 : 50, world.RealmOf(pass).Order);

        int destination = funeralOption == 0 ? pass : river;
        ContentId outcome = Moon(funeralOption == 0 ? "10_amended_roll" : "10_wages_witnessed");
        var visit = new SagaVisit(question, destination, hearing.Day + (funeralOption == 0 ? 18 : 21));
        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        Assert.Contains(visit, world.PromisedSagaVisits(id));
        Morning(world, visit.EarliestDay - 1);
        Invoke(world, "SagaDaily");
        Assert.Equal(-1, Entry(world, id, outcome));
        if (destination != pass)
        {
            Morning(world, visit.EarliestDay);
            Invoke(world, "SagaDaily");
            Assert.Equal(-1, Entry(world, id, outcome));
            RideTo(world, hero, destination);
        }
        else
        {
            Morning(world, visit.EarliestDay);
        }
        Invoke(world, "SagaDaily");
        Assert.True(Entry(world, id, outcome) >= 0);
        Assert.DoesNotContain(visit, world.PromisedSagaVisits(id));
        Assert.Equal(victory, world.VictoryDay);

        var annals = new WorldLegacy();
        Assert.Equal(AgeArchiveChange.Recorded, annals.RecordConclusion(world, "moon-families", Scenario, id,
            AgeEnding.Heavenspire, new PlainLegacyNames(Content.Value)));
        Assert.Equal(outcome, Assert.Single(annals.Ages[0].Decisions, item => item.Beat == Hearing).EchoBeat);
        CampaignSetup inherited = setup.WithLegacy(WorldLegacy.FromBytes(annals.ToBytes()));
        CampaignWorld next = CampaignWorld.Create(inherited);
        AgeSite stone = Assert.Single(next.AgeSites, site => site.Kind == AgeSiteKind.Memorial && site.Outcome == outcome);
        Assert.Equal(destination, next.Sites[stone.Site].Region);
        Character visitor = Claim(next, destination, needs: true);
        PlayTheInheritedWorkLedger(next, inherited, visitor, stone, funeralOption);
        PlayWinterSignals(world, setup, id, pass, river, funeralOption);
    }

    private static void PlayWinterSignals(CampaignWorld world, CampaignSetup setup, int hero, int pass, int river, int funeralOption)
    {
        ContentId negotiation = Signal("01_old_bell");
        Character visitor = world.CharacterById(hero)!;
        if (funeralOption == 1)
        {
            Assert.Equal(river, visitor.Region);
            Assert.Equal(-1, Entry(world, hero, negotiation));
            RideTo(world, visitor, pass);
        }

        Invoke(world, "SagaDaily");
        int question = Entry(world, hero, negotiation);
        Assert.True(question >= 0);
        Assert.Contains(funeralOption == 0 ? "아버지의 이름은 장례에서" : "밀린 삯을 받은 인하", world.SagaNarration(question).Ko);
        Assert.Contains(funeralOption == 0 ? "father's name at the funeral" : "collecting the back wages", world.SagaNarration(question).En);
        SagaEntry hearing = world.SagaLog[question];
        int host = world.Regions[pass].Owner;
        Assert.Equal(host, hearing.Court);

        for (int choice = 0; choice < 2; choice++)
        {
            bool bell = choice == 0;
            string tradition = bell ? "bell" : "lamps";
            ContentId charter = Signal("02_" + tradition);
            ContentId observance = Signal("03_" + tradition);
            ContentId expected = SignalFestival(tradition);
            ContentId other = SignalFestival(bell ? "lamps" : "bell");
            CampaignWorld route = Reload(world, setup);
            route.Factions[host].Silver = 25;
            SagaOption spend = route.SagaBeats[hearing.Beat].Options[0];
            Assert.Equal("silver", route.SagaChoiceObstacle(hearing, spend));
            Assert.Null(route.SagaChoiceObstacle(hearing, route.SagaBeats[hearing.Beat].Options[1]));
            route.Factions[host].Silver = 100;
            route.RealmOf(pass).Order = 50;

            Answer(route, hero, question, choice);
            Assert.Equal(choice, route.SagaChosen(question));
            Assert.Equal(bell ? 74 : 100, route.Factions[host].Silver);
            Assert.Equal(bell ? 54 : 50, route.RealmOf(pass).Order);
            var appointed = new SagaVisit(question, pass, hearing.Day + (bell ? 6 : 12));
            Assert.Contains(appointed, route.PromisedSagaVisits(hero));
            route = Reload(route, setup);

            Morning(route, appointed.EarliestDay - 1);
            Invoke(route, "SagaDaily");
            Assert.Equal(-1, Entry(route, hero, charter));
            Assert.DoesNotContain(route.LocalObservancesAt(pass), occasion => occasion.Festival.Id == expected);
            Morning(route, appointed.EarliestDay);
            Invoke(route, "SagaDaily");
            int result = Entry(route, hero, charter);
            Assert.True(result >= 0);
            Assert.DoesNotContain(appointed, route.PromisedSagaVisits(hero));
            Assert.Contains(route.LocalObservancesAt(pass), occasion => occasion.Festival.Id == expected);
            Assert.DoesNotContain(route.LocalObservancesAt(pass), occasion => occasion.Festival.Id == other);

            SagaVisit winterVisit = Assert.Single(route.PromisedSagaVisits(hero), item => item.SourceEntry == result && item.Festival >= 0);
            Assert.Equal(pass, winterVisit.Region);
            Assert.True(IsWinterObservance(route, winterVisit.EarliestDay));
            Assert.Equal(expected, route.FestivalDefs[winterVisit.Festival].Id);

            Morning(route, winterVisit.EarliestDay - 1);
            Invoke(route, "SagaDaily");
            Assert.Equal(-1, Entry(route, hero, observance));

            if (bell)
            {
                CampaignWorld underfunded = Reload(route, setup);
                underfunded.Factions[host].Silver = 0;
                Morning(underfunded, winterVisit.EarliestDay);
                Invoke(underfunded, "FestivalsDaily", underfunded.Day);
                Invoke(underfunded, "SagaDaily");
                Assert.Contains(underfunded.Events, item => item.Kind == CampaignEventKind.LocalObservanceMissed
                    && item.Value == winterVisit.Festival && item.Region == pass);
                Assert.Equal(-1, Entry(underfunded, hero, observance));
            }

            Morning(route, winterVisit.EarliestDay);
            route.Factions[host].Silver = bell ? 100 : 0;
            route.RealmOf(pass).Order = 50;
            route.CharacterById(hero)!.Stress = 40;
            Invoke(route, "FestivalsDaily", route.Day);
            Invoke(route, "SagaDaily");
            Assert.True(Entry(route, hero, observance) >= 0);
            Assert.Equal(bell ? 88 : 0, route.Factions[host].Silver);
            Assert.Equal(bell ? 54 : 51, route.RealmOf(pass).Order);
            Assert.Equal(bell ? 36 : 34, route.CharacterById(hero)!.Stress);
            Assert.DoesNotContain(route.PromisedSagaVisits(hero), item => item.Festival == winterVisit.Festival);

            int destination = bell ? river : Region(route, "dolgol");
            CampaignWorld unmarked = Reload(world, setup);
            VerifySignaledRoad(Reload(route, setup), unmarked, setup, hero, pass, destination, bell ? charter : observance, bell);

            var annals = new WorldLegacy();
            Assert.Equal(AgeArchiveChange.Recorded, annals.RecordConclusion(route, "winter-signals", Scenario, hero,
                AgeEnding.Heavenspire, new PlainLegacyNames(Content.Value)));
            Assert.Equal(charter, Assert.Single(annals.Ages[0].Decisions, item => item.Beat == negotiation).EchoBeat);
            CampaignWorld successor = CampaignWorld.Create(setup.WithLegacy(WorldLegacy.FromBytes(annals.ToBytes())));
            Assert.Contains(successor.LocalObservancesAt(pass), occasion => occasion.Festival.Id == expected);
            Assert.DoesNotContain(successor.LocalObservancesAt(pass), occasion => occasion.Festival.Id == other);
            Character next = Claim(successor, pass, needs: true);
            successor.DailyOf(next.Id)!.Rations = 0;
            int nextHost = successor.Regions[pass].Owner;
            successor.Factions[nextHost].Silver = bell ? 100 : 0;
            Morning(successor, Enumerable.Range(0, successor.DaysPerYear + 1).First(day => IsWinterObservance(successor, day)));
            Invoke(successor, "FestivalsDaily", successor.Day);
            Assert.Equal(bell ? 2 : 1, successor.DailyOf(next.Id)!.Rations);
            if (bell)
            {
                Morning(successor, NextFreeze(successor, successor.Day + 1));
            }
            RoadDepartureQuote inheritedRoad = Assert.IsType<RoadDepartureQuote>(successor.QuoteRoadDeparture(next, destination));
            Assert.Equal(successor.FestivalDefs.Single(item => item.Id == expected).Names, inheritedRoad.RouteMarking);
        }

        static bool IsWinterObservance(CampaignWorld current, int day)
        {
            var (season, date) = current.SeasonOf(day);
            return season?.Id == "winter" && date == 4;
        }
    }

    private static void VerifySignaledRoad(CampaignWorld route, CampaignWorld unmarked, CampaignSetup setup,
        int id, int pass, int destination, ContentId watched, bool bell)
    {
        Character traveler = route.CharacterById(id)!;
        ContentId meeting = Signal(bell ? "04_bell_crossing" : "04_lamps_crossing");
        int invitation = Entry(route, id, watched);
        var visit = new SagaVisit(invitation, destination, route.SagaLog[invitation].Day + 1, FromRegion: pass);
        Assert.Contains(visit, route.PromisedSagaVisits(id));
        Assert.Equal(-1, Entry(route, id, meeting));
        int player = CampaignWorld.HeroPlayerId(id);
        int winterDay = bell ? NextFreeze(route, Math.Max(route.Day, visit.EarliestDay)) : visit.EarliestDay;
        Morning(route, winterDay);
        Morning(unmarked, winterDay);
        Character comparison = unmarked.CharacterById(id)!;
        comparison.Region = pass;
        CampaignWorld wrongRoad = Reload(route, setup);
        Character rider = wrongRoad.CharacterById(id)!;
        int wrongOrigin = Region(wrongRoad, bell ? "dolgol" : "baramjae");
        rider.Region = wrongOrigin;
        RideTo(wrongRoad, rider, destination);
        Assert.Equal(wrongOrigin, wrongRoad.RecentRoadLegs(id)[0].From);
        Invoke(wrongRoad, "SagaDaily");
        Assert.Equal(-1, Entry(wrongRoad, id, meeting));

        int duration = unmarked.RideTicks(comparison, pass, destination);
        int expectedTicks = (duration * (bell ? 86 : 90) + 99) / 100;
        RoadDepartureQuote quote = Assert.IsType<RoadDepartureQuote>(route.QuoteRoadDeparture(traveler, destination));
        Assert.Equal(expectedTicks, quote.TravelTicks);
        Assert.True(quote.TravelTicks < duration);
        Assert.Equal(route.FestivalDefs.Single(item => item.Id == SignalFestival(bell ? "bell" : "lamps")).Names, quote.RouteMarking);
        Assert.Null(Assert.IsType<RoadDepartureQuote>(unmarked.QuoteRoadDeparture(comparison, destination)).RouteMarking);
        Assert.Equal((unmarked.RideTicks(comparison, destination, pass) * (bell ? 86 : 90) + 99) / 100,
            route.RideTicks(traveler, destination, pass));
        int other = Region(route, bell ? "dolgol" : "baramjae");
        Assert.Equal(unmarked.RideTicks(comparison, pass, other), route.RideTicks(traveler, pass, other));

        CampaignWorld spring = Reload(route, setup);
        CampaignWorld baseline = Reload(unmarked, setup);
        int thaw = Enumerable.Range(winterDay, route.DaysPerYear).First(day => route.SeasonOf(day).Season?.Id == "spring");
        Morning(spring, thaw);
        Morning(baseline, thaw);
        Character later = spring.CharacterById(id)!;
        Assert.Equal(baseline.RideTicks(baseline.CharacterById(id)!, pass, destination), spring.RideTicks(later, pass, destination));
        if (bell)
        {
            Assert.Equal("seasonal_crossing", spring.TravelObstacle(later, destination));
        }
        else
        {
            Assert.Null(Assert.IsType<RoadDepartureQuote>(spring.QuoteRoadDeparture(later, destination)).RouteMarking);
        }

        int departure = route.Tick;
        route.Advance(new SimCommand[] { new TravelCommand
        {
            Tick = departure, PlayerId = player, Sequence = 0, Region = destination,
        } });
        Assert.Equal(departure + quote.TravelTicks, traveler.ArriveTick);
        route = Reload(route, setup);
        traveler = route.CharacterById(id)!;
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(route, traveler.ArriveTick);
        route.Advance(Array.Empty<SimCommand>());
        Assert.Equal(destination, traveler.Region);
        Assert.Equal(pass, route.RecentRoadLegs(id)[0].From);
        Invoke(route, "SagaDaily");
        int question = Entry(route, id, meeting);
        Assert.True(question >= 0);
        Assert.DoesNotContain(visit, route.PromisedSagaVisits(id));
        SagaEntry scene = route.SagaLog[question];
        SagaOption first = route.SagaBeats[scene.Beat].Options[0];
        traveler.Silver = 9;
        route.Factions[scene.Court].Silver = 21;
        Assert.Equal(bell ? "silver" : "personalSilver", route.SagaChoiceObstacle(scene, first));
        route.Factions[scene.Court].Silver = 30;
        traveler.Silver = 20;
        int repute = route.ReputeHere(traveler);
        route.RealmOf(destination).Order = 50;
        Answer(route, id, question, 0);
        Assert.Equal(0, route.SagaChosen(question));
        Assert.Equal(bell ? 8 : 30, route.Factions[scene.Court].Silver);
        Assert.Equal(bell ? 20 : 10, traveler.Silver);
        Assert.Equal(bell ? 54 : 50, route.RealmOf(destination).Order);
        Assert.Equal(bell ? repute : repute + 6, route.ReputeHere(traveler));
    }

    private static int NextFreeze(CampaignWorld world, int firstDay) =>
        Enumerable.Range(firstDay, world.DaysPerYear).First(day => world.SeasonOf(day) is ({ Id: "winter" }, 0));

    private static ContentId Signal(string suffix) => ContentId.Parse("core:saga/zzz_years_first_signal_" + suffix);

    private static ContentId SignalFestival(string suffix) => ContentId.Parse("core:festival/zzz_years_first_signal_" + suffix);

    private static void PlayTheInheritedWorkLedger(CampaignWorld world, CampaignSetup setup, Character visitor,
        AgeSite stone, int funeralOption)
    {
        int hero = visitor.Id;
        int player = CampaignWorld.HeroPlayerId(hero);
        int dolgol = Region(world, "dolgol");
        ContentId activity = ContentId.Parse("core:activity/zz_compare_rope_wages");
        Assert.True(world.Content.TryGetActivity(activity, out ActivityDef? task));
        ContentId invitation = Ledger(funeralOption == 0 ? "01_empty_square" : "01_worn_seat");
        ContentId other = Ledger(funeralOption == 0 ? "01_worn_seat" : "01_empty_square");

        Invoke(world, "SagaDaily");
        Assert.Equal(-1, Entry(world, hero, invitation));
        Assert.DoesNotContain(world.PromisedSagaVisits(hero), visit => visit.Activity == activity);
        world.Advance(new SimCommand[] { new ExploreSiteCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 0, Site = stone.Site, Press = true
        } });
        Assert.Equal(SiteKnowledge.Visited, world.ExplorerOf(hero)!.Sites[stone.Site]);
        Invoke(world, "SagaDaily");
        int source = Entry(world, hero, invitation);
        Assert.True(source >= 0);
        Assert.Equal(-1, Entry(world, hero, other));
        var trip = new SagaVisit(source, dolgol, world.SagaLog[source].Day);

        world = Reload(world, setup);
        visitor = world.CharacterById(hero)!;
        Assert.Contains(trip, world.PromisedSagaVisits(hero));
        Assert.DoesNotContain(task!, world.ActivitiesFor(visitor));
        RideTo(world, visitor, dolgol);
        Invoke(world, "SagaDaily");
        Assert.DoesNotContain(trip, world.PromisedSagaVisits(hero));
        int bench = Entry(world, hero, Ledger("02_bench"));
        SagaVisit work = Assert.Single(world.PromisedSagaVisits(hero), visit => visit.Activity == activity);
        Assert.Equal(bench, work.SourceEntry);
        Assert.Equal(dolgol, work.Region);
        Assert.Equal(-1, Entry(world, hero, Ledger("03_wages")));
        Assert.True(world.CanPerformSagaActivity(hero, work), world.ActivityObstacle(visitor, task!));

        int started = world.Tick;
        world.Advance(new SimCommand[] { new DoActivityCommand { Tick = started, PlayerId = player, Sequence = 0, Activity = activity } });
        Assert.Equal(started + 4 * CampaignWorld.TicksPerHour, world.LifeOf(hero)!.BusyUntil);
        Assert.DoesNotContain(task!, world.ActivitiesFor(visitor));
        Assert.DoesNotContain(work, world.PromisedSagaVisits(hero));
        int hearing = Entry(world, hero, Ledger("03_wages"));
        Assert.True(hearing >= 0);
        SagaEntry offer = world.SagaLog[hearing];
        var options = world.SagaBeats[offer.Beat].Options;
        string[] endings = ["04_paid", "04_grain", "04_reply"];
        for (int chosen = 0; chosen < endings.Length; chosen++)
        {
            CampaignWorld branch = Reload(world, setup);
            branch.Factions[offer.Court].Silver = 25;
            branch.Regions[dolgol].Food = 27;
            Assert.Equal("silver", branch.SagaChoiceObstacle(offer, options[0]));
            Assert.Equal("judgmentGrain", branch.SagaChoiceObstacle(offer, options[1]));
            Assert.Null(branch.SagaChoiceObstacle(offer, options[2]));
            branch.Factions[offer.Court].Silver = 60;
            branch.Regions[dolgol].Food = 28;
            Answer(branch, hero, hearing, chosen);
            Assert.Equal(chosen, branch.SagaChosen(hearing));
            Assert.Equal(chosen == 0 ? 34 : 60, branch.Factions[offer.Court].Silver);
            Assert.Equal(chosen == 1 ? 20 : 28, branch.Regions[dolgol].Food);

            int destination = chosen == 0 ? dolgol : Region(branch, chosen == 1 ? "baramjae" : "baeksugwan");
            var visit = new SagaVisit(hearing, destination, offer.Day + (chosen == 2 ? 20 : 15));
            branch = Reload(branch, setup);
            Assert.Contains(visit, branch.PromisedSagaVisits(hero));
            ContentId outcome = Ledger(endings[chosen]);
            Morning(branch, visit.EarliestDay - 1);
            Invoke(branch, "SagaDaily");
            Assert.Equal(-1, Entry(branch, hero, outcome));
            Morning(branch, visit.EarliestDay);
            Invoke(branch, "SagaDaily");
            if (destination != dolgol)
            {
                Assert.Equal(-1, Entry(branch, hero, outcome));
                RideTo(branch, branch.CharacterById(hero)!, destination);
                Invoke(branch, "SagaDaily");
            }

            Assert.True(Entry(branch, hero, outcome) >= 0);
            Assert.Single(endings, candidate => Entry(branch, hero, Ledger(candidate)) >= 0);
            Assert.DoesNotContain(visit, branch.PromisedSagaVisits(hero));
            AgeRecord age = WorldLegacy.Record(branch, "inherited-wages", Scenario, hero, AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
            Assert.Equal(outcome, Assert.Single(age.Decisions, item => item.Beat == Ledger("03_wages")).EchoBeat);
        }
    }

    [Theory]
    [InlineData(731UL, 0, true, "봉투는 비어")]
    [InlineData(733UL, 1, false, "빈 곡식 자루")]
    [InlineData(737UL, 2, true, "기억하는 날짜")]
    public void TheThirdWorkerCanReopenHerWorkshopWithoutMarkingHerWagesPaid(
        ulong seed, int earlierChoice, bool advanceFee, string rememberedText)
    {
        CampaignSetup Setup(ContentDatabase content) => CampaignSetup.BorderWar(content, seed,
            ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));
        CampaignSetup previousSetup = Setup(BeforeLoomRepair.Value);
        CampaignSetup setup = Setup(Content.Value);
        CampaignWorld world = CampaignWorld.Create(previousSetup);
        int dolgol = Region(world, "dolgol");
        Character hero = Claim(world, dolgol);
        int heroId = hero.Id;
        int owner = world.Regions[dolgol].Owner;
        Invoke(world, "SagaDaily");
        Fire(world, Ledger("03_wages"), owner, hero);
        int wages = Entry(world, heroId, Ledger("03_wages"));
        world.Factions[owner].Silver = 100;
        world.Regions[dolgol].Food = 100;
        Answer(world, heroId, wages, earlierChoice);
        Assert.Equal(earlierChoice, world.SagaChosen(wages));

        // A save made before the workshop existed still remembers the earlier judgment.
        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        wages = Entry(world, heroId, Ledger("03_wages"));
        Assert.Equal(earlierChoice, world.SagaChosen(wages));
        int earliest = world.SagaLog[wages].Day + (earlierChoice == 2 ? 20 : 15);
        ContentId opening = Ledger("05_shuttle");
        ContentId outcome = Ledger(earlierChoice == 0 ? "04_paid" : earlierChoice == 1 ? "04_grain" : "04_reply");
        Morning(world, earliest - 1);
        Invoke(world, "SagaDaily");
        Assert.Equal(-1, Entry(world, heroId, opening));
        Morning(world, earliest);
        int destination = Region(world, earlierChoice == 0 ? "dolgol" : earlierChoice == 1 ? "baramjae" : "baeksugwan");
        if (destination != dolgol)
            RideTo(world, hero, destination);
        Invoke(world, "SagaDaily");
        int priorOutcome = Entry(world, heroId, outcome);
        Assert.True(priorOutcome >= 0);
        if (destination != dolgol)
        {
            Assert.Equal(-1, Entry(world, heroId, opening));
            Assert.Contains(new SagaVisit(priorOutcome, dolgol, world.SagaLog[priorOutcome].Day), world.PromisedSagaVisits(heroId));
            RideTo(world, hero, dolgol);
            Invoke(world, "SagaDaily");
        }

        int entry = Entry(world, heroId, opening);
        Assert.True(entry >= 0);
        SagaEntry invitation = world.SagaLog[entry];
        Assert.NotEqual(heroId, invitation.Subject);
        Character witness = Assert.IsType<Character>(world.CharacterById(invitation.Subject));
        string passage = world.SagaBeats[invitation.Beat].RememberedChoice!.Passages
            .Single(pass => pass.Option == world.SagaChosen(wages)).Text.Ko;
        Assert.Contains(rememberedText, passage);
        int regard = witness.RelationWith(heroId);
        int choice = advanceFee ? 0 : 1;
        ContentId activity = ContentId.Parse("core:activity/zz_inherited_work_ledger_repair_loom");
        ContentId ending = Ledger(advanceFee ? "06_advance" : "06_repaired");
        ContentId other = Ledger(advanceFee ? "06_repaired" : "06_advance");
        world.Factions[owner].Silver = 17;
        var options = world.SagaBeats[invitation.Beat].Options;
        Assert.Equal("silver", world.SagaChoiceObstacle(invitation, options[0]));
        Assert.Null(world.SagaChoiceObstacle(invitation, options[1]));
        world.Factions[owner].Silver = 60;
        world.RealmOf(dolgol).Order = 50;
        Answer(world, heroId, entry, choice);
        Assert.Equal(choice, world.SagaChosen(entry));
        Assert.Equal(regard + (advanceFee ? 4 : 2), witness.RelationWith(heroId));
        Assert.Equal(advanceFee ? 42 : 60, world.Factions[owner].Silver);
        Assert.Equal(advanceFee ? 54 : 50, world.RealmOf(dolgol).Order);

        world = Reload(world, setup);
        hero = world.CharacterById(heroId)!;
        SagaVisit followup = Assert.Single(world.PromisedSagaVisits(heroId), visit => visit.SourceEntry == entry);
        Assert.Equal(dolgol, followup.Region);
        Assert.Equal(advanceFee ? (ContentId?)null : activity, followup.Activity);
        if (advanceFee)
        {
            Assert.Equal(invitation.Day + 8, followup.EarliestDay);
            Assert.DoesNotContain(world.ActivitiesFor(hero), task => task.Id == activity);
            Morning(world, invitation.Day + 7);
            Invoke(world, "SagaDaily");
            Assert.Equal(-1, Entry(world, heroId, ending));
            Morning(world, invitation.Day + 8);
            Invoke(world, "SagaDaily");
        }
        else
        {
            Assert.Equal(-1, Entry(world, heroId, ending));
            Assert.True(world.CanPerformSagaActivity(heroId, followup));
            int smithing = world.SkillIndex(ContentId.Parse("core:skill/smithing"));
            int practice = world.LifeOf(heroId)?.Practice[smithing] ?? 0;
            int began = world.Tick;
            world.Advance([new DoActivityCommand
            {
                Tick = began, PlayerId = CampaignWorld.HeroPlayerId(heroId), Sequence = 0, Activity = activity,
            }]);
            Assert.Equal(practice + 2, world.LifeOf(heroId)!.Practice[smithing]);
            Assert.Equal(began + 3 * CampaignWorld.TicksPerHour, world.LifeOf(heroId)!.BusyUntil);
            Assert.DoesNotContain(world.ActivitiesFor(hero), task => task.Id == activity);
        }

        int settled = Entry(world, heroId, ending);
        Assert.True(settled >= 0);
        Assert.Equal(witness.Id, world.SagaLog[settled].Subject);
        Assert.NotNull(world.SagaBeats[world.SagaLog[settled].Beat].SubjectGreeting);
        Assert.Equal(-1, Entry(world, heroId, other));
        Assert.DoesNotContain(world.PromisedSagaVisits(heroId), visit => visit.SourceEntry == entry);
        Assert.Equal(earlierChoice, world.SagaChosen(wages));
        var annals = new WorldLegacy();
        Assert.Equal(AgeArchiveChange.Recorded, annals.RecordConclusion(world, "loom-repair", Scenario,
            heroId, AgeEnding.LaidDown, new PlainLegacyNames(Content.Value)));
        Assert.Equal(ending, Assert.Single(annals.Ages[0].Decisions, item => item.Beat == opening).EchoBeat);
        CampaignWorld later = CampaignWorld.Create(setup.WithLegacy(WorldLegacy.FromBytes(annals.ToBytes())));
        AgeSite memorial = Assert.Single(later.AgeSites, site => site.Kind == AgeSiteKind.Memorial && site.Outcome == ending);
        Assert.Equal(dolgol, later.Sites[memorial.Site].Region);
    }

    private static readonly Lazy<ContentDatabase> BeforeLoomRepair = new(() => ContentDatabase.Load(
        Directory.EnumerateFiles(Path.Combine(RepoPaths.ContentRoot, "core"), "*.json", SearchOption.AllDirectories)
            .Where(path => Path.GetFileName(path) is not ("zz_inherited_work_ledger_05_shuttle.json"
                or "zz_inherited_work_ledger_06_advance.json" or "zz_inherited_work_ledger_06_repaired.json"
                or "zz_inherited_work_ledger_repair_loom.json"))
            .Select(path => new ContentFile(Path.GetRelativePath(RepoPaths.ContentRoot, path).Replace('\\', '/'), File.ReadAllBytes(path)))));

    private static ContentId Ledger(string suffix) => ContentId.Parse("core:saga/zz_inherited_work_ledger_" + suffix);

    private static ContentId Sky(string suffix) => ContentId.Parse("core:saga/zz_moon_height_" + suffix);

    private static void AssertSkyInquiry(CampaignWorld world, CampaignSetup setup, int id, int seat, int pass, int river, int option)
    {
        Character hero = world.CharacterById(id)!;
        hero.Silver = 200;
        RideTo(world, hero, pass);
        Invoke(world, "SagaDaily");
        ContentId invitation = Sky("01_request");
        ContentId hearing = Sky("03_hearing");
        Assert.Equal(-1, Entry(world, id, invitation));

        ContentId departure = ContentId.Parse(option == 2
            ? "core:saga/zz_baeksu_departure_02_keepers_roll"
            : option == 1 ? "core:saga/zz_baeksu_departure_02_empty_hook" : "core:saga/zz_baeksu_departure_02_same_road");
        Fire(world, departure, world.Regions[pass].Owner, hero);
        Invoke(world, "SagaDaily");
        int request = Entry(world, id, invitation);
        Assert.True(request >= 0);
        SagaVisit[] visits = world.PromisedSagaVisits(id).Where(visit => visit.SourceEntry == request).ToArray();
        Assert.Equal(2, visits.Length);
        SagaVisit capitalVisit = Assert.Single(visits, visit => visit.Region == seat);
        SagaVisit fallsVisit = Assert.Single(visits, visit => visit.Region == river);
        Assert.Equal("heavenspire_pavilion", world.LandmarkOf(world.Sites[capitalVisit.Site])!.Id.Name);
        Assert.Equal("sky_ladder_falls", world.LandmarkOf(world.Sites[fallsVisit.Site])!.Id.Name);
        Assert.All(visits, visit => Assert.False(world.CanVisitSagaLandmark(id, visit)));

        if (option == 1)
        {
            Visit(fallsVisit, Sky("02_falls"));
            Visit(capitalVisit, Sky("02_pavilion"));
        }
        else
        {
            Visit(capitalVisit, Sky("02_pavilion"));
            Visit(fallsVisit, Sky("02_falls"));
        }

        world = Reload(world, setup);
        hero = world.CharacterById(id)!;
        Assert.DoesNotContain(world.PromisedSagaVisits(id), visit => visit.SourceEntry == request);
        Assert.Equal(-1, Entry(world, id, hearing));
        int proof = world.LoreIndex(ContentId.Parse("core:lore/zz_moon_height_two_reference_points"));
        Assert.False(world.KnowsLore(proof, -1, id));
        RideTo(world, hero, pass);
        Invoke(world, "SagaDaily");
        int decision = Entry(world, id, hearing);
        Assert.True(decision >= 0);
        Assert.True(world.KnowsLore(proof, -1, id));
        SagaEntry offer = world.SagaLog[decision];
        var options = world.SagaBeats[offer.Beat].Options;
        int host = world.Regions[pass].Owner;
        Assert.Equal(host, offer.Court);
        hero.Silver = 17;
        world.Factions[host].Silver = 29;
        Assert.Equal("personalSilver", world.SagaChoiceObstacle(offer, options[0]));
        Assert.Equal(option == 2, world.SagaChoiceKnown(offer, options[2]));
        if (option == 2)
        {
            Assert.Equal("silver", world.SagaChoiceObstacle(offer, options[2]));
        }
        else
        {
            Answer(world, id, decision, 2);
            Assert.True(world.SagaWaits(decision));
        }

        hero.Silver = 40;
        world.Factions[host].Silver = 50;
        world.RealmOf(pass).Order = 50;
        Answer(world, id, decision, option);
        Assert.Equal(option, world.SagaChosen(decision));
        Assert.Equal(option == 0 ? 22 : 40, hero.Silver);
        Assert.Equal(option == 2 ? 20 : 50, world.Factions[host].Silver);
        Assert.Equal(option == 2 ? 54 : 50, world.RealmOf(pass).Order);

        int days = option == 0 ? 12 : option == 1 ? 18 : 22;
        Assert.Contains(new SagaVisit(decision, pass, offer.Day + days), world.PromisedSagaVisits(id));
        world = Reload(world, setup);
        ContentId outcome = Sky(option == 0 ? "04_carved_marks" : option == 1 ? "04_two_copies" : "04_public_watch");
        Morning(world, offer.Day + days - 1);
        Invoke(world, "SagaDaily");
        Assert.Equal(-1, Entry(world, id, outcome));
        Morning(world, offer.Day + days);
        Invoke(world, "SagaDaily");
        Assert.True(Entry(world, id, outcome) >= 0);
        AgeRecord history = WorldLegacy.Record(world, "sky-observation", Scenario, id, AgeEnding.LaidDown,
            new PlainLegacyNames(Content.Value));
        Assert.Equal(outcome, Assert.Single(history.Decisions, record => record.Beat == hearing).EchoBeat);

        void Visit(SagaVisit visit, ContentId observation)
        {
            RideTo(world, hero, visit.Region);
            Invoke(world, "SagaDaily");
            Assert.Equal(-1, Entry(world, id, observation));
            Assert.DoesNotContain(world.SagaLog, item => item.Hero == id && world.SagaBeats[item.Beat].Id == hearing);
            Assert.True(world.CanVisitSagaLandmark(id, visit), world.ExploreObstacle(hero, visit.Site));
            world.Advance(new SimCommand[] { new ExploreSiteCommand
            {
                Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(id), Sequence = 0, Site = visit.Site, Press = true
            } });
            Assert.Equal(SiteKnowledge.Visited, world.ExplorerOf(id)!.Sites[visit.Site]);
            Assert.False(world.CanVisitSagaLandmark(id, visit));
            Invoke(world, "SagaDaily");
            Assert.True(Entry(world, id, observation) >= 0);
            Assert.DoesNotContain(world.PromisedSagaVisits(id), candidate => candidate.Site == visit.Site);
        }
    }

    private static void AttendSuccessorReading(CampaignWorld world, CampaignSetup setup, int pass)
    {
        var reading = Assert.Single(world.LocalObservancesAt(pass), occasion => occasion.Festival.Id == Festival);
        int index = Enumerable.Range(0, world.FestivalDefs.Count).Single(i => world.FestivalDefs[i].Id == reading.Festival.Id);
        Character keeper = Claim(world, pass, needs: true);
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
        CheckCancelledReading(Reload(world, setup), setup, pass, id, visit);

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
        Assert.Equal(-1, Entry(world, id, Moon("08_empty_bench")));
    }

    private static void CheckCancelledReading(CampaignWorld world, CampaignSetup setup, int pass, int hero, SagaVisit date)
    {
        ContentId cancellation = Moon("08_empty_bench");
        int river = Region(world, "baramjae");
        int host = world.Regions[pass].Owner;
        world.Factions[host].Silver = 0;
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, (date.EarliestDay + 1) * CampaignWorld.TicksPerDay - 2);
        Assert.Equal(-1, Entry(world, hero, cancellation));
        // Isolate the missed payment from the daily tax collection, which can fund today's reading.
        Invoke(world, "FestivalsDaily", date.EarliestDay);
        Invoke(world, "SagaDaily");
        Assert.Contains(world.Events, item => item.Kind == CampaignEventKind.LocalObservanceMissed && item.Value == date.Festival && item.Region == pass);
        Assert.DoesNotContain(world.Events, item => item.Kind == CampaignEventKind.FestivalKept && item.Value == date.Festival);
        Assert.Equal(-1, Entry(world, hero, Moon("07_open_reading")));
        int question = Entry(world, hero, cancellation);
        Assert.True(question >= 0);

        Assert.Equal("seasonal_crossing", world.TravelObstacle(world.CharacterById(hero)!, river));
        string[] endings = ["09_paid_reading", "09_field_margin", "09_unchecked"];
        for (int option = 0; option < endings.Length; option++)
        {
            CampaignWorld branch = Reload(world, setup);
            SagaEntry hearing = branch.SagaLog[question];
            var options = branch.SagaBeats[hearing.Beat].Options;
            Character traveler = branch.CharacterById(hero)!;
            traveler.Silver = 11;
            Assert.Equal("personalSilver", branch.SagaChoiceObstacle(hearing, options[0]));
            traveler.Silver = 30;
            branch.Regions[pass].Food = 24;
            Assert.Equal("judgmentGrain", branch.SagaChoiceObstacle(hearing, options[1]));
            branch.Regions[pass].Food = 25;
            branch.RealmOf(pass).Order = 50;
            traveler.Stress = 30;
            branch.DailyOf(hero)!.Rations = 0;

            Answer(branch, hero, question, option);
            Assert.Equal(option, branch.SagaChosen(question));
            Assert.Equal(option == 0 ? 18 : 30, traveler.Silver);
            Assert.Equal(option == 0 ? 1 : 0, branch.DailyOf(hero)!.Rations);
            Assert.Equal(option == 1 ? 20 : 25, branch.Regions[pass].Food);
            Assert.Equal(option == 1 ? 53 : 50, branch.RealmOf(pass).Order);
            Assert.Equal(option == 0 ? 26 : option == 2 ? 33 : 30, traveler.Stress);

            branch = Reload(branch, setup);
            int destination = option == 1 ? river : pass;
            var visit = new SagaVisit(question, destination, hearing.Day + 10);
            Assert.Contains(visit, branch.PromisedSagaVisits(hero));
            Morning(branch, visit.EarliestDay);
            Invoke(branch, "SagaDaily");
            ContentId ending = Moon(endings[option]);
            if (destination != pass)
            {
                Assert.Equal(-1, Entry(branch, hero, ending));
                CampaignTestTravel.RideTo(branch, branch.CharacterById(hero)!, destination);
                Invoke(branch, "SagaDaily");
            }
            Assert.True(Entry(branch, hero, ending) >= 0);
            Assert.DoesNotContain(visit, branch.PromisedSagaVisits(hero));
            AgeRecord record = WorldLegacy.Record(branch, "unfunded-reading", Scenario, hero, AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
            Assert.Equal(ending, Assert.Single(record.Decisions, entry => entry.Beat == cancellation).EchoBeat);
        }
    }

    private static Character Claim(CampaignWorld world, int region, bool needs = false)
    {
        Character hero = world.People.First(person => world.MayTravel(person) && person.IsAdultAt(world.Day, world.DaysPerYear));
        hero.Region = region;
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id, Needs = needs } });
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
