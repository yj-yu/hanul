using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    // The street has matched the worker, layout and doors. The invitation
    // comes on a later shift, after today's or yesterday's shared lunch.
    internal int WorkContact(SavedSharedBreak meal, Func<int, bool> available)
    {
        if (Hero is not { Follows: < 0 } hero || World.IsAsleep(hero)
            || World.Tick <= meal.Tick || !SharedBreaks.Contains(meal)
            || !meal.Fits(World, HeroId) || StationaryTownOf(hero) != meal.Region) return -1;

        // Use the actual town job's ability, skill, calling and local repute.
        // Reading a check neither rolls it nor assigns the job to the resident.
        string? job = meal.Trade switch
        {
            "tavern" => "cater_feast",
            "market" => "run_errand_trade",
            "smithy" => "forge_blade",
            "temple" => "preach",
            "school" => "school_open_lecture",
            "office" => "clerk_work",
            "harbour" => "pilot_ship",
            "barracks" => "drill_town_youths",
            _ => null,
        };
        if (job == null || !World.Content.TryGetActivity(ContentId.Parse($"core:activity/{job}"), out var work)
            || work?.Check is not { } check) return -1;

        bool room = World.CompanionCount(hero.Id) < CampaignWorld.CompanionSlots(hero);
        int contact = -1;
        (bool Skilled, bool Willing, int Fit, int Chance, int Order) best = default;
        foreach (Character person in World.People)
        {
            if (person.Region != meal.Region || person.Post is not (CharacterPost.Drifter or CharacterPost.Courtier)
                || person.Governs >= 0 || !CanMeetHere(person, meal.Region, afterShift: true) || World.MissionOf(person.Id) != null
                || DayPay(person.Id) is { Left: true } || !available(person.Id)) continue;

            // Follow the table's social refusals even when nobody is dining.
            // A full company or an empty purse can mask a recent refusal in CompanionObstacle.
            bool drifter = person.Post == CharacterPost.Drifter;
            if (drifter && World.Day - person.LastApproach < CampaignWorld.RefusalDays
                || person.Nemesis == hero.Id || hero.Nemesis == person.Id || person.RelationWith(hero.Id) < 0
                || person.Stress >= 80 || World.SoulOf(person.Id)?.LastWith(hero.Id, MemoryKind.Quarrelled) >= World.Day - 1)
                continue;
            bool cautious = person.HasTrait(CharacterTrait.Cautious);
            int fear = World.FearOf(person, hero);
            int opinion = World.OpinionOf(person, hero);
            if (opinion < (cautious ? -5 : -20) || fear >= CampaignWorld.TerrifiedMargin
                || cautious && fear > CampaignWorld.IntimidatedMargin && person.RelationWith(hero.Id) == 0) continue;

            // Prefer a practiced hand. Among peers, favour a plausible invitation
            // as at the gate, but a conversation never requires money or a free slot.
            int skill = World.CheckChance(person, check);
            int chance = drifter && room && hero.Silver >= World.HireFee(hero, person)
                ? World.CompanionChance(hero, person) : 0;
            var rank = (skill >= 50, opinion >= 0 && chance >= 50, skill + opinion, chance, -person.Id);
            if (contact >= 0 && rank.CompareTo(best) <= 0) continue;
            (contact, best) = (person.Id, rank);
        }
        return contact;
    }
}
