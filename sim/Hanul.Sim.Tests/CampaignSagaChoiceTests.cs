using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Branching story: a beat with options waits for its keeper's answer, takes the default when nobody answers in time,
/// lets only its own keeper answer, and the next scene of the chain follows the answer given; the world setting picks
/// the age (year, lore, quiet chains) and switches chains on or off; answers and waiting questions are hashed and
/// survive save and load.
/// </summary>
public sealed class CampaignSagaChoiceTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId Taegyeong = ContentId.Parse("core:region/taegyeong");
    private static readonly ContentId Bukgwan = ContentId.Parse("core:region/bukgwan");
    private static readonly ContentId FirstCommand = ContentId.Parse("core:saga/rg1_first_command");
    private static readonly ContentId SecretEdict = ContentId.Parse("core:saga/rg2_secret_edict");
    private static readonly ContentId Council = ContentId.Parse("core:saga/cs1_council");
    private static readonly ContentId Regency = ContentId.Parse("core:chain/regency");
    private static readonly ContentId Castellan = ContentId.Parse("core:chain/castellan");

    [Fact]
    public void OnlyItsKeeperAnswersAQuestionAndTheNextSceneFollowsTheAnswer()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(RegencyCourts(31)));
        CampaignWorld world = simulation.World;
        int cheonwon = Court(world, Cheonwon);
        int hanmoe = Court(world, Hanmoe);
        StepDays(simulation, 42);
        int entry = EntryOf(world, FirstCommand, cheonwon);
        Assert.True(world.SagaWaits(entry), "the boy emperor's question waits for an answer");
        Assert.Equal(-1, world.SagaChosen(entry));

        // Another court cannot answer for Cheonwon.
        simulation.Submit(new ChooseSagaCommand { Tick = world.Tick, PlayerId = hanmoe, Sequence = 0, Entry = entry, Option = 0 });
        StepTicks(simulation, 2);
        Assert.True(world.SagaWaits(entry));

        var silver = world.Factions[cheonwon].Silver;
        simulation.Submit(new ChooseSagaCommand { Tick = world.Tick, PlayerId = cheonwon, Sequence = 1, Entry = entry, Option = 0 });
        StepTicks(simulation, 2);
        Assert.False(world.SagaWaits(entry));
        Assert.Equal(0, world.SagaChosen(entry));
        Assert.True(world.Factions[cheonwon].Silver <= silver, "upholding the emperor costs the treasury");
        int toll = world.TaxIndexOf(ContentId.Parse("core:tax/toll"));
        Assert.Equal(0, world.CityAt(world.RegionIndexOf(Bukgwan))!.TaxLevels[toll]);

        // The secret edict follows only the court that upheld the emperor.
        StepDays(simulation, 85);
        Assert.True(world.BeatHappened(world.BeatIndex(SecretEdict), cheonwon));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AnUnansweredQuestionTakesItsDefaultAndTheOtherBranchNeverPlays()
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(RegencyCourts(32)));
        CampaignWorld world = simulation.World;
        int hanmoe = Court(world, Hanmoe);
        int cheonwon = Court(world, Cheonwon);
        StepDays(simulation, 42);
        int council = EntryOf(world, Council, hanmoe);
        int command = EntryOf(world, FirstCommand, cheonwon);
        Assert.True(world.SagaWaits(council));
        // With no personality preference for remission, the regency's configured answer wins the tie.
        world.SoulOf(world.RulerOf(cheonwon)!.Id)!.Facets[(int)Facet.Compassion] = 0;

        StepDays(simulation, world.SagaBeats[world.BeatIndex(Council)].Wait + 1);
        Assert.False(world.SagaWaits(council));
        Assert.Equal(world.SagaBeats[world.BeatIndex(Council)].Ai, world.SagaChosen(council));
        Assert.Equal(world.SagaBeats[world.BeatIndex(FirstCommand)].Ai, world.SagaChosen(command));

        // The court that followed the regent (the default) never receives the boy's secret edict.
        StepDays(simulation, 90);
        Assert.False(world.BeatHappened(world.BeatIndex(SecretEdict), cheonwon));
    }

    [Fact]
    public void TheNemesisTalePlaysOnlyWhileTheHeroHasALivingNemesisAndTheRiseFollowsTheRoad()
    {
        Simulation<CampaignWorld> simulation = Border(33);
        CampaignWorld world = simulation.World;
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        Character rival = world.People.First(p => p.IsAlive && p.Id != hero.Id && p.Post == CharacterPost.General);
        Character other = world.People.First(p => p.IsAlive && p.Id != hero.Id && p.Id != rival.Id && p.Post == CharacterPost.Drifter && p.Region >= 0
            && p.IsAdultAt(world.Day, world.DaysPerYear));
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id });
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(other.Id), Sequence = 0, CharacterId = other.Id });
        StepTicks(simulation, 2);
        hero.Nemesis = rival.Id;
        other.Nemesis = -1;
        StepDays(simulation, 14);

        int name = world.BeatIndex(ContentId.Parse("core:saga/nm1_name"));
        int road = world.BeatIndex(ContentId.Parse("core:saga/rs1_road_name"));
        Assert.True(world.BeatHappened(name, -1, hero.Id), "a hero with a nemesis hears the nemesis tale");
        Assert.False(world.BeatHappened(name, -1, other.Id), "a hero with no nemesis does not");
        Assert.True(world.BeatHappened(road, -1, other.Id) || other.Post is not (CharacterPost.Drifter or CharacterPost.Companion),
            "a drifter hero with a name starts the rise");
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void TheWorldSettingPicksTheAgeAndWhichTalesPlay()
    {
        ContentId early = ContentId.Parse("core:era/strife_3");
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 33, Hanmoe, Cheonwon)
            .WithSaga(early, new[] { Castellan }, Array.Empty<ContentId>());
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        int hanmoe = Court(world, Hanmoe);
        int cheonwon = Court(world, Cheonwon);
        Assert.Equal(3, world.StrifeYear);
        Assert.Equal(early, world.SagaEra);
        Assert.True(world.KnowsLore(world.LoreIndex(ContentId.Parse("core:lore/era_15_three_houses")), hanmoe), "the age's lore is known from the start");
        Assert.False(world.ChainPlays(Regency), "the regency is quiet in the third year");
        Assert.False(world.ChainPlays(Castellan), "switched off at the setting");
        Assert.True(world.ChainPlays(ContentId.Parse("core:chain/oath_brothers")));

        StepDays(simulation, 45);
        Assert.False(world.BeatHappened(world.BeatIndex(FirstCommand), cheonwon));
        Assert.False(world.BeatHappened(world.BeatIndex(Council), hanmoe));

        // A quiet chain can be asked for by name.
        CampaignSetup asked = CampaignSetup.BorderWar(Content.Value, 33, Hanmoe, Cheonwon)
            .WithSaga(early, Array.Empty<ContentId>(), new[] { Regency });
        Assert.True(CampaignWorld.Create(asked).ChainPlays(Regency));
    }

    [Fact]
    public void AnswersAndWaitingQuestionsSurviveSaveAndLoad()
    {
        CampaignSetup setup = RegencyCourts(34);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        int cheonwon = Court(world, Cheonwon);
        StepDays(simulation, 42);
        int entry = EntryOf(world, FirstCommand, cheonwon);
        simulation.Submit(new ChooseSagaCommand { Tick = world.Tick, PlayerId = cheonwon, Sequence = 0, Entry = entry, Option = 0 });
        StepTicks(simulation, 2);
        Assert.True(world.SagaWaits(EntryOf(world, Council, Court(world, Hanmoe))));
        int tax = world.TaxIndexOf(ContentId.Parse("core:tax/toll"));
        int region = world.RegionIndexOf(Bukgwan);
        Assert.Equal(0, world.SagaChosen(entry));
        Assert.Equal(0, world.CityAt(region)!.TaxLevels[tax]);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(0, restored.CityAt(region)!.TaxLevels[tax]);
        Assert.Equal(world.SagaPendings, restored.SagaPendings);
        for (int i = 0; i < world.SagaLog.Count; i++)
        {
            Assert.Equal(world.SagaChosen(i), restored.SagaChosen(i));
        }

        var again = new Simulation<CampaignWorld>(restored);
        StepDays(simulation, 12);
        StepDays(again, 12);
        Assert.Equal(Hash(world), Hash(restored));
    }

    private static int EntryOf(CampaignWorld world, ContentId beat, int court)
    {
        int index = world.BeatIndex(beat);
        for (int i = 0; i < world.SagaLog.Count; i++)
        {
            if (world.SagaLog[i].Beat == index && world.SagaLog[i].Court == court)
            {
                return i;
            }
        }

        throw new InvalidOperationException($"{beat} has not happened to court {court}");
    }

    private static int Court(CampaignWorld world, ContentId culture)
    {
        for (int f = 0; f < world.Factions.Count; f++)
        {
            if (world.Factions[f].Culture == culture)
            {
                return f;
            }
        }

        throw new InvalidOperationException($"no court of {culture}");
    }

    private static Simulation<CampaignWorld> Border(ulong seed) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));

    private static CampaignSetup RegencyCourts(ulong seed)
    {
        // The border scenario has no opening regency. Keep the campaign's historical prerequisites and two voting courts.
        CampaignSetup board = CampaignSetup.FromScenario(Content.Value, CampaignSetup.DefaultScenario, seed, [Hanmoe, Cheonwon]);
        var regions = board.Regions.Where(region => region.Id == Taegyeong || region.Id == Bukgwan
            || (region.Culture == Hanmoe && region.Capital)).ToArray();
        return new CampaignSetup(board.Content, seed, board.Factions, [], regions, calendar: board.Calendar, drifters: 0)
        {
            Wars = "none",
            OpeningRegency = board.OpeningRegency,
        };
    }

    private static void StepDays(Simulation<CampaignWorld> simulation, int days) => StepTicks(simulation, days * CampaignWorld.TicksPerDay);

    private static void StepTicks(Simulation<CampaignWorld> simulation, int ticks)
    {
        for (int i = 0; i < ticks; i++)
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
}
