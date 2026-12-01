using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    // A rumour dates the reported visit. HeardIn is the town where that story is now known.
    private const int PersonMeetingClueDays = 40;

    internal readonly record struct PersonTrailClue(int Region, int Day, int HeardIn);

    internal int StationaryTownOf(Character person)
    {
        if (!person.IsAlive || person.TravelTo >= 0 || person.HeldBy >= 0 || World.IsJailed(person))
        {
            return -1;
        }

        if (person.Follows >= 0 && World.CharacterById(person.Follows) is { IsAlive: true, Follows: < 0 } leader)
        {
            return StationaryTownOf(leader);
        }

        Army? army = World.ArmyById(person.Army) ?? World.OfficerArmyOf(person);
        int where = army is { IsAlive: true }
            ? army.State == ArmyState.Idle ? army.Node : -1
            : person.Region;
        return World.HasTown(where) ? where : -1;
    }

    internal PersonTrailClue? PersonTrailFor(Character actor, int person, int here) =>
        PersonTrailClues(actor, here).TryGetValue(person, out PersonTrailClue clue) ? clue : null;

    private Dictionary<int, PersonTrailClue> PersonTrailClues(Character actor, int here)
    {
        var trails = new Dictionary<int, PersonTrailClue>();
        int day = World.Day;
        if (World.SoulOf(actor.Id) is { } soul)
        {
            foreach (Memory memory in soul.Memories)
            {
                if (memory.Kind == MemoryKind.Met && memory.Other >= 0 && memory.Day >= 0 && memory.Day <= day
                    && day - memory.Day <= PersonMeetingClueDays && World.HasTown(memory.Region)
                    && (!trails.TryGetValue(memory.Other, out PersonTrailClue old) || memory.Day >= old.Day))
                {
                    trails[memory.Other] = new PersonTrailClue(memory.Region, memory.Day, HeardIn: -1);
                }
            }
        }

        if (!World.HasTown(here))
        {
            return trails;
        }

        foreach (Rumour rumour in World.Rumours)
        {
            if (rumour.Subject < 0 || rumour.Planted || rumour.Debunked || rumour.Day < 0 || rumour.Day > day
                || day - rumour.Day > CampaignWorld.RumourDays
                || rumour.Kind is not (RumourKind.Homecoming or RumourKind.Learned or RumourKind.Wandered)
                || !World.HasTown(rumour.Region) || !World.RumourKnownAt(rumour, here))
            {
                continue;
            }

            if (!trails.TryGetValue(rumour.Subject, out PersonTrailClue old) || rumour.Day > old.Day
                || (rumour.Day == old.Day && old.HeardIn >= 0))
            {
                trails[rumour.Subject] = new PersonTrailClue(rumour.Region, rumour.Day, here);
            }
        }

        return trails;
    }
}
