using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    private const int PersonalFavorDays = 90;
    private const int CourtReferralDays = 60;
    private const int CourtReferralTrust = 20;
    private const int TownReferralTrust = 12;
    private const int TownReferralRestDays = 12;

    private bool TryReturnPersonalFavor(Character person, int region)
    {
        if (!CanExchangePersonalSupport(person, region) || SoulOf(person.Id) is not { } soul)
        {
            return false;
        }

        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = soul.Memories[i];
            if (Day - memory.Day > PersonalFavorDays)
            {
                break;
            }

            if (memory.Kind != MemoryKind.PersonalSupportReceived || Day - memory.Day < PersonalSupportRestDays
                || LastFavorSettled(soul, memory.Other) >= memory.Day
                || CharacterById(memory.Other) is not { } helper || !CanExchangePersonalSupport(helper, region)
                || !GoodTermsForReunion(person, helper))
            {
                continue;
            }

            int silver = Math.Clamp(memory.Value, 0, 6);
            if (person.Silver < PersonalSupportSilverTarget + silver || helper.Silver > int.MaxValue - silver)
            {
                silver = 0;
            }

            person.Silver -= silver;
            helper.Silver += silver;
            if (silver == 0)
            {
                AddStress(helper, -6);
            }

            RememberPersonalSupport(person, helper, MemoryKind.PersonalFavorRepaid, region, silver);
            RememberPersonalSupport(helper, person, MemoryKind.PersonalFavorReturned, region, silver);
            person.ChangeRelation(helper.Id, 2);
            helper.ChangeRelation(person.Id, 6);

            _events.Add(new CampaignEvent(Tick, CampaignEventKind.PersonalFavorRepaid, region, -1, -1, -1,
                person.Id, helper.Id, Amount: silver));
            if (!ReportReunionToCourts(person, helper, region, Day))
            {
                ReportCrossBorderFavor(person, helper, memory.Region, region);
            }
            return true;
        }

        return false;
    }

    private int ChooseFavorReunionHop(Character person, Soul soul)
    {
        if (person.TravelTo >= 0 || !MayTravel(person) || IsBusy(person) || IsAsleep(person)
            || MissionOf(person.Id) is not null || InnStaysOrReturns(soul) || InnKeepingRoom(soul)
            || MarketExileOf(soul) is not null || ReliefReturnIntentOf(soul) is not null)
        {
            return -1;
        }

        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = soul.Memories[i];
            int age = Day - memory.Day;
            if (age > PersonalFavorDays)
            {
                break;
            }

            if (memory.Kind == MemoryKind.PersonalSupportReceived && age >= PersonalSupportRestDays
                && LastFavorSettled(soul, memory.Other) < memory.Day
                && CharacterById(memory.Other) is { } helper && Mingles(helper) && GoodTermsForReunion(person, helper)
                && Adjacent(person.Region, helper.Region) && CityAt(helper.Region) is { Peril: 0 }
                && _regions[helper.Region].CapturingFaction < 0 && RefugePassageOpen(person.Region, helper.Region)
                && TravelObstacle(person, helper.Region) is null)
            {
                return helper.Region;
            }
        }

        return -1;
    }

    private bool GoodTermsForReunion(Character a, Character b) =>
        a.RelationWith(b.Id) >= 10 && b.RelationWith(a.Id) >= 0 && a.Nemesis != b.Id && b.Nemesis != a.Id
        && (a.Faction < 0 || b.Faction < 0 || !AtWar(a.Faction, b.Faction));

    private static int LastFavorSettled(Soul soul, int other) =>
        Math.Max(soul.LastWith(other, MemoryKind.PersonalFavorRepaid), soul.LastWith(other, MemoryKind.ReturnedPersonalSupport));

    private int RecentReturnedFavor(Character a, Character b)
    {
        if (SoulOf(a.Id) is not { } soul)
        {
            return int.MinValue;
        }

        int day = Math.Max(LastFavorSettled(soul, b.Id),
            Math.Max(soul.LastWith(b.Id, MemoryKind.PersonalFavorReturned),
                soul.LastWith(b.Id, MemoryKind.PersonalFavorProvisionsReceived)));
        return day >= Day - PersonalFavorDays ? day : int.MinValue;
    }

    private bool ReportReunionToCourts(Character a, Character b, int region, int favorDay) =>
        a.Rank >= 1 && b.Rank >= 1
        && RecordReferral(a, b, a.Faction, b.Faction, region, favorDay, MemoryKind.CourtReferral);

    private void ReportCrossBorderFavor(Character payer, Character helper, int origin, int destination)
    {
        if (origin == destination || CityAt(origin) is null || CityAt(destination) is null)
        {
            return;
        }

        int from = _regions[origin].Owner;
        int to = _regions[destination].Owner;
        if (RecordReferral(helper, payer, from, to, destination, Day - TownReferralRestDays, MemoryKind.TownReferral))
        {
            ChangeOpinion(from, to, 2);
            ChangeOpinion(to, from, 2);
        }
    }

    private void ReportSharedBorderWork(Character a, Character b, int region)
    {
        int favor = RecentReturnedFavor(a, b);
        if (favor == int.MinValue || !GoodTermsForReunion(a, b))
        {
            return;
        }

        int from = _regions[region].Owner;
        int after = Math.Max(favor, Day - TownReferralRestDays);
        foreach (int neighbour in _links[region])
        {
            int to = _regions[neighbour].Owner;
            if (to == from || CityAt(neighbour) is not { Peril: 0, Hard: 0 }
                || _regions[neighbour].CapturingFaction >= 0 || !RefugePassageOpen(region, neighbour))
            {
                continue;
            }

            if (RecordReferral(a, b, from, to, region, after, MemoryKind.TownReferral, marketWork: true))
            {
                ChangeOpinion(from, to, 2);
                ChangeOpinion(to, from, 2);
                return;
            }
        }
    }

    private bool RecordReferral(Character a, Character b, int from, int to, int region, int after, MemoryKind kind,
        bool marketWork = false)
    {
        if (from < 0 || to < 0 || from == to || StanceOf(from, to) != Stance.Peace
            || OpinionOf(from, to) < 0 || OpinionOf(to, from) < 0
            || !Neighbours(from, to) && !SharedEnemy(from, to)
            || RulerOf(from) is not { IsAlive: true } first || RulerOf(to) is not { IsAlive: true } second
            || SoulOf(first.Id) is not { } firstSoul || SoulOf(second.Id) is not { } secondSoul
            || firstSoul.LastWith(second.Id, kind) >= after || secondSoul.LastWith(first.Id, kind) >= after)
        {
            return false;
        }

        firstSoul.Remember(new Memory(Day, kind, second.Id, region, a.Id));
        secondSoul.Remember(new Memory(Day, kind, first.Id, region, b.Id));
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CourtReferral, region, -1, -1, from,
            a.Id, b.Id, Value: to, Amount: marketWork ? 2 : kind == MemoryKind.TownReferral ? 1 : 0));
        return true;
    }

    internal int CourtReferralBonus(int from, int to)
    {
        if (RulerOf(from) is not { } first || RulerOf(to) is not { } second)
        {
            return 0;
        }

        if (HasWitness(first, second, MemoryKind.CourtReferral) && HasWitness(second, first, MemoryKind.CourtReferral))
        {
            return CourtReferralTrust;
        }

        return HasWitness(first, second, MemoryKind.TownReferral) && HasWitness(second, first, MemoryKind.TownReferral)
            ? TownReferralTrust : 0;
    }

    private bool HasWitness(Character lord, Character other, MemoryKind kind)
    {
        if (SoulOf(lord.Id) is not { } soul)
        {
            return false;
        }

        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = soul.Memories[i];
            if (Day - memory.Day > CourtReferralDays)
            {
                break;
            }

            if (memory.Kind == kind && memory.Other == other.Id && CharacterById(memory.Value) is { IsAlive: true, HeldBy: < 0 } witness)
            {
                return kind == MemoryKind.CourtReferral ? witness.Faction == lord.Faction
                    : witness.Faction < 0 || !AtWar(witness.Faction, lord.Faction);
            }
        }

        return false;
    }
}
