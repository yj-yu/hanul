using System.Text.RegularExpressions;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Every sound the client names must be a file it ships: a missing one plays nothing and only warns, so a typo or a
/// sound that was never added goes unnoticed (drop_004, drums, fanfare and jingles_NES03 did).
/// </summary>
public sealed partial class ClientSoundTests
{
    private static string SoundDir => Path.Combine(RepoPaths.RepoRoot, "client", "assets", "audio", "kenney");

    private static string MusicDir => Path.Combine(RepoPaths.RepoRoot, "client", "assets", "audio", "music");

    [Fact]
    public void EverySoundTheClientNamesIsShipped()
    {
        var missing = new List<string>();
        foreach (string file in Directory.EnumerateFiles(Path.Combine(RepoPaths.RepoRoot, "client", "src"), "*.cs", SearchOption.AllDirectories))
        {
            bool insideGameAudio = Path.GetFileName(file) == "GameAudio.cs";
            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                foreach (string name in Wanted(lines[i], insideGameAudio))
                {
                    if (!File.Exists(Path.Combine(name.StartsWith("music:", StringComparison.Ordinal) ? MusicDir : SoundDir, name.Replace("music:", string.Empty, StringComparison.Ordinal) + ".ogg")))
                    {
                        missing.Add($"{Path.GetFileName(file)}:{i + 1} {name}");
                    }
                }
            }
        }

        Assert.True(missing.Count == 0, "sounds named but not shipped: " + string.Join(", ", missing));
    }

    [Fact]
    public void TheScanFindsEveryFormOfCall()
    {
        Assert.Equal(new[] { "a", "b" }, Wanted("GameAudio.Play(x ? \"a\" : \"b\", -2f);"));
        Assert.Equal(new[] { "step0", "step1" }, Wanted("GameAudio.PlayOneOf(\"step\", 2, -6f, 120, 0.1f, first: 0);"));
        Assert.Equal(new[] { "cloth1", "cloth2" }, Wanted("GameAudio.PlayOneOf(\"cloth\", 2, -4f);"));
        Assert.Equal(new[] { "click_001", "click_002" }, Wanted("GameAudio.PlayInterface(\"click\", 2, -8f);"));
        Assert.Equal(new[] { "music:theme" }, Wanted("GameAudio.PlayMusic(\"theme\");"));
    }

    [Fact]
    public void TheScanFindsMusicWithExplicitVolumeAndInternalUiSounds()
    {
        Assert.Equal(new[] { "music:title_theme" }, Wanted("GameAudio.PlayMusic(\"title_theme\", -8f);"));
        Assert.Equal(new[] { "music:theme" }, Wanted("GameAudio.PlayMusic( \"theme\" , volumeDb: -12f);"));
        Assert.Equal(new[] { "click_003" }, Wanted("Play(\"click_003\", -20f, 180);", insideGameAudio: true));
        Assert.Empty(Wanted("Play(\"unrelated\");"));
        Assert.Empty(Wanted("player.Play(\"animation\");", insideGameAudio: true));
    }

    [Fact]
    public void MapMarchOrderConfirmsInputWithoutManufacturingFootsteps()
    {
        string source = File.ReadAllText(Path.Combine(RepoPaths.RepoRoot,
            "client", "src", "Campaign", "CampaignScene.MarchPreview.cs")).Replace("\r\n", "\n");
        string order = source.Split("private bool OrderMapMarch(int armyId, int target, int via = -1)", StringSplitOptions.None)[1]
            .Split("private bool DrawPendingArmyRoute", StringSplitOptions.None)[0];
        string[] submission = order.Split("_run!.March(armyId, World.RegionData(target).Id, via >= 0 ? World.RegionData(via).Id : null);", StringSplitOptions.None);

        // The cue acknowledges a queued order, not physical movement. Rejected orders stay silent.
        Assert.Equal(2, submission.Length);
        string before = submission[0];
        Assert.Contains("if (!CanPreviewArmy(army))", before);
        Assert.Contains("if ((uint)target >= (uint)World.RegionCount || !MapKnowsRegion(target) || !PlanPreview(army!, target, via, refresh: true))", before);
        Assert.Equal(2, before.Split("return false;", StringSplitOptions.None).Length - 1);
        Assert.DoesNotContain("GameAudio.", before);
        Assert.Equal("GameAudio.UiConfirm();\n        return true;\n    }", submission[1].Trim());
    }

    private static IEnumerable<string> Wanted(string line, bool insideGameAudio = false)
    {
        // GameAudio itself calls Play without qualifying its own method (e.g. UiConfirm).
        // Do not treat unrelated Play methods elsewhere as audio asset references.
        if (insideGameAudio)
        {
            line = InternalPlay().Replace(line, "GameAudio.Play(");
        }

        foreach (Match m in OneOf().Matches(line))
        {
            int count = int.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
            int first = m.Groups[3].Success ? int.Parse(m.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture) : 1;
            for (int n = first; n < first + count; n++)
            {
                yield return m.Groups[1].Value + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        foreach (Match m in Interface().Matches(line))
        {
            int count = int.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
            for (int n = 1; n <= count; n++)
            {
                yield return $"{m.Groups[1].Value}_{n:000}";
            }
        }

        foreach (Match m in Music().Matches(line))
        {
            yield return "music:" + m.Groups[1].Value;
        }

        // Play(...): every quoted word in its first argument, so both arms of a choice are checked.
        foreach (Match m in PlayCall().Matches(line))
        {
            foreach (Match word in Quoted().Matches(m.Groups[1].Value))
            {
                yield return word.Groups[1].Value;
            }
        }
    }

    [GeneratedRegex("""GameAudio\.PlayOneOf\("(\w+)",\s*(\d+)[^;]*?(?:first:\s*(\d+))?\)""")]
    private static partial Regex OneOf();

    [GeneratedRegex("""GameAudio\.PlayInterface\("(\w+)",\s*(\d+)""")]
    private static partial Regex Interface();

    [GeneratedRegex("""GameAudio\.PlayMusic\(\s*"(\w+)"\s*(?:,|\))""")]
    private static partial Regex Music();

    [GeneratedRegex(@"(?<![\w.])Play\(")]
    private static partial Regex InternalPlay();

    [GeneratedRegex("""GameAudio\.Play\(((?:[^,()"]|"[^"]*"|\([^()]*\))*)""")]
    private static partial Regex PlayCall();

    [GeneratedRegex("\"(\\w+)\"")]
    private static partial Regex Quoted();
}
