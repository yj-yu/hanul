using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // Keep one particular walk, not the last person to leave a crowded hall.
    // A different path on the same person (for example, a cart job) ends it.
    private sealed record ShiftWalk(Npc Person, List<Vector2I> Route, Vector2I Stop);
    private ShiftWalk? _shiftWalk;
    private Npc? RememberedWalker => _shiftWalk?.Person;

    private void RememberShiftWalk(Npc person)
    {
        if (_run is not { } run || _innBreak != null || !WalkingAfterWork(person)
            || !person.Householder || person.Work is not { } work || !HasWorkDoor(person, work)
            || person.AfterWorkVenue is not { } venue || !CanWaitForVisitor(person)) return;

        var stop = person.Path[^1];
        var feet = (Vector2I)(person.Position * (256f / Tile)).Round();
        var next = person.Path[0];
        run.InnLunch = null;
        run.ShiftWalk = new SavedShiftWalk(run.HeroId, _region, _signature, run.World.Tick,
            person.Serial, person.Look, person.Home is { } home ? new BowlHome(home.X, home.Y) : null,
            new BowlHome(work.X, work.Y), new BowlHome(stop.X, stop.Y), new BowlHome(next.X, next.Y),
            feet.X, feet.Y, ShiftWaitMs(person), venue == person.Trade, venue);
        _shiftWalk = new(person, person.Path, stop);
    }

    // StartChat uses a sentinel to freeze motion until the conversation ends.
    private int ShiftWaitMs(Npc person) => _chatNpc == person ? 600 : Mathf.Max(0, Mathf.RoundToInt(person.Wait * 1000));

    private void RecordShiftWalk()
    {
        if (_shiftWalk is not { Person: var person } leg || _run is not { } run) return;
        // Keep the prop in the speaker's hand, but never replay the arrival
        // when reloading a save made during the resulting conversation.
        if (_chatNpc == person && RestingAfterWork(person))
        {
            run.ShiftWalk = null;
            return;
        }
        if (run.ShiftWalk is not { } saved || saved.Hero != run.HeroId || saved.Region != _region
            || saved.Layout != _signature || saved.Tick / CampaignWorld.TicksPerDay != run.World.Day
            || saved.Serial != person.Serial || !CanWaitForVisitor(person) || !_npcs.Contains(person)
            || person.Path != leg.Route || person.AfterWorkRoute != leg.Route || person.AfterWorkVenue != saved.Venue
            || (leg.Route.Count > 0 ? leg.Route[^1] != leg.Stop : !RestingAfterWork(person) || person.Position != TileCentre(leg.Stop)))
        {
            run.ShiftWalk = null;
            _shiftWalk = null;
            return;
        }

        var feet = (Vector2I)(person.Position * (256f / Tile)).Round();
        int wait = ShiftWaitMs(person);
        BowlHome? next = leg.Route.Count == 0 ? null : new BowlHome(leg.Route[0].X, leg.Route[0].Y);
        if (saved.X256 == feet.X && saved.Y256 == feet.Y && saved.Next == next
            && saved.Tick == run.World.Tick && saved.WaitMs == wait) return;
        run.ShiftWalk = saved with
        {
            Tick = run.World.Tick, X256 = feet.X, Y256 = feet.Y, Next = next, WaitMs = wait,
        };
    }

    private void RestoreShiftWalk(CampaignRun run)
    {
        if (run.ShiftWalk is not { } saved || saved.Region != _region) return;
        if (_innBreak != null || !saved.Fits(run.World, run.HeroId)
            || FindShiftWalker(saved) is not { } person || !CanWaitForVisitor(person)
            || !ResumeShiftWalk(person, saved, run.World.Tick))
            run.ShiftWalk = null;
        else RecordShiftWalk();
    }

    private bool ResumeShiftWalk(Npc person, SavedShiftWalk saved, int tick)
    {
        Vector2I stop = new(saved.Stop.X, saved.Stop.Y);
        Vector2 feet = new Vector2(saved.X256, saved.Y256) * (Tile / 256f);
        if (!IsLocalStep(TileOf(feet)) || !IsLocalStop(stop) || !MatchesShiftStop(person, saved, stop))
            return false;

        // Walk to the very next paving stone first. Starting a new search at
        // TileOf(feet) can cut the corner of the wall we are rounding.
        List<Vector2I> route = [];
        float seconds = (tick - saved.Tick) * (60f / CampaignWorld.TicksPerHour);
        float wait = saved.WaitMs / 1000f - seconds;
        if (saved.Next is { } next)
        {
            Vector2I turn = new(next.X, next.Y);
            var gap = (TileCentre(turn) - feet).Abs();
            if (!IsLocalStep(turn) || gap.X + gap.Y > Tile || gap.X != 0 && gap.Y != 0) return false;
            route.Add(turn);
            if (turn != stop)
            {
                if (FolkPath(turn, stop) is not { } tail) return false;
                route.AddRange(tail);
            }

            float travel = Mathf.Max(0, -wait) * NpcSpeed;
            wait = Mathf.Max(0, wait);
            int first = 0;
            while (first < route.Count && travel > 0)
            {
                var target = TileCentre(route[first]);
                float distance = feet.DistanceTo(target);
                feet = feet.MoveToward(target, travel);
                travel -= distance;
                if (travel >= 0) first++;
            }
            route.RemoveRange(0, first);
            if (route.Count == 0) wait = ShiftStopSeconds - travel / NpcSpeed;
        }
        if (route.Count == 0 && (wait <= 0 || feet != TileCentre(stop))) return false;

        person.Position = feet;
        person.Path = person.AfterWorkRoute = route;
        person.AfterWorkStop = stop;
        person.AfterWorkVenue = saved.Venue;
        person.Jitter = Vector2.Zero;
        person.Wait = wait;
        if (saved.Returning) person.Talked = 1;
        if (route.Count != 0) person.FaceAlong(TileCentre(route[0]) - feet);
        else person.FaceAlong(_hero - feet);
        _shiftWalk = new(person, route, stop);
        return true;
    }

    private bool MatchesShiftStop(Npc person, SavedShiftWalk saved, Vector2I stop)
    {
        if (saved.Returning)
            return _townDoors.Exists(p => p.Venue == person.Trade && p.Door == (saved.Work.X, saved.Work.Y)
                && Doorsteps(p, shift: true).Contains(stop));
        return saved.Venue switch
        {
            "plaza" => stop.X >= _plaza.Position.X && stop.X <= _plaza.End.X
                && stop.Y >= _plaza.Position.Y && stop.Y <= _plaza.End.Y,
            "home" => person.Home is { } home && _placed.Exists(p => p.Door == (home.X, home.Y)
                && Doorsteps(p, shift: true).Contains(stop)),
            "tavern" or "market" => _townDoors.Exists(p => p.Venue == saved.Venue
                && Doorsteps(p, shift: true).Contains(stop)),
            _ => false,
        };
    }
}
