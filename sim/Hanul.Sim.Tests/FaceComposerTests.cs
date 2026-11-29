using Hanul.Shared.Faces;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>The painted face parts and culture styles fit together, and the composer draws whole, distinct faces.</summary>
public sealed class FaceComposerTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly Lazy<FaceBook> Book = new(() => FaceBook.Parse(File.ReadAllText(Path.Combine(RepoPaths.RepoRoot, "client", "assets", "faces", "faces.json"))));

    private static readonly (LookGene Gene, string Layer)[] Layers =
    {
        (LookGene.Face, "face"), (LookGene.Eyes, "eyes"), (LookGene.Brows, "brows"), (LookGene.Nose, "nose"),
        (LookGene.Mouth, "mouth"), (LookGene.Beard, "beard"), (LookGene.Mark, "mark"), (LookGene.Trinket, "trinket"),
    };

    [Fact]
    public void EveryCulturesStyleNamesPartsThatWerePainted()
    {
        FaceBook book = Book.Value;
        foreach (Culture culture in Content.Value.Cultures)
        {
            FaceStyle style = book.Style(culture.Id.Value);
            Assert.NotEmpty(style.Skins);
            foreach (string hex in style.Skins)
            {
                Assert.Matches("^#[0-9A-Fa-f]{6}$", hex);
            }

            foreach ((LookGene gene, string layer) in Layers)
            {
                foreach (string name in FaceComposer.Pool(style, gene, male: true).Where(n => n != "none"))
                {
                    Assert.True(book.Part(layer, name) is not null, $"{culture.Id}: {layer} '{name}' was not painted");
                }
            }

            foreach (string name in style.HairMen.Concat(style.HairWomen))
            {
                Assert.True(book.Part("hair_front", name) is not null, $"{culture.Id}: hair '{name}' was not painted");
            }

            foreach (string name in new[] { style.Garb, style.Armour, style.Plain })
            {
                Assert.True(book.Part("garb", name) is not null, $"{culture.Id}: garb '{name}' was not painted");
            }

            Assert.True(book.Part("crown", style.Crown) is not null, $"{culture.Id}: crown '{style.Crown}'");
            Assert.True(style.Ears == "none" || book.Part("ears", style.Ears) is not null, $"{culture.Id}: ears '{style.Ears}'");
            foreach (string feature in style.Features)
            {
                Assert.True(book.Part("feature", feature) is not null, $"{culture.Id}: feature '{feature}'");
            }

            Assert.All(style.HairColours, c => Assert.True(book.HasHairColour(c), $"{culture.Id}: hair colour '{c}'"));
            Assert.All(style.EyeColours, c => Assert.True(book.HasEyeColour(c), $"{culture.Id}: eye colour '{c}'"));
        }
    }

    [Fact]
    public void EveryPersonOfTheWorldGetsAWholeFaceAndStrangersRarelyShareOne()
    {
        FaceBook book = Book.Value;
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.WorldWar(Content.Value, 5));
        var keys = new HashSet<string>();
        int people = 0;
        foreach (Character person in world.People)
        {
            FaceSubject subject = FaceSubjects.Of(world, person);
            byte[] face = FaceComposer.Compose(book, subject);
            Assert.Equal(book.Size * book.Size * 4, face.Length);
            for (int i = 3; i < face.Length; i += 4)
            {
                Assert.Equal(255, face[i]);
            }

            keys.Add(FaceComposer.Choose(book, subject).Key);
            people++;
        }

        Assert.True(keys.Count >= people * 95 / 100, $"{people} people share {people - keys.Count} faces");
    }

    [Fact]
    public void APickedFeatureShowsTheEntryThePlayerChose()
    {
        FaceStyle style = Book.Value.Style("core:culture/eldmark");
        foreach (LookGene gene in Enum.GetValues<LookGene>())
        {
            string[] pool = FaceComposer.Pool(style, gene, male: false);
            for (int i = 0; i < pool.Length; i++)
            {
                int variant = FaceComposer.VariantFor(gene, i, pool.Length);
                var looks = new Looks();
                looks.SetBoth(gene, variant);
                Assert.Equal(i, FaceComposer.Index(gene, looks.Shown(gene), pool.Length));
            }
        }
    }

    [Fact]
    public void AgeGreysTheHairAndRankAndScarsChangeWhatIsDrawn()
    {
        FaceBook book = Book.Value;
        var random = new DeterministicRandom(3);
        var looks = new Looks();
        for (int g = 0; g < Looks.GeneCount; g++)
        {
            looks.SetBoth((LookGene)g, random.NextInt(Looks.VariantCount));
        }

        Culture culture = Content.Value.GetCulture(ContentId.Parse("core:culture/hanmoe"));
        var young = new FaceSubject { Looks = looks, Culture = culture.Id.Value, Palette = FaceSubjects.PaletteOf(culture), Male = true, Age = 25 };
        FaceChoice youth = FaceComposer.Choose(book, young);
        FaceChoice old = FaceComposer.Choose(book, young with { Age = 70 });
        FaceChoice king = FaceComposer.Choose(book, young with { Ruler = true });
        FaceChoice scarred = FaceComposer.Choose(book, young with { LostEye = true, FaceScar = true });
        FaceChoice child = FaceComposer.Choose(book, young with { Age = 6 });

        Assert.NotEqual(youth.HairColour, old.HairColour);
        Assert.Contains("wrinkles", old.Scars);
        Assert.Equal(culture.Id.Value, young.Culture);
        Assert.Equal(book.Style(culture.Id.Value).Crown, king.Crown);
        Assert.Contains("eyepatch", scarred.Scars);
        Assert.Contains("face_scar", scarred.Scars);
        Assert.Equal("none", child.Beard);
        Assert.Equal(youth.Eyes, child.Eyes);
        Assert.True(youth.Adult);
        Assert.False(child.Adult);
        Assert.NotNull(book.Part("adult_eyes", youth.Eyes));
        Assert.NotEqual(FaceComposer.Compose(book, child), FaceComposer.Compose(book, child with { Adult = true }));
        Assert.NotEqual(FaceComposer.Compose(book, youth), FaceComposer.Compose(book, scarred));
    }
}
