using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

public enum SuccessionSource { Named, HouseSeat, Child, Spouse, Disciple, Sibling, Sworn }

/// <summary>The eligible person who would take over the hero's story, and which rule puts them first.</summary>
public readonly record struct HeroSuccession(int Person, SuccessionSource Source);

/// <summary>
/// The hero's line: when a played hero dies their story passes to an heir, the way a house outlives its head. The
/// successor the hero named comes first, then the heir named to the seat of a house the hero heads; else the
/// eldest grown child takes it up, else the widow or widower, else the first disciple taken, else the eldest grown
/// sibling, else a sworn kin; the
/// heir inherits the purse, the house and the bag, and becomes the played hero in the dead one's place. With nobody
/// to follow, the line ends and the world goes on without a player in it.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Who would take up the person's story if they died now, or -1 when nobody could.</summary>
    public int HeirOf(Character person) => SuccessionOf(person)?.Person ?? -1;

    public HeroSuccession? SuccessionOf(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        if (DailyOf(person.Id) is { Heir: >= 0 } days && CharacterById(days.Heir) is { } named && CouldInherit(named, person.Id))
        {
            return new HeroSuccession(named.Id, SuccessionSource.Named);
        }

        if (HouseOf(person) is { } house && house.Head == person.Id && house.Heir >= 0 && CharacterById(house.Heir) is { } seatHeir && CouldInherit(seatHeir, person.Id))
        {
            return new HeroSuccession(seatHeir.Id, SuccessionSource.HouseSeat);
        }

        int heir = EldestGrown(p => p.Father == person.Id || p.Mother == person.Id, person.Id);
        if (heir >= 0)
        {
            return new HeroSuccession(heir, SuccessionSource.Child);
        }

        if (person.Spouse >= 0 && CharacterById(person.Spouse) is { } spouse && CouldInherit(spouse, person.Id))
        {
            return new HeroSuccession(spouse.Id, SuccessionSource.Spouse);
        }

        heir = FirstDiscipleWhoCouldInherit(person);
        if (heir >= 0)
        {
            return new HeroSuccession(heir, SuccessionSource.Disciple);
        }

        heir = EldestGrown(p => (person.Father >= 0 && p.Father == person.Father) || (person.Mother >= 0 && p.Mother == person.Mother), person.Id);
        if (heir >= 0)
        {
            return new HeroSuccession(heir, SuccessionSource.Sibling);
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

        return sworn >= 0 ? new HeroSuccession(sworn, SuccessionSource.Sworn) : null;
    }

    /// <summary>The person the hero has named as heir, or -1 when the custom (eldest child, spouse, sibling, sworn kin) decides.</summary>
    public int NamedSuccessorOf(int characterId) => DailyOf(characterId)?.Heir ?? -1;

    /// <summary>
    /// Why the hero cannot name the person heir now: "self" (dead or themselves), "state" (either is a child or a prisoner, or
    /// the person is a played hero), "post" (neither kin nor a companion of the hero's), "successor"
    /// (already named) or null when they can. Kin are children, spouse, siblings and sworn kin.
    /// </summary>
    public string? SuccessorObstacle(Character hero, Character person)
    {
        ArgumentNullException.ThrowIfNull(hero);
        ArgumentNullException.ThrowIfNull(person);
        if (!hero.IsAlive || !person.IsAlive || hero.Id == person.Id)
        {
            return "self";
        }

        if (hero.Post is CharacterPost.Child or CharacterPost.Prisoner || hero.HeldBy >= 0)
        {
            return "state";
        }

        if (!CouldInherit(person, hero.Id) || person.Post == CharacterPost.Prisoner || person.HeldBy >= 0)
        {
            return "state";
        }

        if (!IsKinOrCompanion(hero, person))
        {
            return "post";
        }

        return NamedSuccessorOf(hero.Id) == person.Id ? "successor" : null;
    }

    private bool IsKinOrCompanion(Character hero, Character person) =>
        person.Father == hero.Id || person.Mother == hero.Id || hero.Spouse == person.Id
        || (hero.Father >= 0 && person.Father == hero.Father) || (hero.Mother >= 0 && person.Mother == hero.Mother)
        || hero.IsSwornTo(person.Id) || (person.Post == CharacterPost.Companion && person.Follows == hero.Id)
        || IsDiscipleOf(hero.Id, person.Id);

    private void NameSuccessor(NameSuccessorCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        Character? person = CharacterById(command.CharacterId);
        if (hero is null || person is null || !IsHero(hero.Id) || SuccessorObstacle(hero, person) is not null)
        {
            return;
        }

        Daily(hero).Heir = person.Id;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.SuccessorNamed, LocationOf(hero), -1, -1, hero.Faction, hero.Id, person.Id));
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

    private static bool FollowsAsCompanion(Character person, int leader) =>
        person.IsAlive && person.Post == CharacterPost.Companion && person.Follows == leader;

    private int CompanionsAvailableToPass(Character elder, Character heir) =>
        Math.Max(0, CompanionCount(elder.Id) - (FollowsAsCompanion(heir, elder.Id) ? 1 : 0));

    private int CompanionHandoffCount(Character elder, Character heir) =>
        Math.Min(CompanionsAvailableToPass(elder, heir), Math.Max(0, CompanionSlots(heir) - CompanionCount(heir.Id)));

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

        int count = CompanionHandoffCount(late, heir);
        if (FollowsAsCompanion(heir, late.Id))
        {
            // A companion who takes up the story stops riding behind anyone: they stand where the company stood.
            heir.Follows = -1;
            heir.Post = CharacterPost.Drifter;
            heir.Faction = -1;
            heir.Loyalty = 0;
        }

        int followed = 0;
        int where = LocationOf(heir);
        for (int i = 0; i < _people.Count && followed < count; i++)
        {
            Character person = _people[i];
            if (FollowsAsCompanion(person, late.Id))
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
        PassStory(late, heir, LineagePassing.Death);
    }
}
