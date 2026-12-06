using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    private const int PersonalFavorDays = 90;
    private const int CourtReferralDays = 60;
    private const int CourtReferralTrust = 20;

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
                || soul.LastWith(memory.Other, MemoryKind.PersonalFavorRepaid) >= memory.Day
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
            ReportReunionToCourts(person, helper, region, Day);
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
                && soul.LastWith(memory.Other, MemoryKind.PersonalFavorRepaid) < memory.Day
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

    private int RecentReturnedFavor(Character a, Character b)
    {
        if (SoulOf(a.Id) is not { } soul)
        {
            return int.MinValue;
        }

        int day = Math.Max(soul.LastWith(b.Id, MemoryKind.PersonalFavorRepaid), soul.LastWith(b.Id, MemoryKind.PersonalFavorReturned));
        return day >= Day - PersonalFavorDays ? day : int.MinValue;
    }

    private void ReportReunionToCourts(Character a, Character b, int region, int favorDay)
    {
        int from = a.Faction;
        int to = b.Faction;
        if (from < 0 || to < 0 || from == to || StanceOf(from, to) != Stance.Peace
            || a.Rank < 1 || b.Rank < 1 || OpinionOf(from, to) < 0 || OpinionOf(to, from) < 0
            || !Neighbours(from, to) && !SharedEnemy(from, to)
            || RulerOf(from) is not { IsAlive: true } first || RulerOf(to) is not { IsAlive: true } second
            || SoulOf(first.Id) is not { } firstSoul || SoulOf(second.Id) is not { } secondSoul
            || firstSoul.LastWith(second.Id, MemoryKind.CourtReferral) >= favorDay
            || secondSoul.LastWith(first.Id, MemoryKind.CourtReferral) >= favorDay)
        {
            return;
        }

        firstSoul.Remember(new Memory(Day, MemoryKind.CourtReferral, second.Id, region, a.Id));
        secondSoul.Remember(new Memory(Day, MemoryKind.CourtReferral, first.Id, region, b.Id));
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CourtReferral, region, -1, -1, from,
            a.Id, b.Id, Value: to));
    }

    internal int CourtReferralBonus(int from, int to)
    {
        return RulerOf(from) is { } first && RulerOf(to) is { } second
            && HasServingWitness(first, second) && HasServingWitness(second, first) ? CourtReferralTrust : 0;
    }

    private bool HasServingWitness(Character lord, Character other)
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

            if (memory.Kind == MemoryKind.CourtReferral && memory.Other == other.Id)
            {
                return CharacterById(memory.Value) is { IsAlive: true, HeldBy: < 0 } witness
                    && witness.Faction == lord.Faction;
            }
        }

        return false;
    }
}
