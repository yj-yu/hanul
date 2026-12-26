using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    /// <summary>A landless companion can be bought back at the same half rate as a field ransom.</summary>
    public int CompanionReleaseTotal(Character prisoner) => RansomPrice(prisoner) / 2;

    /// <summary>The hero's share even if unaffordable, or -1 if the two cannot reunite here.</summary>
    public int CompanionReleasePrice(Character hero, Character prisoner)
    {
        ArgumentNullException.ThrowIfNull(hero);
        ArgumentNullException.ThrowIfNull(prisoner);
        if (!IsHero(hero.Id) || hero.Follows >= 0 || hero.Post == CharacterPost.Companion || IsOfficer(hero)
            || LifeStateObstacle(hero) is not null || IsAsleep(hero)
            || !prisoner.IsAlive || prisoner.Post != CharacterPost.Prisoner || prisoner.Faction != -1
            || !ValidFaction(prisoner.HeldBy) || IsHero(prisoner.Id) || !prisoner.IsAdultAt(Day, DaysPerYear)
            || prisoner.Army >= 0 || prisoner.Governs >= 0 || prisoner.Fief >= 0 || prisoner.Follows >= 0
            || prisoner.TravelTo >= 0 || IsOfficer(prisoner) || IsJailed(prisoner)
            || prisoner.Region != LocationOf(hero) || !CapturedBeside(hero, prisoner)
            || CompanionCount(hero.Id) >= CompanionSlots(hero))
        {
            return -1;
        }

        // LocationOf also reports a nearby region while an army is on the march.
        if (hero.Army >= 0 && (ArmyById(hero.Army) is not { IsAlive: true, State: ArmyState.Idle,
            AtSea: false, Raiding: false, Pursuing: < 0, Path.Count: 0 } army
            || army.General != hero.Id || army.Node != prisoner.Region))
        {
            return -1;
        }

        int total = CompanionReleaseTotal(prisoner);
        if (total <= 0 || _factions[prisoner.HeldBy].Silver > int.MaxValue - total)
        {
            return -1;
        }

        // The captive keeps a week's wages for the road and can cover up to two thirds.
        int reserve = 7 * WageOf(hero, prisoner);
        int contribution = prisoner.Silver > reserve ? Math.Min(prisoner.Silver - reserve, total * 2 / 3) : 0;
        return total - contribution;
    }

    // Capture clears Follows. Match this captivity to the defeat that immediately preceded it
    // and the captive's memory of the leader, even if their original joining deed is gone.
    private bool CapturedBeside(Character hero, Character prisoner) =>
        TakenAfterDefeat(prisoner) && RemembersDefeat(prisoner, hero, prisoner.HeldSince);

    private bool TakenAfterDefeat(Character prisoner)
    {
        int day = prisoner.HeldSince;
        int at = prisoner.Deeds.FindLastIndex(d => d.Kind is DeedKind.Captured or DeedKind.Freed);
        return day >= 0 && day <= Day && at > 0
            && prisoner.Deeds[at] == new Deed(day, DeedKind.Captured, prisoner.HeldBy)
            && prisoner.Deeds[at - 1] == new Deed(day, DeedKind.Defeat, prisoner.Region);
    }

    private bool RemembersDefeat(Character companion, Character hero, int day) =>
        SoulOf(companion.Id)?.Memories.FindLast(m => m.Kind == MemoryKind.FoughtBeside)
            == new Memory(day, MemoryKind.FoughtBeside, hero.Id, companion.Region, 0);

    private void RedeemCompanion(RedeemCompanionCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero
            || CharacterById(command.CharacterId) is not { } prisoner || prisoner.HeldBy != command.Captor
            || command.Price <= 0 || hero.Silver < command.Price || CompanionReleasePrice(hero, prisoner) != command.Price)
        {
            return;
        }

        int total = CompanionReleaseTotal(prisoner);
        hero.Silver -= command.Price;
        prisoner.Silver -= total - command.Price;
        _factions[command.Captor].Silver += total;

        prisoner.HeldBy = -1;
        prisoner.Post = CharacterPost.Companion;
        prisoner.Follows = hero.Id;
        Record(prisoner, DeedKind.Freed, command.Captor);
        Record(prisoner, DeedKind.JoinedCompany, hero.Id);
        Record(hero, DeedKind.TookCompanion, prisoner.Id);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CharacterReleased, prisoner.Region, -1, -1,
            command.Captor, prisoner.Id, RulerOf(command.Captor)?.Id ?? -1, Amount: total));
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CompanionJoined, prisoner.Region, -1, -1,
            hero.Faction, prisoner.Id, hero.Id, Amount: command.Price));
    }
}
