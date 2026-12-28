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

    // Use one street slot per role. Nobody appears until their journey has actually ended.
    private bool AddHomecomingResident(CampaignRun run, bool volunteer)
    {
        if (run.Hero is not { } hero || run.World.SoulOf(hero.Id) is not { } soul)
            return false;
        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = soul.Memories[i];
            if (run.World.Day - memory.Day >= CampaignWorld.PledgeDays)
                break;
            bool remembers = volunteer
                ? memory.Kind == MemoryKind.KitchenWatchReceived && RecentKitchenWatch(run, memory.Other) is not null
                : memory.Kind is (MemoryKind.BattlePledgeKept or MemoryKind.BattlePledgeBroken)
                    && run.World.RememberedPledge(memory.Other, hero.Id) is not null;
            if (!remembers || run.World.CharacterById(memory.Other) is not { } person || !CanShowResident(person))
                continue;
            if (_npcs.Exists(npc => npc.Id == person.Id))
                return false;
            AddNamedResident(person);
            return true;
        }
        return false;
    }

    private static Memory? RecentKitchenWatch(CampaignRun run, int person)
    {
        if (run.World.SoulOf(person) is not { } soul)
            return null;
        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = soul.Memories[i];
            if (run.World.Day - memory.Day >= CampaignWorld.PledgeDays)
                break;
            if (memory.Other != run.HeroId)
                continue;
            if (memory.Kind == MemoryKind.KitchenWatchKept)
                return memory;
            // A newer pledge or meal takes precedence, even on the same day.
            if (memory.Kind is MemoryKind.KitchenRecipient or MemoryKind.WitnessedBattlePledgeKept or MemoryKind.WitnessedBattlePledgeBroken)
                break;
        }
        return null;
    }

    private Memory? FreshWatchHere(Npc visitor, bool alreadyCalled = false)
    {
        if (visitor.Id < 0 || visitor.Talked != 0 || _run is not { HeroMode: true } run
            || RecentKitchenWatch(run, visitor.Id) is not { } watch || watch.Value != _region
            || run.World.Day - watch.Day > 1 || !ResidentStillHere(visitor)
            || (!alreadyCalled && _calledWatches.TryGetValue(visitor.Id, out Memory last) && last == watch))
            return null;
        return watch;
    }

    // After the arrival walk, take one street route toward the player. Never chase or warp.
    private bool BringWatchNews(Npc visitor)
    {
        visitor.BringingNews = false;
        var caller = PassGuestHere();
        bool returning = caller?.Person.Id == visitor.Id;
        if (!returning && FreshWatchHere(visitor, alreadyCalled: true) is null)
            return false;
        var route = PathTo(TileOf(visitor.Position), NearestStreet(TileOf(_hero)));
        if (route.Count == 0 && (visitor.Position.DistanceSquaredTo(_hero) >= 12f * 12f || !returning))
            return false;
        visitor.OnNewsRoute = true;
        visitor.Path = route;
        visitor.Jitter = returning && caller is { AtGate: true } ? LaneShoulder(visitor, null) : Vector2.Zero;
        return true;
    }

    // Let a recipient tell their own story, including after moving to another town.
    private static Memory? ReceivedMeal(CampaignRun run, int person, int? region = null)
    {
        if (run.World.SoulOf(person) is not { } soul)
            return null;
        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory meal = soul.Memories[i];
            if (run.World.Day - meal.Day >= CampaignWorld.PledgeDays)
                break;
            if (meal.Kind == MemoryKind.KitchenRecipient && meal.Other == run.HeroId && (region is null || meal.Region == region))
                return meal;
        }
        return null;
    }

    // A change of profession is news even when neither person has left the street.
    private readonly record struct PassCall(int Person, int Battle, bool Home, CharacterPost? NewPost, bool Delivered);
    private readonly record struct PassVisitor(Character Person, int Battle, int Origin, HearthJourney? Supper = null,
        HearthWage? Wage = null, FruitJourney? Gift = null)
    {
        public bool AtGate => Wage.HasValue || Gift.HasValue;
        public PassCall Call => new(Person.Id, Battle, Supper.HasValue, Wage.HasValue ? Person.Post : null, Gift.HasValue);
    }

    private PassCall? _calledExile;
    private PassCall? _residentCall;

    private PassVisitor? PassGuestHere()
    {
        if (_streetMeeting is not null || _run is not { HeroMode: true, Hero: { IsAlive: true } hero } run
            || run.StationaryTownOf(hero) != _region)
            return null;

        // The pass report expires after a week. A shared supper remains in the household's own record.
        HearthJourney? trip = run.World.HearthFor(hero.Id);
        // Give the person who actually received the fruit the first word, ahead of the old bedside greeting.
        if (trip is { Stage: HearthStage.Lit } home && run.World.FruitFor(hero.Id) is { Stage: FruitStage.Delivered } gift
            && gift.Battle == home.Battle && gift.Guest == home.Guest && gift.To == _region
            && run.World.CharacterById(gift.Carer) is { IsAlive: true } carer && CanShowResident(carer))
            return new PassVisitor(carer, home.Battle, home.Home, home, Gift: gift);
        if (trip is { Stage: HearthStage.Lit } lit
            && run.World.CharacterById(lit.Guest) is { IsAlive: true } guest && CanShowResident(guest))
        {
            bool together = guest.Post == CharacterPost.Companion && guest.Follows == hero.Id;
            // A former companion may have moved on. Only the real person at their current stop can speak.
            if (run.World.WageFor(hero.Id) is { } wage && wage.Battle == lit.Battle && wage.Guest == guest.Id
                && (together || guest.Post is CharacterPost.Drifter or CharacterPost.Courtier
                    or CharacterPost.General or CharacterPost.Governor or CharacterPost.Ruler))
                return new PassVisitor(guest, lit.Battle, lit.Home, lit, wage);
            if (together && lit.Home == _region)
                return new PassVisitor(guest, lit.Battle, lit.Home, lit);
        }

        if (run.World.LastPassCommand(hero.Id) is not { Exile: >= 0 } flight || flight.Shelter != _region
            || (trip is { } h && h.Battle == flight.Battle && h.Stage != HearthStage.Offered)
            || run.World.CharacterById(flight.Exile) is not { IsAlive: true } person || !CanShowResident(person)
            || !(person.Post == CharacterPost.Drifter || (person.Post == CharacterPost.Companion && person.Follows == hero.Id)))
            return null;
        return new PassVisitor(person, flight.Battle, flight.Region);
    }

    private bool IsPassGuest(int id) => id >= 0 && PassGuestHere() is { } visitor && visitor.Person.Id == id;

    private static string SupperGreeting(CampaignRun run, HearthJourney trip)
    {
        if (trip.Protected)
            return Loc.T("그날 골목을 지켜 주셨지요. 떡시루를 이고 문을 두드리니 집집마다 대답이 들렸어요.");

        // Speak of that evening, even if the household has moved again since.
        if (trip.Lost > 0)
        {
            string name = run.HearthFamily(trip);
            return trip.Returned > 0
                ? Loc.F("{0}네 기억하세요? 징발 때 떠났다가 첫 시루에 김이 오를 무렵 돌아왔잖아요.", name)
                : Loc.F("징발 때 떠난 {0}네는 그날 못 돌아왔어요. 떡 한 접시를 따로 덜어 놨는데.", name);
        }
        if (trip.Levy > 0)
            return Loc.T("징발이 끝나도 이웃들은 남아 있었어요. 그날 밤 다 같이 뜨거운 떡을 호호 불어 먹었지요.");
        return Loc.T("다시 우리 깃발 아래서 떡을 찌던 날 기억하세요? 집터에 불을 지피는데 눈물이 났어요.");
    }

    private string? PassGreeting(Npc npc)
    {
        if (_streetMeeting is { } meeting)
            return meeting.Pair.Account is { } account ? TestimonyGreeting(npc, account) : SpouseGreeting(npc);
        if (npc.Talked != 0 || _run is not { } run || PassGuestHere() is not { } visitor || visitor.Person.Id != npc.Id)
            return null;
        _calledExile = visitor.Call;
        if (visitor.Gift is { } gift)
            return FruitGreeting(run, gift);
        if (visitor.Wage is { } wage)
            return WageGreeting(wage, visitor.Person.Post, npc.PaidMarketShift);
        if (visitor.Supper is { } trip)
            return SupperGreeting(run, trip);
        var origin = run.RegionName(visitor.Origin);
        return visitor.Person.Follows == run.HeroId
            ? Loc.F("{0} 장원에선 해 질 무렵이면 집집마다 밥 냄새가 났어요. 언젠가 제 집터에도 같이 가 봐요.", origin)
            : Loc.F("{0}에서 곡식을 나눠 주신 분이죠? 장원을 떠날 때 그 수레가 지나간 길을 따라왔어요.", origin);
    }

    private void CallFromPass(Npc npc)
    {
        if (npc.Talked != 0 || Chatting || InnOpen || !AcceptsWorldInput || _run is not { } run
            || PassGuestHere() is not { } visitor || visitor.Person.Id != npc.Id || _calledExile == visitor.Call)
            return;
        _calledExile = visitor.Call;
        string line = visitor.Gift is { } gift && run.World.LetterFor(gift.Hero) is { InTransit: false } letter && letter.Battle == gift.Battle
            ? run.LetterOathHere(letter) ? Loc.T("장수님, 축하해 주세요!")
                : letter.Stage == LetterStage.Served && run.World.Tick - letter.Tick < 2 * CampaignWorld.TicksPerDay
                    ? Loc.T("장수님, 한 그릇 드세요!") : Loc.T("장수님, 안부 전할게요!")
            : visitor.Gift.HasValue ? Loc.T("장수님, 과일 잘 받았어요!")
            : visitor.Wage.HasValue ? WageCall(visitor.Person.Post)
            : visitor.Supper.HasValue ? Loc.T("장수님, 이 골목이에요!")
            : visitor.Person.Follows == run.HeroId ? Loc.T("장수님, 같이 가요!") : Loc.T("저를 기억하세요?");
        _barks.RemoveAll(b => b.Npc == npc);
        _barks.Add(new Bark(npc, line) { Left = 3.6f });
    }

    private bool AddKitchenGuest(CampaignRun run)
    {
        if (run.Hero is null)
            return false;
        foreach (Character person in run.World.People)
        {
            if (CanShowResident(person) && ReceivedMeal(run, person.Id).HasValue && !_npcs.Exists(n => n.Id == person.Id))
            {
                AddNamedResident(person);
                return true;
            }
        }
        return false;
    }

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

    private void AddNamedResident(Character person, int from = -1, Vector2I? meeting = null)
    {
        bool armed = person.Post is CharacterPost.General or CharacterPost.Governor or CharacterPost.Ruler or CharacterPost.Captain;
        int look = armed || _sprites is null ? -1 : _sprites.FolkLookFor(person.Sex == Sex.Female, person.Id);
        var npc = new Npc(person.Id, person.Culture, look) { Pay = _run!.DayPay(person.Id) };
        // Only one caller walks into conversation range at a time.
        var visitor = PassGuestHere();
        bool gateVisit = visitor is { AtGate: true } meet && meet.Person.Id == npc.Id;
        npc.BringingNews = gateVisit || (visitor is { } caller && caller.Person.Id == npc.Id && _calledExile != caller.Call)
            || (FreshWatchHere(npc).HasValue && !_npcs.Exists(other => other.BringingNews && other.Id == visitor?.Person.Id));
        if (TownArrivalPath(from) is { } arrival)
        {
            npc.Position = TileCentre(arrival.Entry);
            npc.Path = arrival.Path;
            Vector2 heading = TileCentre(npc.Path[0]) - npc.Position;
            npc.FaceAlong(heading);
            npc.Jitter = heading.Normalized().Orthogonal() * ((person.Id % 3 - 1) * 3f);
            npc.Position += npc.Jitter;
        }
        else if ((meeting ?? (gateVisit ? NeighbourStreet() : null)) is { } lane)
        {
            npc.Position = TileCentre(lane);
            npc.FaceAlong(_hero - npc.Position);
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
        _residentCall = PassGuestHere()?.Call;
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
        if (_residentRun is not { } run || item.Region != _region)
            return;
        ObserveStallExchange(run, item);
        if (item.Kind is CampaignEventKind.CompanionJoined or CampaignEventKind.CompanionLeft
            && item.CharacterB == run.HeroId)
        {
            // A walker joining from a conversation keeps their feet and face.
            // A hire from the roster may not have had a street slot at all.
            if (_npcs.Find(n => n.Id == item.CharacterA) is { } walker)
            {
                if (CanWaitForVisitor(walker))
                {
                    walker.Path.Clear();
                    walker.Jitter = Vector2.Zero;
                    walker.Wait = 0;
                }
            }
            else if (item.Kind == CampaignEventKind.CompanionJoined)
                _arrivingResidents.Add((item.CharacterA, -1));
        }
        if (item.Kind == CampaignEventKind.KitchenWatchFinished && run.HeroMode && item.CharacterA == run.HeroId)
        {
            // Locals can finish a watch while the player is still standing in the square.
            _calledWatches.Remove(item.CharacterB);
            if (_npcs.Find(n => n.Id == item.CharacterB) is { } volunteer)
            {
                volunteer.Talked = 0;
                volunteer.BringingNews = true;
            }
            else if (!_arrivingResidents.Exists(arrival => arrival.Person == item.CharacterB))
                _arrivingResidents.Insert(0, (item.CharacterB, -1));
        }
        if (item.Kind == CampaignEventKind.Arrived && item.CharacterA >= 0
            && item.CharacterA != run.HeroId && _arrivingResidents.Count < ResidentSlots + VisitorSlots
            && !_arrivingResidents.Exists(arrival => arrival.Person == item.CharacterA))
        {
            _arrivingResidents.Add((item.CharacterA, item.Value));
        }
    }

    private void RefreshResidents()
    {
        if (_residentRun is not { } run)
            return;
        PlaceStreetPair(run, entering: false);
        if (_residentTick == run.World.Tick && _arrivingResidents.Count == 0 && (_parted == null || _parted.Layout == _signature))
        {
            return;
        }

        _residentTick = run.World.Tick;
        _grainCrew = _marketDoor.HasValue ? run.MarketGrain(_region) : null;
        CheckContactWalk();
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
                // Opening a town with an old receipt never replays the exchange.
                var pay = run.DayPay(npc.Id);
                if (pay != npc.Pay)
                {
                    npc.Pay = pay;
                    npc.PaySince = pay != null && !Inside && !Building ? _time : null;
                }
                UpdateResidentMarketShift(npc, resident);
                if (!IsOurCompanion(resident)) named++;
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

        // A missed wage, appointment or delivery can all happen while the town is open.
        var current = PassGuestHere();
        if (current is { Supper: { } lit } visitor && _residentCall != visitor.Call && _calledExile != visitor.Call)
        {
            if (_npcs.Find(npc => npc.Id == visitor.Person.Id) is { } guest)
            {
                _barks.RemoveAll(b => b.Npc == guest);
                guest.Talked = 0;
                guest.BringingNews = true;
                if (_chatNpc != guest && !guest.PaidMarketShift)
                {
                    guest.Wait = 0f;
                    guest.Path.Clear();
                }
            }
            else
                BringArrival(visitor.Person.Id, visitor.AtGate ? -1 : lit.From);
        }
        _residentCall = current?.Call;
        named += PlaceStranded(run, entering: false);

        // Give a returning traveller a chance to reach the street before filling it with routine arrivals.
        if (_arrivingResidents.Count > 0 && named < ResidentSlots + VisitorSlots && run.Hero is { } hero)
        {
            var guides = run.World.RoadDirectionsReunions(hero).Select(reunion => reunion.Guide).ToHashSet();
            foreach ((int id, int from) in _arrivingResidents)
            {
                if (run.World.CharacterById(id) is { } person && CanShowResident(person)
                    && (guides.Contains(id) || RecentKitchenWatch(run, id).HasValue || run.World.RoadFoodReunionWith(hero, person).HasValue))
                    BringArrival(id, from);
            }
        }

        named += AddSagaResidents(ResidentSlots + VisitorSlots - named);
        if (_marketDoor.HasValue && named < ResidentSlots + VisitorSlots)
        {
            named += PlaceGrainCrew(run.World, ResidentSlots + VisitorSlots - named);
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
            if (run.World.CharacterById(id) is { } person && (named < ResidentSlots + VisitorSlots || IsOurCompanion(person))
                && CanShowResident(person) && !_npcs.Exists(npc => npc.Id == id))
            {
                AddNamedResident(person, from);
                if (!IsOurCompanion(person)) named++;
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
