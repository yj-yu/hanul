using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private const int ResidentSlots = 9;
    private const int VisitorSlots = 3;
    private readonly List<(int Person, int From)> _arrivingResidents = new(VisitorSlots);
    private CampaignRun? _residentRun;
    private int _residentTick;
    private int AddSagaResidents(int available)
    {
        if (available <= 0)
        {
            return 0;
        }

        int added = 0;
        foreach (int id in _run!.SagaGreetingsAt(_region).Keys)
        {
            if (added == available)
            {
                break;
            }

            if (_run!.World.CharacterById(id) is { } person && CanShowResident(person)
                && !_npcs.Exists(npc => npc.Id == id))
            {
                AddNamedResident(person);
                added++;
            }
        }

        return added;
    }

    private bool CanShowResident(Character person) => _run is { } run && person.Id != run.HeroId
        && person.Post != CharacterPost.Prisoner && person.IsAdultAt(run.World.Day, run.World.DaysPerYear)
        && run.StationaryTownOf(person) == _region;

    private bool ResidentStillHere(Npc npc) => _run?.World.CharacterById(npc.Id) is { } person && CanShowResident(person);

    private int AddRoadAcquaintances(CampaignRun run)
    {
        if (run.Hero is not { } hero)
            return 0;

        int count = 0;
        foreach (int id in run.World.RoadDirectionsReunions(hero).Select(reunion => reunion.Guide).Distinct())
        {
            if (count == VisitorSlots)
                return count;
            if (run.World.CharacterById(id) is { } guide && CanShowResident(guide) && TryAdd(guide))
                count++;
        }

        foreach (Character recipient in run.World.People)
        {
            if (count == VisitorSlots)
                return count;
            if (CanShowResident(recipient) && run.World.RoadFoodReunionWith(hero, recipient).HasValue && TryAdd(recipient))
                count++;
        }

        if (run.World.SoulOf(hero.Id)?.Memories is not { } memories)
            return count;

        for (int i = memories.Count - 1; i >= 0 && count < VisitorSlots; i--)
        {
            Memory memory = memories[i];
            if (memory.Kind == MemoryKind.MetOnRoad && run.World.CharacterById(memory.Other) is { } person
                && CanShowResident(person) && run.World.RemembersRoadGreeting(person.Id, hero.Id) && TryAdd(person))
                count++;
        }

        return count;

        bool TryAdd(Character person)
        {
            if (_npcs.Exists(npc => npc.Id == person.Id))
                return false;
            AddNamedResident(person);
            return true;
        }
    }

    private void AddNamedResident(Character person, int from = -1)
    {
        bool armed = person.Post is CharacterPost.General or CharacterPost.Governor or CharacterPost.Ruler or CharacterPost.Captain;
        int look = armed || _sprites is null ? -1 : _sprites.FolkLookFor(person.Sex == Sex.Female, person.Id);
        var npc = new Npc(person.Id, person.Culture, look);
        if (TownArrivalPath(from) is { } arrival)
        {
            npc.Position = TileCentre(arrival.Entry);
            npc.Path = arrival.Path;
            Vector2 heading = TileCentre(npc.Path[0]) - npc.Position;
            npc.FaceAlong(heading);
            npc.Jitter = heading.Normalized().Orthogonal() * ((person.Id % 3 - 1) * 3f);
            npc.Position += npc.Jitter;
        }
        else
        {
            npc.Position = SpacedStreetSpawn(near: true);
        }
        UpdateResidentMarketShift(npc, person);
        _npcs.Add(npc);
    }

    private (Vector2I Entry, List<Vector2I> Path)? TownArrivalPath(int from)
    {
        if (_run is not { } run || _plan is not { } plan || (uint)from >= (uint)run.World.RegionCount
            || run.World.IsSea(from) || from == _region)
        {
            return null;
        }

        MapPoint origin = run.World.RegionData(from).Position;
        MapPoint town = run.World.RegionData(_region).Position;
        Vector2 approach = new Vector2((float)origin.X - town.X, (float)origin.Y - town.Y).Normalized();
        if (approach == Vector2.Zero)
        {
            return null;
        }

        Vector2I square = NearestStreet(new Vector2I(plan.CenterX, plan.CenterY));
        float bestFit = float.NegativeInfinity;
        Vector2I entry = default;
        for (int i = 0; i < plan.Tiles.Length; i++)
        {
            if (!_street[i])
            {
                continue;
            }

            int x = i % plan.Width;
            int y = i / plan.Width;
            bool boundaryRoad = !plan.Walled && (x <= 1 || y <= 1 || x >= plan.Width - 2 || y >= plan.Height - 2);
            if (plan.Tiles[i] != TownTile.Gate && !boundaryRoad)
            {
                continue;
            }

            var outward = new Vector2((x - plan.CenterX) / (float)plan.Width, (y - plan.CenterY) / (float)plan.Height);
            float fit = outward.Normalized().Dot(approach);
            if (fit > bestFit)
            {
                bestFit = fit;
                entry = new Vector2I(x, y);
            }
        }

        if (bestFit == float.NegativeInfinity)
        {
            return null;
        }

        List<Vector2I> path = PathTo(entry, square);
        return path.Count > 0 ? (entry, path) : null;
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
            && !_arrivingResidents.Exists(arrival => arrival.Person == item.CharacterA))
        {
            _arrivingResidents.Add((item.CharacterA, item.Value));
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

            if (run.World.CharacterById(npc.Id) is { } resident && CanShowResident(resident))
            {
                UpdateResidentMarketShift(npc, resident);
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

        // Give a returning traveller a chance to reach the street before filling it with routine arrivals.
        if (_arrivingResidents.Count > 0 && named < ResidentSlots + VisitorSlots && run.Hero is { } hero)
        {
            var guides = run.World.RoadDirectionsReunions(hero).Select(reunion => reunion.Guide).ToHashSet();
            foreach ((int id, int from) in _arrivingResidents)
            {
                if (run.World.CharacterById(id) is { } person && CanShowResident(person)
                    && (guides.Contains(id) || run.World.RoadFoodReunionWith(hero, person).HasValue))
                    BringArrival(id, from);
            }
        }

        named += AddSagaResidents(ResidentSlots + VisitorSlots - named);
        if (_marketDoor.HasValue && named < ResidentSlots + VisitorSlots)
        {
            IReadOnlyList<LifeNote> news = run.World.TownNewsOf(_region);
            for (int i = news.Count - 1; i >= 0 && named < ResidentSlots + VisitorSlots; i--)
            {
                LifeNote note = news[i];
                if (note.Kind == LifeNoteKind.Activity && note.Other >= 0 &&
                    (uint)note.Def < (uint)run.World.ActivityList.Count &&
                    run.World.ActivityList[note.Def].Id == CampaignWorld.MarketShiftActivity)
                {
                    BringWorker(note.Person);
                    BringWorker(note.Other);
                }
            }
        }

        foreach ((int id, int from) in _arrivingResidents)
            BringArrival(id, from);
        _arrivingResidents.Clear();

        void BringArrival(int id, int from)
        {
            if (named < ResidentSlots + VisitorSlots && run.World.CharacterById(id) is { } person
                && CanShowResident(person) && !_npcs.Exists(npc => npc.Id == id))
            {
                AddNamedResident(person, from);
                named++;
            }
        }

        void BringWorker(int id)
        {
            if (named < ResidentSlots + VisitorSlots && run.World.CharacterById(id) is { } worker
                && run.World.IsWorkingMarketShift(worker) && CanShowResident(worker)
                && !_npcs.Exists(npc => npc.Id == id))
            {
                AddNamedResident(worker);
                named++;
            }
        }
    }
}
