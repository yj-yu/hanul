using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private sealed class FishVisit(FishSupper meal, Vector2I yard, Vector2 entrance, ulong layout, bool dining, bool morning)
    {
        public FishSupper Meal = meal;
        public readonly Vector2 Centre = TileCentre(yard) - Vector2.Down * 4;
        public readonly Vector2 Seat = TileCentre(yard + Vector2I.Down);
        public readonly Vector2 Entrance = entrance;
        public readonly bool Dining = dining;
        public readonly bool Morning = morning;
        public readonly ulong Layout = layout;
        public Npc? Cook;
        public Npc? Guest;
        public bool Carrying;
        public bool Empty => !Dining && !Morning;
        public float Hold;
    }

    private FishVisit? _fishVisit;
    private bool _followingFish;
    private FishSupper? _lastCarriedFish;
    private (FishSupper Meal, ulong Layout)? _noFishYard;

    // Use the public space outside an actual house. A table must leave a bypass,
    // a free place for the player and a walkable route from the town entrance.
    private Vector2I? FishYard(Vector2I gate)
    {
        var plan = _plan!;
        Vector2I? best = null;
        int bestCost = int.MaxValue;
        bool[]? inside = plan.Walled ? plan.Inside() : null;
        foreach (Placed house in _placed)
        {
            if (house == _homeDoor || house.Lot is not { } lot || house.Door is not { } door
                || _defs[lot.Structure].Shape is not (StructureShape.House or StructureShape.Townhouse or StructureShape.Mansion)) continue;
            var origin = new Vector2I(door.X, door.Y);
            if ((origin - gate).LengthSquared() > 22 * 22) continue;
            for (int y = -3; y <= 3; y++)
            for (int x = -6; x <= 6; x++)
            {
                var tile = origin + new Vector2I(x, y);
                int distance = Math.Abs(tile.X - gate.X) + Math.Abs(tile.Y - gate.Y);
                int cost = distance * 2 + Math.Abs(x) + Math.Abs(y);
                if (cost >= bestCost || distance < 4 || !Open(tile) || plan[tile.X, tile.Y] != TownTile.Open
                    || !Open(tile + Vector2I.Left) || !Open(tile + Vector2I.Right)
                    || !Open(tile + Vector2I.Up) || !Open(tile + Vector2I.Down) || !Open(tile + Vector2I.Down + Vector2I.Left)
                    || !Open(tile + Vector2I.Down + Vector2I.Right)) continue;
                // Prefer open sky on the camera side of a courtyard, even if
                // another household's doorstep would be a few steps closer.
                for (int front = 2; front <= 4; front++)
                for (int side = 0; side <= 2; side++)
                {
                    var probe = tile + new Vector2I(side, front);
                    if (!plan.InBounds(probe.X, probe.Y) || _blocked[Index(probe)]) cost += 4;
                }
                if (cost >= bestCost) continue;
                Vector2 point = TileCentre(tile);
                if (FindNearbyDoor(point) != null || _placed.Any(p => p.SpatialTree && BillboardFeet(p).DistanceTo(point) < 30)
                    || _reliefSite?.DistanceTo(point) < 36 || _cityWorkSite?.DistanceTo(point) < 36
                    || _streetMeeting is { } pair && TileCentre(pair.Lane).DistanceTo(point) < 48) continue;
                int steps = PathTo(gate, tile + Vector2I.Left, streetsOnly: false).Count;
                if (steps is 0 or > 22 || steps > distance + 4) continue;
                best = tile;
                bestCost = cost;
            }
        }
        return best;

        bool Open(Vector2I tile) => plan.InBounds(tile.X, tile.Y) && !_blocked[Index(tile)]
            && _occupancy[Index(tile)] == 0 && (inside == null || inside[Index(tile)])
            && plan[tile.X, tile.Y] is TownTile.Open or TownTile.Lane or TownTile.Road;
    }

    private void EndFishSupper()
    {
        _run?.StopFishFire();
        if (_followingFish) ClearWalk();
        if (_fishVisit?.Cook is { } cook) cook.Path.Clear();
        _fishVisit = null;
    }

    private void PrepareFishSupper(CampaignRun run, bool entering)
    {
        var world = run.World;
        if (world.FishSupperAt(_region) is not { } meal)
        {
            if (_fishVisit != null) EndFishSupper();
            return;
        }
        // Dishes are cleared after supper. The cook and the first guest come
        // back for the basket next morning, then go about their normal day.
        bool dining = world.Tick < meal.ServeTick + 3 * CampaignWorld.TicksPerHour;
        int hour = world.Tick % CampaignWorld.TicksPerDay / CampaignWorld.TicksPerHour;
        bool morning = !dining && world.Day == meal.ServeTick / CampaignWorld.TicksPerDay + 1 && hour is >= 6 and < 12;
        if (_fishVisit is not { } visit || visit.Layout != _signature || visit.Meal.Tick != meal.Tick
            || visit.Dining != dining || visit.Morning != morning)
        {
            EndFishSupper();
            if (_noFishYard == (meal, _signature)) return;
            Vector2 entrance = StartPoint();
            Vector2I gate = TileOf(entrance);
            if (FishYard(gate) is not { } yard)
            {
                _noFishYard = (meal, _signature);
                return;
            }
            _fishVisit = visit = new FishVisit(meal, yard, entrance, _signature, dining, morning);
            if (!visit.Empty)
            {
                visit.Cook = FindResident(meal.Cook);
                visit.Guest = FindResident(meal.Guest) ?? (morning ? null : FindResident(meal.Kin));
                if (visit.Cook is { } cook)
                {
                    visit.Carrying = entering && !UiFx.Still && !meal.Served && world.Tick - meal.Tick < CampaignWorld.TicksPerHour / 4
                        && _lastCarriedFish != meal;
                    if (visit.Carrying)
                    {
                        _lastCarriedFish = meal;
                        var route = PathTo(gate, yard + Vector2I.Left, streetsOnly: false);
                        cook.Position = TileCentre(route[0]);
                        cook.Path = route.GetRange(1, route.Count - 1);
                        cook.FaceAlong(_hero - cook.Position);
                        visit.Hold = 1.9f;
                    }
                    else cook.Position = CookSeat(visit);
                }
                if (visit.Guest is { } guest) guest.Position = GuestSeat(visit);
            }
        }
        if (visit.Meal != meal)
        {
            visit.Meal = meal;
            if (visit.Guest is { } guest && guest.Id != meal.Guest && guest.Id != meal.Kin) visit.Guest = null;
            if (meal.Served && _hero.DistanceTo(visit.Centre) < 70f)
                GameAudio.Play("bong_001", -9f, 180);
        }
        if (visit.Cook is { } person && (visit.Empty || !Free(person)))
        {
            person.Path.Clear();
            visit.Cook = null;
            visit.Carrying = false;
        }
        if (visit.Guest is { } other && (visit.Empty || !Free(other))) visit.Guest = null;
        if (run.AtFishFire && (run.Time.PlayerPaused || _hero.DistanceTo(visit.Centre) > 32f || Building))
            run.StopFishFire();

        Npc? FindResident(int id)
        {
            if (id < 0 || world.CharacterById(id) is not { } resident || !CanShowResident(resident)) return null;
            var npc = _npcs.Find(n => n.Id == id);
            if (npc == null)
            {
                AddNamedResident(resident);
                npc = _npcs[^1];
            }
            if (!Free(npc)) return null;
            npc.Jitter = Vector2.Zero;
            npc.Path.Clear();
            npc.Wait = 0f;
            npc.Indoors = false;
            return npc;
        }

        bool Free(Npc npc) => !npc.PaidMarketShift && !npc.BringingNews && npc != _streetMeeting?.Left
            && npc != _streetMeeting?.Right && npc != _lanternWalk?.Table?.Guest && ResidentStillHere(npc);
    }

    private static Vector2 CookSeat(FishVisit visit) => visit.Centre + new Vector2(-19f, -5f);
    private static Vector2 GuestSeat(FishVisit visit) => visit.Centre + new Vector2(17f, -5f);

    private bool WalkFishSupper(Npc npc, float delta)
    {
        if (_fishVisit is not { } visit || npc != visit.Cook && npc != visit.Guest) return false;
        if (Building || Chatting || InnOpen || !AcceptsWorldInput) return true;
        if (visit.Carrying && npc == visit.Cook)
        {
            visit.Hold -= delta;
            if (visit.Hold > 0 && !visit.Meal.Served) return true;
            float pace = 40f * Math.Min(delta, 0.1f) * _run!.Time.LocalWalkMultiplier;
            WalkNpcRoute(npc, pace);
            if (npc.Path.Count > 0) return true;
            Vector2 target = CookSeat(visit);
            npc.Position = npc.Position.MoveToward(target, pace);
            if (npc.Position != target) return true;
            visit.Carrying = false;
            if (_hero.DistanceTo(npc.Position) < 75f) GameAudio.Play("cloth2", -6f, 200);
        }
        npc.FaceAlong((_chatNpc == npc ? _hero : visit.Centre) - npc.Position);
        return true;
    }

    private bool FishAtPointer(Vector2 screen)
    {
        if (_fishVisit is not { Empty: false } visit || _run!.Sleeping || visit.Meal.Hero != _run.HeroId) return false;
        if (visit.Carrying) return NpcAtView(screen) == visit.Cook;
        Vector2 top = SpatialActive ? _spatial!.ProjectHeight(visit.Centre, 6f) : ToView(visit.Centre) - Vector2.Down * 6f * _zoom;
        return (top - screen).DistanceSquaredTo(Vector2.Zero) <= 16f * 16f * _zoom * _zoom;
    }

    private string? FishAction()
    {
        if (_fishVisit is not { Empty: false } visit || _followingFish || _walkingWithGuard
            || visit.Meal.Hero != _run!.HeroId || _run.Sleeping || Building || !AcceptsWorldInput) return null;
        if (visit.Carrying || visit.Centre.DistanceTo(_hero) > 30f)
        {
            if (visit.Carrying && visit.Cook!.Position.DistanceTo(_hero) < 64f)
                return Loc.F("Shift+E  {0} 따라가기", _run.PersonName(visit.Meal.Cook));
            return visit.Entrance.DistanceTo(_hero) < 32f || visit.Centre.DistanceTo(_hero) < 78f
                ? Loc.F("Shift+E  {0}의 밥상으로", _run.PersonName(visit.Meal.Cook)) : null;
        }
        if (visit.Meal.Served)
            return visit.Cook == null ? null : Loc.F("Shift+E  {0}에게 인사", _run.PersonName(visit.Meal.Cook));
        return _run.AtFishFire ? Loc.T("생선 익는 중 · Space 멈춤") : Loc.T("Shift+E  불 곁에서 기다리기");
    }

    private void VisitFishSupper()
    {
        if (_fishVisit is not { Empty: false } visit || _run is not { Sleeping: false } run || visit.Meal.Hero != run.HeroId) return;
        if (visit.Carrying || visit.Centre.DistanceTo(_hero) > 30f)
        {
            ClearWalk();
            visit.Hold = 0f;
            WalkTo(visit.Seat);
            _followingFish = _walkPath.Count > 0;
            return;
        }
        ClearWalk();
        FaceHero(visit.Centre - _hero);
        if (!visit.Meal.Served)
        {
            run.WatchFishFire(visit.Meal);
            return;
        }
        if (visit.Cook is not { } cook || !ResidentStillHere(cook)) return;
        string name = run.PersonName(visit.Meal.Guest >= 0 ? visit.Meal.Guest : run.HeroId);
        string line = visit.Meal.Guest < 0
            ? visit.Morning ? Loc.T("그릇은 다 씻었는데 이 매듭은 풀기가 아까워요.") : Loc.T("따뜻할 때 한 점 드세요. 좋은 건 같이 먹어야죠.")
            : visit.Morning
                ? Loc.F("아침부터 {0}도 성문을 기웃거리더군요. 오실 줄 알았나 봐요.", name)
                : Loc.F("{0} 몫은 제가 가시를 발라 놨어요. 자, 이쪽에 앉아요.", name);
        StartChat(cook, line);
    }

    private Character? SupperChild(FishVisit visit, int id)
    {
        if (visit.Empty || (visit.Morning && id != visit.Meal.Guest) || !visit.Meal.Served || id < 0 || _run!.World.CharacterById(id) is not { } child
            || child.IsAdultAt(_run.World.Day, _run.World.DaysPerYear) || _run.StationaryTownOf(child) != _region) return null;
        return child;
    }

    private void StageFishSupper(TownSpatialView view, Color tint)
    {
        if (Building || _fishVisit is not { } visit)
        {
            view.ShowFishSupper(null, 0, false, false, 0f);
            return;
        }
        Vector2 at = visit.Carrying ? visit.Cook!.Position : visit.Centre;
        bool left = visit.Carrying && visit.Cook!.ProjectFacing(view.FieldDirection(visit.Cook.Heading)).Left;
        view.ShowFishSupper(at, visit.Dining ? visit.Meal.Units : 0, visit.Carrying, left, _time, !visit.Meal.Served);
        if (!visit.Carrying)
        {
            if (SupperChild(visit, visit.Meal.Guest) is { } first)
                StageSupperChild(view, first, visit.Centre + new Vector2(-5f, -12f), false, tint);
            if (SupperChild(visit, visit.Meal.Kin) is { } second)
                StageSupperChild(view, second, visit.Centre + new Vector2(7f, -12f), true, tint);
        }
    }

    private void OrderFishSupper(List<(float Y, int Kind, int Index)> order)
    {
        if (Building || _fishVisit is not { } visit) return;
        order.Add((visit.Carrying ? visit.Cook!.Position.Y + 0.1f : visit.Centre.Y, 7, 0));
        if (visit.Carrying) return;
        if (SupperChild(visit, visit.Meal.Guest) != null) order.Add((visit.Centre.Y - 12f, 8, 0));
        if (SupperChild(visit, visit.Meal.Kin) != null) order.Add((visit.Centre.Y - 12f, 8, 1));
    }

    private void PaintFishSupper(Node2D canvas, int kind, int index)
    {
        var visit = _fishVisit!;
        if (kind == 7)
            DrawFlatFishSupper(canvas, visit.Carrying ? visit.Cook!.Position : visit.Centre,
                visit.Dining ? visit.Meal.Units : 0, visit.Carrying, visit.Cook?.FaceLeft == true, !visit.Meal.Served);
        else if (SupperChild(visit, index == 0 ? visit.Meal.Guest : visit.Meal.Kin) is { } child)
            PaintSupperChild(canvas, child, visit.Centre + new Vector2(index == 0 ? -5f : 7f, -12f), index != 0);
    }
}
