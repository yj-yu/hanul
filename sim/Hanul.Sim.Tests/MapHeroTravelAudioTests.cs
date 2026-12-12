using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>Guards solo travel command audio from the walking sound family.</summary>
public sealed class MapHeroTravelAudioTests
{
    [Fact]
    public void SoloMapTravelConfirmsOnlyAfterSubmissionWithoutFootsteps()
    {
        string source = File.ReadAllText(Path.Combine(RepoPaths.RepoRoot,
            "client", "src", "Campaign", "CampaignScene.cs")).Replace("\r\n", "\n");
        string map = source.Split("else if (mouse.ButtonIndex == MouseButton.Right && _selectedArmy < 0", StringSplitOptions.None)[1]
            .Split("if (_retirementDialog is { Visible: true } && @event is InputEventKey retirementKey)", StringSplitOptions.None)[0];
        string[] submitted = map.Split("run.RequestTravel(region, afterSubmit: () =>", StringSplitOptions.None);
        Assert.Equal(2, submitted.Length);
        foreach (string guard in new[] { "_run.AwaitingBattle is null", "_run.HeroMode", "World.MayTravel(rider)",
            "if (region >= 0)", "if (mouse.ShiftPressed)", "continuationOnly: true",
            "switch (World.TravelObstacle(rider, region))", "case null:" })
            Assert.Contains(guard, submitted[0]);
        string[] branches = submitted[1].Split("case \"seasonal_crossing\":", StringSplitOptions.None);
        Assert.Equal(2, branches.Length);
        Assert.Contains("run.Note(region == rider.Region", branches[0]);
        Assert.EndsWith("GameAudio.UiConfirm();\n                            });\n                            break;", branches[0].TrimEnd());
        Assert.Contains("case \"far\":", branches[1]);
        Assert.Contains("case \"here\":", branches[1]);
        Assert.Contains("default:", branches[1]);
        Assert.DoesNotContain("GameAudio.", submitted[0]);
        Assert.DoesNotContain("GameAudio.", branches[1]);
        Assert.DoesNotContain("\"footstep", map);
        Assert.Equal(2, map.Split("GameAudio.", StringSplitOptions.None).Length);
    }
}
