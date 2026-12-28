using Hanul.Client.Campaign;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class FieldStepCadenceTests
{
    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(false, true, false)]
    public void PassengerPoseDoesNotWalkOnADeck(bool moving, bool atSea, bool walking)
    {
        Assert.Equal(walking, FieldStepCadence.IsWalking(moving, atSea));
    }

    [Fact]
    public void StepsFollowActualDistanceAndWrapWithTheGait()
    {
        float phase = 0f;
        Assert.False(FieldStepCadence.Advance(ref phase, 0f, true));
        Assert.False(FieldStepCadence.Advance(ref phase, 11f, true));
        Assert.True(FieldStepCadence.Advance(ref phase, 1f, true));
        Assert.Equal(12f, phase);
        Assert.False(FieldStepCadence.Advance(ref phase, 0f, true));
        Assert.False(FieldStepCadence.Advance(ref phase, 11f, true));
        Assert.True(FieldStepCadence.Advance(ref phase, 1f, true));
        Assert.Equal(0f, phase);
    }

    [Fact]
    public void LongFrameRetainsRemainderWithoutQueuingSounds()
    {
        float phase = 5f;
        Assert.True(FieldStepCadence.Advance(ref phase, 48f, true));
        Assert.Equal(5f, phase);
        Assert.False(FieldStepCadence.Advance(ref phase, 0f, true));
        Assert.True(FieldStepCadence.Advance(ref phase, 7f, true));
    }

    [Fact]
    public void ShorePathUsesGroundContactsWhileBoatTravelIsSilent()
    {
        // The coast_path wild has sea=true for tidal scenery, but EnterWay sets _sea=false.
        float shorePhase = 0f;
        float boatPhase = 0f;
        Assert.True(FieldStepCadence.Advance(ref shorePhase, 12f, onLand: true));
        Assert.False(FieldStepCadence.Advance(ref boatPhase, 12f, onLand: false));
        Assert.Equal(shorePhase, boatPhase);
    }

    [Fact]
    public void FieldStrideUsesVesselStateRatherThanCoastalScenery()
    {
        string stride = ClientSource.CampaignMethod("FieldView.cs", "private void AdvanceFieldStride(");
        Assert.Contains("if (FieldStepCadence.Advance(ref _walked, distance, onLand: !_sea))\n"
            + "        {\n            GameAudio.PlayOneOf(\"footstep0\",", stride);
        Assert.Equal(2, stride.Split("GameAudio.", StringSplitOptions.None).Length);
    }

    private static void AssertNoStride(string source)
    {
        Assert.DoesNotContain("\"footstep", source);
        Assert.DoesNotContain("AdvanceFieldStride(", source);
        Assert.DoesNotContain("_walked", source);
    }

    [Fact]
    public void RegionalArrivalDoesNotManufactureAFootContact()
    {
        string process = ClientSource.CampaignMethod("FieldView.cs", "public override void _Process(");
        string arrival = ClientSource.Block(process, "if (!onWay && at >= 0 && at != _region)");

        // A location change snaps to the new area's arrival point, including after sailing.
        Assert.Contains("_hero = RegionalArrival(back);", arrival);
        Assert.Contains("ResetFieldTrail();", arrival);
        Assert.DoesNotContain("GameAudio.", arrival);
        AssertNoStride(arrival);
    }

    [Fact]
    public void RoadArrivalAlsoRepositionsWithoutAFootContact()
    {
        string way = ClientSource.CampaignMethod("FieldView.Way.cs", "private bool ProcessWay(");
        string arrival = ClientSource.Block(way, "else if (travelWay < 0 && previousWay >= 0)");
        // A traveller enters by the road. A returning column has already walked to the garrison.
        Assert.Contains("int previousWay = _march?.Way ?? _way;", way);
        Assert.Contains("bool leftColumn = previousArmy != null;", way);
        Assert.Contains("var arrived = leftColumn ? GateArmy() : null;", arrival);
        Assert.Contains("_hero = RegionalArrival(arrived != null ? null : exit);", arrival);
        Assert.Contains("ResetFieldTrail();", arrival);
        Assert.EndsWith("return false;\n        }", arrival);
        Assert.DoesNotContain("GameAudio.", arrival);
        AssertNoStride(arrival);
    }

    [Fact]
    public void RoadStrideFollowsTheDistanceActuallyMoved()
    {
        string way = ClientSource.CampaignMethod("FieldView.Way.cs", "private bool ProcessWay(");
        Assert.Contains("Vector2 step = visualPosition - _hero;\n            _hero += step;", way);
        Assert.Contains("AdvanceFieldStride(step.Length());", way);
        Assert.Equal(2, way.Split("AdvanceFieldStride(", StringSplitOptions.None).Length);
        Assert.DoesNotContain("\"footstep", way);
        Assert.DoesNotContain("_walked", way);
    }

    [Fact]
    public void StationaryGatheringDoesNotConsumeWalkingAudio()
    {
        string press = ClientSource.CampaignMethod("FieldView.Way.cs", "private void WayPress(bool spare)");
        string gather = press.Split("else if (_cardNode is { } node)", StringSplitOptions.None)[1];

        // Gathering is stationary; only measured movement should consume the footstep cadence.
        AssertNoStride(gather);
        Assert.Contains("_run.GatherWild(_way, node.Def);", gather);
        string beforeSubmit = gather.Split("_run.GatherWild(_way, node.Def);", StringSplitOptions.None)[0];
        Assert.Contains("if (world.GatherObstacle(hero, _way, node.Def) is { } why)", beforeSubmit);
        Assert.Contains("return;", beforeSubmit);
        Assert.DoesNotContain("GameAudio.", beforeSubmit);
        Assert.Contains("node.Used = true;", gather);
        Assert.Contains("model.Hide();", gather);
        string fish = gather.Split("if (node.Look == \"fish\")", StringSplitOptions.None)[1];
        Assert.Contains("_spatial!.ShowFishingCast(water, mainChannel);", fish);
        Assert.Contains("GameAudio.Play(\"drop_001\", -15f, 130, 0.08f);", fish);
        Assert.Contains("CloseCard();", gather);
    }

    [Fact]
    public void SiteActionConfirmsWithoutManufacturingFootsteps()
    {
        string press = ClientSource.CampaignMethod("FieldView.cs", "private void PressOn(bool survey = false, bool detour = false)");
        string[] submission = press.Split("_run.ExploreSite(site, press: true, survey: survey, detour: detour);", StringSplitOptions.None);
        Assert.Equal(2, submission.Length);
        string before = submission[0];
        // These routes delegate, refuse or wait rather than submitting an exploration.
        foreach (string guard in new[] { "if (WayCardOpen)", "if (_run?.Hero is not { } hero || _cardSite is null)",
            "OpenAgeMemorialRite(site);", "_run.StopTideWait();", "if (_run.World.ExploreObstacle(hero, site) is { } why)",
            "_run.WaitForSiteTide(site);", "Toast(ExploreText.Obstacle(why));",
            "if (survey && !_run.World.CanSurveyDelve(hero, site) || detour && !_run.World.CanDetourDelve(hero, site))",
            "if (!survey && !detour && (BeginVein(_cardSite, visiting: true) || DrinkMoonTea(site))) return;" })
        {
            Assert.Contains(guard, before);
        }
        Assert.Equal(8, before.Split("return;", StringSplitOptions.None).Length - 1);
        Assert.DoesNotContain("GameAudio.", before);
        AssertNoStride(press);
        // A paused exploration now resolves the submitted choice before confirming it.
        string[] submitted = submission[1].Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(new[] { "StepPausedField(_run);", "GameAudio.UiConfirm();", "}" },
            submitted.Where(line => !line.StartsWith("//", StringComparison.Ordinal)));
    }

    [Fact]
    public void LocalFieldMovementStopsUnderCardsAndCampaignOverlays()
    {
        string source = File.ReadAllText(Path.Combine(RepoPaths.RepoRoot,
            "client", "src", "Campaign", "FieldView.cs")).Replace("\r\n", "\n");
        string process = ClientSource.CampaignMethod("FieldView.cs", "public override void _Process(double delta)");
        Assert.Contains("bool held = InCustody;", process);
        Assert.Contains("bool onWay = !held && ProcessWay((float)delta, hero);", process);
        Assert.Contains("bool travelling = !held && hero.TravelTo >= 0;", process);
        Assert.Contains("if (held)\n        {\n            ShowCustody(_run, hero);\n        }\n"
            + "        else if (!onWay)\n        {\n            _moving = false;\n"
            + "            if (AcceptsWorldInput && !InteractionOpen && !_voyage.HasValue)\n"
            + "            {\n                MoveHero((float)delta, travelling);", process);
        Assert.Equal(2, process.Split("MoveHero(", StringSplitOptions.None).Length);
        // A walk-to-idle change must repaint even if the camera, route and position are unchanged.
        Assert.Contains("var before = (_region, _way, _camera, _hero, _faceLeft, _faceRear, _walkTo, _moving);", process);
        Assert.Contains("bool changed = before != (_region, _way, _camera, _hero, _faceLeft, _faceRear, _walkTo, _moving);", process);
        Assert.Contains("UpdateSpatial(world, (float)delta, changed || _moving || world.Tick != _paintedWorldTick);", process);
        Assert.Contains("QueueFieldFrame(delta, world.Tick, changed);", process);
        string local = ClientSource.Block(process, "else if (!onWay)");
        Assert.Contains("UpdateNear();", local);
        Assert.DoesNotContain("CancelFieldWalk()", local);
        string interaction = source.Split("internal bool InteractionOpen =>", StringSplitOptions.None)[1]
            .Split(';')[0];
        foreach (string card in new[] { "CardOpen", "RoadCardOpen", "MemorialOpen", "HuntOpen",
            "TrailMealOpen", "ShoreDepartureOpen", "RoadCampOpen" })
        {
            Assert.Contains(card, interaction.Split(" || ", StringSplitOptions.TrimEntries));
        }
        Assert.Contains("private bool AcceptsWorldInput => WorldInputBlocked?.Invoke() != true;", source);
    }

    [Fact]
    public void WaterAdvancesVisualPhaseButDoesNotPlayFootsteps()
    {
        float phase = 0f;
        Assert.False(FieldStepCadence.Advance(ref phase, 15f, false));
        Assert.Equal(15f, phase);
        Assert.False(FieldStepCadence.Advance(ref phase, 8f, true));
        Assert.True(FieldStepCadence.Advance(ref phase, 1f, true));
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(-1f)]
    public void InvalidDistanceDoesNotPoisonTheNextFootContact(float distance)
    {
        float phase = 5f;
        Assert.False(FieldStepCadence.Advance(ref phase, distance, true));
        Assert.Equal(5f, phase);
        Assert.True(FieldStepCadence.Advance(ref phase, 7f, true));
        Assert.Equal(12f, phase);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(-1f)]
    [InlineData(24f)]
    public void InvalidPhaseRecoversWithoutASpuriousContact(float initial)
    {
        float phase = initial;
        Assert.False(FieldStepCadence.Advance(ref phase, 7f, true));
        Assert.Equal(7f, phase);
        Assert.True(FieldStepCadence.Advance(ref phase, 5f, true));
        Assert.Equal(12f, phase);
    }

    [Theory]
    [InlineData(1099511627776f, 21f)]
    [InlineData(float.MaxValue, 5f)]
    public void HugeDistanceKeepsPhaseAndCoalescesContacts(float distance, float expected)
    {
        float phase = 5f;
        Assert.True(FieldStepCadence.Advance(ref phase, distance, true));
        Assert.Equal(expected, phase);
        Assert.False(FieldStepCadence.Advance(ref phase, 0f, true));

        phase = 5f;
        Assert.False(FieldStepCadence.Advance(ref phase, distance, false));
        Assert.Equal(expected, phase);
    }
}
