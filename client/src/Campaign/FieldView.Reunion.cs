using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private Vector2? FormerCompanyFoot(int person, bool marker)
    {
        for (int old = marker ? MaxVisualFollowers + 1 : 1; old < _followerMotion.Length; old++)
            if (_followerMotion[old].Gait.Person == person) return _followerMotion[old].Feet;
        return !marker && _stranded is { } guest && guest.Person.Id == person ? guest.Feet : null;
    }

    // Search outwards from the desired spot. A freed person usually comes
    // from the hero's end, but the file can overtake them on a tight bend.
    private Vector2? VisibleJoinCorner(Vector2 from, int index)
    {
        int split = index < 0 ? _trail.Count : index;
        for (int i = 0; i <= _trail.Count; i++)
        {
            if (i <= split)
            {
                Vector2 newer = i == split ? _hero : _trail[split - i - 1];
                if (newer != from && CanWalkStraight(from, newer)) return newer;
            }
            if (split + i >= _trail.Count) continue;
            Vector2 older = _trail[split + i];
            if (older != from && CanWalkStraight(from, older)) return older;
        }
        return null;
    }

    // A returning companion can join a stationary shoulder or a file already
    // rounding a bend. Keep the normal sample as the moving destination.
    private (Vector2 Feet, int Index) JoinCompanyStep(int slot, (Vector2 Feet, int Index) sample, float delta)
    {
        ref var place = ref _joiningFeet[slot];
        if (place.JoiningFrom is not { } from) return sample;
        place.JoiningFrom = null;
        if (UiFx.Still || from == sample.Feet || !Walkable(from)) return sample;

        Vector2 next = sample.Feet;
        if (!CanWalkStraight(from, next))
        {
            if (VisibleJoinCorner(from, sample.Index) is not { } corner) return sample;
            next = corner;
        }

        // Pass a shoulder instead of walking straight through the hero.
        if (from.DistanceSquaredTo(_hero) >= 12 * 12 && next.DistanceSquaredTo(_hero) >= 12 * 12
            && Geometry2D.GetClosestPointToSegment(_hero, from, next).DistanceSquaredTo(_hero) < 11 * 11)
        {
            Vector2 side = (next - from).Orthogonal().Normalized() * 16f;
            if ((from - _hero).Dot(side) < 0f) side = -side;
            for (int i = 0; i < 2; i++, side = -side)
            {
                Vector2 shoulder = _hero + side;
                if (_hasTown && NearGatePost(shoulder) || !CanWalkStraight(from, shoulder)
                    || !CanWalkStraight(shoulder, next)) continue;
                next = shoulder;
                break;
            }
        }

        // Give the old mark its first frame as a person, then let the shared
        // gait, contact shadow and picking follow each accepted ground step.
        float stride = _followerMotion[slot].Gait.Person == _visualFollowers[slot - 1].Id
            ? HeroSpeed * 1.6f * _run!.Time.LocalWalkMultiplier * Mathf.Min(delta, .1f) : 0f;
        Vector2 feet = from.MoveToward(next, stride);
        if (feet != sample.Feet) place.JoiningFrom = feet;
        place.Heading = next - from;
        return (feet, -slot);
    }
}
