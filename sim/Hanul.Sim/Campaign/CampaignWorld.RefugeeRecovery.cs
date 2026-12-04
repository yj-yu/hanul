using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    private const int RefugeeReturnDays = 90;
    private const int RefugeeReturnLegs = 3;
    private const int RefugeeSettleDays = 4;

    private int RefugeeReturnHop(Character person, Soul soul, int planned)
    {
        bool displacedAgain = false;
        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = soul.Memories[i];
            if (memory.Kind == MemoryKind.ReturnedAfterRelief)
            {
                break;
            }

            if (!displacedAgain && memory.Kind == MemoryKind.StayedWithFamilyAfterRelief
                && memory.Value == person.Region && Day - memory.Day <= RefugeeReturnDays
                && MissionOf(person.Id) is null && CanStayWithRefugeFamily(person))
            {
                return Day - memory.Day < RefugeeSettleDays ? -1 : planned;
            }

            if (!displacedAgain && memory.Kind == MemoryKind.ReturningAfterRelief && Day - memory.Day <= FreshTalkDays)
            {
                return MissionOf(person.Id) is not null ? planned : RefugeeHomeHop(person.Region, memory.Region, memory.Value);
            }

            if (memory.Kind != MemoryKind.DisplacedByHardship)
            {
                continue;
            }

            displacedAgain = true;
            if (Day <= memory.Day || Day - memory.Day > RefugeeReturnDays || MissionOf(person.Id) is not null)
            {
                continue;
            }

            int remaining = EligibleRefugeeLegs(person.Region, memory.Region, memory.Value);
            if (remaining < 0)
            {
                continue;
            }

            for (int newsIndex = _rumours.Count - 1; newsIndex >= 0; newsIndex--)
            {
                Rumour news = _rumours[newsIndex];
                if (news.ReliefHardship != memory.Value || news.Region != memory.Region || news.Day < memory.Day
                    || Day - news.Day > RumourDays || news.Debunked || !news.Knows(person.Region)
                    || CharacterById(news.Subject) is null)
                {
                    continue;
                }

                if (CanStayWithRefugeFamily(person))
                {
                    soul.Remember(new Memory(Day, MemoryKind.StayedWithFamilyAfterRelief, news.Subject, memory.Region, person.Region));
                    return -1;
                }

                soul.Memories.RemoveAll(item => item.Kind == MemoryKind.ReturningAfterRelief);
                soul.Remember(new Memory(Day, MemoryKind.ReturningAfterRelief, news.Subject, memory.Region, memory.Value));
                return SafeRefugeeHop(person.Region, memory.Region, memory.Value, remaining);
            }
        }

        return planned;
    }

    private bool CanStayWithRefugeFamily(Character person)
    {
        int refuge = person.Region;
        if (WarIn(refuge) || _hardships.Any(h => h.Region == refuge && h.Until > Day && !HardshipList[h.Def].Boon))
        {
            return false;
        }

        bool Here(Character member) => member.IsAlive && member.TravelTo < 0 && LocationOf(member) == refuge;
        if (CharacterById(person.Spouse) is { } spouse && Here(spouse))
        {
            return true;
        }

        return person.Children > 0 && _people.Any(child => (child.Father == person.Id || child.Mother == person.Id)
            && !child.IsAdultAt(Day, DaysPerYear) && Here(child));
    }

    /// <summary>Where this traveler is headed after hearing trustworthy relief news, or -1 on an ordinary journey.</summary>
    public int RefugeeReturnDestination(Character person)
    {
        if (person.TravelTo < 0 || SoulOf(person.Id) is not { } soul)
        {
            return -1;
        }

        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = soul.Memories[i];
            if (memory.Kind is MemoryKind.DisplacedByHardship or MemoryKind.StayedWithFamilyAfterRelief or MemoryKind.ReturnedAfterRelief)
            {
                return -1;
            }

            if (memory.Kind == MemoryKind.ReturningAfterRelief)
            {
                return (uint)memory.Region < (uint)_regions.Length && Day - memory.Day <= FreshTalkDays
                    && Hops(person.TravelTo, memory.Region) < Hops(person.Region, memory.Region)
                    ? memory.Region : -1;
            }
        }

        return -1;
    }

    /// <summary>The home a sheltered refugee is waiting to reach once there is a safe road.</summary>
    public int RefugeeWaitingForHomeRoad(Character person)
    {
        if (!person.IsAlive || person.TravelTo >= 0 || SoulOf(person.Id) is not { } soul)
        {
            return -1;
        }

        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = soul.Memories[i];
            if (Day - memory.Day > FreshTalkDays
                || memory.Kind is MemoryKind.DisplacedByHardship or MemoryKind.ReturnedAfterRelief or MemoryKind.StayedWithFamilyAfterRelief)
            {
                break;
            }

            if (memory.Kind == MemoryKind.ReturningAfterRelief)
            {
                int remaining = EligibleRefugeeLegs(person.Region, memory.Region, memory.Value);
                return remaining > 0 && SafeRefugeeHop(person.Region, memory.Region, memory.Value, remaining) < 0
                    ? memory.Region : -1;
            }
        }

        return -1;
    }

    private int RefugeeHomeHop(int here, int home, int hardship)
    {
        int remaining = EligibleRefugeeLegs(here, home, hardship);
        return remaining < 0 ? -1 : SafeRefugeeHop(here, home, hardship, remaining);
    }

    private int EligibleRefugeeLegs(int here, int home, int hardship)
    {
        int remaining = Hops(here, home);
        return remaining is >= 1 and <= RefugeeReturnLegs && !Suffers(home, hardship) && !WarIn(home)
            ? remaining : -1;
    }

    private int SafeRefugeeHop(int here, int home, int hardship, int remaining)
    {
        foreach (int next in LinksOf(here))
        {
            if (_sea[next] || Hops(next, home) != remaining - 1 || !RefugePassageOpen(here, next))
            {
                continue;
            }

            if (next == home || (!Suffers(next, hardship) && !WarIn(next)
                && SafeRefugeeHop(next, home, hardship, remaining - 1) >= 0))
            {
                return next;
            }
        }
        return -1;
    }

    private void NoteRefugeeReturn(Character person, int region)
    {
        if (SoulOf(person.Id) is not { } soul)
        {
            return;
        }

        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = soul.Memories[i];
            if (memory.Kind is MemoryKind.DisplacedByHardship or MemoryKind.StayedWithFamilyAfterRelief or MemoryKind.ReturnedAfterRelief)
            {
                return;
            }

            if (memory.Kind == MemoryKind.ReturningAfterRelief && memory.Region == region
                && Day - memory.Day <= FreshTalkDays && !Suffers(region, memory.Value) && !WarIn(region))
            {
                soul.Memories.RemoveAt(i);
                soul.Remember(new Memory(Day, MemoryKind.ReturnedAfterRelief, memory.Other, region, memory.Value));
                return;
            }
        }
    }
}
