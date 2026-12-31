using Hanul.Shared.Faces;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>The painted portrait banks are whole, and a person is matched to a bust that shares their sex, age and looks.</summary>
public sealed class FaceBankTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly Lazy<FaceBook> Book = new(() => FaceBook.Parse(File.ReadAllText(Path.Combine(RepoPaths.RepoRoot, "client", "assets", "faces", "faces.json"))));

    private static string BankPath(string key) => Path.Combine(RepoPaths.RepoRoot, "client", "assets", "portraits", "hf", $"bank_{key}.json");

    private static FaceSubject Subject(string culture, bool male, int age, int seed)
    {
        var random = new DeterministicRandom((ulong)seed);
        var looks = new Looks();
        for (int g = 0; g < Looks.GeneCount; g++)
        {
            looks.SetBoth((LookGene)g, random.NextInt(Looks.VariantCount));
        }

        Culture c = Content.Value.GetCulture(ContentId.Parse(culture));
        return new FaceSubject { Looks = looks, Culture = c.Id.Value, Palette = FaceSubjects.PaletteOf(c), Male = male, Age = age };
    }

    [Fact]
    public void EveryCultureHasABankOfBothSexesAndEveryAge()
    {
        foreach (Culture culture in Content.Value.Cultures)
        {
            string key = culture.Id.Value.Split('/')[^1];
            Assert.True(File.Exists(BankPath(key)), $"{culture.Id}: no portrait bank");
            List<BankPiece> bank = FaceBank.Parse(File.ReadAllText(BankPath(key)), Book.Value);
            Assert.True(bank.Count >= 96, $"{culture.Id}: only {bank.Count} busts");
            foreach (bool female in new[] { true, false })
            {
                foreach (string age in new[] { "young", "mature", "elder" })
                {
                    Assert.Contains(bank, p => p.Female == female && p.Age == age);
                }
            }

            Assert.All(bank, p => Assert.True(p.W == 64 && p.H == 80, $"{culture.Id}: {p.Name} is {p.W}x{p.H}"));
        }
    }

    [Fact]
    public void APersonIsMatchedToABustOfTheirSexAndAgeBand()
    {
        List<BankPiece> bank = FaceBank.Parse(File.ReadAllText(BankPath("cheonwon")), Book.Value);
        for (int seed = 1; seed <= 40; seed++)
        {
            bool male = seed % 2 == 0;
            int age = 20 + seed * 47 % 50;
            FaceChoice choice = FaceComposer.Choose(Book.Value, Subject("core:culture/cheonwon", male, age, seed));
            int best = FaceBank.Best(bank, choice, age, seed);
            Assert.True(best >= 0);
            Assert.Equal(!male, bank[best].Female);
            Assert.Equal(FaceBank.AgeBand(age), bank[best].Age);
        }
    }

    [Fact]
    public void MatchingIsStableAndSpreadsLookalikesOverSeveralBusts()
    {
        List<BankPiece> bank = FaceBank.Parse(File.ReadAllText(BankPath("cheonwon")), Book.Value);
        FaceChoice choice = FaceComposer.Choose(Book.Value, Subject("core:culture/cheonwon", male: false, age: 24, seed: 9));
        Assert.Equal(FaceBank.Best(bank, choice, 24, 77), FaceBank.Best(bank, choice, 24, 77));
        var picked = new HashSet<int>();
        for (int seed = 0; seed < 50; seed++)
        {
            picked.Add(FaceBank.Best(bank, choice, 24, seed));
        }

        Assert.True(picked.Count >= 2, "one look always maps to the same bust");
    }

    [Fact]
    public void ABankWithoutThePersonsSexGivesNoMatch()
    {
        const string json = "{\"pieces\":{\"f00\":{\"x\":1,\"y\":1,\"w\":64,\"h\":80,\"tags\":{\"sex\":\"f\",\"age\":\"young\",\"hairColour\":\"black\",\"hair\":\"long\",\"skin\":\"#F6DCC4\"}}}}";
        List<BankPiece> bank = FaceBank.Parse(json, Book.Value);
        Assert.Single(bank);
        FaceChoice man = FaceComposer.Choose(Book.Value, Subject("core:culture/cheonwon", male: true, age: 30, seed: 4));
        Assert.Equal(-1, FaceBank.Best(bank, man, 30, 1));
    }

    [Fact]
    public void EveryPortraitHairStyleHasAChibiHairRow()
    {
        using var atlas = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoPaths.RepoRoot, "client", "assets", "sprites", "atlas.json")));
        System.Text.Json.JsonElement commanders = atlas.RootElement.GetProperty("commanders");
        System.Text.Json.JsonElement hairOf = commanders.GetProperty("hairOf");
        System.Text.Json.JsonElement rows = commanders.GetProperty("hairRows");
        foreach (Culture culture in Content.Value.Cultures)
        {
            FaceStyle style = Book.Value.Style(culture.Id.Value);
            foreach (string hair in style.HairMen.Concat(style.HairWomen).Where(h => h != "crest"))
            {
                Assert.True(hairOf.TryGetProperty(hair, out System.Text.Json.JsonElement part), $"{culture.Id}: no chibi hair for '{hair}'");
                Assert.True(rows.TryGetProperty(part.GetString()!, out _), $"{culture.Id}: no commanders row for '{part.GetString()}'");
            }
        }
    }

    [Fact]
    public void EveryPortraitBeardHasAChibiBeardRow()
    {
        using var atlas = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoPaths.RepoRoot, "client", "assets", "sprites", "atlas.json")));
        System.Text.Json.JsonElement commanders = atlas.RootElement.GetProperty("commanders");
        System.Text.Json.JsonElement beardOf = commanders.GetProperty("beardOf");
        System.Text.Json.JsonElement rows = commanders.GetProperty("beardRows");
        Assert.True(commanders.GetProperty("bareRow").GetInt32() >= 0);
        foreach (Culture culture in Content.Value.Cultures)
        {
            foreach (string beard in Book.Value.Style(culture.Id.Value).Beards.Where(b => b is not ("none" or "stubble")))
            {
                Assert.True(beardOf.TryGetProperty(beard, out System.Text.Json.JsonElement part), $"{culture.Id}: no chibi beard for '{beard}'");
                Assert.True(rows.TryGetProperty(part.GetString()!, out _), $"{culture.Id}: no commanders row for '{part.GetString()}'");
            }
        }
    }
    [Fact]
    public void AChosenCommanderKeepsTheSamePaintingAfterIllnessAndBirthdays()
    {
        List<BankPiece> bank = FaceBank.Parse(File.ReadAllText(BankPath("amanagi")), Book.Value);
        int pick = bank.FindIndex(p => p.Name == "m90");
        Assert.True(pick >= 0);
        FaceSubject editor = Subject("core:culture/amanagi", true, 20, 3) with { Plain = true };
        var variants = Assert.IsType<int[]>(FaceBank.LooksFor(Book.Value, bank, editor, pick));
        for (int g = 0; g < Looks.GeneCount; g++)
            editor.Looks.SetBoth((LookGene)g, variants[g]);
        foreach (int age in new[] { 20, 21, 36, 60 })
        {
            FaceSubject general = editor with { Age = age, Blood = ["comely", "sickly"], Plain = false, Armoured = true };
            FaceChoice match = FaceSubjects.PortraitChoice(Book.Value, general, editor.Age);
            Assert.Equal(pick, FaceBank.Best(bank, match, editor.Age, FaceBank.SeedOf(general.Looks)));
        }
    }

    [Fact]
    public void EveryBustPickedByHandHasLooksThatTheWorldMatchesToIt()
    {
        List<BankPiece> bank = FaceBank.Parse(File.ReadAllText(BankPath("amanagi")), Book.Value);
        var missed = new List<string>();
        foreach ((bool male, int age) in new[] { (true, 22), (false, 22), (true, 40), (false, 60) })
        {
            FaceSubject template = Subject("core:culture/amanagi", male, age, 1) with { Plain = true };
            string band = FaceBank.AgeBand(age);
            for (int i = 0; i < bank.Count; i++)
            {
                if (bank[i].Female == male || bank[i].Age != band)
                {
                    continue;
                }

                int[]? variants = FaceBank.LooksFor(Book.Value, bank, template, i);
                if (variants is null)
                {
                    missed.Add(bank[i].Name);
                    continue;
                }

                var looks = new Looks();
                for (int g = 0; g < Looks.GeneCount; g++)
                {
                    looks.SetBoth((LookGene)g, variants[g]);
                }

                FaceChoice choice = FaceComposer.Choose(Book.Value, template with { Looks = looks });
                Assert.Equal(i, FaceBank.Best(bank, choice, age, FaceBank.SeedOf(looks)));
            }
        }

        Assert.True(missed.Count == 0, "no looks found for " + string.Join(", ", missed));
    }
}
