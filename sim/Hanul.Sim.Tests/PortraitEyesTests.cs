using Hanul.Shared.Faces;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>The eye finder that lets portraits blink finds the eyes of composed busts and nothing on an empty picture.</summary>
public sealed class PortraitEyesTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly Lazy<FaceBook> Book = new(() => FaceBook.Parse(File.ReadAllText(Path.Combine(RepoPaths.RepoRoot, "client", "assets", "faces", "faces.json"))));

    [Fact]
    public void TheFinderAgreesWithTheComposerOnMostComposedBusts()
    {
        int agree = 0;
        int total = 0;
        foreach (string id in new[] { "core:culture/cheonwon", "core:culture/eldmark", "core:culture/jargai" })
        {
            Culture culture = Content.Value.GetCulture(ContentId.Parse(id));
            for (int seed = 1; seed <= 12; seed++)
            {
                var random = new DeterministicRandom((ulong)seed);
                var looks = new Looks();
                for (int g = 0; g < Looks.GeneCount; g++)
                {
                    looks.SetBoth((LookGene)g, random.NextInt(Looks.VariantCount));
                }

                var subject = new FaceSubject { Looks = looks, Culture = id, Palette = FaceSubjects.PaletteOf(culture), Male = seed % 2 == 0, Age = 30 };
                FaceChoice choice = FaceComposer.Choose(Book.Value, subject);
                (int w, int h) = FaceComposer.SizeOf(Book.Value, choice);
                EyeBand drawn = Assert.NotNull(FaceComposer.EyesOf(Book.Value, choice));
                Assert.InRange(drawn.Y, h / 6, h * 6 / 10);
                Assert.True(drawn.X >= 0 && drawn.X + drawn.W <= w && drawn.H is >= 1 and <= 3);
                EyeBand? found = PortraitEyes.Find(FaceComposer.Compose(Book.Value, choice), w, h, choice.Skin);
                total++;
                if (found is { } band && Math.Abs(band.Y + band.H - drawn.Y - drawn.H) <= 2
                    && band.X < drawn.X + drawn.W && drawn.X < band.X + band.W)
                {
                    agree++;
                }
            }
        }

        Assert.True(agree * 2 >= total, $"the finder agreed with the composer on only {agree} of {total} busts");
    }

    [Fact]
    public void AnEmptyPictureHasNoEyes()
    {
        Assert.Null(PortraitEyes.Find(new byte[64 * 80 * 4], 64, 80, new Rgb(230, 190, 150)));
    }
}
