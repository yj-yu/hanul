using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial record GateSurvey
{
    // A place on the street, never a reservation for a particular person.
    internal Vector2? HostStep { get; set; }
}

public partial class TownView
{
    private const float HostLead = 2 * Tile;

    // Use the same paving and distance as BeginGateWalk. The survey has
    // its own route buffers and does not roll a roster or open a visit.
    private void SurveyHostStep(GateSurvey gate)
    {
        if (FirstPlazaLane(gate.Landing) is not { Length: >= 3 } lane || lane[1] != TileCentre(gate.Arch))
            return;
        var start = new PatrolWalk(lane);
        start.Step(HostLead);
        var step = TileOf(start.Feet);
        if (step == gate.Arch + gate.Inward && IsLocalStop(step) && gate.Occupancy[Index(step)] == 0
            && gate.InGateWard(start.Feet))
            gate.HostStep = start.Feet;
    }
}

public partial class FieldView
{
    private (int First, int End)? _streetHostSlots;

    private Vector2? HostOnStreet(TownSpatialView? view, CampaignRun run)
    {
        if (view?.SurveyedGate is not { HostStep: { } step } gate || _spatialDirty || _postcardFrame
            || InCustody || _gateGuide != null || MarchArmy != null || _searchLead != null
            || ReturningPorterFeet != null || _crossingPorters || run.ReturnedSearcher(_region) != -1
            || gate.NearGatePost(step, 10f)) return null;
        var feet = gate.ToField(step);
        if (feet.DistanceSquaredTo(_hero) < 12 * 12 || !view.OpenGateFoot(feet)
            || _stranded?.Feet.DistanceSquaredTo(feet) < 14 * 14 || CrowdsCompanions(feet)) return null;
        foreach (var guard in _watchFeet)
            if (guard?.DistanceSquaredTo(feet) < 14 * 14) return null;
        return feet;
    }

    // Only the displayed sleeve, lantern and pack can take this click.
    // Recheck the host on commitment if a turn changed while aiming.
    private int? PointedStreetHost(Vector2 at)
    {
        if (_streetHostSlots is not { } slots || _waitingHost is not { } person || _waitingFeet == null
            || !TownWalkAllowed || _onTownRoad || _guide != null || _paintedWorldTick < 0 || _postcardFrame
            || !SpatialActive || _spatialDirty || _spatial!.OrbitDragging || at.Y < FieldHeaderHeight
            || _captionClockBounds.HasPoint(at) || FieldActionOverlaps(new Rect2(at, Vector2.One))
            || !_spatial.HitsFieldParty(at, slots.First, slots.End, exactGate: true)
            || PointedSign(at) != null || ExitAtTag(at) != null) return null;
        return person.Id;
    }
}
