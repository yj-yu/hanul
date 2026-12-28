using Hanul.Sim.Battle;
using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    /// <summary>A willing resident can send the watch to meet a cart without leaving their post.</summary>
    public Character? LocalWatchCaptain(int town, int traveller)
    {
        if ((uint)town >= (uint)_regions.Length || CharacterById(traveller) is not { } rider
            || _regions[town].Owner < 0 || _regions[town].CapturingFaction >= 0
            || CityAt(town) is not { Peril: < 2 } market || WarIn(town))
            return null;

        int owner = _regions[town].Owner;
        bool hungry = FoodStatus(market, 0).InCrisis;
        Character? captain = null;
        int best = int.MinValue;
        foreach (Character p in _people)
        {
            if (p.Region != town || p.Id == traveller || !HasOwnWill(p) || !Mingles(p)
                || (p.Faction != owner && !(p.Faction < 0 && p.Post == CharacterPost.Drifter))
                || (p.Post == CharacterPost.Governor ? p.Governs != town : p.Governs >= 0)
                || IsBusy(p) || IsAsleep(p) || Awaiting(p.Id) || EncounterOf(p.Id) != null || IsWorkingMarketShift(p)
                || p.Stress >= 70 || p.Nemesis == traveller || rider.Nemesis == p.Id
                || MissionOf(p.Id) != null || OathOf(p.Id) != null || CourseOf(p.Id) != null
                || _kitchenVisits.Any(v => v.Visitor == p.Id)
                || SoulOf(p.Id) is not { } soul || Day < soul.RestUntil || InnStaysOrReturns(soul)
                || PendingGuestWelcome(soul) != null || ReliefReturnIntentOf(soul) != null
                || MarketExileOf(soul) != null || CanStayWithRefugeFamily(p) || RecentlySetOut(soul))
                continue;

            var nature = PersonalityOf(p);
            int opinion = OpinionOf(p, rider);
            int duty = p.Post == CharacterPost.Governor ? 20 : p.Faction == owner ? 10 : 0;
            int will = duty + (hungry ? 10 : 0) + opinion / 2 - p.Stress / 2
                + (nature.Honor + nature.Compassion + nature.Boldness) / 6;
            if (opinion <= -30 || will < 0) continue;

            int score = will + EffectiveAbility(p, Ability.Command);
            if (score <= best) continue;
            best = score;
            captain = p;
        }
        return captain;
    }

    private (bool Won, int Losses, int Damage) LocalWatchOutcome(RallyOffer offer, Character captain)
    {
        Way way = _ways[offer.Way];
        var food = FoodStatus(CityAt(offer.Town)!, 0);
        int command = EffectiveAbility(captain, Ability.Command);
        int skill = (2 * command + EffectiveAbility(captain, Ability.Wisdom)
            + EffectiveAbility(captain, Ability.Valour) - captain.Stress) / 4;

        // The same raiding party as on the player's field. A camp also fields a veteran.
        int raiders = Math.Min(offer.Guards, (offer.Guards + 1) / 2 + way.Camp);
        int threat = raiders + (way.Camp > 0 ? 2 : 0);
        int supplies = food.InCrisis ? -3 : food.HasRoomToFeedReturnees ? 1 : 0;
        int road = way.Paved || IsTrodden(way) ? 1 : 0;
        int margin = offer.Guards * (65 + skill) / 100 + supplies + road - threat;
        int losses = Math.Clamp(threat / (3 + command / 15) + Math.Max(0, -margin), 1, offer.Guards);
        int damage = Math.Clamp(2 - margin / 3, 0, BattleWorld.MaxCartDamage);
        return (margin > 0, losses, damage);
    }
}
