using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

/// <summary>
/// The hero's line: when a played hero dies their story passes to an heir, the way a house outlives its head. The
/// eldest grown child takes it up, else the widow or widower, else the eldest grown sibling, else a sworn kin; the
/// heir inherits the purse, the house and the bag, and becomes the played hero in the dead one's place. With nobody
/// to follow, the line ends and the world goes on without a player in it.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Who would take up the person's story if they died now, or -1 when nobody could.</summary>
    public int HeirOf(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        int heir = EldestGrown(p => p.Father == person.Id || p.Mother == person.Id, person.Id);
        if (heir >= 0)
        {
            return heir;
        }

        if (person.Spouse >= 0 && CharacterById(person.Spouse) is { } spouse && CouldInherit(spouse, person.Id))
        {
            return spouse.Id;
        }

        heir = EldestGrown(p => (person.Father >= 0 && p.Father == person.Father) || (person.Mother >= 0 && p.Mother == person.Mother), person.Id);
        if (heir >= 0)
        {
            return heir;
        }

        int sworn = -1;
        for (int i = 0; i < person.Sworn.Count; i++)
        {
            int id = person.Sworn[i];
            if ((sworn < 0 || id < sworn) && CharacterById(id) is { } kin && CouldInherit(kin, person.Id))
            {
                sworn = id;
            }
        }

        return sworn;
    }

    private bool CouldInherit(Character person, int late) =>
        person.Id != late && person.IsAlive && person.Post != CharacterPost.Child && person.IsAdultAt(Day, DaysPerYear) && !IsHero(person.Id);

    /// <summary>The eldest living grown person the test picks out (lower id on the same birthday), or -1.</summary>
    private int EldestGrown(Func<Character, bool> kin, int late)
    {
        int best = -1;
        int bestBirth = int.MaxValue;
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (kin(person) && CouldInherit(person, late) && person.BirthDay < bestBirth)
            {
                best = person.Id;
                bestBirth = person.BirthDay;
            }
        }

        return best;
    }

    /// <summary>
    /// The late hero's companions go over to the heir, in id order, as far as the heir's company has room; the rest
    /// part ways as they would at any leader's death. Returns how many followed.
    /// </summary>
    private int PassCompanions(Character late, int heirId)
    {
        Character? heir = CharacterById(heirId);
        if (heir is null || !heir.IsAlive)
        {
            return 0;
        }

        int room = CompanionSlots(heir) - CompanionCount(heirId);
        int followed = 0;
        int where = LocationOf(heir);
        for (int i = 0; i < _people.Count && followed < room; i++)
        {
            Character person = _people[i];
            if (person.IsAlive && person.Post == CharacterPost.Companion && person.Follows == late.Id)
            {
                person.Follows = heirId;
                if (where >= 0)
                {
                    person.Region = where;
                }

                followed++;
            }
        }

        return followed;
    }

    /// <summary>Hands a dead hero's story to their heir, or ends the line; called from the death with the heir chosen beforehand.</summary>
    private void HeroLineOnDeath(Character late, int heirId, int followed)
    {
        int at = _heroes.BinarySearch(late.Id);
        if (at < 0)
        {
            return;
        }

        _heroes.RemoveAt(at);
        int where = LocationOf(late);
        Character? heir = heirId >= 0 ? CharacterById(heirId) : null;
        if (heir is null || !heir.IsAlive)
        {
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.HeroLineEnded, where, -1, -1, late.Faction, late.Id));
            return;
        }

        int slot = _heroes.BinarySearch(heir.Id);
        if (slot < 0)
        {
            _heroes.Insert(~slot, heir.Id);
        }

        if (late.Silver > 0)
        {
            heir.Silver += late.Silver;
            late.Silver = 0;
        }

        if (DailyOf(late.Id) is { } lateDays)
        {
            DailyRecord days = Daily(heir);
            Agenda(heir);
            if (days.Home < 0)
            {
                days.Home = lateDays.Home;
            }

            days.Rations = Math.Min(MaxRations, days.Rations + lateDays.Rations);
            lateDays.Rations = 0;
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.HeirSucceeded, LocationOf(heir), -1, -1, heir.Faction, heir.Id, late.Id, Amount: followed));
    }
}
