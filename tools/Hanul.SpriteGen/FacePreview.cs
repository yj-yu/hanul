using Hanul.Shared.Faces;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.SpriteGen;

/// <summary>
/// Contact sheets of composed faces for reviewing the face parts: the real people of a world (by culture), and
/// families of three generations to show that kin look alike. Not part of the build output.
/// </summary>
public static class FacePreview
{
    private const int Scale = 2;
    private const int Gap = 4;

    public static void Write(ContentDatabase content, string facesJson, string path, ulong seed)
    {
        FaceBook book = FaceBook.Parse(File.ReadAllText(facesJson));
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.WorldWar(content, seed));
        var rows = new List<List<FaceSubject>>();

        // One row per culture: its rulers, generals and courtiers as the world made them.
        foreach (Culture culture in content.Cultures.Take(4))
        {
            var row = world.People.Where(p => p.Culture == culture.Id && p.IsAlive).Take(14).Select(p => FaceSubjects.Of(world, p)).ToList();
            if (row.Count > 0)
            {
                rows.Add(row);
            }
        }

        // Families: two founders and their children, then a child's children with a stranger.
        var random = new DeterministicRandom(seed);
        foreach (Culture culture in content.Cultures)
        {
            Looks father = Founder(random);
            Looks mother = Founder(random);
            var row = new List<FaceSubject> { Subject(culture, father, true, 44, random), Subject(culture, mother, false, 40, random) };
            Looks? heir = null;
            for (int c = 0; c < 5; c++)
            {
                Looks child = Child(random, father, mother);
                heir ??= child;
                row.Add(Subject(culture, child, c % 2 == 0, 8 + c * 4, random));
            }

            Looks spouse = Founder(random);
            row.Add(Subject(culture, spouse, false, 26, random));
            for (int c = 0; c < 4; c++)
            {
                row.Add(Subject(culture, Child(random, heir!, spouse), c % 2 == 1, 6 + c * 3, random));
            }

            rows.Add(row);
        }

        int shown = Math.Max(book.Size, book.BustWidth) * Scale;
        int shownHigh = Math.Max(book.Size, book.BustHeight) * Scale;
        int cell = shown + Gap;
        int cellHigh = shownHigh + Gap;
        int width = rows.Max(r => r.Count) * cell + Gap;
        int height = rows.Count * cellHigh + Gap;
        var sheet = new Rgba[height, width];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                sheet[y, x] = new Rgba(20, 17, 32, 255);
            }
        }

        for (int r = 0; r < rows.Count; r++)
        {
            for (int c = 0; c < rows[r].Count; c++)
            {
                FaceChoice choice = FaceComposer.Choose(book, rows[r][c]);
                byte[] face = FaceComposer.Compose(book, choice);
                (int size, int high) = FaceComposer.SizeOf(book, choice);
                int step = shown / size;
                int ox = Gap + c * cell;
                int oy = Gap + r * cellHigh + (shownHigh - high * step);
                for (int y = 0; y < high * step; y++)
                {
                    for (int x = 0; x < shown; x++)
                    {
                        int i = ((y / step) * size + x / step) * 4;
                        sheet[oy + y, ox + x] = new Rgba(face[i], face[i + 1], face[i + 2], 255);
                    }
                }
            }
        }

        File.WriteAllBytes(path, PngWriter.Encode(sheet));
        Console.WriteLine($"wrote {path}: {rows.Sum(r => r.Count)} faces");
    }

    private static FaceSubject Subject(Culture culture, Looks looks, bool male, int age, DeterministicRandom random) => new()
    {
        Looks = looks,
        Culture = culture.Id.Value,
        Palette = FaceSubjects.PaletteOf(culture),
        Male = male,
        Age = age,
        Ruler = age > 40 && male && random.NextInt(2) == 0,
    };

    private static Looks Founder(DeterministicRandom random)
    {
        var looks = new Looks();
        for (int g = 0; g < Looks.GeneCount; g++)
        {
            looks.SetAllele((LookGene)g, 0, Looks.Make(random.NextInt(64), random.NextInt(4)));
            looks.SetAllele((LookGene)g, 1, Looks.Make(random.NextInt(64), random.NextInt(4)));
        }

        return looks;
    }

    private static Looks Child(DeterministicRandom random, Looks father, Looks mother)
    {
        var looks = new Looks();
        for (int g = 0; g < Looks.GeneCount; g++)
        {
            looks.SetAllele((LookGene)g, 0, father.Allele((LookGene)g, random.NextInt(2)));
            looks.SetAllele((LookGene)g, 1, mother.Allele((LookGene)g, random.NextInt(2)));
        }

        return looks;
    }
}
