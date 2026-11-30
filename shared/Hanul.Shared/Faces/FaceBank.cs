using Hanul.Sim.Campaign.People;
using System.Text.Json;

namespace Hanul.Shared.Faces;

/// <summary>
/// One painted bust of a culture's portrait bank and the look it was ordered with (tools/higgsfield/bank.py): the
/// tags a person's genes are matched against.
/// </summary>
public sealed record BankPiece(string Name, bool Female, string Age, string Hair, Rgb HairColour, Rgb Skin, string Beard)
{
    /// <summary>Where the piece sits in the bank atlas.</summary>
    public int X { get; init; }

    public int Y { get; init; }

    public int W { get; init; }

    public int H { get; init; }
}

/// <summary>
/// Picks the painted bust that best fits a grown person's genes, so painted faces still follow the blood: the same
/// sex and age band, then the hair style, hair colour, skin and beard the genes show. Among equally good pieces the
/// seed (a person id) chooses, so a court is not one face repeated.
/// </summary>
public static class FaceBank
{
    /// <summary>
    /// The pieces of a bank atlas's JSON (pieces with x, y, w, h and tags), in name order; hair colours are named and
    /// turned into colours by the face book.
    /// </summary>
    public static List<BankPiece> Parse(string json, FaceBook book)
    {
        ArgumentNullException.ThrowIfNull(book);
        using JsonDocument doc = JsonDocument.Parse(json);
        var pieces = new List<BankPiece>();
        foreach (JsonProperty entry in doc.RootElement.GetProperty("pieces").EnumerateObject().OrderBy(e => e.Name, StringComparer.Ordinal))
        {
            JsonElement p = entry.Value;
            if (!p.TryGetProperty("tags", out JsonElement tags))
            {
                continue;
            }

            string Tag(string name, string fallback) => tags.TryGetProperty(name, out JsonElement v) ? v.GetString() ?? fallback : fallback;
            pieces.Add(new BankPiece(entry.Name, Tag("sex", "f") == "f", Tag("age", "young"), Tag("hair", "long"),
                Rgb.Hex(book.HairColour(Tag("hairColour", "black"))), Rgb.Hex(Tag("skin", "#E8BC90")), Tag("beard", "none"))
            {
                X = p.GetProperty("x").GetInt32(),
                Y = p.GetProperty("y").GetInt32(),
                W = p.GetProperty("w").GetInt32(),
                H = p.GetProperty("h").GetInt32(),
            });
        }

        return pieces;
    }

    /// <summary>The age band of the bank for an age in years: young, mature or elder.</summary>
    public static string AgeBand(int age) => age < 35 ? "young" : age < 50 ? "mature" : "elder";

    /// <summary>The index of the best piece, or -1 when the bank has none of the person's sex.</summary>
    public static int Best(IReadOnlyList<BankPiece> bank, FaceChoice choice, int age, int seed)
    {
        ArgumentNullException.ThrowIfNull(bank);
        ArgumentNullException.ThrowIfNull(choice);
        string band = AgeBand(age);
        var scores = new int[bank.Count];
        int top = int.MinValue;
        for (int i = 0; i < bank.Count; i++)
        {
            scores[i] = bank[i].Female == choice.Female ? ScoreOf(bank[i], choice, band) : int.MinValue;
            top = Math.Max(top, scores[i]);
        }

        if (top == int.MinValue)
        {
            return -1;
        }

        // a near tie still counts as a tie, so similar people spread over the near-best pieces
        var best = new List<int>();
        for (int i = 0; i < bank.Count; i++)
        {
            if (scores[i] != int.MinValue && scores[i] >= top - 6)
            {
                best.Add(i);
            }
        }

        return best[(int)((uint)seed % (uint)best.Count)];
    }

    /// <summary>
    /// The tie-break seed of a person's looks: every gene they show, so changing any feature (even one the bank has no
    /// tag for) can move them to another near-best bust, and two people with the same face (identical twins) share it.
    /// </summary>
    public static int SeedOf(Looks looks)
    {
        ArgumentNullException.ThrowIfNull(looks);
        uint hash = 2166136261;
        for (int g = 0; g < Looks.GeneCount; g++)
        {
            hash = (hash ^ (uint)looks.Shown((LookGene)g)) * 16777619;
        }

        return (int)(hash & 0x7FFFFFFF);
    }

    /// <summary>
    /// Looks (one chosen variant per gene) under which a person like the template is matched to the given bust, so a
    /// face picked from the bank by hand is the face the world draws; null when none is found within the tries.
    /// </summary>
    public static int[]? LooksFor(FaceBook book, IReadOnlyList<BankPiece> bank, FaceSubject template, int index, int tries = 20000)
    {
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(bank);
        ArgumentNullException.ThrowIfNull(template);
        var random = new Random(index * 7919 + 17);
        var variants = new int[Looks.GeneCount];
        for (int attempt = 0; attempt < tries; attempt++)
        {
            var looks = new Looks();
            for (int g = 0; g < Looks.GeneCount; g++)
            {
                variants[g] = random.Next(Looks.VariantCount);
                looks.SetBoth((LookGene)g, variants[g]);
            }

            FaceChoice choice = FaceComposer.Choose(book, template with { Looks = looks });
            if (Best(bank, choice, template.Age, SeedOf(looks)) == index)
            {
                return (int[])variants.Clone();
            }
        }

        return null;
    }

    private static int ScoreOf(BankPiece piece, FaceChoice choice, string band)
    {
        int score = piece.Age == band ? 40 : band == "elder" || piece.Age == "elder" ? -40 : 0;
        score += piece.Hair == choice.Hair ? 12 : 0;
        score += band == "elder" ? 0 : 10 - Math.Min(10, Distance(piece.HairColour, choice.HairColour) / 12);
        score += 8 - Math.Min(8, Distance(piece.Skin, choice.Skin) / 10);
        if (!choice.Female)
        {
            bool bearded = choice.Beard is not ("none" or "stubble");
            bool pieceBearded = piece.Beard is not ("none" or "stubble");
            score += bearded == pieceBearded ? 6 : 0;
        }

        return score;
    }

    private static int Distance(Rgb a, Rgb b) => Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
}
