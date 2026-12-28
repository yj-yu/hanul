using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // One exterior tile occupies two floor tiles in the room cutaway.
    internal const int LaneLimit = 5;
    private const float LaneStride = TownGround.Tile * 2f;
    private int _leftLength, _rightLength;

    internal void SetLanes(int left, int right) => (_leftLength, _rightLength) = (left, right);
    internal int LaneSteps(int side) => side < 0 ? _leftLength : _rightLength;
    internal float LaneReach(int side) => LaneHalfWidth + LaneStride * LaneSteps(side);

    internal int LaneStepAt(float x)
    {
        int side = Math.Sign(x);
        if (Mathf.Abs(x) <= LaneHalfWidth || Mathf.Abs(x) > LaneReach(side)) return 0;
        return side * Math.Min(LaneSteps(side), Mathf.RoundToInt(Mathf.Abs(x) / LaneStride));
    }

    // The court is shown in section. Preserve the side and order along
    // the street, keeping the two shoulders clear of the walking line.
    internal bool ProjectLane(Vector2 origin, float across, float forward, out Vector2 at)
    {
        float x = across * LaneStride;
        at = default;
        if (forward is < -0.5f or > 2.5f || Mathf.Abs(x) < LaneHalfWidth + 9f
            || Mathf.Abs(x) > LaneReach(Math.Sign(x)) - 10f) return false;
        float z = (StreetStart + StreetEnd) * .5f + Mathf.Clamp((forward - .5f) * 12f, -LaneShoulder, LaneShoulder);
        at = origin + new Vector2(x, z / DepthScale);
        return true;
    }
}
