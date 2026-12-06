using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

public readonly record struct PersonalSupportRequest(int Silver);

public sealed partial class CampaignWorld
{
    private const int PersonalSupportInterval = 4;
    private const int PersonalSupportRestDays = 8;
    private const int PersonalSupportRefusalDays = 24;
    private const int PersonalSupportGratitudeDays = 60;
    private const int PersonalSupportPeoplePerTown = 8;
    private const int PersonalSupportContactsPerPerson = 12;
    private const int PersonalSupportSilverTarget = 18;
    private const int PersonalSupportStress = 24;
    private const int PersonalSupportHardshipDays = 12;

    // LifeAsked uses nonnegative indices for authored dealings and negative keys for internal cooldowns.
    private const int PersonalSupportLastMeeting = -4;

    /// <summary>Let one resident ask a known person for help during the town's scheduled morning.</summary>
    internal void TryPersonalSupport(int region, IReadOnlyList<int> people)
    {
        if (people.Count < 2 || (Day + region) % PersonalSupportInterval != 0
            || CityAt(region) is null || _regions[region].CapturingFaction >= 0)
        {
            return;
        }

        // Rotate through the already assembled town group. Older or earlier-created people do not own the first slots.
        int round = Day / PersonalSupportInterval;
        int start = (round * PersonalSupportPeoplePerTown + region) % people.Count;
        int count = Math.Min(people.Count, PersonalSupportPeoplePerTown);
        for (int i = 0; i < count; i++)
        {
            if (TryReturnPersonalFavor(_people[people[(start + i) % people.Count]], region))
            {
                return;
            }
        }

        for (int i = 0; i < count; i++)
        {
            Character requester = _people[people[(start + i) % people.Count]];
            if (SupportNeeded(requester) is not { } need || !CanExchangePersonalSupport(requester, region))
            {
                continue;
            }

            if (ChoosePersonalSupportContact(requester, region, need.Silver, round) is { } contact)
            {
                ResolvePersonalSupport(requester, contact, region, need.Silver);
                return;
            }
        }
    }

    private PersonalSupportRequest? SupportNeeded(Character requester)
    {
        bool recovering = HasUnsharedHardship(requester);
        int silver = !recovering && requester.Silver < PersonalSupportSilverTarget
            ? Math.Min(6, PersonalSupportSilverTarget - Math.Max(0, requester.Silver)) : 0;
        return silver > 0 || requester.Stress >= PersonalSupportStress || recovering ? new(silver) : null;
    }

    public PersonalSupportRequest? PersonalSupportAskedOf(Character hero, Character requester)
    {
        int region = LocationOf(hero);
        if (hero.Id == requester.Id || !IsHero(hero.Id) || LifeStateObstacle(hero) is not null
            || CityAt(region) is null || _regions[region].CapturingFaction >= 0
            || !CanExchangePersonalSupport(requester, region) || !SupportMeetingDue(hero)
            || requester.Nemesis == hero.Id
            || requester.Faction >= 0 && hero.Faction >= 0 && AtWar(requester.Faction, hero.Faction)
            || SoulOf(requester.Id)?.LastWith(hero.Id, MemoryKind.PersonalSupportTurnedDown) >= Day - PersonalSupportRefusalDays
            || SupportNeeded(requester) is not { } need)
            return null;

        AiPersonality temperament = PersonalityOf(requester);
        int threshold = (need.Silver > 0 ? 20 : 26) - temperament.Sociability / 4;
        int regard = requester.RelationWith(hero.Id);
        return regard > 0 && SupportTrust(requester, hero, regard) > threshold ? need : null;
    }

