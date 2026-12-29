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
        string floor = ClientSource.CampaignMethod("TownView.cs",
            "private Vector2 WalkOnTownFloor(Vector2 move, float speed, float delta, bool heldDirection, bool inside,");
        Assert.Contains("bool follow = !inside && !heldDirection && FollowingResident;", floor);
        Assert.Contains("while (timeLeft > 0f && (heldDirection || targetLeft > 0f))", floor);
        Assert.Contains("float stepTime = Math.Min(timeLeft, 4f / speed);", floor);
        Assert.Contains("float distance = TownWalkDistance.Step(speed, stepTime, targetLeft, heldDirection);", floor);
        const string collision = "\n            if (inside ? !RoomBlocked(next) : !HeroBlocked(next))\n            {\n                _hero = next;";
        Assert.Contains("Vector2 next = _hero + new Vector2(step.X, 0f);" + collision, floor);
        Assert.Contains("next = _hero + new Vector2(0f, step.Y);" + collision, floor);
        Assert.Contains("if (_hero == previous)\n            {\n                break;", floor);
        Assert.Contains("targetLeft = TownWalkDistance.RemainingAfterStep(targetLeft, distance, heldDirection);", floor);

        // A resident can turn mid-frame. Ordinary street walks must continue straight.
        Assert.Contains("previousLegs = 0f;", floor);
        Assert.Contains("Vector2 legStart = _hero;", floor);
        Assert.Contains("timeLeft -= targetLeft == 0f ? distance / speed : stepTime;", floor);
        Assert.Contains("if (targetLeft > 0f || timeLeft <= 0f || _walkPath.Count < 2\n                || !_hero.IsEqualApprox(_walkPath[0])) continue;", floor);
        Assert.Contains("if (!follow && (inside || heldDirection || !ContinueStraight(legStart, direction))) break;", floor);
        Assert.Contains("_walkPath.RemoveAt(0);\n            previousLegs += legStart.DistanceTo(_hero);\n            legStart = _hero;", floor);
        Assert.Contains("return _hero - legStart;", floor);
        Assert.DoesNotContain("AdvanceTownStride(", floor);
    }

    [Fact]
    public void TownMovementStopsUnderLocalCardsAndCampaignOverlays()
    {
        string source = File.ReadAllText(Path.Combine(RepoPaths.RepoRoot, "client", "src", "Campaign", "TownView.cs"));
        Assert.Contains("public bool InnOpen => _card is { Visible: true } || _counterCard is { Visible: true };", source);
        Assert.Contains("private bool AcceptsWorldInput => !RestingInTown && WorldInputBlocked?.Invoke() != true;", source);
        string process = ClientSource.CampaignMethod("TownView.cs", "public override void _Process(");

        Assert.Contains("_moving = false;\n        bool canWalk = !InnOpen && AcceptsWorldInput;", process);
        Assert.Contains("if (Inside)\n        {\n            MoveShiftPartner((float)delta);\n            if (canWalk) MoveInside((float)delta);", process);
        Assert.Contains("if (canWalk)\n                {\n                    StepStreetOutside((float)delta);\n                    StepTableWalk((float)delta);", process);
        Assert.Contains("else if (canWalk)\n        {\n            MoveHero((float)delta);", process);
        string[] lines = process.Split('\n');
        Assert.Single(lines, line => line.Contains("MoveInside(", StringComparison.Ordinal));
        Assert.Single(lines, line => line.Contains("MoveHero(", StringComparison.Ordinal));

        // Cards pause a route. Only a pending battle on the way home or an invalid sortie can cancel it.
        Assert.Equal(new[]
        {
            "if (WalkingHomeToRest && _run.AwaitingBattle != null) ClearWalk();",
            "if (_pausedSortie is { } trip && !CanContinue(trip)) ClearWalk();",
        }, lines.Where(line => line.Contains("ClearWalk(", StringComparison.Ordinal)).Select(line => line.Trim()).ToArray());
        Assert.DoesNotContain("_walkPath.Clear(", process);
        Assert.Contains("MoveNpcs((float)delta);", process);
        Assert.Contains("PresentTownFrame(delta);", process);
        string present = ClientSource.CampaignMethod("TownView.cs", "private void PresentTownFrame(");
        Assert.Contains("UpdateSpatialTown(at, hour, (float)delta);", present);
    }

    [Fact]
    public void IndoorAndOutdoorWalkingShareQuietDistanceDrivenFootfalls()
    {
        string outsideMove = ClientSource.CampaignMethod("TownView.cs", "private void MoveHero(");
        string insideMove = ClientSource.CampaignMethod("TownView.Interior.cs", "private void MoveInside(");
        Assert.Contains("Vector2 travelled = WalkOnTownFloor(move, speed, delta, keys != Vector2.Zero, false, out float previousLegs);", outsideMove);
        Assert.Contains("float distance = travelled.Length();\n        distance += previousLegs;\n        _moving = distance > 0.001f;", outsideMove);
        Assert.Contains("Vector2 step = WalkOnTownFloor(move, HeroSpeed, delta, heldDirection: keys != Vector2.Zero, inside: true);", insideMove);
        Assert.Contains("float distance = step.Length();\n            _moving = distance > 0.01f;", insideMove);
        Assert.Matches(@"if \(_moving\)\s*\{[^{}]*FaceHero\(travelled\);[^{}]*AdvanceTownStride\(distance\);", outsideMove);
        Assert.Matches(@"if \(_moving\)\s*\{[^{}]*FaceHero\(step\);[^{}]*AdvanceTownStride\(distance\);", insideMove);
        Assert.Single(outsideMove.Split('\n'), line => line.Contains("AdvanceTownStride(", StringComparison.Ordinal));
        Assert.Single(insideMove.Split('\n'), line => line.Contains("AdvanceTownStride(", StringComparison.Ordinal));
        Assert.DoesNotContain("_walked =", outsideMove);
        Assert.DoesNotContain("_walked =", insideMove);
        string stride = ClientSource.CampaignMethod("TownView.cs", "private void AdvanceTownStride(");
        Assert.Contains("_distanceFromLanding += distance;", stride);
        Assert.Contains("if (FieldStepCadence.Advance(ref _walked, distance, onLand: true))\n        {\n            GameAudio.PlayOneOf(\"footstep0\", 4, -28f, 180, 0.06f, first: 0);", stride);
    }

    [Fact]
    public void PavingConfirmsWithoutUsingWalkingCooldown()
    {
        string act = ClientSource.CampaignMethod("TownView.Builder.cs", "private void Act(bool primary)");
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
