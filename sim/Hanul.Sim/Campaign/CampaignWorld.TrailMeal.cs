using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

/// <summary>Cook one carried ingredient while stopped on the road.</summary>
public sealed record CookTrailMealCommand : SimCommand
{
    public required int Way { get; init; }
    public required int Commodity { get; init; }
}

public sealed partial class CampaignWorld
{
    public const int TrailMealHours = 1;
    public const int TrailMealRest = 12;

    private bool CanCookTrailMeal(Character hero, int way) =>
        MayTravel(hero) && IsHero(hero.Id) && WayOfTraveller(hero) == way && way >= 0 && !IsBusy(hero)
        && WayfarerOf(hero.Id) is { Halted: true, Held: false }
        && DailyOf(hero.Id) is { } daily && (daily.Hunger > 0 || daily.Fatigue > 0);

    public IEnumerable<(int Commodity, int Units)> TrailMealIngredients(Character hero, int way)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!CanCookTrailMeal(hero, way) || WayfarerOf(hero.Id) is not { } cargo)
        {
            yield break;
        }

        for (int i = 0; i < cargo.Satchel.Length; i++)
        {
            if (TrailFood(i) && cargo.Satchel[i] > 0)
            {
                yield return (i, cargo.Satchel[i]);
            }
        }
    }

    // The same fresh foods already eaten from the satchel when hunger is high.
    private bool TrailFood(int commodity) => (uint)commodity < (uint)_commodityDefs.Length &&
        _commodityDefs[commodity] is { Kind: CommodityKind.Food, Spoil: > 0 };

    private void CookTrailMeal(CookTrailMealCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero || !CanCookTrailMeal(hero, command.Way)
            || !TrailFood(command.Commodity) || WayfarerOf(hero.Id) is not { } cargo || cargo.Satchel[command.Commodity] <= 0)
        {
            return;
        }

        DailyRecord daily = Daily(hero);
        cargo.Satchel[command.Commodity]--;
        daily.Hunger = Math.Max(0, daily.Hunger - MealFill);
        daily.Fatigue = Math.Max(0, daily.Fatigue - TrailMealRest);
        daily.Meals++;
        Busy(hero, TrailMealHours);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.TrailMealCooked, LocationOf(hero), -1, -1, -1,
            hero.Id, Value: command.Way, Amount: command.Commodity));
    }
}
