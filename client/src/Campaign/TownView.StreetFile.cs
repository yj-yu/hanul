using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private (Vector2 Door, Vector2 Outward)? _fileDoor;
    private bool _fileCrossing;
    private Vector2? _shoulderAtDoor;

    // The indoor waypoints still exist here. Wait for the street route to
    // replace them later in this same frame before choosing a side of the door.
    private void StartStreetFile(Army army, Vector2 outward)
    {
        ResetCompanyTrail(army);
        _companySize = 0;
        _companyDeparting = true;
        _fileDoor = (_hero, outward);
        _companySilkSide = _hallEscort?.Side ?? -1f;
        _shoulderAtDoor = _hero;
    }

    private bool CompanyLane(Vector2 feet)
    {
        var tile = TileOf(feet);
        return CompanyGround(feet) && (_companyEntering || _plan![tile.X, tile.Y] != TownTile.Gate)
            && !_dressed.Contains((tile.X, tile.Y));
    }

    private bool ClearOfResidents(Vector2 feet)
    {
        foreach (var npc in _npcs)
            if (!npc.Indoors && feet.DistanceSquaredTo(npc.Position) < 64f) return false;
        return true;
    }

    // The bearer and first rank have already walked down the stairs. Turn
    // their last two strides along the facade, clear of the commander's exit.
    // The normal file consumes these steps, including on a stop or detour.
    private void FormStreetFile(Vector2 outward)
    {
        if (_walkPath.Count == 0 || !CompanyLane(_hero)) return;
        Vector2 ahead = _hero.DirectionTo(_walkPath[0]);
        Vector2 flank = outward.Orthogonal();
        if (flank.Dot(ahead) > 0f) flank = -flank;
        Vector2 rear = Vector2.Zero;
        int depth = 0;
        TryLane(flank);
        TryLane(-flank);
        TryLane(flank * .8f + outward * .6f);
        TryLane(-flank * .8f + outward * .6f);
        TryLane(outward);
        if (rear == Vector2.Zero) return;

        // Add a fraction of a pixel so a diagonal rounded down to 31.99998
        // at a distant door still has room for both strides on this frame.
        _companySteps.Add(_hero + rear * (Math.Max(1, depth) * Tile + .01f));
        _companySteps.Add(_hero);
        _fileCrossing = true;

        void TryLane(Vector2 back)
        {
            if (depth == 2 || back.Dot(ahead) > .01f) return;
            for (int d = 4; d <= Tile * 2; d += 4)
            {
                Vector2 feet = _hero + back * d;
                if (!CompanyLane(feet)) break;
                if (d % Tile != 0) continue;
                // A crowded lane may still have a half-step available to
                // Place. Prefer a clear centre whenever another lane has one.
                if (rear == Vector2.Zero) rear = back;
                if (!ClearOfResidents(feet)) break;
                if (d / Tile <= depth) continue;
                depth = d / Tile;
                rear = back;
            }
        }
    }
}
