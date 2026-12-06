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

    [Theory]
    [InlineData(16, 16, 1023)]
    [InlineData(1 << 30, 16, 0)]
    [InlineData(16, 1 << 30, 0)]
    [InlineData(int.MaxValue, int.MaxValue, 0)]
    [InlineData(-16, 16, 0)]
    [InlineData(16, 0, 0)]
    public void InvalidDimensionsOrTruncatedBuffersHaveNoEyes(int width, int height, int bytes)
    {
        Assert.Null(PortraitEyes.Find(new byte[bytes], width, height, new Rgb(230, 190, 150)));
    }

    [Fact]
    public void AFaceWhoseLowestStrongRowHasOneGapStillGetsEyes()
    {
        // Two gaps high on the face and one lower down: the lower row wins with a single gap, which once left the
        // eye band empty and threw while the map drew the player's portrait.
        const int w = 64;
        const int h = 80;
        var skin = new Rgb(230, 190, 150);
        byte[] rgba = new byte[w * h * 4];
        void Put(int x, int y, Rgb c)
        {
            int i = (y * w + x) * 4;
            rgba[i] = c.R;
            rgba[i + 1] = c.G;
            rgba[i + 2] = c.B;
            rgba[i + 3] = 255;
        }

        for (int y = 10; y <= 60; y++)
        {
            for (int x = 20; x <= 44; x++)
            {
                Put(x, y, skin);
            }
        }

        var dark = new Rgb(30, 20, 20);
        Put(26, 20, dark);
        Put(36, 20, dark);
        Put(31, 26, dark);
        EyeBand? found = PortraitEyes.Find(rgba, w, h, skin);
        Assert.NotNull(found);
    }

    [Fact]
    public void ADarkFaceAboveBrightClothesStillGetsEyes()
    {
        // The middle of a painted bust is mostly its clothes, and a dark skin was once too dark for the first look at
        // it, so a quarter of the painted busts never blinked.
        const int w = 64;
        const int h = 80;
        byte[] rgba = new byte[w * h * 4];
        void Fill(int x0, int y0, int x1, int y1, Rgb c)
        {
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    int i = (y * w + x) * 4;
                    rgba[i] = c.R;
                    rgba[i + 1] = c.G;
                    rgba[i + 2] = c.B;
                    rgba[i + 3] = 255;
                }
            }
        }

        Fill(22, 14, 42, 40, new Rgb(100, 62, 40));
        Fill(4, 41, 60, 79, new Rgb(200, 150, 60));
        var dark = new Rgb(20, 12, 10);
        Fill(26, 26, 28, 26, dark);
        Fill(35, 26, 37, 26, dark);
        var hint = new Rgb(140, 90, 60);
        EyeBand? found = PortraitEyes.Find(rgba, w, h, hint);
        Assert.NotNull(found);
        Assert.InRange(found!.Value.Y + found.Value.H - 1, 25, 27);

        // Reused backing buffers may contain unrelated pixels after the declared image.
        byte[] padded = new byte[rgba.Length + 128];
        rgba.CopyTo(padded, 0);
        for (int i = rgba.Length; i < padded.Length; i += 4)
        {
            padded[i] = hint.R;
            padded[i + 1] = hint.G;
            padded[i + 2] = hint.B;
            padded[i + 3] = 255;
        }
        Assert.Equal(found, PortraitEyes.Find(padded, w, h, hint));
    }
}
