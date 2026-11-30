using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Life on the road: the events that befall people outside every court. They use the court-event content with the
/// subject "road"; a hero's player answers them, captains and chiefs answer by their nature, and the other person
/// in them is one of the subject's companions or a fellow traveller standing in the same place.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Odds in one that something befalls a given person of the road on a given day.</summary>
    public const int RoadEventOdds = 12;

    private List<CourtEventDef>? _roadEventDefs;
    private List<CourtEventDef>? _courtOnlyEventDefs;

    /// <summary>The events of the road, in content order.</summary>
    public IReadOnlyList<CourtEventDef> RoadEventDefs => _roadEventDefs ??= CourtEventDefs.Where(d => d.Subject == CourtEventSubject.Road && !d.ChainOnly && !d.Artifact).ToList();

    /// <summary>The events that happen at court, in content order.</summary>
    public IReadOnlyList<CourtEventDef> CourtOnlyEventDefs => _courtOnlyEventDefs ??= CourtEventDefs.Where(d => d.Subject != CourtEventSubject.Road && !d.ChainOnly && !d.Dilemma && !d.Artifact).ToList();

    /// <summary>Whose road has events of its own: a hero outside every court, and anyone leading a band or a gang there.</summary>
    private bool RoadSubject(Character person) =>
        person.IsAlive && person.Faction < 0 && person.Post is (CharacterPost.Drifter or CharacterPost.Captain or CharacterPost.Chief)
        && (IsHero(person.Id) || person.Post != CharacterPost.Drifter) && person.IsAdultAt(Day, DaysPerYear);

    private void RoadEventsDaily()
    {
        IReadOnlyList<CourtEventDef> defs = RoadEventDefs;
        if (defs.Count == 0)
        {
            return;
        }

        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (!RoadSubject(person) || Awaiting(person.Id) || Random.NextInt(RoadEventOdds) != 0)
            {
                continue;
            }

            FireRoadEvent(person, defs);
        }
    }

    private void FireRoadEvent(Character subject, IReadOnlyList<CourtEventDef> defs)
    {
        int total = 0;
        for (int d = 0; d < defs.Count; d++)
        {
            if (RoadEventFits(defs[d], subject))
            {
                total += defs[d].Weight;
            }
        }

        if (total == 0)
        {
            return;
        }

        int roll = Random.NextInt(total);
        CourtEventDef? def = null;
        for (int d = 0; d < defs.Count && def is null; d++)
        {
            if (!RoadEventFits(defs[d], subject))
            {
                continue;
            }

            if (roll < defs[d].Weight)
            {
                def = defs[d];
            }

            roll -= defs[d].Weight;
        }

        def ??= defs[0];
        int other = def.Other is null ? -1 : RoadOther(subject, def.Other == "rival");
        var pending = new PendingCourtEvent(_nextCourtEventId++, def.Id, subject.Id, other, -1, Day, Day + CourtEventDays);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CourtEventFired, LocationOf(subject), -1, -1, -1, subject.Id, other, Value: IndexOfEvent(def.Id), Amount: pending.Id));
        if (IsHero(subject.Id))
        {
            _pendingCourtEvents.Add(pending);
            return;
        }

        Resolve(pending, NaturalChoice(def, subject));
    }

    private bool RoadEventFits(CourtEventDef def, Character subject) =>
        subject.Stress >= def.MinStress && (!def.Married || subject.Spouse >= 0) && HasAnyTrait(subject, def.RequiresTraits)
        && (def.Other is null || RoadOther(subject, def.Other == "rival") >= 0);

    /// <summary>
    /// The other person of a road event: the companion the subject likes least or best, or failing a company, a grown
    /// drifter standing in the same place. Ties go to the lower id.
    /// </summary>
    private int RoadOther(Character subject, bool rival)
    {
        int pick = -1;
        int best = int.MinValue;
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.IsAlive && person.Post == CharacterPost.Companion && person.Follows == subject.Id)
            {
                int score = rival ? -subject.RelationWith(person.Id) : subject.RelationWith(person.Id);
                if (score > best)
                {
                    best = score;
                    pick = person.Id;
                }
            }
        }

        if (pick >= 0)
        {
            return pick;
        }

        int where = LocationOf(subject);
        if (where < 0)
        {
            return -1;
        }

        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.Id == subject.Id || !person.IsAlive || person.Post != CharacterPost.Drifter || person.Region != where || !person.IsAdultAt(Day, DaysPerYear))
            {
                continue;
            }

            int score = rival ? -subject.RelationWith(person.Id) : subject.RelationWith(person.Id);
            if (score > best)
            {
                best = score;
                pick = person.Id;
            }
        }

        return pick;
    }
}
