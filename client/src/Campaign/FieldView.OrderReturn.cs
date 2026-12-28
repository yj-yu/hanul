using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // A presentation of the officer catching the departing column, not a
    // second journey. The real company can move, turn or meet an enemy now.
    private Vector2[]? ReturnLane { get; set; }
    private bool ReturningOrder => ReturnLane != null;
    private bool ReturnEscort { get; set; }
    private float ReturnArc { get; set; }
    private float ReturnPhase { get; set; }
    private float ReturnBlend => 1f - Mathf.SmoothStep(.75f, 1f, ReturnPhase);
    private Vector2 ReturnFoot { get; set; }
    private Vector2 ReturnHeading { get; set; }
    private float ReturnWalked { get; set; }
    private float _postArc, _returnDuration;
    private Vector2 _postOffset, _postScreen;
    private (int Region, int Way, int Army) _returnLeg;

    private static float LaneStation(Vector2[] lane, Vector2 position, out float length)
    {
        float station = 0f;
        float arc = 0f, best = float.PositiveInfinity;
        for (int i = 1; i < lane.Length; i++)
        {
            var foot = Geometry2D.GetClosestPointToSegment(position, lane[i - 1], lane[i]);
            float distance = foot.DistanceSquaredTo(position);
            if (distance < best)
            {
                best = distance;
                station = arc + lane[i - 1].DistanceTo(foot);
            }
            arc += lane[i - 1].DistanceTo(lane[i]);
        }
        length = arc;
        return station;
    }

    private void StartOrderReturn(Vector2 post, RoadGuide? guide)
    {
        if (UiFx.Still || Peek || _postcardFrame || !OnGateMarch || GateInbound || _gateQuarry != null
            || _march is not { } leg || _run!.Autoplay || SortieProgress.HasValue) return;
        int index = _exits.FindIndex(e => e.Region == leg.To && !e.ToSea);
        if (index < 0 || index >= _roads.Count || post.DistanceSquaredTo(_exits[index].Point) > Reach * Reach)
            return;

        // Use the whole walked branch. The campaign entrance has a shorter
        // sample, clipped just beyond the last files, often before the post.
        var lane = guide?.Exit == _exits[index] ? guide.Lane : BranchLane(index);
        if (lane.Length < 2) return;
        float arc = LaneStation(lane, post, out _);
        Vector2 start = ApproachLane(lane, arc, out var heading);
        if (arc < GateDistance + 54f || !CanWalkStraight(post, start)) return;
        for (int i = 1; i < lane.Length; i++)
            if (!CanWalkStraight(lane[i - 1], lane[i])) return;
        _postOffset = post - start;
        _postScreen = SpatialActive ? _spatial!.GroundToView(post) : post - _camera;
        _postArc = ReturnArc = arc;
        _returnDuration = Mathf.Clamp((arc - GateDistance) / 298f, 1.15f, 2.35f);
        _returnLeg = (_region, leg.Way, leg.Army.Id);
        ReturnLane = lane;
        ReturnEscort = guide?.Exit == _exits[index] && guide.Directions?.Sortie == leg.Army.Id;
        ReturnFoot = post;
        ReturnPhase = ReturnWalked = 0f;
        ReturnHeading = -heading;
    }

    private bool AdvanceOrderReturn(float delta)
    {
        if (ReturnLane is not { } lane) return false;
        if (!OnGateMarch || _march is not { } leg || _returnLeg != (_region, leg.Way, leg.Army.Id)
            || UiFx.Still || OnContact || _gateQuarry != null || _postcardFrame || _run!.Autoplay
            || GateDistance >= _postArc)
        {
            ReturnLane = null;
            return true;
        }
        // Keep local movement responsive even while the world clock is paused.
        ReturnPhase = Mathf.Min(1f, ReturnPhase + Mathf.Min(delta, .18f) / _returnDuration);
        if (ReturnPhase >= 1f)
        {
            ReturnLane = null;
            return true;
        }

        float t = ReturnPhase;
        float eased = Mathf.Lerp(t, t * t * (3f - 2f * t), .68f);
        ReturnArc = Mathf.Lerp(_postArc, GateDistance, eased);
        Vector2 foot = ApproachLane(lane, ReturnArc, out var outward)
            + _postOffset * (1f - Mathf.SmoothStep(0f, .22f, t));
        ReturnHeading = -outward;
        ReturnWalked += Mathf.Min(96f * delta, ReturnFoot.DistanceTo(foot));
        ReturnFoot = foot;
        return true;
    }

    private void FrameOrderReturn(ref float lens, float gate)
    {
        float aim = Mathf.SmoothStep(0f, .45f, ReturnPhase);
        float settle = Mathf.SmoothStep(.52f, 1f, ReturnPhase);
        // Reveal the whole bend during the run. Restore the ordinary
        // departure pose exactly, including the user's manual orbit and zoom.
        float wide = Mathf.Lerp(1f, .86f, aim);
        lens = Mathf.Lerp(wide, lens, settle);
        Vector2 target = new(Width * .5f, Height * .61f);
        _spatial!.SetScreenAnchor(ReturnFoot, _postScreen.Lerp(target, aim), Mathf.Lerp(1f, gate, settle));
    }
}