    private bool HasUnsharedHardship(Character person)
    {
        if (SoulOf(person.Id) is not { } soul)
        {
            return false;
        }

        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = soul.Memories[i];
            if (Day - memory.Day > PersonalSupportHardshipDays || memory is { Kind: MemoryKind.PersonalSupportReceived, Value: 0 })
            {
                break;
            }

            if (memory.Kind is MemoryKind.Mourned or MemoryKind.MournedBattleDead
                or MemoryKind.DisplacedByHardship or MemoryKind.DisplacedByMarketHunger)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A resident can return a remembered favor once, when the traveler is short of food and money.</summary>
    public int FavorProvisionsFrom(Character hero, Character donor)
    {
        int region = LocationOf(hero);
        if (hero.Id == donor.Id || !IsHero(hero.Id) || !FeelsNeeds(hero) || DailyObstacle(hero) is not null
            || hero.Silver > 2 * MealPrice || DailyOf(hero.Id) is not { Rations: 0 }
            || CityAt(region) is not { Peril: 0 } city || _regions[region].CapturingFaction >= 0
            || !CanExchangePersonalSupport(donor, region) || donor.Nemesis == hero.Id
            || donor.RelationWith(hero.Id) <= 0
            || donor.Faction >= 0 && hero.Faction >= 0 && AtWar(donor.Faction, hero.Faction)
            || SoulOf(donor.Id) is not { } soul)
        {
            return 0;
        }

        int favor = soul.LastWith(hero.Id, MemoryKind.PersonalSupportReceived);
        if (favor < Day - PersonalSupportGratitudeDays
            || LastFavorSettled(soul, hero.Id) >= favor
            || !FoodStatus(city, 0).HasRoomToFeedReturnees)
        {
            return 0;
        }

        return Math.Clamp((donor.Silver - PersonalSupportSilverTarget) / MealPrice, 0, 2);
    }

    private void AcceptFavorProvisions(Character hero, Character donor, int rations, int region)
    {
        donor.Silver -= rations * MealPrice;
        Daily(hero).Rations += rations;
        hero.ChangeRelation(donor.Id, 3);
        SoulOf(donor.Id)!.Remember(new Memory(Day, MemoryKind.ReturnedPersonalSupport, hero.Id, region, rations));
        SoulOf(hero.Id)?.Remember(new Memory(Day, MemoryKind.PersonalFavorProvisionsReceived, donor.Id, region, rations));
    }

    private Character? ChoosePersonalSupportContact(Character requester, int region, int silver, int round)
    {
        List<Relation> relations = requester.Relations;
        if (relations.Count == 0)
        {
            return null;
        }

        AiPersonality temperament = PersonalityOf(requester);
        int bestScore = (silver > 0 ? 20 : 26) - temperament.Sociability / 4;
        Soul? soul = SoulOf(requester.Id);
        Character? best = null;
        int start = (round * PersonalSupportContactsPerPerson + requester.Id) % relations.Count;
        int count = Math.Min(relations.Count, PersonalSupportContactsPerPerson);
        for (int i = 0; i < count; i++)
        {
            Relation relation = relations[(start + i) % relations.Count];
            if (relation.Value <= 0
                || soul?.LastWith(relation.Other, MemoryKind.PersonalSupportTurnedDown) >= Day - PersonalSupportRefusalDays
                || CharacterById(relation.Other) is not { } contact
                || !CanExchangePersonalSupport(contact, region) || requester.Nemesis == contact.Id
                || requester.Faction >= 0 && contact.Faction >= 0 && AtWar(requester.Faction, contact.Faction))
            {
                continue;
            }

            // The request is based on the initiator's own trust and experience.
            int score = SupportTrust(requester, contact, relation.Value);

            if (score > bestScore || (score == bestScore && best is not null && contact.Id < best.Id))
            {
                best = contact;
                bestScore = score;
            }
        }

        return best;
    }

    private int SupportTrust(Character requester, Character contact, int regard)
    {
        int score = regard + (requester.Spouse == contact.Id || requester.IsSwornTo(contact.Id) ? 18 : 0);
        if (SoulOf(requester.Id) is { } soul && (soul.LastWith(contact.Id, MemoryKind.SharedMarketShift) >= Day - CoworkerMemoryDays
            || soul.LastWith(contact.Id, MemoryKind.FoughtBeside) >= Day - 90))
            score += 12;
        return score;
    }

    private bool CanExchangePersonalSupport(Character person, int region)
    {
        if (person.Region != region || !Mingles(person) || !HasOwnWill(person) || IsAsleep(person) || IsBusy(person))
        {
            return false;
        }

        return SupportMeetingDue(person);
    }

    private bool SupportMeetingDue(Character person)
    {
        if (LifeOf(person.Id) is { } life)
        {
            for (int i = life.Asked.Count - 1; i >= 0; i--)
            {
                LifeAsked entry = life.Asked[i];
                if (entry.Interaction == PersonalSupportLastMeeting)
                {
                    return Day - entry.Day >= PersonalSupportRestDays;
                }
            }
        }

        return true;
    }

    private void ResolvePersonalSupport(Character requester, Character contact, int region, int silver)
    {
        AiPersonality temperament = PersonalityOf(contact);
        int resolve = OpinionOf(contact, requester) + temperament.Compassion / 3 + temperament.Honor / 5;
        if (SoulOf(contact.Id)?.LastWith(requester.Id, MemoryKind.PersonalSupportReceived) >= Day - PersonalSupportGratitudeDays)
        {
            resolve += 12;
        }

        int reserve = PersonalSupportSilverTarget + Math.Max(0, temperament.Greed) / 10;
        bool accepted = contact.Nemesis != requester.Id && (silver > 0
            ? resolve >= 10 && contact.Silver >= reserve + silver
            : resolve + temperament.Sociability / 5 >= 6 && contact.Stress < 70);

        ApplyPersonalSupport(requester, contact, region, silver, accepted);
    }

    private void ApplyPersonalSupport(Character requester, Character contact, int region, int silver, bool accepted)
    {
        RememberPersonalSupport(requester, contact,
            accepted ? MemoryKind.PersonalSupportReceived : MemoryKind.PersonalSupportTurnedDown, region, silver);
        RememberPersonalSupport(contact, requester,
            accepted ? MemoryKind.PersonalSupportGiven : MemoryKind.PersonalSupportDeclined, region, silver);

        if (!accepted)
        {
            return;
        }

        contact.Silver -= silver;
        requester.Silver += silver;
        AddStress(requester, silver > 0 ? -3 : -8);
        requester.ChangeRelation(contact.Id, 5);
        contact.ChangeRelation(requester.Id, 2);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.PersonalSupport, region, -1, -1, -1,
            requester.Id, contact.Id, Amount: silver));
    }

    private void RememberPersonalSupport(Character person, Character other, MemoryKind kind, int region, int silver)
    {
        LifeRecord life = Life(person);
        life.Asked.RemoveAll(static entry => entry.Interaction == PersonalSupportLastMeeting);
        life.Asked.Add(new LifeAsked(other.Id, PersonalSupportLastMeeting, Day));
        SoulOf(person.Id)?.Remember(new Memory(Day, kind, other.Id, region, silver));
    }
}
