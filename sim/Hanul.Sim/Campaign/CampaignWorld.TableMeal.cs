using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>One invitation to share a tavern dinner. Rice draws one portion from the rescued cart's market.</summary>
public readonly record struct TableMeal(int Hero, int Guest, int Region, int Day, bool Rice);

public sealed partial class CampaignWorld
{
    // Negative interaction keys, as for a market crew. These survive both
    // a save and the loss of an old memory on an eventful day.
    private const int TableGuestKey = -6;
    private const int TableTownKey = -7;
    private const int WatchMealKey = -8;

    // A traveller may return the morning after the local watch. Receipts
    // still expire with the report, even for a handoff on that second day.
    internal RallyReport? RiceDelivery(int hero, int town, int day)
    {
        if (RallyAt(town) is not { Won: true, Grain: > 0 } report || report.Offer.Town != town
            || Day - report.Offer.Day is < 0 or > 1 || day < report.Offer.Day || day > Day)
            return null;
        if (!report.Local && (report.Offer.Hero != hero || report.Offer.Day != day)) return null;
        return report;
    }

    // A local cart can feed one guest across both days and all visitors.
    // The captain keeps the report's date even when the diners sit down later.
    public bool WatchMealServed(RallyReport report) =>
        report.Local && report.Won && report.Grain > 0
        && LifeOf(report.Offer.Hero)?.Asked.Contains(new LifeAsked(report.Offer.Town, WatchMealKey, report.Offer.Day)) == true;

    public bool SharedTableToday(int hero, int guest, int region) =>
        SharedTable(new TableMeal(hero, guest, region, Day, Rice: false));

    // The tick applying a dinner command can end after midnight. Check the
    // offer's day for its receipt, regardless of which dish was served.
    public bool SharedTable(TableMeal offer) =>
        LifeOf(offer.Hero) is { } life
        && life.Asked.Contains(new LifeAsked(offer.Guest, TableGuestKey, offer.Day))
        && life.Asked.Contains(new LifeAsked(offer.Region, TableTownKey, offer.Day));

    private bool AteWithSomeone(int id) =>
        LifeOf(id)?.Asked.Exists(entry => entry.Interaction == TableGuestKey && entry.Day == Day) == true;

    public string? TableMealObstacle(TableMeal offer) => TableMealObstacle(offer, out _);

    private string? TableMealObstacle(TableMeal offer, out int staple)
    {
        staple = -1;
        int town = offer.Region;
        // The title's first visit may precede the queued ClaimHeroCommand.
        // Dine itself always requires a claimed hero when the command runs.
        if (offer.Day != Day || !HasTown(town) || offer.Hero == offer.Guest
            || CharacterById(offer.Hero) is not { Follows: < 0 } hero || LocationOf(hero) != town
            || !IsHero(hero.Id) && (Tick != 0 || _heroes.Count != 0 || CreatedHero >= 0 && CreatedHero != hero.Id))
            return "away";
        // A town without an available resident sends an unnamed porter.
        // Only the rescued cart can put that worker at the table.
        Character? guest = CharacterById(offer.Guest);
        if (guest is null ? offer.Guest != -1 || !offer.Rice : !Mingles(guest) || guest.Region != town)
            return "away";
        if (SharedTable(offer)) return "served";
        if (AteWithSomeone(hero.Id) || guest != null && (AteWithSomeone(guest.Id) || IsBusy(guest) || IsAsleep(guest)
            || guest.Governs >= 0 || MissionOf(guest.Id) != null
            || guest.Post is not (CharacterPost.Courtier or CharacterPost.Drifter)))
            return "duty";
        if (DineObstacle(hero) is { } why) return why;

        // A stranger can be welcomed. Old enemies, fresh quarrels and
        // the fear of a powerful host can still outweigh a free supper.
        if (guest != null && (guest.Nemesis == hero.Id || hero.Nemesis == guest.Id || guest.RelationWith(hero.Id) < 0
            || guest.Stress >= 80 || SoulOf(guest.Id)?.LastWith(hero.Id, MemoryKind.Quarrelled) >= Day - 1
            || OpinionOf(guest, hero) < (guest.HasTrait(CharacterTrait.Cautious) ? -5 : -20)
            || guest.HasTrait(CharacterTrait.Cautious) && FearOf(guest, hero) > 30 && guest.RelationWith(hero.Id) == 0))
            return "refused";

        if (!offer.Rice) return null;
        if (RiceDelivery(hero.Id, town, offer.Day) is not { } report || WatchMealServed(report)
            || CityAt(town) is not { } market || _cityRules == null)
            return "reserved";

        // Once unloaded, staples are pooled. RallyStaple would now select
        // the scarcest grain again, even if that bin had been emptied.
        long best = long.MinValue;
        foreach (int c in _cityRules.KindMembers[(int)CommodityKind.Staple])
        {
            long margin = market.Stock[c] - market.Desired[c];
            if (market.Stock[c] < SackMealGrain || margin <= best) continue;
            best = margin;
            staple = c;
        }
        return staple < 0 ? "reserved" : null;
    }

    private bool JoinTable(Character hero, TableMeal offer)
    {
        if (offer.Hero != hero.Id || TableMealObstacle(offer, out int staple) != null) return false;
        if (offer.Rice)
        {
            // ApplyRally already credited this market. Serve one bowl
            // from its current stock without replaying the victory.
            CityAt(offer.Region)!.Stock[staple] -= SackMealGrain;
            _cityDirty = true;
            if (RallyAt(offer.Region) is { Local: true } report)
            {
                var receipts = LifeOrNew(_people[report.Offer.Hero]).Asked;
                receipts.RemoveAll(entry => entry.Interaction == WatchMealKey && entry.Other == offer.Region);
                receipts.Add(new LifeAsked(offer.Region, WatchMealKey, report.Offer.Day));
            }
        }

        Character? guest = CharacterById(offer.Guest);
        RememberSeat(hero, guest);
        if (guest != null) RememberSeat(guest, hero);
        return true;

        void RememberSeat(Character person, Character? other)
        {
            var asked = LifeOrNew(person).Asked;
            asked.RemoveAll(static entry => entry.Interaction is TableGuestKey or TableTownKey);
            asked.Add(new LifeAsked(other?.Id ?? -1, TableGuestKey, Day));
            asked.Add(new LifeAsked(offer.Region, TableTownKey, Day));
            if (other == null) return;
            person.ChangeRelation(other.Id, 2);
            SoulOf(person.Id)?.Remember(new Memory(Day, MemoryKind.Met, other.Id, offer.Region, 2));
        }
    }
}
