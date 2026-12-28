using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private const float DoorTurnTime = .18f;
    private bool _framedWalking;
    private float? _framedHip;
    private (bool Left, bool Rear, bool Walking, float? Hip, float? LastFrame, float Age)? _thresholdPose;

    // The crossing resets movement before the first frame on the new floor.
    // Keep only the visible pose, never the old route or its input direction.
    private void RememberThresholdPose(bool crossing)
    {
        _thresholdPose = null;
        if (crossing && !_settled.HasValue && _heroScreenFacing is { } facing && !TownSpatialView.SteadyCamera)
            _thresholdPose = (facing.Left, facing.Rear, _framedWalking, _framedHip, null, 0f);
        else
            _heroScreenFacing = null;
    }

    private (bool Left, bool Rear, bool BeltLeft) HeroFacingAtThreshold(Vector2 facing)
    {
        _framedWalking = _moving;
        if (_thresholdPose is { } pose)
        {
            // Start the turn on presentation so preparing the room doesn't
            // eat the step. A new direction always wins, even on that frame.
            var keys = HeldDirection();
            bool steering = keys != Vector2.Zero && keys != _crossingKey
                || _moving && _heroHeading.Dot(_crossingDirection) <= 0f;
            bool first = !pose.LastFrame.HasValue;
            // A slow draw can span the entire turn. Show the pack at the
            // centre of the back at least once before it changes sides.
            pose.Age += Mathf.Min(_time - (pose.LastFrame ?? _time), DoorTurnTime * .5f);
            pose.LastFrame = _time;
            if (steering || pose.Age >= DoorTurnTime || TownSpatialView.SteadyCamera
                || _heroScreenFacing == null || _framedSpeaker != null || InnOpen || Building)
                _thresholdPose = null;
            else
            {
                _thresholdPose = pose;
                if (pose.Age < DoorTurnTime * .5f)
                {
                    // Continue the stride for the hand-off only. A stopped
                    // walk must switch back to idle without another footfall.
                    _framedWalking |= first && pose.Walking && (keys != Vector2.Zero || _walkPath.Count != 0);
                    // The shoulder changes sides when the pack is passing
                    // behind the back. Its destination is the new heading.
                    return (pose.Left, pose.Rear, FacingAlong(facing, pose.Left, pose.Rear).Left);
                }
            }
        }
        var next = _framedSpeaker != null
            ? FacingAlong(facing, _faceLeft, false) : ProjectedFacing(facing, _faceLeft, ref _heroScreenFacing);
        return (next.Left, next.Rear, next.Left);
    }
}
