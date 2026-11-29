using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;
using Xunit.Abstractions;

namespace Hanul.Sim.Tests;

public sealed class CampaignBloodTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private readonly ITestOutputHelper _output;

    public CampaignBloodTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void BloodTraitsLoadWithTheirHigherFormsInTheSameGroup()
    {
        CampaignWorld world = Border(1).World;
        Assert.True(world.BloodTraitDefs.Count >= 12);
        BloodTraitDef quick = world.BloodTraitDefs[Trait(world, "quick")];
        Assert.Equal(ContentId.Parse("core:blood/genius"), quick.Upgrade);
        Assert.Equal("mind", world.BloodTraitDefs[Trait(world, "genius")].Group);
        Assert.Contains(world.BloodTraitDefs, d => d.Inbred);
    }

    [Fact]
    public void TheFirstGenerationCarriesBloodAndAptitudesThatFitTheirAbilities()
    {
        CampaignWorld world = Border(3).World;
        int showing = 0;
        int carrying = 0;
        foreach (Character person in world.People)
        {
            showing += world.ShownBlood(person).Count > 0 ? 1 : 0;
            carrying += world.CarriedBlood(person).Count > 0 ? 1 : 0;
        }

        _output.WriteLine($"{world.People.Count} people, {showing} show a blood trait, {carrying} carry one unseen");
        Assert.InRange(showing, world.People.Count / 10, world.People.Count * 9 / 10);
        Assert.True(carrying > 0);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void CarriersOfARecessiveGiftHaveAboutAQuarterOfTheirChildrenShowIt()
    {
        CampaignWorld world = Border(4).World;
        (Character father, Character mother) = Pair(world);
        int quick = Trait(world, "quick");
        father.SetCopies(quick, 1);
        mother.SetCopies(quick, 1);
        Assert.False(world.ShowsBlood(father, quick));
        Assert.Contains(quick, world.CarriedBlood(father));

        int shown = 0;
        int carried = 0;
        const int children = 400;
        for (int i = 0; i < children; i++)
        {
            Character child = world.BearChild(father, mother);
            shown += world.ShowsBlood(child, quick) ? 1 : 0;
            carried += child.CopiesOf(quick) == 1 ? 1 : 0;
        }

        _output.WriteLine($"quick shown {shown}/{children}, carried {carried}/{children}");
        Assert.InRange(shown, children * 18 / 100, children * 32 / 100);
        Assert.InRange(carried, children * 40 / 100, children * 60 / 100);
        Assert.Equal(25, Percent(world.Forecast(father, mother), quick));
    }

    [Fact]
    public void ADominantGiftShowsInAboutHalfTheChildrenOfOneCarrier()
    {
        CampaignWorld world = Border(5).World;
        (Character father, Character mother) = Pair(world);
        int comely = Trait(world, "comely");
        mother.SetCopies(comely, 1);
        Assert.True(world.ShowsBlood(mother, comely));

        int shown = 0;
        const int children = 300;
        for (int i = 0; i < children; i++)
        {
            shown += world.ShowsBlood(world.BearChild(father, mother), comely) ? 1 : 0;
        }

        Assert.InRange(shown, children * 40 / 100, children * 60 / 100);
        Assert.Equal(50, Percent(world.Forecast(father, mother), comely));
    }

    [Fact]
    public void TwoQuickParentsHaveQuickChildrenAndSometimesAGenius()
    {
        CampaignWorld world = Border(6).World;
        (Character father, Character mother) = Pair(world);
        int quick = Trait(world, "quick");
        int genius = Trait(world, "genius");
        father.SetCopies(quick, 2);
        mother.SetCopies(quick, 2);

        int geniuses = 0;
        const int children = 300;
        for (int i = 0; i < children; i++)
        {
            Character child = world.BearChild(father, mother);
            Assert.Equal(2, child.CopiesOf(quick));
            if (world.ShowsBlood(child, genius))
            {
                geniuses++;
                Assert.DoesNotContain(quick, world.ShownBlood(child));
            }
        }

        BloodForecast forecast = world.Forecast(father, mother);
        _output.WriteLine($"geniuses {geniuses}/{children}, forecast {Percent(forecast, genius)}%");
        Assert.Equal(100, Percent(forecast, quick));
        Assert.Equal(30, Percent(forecast, genius));
        Assert.InRange(geniuses, children * 20 / 100, children * 40 / 100);
    }

    [Fact]
    public void KinWeddingKinBreedTheTaintsOfTheBlood()
    {
        CampaignWorld world = Border(7).World;
        (Character father, Character mother) = Pair(world);
        Character brother = world.BearChild(father, mother, world.Day - 20 * world.DaysPerYear);
        Character sister = Sibling(world, father, mother, brother);
        Assert.Equal(2500, world.Kinship(brother, sister));
        Assert.Equal(0, world.Kinship(brother, Unrelated(world, brother, brother, sister)));

        int weak = Trait(world, "weak_blood");
        int madness = Trait(world, "madness");
        int tainted = 0;
        const int children = 300;
        for (int i = 0; i < children; i++)
        {
            Character child = world.BearChild(brother, sister);
            tainted += world.ShowsBlood(child, weak) || world.ShowsBlood(child, madness) ? 1 : 0;
        }

        BloodForecast forecast = world.Forecast(brother, sister);
        _output.WriteLine($"tainted {tainted}/{children}; forecast weak {Percent(forecast, weak)}%");
        Assert.Equal(25, Percent(forecast, weak));
        Assert.InRange(tainted, children * 30 / 100, children * 55 / 100);
        Assert.True(world.BloodScore(brother, sister) < world.BloodScore(brother, Unrelated(world, brother, brother, sister)));
    }

    [Fact]
    public void GiftedParentsRaiseGiftedChildren()
    {
        CampaignWorld world = Border(8).World;
        (Character father, Character mother) = Pair(world);
        (Character dullFather, Character dullMother) = Pair(world, father.Id, mother.Id);
        foreach (Character person in new[] { father, mother, dullFather, dullMother })
        {
            person.Genes.Clear();
        }

        for (int x = 0; x < Character.AbilityCount; x++)
        {
            father.Aptitudes[x] = 10;
            mother.Aptitudes[x] = 9;
            dullFather.Aptitudes[x] = 2;
            dullMother.Aptitudes[x] = 1;
        }

        int gifted = 0;
        int dull = 0;
        const int children = 40;
        int born = world.Day - 18 * world.DaysPerYear;
        for (int i = 0; i < children; i++)
        {
            Character a = world.BearChild(father, mother, born);
            Character b = world.BearChild(dullFather, dullMother, born);
            Assert.InRange(a.Aptitudes[0], 7, 10);
            Assert.InRange(b.Aptitudes[0], 1, 4);
            gifted += a.AbilitySum;
            dull += b.AbilitySum;
        }

        _output.WriteLine($"gifted average {gifted / children}, dull average {dull / children}");
        Assert.True(gifted > dull * 2, $"gifted {gifted} vs dull {dull}");
        BloodForecast forecast = world.Forecast(father, mother);
        Assert.Equal(7, forecast.AptitudeLow[0]);
        Assert.Equal(10, forecast.AptitudeHigh[0]);
        Assert.InRange(forecast.AptitudeMean[0], 90, 100);
    }

    [Fact]
    public void AFertileMotherOftenBearsTwins()
    {
        CampaignWorld world = Border(9).World;
        (Character father, Character mother) = Pair(world);
        mother.SetCopies(Trait(world, "fertile"), 1);
        Assert.Equal(10, world.Forecast(father, mother).Twins);
        world.ClearEvents();
        const int births = 400;
        for (int i = 0; i < births; i++)
        {
            mother.Children = 0;
            world.BearChild(father, mother);
        }

        int twins = world.Events.Count(e => e.Kind == CampaignEventKind.TwinsBorn);
        _output.WriteLine($"twins {twins}/{births}");
        Assert.InRange(twins, births * 5 / 100, births * 16 / 100);
        CampaignEvent first = world.Events.First(e => e.Kind == CampaignEventKind.TwinsBorn);
        Assert.Equal(world.People[first.CharacterA].BirthDay, world.People[first.CharacterB].BirthDay);
        Assert.Equal(mother.Id, world.People[first.CharacterB].Mother);
    }

    [Fact]
    public void ARareGiftAtBirthIsToldInTheChronicle()
    {
        CampaignWorld world = Border(10).World;
        (Character father, Character mother) = Pair(world);
        int dragon = Trait(world, "dragon_blood");
        father.SetCopies(dragon, 2);
        world.ClearEvents();
        Character child = world.BearChild(father, mother);
        Assert.True(world.ShowsBlood(child, dragon));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.BloodTraitBorn && e.CharacterA == child.Id && e.Value == dragon);
    }

    [Fact]
    public void BloodRoundTripsThroughSaveAndHashesTheSame()
    {
        Simulation<CampaignWorld> simulation = Border(11);
        CampaignWorld world = simulation.World;
        (Character father, Character mother) = Pair(world);
        father.SetCopies(Trait(world, "titan"), 2);
        mother.Aptitudes[2] = 10;
        world.BearChild(father, mother);
        StepDays(simulation, 3);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 11, Hanmoe, Cheonwon));
        copy.Load(new SimReader(writer.ToArray()));
        Assert.Equal(Hash(world), Hash(copy));
        Assert.Equal(2, copy.People[father.Id].CopiesOf(Trait(copy, "titan")));
        Assert.Equal(10, copy.People[mother.Id].Aptitudes[2]);

        mother.Aptitudes[2] = 9;
        Assert.NotEqual(Hash(world), Hash(copy));
    }

    [Fact]
    public void GenerationsUnderTheAiInheritTheBloodTheSameWayEveryRun()
    {
        ulong first = Run(21, years: 3, out CampaignWorld world);
        ulong second = Run(21, years: 3, out _);
        Assert.Equal(first, second);

        int born = 0;
        int shown = 0;
        foreach (Character person in world.People)
        {
            if (person.Father >= 0)
            {
                born++;
                shown += world.ShownBlood(person).Count > 0 ? 1 : 0;
            }
        }

        _output.WriteLine($"{born} born across three years, {shown} show a blood trait");
        Assert.True(born > 0);
        WorldInvariants.Check(world, world.Day);
    }

    // ---------------------------------------------------------------- helpers

    private static ulong Run(ulong seed, int years, out CampaignWorld world)
    {
        Simulation<CampaignWorld> simulation = Border(seed);
        world = simulation.World;
        var ais = new[] { new Hanul.Sim.Campaign.Ai.CampaignAi(0, 0), new Hanul.Sim.Campaign.Ai.CampaignAi(1, 1) };
        int sequence = 0;
        for (int ran = 0; ran < years * world.DaysPerYear * CampaignWorld.TicksPerDay; ran++)
        {
            foreach (PendingBattle pending in world.PendingBattles.ToList())
            {
                simulation.Submit(CampaignBattles.FightHeadless(world, pending, maxTicks: 4000, playerId: -1, sequence++));
            }

            foreach (var ai in ais)
            {
                foreach (SimCommand command in ai.Think(world))
                {
                    simulation.Submit(command);
                }
            }

            simulation.Step();
        }

        return Hash(world);
    }

    private static int Trait(CampaignWorld world, string name) => world.BloodTraitIndex(ContentId.Parse("core:blood/" + name));

    private static int Percent(BloodForecast forecast, int trait)
    {
        foreach ((int t, int percent) in forecast.Traits)
        {
            if (t == trait)
            {
                return percent;
            }
        }

        return 0;
    }

    /// <summary>A grown man and woman of the first court, not kin, their blood cleared so a test sets it.</summary>
    private static (Character Father, Character Mother) Pair(CampaignWorld world, params int[] skip)
    {
        Character father = world.People.First(p => p.IsAlive && p.Sex == Sex.Male && p.Faction == 0 && p.Father < 0 && !skip.Contains(p.Id) && p.IsAdultAt(world.Day, world.DaysPerYear));
        Character mother = world.People.First(p => p.IsAlive && p.Sex == Sex.Female && p.Faction == 0 && p.Father < 0 && !skip.Contains(p.Id) && p.IsAdultAt(world.Day, world.DaysPerYear));
        father.Genes.Clear();
        mother.Genes.Clear();
        return (father, mother);
    }

    private static Character Sibling(CampaignWorld world, Character father, Character mother, Character of)
    {
        for (int i = 0; i < 20; i++)
        {
            Character child = world.BearChild(father, mother, of.BirthDay);
            if (child.Sex != of.Sex)
            {
                return child;
            }
        }

        throw new InvalidOperationException("no sibling of the other sex");
    }

    private static Character Unrelated(CampaignWorld world, Character of, params Character[] not) =>
        world.People.First(p => p.IsAlive && p.Sex != of.Sex && p.Father < 0 && p.Faction == 1 && !not.Contains(p) && p.IsAdultAt(world.Day, world.DaysPerYear));

    private static Simulation<CampaignWorld> Border(ulong seed) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));

    private static void StepDays(Simulation<CampaignWorld> simulation, int days)
    {
        for (int i = 0; i < days * CampaignWorld.TicksPerDay; i++)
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
