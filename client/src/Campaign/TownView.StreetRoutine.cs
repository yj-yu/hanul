using Godot;

namespace Hanul.Client.Campaign;

public sealed partial class TownView
{
    // The same street walk continues while the hero looks out from a doorway.
    // Calls, conversations, errands and the stall queue own their walkers separately.
    private void StepFolkRoutine(Npc npc, float delta, bool dark)
    {
        if (!DueAtWork(npc)) npc.WorkRouteChecked = false;
        if (KeepAtWork(npc, delta)) return;

        if (npc.AfterWorkRoute != null && (dark || DueAtWork(npc)
            || !WalkingAfterWork(npc) && !RestingAfterWork(npc)))
        {
            if (npc.AfterWorkRoute == npc.Path) npc.Wait = 0f;
            npc.AfterWorkRoute = null;
            npc.AfterWorkVenue = null;
        }

        if (npc.Home is { } home)
        {
            if (dark)
            {
                if (npc.Indoors) return;
                if (!npc.Homeward)
                {
                    npc.Homeward = true;
                    npc.Path.Clear();
                    npc.Wait = (float)_rng.NextDouble() * 4f;
                    // Skip the shift pause mid-crossing, but keep retry delays on blocked routes.
                    if (IsGatePassage(TileOf(npc.Position))) npc.Wait = 0f;
                }
            }
            else if (npc.Homeward || npc.Indoors)
            {
                // Dawn can catch someone still on the way home.
                if (npc.Indoors)
                {
                    npc.Indoors = false;
                    npc.Position = TileCentre(home);
                    npc.Wait = (float)_rng.NextDouble() * 6f;
                }
                npc.Homeward = false;
                npc.Path.Clear();
            }
        }

        if (!npc.WorkRouteChecked && npc.Work is { } work && CanCommute(npc))
        {
            // Once at the start of each shift, finish the step already in
            // progress and turn there. Keep a blocked commute on its old
            // route until the next stop rather than searching every frame.
            npc.WorkRouteChecked = true;
            if (npc.Path.Count > 0 && npc.Path[^1] != work && IsLocalStep(npc.Path[0]) && HasWorkDoor(npc, work))
            {
                var turn = npc.Path[0];
                var commute = turn == work ? new List<Vector2I>() : FolkPath(turn, work);
                if (commute != null)
                {
                    commute.Insert(0, turn);
                    var previous = npc.Path;
                    npc.Path = commute;
                    // Switch both routes before the walker spends this frame's
                    // step. The very next paving stone may already be the door.
                    if (_errandWalk is { Following: true } walk && walk.Leader == npc && walk.Route == previous)
                        TryFollowResident(npc);
                }
            }
        }

        if (StepPorchRest(npc, delta, dark)) return;
        if (npc.Wait > 0f)
        {
            npc.Wait -= delta;
            return;
        }

        if (npc.Path.Count == 0)
        {
            Vector2I from = TileOf(npc.Position);
            if (npc.Homeward && npc.Home == from)
            {
                npc.Indoors = true;
                return;
            }

            Vector2I goal = npc.Homeward && npc.Home is { } door ? door : NextGoal(npc);
            // A shift can end right on the next scheduled goal. Take a walk
            // first. A blocked stall or tavern shoulder also needs another goal.
            if (!TryFolkRoute(npc, from, goal)
                && !TryFolkRoute(npc, from, TileOf(RandomStreetPoint())))
            {
                npc.Wait = 1f + (float)_rng.NextDouble() * 4f;
                return;
            }
            npc.Jitter = new Vector2(_rng.Next(-5, 6), _rng.Next(-4, 3));
        }

        WalkNpcRoute(npc, NpcSpeed * delta);
        if (npc.Path.Count > 0) return;
        if (npc == _innBreak?.Person && npc.Path == _innBreak.Route) return;
        if (npc.AfterWorkRoute == npc.Path)
        {
            RestAtAfterWorkStop(npc);
            return;
        }

        // Only a completed walk to the door starts a shift. In particular,
        // finishing the pause after coming out cannot put the worker back in.
        Vector2I arrived = TileOf(npc.Position);
        if (npc.Homeward && npc.Home == arrived) npc.Indoors = true;
        else if (npc.Work != arrived || !HasWorkDoor(npc, arrived) || !StartStint(npc))
            npc.Wait = 1f + (float)_rng.NextDouble() * 4f;
    }

    private bool HasWorkDoor(Npc npc, Vector2I at) =>
        npc.Trade is { } trade && _workplaces.Contains((at, trade)) && IsLocalStop(at);

    private bool TryFolkRoute(Npc npc, Vector2I from, Vector2I to)
    {
        if (!npc.Homeward && npc.Work == to && !HasWorkDoor(npc, to)) return false;
        if (FolkPath(from, to) is not { } path) return false;
        npc.Path = path;
        return true;
    }

    private List<Vector2I>? FolkPath(Vector2I from, Vector2I to)
    {
        // A local walk may cross a gate but may never finish on one.
        // Filter the search itself so a closed shortcut cannot hide a detour.
        if (from == to || !IsLocalStop(to)) return null;
        var path = PathTo(from, to, local: true);
        if (path.Count == 0) path = PathTo(from, to, streetsOnly: false, local: true);
        return path.Count == 0 ? null : path;
    }
}
