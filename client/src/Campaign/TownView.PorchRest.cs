using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // Reserve a break, never the householder. If a call, an errand or a
    // shift takes the path away, leave that person on their new schedule.
    private sealed record PorchRest(Npc Resident, List<Vector2I>? Path, Vector2I Stand)
    {
        public float Remaining = 52f;

        public bool AtRest(Npc npc) => npc == Resident && Path == npc.Path && Remaining > 0f
            && npc.Path.Count == 0 && TileOf(npc.Position) == Stand;
    }

    private readonly PorchRest?[] _porchRests = new PorchRest?[2];

    private bool RestingOnPorch(Npc npc) =>
        _porchRests[0]?.AtRest(npc) == true || _porchRests[1]?.AtRest(npc) == true;

    private string? PorchGreeting(Npc npc)
    {
        if (!RestingOnPorch(npc)) return null;
        if (npc == HouseResident(0) && _doorBowls[0] != null)
            return Loc.IsEnglish ? "Feel how warm the bowl still is. I held it in both hands all the way home."
                : "그릇이 아직 따뜻하죠? 오는 내내 두 손으로 감싸 쥐었어요.";
        if (npc == HouseResident(1) && _doorBowls[1] != null)
            return Loc.IsEnglish ? "I thought the pot was empty. Then they scraped the rice crust out for me."
                : "솥이 빈 줄 알았는데, 제 몫으로 누룽지까지 긁어 주셨어요.";
        return null;
    }

    private bool StepPorchRest(Npc npc, float delta, bool dark)
    {
        int slot = npc == HouseResident(0) ? 0 : npc == HouseResident(1) ? 1 : -1;
        if (slot < 0 || _doorBowls[slot] == null || dark || npc.Wait > 0f || npc.Home is not { } home
            || _run?.BowlRound is not { BeforeDawn: false } round || round.Day != _run.World.Day
            || DueAtWork(npc) || npc.AfterWorkRoute != null || npc == _hostTrip?.Walker
            || npc == _innBreak?.Person || npc == _caller?.Speaker || npc == _streetSpeaker
            || npc == _roadTalk?.Speaker || WaitingForDeliveryTalk(npc)) return false;

        if (_porchRests[slot] is not { } rest)
        {
            // Check once at a natural break between walks, including after
            // re-entering town. Even a blocked doorstep consumes this attempt.
            if (npc.Path.Count != 0 || BusyAtStop(npc) || npc.SaidFor > 0f
                || !CanWaitForVisitor(npc)) return false;
            rest = _porchRests[slot] = WalkToPorch(npc, home);
            if (rest.Path == null) return false;
            npc.Path = rest.Path;
            npc.Jitter = Vector2.Zero;
        }

        if (npc != rest.Resident || rest.Path != npc.Path || rest.Remaining <= 0f) return false;
        if (npc.Path.Count > 0)
        {
            WalkNpcRoute(npc, NpcSpeed * delta);
            return true;
        }
        if (!rest.AtRest(npc)) return false;
        rest.Remaining -= delta;
        bool greeting = !Inside && npc.Position.DistanceSquaredTo(_hero) <= 3 * Tile * 3 * Tile
            && OpenHostLane(npc.Position, _hero);
        npc.FaceAlong((greeting ? _hero : TileCentre(home)) - npc.Position);
        return true;
    }

    // Use the same door shoulders as off-duty walkers. Keep the sill free
    // for the dish and the visitor who has followed the path to the door.
    private PorchRest WalkToPorch(Npc npc, Vector2I home)
    {
        var from = TileOf(npc.Position);
        if (_placed.Find(p => p.Door == (home.X, home.Y)) is { } house)
        {
            foreach (var stand in WaitingPlaces(npc, house))
            {
                if (!FreeStreetStop(npc, stand) || !ClearForResident(npc, stand)
                    || !OpenHostLane(TileCentre(stand), TileCentre(home), true)
                    || FolkPath(from, stand) is not { } path) continue;
                if (!OpenHostLane(npc.Position, TileCentre(path[0]), true)) path.Insert(0, from);
                return new(npc, path, stand);
            }
        }
        return new(npc, null, default);
    }
}
