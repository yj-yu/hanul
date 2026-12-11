using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>A step of an event chain waiting for its day: the event, the person it comes back to, and the court.</summary>
public sealed record ScheduledCourtEvent(ContentId EventId, int Subject, int Other, int Court, int Day)
{
    public RoadRestStop? RestStop { get; init; }
}

/// <summary>
/// 연쇄 사건: an answer to a court or road event may lead on to another event some days later for the same person,
/// so a theft becomes a trail and then a confession. Steps marked chain-only are never drawn on their own. A step
/// waits while its person has another event open, and is dropped when they die.
/// </summary>
public sealed partial class CampaignWorld
{
    private const int RoadReunionWaitDays = 18;
    private readonly List<ScheduledCourtEvent> _chains = new();

    public IReadOnlyList<ScheduledCourtEvent> ScheduledCourtEvents => _chains;

    private void ScheduleFollowUp(CourtEventOption chosen, Character subject, PendingCourtEvent pending)
    {
        if (chosen.Next is not { } next || !subject.IsAlive)
        {
            return;
        }

        if (next.Odds < 100 && Random.NextInt(100) >= next.Odds)
        {
            return;
        }

        RoadRestStop? stop = RestKindForFollowUp(next.Event) is { } kind
            ? RoadRestStopFromDirections(subject, pending, kind) : null;
        _chains.Add(new ScheduledCourtEvent(next.Event, subject.Id, pending.Other, pending.Court, Day + next.Days) { RestStop = stop });
    }

    private void ChainsDaily()
    {
        for (int i = 0; i < _chains.Count; i++)
        {
            ScheduledCourtEvent step = _chains[i];
            Character? subject = CharacterById(step.Subject);
            if (subject is null || !subject.IsAlive || !_content.TryGetCourtEvent(step.EventId, out CourtEventDef? def))
            {
                _chains.RemoveAt(i--);
                continue;
            }

            if (def!.Other == "same_traveller")
            {
                if (!RoadStoryParticipant(subject) || CharacterById(step.Other) is not { IsAlive: true } other
                    || Day - step.Day > RoadReunionWaitDays)
                {
                    _chains.RemoveAt(i--);
                    continue;
                }

                int region = LocationOf(subject);
                if (!AtRestForSaga(subject) || CityAt(region) is null || !SagaSubjectIsHere(other.Id, region))
                {
                    continue;
                }
            }

            if (Day < step.Day || Awaiting(subject.Id))
            {
                continue;
            }

            _chains.RemoveAt(i--);
            FireChainStep(def!, subject, step);
        }
    }

    internal void FireChainStep(CourtEventDef def, Character subject, ScheduledCourtEvent step)
    {
        Character? other = CharacterById(step.Other);
        int otherId = other is not null && other.IsAlive ? other.Id : -1;
        int court = def.Subject == CourtEventSubject.Road ? -1 : ValidFaction(subject.Faction) ? subject.Faction : step.Court;
        var pending = new PendingCourtEvent(_nextCourtEventId++, def.Id, subject.Id, otherId, court, Day, Day + CourtEventDays)
        {
            RestStop = step.RestStop,
        };
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CourtEventFired, LocationOf(subject), -1, -1, court, subject.Id, otherId, Value: IndexOfEvent(def.Id), Amount: pending.Id));
        if (IsHero(subject.Id) || subject.Post == CharacterPost.Ruler)
        {
            _pendingCourtEvents.Add(pending);
            return;
        }

        Resolve(pending, NaturalChoice(def, subject, pending));
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteChainHash(StateHasher hasher)
    {
        hasher.Add(_chains.Count);
        for (int i = 0; i < _chains.Count; i++)
        {
            ScheduledCourtEvent step = _chains[i];
            hasher.Add(step.EventId.Value);
            hasher.Add(step.Subject);
            hasher.Add(step.Other);
            hasher.Add(step.Court);
            hasher.Add(step.Day);
        }
    }

    private void SaveChains(SimWriter writer)
    {
        writer.WriteInt32(_chains.Count);
        for (int i = 0; i < _chains.Count; i++)
        {
            ScheduledCourtEvent step = _chains[i];
            writer.WriteString(step.EventId.Value);
            writer.WriteInt32(step.Subject);
            writer.WriteInt32(step.Other);
            writer.WriteInt32(step.Court);
            writer.WriteInt32(step.Day);
        }
    }

    private void LoadChains(SimReader reader)
    {
        _chains.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            var id = ContentId.Parse(reader.ReadString());
            int subject = reader.ReadInt32();
            int other = reader.ReadInt32();
            int court = reader.ReadInt32();
            int day = reader.ReadInt32();
            _chains.Add(new ScheduledCourtEvent(id, subject, other, court, day));
        }
    }
}
