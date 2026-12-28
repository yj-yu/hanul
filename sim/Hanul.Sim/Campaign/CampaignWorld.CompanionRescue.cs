using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    /// <summary>The survivor's offer in silver, zero if they decline, or -1 outside this defeat.</summary>
    public int CompanionRescuePrice(Character hero, Character survivor)
    {
        ArgumentNullException.ThrowIfNull(hero);
        ArgumentNullException.ThrowIfNull(survivor);
        if (!IsHero(hero.Id) || !hero.IsAlive || hero.Post != CharacterPost.Prisoner || hero.Faction != -1
            || !ValidFaction(hero.HeldBy) || hero.Army >= 0 || hero.Governs >= 0 || hero.Fief >= 0
            || hero.Follows >= 0 || hero.TravelTo >= 0 || IsOfficer(hero) || IsJailed(hero) || IsAsleep(hero)
            || !hero.IsAdultAt(Day, DaysPerYear) || SoulOf(hero.Id) is null
            || survivor.Post != CharacterPost.Drifter || survivor.Faction != -1 || !MayTravel(survivor)
            || survivor.Region != hero.Region || survivor.TravelTo >= 0 || survivor.Governs >= 0 || survivor.Fief >= 0
            || IsHero(survivor.Id) || IsOfficer(survivor) || IsBusy(survivor) || IsAsleep(survivor)
            || MissionOf(survivor.Id) is not null || (IsHero(survivor.Spouse) && survivor.Spouse != hero.Id))
        {
            return -1;
        }

        // Battles can finish at midnight. Only the survivors left behind by this capture
        // have a parting immediately after their defeat, even if the joining deed has aged out.
        int day = hero.HeldSince;
        if (!TakenAfterDefeat(hero) || Day - day > 1 || survivor.Deeds.Count < 2
            || survivor.Deeds[^2] != new Deed(day, DeedKind.Defeat, hero.Region)
            || survivor.Deeds[^1] != new Deed(day, DeedKind.PartedWays, hero.Id)
            || !RemembersDefeat(survivor, hero, day) || CompanionCount(hero.Id) >= CompanionSlots(hero))
        {
            return -1;
        }

        int price = CompanionReleaseTotal(hero);
        if (price <= 0 || _factions[hero.HeldBy].Silver > int.MaxValue - price)
        {
            return -1;
        }

        // Keep a week's wages for the road. A friend can count on a kinder or more loyal
        // companion earlier, while a cautious survivor needs more reason to spend.
        int trust = ColdRelation;
        if (survivor.HasTrait(CharacterTrait.Kind) || survivor.HasTrait(CharacterTrait.Loyal)) trust -= 15;
        if (survivor.HasTrait(CharacterTrait.Cautious)) trust += 5;
        if (survivor.HasTrait(CharacterTrait.Greedy) || survivor.HasTrait(CharacterTrait.Cruel)) trust += 15;
        if (survivor.IsSwornTo(hero.Id) || survivor.Spouse == hero.Id) trust = 1;
        return survivor.RelationWith(hero.Id) >= trust && survivor.Nemesis != hero.Id
            && survivor.Silver >= price + 7L * WageOf(hero, survivor) ? price : 0;
    }

    private void AcceptCompanionRescue(AcceptCompanionRescueCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero || hero.HeldBy != command.Captor
            || CharacterById(command.CharacterId) is not { } survivor || command.Price <= 0
            || CompanionRescuePrice(hero, survivor) != command.Price)
        {
            return;
        }

        survivor.Silver -= command.Price;
        _factions[command.Captor].Silver += command.Price;
        hero.HeldBy = -1;
        hero.Post = CharacterPost.Drifter;
        hero.Loyalty = 0;
        survivor.Post = CharacterPost.Companion;
        survivor.Follows = hero.Id;
        JoinWithBackground(survivor);
        hero.ChangeRelation(survivor.Id, 10);
        Record(hero, DeedKind.Freed, command.Captor);
        Record(hero, DeedKind.TookCompanion, survivor.Id);
        Record(survivor, DeedKind.JoinedCompany, hero.Id);
        SoulOf(hero.Id)!.Remember(new Memory(Day, MemoryKind.RescuedByCompanion, survivor.Id, hero.Region, command.Price));
        SoulOf(survivor.Id)!.Remember(new Memory(Day, MemoryKind.RescuedLeader, hero.Id, hero.Region, command.Price));
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CharacterReleased, hero.Region, -1, -1,
            command.Captor, hero.Id, RulerOf(command.Captor)?.Id ?? -1, Amount: command.Price));
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CompanionJoined, hero.Region, -1, -1,
            hero.Faction, survivor.Id, hero.Id));
    }
}
