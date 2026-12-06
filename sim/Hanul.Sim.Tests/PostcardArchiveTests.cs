using System.Text.Json;
using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class PostcardArchiveTests
{
    [Fact]
    public void LockedNewestCaptionDoesNotHideOlderPostcards()
    {
        string directory = Directory.CreateTempSubdirectory().FullName;
        try
        {
            WriteCard(directory, "001");
            WriteCard(directory, "002");
            WriteCard(directory, "003");
            using var locked = File.Open(Path.Combine(directory, "003.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            var errors = new List<Exception>();
            var cards = PostcardArchive.Recent(directory, errors.Add);
            Assert.Equal(new[] { "002", "001" }, cards.Select(card => card.Caption.Place));
            Assert.IsAssignableFrom<IOException>(Assert.Single(errors));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void DamagedAndUnpairedCaptionsDoNotConsumeTheTwelveCardLimit()
    {
        string directory = Directory.CreateTempSubdirectory().FullName;
        try
        {
            for (int i = 1; i <= 14; i++)
            {
                WriteCard(directory, $"{i:000}");
            }
            WriteCard(directory, "015");
            File.Delete(Path.Combine(directory, "015.png"));
            WriteCard(directory, "016");
            File.WriteAllText(Path.Combine(directory, "016.json"), "{");
            WriteCard(directory, "017");
            File.WriteAllText(Path.Combine(directory, "017.json"), """{"Place":"","Date":"day 1"}""");
            WriteCard(directory, "018");
            File.WriteAllText(Path.Combine(directory, "018.json"), """{"Place":"018","Date":"day 1"}""");

            var cards = PostcardArchive.Recent(directory);
            Assert.Equal(new[] { "018" }.Concat(Enumerable.Range(4, 11).Reverse().Select(i => $"{i:000}")),
                cards.Select(card => card.Caption.Place));
            Assert.Null(cards[0].Caption.Region);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("001.png", "001.png", false)]
    [InlineData("001.png", "002.png", true)]
    [InlineData("001.png", "001.PNG", true)]
    [InlineData(null, "002.png", true)]
    [InlineData("001.png", null, false)]
    [InlineData("001.png", "", false)]
    public void OnlyADifferentPostcardNeedsReload(string? displayed, string? requested, bool changed)
    {
        Assert.Equal(changed, PostcardArchive.SelectionChanged(displayed, requested));
    }

    private static void WriteCard(string directory, string name)
    {
        File.WriteAllText(Path.Combine(directory, name + ".json"),
            JsonSerializer.Serialize(new PostcardArchive.Caption(name, "day 1", "core:region/test")));
        // The index checks pairing; decoding the image belongs to the client.
        File.WriteAllBytes(Path.Combine(directory, name + ".png"), Array.Empty<byte>());
    }
}
