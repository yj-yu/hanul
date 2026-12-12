using Hanul.Client.Campaign;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class FieldDepartureFeedbackTests
{
    [Theory]
    [InlineData(false, false, false, false, false)]
    [InlineData(false, false, false, true, false)]
    [InlineData(false, false, true, false, true)]
    [InlineData(false, false, true, true, false)]
    [InlineData(false, true, false, false, true)]
    [InlineData(false, true, false, true, true)]
    [InlineData(false, true, true, false, true)]
    [InlineData(false, true, true, true, true)]
    [InlineData(true, false, false, false, true)]
    [InlineData(true, false, false, true, true)]
    [InlineData(true, false, true, false, true)]
    [InlineData(true, false, true, true, true)]
    [InlineData(true, true, false, false, true)]
    [InlineData(true, true, false, true, true)]
    [InlineData(true, true, true, false, true)]
    [InlineData(true, true, true, true, true)]
    public void OnlyLandDeparturesUseUiConfirmation(
        bool fromSea, bool toSea, bool seaTerrain, bool tidalTerrain, bool sailing)
    {
        FieldDepartureFeedback feedback = FieldDepartureFeedback.ForExit(fromSea, toSea, seaTerrain, tidalTerrain);
        Assert.Equal(sailing, feedback.Sailing);
        Assert.Equal(!sailing, feedback.PlayUiConfirm);
    }

    [Fact]
    public void DepartureConfirmsOnlyInsideAcceptedLandCallback()
    {
        string source = File.ReadAllText(Path.Combine(RepoPaths.RepoRoot,
            "client", "src", "Campaign", "FieldView.Departure.cs")).Replace("\r\n", "\n");
        string[] methods = source.Split("private void StartFieldRide(", StringSplitOptions.None);
        Assert.Equal(2, methods.Length);
        string[] parts = methods[1].Split("private static void StepPausedField(", StringSplitOptions.None);
        Assert.Equal(2, parts.Length);
        string[] callback = parts[0].Split("run.RequestTravel(exit.Region, cliffPath, () =>", StringSplitOptions.None);
        Assert.Equal(2, callback.Length);
        Assert.DoesNotContain("GameAudio.", callback[0]);
        string[] accepted = callback[1].Split("if (hero.TravelTo != exit.Region || cliffPath)\n                return;",
            StringSplitOptions.None);
        Assert.Equal(2, accepted.Length);
        Assert.Contains("StepPausedField(run);", accepted[0]);
        Assert.DoesNotContain("GameAudio.", accepted[0]);
        Assert.Contains("FieldDepartureFeedback feedback = DepartureFeedback(world, exit);", accepted[1]);
        Assert.Contains("Toast(feedback.Sailing", accepted[1]);
        Assert.EndsWith("if (feedback.PlayUiConfirm)\n            {\n                GameAudio.UiConfirm();\n            }\n        });\n    }",
            accepted[1].TrimEnd());
        Assert.DoesNotContain("GameAudio.", methods[0]);
        Assert.DoesNotContain("GameAudio.", parts[1]);
        Assert.DoesNotContain("\"footstep", source);
        Assert.Equal(2, source.Split("GameAudio.", StringSplitOptions.None).Length);
    }
}
