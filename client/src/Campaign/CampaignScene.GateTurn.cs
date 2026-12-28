using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    // Cache the actual projected feet and threshold, not the heraldry or
    // town pin. The visible road report and these targets issue one order.
    private readonly Rect2[] _gateTargets = new Rect2[3];
    private int _gateTargetRegion = -1;

    private void ClearGateTargets()
    {
        _gateTargetRegion = -1;
        Array.Clear(_gateTargets);
    }

    private void SetGateTarget(int index, Vector2 feet, int region)
    {
        _gateTargetRegion = region;
        _gateTargets[index] = index == 2
            ? new Rect2(feet.X - 13, feet.Y - 9, 26, 16)
            : new Rect2(feet.X - 7, feet.Y - 17, 14, 19);
    }

    private bool PointsAtRearGate(Vector2 point, Army army)
    {
        if (_gateTargetRegion < 0 || _gateTargetRegion != army.EdgeFrom || army.Node >= 0
            || _gateWatch is not { EnemyHeld: false } gate || gate.Region != _gateTargetRegion
            || !ShowArmyFigures || _pickingMarchArmy >= 0 || _run is not { } run
            || World.Regions[gate.Region].Owner != run.ViewFaction || !World.CanTurnMarchBack(army)
            || _marchCard is { Visible: true } card && card.GetRect().HasPoint(point)
            || !MapFrame.HasPoint(point) || !MapKnowsRegion(gate.Region) || !MapKnowsRegion(army.EdgeTo)) return false;
        foreach (var box in _gateTargets)
        {
            if (!box.HasPoint(point)) continue;
            // A neighbour behind the rear gate still owns its roof and flag.
            foreach (int r in _regionsInView)
            {
                if (r == gate.Region) continue;
                var centre = _projectedRegions[r];
                if (centre.DistanceSquaredTo(point) <= 25f || SettlementBounds(r, centre).HasPoint(point)
                    || OnTownFlag(r, centre, point)) return false;
            }
            foreach (var (other, _) in _armyDrawOrder)
                if (_armyPixels.TryGetValue(other.Id, out var at) && FormationBounds(other, at).HasPoint(point)) return false;
            return true;
        }
        return false;
    }
}
