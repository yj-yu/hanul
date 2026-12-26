using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private (Vector2I Arch, Vector2I Inward)? _roadGate, _landGate;

    private Vector2I EntryDirection => _roadGate?.Inward ?? Vector2I.Up;

    private Vector2 RoadLanding(int inset) => _roadGate is { } gate
        ? TileCentre(gate.Arch + gate.Inward * inset) : StartPoint(inset);

    // A harbour can have a gate opening straight onto the quay. When the
    // traveller came overland, look for a real road crossing the wall.
    private (Vector2I, Vector2I)? LandGate()
    {
        if (_plan is not { Walled: true } plan) return null;
        Vector2I usual = TileOf(StartPoint(0));
        if (plan[usual.X, usual.Y] != TownTile.Gate) return null;
        bool water = false;
        for (int step = 1; step <= 3 && usual.Y + step < plan.Height; step++)
            if (plan[usual.X, usual.Y + step] == TownTile.Water) water = true;
        bool[] inside = plan.Inside();
        var square = new Vector2I(plan.CenterX, plan.CenterY);
        if (!water)
        {
            // The main gate can be flush with the edge of the plan.
            // Only start outside it where there really is a public approach.
            return CanCross(usual, Vector2I.Up) && Connected(usual + Vector2I.Up)
                ? (usual, Vector2I.Up) : null;
        }
        (Vector2I, Vector2I)? best = null;
        int score = int.MaxValue;
        for (int y = 1; y < plan.Height - 1; ++y)
        for (int x = 1; x < plan.Width - 1; ++x)
        {
            if (plan[x, y] != TownTile.Gate) continue;
            Vector2I arch = new(x, y);
            Vector2I inward = x > plan.CenterX ? Vector2I.Left : Vector2I.Right;
            if (!CanCross(arch, inward)) continue;

            int distance = inward == Vector2I.Left ? plan.Width - 1 - x : x;
            int cost = distance * 3 + Math.Abs(plan.CenterY - y);
            if (cost >= score) continue;
            for (int i = 3; i <= distance; ++i)
                if (!Street(arch - inward * i)) { cost = int.MaxValue; break; }
            if (cost >= score) continue;
            // A clear threshold is not enough. Keep the old arrival if
            // construction cut this road off from the public square.
            if (!Connected(arch + inward)) continue;
            best = (arch, inward);
            score = cost;
        }
        return best;

        bool Connected(Vector2I start) => start == square || PathTo(start, square, local: true).Count > 0;

        bool CanCross(Vector2I arch, Vector2I inward) => IsGatePassage(arch)
            && Street(arch - inward) && Street(arch - inward * 2) && IsLocalStop(arch - inward)
            && Street(arch + inward) && Street(arch + inward * 2)
            && !inside[Index(arch - inward)] && inside[Index(arch + inward)]
            && !HeroBlocked(TileCentre(arch)) && !HeroBlocked(TileCentre(arch - inward));

        bool Street(Vector2I at) => plan.InBounds(at.X, at.Y) && !_blocked[Index(at)]
            && plan[at.X, at.Y] is TownTile.Road or TownTile.Plaza or TownTile.Bridge;
    }

    private GateFrame AlignEntrance(GateFrame frame)
    {
        if (_roadGate is not { } gate || frame.Bearing is not { } bearing) return frame;
        bearing.X -= 90f * gate.Inward.X;
        return frame with { Bearing = bearing };
    }
}
