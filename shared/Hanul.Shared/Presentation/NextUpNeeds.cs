using Hanul.Sim.Campaign;

namespace Hanul.Shared.Presentation;

/// <summary>Current urgent needs for recommendations, not restrictions on voluntary meals or rest.</summary>
public readonly record struct NextUpNeeds(bool Hungry, bool Weary)
{
    public static NextUpNeeds Evaluate(DailyRecord? daily, bool feelsNeeds, bool asleep) =>
        daily is not null && feelsNeeds && !asleep
            ? new NextUpNeeds(daily.Hunger >= CampaignWorld.HungryHunger, daily.Fatigue >= CampaignWorld.WearyFatigue)
            : default;

    public bool Wants(string verb) => verb switch
    {
        "dine" => Hungry,
        "sleep" => Weary,
        "trailMeal" => Hungry || Weary,
        _ => false,
    };
}
