using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignFaithTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId Chaplain = ContentId.Parse("core:seat/chaplain");

    private static int _sequence;

    private static Simulation<CampaignWorld> Border(ulong seed = 7) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));

    private static void Days(Simulation<CampaignWorld> simulation, int days)
    {
        for (int t = 0; t < days * CampaignWorld.TicksPerDay; t++)
        {
            simulation.Step();
        }
    }

    private static void Submit(Simulation<CampaignWorld> simulation, int player, SimCommand command) =>
        simulation.Submit(command with { Tick = simulation.World.Tick, PlayerId = player, Sequence = _sequence++ });

    private static int Faith(CampaignWorld world, string name) => world.FaithIndexOf(ContentId.Parse($"core:faith/{name}"));

    [Fact]
    public void EveryCourtAndRegionStartsInTheFaithOfItsCulture()
    {
        CampaignWorld world = Border().World;
        Assert.True(world.FaithList.Count >= 20, "the world should have many faiths");
        for (int f = 0; f < world.Factions.Count; f++)
        {
            Assert.Equal(world.FaithOfCulture(world.Factions[f].Culture), world.FaithOfFaction(f));
        }

        for (int r = 0; r < world.Regions.Count; r++)
        {
            if (!world.IsSea(r))
            {
                Assert.Equal(world.FaithOfCulture(world.RegionData(r).Culture), world.FaithOfRegion(r));
            }
        }
    }

    [Fact]
    public void HowFarFaithsStandFollowsTheirFamiliesStancesAndHeresies()
    {
        CampaignWorld world = Border().World;
        Assert.Equal(2, world.HostilityOf(Faith(world, "mandate"), Faith(world, "peoples_mandate")));
        Assert.Equal(1, world.HostilityOf(Faith(world, "mandate"), Faith(world, "hanul_rites")));
        Assert.Equal(1, world.HostilityOf(Faith(world, "hanul_rites"), Faith(world, "mandate")));
        Assert.Equal(2, world.HostilityOf(Faith(world, "first_light"), Faith(world, "one_flame")));
        Assert.Equal(1, world.HostilityOf(Faith(world, "one_flame"), Faith(world, "dawnward")));
        Assert.Equal(2, world.HostilityOf(Faith(world, "mandate"), Faith(world, "first_light")));
        Assert.Equal(1, world.HostilityOf(Faith(world, "thousand_faces"), Faith(world, "first_light")));
        Assert.Equal(3, world.HostilityOf(Faith(world, "mandate"), Faith(world, "black_moon")));
        Assert.Equal(3, world.HostilityOf(Faith(world, "black_moon"), Faith(world, "old_vein")));
        Assert.Equal(0, world.HostilityOf(Faith(world, "mandate"), Faith(world, "mandate")));
    }

    [Fact]
    public void ARegionOfAnotherFaithIsRestlessAndForbearanceEasesIt()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        int seat = world.CapitalOf(0);
        int calm = world.OrderBreakdownOf(seat).Faith;
        world.ForceRegionFaith(seat, Faith(world, "black_moon"));
        int restless = world.OrderBreakdownOf(seat).Faith;
        Assert.True(restless < calm - 3, $"a hidden faith in the capital troubles it ({calm} -> {restless})");

        Assert.NotNull(world.MinisterOf(0, world.SeatIndexOf(Chaplain)));
        Submit(simulation, 0, new SetDutyCommand { Seat = Chaplain, Duty = "forbearance", Tick = 0, PlayerId = 0, Sequence = 0 });
        simulation.Step();
        Assert.True(world.RealmStatOf(0, RealmStat.Tolerance) > 0, "preaching forbearance makes the court tolerant");
        Assert.True(world.OrderBreakdownOf(seat).Faith > restless, "tolerance eases the unrest of another faith");
    }

    [Fact]
    public void TheKeeperOfRitesWinsLandOfAnotherFaithOver()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        int mandate = Faith(world, "mandate");
        int held = -1;
        for (int r = 0; r < world.Regions.Count; r++)
        {
            if (world.Regions[r].Owner == 0 && r != world.CapitalOf(0))
            {
                held = r;
                world.ForceRegionFaith(r, mandate);
            }
        }

        Assert.True(held >= 0);
        int Others() => Enumerable.Range(0, world.Regions.Count).Count(r => world.Regions[r].Owner == 0 && world.FaithOfRegion(r) != world.FaithOfFaction(0));
        int before = Others();
        Submit(simulation, 0, new SetDutyCommand { Seat = Chaplain, Duty = "proselytize", Tick = 0, PlayerId = 0, Sequence = 0 });
        simulation.Step();
        Assert.True(world.ConversionPerDay(0) > 0, "the keeper of rites sends out priests");
        bool converted = false;
        for (int day = 0; day < 240 && !converted; day++)
        {
            Days(simulation, 1);
            converted = world.Events.Any(e => e.Kind == CampaignEventKind.RegionConverted && e.Faction == 0);
            world.ClearEvents();
        }

        Assert.True(converted, "a region should come over to the crown's faith");
        Assert.True(Others() < before, "fewer regions keep another faith");
    }

    [Fact]
    public void AGreatRiteCostsSilverGivesPietyAndWaitsItsTurn()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        Character ruler = world.RulerOf(0)!;
        world.Factions[0].Silver = 1000;
        int piety = world.PietyOf(ruler);
        Submit(simulation, 0, new HoldRiteCommand { Tick = 0, PlayerId = 0, Sequence = 0 });
        simulation.Step();
        Assert.Equal(1000 - CampaignWorld.RiteSilver, world.Factions[0].Silver);
        Assert.True(world.PietyOf(ruler) >= piety + CampaignWorld.RitePiety, "a great rite gives piety");

        int silver = world.Factions[0].Silver;
        Submit(simulation, 0, new HoldRiteCommand { Tick = 0, PlayerId = 0, Sequence = 0 });
        simulation.Step();
        Assert.Equal(silver, world.Factions[0].Silver);
    }

    [Fact]
    public void ARulerOnPilgrimageComesHomeWithPietyAndRenown()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.WorldWar(Content.Value, 9)));
        CampaignWorld world = simulation.World;
        int court = -1;
        int site = -1;
        for (int f = 0; f < world.Factions.Count && court < 0; f++)
        {
            if (world.RulerOf(f) is { } lord && world.FaithOfFaction(f) is int faith and >= 0
                && world.FaithList[faith].Pilgrimage != PilgrimageRule.Forbidden && world.HolySitesOf(faith).Count > 0)
            {
                court = f;
                site = world.HolySitesOf(faith)[0];
            }
        }

        Assert.True(court >= 0, "some court may go on pilgrimage");
        Character ruler = world.RulerOf(court)!;
        world.Factions[court].Silver = 500;
        int piety = world.PietyOf(ruler);
        int fame = ruler.Fame;
        int[] myths = Enumerable.Range(0, world.FaithList.Count).Select(world.CreationMythOf).Where(l => l >= 0).Distinct().ToArray();
        Assert.Equal(world.Content.FaithFamilies.Count(), myths.Length);
        int heard = myths.Count(l => world.KnowsLore(l, court));
        Assert.Null(world.PilgrimageObstacle(ruler, site, hero: false));
        Submit(simulation, court, new PilgrimageCommand { Site = world.RegionData(site).Id, Tick = 0, PlayerId = court, Sequence = 0 });
        simulation.Step();
        Assert.NotNull(world.PilgrimageOf(ruler));
        Assert.Equal("away", world.PilgrimageObstacle(ruler, site, hero: false));
        Days(simulation, CampaignWorld.PilgrimageDays + 1);
        Assert.Null(world.PilgrimageOf(ruler));
        Assert.True(world.PietyOf(ruler) >= piety + CampaignWorld.PilgrimagePiety, "the pilgrim comes home more pious");
        Assert.True(ruler.Fame >= fame + 10, "and better known");
        Assert.True(heard == myths.Length || myths.Count(l => world.KnowsLore(l, court)) > heard, $"and with another family's telling of the creation ({heard} of {myths.Length} before)");
        Assert.Equal("recent", world.PilgrimageObstacle(ruler, site, hero: false));
    }

    [Fact]
    public void AHeroMustStandAtTheHolySiteRatherThanBeOnTheRoadFromIt()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.WorldWar(Content.Value, 9)));
        CampaignWorld world = simulation.World;
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter
            && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear)
            && world.FaithOf(p) is int faith and >= 0
            && world.FaithList[faith].Pilgrimage != PilgrimageRule.Forbidden
            && world.HolySitesOf(faith).Any(s => !world.IsSea(s) && world.LinksOf(s).Any(n => !world.IsSea(n))));
        int site = world.HolySitesOf(world.FaithOf(hero)).First(s => !world.IsSea(s) && world.LinksOf(s).Any(n => !world.IsSea(n)));
        int to = world.LinksOf(site).First(n => !world.IsSea(n));
        hero.Region = site;
        hero.Silver = 1000;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        Submit(simulation, player, new ClaimHeroCommand { Tick = 0, PlayerId = player, Sequence = 0, CharacterId = hero.Id });
        simulation.Step();
        Assert.True(world.IsHero(hero.Id));
        Assert.Null(world.PilgrimageObstacle(hero, site, hero: true));

        Submit(simulation, player, new TravelCommand { Tick = 0, PlayerId = player, Sequence = 0, Region = to });
        simulation.Step();
        Assert.Equal(to, hero.TravelTo);
        Assert.Equal(site, hero.Region);
        Assert.Equal("there", world.PilgrimageObstacle(hero, site, hero: true));
        int silver = hero.Silver;
        int piety = world.PietyOf(hero);
        world.ClearEvents();

        Submit(simulation, player, new PilgrimageCommand { Tick = 0, PlayerId = player, Sequence = 0, Site = world.RegionData(site).Id });
        simulation.Step();
        Assert.Equal(silver, hero.Silver);
        Assert.Equal(piety, world.PietyOf(hero));
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.PilgrimageDone && e.CharacterA == hero.Id);

        // Cancelling the ride returns to the departure region; the rite can now take place there.
        Submit(simulation, player, new TravelCommand { Tick = 0, PlayerId = player, Sequence = 0, Region = site });
        simulation.Step();
        Assert.Equal(-1, hero.TravelTo);
        Assert.Null(world.PilgrimageObstacle(hero, site, hero: true));

        hero.HeldBy = world.People.First(person => person.IsAlive && person.Id != hero.Id).Id;
        Assert.Equal("held", world.PilgrimageObstacle(hero, site, hero: true));
        Submit(simulation, player, new PilgrimageCommand { Tick = 0, PlayerId = player, Sequence = 0, Site = world.RegionData(site).Id });
        simulation.Step();
        Assert.Equal(silver, hero.Silver);
        Assert.Equal(piety, world.PietyOf(hero));
        hero.HeldBy = -1;

        Army army = world.Armies.First(candidate => candidate.IsAlive && candidate.Node >= 0);
        int originalNode = army.Node;
        int originalFrom = army.EdgeFrom;
        int originalTo = army.EdgeTo;
        ArmyState originalState = army.State;
        hero.Army = army.Id;
        army.Node = -1;
        army.EdgeFrom = site;
        army.EdgeTo = to;
        army.State = ArmyState.Marching;
        Assert.Equal(site, world.LocationOf(hero));
        Assert.Equal("army", world.PilgrimageObstacle(hero, site, hero: true));
        army.Node = site;
        army.State = ArmyState.InBattle;
        Assert.Equal("army", world.PilgrimageObstacle(hero, site, hero: true));
        army.Node = originalNode;
        army.EdgeFrom = originalFrom;
        army.EdgeTo = originalTo;
        army.State = originalState;
        hero.Army = -1;
        Assert.Null(world.PilgrimageObstacle(hero, site, hero: true));
        silver = hero.Silver;
        piety = world.PietyOf(hero);
        int fame = hero.Fame;
        hero.Stress = 7;
        int predictedPiety = world.PilgrimagePietyOf(world.FaithOf(hero));
        Submit(simulation, player, new PilgrimageCommand { Tick = 0, PlayerId = player, Sequence = 0, Site = world.RegionData(site).Id });
        simulation.Step();
        Assert.Equal(silver - CampaignWorld.PilgrimageSilver, hero.Silver);
        Assert.Equal(piety + predictedPiety, world.PietyOf(hero));
        Assert.Equal(fame + CampaignWorld.PilgrimageFame, hero.Fame);
        Assert.Equal(0, hero.Stress);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.PilgrimageDone && e.CharacterA == hero.Id && e.Amount == predictedPiety);
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void FinishingYourRiteAmongAnotherTraditionOpensThePortersStory(bool anotherFamily, int choice)
    {
        CampaignSetup setup = CampaignSetup.FromScenario(Content.Value, ContentId.Parse("core:scenario/five_continents"), 211);
        CampaignWorld world = CampaignWorld.Create(setup);
        int sharedShrine = world.RegionIndexOf(ContentId.Parse(choice == 0 ? "core:region/kasumino" : "core:region/maenaru"));
        var pilgrimage = (from person in world.People
                          where person.IsAlive && person.Post == CharacterPost.Drifter && person.IsAdultAt(world.Day, world.DaysPerYear)
                          let faith = world.FaithOf(person)
                          where faith >= 0 && !world.FaithList[faith].Secret && world.FaithList[faith].Pilgrimage != PilgrimageRule.Forbidden
                          from site in world.PilgrimageSitesOf(faith)
                          let local = world.FaithOfRegion(site)
                          where (!anotherFamily || site == sharedShrine) && !world.IsSea(site)
                             && world.LinksOf(site).Any(r => !world.IsSea(r))
                             && local >= 0 && !world.FaithList[local].Secret
                             && (world.FaithList[faith].Family != world.FaithList[local].Family) == anotherFamily
                          select (Hero: person, Shrine: site)).First();
        Character hero = pilgrimage.Hero;
        int shrine = pilgrimage.Shrine;
        int homeFaith = world.FaithOf(hero);
        if (anotherFamily)
        {
            Assert.DoesNotContain(shrine, world.HolySitesOf(homeFaith));
            Assert.Equal("site", world.PilgrimageObstacle(hero, shrine, hero: false));
        }
        int id = hero.Id;
        int player = CampaignWorld.HeroPlayerId(id);
        int neighbour = world.LinksOf(shrine).First(region => !world.IsSea(region));
        hero.Region = neighbour;
        hero.Silver = 150;
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = id, Needs = false } });
        int hearing = world.BeatIndex(ContentId.Parse("core:saga/zz_stone_on_the_steps_01_carried"));
        PerformRite();
        Assert.DoesNotContain(world.Events, entry => entry.Kind == CampaignEventKind.PilgrimageDone && entry.CharacterA == id);
        Assert.DoesNotContain(world.SagaLog, entry => entry.Hero == id && entry.Beat == hearing);
        CampaignTestTravel.RideTo(world, hero, shrine);
        ToDay(world.Day + 2);
        Assert.DoesNotContain(world.SagaLog, entry => entry.Hero == id && entry.Beat == hearing);

        int silver = hero.Silver;
        int faithBefore = world.FaithOf(hero);
        PerformRite();
        Assert.Contains(world.Events, entry => entry.Kind == CampaignEventKind.PilgrimageDone && entry.CharacterA == id);
        Assert.Equal(silver - CampaignWorld.PilgrimageSilver, hero.Silver);
        Assert.Equal(faithBefore, world.FaithOf(hero));
        if (!anotherFamily)
        {
            Assert.DoesNotContain(world.SagaLog, entry => entry.Hero == id && entry.Beat == hearing);
            return;
        }

        PerformRite();
        SagaEntry scene = Assert.Single(world.SagaLog, entry => entry.Hero == id && entry.Beat == hearing);
        Assert.Equal(shrine, scene.Region);
        int index = Enumerable.Range(0, world.SagaLog.Count).Single(i => world.SagaLog[i] == scene);
        ReloadScene();
        Assert.True(world.SagaWaits(index));
        SagaOption written = world.SagaBeats[world.SagaLog[index].Beat].Options[0];
        hero.Silver = 13;
        Assert.Equal("personalSilver", world.SagaChoiceObstacle(world.SagaLog[index], written));
        hero.Silver = 30;
        world.Advance(new SimCommand[] { new ChooseSagaCommand { Tick = world.Tick, PlayerId = player, Sequence = 2, Entry = index, Option = choice } });
        Assert.Equal(choice, world.SagaChosen(index));
        Assert.Equal(choice == 0 ? 16 : 30, hero.Silver);
        ReloadScene();
        SagaVisit visit = Assert.Single(world.PromisedSagaVisits(id), item => item.SourceEntry == index);
        Assert.Equal(new SagaVisit(index, shrine, scene.Day + (choice == 0 ? 12 : 9)), visit);

        int signed = world.BeatIndex(ContentId.Parse("core:saga/zz_stone_on_the_steps_02_two_lines"));
        int stone = world.BeatIndex(ContentId.Parse("core:saga/zz_stone_on_the_steps_02_chapel_step"));
        CampaignTestTravel.RideTo(world, hero, neighbour);
        ToDay(visit.EarliestDay + 1);
        Assert.DoesNotContain(world.SagaLog, entry => entry.Hero == id && (entry.Beat == signed || entry.Beat == stone));
        Assert.Contains(visit, world.PromisedSagaVisits(id));
        CampaignTestTravel.RideTo(world, hero, shrine);
        ToDay(world.Day + 2);
        Assert.Single(world.SagaLog, entry => entry.Hero == id && entry.Beat == (choice == 0 ? signed : stone));
        Assert.DoesNotContain(world.SagaLog, entry => entry.Hero == id && entry.Beat == (choice == 0 ? stone : signed));
        Assert.DoesNotContain(visit, world.PromisedSagaVisits(id));
        int record = world.LoreIndex(ContentId.Parse("core:lore/zz_stone_on_the_steps_two_lines"));
        Assert.Equal(choice == 0, world.KnowsLore(record, -1, id));
        AgeRecord earlier = WorldLegacy.Record(world, "shared-shrine", "core:scenario/five_continents", id,
            AgeEnding.LaidDown, new PlainLegacyNames(Content.Value));
        PlayInheritedFerryLedger(setup, earlier, shrine, id, keepPrivate: choice == 0);

        void PerformRite() => world.Advance(new SimCommand[] { new PilgrimageCommand
            { Tick = world.Tick, PlayerId = player, Sequence = 1, Site = world.RegionData(shrine).Id } });

        void ToDay(int day)
        {
            while (world.Day < day)
            {
                world.Advance(Array.Empty<SimCommand>());
            }
        }

        void ReloadScene()
        {
            var writer = new SimWriter();
            world.Save(writer);
            world = CampaignWorld.Create(setup);
            world.Load(new SimReader(writer.WrittenMemory));
            hero = world.CharacterById(id)!;
        }
    }

    private static void PlayInheritedFerryLedger(CampaignSetup setup, AgeRecord earlier, int shrine, int earlierHero, bool keepPrivate)
    {
        const string prefix = "core:saga/zz_stone_on_the_steps_inherited_";
        var legacy = WorldLegacy.FromBytes(new WorldLegacy(new[] { earlier }).ToBytes());
        CampaignWorld world = CampaignWorld.Create(setup.WithLegacy(legacy));
        Character hero = world.People.First(person => person.Id != earlierHero && person.IsAlive && person.Post == CharacterPost.Drifter
            && person.IsAdultAt(world.Day, world.DaysPerYear));
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        int harbour = world.RegionIndexOf(ContentId.Parse("core:region/iwaminato"));
        int capital = world.RegionIndexOf(ContentId.Parse("core:region/taegyeong"));
        int home = world.RegionIndexOf(ContentId.Parse("core:region/baramjae"));
        hero.Region = shrine;
        hero.Silver = 100;
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id, Needs = false } });
        int Entry(string name)
        {
            int beat = world.BeatIndex(ContentId.Parse(name));
            return Enumerable.Range(0, world.SagaLog.Count).FirstOrDefault(index => world.SagaLog[index].Beat == beat
                && world.SagaLog[index].Hero == hero.Id, -1);
        }

        void Until(Func<bool> condition, int days)
        {
            int deadline = world.Day + days;
            while (!condition() && world.Day < deadline)
            {
                world.Advance(Array.Empty<SimCommand>());
            }
            Assert.True(condition(), $"condition unmet on day {world.Day}");
        }

        void Answer(int index, int option) => world.Advance(new SimCommand[] { new ChooseSagaCommand
            { Tick = world.Tick, PlayerId = player, Sequence = 2, Entry = index, Option = option } });

        string opening = prefix + (keepPrivate ? "01_two_lines" : "01_blank");
        string otherOpening = prefix + (keepPrivate ? "01_blank" : "01_two_lines");
        Assert.Equal(-1, Entry(opening));
        AgeSite mark = Assert.Single(world.AgeSites, site => site.Kind == AgeSiteKind.Inscription && world.Sites[site.Site].Region == shrine);
        world.Advance(new SimCommand[] { new ExploreSiteCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Site = mark.Site, Press = true } });
        Until(() => Entry(opening) >= 0, 4);
        int invitation = Entry(opening);
        Assert.Equal(-1, Entry(otherOpening));
        Assert.Equal(shrine, world.SagaLog[invitation].Region);
        Assert.Contains(world.PromisedSagaVisits(hero.Id), visit => visit.SourceEntry == invitation && visit.Region == harbour);

        CampaignTestTravel.RideTo(world, hero, harbour);
        string hearing = prefix + "02_ferry";
        Until(() => Entry(hearing) >= 0, 3);
        int question = Entry(hearing);
        Assert.DoesNotContain(world.PromisedSagaVisits(hero.Id), visit => visit.SourceEntry == invitation);
        hero.Silver = 17;
        SagaEntry meeting = world.SagaLog[question];
        Assert.Equal("personalSilver", world.SagaChoiceObstacle(meeting, world.SagaBeats[meeting.Beat].Options[0]));
        hero.Silver = 30;
        Answer(question, keepPrivate ? 1 : 0);
        Assert.Equal(keepPrivate ? 1 : 0, world.SagaChosen(question));
        Assert.Equal(keepPrivate ? 30 : 12, hero.Silver);

        int lore = world.LoreIndex(ContentId.Parse("core:lore/zz_stone_on_the_steps_inherited_independent_logs"));
        ContentId courier = ContentId.Parse("core:quest/zz_stone_on_the_steps_inherited_two_harbours");
        Assert.False(world.KnowsLore(lore, -1, hero.Id));
        Assert.DoesNotContain(world.Missions, mission => mission.Quest == courier);
        string result = prefix + (keepPrivate ? "03_kept" : "03_dispatch");
        Assert.Contains(new SagaVisit(question, harbour, meeting.Day + (keepPrivate ? 8 : 10)), world.PromisedSagaVisits(hero.Id));
        Until(() => Entry(result) >= 0, 13);
        Assert.False(world.KnowsLore(lore, -1, hero.Id));
        if (keepPrivate)
        {
            Assert.DoesNotContain(world.Missions, mission => mission.Quest == courier);
            Assert.Equal(-1, Entry(prefix + "03_dispatch"));
            return;
        }

        Mission dispatch = Assert.Single(world.Missions, mission => mission.Quest == courier);
        Assert.Equal(hero.Id, dispatch.OfferedTo);
        Assert.Equal(capital, dispatch.Region);
        Assert.Equal(world.Regions[harbour].Owner, dispatch.Faction);
        world.Advance(new SimCommand[] { new TakeMissionCommand
            { Tick = world.Tick, PlayerId = player, Sequence = 3, CharacterId = hero.Id, MissionId = dispatch.Id } });
        Assert.Equal(MissionState.Taken, dispatch.State);
        CampaignTestTravel.RideTo(world, hero, home);
        const string funeral = "core:saga/zz_two_bells_01_funeral";
        Until(() => Entry(funeral) >= 0, 3);
        Answer(Entry(funeral), 1);
        Until(() => Entry("core:saga/zz_two_bells_02_sealed_names") >= 0, 22);
        Assert.False(world.KnowsLore(lore, -1, hero.Id));
        CampaignTestTravel.RideTo(world, hero, capital);
        Until(() => dispatch.State == MissionState.Done, 3);
        Assert.True(world.KnowsLore(lore, -1, hero.Id));
        const string council = "core:saga/zz_two_bells_04_restoration";
        const string joint = "core:saga/zz_two_bells_03_joint_test";
        Until(() => Entry(council) >= 0, 46);
        int restoration = Entry(council);
        Assert.InRange(Entry(joint), 0, restoration - 1);
        SagaEntry offered = world.SagaLog[restoration];
        Assert.True(world.SagaChoiceKnown(offered, world.SagaBeats[offered.Beat].Options[2]));
        hero.Silver = 100;
        Answer(restoration, 2);
        Assert.Equal(2, world.SagaChosen(restoration));
        Assert.Equal(46, hero.Silver);
    }

    [Fact]
    public void APilgrimWhoKnowsEveryCreationBringsHomeARecordOfTheBreaking()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.WorldWar(Content.Value, 9)));
        CampaignWorld world = simulation.World;
        int court = -1;
        int site = -1;
        for (int f = 0; f < world.Factions.Count && court < 0; f++)
        {
            if (world.RulerOf(f) is not null && world.FaithOfFaction(f) is int faith and >= 0
                && world.FaithList[faith].Pilgrimage != PilgrimageRule.Forbidden && world.HolySitesOf(faith).Count > 0)
            {
                court = f;
                site = world.HolySitesOf(faith)[0];
            }
        }

        Assert.True(court >= 0);
        int[] myths = Enumerable.Range(0, world.FaithList.Count).Select(world.CreationMythOf).Where(l => l >= 0).Distinct().ToArray();
        int[] records = Enumerable.Range(0, world.FaithList.Count).Select(world.BreakingRecordOf).Where(l => l >= 0).Distinct().ToArray();
        Assert.True(records.Length >= 3, "several families keep a record of the breaking");
        foreach (int myth in myths)
        {
            world.TeachLore(court, -1, myth, site);
        }

        int heard = records.Count(l => world.KnowsLore(l, court));
        world.Factions[court].Silver = 500;
        Submit(simulation, court, new PilgrimageCommand { Site = world.RegionData(site).Id, Tick = 0, PlayerId = court, Sequence = 0 });
        Days(simulation, CampaignWorld.PilgrimageDays + 2);
        Assert.True(heard == records.Length || records.Count(l => world.KnowsLore(l, court)) > heard, $"a record of the breaking ({heard} of {records.Length} before)");
    }

    [Fact]
    public void AHolyWarCostsPietyAndPressesAHolyClaim()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        int mandate = Faith(world, "mandate");
        Assert.Equal(mandate, world.FaithOfFaction(1));
        Character defender = world.RulerOf(0)!;
        int region = Enumerable.Range(0, world.Regions.Count).First(r => world.Regions[r].Owner == 0);
        world.ForceRegionFaith(region, mandate);
        Assert.Equal("kin", world.HolyWarObstacle(1, region));

        world.ForceFaith(defender, Faith(world, "first_light"));
        Character ruler = world.RulerOf(1)!;
        world.AddPiety(ruler, 1000);
        int piety = world.PietyOf(ruler);
        Assert.Null(world.HolyWarObstacle(1, region));
        Submit(simulation, 1, new HolyWarCommand { Region = world.RegionData(region).Id, Tick = 0, PlayerId = 1, Sequence = 0 });
        simulation.Step();
        Assert.True(world.PietyOf(ruler) <= piety - world.HolyWarCostOf(1) + 10, "a holy war costs piety");
        Assert.Contains(world.Claims, c => c.Kind == ClaimKind.Holy && c.Court == 1 && c.Region == region);
        Assert.Contains(world.ClaimWars, w => w.Attacker == 1 && w.Region == region);
        Assert.True(world.AtWar(1, 0));
    }

    [Fact]
    public void AColdFaithBreaksIntoHeresy()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        int mandate = Faith(world, "mandate");
        int heresy = Faith(world, "peoples_mandate");
        bool broke = false;
        for (int month = 0; month < 30 && !broke; month++)
        {
            world.ForceFervor(mandate, 0);
            Days(simulation, CampaignWorld.FaithMonth);
            broke = world.Events.Any(e => e.Kind == CampaignEventKind.HeresyOutbreak && e.Value == heresy);
            world.ClearEvents();
        }

        Assert.True(broke, "a faith with no fervour left should break");
        Assert.True(world.Adherents(heresy) > 0, "the heresy holds land");
    }

    [Fact]
    public void AnExcommunicatedRulerLosesTheClergyUntilTheyAtone()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        Character ruler = world.RulerOf(0)!;
        int clergy = world.BlocIndexOf(ContentId.Parse("core:bloc/clergy"));
        int before = world.BlocBreakdownOf(0, clergy).Faith;
        world.ForceExcommunication(ruler);
        Assert.True(world.IsExcommunicated(ruler));
        Assert.True(world.BlocBreakdownOf(0, clergy).Faith <= before - 20, "the clergy turn on an outcast crown");

        world.AddPiety(ruler, 500);
        world.Factions[0].Silver = 1000;
        int piety = world.PietyOf(ruler);
        Submit(simulation, 0, new AtoneCommand { Tick = 0, PlayerId = 0, Sequence = 0 });
        simulation.Step();
        Assert.False(world.IsExcommunicated(ruler));
        Assert.True(world.PietyOf(ruler) <= piety - CampaignWorld.AtonePiety + 10);
        Assert.Equal(1000 - CampaignWorld.AtoneSilver, world.Factions[0].Silver);
    }

    [Fact]
    public void ARulerWhoTakesUpAFaithPaysPietyAndKeepsItsTenets()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        Character ruler = world.RulerOf(0)!;
        int light = Faith(world, "first_light");
        world.AddPiety(ruler, 1000);
        int cost = world.ConversionCostOf(ruler, light);
        int piety = world.PietyOf(ruler);
        Submit(simulation, 0, new AdoptFaithCommand { Faith = ContentId.Parse("core:faith/first_light"), Tick = 0, PlayerId = 0, Sequence = 0 });
        simulation.Step();
        Assert.Equal(light, world.FaithOfFaction(0));
        Assert.True(world.PietyOf(ruler) <= piety - cost + 10, "turning to another faith costs piety");
        Assert.Contains(world.TenetsOf(light), t => t.Effects.Any(m => m.Stat == RealmStat.Walls));
        Assert.True(world.RealmStatOf(0, RealmStat.Walls) >= 1, "the new faith's sworn orders hold the walls");

        Submit(simulation, 0, new AdoptFaithCommand { Faith = ContentId.Parse("core:faith/black_moon"), Tick = 0, PlayerId = 0, Sequence = 0 });
        simulation.Step();
        Assert.Equal(light, world.FaithOfFaction(0));
    }

    [Fact]
    public void AHiddenFaithIsKeptAsASecret()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        int moon = Faith(world, "black_moon");
        Character courtier = world.People.First(p => p.IsAlive && p.Faction == 0 && p.Post is CharacterPost.Courtier or CharacterPost.General or CharacterPost.Governor);
        courtier.Loyalty = 5;
        world.ForceSecretRecruit(moon, 0);
        Assert.Contains(world.Secrets, s => s.Kind == SecretKind.HiddenFaith && world.People[s.Owner].Faction == 0 && world.FaithOf(world.People[s.Owner]) == moon);
    }

    [Theory]
    [InlineData(5UL)]
    [InlineData(42UL)]
    public void TheFaithSurvivesASnapshotAndRunsTheSameAfterIt(ulong seed)
    {
        Simulation<CampaignWorld> simulation = Border(seed);
        CampaignWorld world = simulation.World;
        var commanders = new[] { new CampaignAi(0, 0), new CampaignAi(1, 1) };
        Run(simulation, commanders, 60);
        var writer = new SimWriter();
        world.Save(writer);
        var copy = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));
        copy.World.Load(new SimReader(writer.ToArray()));
        Assert.Equal(Hash(world), Hash(copy.World));
        for (int r = 0; r < world.Regions.Count; r++)
        {
            Assert.Equal(world.FaithOfRegion(r), copy.World.FaithOfRegion(r));
        }

        foreach (Character person in world.People)
        {
            Assert.Equal(world.PietyOf(person), copy.World.PietyOf(copy.World.People[person.Id]));
        }
    }

    [Fact]
    public void AiCourtsKeepTheirRitesAndTheWorldStaysSound()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.WorldWar(Content.Value, 9)));
        CampaignWorld world = simulation.World;
        var commanders = Enumerable.Range(0, world.Factions.Count).Select(f => new CampaignAi(f, f)).ToArray();
        for (int f = 0; f < world.Factions.Count; f++)
        {
            world.Factions[f].Silver += 800;
        }

        int devotions = 0;
        for (int day = 0; day < 60; day++)
        {
            Run(simulation, commanders, 1);
            devotions += world.Events.Count(e => e.Kind is CampaignEventKind.GreatRite or CampaignEventKind.PilgrimageBegun);
            world.ClearEvents();
            if (day % 15 == 14)
            {
                WorldInvariants.Check(world, world.Day);
            }
        }

        Assert.True(devotions >= 2, $"courts should hold rites and go on pilgrimage ({devotions})");
        Assert.Contains(world.People, p => p.IsAlive && p.Post == CharacterPost.Ruler && world.PietyLevelOf(p) >= 1);
    }

    private static void Run(Simulation<CampaignWorld> simulation, CampaignAi[] commanders, int days)
    {
        CampaignWorld world = simulation.World;
        int sequence = 0;
        for (int t = 0; t < days * CampaignWorld.TicksPerDay; t++)
        {
            foreach (PendingBattle battle in world.PendingBattles.ToArray())
            {
                simulation.Submit(CampaignBattles.FightHeadless(world, battle, 12000, -1, sequence++));
            }

            foreach (CampaignAi ai in commanders)
            {
                foreach (SimCommand command in ai.Think(world))
                {
                    simulation.Submit(command);
                }
            }

            simulation.Step();
        }
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
