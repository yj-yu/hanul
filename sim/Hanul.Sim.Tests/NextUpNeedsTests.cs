using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class NextUpNeedsTests
{
    [Theory]
    [InlineData(CampaignWorld.HungryHunger - 1, CampaignWorld.WearyFatigue - 1, false, false)]
    [InlineData(CampaignWorld.HungryHunger, CampaignWorld.WearyFatigue - 1, true, false)]
    [InlineData(CampaignWorld.HungryHunger - 1, CampaignWorld.WearyFatigue, false, true)]
    [InlineData(CampaignWorld.HungryHunger, CampaignWorld.WearyFatigue, true, true)]
    [InlineData(CampaignWorld.MaxNeed, CampaignWorld.MaxNeed, true, true)]
    public void EachRecommendationUsesItsOwnUrgentThreshold(int hunger, int fatigue, bool hungry, bool weary)
    {
        var daily = new DailyRecord(1) { Hunger = hunger, Fatigue = fatigue };
        var needs = NextUpNeeds.Evaluate(daily, feelsNeeds: true, asleep: false);
        Assert.Equal(hungry, needs.Wants("dine"));
        Assert.Equal(weary, needs.Wants("sleep"));
        Assert.Equal(hungry || weary, needs.Wants("trailMeal"));
        Assert.False(needs.Wants("unknown"));
    }

    [Theory]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public void MissingRecordSuppressedNeedsOrSleepNeverRecommendRelief(bool hasDaily, bool feelsNeeds, bool asleep)
    {
        DailyRecord? daily = hasDaily ? new DailyRecord(1) { Hunger = CampaignWorld.MaxNeed, Fatigue = CampaignWorld.MaxNeed } : null;
        var needs = NextUpNeeds.Evaluate(daily, feelsNeeds, asleep);
        Assert.False(needs.Wants("dine"));
        Assert.False(needs.Wants("sleep"));
        Assert.False(needs.Wants("trailMeal"));
    }

    [Theory]
    [InlineData("dine", CampaignWorld.HungryHunger - 1, CampaignWorld.WearyFatigue, false)]
    [InlineData("sleep", CampaignWorld.HungryHunger, CampaignWorld.WearyFatigue - 1, false)]
    [InlineData("trailMeal", CampaignWorld.HungryHunger - 1, CampaignWorld.WearyFatigue - 1, false)]
    [InlineData("trailMeal", CampaignWorld.HungryHunger - 1, CampaignWorld.WearyFatigue, true)]
    [InlineData("trailMeal", CampaignWorld.HungryHunger, CampaignWorld.WearyFatigue - 1, true)]
    public void AQueuedRowChecksLiveNeedsBeforeTheNextRefresh(string verb, int hunger, int fatigue, bool expected)
    {
        var queue = new NextUpQueue();
        var daily = new DailyRecord(1) { Hunger = CampaignWorld.HungryHunger, Fatigue = CampaignWorld.WearyFatigue };
        int opened = 0;
        bool WantsNow() => NextUpNeeds.Evaluate(daily, feelsNeeds: true, asleep: false).Wants(verb);
        Assert.True(WantsNow());
        queue.Refresh(new[] { new NextUpItem("tasks", "food", "Relief", () =>
        {
            if (WantsNow())
            {
                opened++;
            }
        }, Identity: verb) });

        daily.Hunger = hunger;
        daily.Fatigue = fatigue;
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(expected ? 1 : 0, opened);
    }

    [Fact]
    public void AQueuedRowStopsRecommendingAfterTheHeroFallsAsleep()
    {
        var queue = new NextUpQueue();
        var daily = new DailyRecord(1) { Fatigue = CampaignWorld.WearyFatigue };
        bool asleep = false;
        int opened = 0;
        queue.Refresh(new[] { new NextUpItem("tasks", "lamp", "Rest", () =>
        {
            if (NextUpNeeds.Evaluate(daily, feelsNeeds: true, asleep: asleep).Wants("sleep"))
            {
                opened++;
            }
        }) });
        asleep = true;
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(0, opened);
    }
}
