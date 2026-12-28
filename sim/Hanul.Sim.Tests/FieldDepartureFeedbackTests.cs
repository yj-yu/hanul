using Hanul.Client.Campaign;
using Hanul.Sim.Campaign.People;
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

    private static Character Rider() => new(7, default, default, "솔", "한", true, "", 0) { Region = 3 };

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 1)]
    [InlineData(false, 5)]
    [InlineData(true, 8)]
    public void PendingTravelWaitsForTheWorldAndConfirmsOnlyOnce(bool sailing, int ticks)
    {
        Character hero = Rider();
        var feedback = new FieldDepartureFeedback(sailing);
        PendingFieldDeparture? pending = new(hero, hero.Region, 12, 46, feedback);

        // A moving clock or background battle can keep an accepted request queued for several frames.
        Assert.Null(PendingFieldDeparture.Take(ref pending, hero, 46));
        Assert.Null(PendingFieldDeparture.Take(ref pending, hero, 46));
        Assert.NotNull(pending);
        hero.TravelTo = 12;
        Assert.Equal(feedback, PendingFieldDeparture.Take(ref pending, hero, 46 + ticks));
        Assert.Null(PendingFieldDeparture.Take(ref pending, hero, 46 + ticks));
        Assert.Null(PendingFieldDeparture.Take(ref pending, hero, 47 + ticks));
    }

    [Theory]
    [InlineData(3, -1, 47)] // rejected
    [InlineData(3, 10, 47)] // redirected
    [InlineData(8, 12, 47)] // different origin
    [InlineData(3, 12, 45)] // clock reset
    public void AnUnmatchedRequestCannotBeReplayed(int origin, int target, int tick)
    {
        Character hero = Rider();
        PendingFieldDeparture? pending = new(hero, hero.Region, 12, 46, new(false));
        hero.Region = origin;
        hero.TravelTo = target;
        Assert.Null(PendingFieldDeparture.Take(ref pending, hero, tick));
        hero.Region = 3;
        hero.TravelTo = 12;
        Assert.Null(PendingFieldDeparture.Take(ref pending, hero, 48));
    }

    [Fact]
    public void ReplacingTheWorldOrLosingTheRiderDiscardsEvenAnIdenticalJourney()
    {
        Character hero = Rider();
        Character replacement = Rider();
        replacement.TravelTo = 12;
        PendingFieldDeparture? pending = new(hero, hero.Region, 12, 46, new(false));
        Assert.Null(PendingFieldDeparture.Take(ref pending, replacement, 47));
        Assert.Null(pending);
        pending = new(hero, hero.Region, 12, 46, new(false));
        hero.TravelTo = 12;
        hero.DeathDay = 1;
        Assert.Null(PendingFieldDeparture.Take(ref pending, hero, 47));
        Assert.Null(pending);
    }

    [Fact]
    public void DepartureCuesUseTheRouteTheHeroActuallyTook()
    {
        string file = "FieldView.Departure.cs";
        string ride = ClientSource.CampaignMethod(file, "private void StartFieldRide(");
        string queue = ClientSource.CampaignMethod(file, "private void AwaitFieldDeparture(");
        string step = ClientSource.CampaignMethod(file, "private static void StepPausedField(");
        string confirm = ClientSource.CampaignMethod(file, "private void ConfirmFieldDeparture(");
        ClientSource.InOrder(ride, "run.RequestTravel(", "() => AwaitFieldDeparture(");
        ClientSource.InOrder(queue, "_pendingDeparture = new(", "DepartureFeedback(run.World, exit)", "StepPausedField(run);");
        Assert.DoesNotContain("GameAudio.", ride + queue + step);
        ClientSource.InOrder(step, "if (!run.Time.Running)", "run.StepOnce(wait: false);");
        ClientSource.InOrder(confirm, "PendingFieldDeparture.Take(", "world.IsFollowingCliffDetour(hero)", "return;",
            "world.OnFoxRoad(hero)", "ConfirmFoxRoad(world, hero);", "return;", "feedback.Sailing", "AddDepartureNotice(notice);",
            "if (feedback.PlayUiConfirm)", "GameAudio.UiConfirm();");
        ClientSource.AssertOnce(confirm, "GameAudio.");
        string process = ClientSource.CampaignMethod("FieldView.cs", "public override void _Process(");
        ClientSource.InOrder(process, "ProcessWay(", "ConfirmFieldDeparture(world, hero)", "if (_fieldReceipt is");
        string fox = ClientSource.CampaignMethod("FieldView.MoonFox.cs", "private void VisitFox(");
        Assert.Contains("AwaitFieldDeparture(run, hero, post)", fox);
        Assert.DoesNotContain("GameAudio.", fox);
    }

    [Fact]
    public void RefusedTravelNeverInvokesTheDepartureCallback()
    {
        string request = ClientSource.CampaignMethod("CampaignRun.TrainingWait.cs", "internal void RequestTravel(");
        Assert.Contains("if (Hero is not { } hero || !CanDepart())\n            return;", request);
        Assert.Contains("World.TravelObstacle(hero, region) is null", request);
        Assert.Contains("confirm(course, region, SubmitDeparture, afterSubmit);\n"
            + "        else if (SubmitDeparture())\n            afterSubmit?.Invoke();", request);
        Assert.Equal(2, request.Split("afterSubmit?.Invoke()", StringSplitOptions.None).Length);
        Assert.DoesNotContain("GameAudio.", request);

        // A training decision can be accepted later, after the original travel quote has changed.
        string submit = ClientSource.Block(request, "bool SubmitDeparture()");
        Assert.Contains("hero.TravelTo != previousDestination || !CanDepart()", submit);
        Assert.Contains("World.CourseOf(hero.Id) != course))\n            {\n                return false;", submit);
        string review = ClientSource.CampaignMethod("CampaignScene.Dojos.cs", "private void OpenTrainingDeparture(");
        Assert.Contains("if (ReferenceEquals(_run, run) && submit())\n                {\n"
            + "                    review.Close();\n                    afterSubmit?.Invoke();", review);
        Assert.Equal(2, review.Split("afterSubmit?.Invoke()", StringSplitOptions.None).Length);
        Assert.DoesNotContain("GameAudio.", review);
    }
}
