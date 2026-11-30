using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;
using Xunit.Abstractions;

namespace Hanul.Sim.Tests;

/// <summary>The face genome (용모): founders differ, children take an allele from each parent, kin look alike, and it saves.</summary>
public sealed class CampaignLooksTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private readonly ITestOutputHelper _output;

    public CampaignLooksTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void TheMoreDominantCopyShowsAndSkinBlendsBothParents()
    {
        var looks = new Looks();
        looks.SetAllele(LookGene.Hair, 0, Looks.Make(5, 1));
        looks.SetAllele(LookGene.Hair, 1, Looks.Make(40, 3));
        Assert.Equal(40, looks.Shown(LookGene.Hair));
        Assert.Equal(5, looks.Hidden(LookGene.Hair));

        looks.SetAllele(LookGene.Eyes, 0, Looks.Make(30, 2));
        looks.SetAllele(LookGene.Eyes, 1, Looks.Make(12, 2));
        Assert.Equal(12, looks.Shown(LookGene.Eyes));

        looks.SetAllele(LookGene.Skin, 0, Looks.Make(10, 0));
        looks.SetAllele(LookGene.Skin, 1, Looks.Make(50, 3));
        Assert.Equal(30, looks.Shown(LookGene.Skin));

        looks.SetBoth(LookGene.Beard, 63);
        Assert.Equal(63, looks.Shown(LookGene.Beard));
        Assert.Equal(63, looks.Hidden(LookGene.Beard));
    }

    [Fact]
    public void TheFirstGenerationHasManyDifferentFaces()
    {
        CampaignWorld world = Border(3).World;
        var faces = new HashSet<string>();
        foreach (Character person in world.People)
        {
            faces.Add(Key(person.Looks));
        }

        _output.WriteLine($"{world.People.Count} people, {faces.Count} different faces");
        Assert.Equal(world.People.Count, faces.Count);
        for (int g = 0; g < Looks.GeneCount; g++)
        {
            var shown = new HashSet<int>(world.People.Select(p => p.Looks.Shown((LookGene)g)));
            Assert.True(shown.Count >= 16, $"{(LookGene)g} shows only {shown.Count} variants");
        }
    }

    [Fact]
    public void AChildTakesOneCopyOfEveryGeneFromEachParent()
    {
        CampaignWorld world = Border(4).World;
        (Character father, Character mother) = Pair(world);
        int fromBoth = 0;
        int total = 0;
        for (int i = 0; i < 200; i++)
        {
            Character child = world.BearChild(father, mother);
            for (int g = 0; g < Looks.GeneCount; g++)
            {
                var gene = (LookGene)g;
                total++;
                bool paternal = child.Looks.Allele(gene, 0) == father.Looks.Allele(gene, 0) || child.Looks.Allele(gene, 0) == father.Looks.Allele(gene, 1);
                bool maternal = child.Looks.Allele(gene, 1) == mother.Looks.Allele(gene, 0) || child.Looks.Allele(gene, 1) == mother.Looks.Allele(gene, 1);
                fromBoth += paternal && maternal ? 1 : 0;
            }
        }

        _output.WriteLine($"{fromBoth}/{total} genes came straight from both parents");
        Assert.InRange(fromBoth, total * 90 / 100, total * 98 / 100);
    }

    [Fact]
    public void SiblingsLookMoreAlikeThanStrangers()
    {
        CampaignWorld world = Border(5).World;
        (Character father, Character mother) = Pair(world);
        var children = new List<Character>();
        for (int i = 0; i < 12; i++)
        {
            children.Add(world.BearChild(father, mother));
        }

        int siblings = 0;
        int pairs = 0;
        for (int a = 0; a < children.Count; a++)
        {
            for (int b = a + 1; b < children.Count; b++)
            {
                siblings += children[a].Looks.Shared(children[b].Looks);
                pairs++;
            }
        }

        List<Character> strangers = world.People.Where(p => p.Father < 0).Take(24).ToList();
        int unrelated = 0;
        int strangerPairs = 0;
        for (int a = 0; a < strangers.Count; a++)
        {
            for (int b = a + 1; b < strangers.Count; b++)
            {
                unrelated += strangers[a].Looks.Shared(strangers[b].Looks);
                strangerPairs++;
            }
        }

        double sib = (double)siblings / pairs;
        double str = (double)unrelated / strangerPairs;
        _output.WriteLine($"siblings share {sib:F2} of {Looks.GeneCount} features, strangers {str:F2}");
        Assert.True(sib > str + 3, "siblings do not look alike");
    }

    [Fact]
    public void AHeroWearsTheFaceThePlayerPicked()
    {
        int[] picked = Enumerable.Repeat(-1, Looks.GeneCount).ToArray();
        picked[(int)LookGene.Hair] = 7;
        picked[(int)LookGene.EyeColour] = 33;
        HeroSetup setup = Setup() with { Looks = picked };
        Assert.Null(setup.Validate(Content.Value));
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 11, Hanmoe, Cheonwon).WithHero(setup));
        Character hero = world.CharacterById(world.CreatedHero)!;
        Assert.Equal(7, hero.Looks.Shown(LookGene.Hair));
        Assert.Equal(33, hero.Looks.Shown(LookGene.EyeColour));

        Assert.Equal("looks", (Setup() with { Looks = new[] { 1, 2 } }).Validate(Content.Value));
        Assert.Equal("looks", (Setup() with { Looks = Enumerable.Repeat(64, Looks.GeneCount).ToArray() }).Validate(Content.Value));
    }

    [Fact]
    public void FacesRoundTripThroughSaveAndHashesTheSame()
    {
        Simulation<CampaignWorld> simulation = Border(11);
        CampaignWorld world = simulation.World;
        (Character father, Character mother) = Pair(world);
        world.BearChild(father, mother);
        StepDays(simulation, 2);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 11, Hanmoe, Cheonwon));
        copy.Load(new SimReader(writer.ToArray()));
        Assert.Equal(Hash(world), Hash(copy));
        for (int i = 0; i < world.People.Count; i++)
        {
            Assert.Equal(Key(world.People[i].Looks), Key(copy.People[i].Looks));
        }

        // The look stream carries on from where the save left it, so the next child is the same in both.
        Assert.Equal(Key(world.BearChild(father, mother).Looks), Key(copy.BearChild(copy.People[father.Id], copy.People[mother.Id]).Looks));

        father.Looks.SetBoth(LookGene.Mouth, 1);
        copy.People[father.Id].Looks.SetBoth(LookGene.Mouth, 2);
        Assert.NotEqual(Hash(world), Hash(copy));
    }

    // ---------------------------------------------------------------- helpers

    private static string Key(Looks looks)
    {
        var parts = new int[Looks.GeneCount * 2];
        for (int g = 0; g < Looks.GeneCount; g++)
        {
            parts[g * 2] = looks.Allele((LookGene)g, 0);
            parts[g * 2 + 1] = looks.Allele((LookGene)g, 1);
        }

        return string.Join(",", parts);
    }

    private static HeroSetup Setup() => new()
    {
        GivenName = "서리",
        FamilyName = "달내",
        Culture = Cheonwon,
        Sex = Sex.Female,
        Age = 19,
        Abilities = new[] { 70, 45, 55, 30, 50 },
        TraitA = CharacterTrait.Brave,
        TraitB = CharacterTrait.Wanderer,
    };

    private static (Character Father, Character Mother) Pair(CampaignWorld world)
    {
        Character father = world.People.First(p => p.IsAlive && p.Sex == Sex.Male && p.Faction == 0 && p.Father < 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        Character mother = world.People.First(p => p.IsAlive && p.Sex == Sex.Female && p.Faction == 0 && p.Father < 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        return (father, mother);
    }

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
