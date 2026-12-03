using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignTwoBellsTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    private static readonly string[] Hearings = ["public_central", "public_shared", "sealed_central", "sealed_shared"];
    private static readonly Lazy<ContentDatabase> EarlierContent = new(() =>
    {
        string pack = Path.Combine(RepoPaths.ContentRoot, "core");
        return ContentDatabase.Load(Directory.EnumerateFiles(pack, "*.json", SearchOption.AllDirectories)
            .Select(path => (Path: path, Relative: Path.GetRelativePath(RepoPaths.ContentRoot, path).Replace('\\', '/')))
            .Where(file => !file.Relative.StartsWith("core/saga/zz_two_bells_06_", StringComparison.Ordinal)
                && file.Relative is not ("core/lore/zz_two_bells_signed_waters.json" or "core/lore/zz_two_bells_divided_waters.json"))
            .Select(file => new ContentFile(file.Relative, File.ReadAllBytes(file.Path))));
    });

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
        Assert.Equal(-1, Entry(world, rebuild == 0 ? "05_shared" : "05_central", hero));

        // Resume a campaign that has both decisions but predates the four hearings.
        setup = Setup(711);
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

    private static (CampaignWorld, Character) Start(CampaignSetup setup)
    {
        CampaignWorld world = CampaignWorld.Create(setup);
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter
            && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        world.Advance(new SimCommand[] { new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id,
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

    private static void RideTo(CampaignWorld world, Character hero, int destination)
    {
        int[] previous = Enumerable.Repeat(-1, world.RegionCount).ToArray();
        var frontier = new Queue<int>();
        frontier.Enqueue(hero.Region);
        previous[hero.Region] = hero.Region;
        while (frontier.TryDequeue(out int region) && previous[destination] < 0)
        {
            foreach (int neighbour in world.LinksOf(region))
            {
                if (previous[neighbour] < 0)
                {
                    previous[neighbour] = region;
                    frontier.Enqueue(neighbour);
                }
            }
        }

        Assert.True(previous[destination] >= 0);
        var route = new Stack<int>();
        for (int region = destination; region != hero.Region; region = previous[region])
        {
            route.Push(region);
        }

        foreach (int next in route)
        {
            Assert.Null(world.TravelObstacle(hero, next));
            world.Advance(new SimCommand[] { new TravelCommand
            {
                Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, Region = next,
            }});
            AdvanceUntil(world, () => hero.Region == next && hero.TravelTo < 0, world.Day + 12);
        }
    }
}
