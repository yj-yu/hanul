using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // Aim just inside the range the next room can actually show. A rear
    // approach cuts away the far wall, so it needs the opposite range.
    private static float DoorwayTurn(float bearing, Vector2 outward)
    {
        float facing = Mathf.RadToDeg(Mathf.Atan2(outward.X, outward.Y));
        float relative = Mathf.Wrap(bearing - facing, -180f, 180f);
        float rest = RoomYaw + (ReverseRoomFrom(relative) ? 180f : 0f);
        float turn = Mathf.Wrap(relative - rest, -180f, 180f);
        return Mathf.Clamp(turn, RoomTurnLimits.X + 3f, RoomTurnLimits.Y - 3f) - turn;
    }

    // A room's +Z points out of its own door. Convert the displayed pose,
    // including a turn in progress, back into the street's camera axes.
    internal void AlignRoomExit(Vector2 door, Vector2 outward, TownSpatialView room,
        (Vector2 Feet, Vector2 Outward, float Length)? next)
    {
        if (SteadyCamera || _orbitDragging || !room.RoomView || outward.IsZeroApprox()
            || room._appliedCameraOrbit is not { } pose) return;
        float facing = Mathf.RadToDeg(Mathf.Atan2(outward.X, outward.Y));

        // The suspended street keeps its regional lens and manual orbit.
        // Use the nearest quarter turn of that lens, so even a rear exit
        // never needs to swing the camera halfway around the block.
        float yaw = Mathf.Wrap(facing + pose.Degrees.Y - _baseCameraYaw - _orbitYaw, -180f, 180f);
        float rest = Mathf.Round(yaw / 90f) * 90f;
        // LiftOverEaves resets the walking lift on the first street frame.
        Vector2 limits = OrbitTiltLimits;
        float tilt = Mathf.Clamp((_scenicView ? ScenicTilt : _baseCameraTilt) + _orbitTilt, limits.X, limits.Y);
        if (next is { Length: > 12f } walk)
        {
            // Use the walk itself to turn toward a selected door. Let a
            // short lane carry only a small part of a large turn. Tilting
            // and panning stop as soon as the player stops walking.
            float turn = DoorwayTurn(facing + pose.Degrees.Y, walk.Outward);
            float run = walk.Length - 6f;
            float limit = Mathf.Min(58f, run * .96f);
            rest = yaw + Mathf.Clamp(turn, -limit, limit);
            _gateTurn = new GateTurn(new Vector2(yaw - rest, -pose.Degrees.X - tilt), run, door, rest)
            {
                Walk = (walk.Feet, door)
            };
            return;
        }
        Vector2 offset = new(yaw - rest, -pose.Degrees.X - tilt);
        // GateTurn also provides takeover at the visible angle on drag,
        // bracket keys or Home, and is cleared when leaving this town.
        _gateTurn = new GateTurn(offset, 1.1f + offset.Length() * .030f, door, rest);
    }

    // Only a deliberately chosen street walk may start a new turn.
    // Leave a gate crossing, a manual orbit and the final steps alone.
    internal void ApproachStreetDoor(Vector2 feet, Vector2 goal, Vector2 outward, float distance, float pace)
    {
        float run = distance - 6f;
        if (run < 1.3f * pace || SteadyCamera || !CanReturnThroughGate || !_followReady || _fromRoom.HasValue
            || _gateTurn is { Walk: null } gate && gate.Age < gate.Duration) return;

        Vector2 current = GateTurnOffset();
        float turn = DoorwayTurn(_baseCameraYaw + current.X, outward);
        if (Mathf.Abs(turn) < 2f) return;
        // SmoothStep peaks at 1.5 times the mean speed. Leave any
        // unfinished arc to the cutaway rather than rushing at the door.
        float limit = Mathf.Min(48f, 18f * run / pace);
        float step = Mathf.Clamp(turn, -limit, limit);
        _gateTurn = new GateTurn(new Vector2(-step, current.Y), run, feet, current.X + step)
        {
            Walk = (goal, feet)
        };
    }

    internal bool ArrivingOnStreet => CrossingThreshold
        || _gateTurn is { Walk: null, Held: false } gate && gate.Age < gate.Duration;

    // Compare a few nearby bearings once, using the stones the walkers
    // will actually reach. Don't steer again when a porter steps in front.
    internal void ApproachCounter(Vector2 feet, Vector2 goal, Vector2 stall, Vector2 giver,
        Vector2? customer, float distance, float pace)
    {
        float run = distance - 5f;
        if (run < .6f * pace || !CanReturnThroughGate || !_followReady || ArrivingOnStreet) return;
        Vector2 current = GateTurnOffset();
        float limit = Mathf.Min(24f, 18f * run / pace);
        float step = 0f, best = Clearance(0f);
        for (int i = -3; i <= 3; i++)
        {
            float turn = limit * i / 3f;
            float score = Clearance(turn) - .13f * Mathf.Abs(turn);
            if (score <= best) continue;
            (step, best) = (turn, score);
        }
        if (step == 0f) return;
        _gateTurn = new GateTurn(new Vector2(-step, current.Y), run, feet, current.X + step)
        {
            Walk = (goal, feet)
        };

        float Clearance(float turn)
        {
            float yaw = Mathf.DegToRad(_baseCameraYaw + current.X + turn);
            var right = new Vector2(Mathf.Cos(yaw), -Mathf.Sin(yaw) * DepthScale);
            float Gap(Vector2 a, Vector2 b) => Mathf.Min(16f, Mathf.Abs((a - b).Dot(right)));
            float room = Gap(stall, goal);
            return customer is { } receiver ? room + 2f * Gap(giver, receiver)
                + Mathf.Min(Gap(goal, giver), Gap(goal, receiver)) : room;
        }
    }

    internal void FollowNextDoor(Vector2 feet, Vector2? goal, float maxStep = float.PositiveInfinity)
    {
        if (_gateTurn is not { Held: false, Walk: { } walk } turn || turn.Age >= turn.Duration) return;
        if (goal != walk.Goal || SteadyCamera)
            turn.Held = true;
        else
        {
            turn.Age += Mathf.Min(walk.Last.DistanceTo(feet), maxStep);
            turn.Walk = (walk.Goal, feet);
        }
        _gateTurn = turn;
    }
}
