using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

/// <summary>Cook from the satchel while stopped on the road, optionally sharing a second portion.</summary>
public sealed record CookTrailMealCommand : SimCommand
{
    public required int Way { get; init; }
    public required int Commodity { get; init; }
    public int ShareWith { get; init; } = -1;
}

public sealed partial class CampaignWorld
{
    public const int TrailMealHours = 1;
    public const int TrailMealRest = 12;
    public const int SharedTrailMealPortions = 2;
    public const int SharedTrailMealRegard = 2;
    public const int SharedTrailMealLoyalty = 1;

    private bool CanCookTrailMeal(Character hero, int way) =>
        way >= 0 && MayTravel(hero) && IsHero(hero.Id) && WayOfTraveller(hero) == way && !IsBusy(hero) && !IsAsleep(hero)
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

    public bool SharesTrailMealWith(Character hero, Character companion) =>
        companion is { IsAlive: true, Post: CharacterPost.Companion, HeldBy: < 0 }
        && companion.Id != hero.Id && companion.Follows == hero.Id;

    private void CookTrailMeal(CookTrailMealCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero || !CanCookTrailMeal(hero, command.Way)
            || !TrailFood(command.Commodity) || WayfarerOf(hero.Id) is not { } cargo)
        {
            return;
        }

        Character? companion = null;
        if (command.ShareWith != -1)
        {
            if (CharacterById(command.ShareWith) is not { } named || !SharesTrailMealWith(hero, named))
            {
                return;
            }
            companion = named;
        }

        int portions = companion is null ? 1 : SharedTrailMealPortions;
        if (cargo.Satchel[command.Commodity] < portions)
        {
            return;
        }

        DailyRecord daily = Daily(hero);
        cargo.Satchel[command.Commodity] -= portions;
        daily.Hunger = Math.Max(0, daily.Hunger - MealFill);
        daily.Fatigue = Math.Max(0, daily.Fatigue - TrailMealRest);
        daily.Meals++;
        Busy(hero, TrailMealHours);
        if (companion is not null)
        {
            hero.ChangeRelation(companion.Id, SharedTrailMealRegard);
            companion.ChangeRelation(hero.Id, SharedTrailMealRegard);
            companion.Loyalty = Math.Min(Character.MaxLoyalty, companion.Loyalty + SharedTrailMealLoyalty);
        }
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.TrailMealCooked, LocationOf(hero), -1, -1, -1,
            hero.Id, companion?.Id ?? -1, Value: command.Way, Amount: command.Commodity));
    }
}
