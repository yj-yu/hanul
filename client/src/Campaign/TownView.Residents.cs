using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private const int ResidentSlots = 9;
    private const int VisitorSlots = 3;
    private readonly List<int> _arrivingResidents = new(VisitorSlots);
    private CampaignRun? _residentRun;
    private int _residentTick;

    private bool CanShowResident(Character person) => _run is { } run && person.Id != run.HeroId
        && person.Post != CharacterPost.Prisoner && person.IsAdultAt(run.World.Day, run.World.DaysPerYear)
        && run.StationaryTownOf(person) == _region;

    private bool ResidentStillHere(Npc npc) => _run?.World.CharacterById(npc.Id) is { } person && CanShowResident(person);

    private int AddRoadAcquaintances(CampaignRun run)
    {
        if (run.World.SoulOf(run.HeroId)?.Memories is not { } memories)
        {
            return 0;
        }

        int count = 0;
        for (int i = memories.Count - 1; i >= 0 && count < VisitorSlots; i--)
        {
            Memory memory = memories[i];
            if (memory.Kind == MemoryKind.RoadGreeting && run.World.CharacterById(memory.Other) is { } person
                && CanShowResident(person) && run.World.RemembersRoadGreeting(person.Id, run.HeroId)
                && !_npcs.Exists(npc => npc.Id == person.Id))
            {
                AddNamedResident(person);
                count++;
            }
        }

        return count;
    }

    private void AddNamedResident(Character person)
    {
        bool armed = person.Post is CharacterPost.General or CharacterPost.Governor or CharacterPost.Ruler or CharacterPost.Captain;
        int look = armed || _sprites is null ? -1 : _sprites.FolkLookFor(person.Sex == Sex.Female, person.Id);
        _npcs.Add(new Npc(person.Id, person.Culture, look) { Position = SpacedStreetSpawn(near: true) });
    }

    private void TrackResidents(CampaignRun run)
    {
        StopTrackingResidents();
        _residentRun = run;
        _residentTick = run.World.Tick;
        run.EventSeen += ResidentEvent;
    }

    private void StopTrackingResidents()
    {
        if (_residentRun is { } run)
        {
            run.EventSeen -= ResidentEvent;
            _residentRun = null;
        }

        _arrivingResidents.Clear();
    }

    private void ResidentEvent(CampaignEvent item)
    {
        if (_residentRun is { } run && item.Kind == CampaignEventKind.Arrived && item.Region == _region && item.CharacterA >= 0
            && item.CharacterA != run.HeroId && _arrivingResidents.Count < ResidentSlots + VisitorSlots
            && !_arrivingResidents.Contains(item.CharacterA))
        {
            _arrivingResidents.Add(item.CharacterA);
        }
    }

    private void RefreshResidents()
    {
        if (_residentRun is not { } run || (_residentTick == run.World.Tick && _arrivingResidents.Count == 0))
        {
            return;
        }

        _residentTick = run.World.Tick;
        int named = 0;
        for (int i = _npcs.Count - 1; i >= 0; i--)
        {
            Npc npc = _npcs[i];
            if (npc.Id < 0)
            {
                continue;
            }

            if (ResidentStillHere(npc))
            {
                named++;
                continue;
            }

            if (_chatNpc == npc)
            {
                EndChat();
            }
            if (_nearNpc == npc)
            {
                _nearNpc = null;
            }
            if (_hoverNpc == npc)
            {
                _hoverNpc = null;
            }
            if (_pendingNpc == npc)
            {
                ClearWalk();
            }
            npc.Indoors = true;
            _npcs.RemoveAt(i);
        }

        foreach (int id in _arrivingResidents)
        {
            if (named >= ResidentSlots + VisitorSlots)
            {
                break;
            }

            if (run.World.CharacterById(id) is { } person && CanShowResident(person) && !_npcs.Exists(npc => npc.Id == id))
            {
                AddNamedResident(person);
                named++;
            }
        }
        _arrivingResidents.Clear();
    }
}
