using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // The arch can lead to another street on this plan. The outermost
    // tiles and the east road out of an expanded town never do.
    private bool IsLocalStep(Vector2I tile)
    {
        if (_plan is not { } plan || tile.X <= 0 || tile.Y <= 0
            || tile.X >= plan.Width - 1 || tile.Y >= plan.Height - 1
            || _blocked[tile.Y * plan.Width + tile.X]) return false;
        return plan[tile.X, tile.Y] == TownTile.Gate
            ? plan.Walled && tile.X < plan.Width - 2
            : !IsTownExit(tile);
    }

    private bool IsGatePassage(Vector2I tile) =>
        IsLocalStep(tile) && _plan![tile.X, tile.Y] == TownTile.Gate;

    private bool IsLocalStop(Vector2I tile) => IsLocalStep(tile) && !IsTownExit(tile);
}
