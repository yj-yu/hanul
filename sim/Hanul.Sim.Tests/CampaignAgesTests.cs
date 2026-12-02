using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// 천추사: a finished game recorded as an age of the annals, the annals read back from bytes, and a new world laying the
/// past over its land (ruins, barrows with relics, haunted fields) without moving anything a world without a past has.
/// </summary>
public sealed class CampaignAgesTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void AFinishedGameIsRecordedAsAnAgeWithItsCourtsAndPlayedHero()
    {
        (Simulation<CampaignWorld> simulation, Character hero) = Hero(21, legacy: null);
        CampaignWorld world = simulation.World;
        hero.Fame = 5;
        for (int day = 0; day < 20; day++)
        {
            Advance(simulation, CampaignWorld.TicksPerDay);
        }

        AgeRecord age = WorldLegacy.Record(world, "game-1", "core:scenario/border_war", hero.Id, AgeEnding.LaidDown, new PlainNames());
        Assert.Equal(world.Factions.Count, age.Realms.Count);
        Assert.Equal(world.Day, age.Days);
        Assert.True(age.People[0].Played, "the played hero comes first, whatever their fame");
        Assert.All(age.People.Skip(1), p => Assert.True(p.Fame >= WorldLegacy.RememberedFame));
        Assert.All(age.Realms, r => Assert.NotNull(r.Seat.Value));
    }

    [Fact]
    public void TheAnnalsRoundTripThroughBytesAndForgetTheOldestAge()
    {
        var legacy = new WorldLegacy();
        for (int i = 0; i < WorldLegacy.MaxAges + 2; i++)
        {
            legacy.Add(SampleAge(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 1, Hanmoe, Cheonwon)), "game-" + i));
        }

        Assert.Equal(WorldLegacy.MaxAges, legacy.Ages.Count);
        Assert.Equal(3, legacy.Ages[0].Number);
        Assert.Equal(WorldLegacy.MaxAges + 2, legacy.Ages[^1].Number);

        // The same game recorded again keeps its place and number.
        legacy.Add(SampleAge(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 1, Hanmoe, Cheonwon)), "game-5") with { Days = 999 });
        Assert.Equal(WorldLegacy.MaxAges, legacy.Ages.Count);
        Assert.Equal(999, legacy.Ages.Single(a => a.Key == "game-5").Days);

        WorldLegacy back = WorldLegacy.FromBytes(legacy.ToBytes());
        Assert.Equal(legacy.Ages.Count, back.Ages.Count);
        for (int i = 0; i < legacy.Ages.Count; i++)
        {
            AgeRecord a = legacy.Ages[i];
            AgeRecord b = back.Ages[i];
            Assert.Equal((a.Number, a.Key, a.Scenario, a.Days, a.Ending, a.Victor), (b.Number, b.Key, b.Scenario, b.Days, b.Ending, b.Victor));
            Assert.Equal(a.Realms, b.Realms);
            Assert.Equal(a.People, b.People);
            Assert.Equal(a.Relics, b.Relics);
            Assert.Equal(a.Fields, b.Fields);
        }

        Assert.Throws<InvalidDataException>(() => WorldLegacy.FromBytes(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }));
    }

    [Fact]
    public void EarnedTitlesSurviveFromMixedAnnalsIntoAnImportedCampaignSave()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 7, Hanmoe, Cheonwon);
        CampaignWorld original = CampaignWorld.Create(setup);
        var legacy = new WorldLegacy(new[] { SampleAge(original, "original") });
        byte[] previous = legacy.ToBytes();
        Assert.Equal(1, BitConverter.ToInt32(previous, sizeof(uint)));
        Assert.Equal(previous, WorldLegacy.FromBytes(previous).ToBytes());

        AgeRecord later = SampleAge(original, "with-honour");
        LocalizedText honour = new() { Ko = "천하를 걷는 자", En = "Walker of All Lands" };
        legacy.Add(later with { People = new[] { later.People[0] with { Honour = honour } } });
        byte[] bytes = legacy.ToBytes();
        Assert.Equal(2, BitConverter.ToInt32(bytes, sizeof(uint)));
        WorldLegacy loaded = WorldLegacy.FromBytes(bytes);
        Assert.Null(loaded.Ages[0].People[0].Honour);
        Assert.Equal(honour, loaded.Ages[1].People[0].Honour);
        Assert.Equal(bytes, loaded.ToBytes());

        CampaignWorld seeded = CampaignWorld.Create(setup.WithLegacy(loaded));
        var saved = new SimWriter();
        seeded.Save(saved);
        original.Load(new SimReader(saved.WrittenMemory));
        Assert.Equal(Hash(seeded), Hash(original));
        Assert.Equal(honour, original.Legacy!.Ages[1].People[0].Honour);
    }

    [Fact]
    public void AWorldWithoutAPastIsUnchangedByEmptyAnnals()
    {
        CampaignWorld plain = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 4, Hanmoe, Cheonwon));
        CampaignWorld empty = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 4, Hanmoe, Cheonwon).WithLegacy(new WorldLegacy()));
        Assert.Empty(plain.AgeSites);
        Assert.Empty(empty.AgeSites);
        Assert.Equal(Hash(plain), Hash(empty));
    }

    [Fact]
    public void LoadingASnapshotWithoutAnnalsRestoresTheOriginalSitesAndBytes()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 4, Hanmoe, Cheonwon);
        CampaignWorld plain = CampaignWorld.Create(setup);
        var saved = new SimWriter();
        plain.Save(saved);
        byte[] oldBytes = saved.ToArray();

        WorldLegacy annals = Legacy(plain);
        CampaignWorld restored = CampaignWorld.Create(setup.WithLegacy(annals));
        Assert.NotEmpty(restored.AgeSites);
        restored.Load(new SimReader(oldBytes));

        Assert.Empty(restored.AgeSites);
        Assert.Null(restored.Legacy);
        Assert.Equal(Hash(plain), Hash(restored));
        var roundTrip = new SimWriter();
        restored.Save(roundTrip);
        Assert.Equal(oldBytes, roundTrip.ToArray());
    }

    [Fact]
    public void ASeasonalItineraryAndLifeGoalSurviveAlongsideImportedAnnals()
    {
        ContentId scenario = ContentId.Parse("core:scenario/five_continents");
        CampaignSetup setup = CampaignSetup.FromScenario(Content.Value, scenario, 73);
        CampaignWorld baseline = CampaignWorld.Create(setup);
        CampaignWorld world = CampaignWorld.Create(setup.WithLegacy(Legacy(baseline)));
        Assert.NotEmpty(world.AgeSites);

        Character hero = world.People.First(world.MayTravel);
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance(new SimCommand[]
        {
            new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id },
        });

        int from = world.RegionIndexOf(ContentId.Parse("core:region/coralisle"));
        int to = world.RegionIndexOf(ContentId.Parse("core:region/sarothrone"));
        hero.Region = from;
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        explorer.Regions[from] = RegionKnowledge.Visited;
        explorer.Regions[to] = RegionKnowledge.Known;
        int goal = Enumerable.Range(0, world.AspirationDefs.Count).First(index => world.AspirationObstacle(hero, index) is null);
        world.Advance(new SimCommand[]
        {
            new TakeAspirationCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, CharacterId = hero.Id, Aspiration = goal },
        });
        Assert.Equal(goal, world.AspirationOf(hero.Id));

        var header = new CampaignSaveHeader(scenario.ToString(), "", "", 73, -1, hero.Id, "", "", "", "", world.Tick);
        var path = new CampaignRoadPlan(hero.Id, from, new[] { to }, null);
        var extras = new CampaignSaveExtras(Array.Empty<string>(), Array.Empty<int>(), path);
        byte[] bytes = CampaignSaveFile.Write(header, extras, world);
        var restored = CampaignSaveFile.Restore(Content.Value, bytes);

        Assert.Equal(2, restored.Header.Version);
        Assert.Equal(new[] { to }, Assert.IsType<CampaignRoadPlan>(restored.Extras.RoadPlan).Stops);
        Assert.Equal(goal, restored.World.AspirationOf(hero.Id));
        Assert.Equal(world.AgeSites.Count, restored.World.AgeSites.Count);
        Assert.Equal(baseline.Ways.Count, restored.World.Ways.Count);
        Assert.Equal(Hash(world), Hash(restored.World));
        Assert.Equal(bytes, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
    }

    [Fact]
    public void UpdatingTheLibraryDoesNotChangeAnExistingCampaign()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 4, Hanmoe, Cheonwon);
        CampaignWorld plain = CampaignWorld.Create(setup);
        WorldLegacy annals = Legacy(plain);
        CampaignWorld world = CampaignWorld.Create(setup.WithLegacy(annals));
        ulong before = Hash(world);

        annals.Add(SampleAge(plain, "another-world"));
        Assert.Single(world.Legacy!.Ages);
        Assert.Equal(before, Hash(world));
    }

    [Fact]
    public void ThePastLeavesBarrowsRuinsAndFieldsAfterTheWorldsOwnSites()
    {
        CampaignWorld plain = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 4, Hanmoe, Cheonwon));
        WorldLegacy legacy = Legacy(plain);
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 4, Hanmoe, Cheonwon).WithLegacy(legacy));

        // The world's own sites are untouched; the past's come after them, one per region at most.
        Assert.Equal(plain.Sites.Select(s => (s.Region, s.Kind, s.Prefix, s.OffsetX, s.OffsetY)), world.Sites.Take(plain.Sites.Count).Select(s => (s.Region, s.Kind, s.Prefix, s.OffsetX, s.OffsetY)));
        Assert.Equal(plain.Random.State, world.Random.State);
        Assert.NotEmpty(world.AgeSites);
        Assert.Equal(world.Sites.Count, plain.Sites.Count + world.AgeSites.Count);
        Assert.Equal(world.AgeSites.Count, world.AgeSites.Select(a => world.Sites[a.Site].Region).Distinct().Count());
        Assert.Contains(world.AgeSites, a => a.Kind == AgeSiteKind.Tomb && a.Relic >= 0);
        Assert.Contains(world.AgeSites, a => a.Kind == AgeSiteKind.Ruin);
        Assert.Contains(world.AgeSites, a => a.Kind == AgeSiteKind.Field);
        foreach (AgeSite mark in world.AgeSites)
        {
            Site site = world.Sites[mark.Site];
            Assert.Same(mark, world.AgeSiteOf(site));
            Assert.Contains(site.Id, world.SitesIn(site.Region));
            Assert.Equal(0, world.KindOf(site).Weight);
        }

        Assert.Null(world.AgeSiteOf(world.Sites[0]));
    }

    [Fact]
    public void TheRelicOfABarrowComesBackWithHalfItsRenownAndItsAge()
    {
        CampaignWorld plain = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 6, Hanmoe, Cheonwon));
        (Simulation<CampaignWorld> simulation, Character hero) = Hero(6, Legacy(plain));
        CampaignWorld world = simulation.World;
        AgeSite tomb = world.AgeSites.First(a => a.Kind == AgeSiteKind.Tomb && a.Relic >= 0);
        Site site = world.Sites[tomb.Site];
        hero.Region = site.Region;
        hero.TravelTo = -1;
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        explorer.LastRegion = site.Region;
        explorer.Sites[site.Id] = SiteKnowledge.Found;
        for (int a = 0; a < Character.AbilityCount; a++)
        {
            hero.Set((Ability)a, 200);
        }

        for (int i = 0; i < world.RoomsOf(site) + 8 && !world.IsEmptied(site); i++)
        {
            world.Explore(hero, site.Id, press: true);
        }

        Assert.True(world.IsEmptied(site), "the barrow was never emptied");
        Item relic = world.Items.Single(i => world.AgeRelicOf(i) is not null);
        Assert.Equal(hero.Id, relic.Owner);
        (AgeRecord age, AgeRelic past) = world.AgeRelicOf(relic)!.Value;
        Assert.Equal(past.Def, relic.Def);
        Assert.Equal(Math.Max(past.Renown / 2, CampaignWorld.BaseRenown(world.ItemDefOf(relic))), world.RenownOf(relic));
        Assert.Contains(relic.Marks, m => m.Kind == ItemMarkKind.FromPastAge && m.Subject == age.Number);

        // A snapshot keeps the annals: a world made without them (as a loaded save is) lays the same sites and knows the relic.
        ulong before = Hash(world);
        var writer = new SimWriter(1 << 20);
        world.Save(writer);
        CampaignWorld loaded = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 6, Hanmoe, Cheonwon));
        loaded.Load(new SimReader(writer.ToArray()));
        Assert.Equal(before, Hash(loaded));
        Assert.Equal(world.AgeSites, loaded.AgeSites);
        Assert.NotNull(loaded.AgeRelicOf(loaded.Items[relic.Id]));
    }

    [Fact]
    public void TwoWorldsWithTheSamePastRunTheSame()
    {
        CampaignWorld plain = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 8, Hanmoe, Cheonwon));
        WorldLegacy legacy = Legacy(plain);
        var a = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 8, Hanmoe, Cheonwon).WithLegacy(legacy)));
        var b = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 8, Hanmoe, Cheonwon).WithLegacy(WorldLegacy.FromBytes(legacy.ToBytes()))));
        Advance(a, CampaignWorld.TicksPerDay * 6);
        Advance(b, CampaignWorld.TicksPerDay * 6);
        Assert.Equal(Hash(a.World), Hash(b.World));
    }

    /// <summary>Annals of one age laid on this board: a hero with a relic, two courts and a bloody field, each in its own region.</summary>
    private static WorldLegacy Legacy(CampaignWorld board)
    {
        var legacy = new WorldLegacy();
        legacy.Add(SampleAge(board, "past"));
        return legacy;
    }

    private static AgeRecord SampleAge(CampaignWorld board, string key)
    {
        var land = Enumerable.Range(0, board.RegionCount).Where(r => !board.IsSea(r)).Select(r => board.RegionData(r).Id).ToList();
        ItemDef def = Content.Value.Items.First(d => !d.Unique && d.Tier >= 2 && d.Chart is null);
        LocalizedText T(string ko, string en) => new() { Ko = ko, En = en };
        return new AgeRecord(
            0,
            key,
            "core:scenario/border_war",
            400,
            AgeEnding.Conquest,
            T("옛 나라", "The Old Court"),
            new[]
            {
                new AgeRealm(T("옛 나라", "The Old Court"), Hanmoe, land[0], 9, RealmFate.Triumphed, T("옛 임금", "The Old King")),
                new AgeRealm(T("스러진 나라", "The Fallen Court"), Cheonwon, land[1], 0, RealmFate.Fell, T("마지막 임금", "The Last King")),
            },
            new[]
            {
                new AgePerson(T("옛 영웅", "The Old Hero"), Hanmoe, T("옛 나라", "The Old Court"), 140, true, true, land[2], 12, 0),
            },
            new[]
            {
                new AgeRelic(def.Id, T("북쪽 여울을 깬 칼", "Breaker of the North Ford"), 240, T("옛 영웅", "The Old Hero"), land[2], 9),
                new AgeRelic(def.Id, T("잃어버린 칼", "The Lost Blade"), 100, T("옛 임금", "The Old King"), land[0], 4),
            },
            new[] { new AgeField(land[3], 7) });
    }

    private static (Simulation<CampaignWorld> Simulation, Character Hero) Hero(ulong seed, WorldLegacy? legacy)
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon).WithLegacy(legacy)));
        CampaignWorld world = simulation.World;
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        hero.Silver = 300;
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id });
        simulation.Step();
        return (simulation, hero);
    }

    private static void Advance(Simulation<CampaignWorld> simulation, int ticks)
    {
        for (int t = 0; t < ticks; t++)
        {
            simulation.Step();
        }
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }

    private sealed class PlainNames : ILegacyNames
    {
        public LocalizedText Person(Character person) => new() { Ko = person.Name, En = person.Name };

        public LocalizedText Relic(Item item) => new() { Ko = item.Def.Name, En = item.Def.Name };
    }
}
