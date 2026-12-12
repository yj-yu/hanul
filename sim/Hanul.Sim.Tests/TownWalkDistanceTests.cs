using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class TownWalkDistanceTests
{
    [Theory]
    [InlineData(15, 52f)]
    [InlineData(30, 52f)]
    [InlineData(60, 52f)]
    [InlineData(120, 52f)]
    [InlineData(30, 41.6f)]
    public void HeldDirectionMovesAtWorldSpeedAcrossFrameRates(int fps, float speed)
    {
        float distance = 0f;
        for (int frame = 0; frame < fps; frame++)
        {
            distance += TownWalkDistance.Step(speed, 1f / fps, 1f, heldDirection: true);
        }

        Assert.InRange(distance, speed - 0.001f, speed + 0.001f);
    }

    [Theory]
    [InlineData(0.1f, 2.5f, 2.5f)]
    [InlineData(0.025f, 8f, 1.3f)]
    [InlineData(0.1f, 0.25f, 0.25f)]
    [InlineData(0.1f, 0f, 0f)]
    public void ClickMovementNeverOvershoots(float delta, float remaining, float expected)
    {
        float distance = TownWalkDistance.Step(52f, delta, remaining, heldDirection: false);
        Assert.InRange(distance, expected - 0.0001f, expected + 0.0001f);
    }

    [Theory]
    [InlineData(1f, 40f, 4f)]
    [InlineData(0.5f, 16f, 4f)]
    [InlineData(0.2f, 6f, 4f)]
    [InlineData(1f, 2.5f, 2.5f)]
    [InlineData(1f, 0.25f, 0.25f)]
    public void LongFrameClickStepsStayWithinCollisionBudgetAndWaypoint(float delta, float remaining, float expected)
    {
        Assert.Equal(expected, TownWalkDistance.Step(52f, delta, remaining, heldDirection: false));
    }

    [Theory]
    [InlineData(15)]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(120)]
    public void ClickMovementMaintainsNormalWalkingSpeed(int fps)
    {
        float distance = 0f;
        for (int frame = 0; frame < fps; frame++)
        {
            distance += TownWalkDistance.Step(52f, 1f / fps, 100f - distance, heldDirection: false);
        }

        Assert.InRange(distance, 51.999f, 52.001f);
    }

    [Theory]
    [InlineData(52f, 5.2f)]
    [InlineData(104f, 10.4f)]
    [InlineData(208f, 20.8f)]
    public void HeldInputSurvivesEveryCollisionSubstepInOneFrame(float speed, float expected)
    {
        float timeLeft = 0.1f;
        float remaining = 1f;
        float total = 0f;
        int substeps = 0;
        while (timeLeft > 0f)
        {
            float stepTime = Math.Min(timeLeft, 4f / speed);
            float distance = TownWalkDistance.Step(speed, stepTime, remaining, heldDirection: true);
            if (distance <= 0f)
            {
                break;
            }

            Assert.InRange(distance, 0f, 4.0001f);
            total += distance;
            remaining = TownWalkDistance.RemainingAfterStep(remaining, distance, heldDirection: true);
            timeLeft -= stepTime;
            Assert.True(++substeps <= 10);
        }

        Assert.InRange(total, expected - 0.0001f, expected + 0.0001f);
        Assert.Equal(1f, remaining);
    }

    [Fact]
    public void ClickWaypointStillExpiresAfterItsLastCollisionSubstep()
    {
        float remaining = TownWalkDistance.RemainingAfterStep(6.5f, 4f, heldDirection: false);
        Assert.Equal(2.5f, remaining);
        float distance = TownWalkDistance.Step(208f, 0.1f, remaining, heldDirection: false);
        Assert.Equal(2.5f, distance);
        remaining = TownWalkDistance.RemainingAfterStep(remaining, distance, heldDirection: false);
        Assert.Equal(0f, remaining);
        Assert.Equal(0f, TownWalkDistance.Step(208f, 0.1f, remaining, heldDirection: false));
    }

    [Fact]
    public void TownCollisionLoopKeepsHeldDirectionActive()
    {
        string source = File.ReadAllText(Path.Combine(RepoPaths.RepoRoot, "client", "src", "Campaign", "TownView.cs"));
        Assert.Contains("targetLeft = TownWalkDistance.RemainingAfterStep(targetLeft, distance, heldDirection);", source);
    }

    [Fact]
    public void TownMovementStopsUnderLocalCardsAndCampaignOverlays()
    {
        string source = File.ReadAllText(Path.Combine(RepoPaths.RepoRoot, "client", "src", "Campaign", "TownView.cs"))
            .Replace("\r\n", "\n");
        const string start = "public override void _Process(double delta)";
        const string end = "private float Hour";
        string process = source.Split(start, StringSplitOptions.None)[1].Split(end, StringSplitOptions.None)[0];

        Assert.Contains("_moving = false;\n        bool canWalk = !InnOpen && AcceptsWorldInput;", process);
        Assert.Contains("if (Inside)\n        {\n            if (canWalk)\n            {\n                MoveInside((float)delta);", process);
        Assert.Contains("else if (canWalk)\n        {\n            MoveHero((float)delta);", process);
        Assert.DoesNotContain("ClearWalk();", process);
        Assert.Contains("MoveNpcs((float)delta);", process);
        Assert.Contains("UpdateSpatialTown(at, hour, (float)delta);", process);
    }

    [Fact]
    public void IndoorAndOutdoorWalkingShareQuietDistanceDrivenFootfalls()
    {
        string root = Path.Combine(RepoPaths.RepoRoot, "client", "src", "Campaign");
        string town = File.ReadAllText(Path.Combine(root, "TownView.cs")).Replace("\r\n", "\n");
        string interior = File.ReadAllText(Path.Combine(root, "TownView.Interior.cs")).Replace("\r\n", "\n");
        string outsideMove = town.Split("private void MoveHero(float delta)", StringSplitOptions.None)[1]
            .Split("private void AdvanceTownStride", StringSplitOptions.None)[0];
        string insideMove = interior.Split("private void MoveInside(float delta)", StringSplitOptions.None)[1]
            .Split("private void UpdateRoomActionCaption", StringSplitOptions.None)[0];
        Assert.Contains("float distance = travelled.Length();", outsideMove);
        Assert.Contains("float distance = step.Length();", insideMove);
        Assert.Contains("if (_moving)\n        {\n            FaceHero(travelled);\n            AdvanceTownStride(distance);", outsideMove);
        Assert.Contains("if (_moving)\n            {\n                FaceHero(step);\n                AdvanceTownStride(distance);", insideMove);
        Assert.DoesNotContain("_walked =", insideMove);
        string stride = town.Split("private void AdvanceTownStride(float distance)", StringSplitOptions.None)[1]
            .Split("private int Index", StringSplitOptions.None)[0];
        Assert.Contains("FieldStepCadence.Advance(ref _walked, distance, onLand: true)", stride);
        Assert.Contains("GameAudio.PlayOneOf(\"footstep0\", 4, -28f, 180, 0.06f, first: 0)", stride);
    }

    [Fact]
    public void PavingConfirmsWithoutUsingWalkingCooldown()
    {
        string source = File.ReadAllText(Path.Combine(RepoPaths.RepoRoot,
            "client", "src", "Campaign", "TownView.Builder.cs")).Replace("\r\n", "\n");
        string act = source.Split("private void Act(bool primary)", StringSplitOptions.None)[1]
            .Split("private void Demolish()", StringSplitOptions.None)[0];
        Assert.Contains("if (_run is null || _plan is null || !_plan.InBounds(_cursor.X, _cursor.Y))", act);
        string paving = act.Split("if (_paving)", StringSplitOptions.None)[1]
            .Split("if (!primary)", StringSplitOptions.None)[0];
        string[] submission = paving.Split("_run.PaveInTown(_region, _cursor.X, _cursor.Y, lay);", StringSplitOptions.None);
        Assert.Equal(2, submission.Length);
        Assert.Contains("bool lay = primary;", submission[0]);
        Assert.Contains("if (world.PaveObstacle(player, _region, _cursor.X, _cursor.Y, lay) is { } why)\n            {\n                Refuse(why);\n                return;\n            }", submission[0]);
        Assert.DoesNotContain("GameAudio.", submission[0]);
        Assert.DoesNotContain("\"footstep", paving);
        Assert.DoesNotContain("AdvanceTownStride(", paving);
        Assert.DoesNotContain("_walked", paving);
        Assert.Equal("if (lay)\n            {\n                GameAudio.UiConfirm();\n            }\n            else\n            {\n                GameAudio.Play(\"cloth1\", -12f, 60);\n            }\n            _recheck = 0.05;\n            return;\n        }", submission[1].Trim());
    }

    [Fact]
    public void LongFrameDoesNotProduceALargeHeldKeyCollisionStep()
    {
        Assert.Equal(4f, TownWalkDistance.Step(52f, 1f, 1f, heldDirection: true));
        Assert.Equal(0f, TownWalkDistance.Step(52f, 0f, 1f, heldDirection: true));
        Assert.Equal(0f, TownWalkDistance.Step(52f, 0.1f, 0f, heldDirection: true));
    }
}
