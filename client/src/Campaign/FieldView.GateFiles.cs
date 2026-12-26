using Godot;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    internal const int SignEscort = 3;
    private readonly record struct GateFile(Vector2 Feet, Vector2 Heading, float Walked, float Handoff, bool Lamp,
        bool Returning = false);
    private readonly GateFile[] _gateFiles = new GateFile[GatePlaces];
    private (Vector2[] Path, float Distance, int Present, int Scouts, float? HomeFrom, Vector2 Commander)? _gateFileSample;

    // The slot owns the uniform and the chalk mark. Only the spacing on
    // the road closes up over fallen soldiers. Reconstruct the whole pose
    // from one sample so a paused reload or a reversal keeps the same feet.
    private void PlaceGateFiles(ReadOnlySpan<int> ranks, int scouts, float distance, Vector2[]? escort = null,
        float? homeFrom = null)
    {
        Vector2 At(float at, out Vector2 heading) => escort == null
            ? GatePoint(at, out heading) : ApproachLane(escort, at, out heading);

        int present = 0;
        for (int i = 0; i < ranks.Length; i++)
            if (ranks[i] >= 0) present |= 1 << i;
        Vector2 commander = escort != null && ReturningOrder ? ReturnFoot : _hero;
        var sample = (escort ?? _gatePath, distance, present, scouts, homeFrom, commander);
        if (_gateFileSample == sample) return;
        _gateFileSample = sample;

        // Reserve the rear before the van steps out between the two ranks.
        for (int i = 0; i < ranks.Length; i++)
        {
            Vector2 foot = _musterFeet[i];
            _gateFiles[i] = new(foot, new Vector2(Mathf.Sign(_gate.X - foot.X), .4f), 0f, 0f, i == 1);
        }

        Vector2 fork = At(60f, out var forward);
        Span<Vector2> route = stackalloc Vector2[6];
        float spacing = escort == null ? GateFileScale(distance) : 1f;
        int order = 0;
        for (int i = 0; i < ranks.Length; i++)
        {
            if (ranks[i] < 0) continue;
            // Only the leading guard walks to the sign. The rest await the order.
            if (escort != null && order >= SignEscort) break;
            if (homeFrom is float post)
            {
                ReturnFromSign(escort!, post, distance, order++, i, ranks);
                continue;
            }
            bool scout = order < scouts;
            int file = scout ? scouts - 1 - order : order - scouts;
            float gap = FileGap(file) * spacing;
            float station = distance + (scout ? gap : -gap);
            // The inner rank passes through the gap between the watch at
            // (16,20) and the first post of the outer rank at (32,32).
            route[0] = _musterFeet[i];
            float side = Mathf.Sign(route[0].X - _gate.X);
            bool inner = route[0].Y < _gate.Y + 20f;
            route[1] = _gate + new Vector2(side * 30f, inner ? 18f : 32f);
            route[2] = _gate + new Vector2(side * 18f, inner ? 34f : 32f);
            float across = route[0].DistanceTo(route[1]) + route[1].DistanceTo(route[2]);

            // Join a bend on our side after the turn. On the opposite
            // branch scouts pass the commander on the outside shoulder.
            float bend = (fork.X - _gate.X) * side;
            int stops = 3;
            float join = bend > 9f ? Mathf.Max(54f, 76f - bend) : 47f;
            if (scout && bend <= 9f)
            {
                route[stops++] = _gate + new Vector2(side * 18f, 66f);
                if (bend < -9f) route[stops++] = fork + forward.Orthogonal() * (side * 20f);
                join = 92f;
            }
            float shoulder = file % 2 == 0 ? 4f : -4f;
            route[stops++] = At(join, out var tangent) + tangent.Orthogonal() * shoulder;
            float approach = across;
            for (int j = 3; j < stops; j++) approach += route[j - 1].DistanceTo(route[j]);

            // Scouts quicken to pass the commander. The others wait for
            // their own gap to open, including those in the nearer rank.
            float walked;
            if (scout)
            {
                float advance = (distance - GateStart - order * 1.5f) * 3.2f;
                station = Mathf.Min(station, join + advance - approach);
                walked = approach + station - join;
            }
            else
            {
                float due = join + gap;
                float release = Mathf.Max(GateStart + 13f + file * 5f, due - approach / 1.6f);
                walked = distance >= due ? approach + station - join : approach * (distance - release) / (due - release);
            }
            order++;
            if (walked <= 0f) continue;

            Vector2 feet, heading;
            if (station < join)
            {
                feet = ApproachLane(route[..stops], walked, out heading);
                if (!ClearGateFile(feet, i, ranks, commander))
                    feet = StepAside(feet, heading, i, ranks, route[0], commander);
            }
            else
            {
                // Once clear of the square, use the road's exact file spacing.
                // Fold in on a narrow deck, then spread again on the far bank.
                feet = At(station, out heading);
                feet = GateRoadFoot(feet, heading, shoulder, i, ranks, commander);
            }
            float handoff = Mathf.SmoothStep(across - 8f, across + 10f, walked);
            bool lamp = i == 1 && handoff < 1f || !scout && file % 6 == 3;
            _gateFiles[i] = new(feet, heading, walked, handoff, lamp);
        }
    }

    // The officer has declined to march. At the sign the guard are between
    // the officer and the gate. Part on alternating shoulders, then fall in
    // behind in the same order. The standard never goes back to its chalk
    // mark outside the walls. All three turns are driven by the actual walk.
    private void ReturnFromSign(Vector2[] lane, float post, float distance, int file, int slot, ReadOnlySpan<int> ranks)
    {
        float gap = FileGap(file);
        float back = post - distance;
        float follow = Mathf.Max(0f, back - 2f * gap);
        float open = Mathf.SmoothStep(0f, gap - 14f, back);
        float close = Mathf.SmoothStep(2f * gap - 10f, 2f * gap + 5f, back);
        float shoulder = (file % 2 == 0 ? 1f : -1f) * (4f + 13f * (open - close));
        Vector2 feet = ApproachLane(lane, Mathf.Max(0f, post - gap - follow), out var heading);
        feet = GateRoadFoot(feet, heading, shoulder, slot, ranks, _hero);
        // Hold a standing pose while the officer and earlier files pass.
        bool waiting = open >= 1f && close <= 0f;
        float walked = waiting ? 0f : follow + 13f * (open + close);
        _gateFiles[slot] = new(feet, walked > 0f ? heading : -heading, walked, 0f, slot == 1);
    }

    private Vector2 GateRoadFoot(Vector2 feet, Vector2 heading, float shoulder, int slot, ReadOnlySpan<int> ranks,
        Vector2 commander)
    {
        Vector2 offset = feet + heading.Orthogonal() * shoulder;
        if (ClearGateFile(offset, slot, ranks, commander)) return offset;
        return ClearGateFile(feet, slot, ranks, commander)
            ? feet : StepAside(feet, heading, slot, ranks, feet, commander);
    }

    // The first surviving files carried the standard to the sign. Reuse
    // their outward path in reverse, then join each soldier to the same
    // slot in the live formation, which can already be moving out.
    private void RejoinGateFiles(ReadOnlySpan<int> ranks, int scouts, float distance, Vector2[] lane)
    {
        PlaceGateFiles(ranks, 0, ReturnArc, lane);
        Span<GateFile> escort = stackalloc GateFile[GatePlaces];
        _gateFiles.CopyTo(escort);
        PlaceGateFiles(ranks, scouts, distance);
        // The blended pose belongs to neither cached formation.
        _gateFileSample = null;
        float join = 1f - ReturnBlend;
        int guards = 0;
        for (int i = 0; i < ranks.Length && guards < SignEscort; i++)
        {
            if (ranks[i] < 0) continue;
            guards++;
            var guard = escort[i];
            var target = _gateFiles[i];
            Vector2 feet = guard.Feet.Lerp(target.Feet, join);
            Vector2 heading = guard.Walked > 0f ? -guard.Heading : guard.Heading;
            float walked = guard.Walked > 0f ? ReturnWalked : 0f;
            if (join > 0f && target.Walked > 0f)
            {
                heading = guard.Feet.DirectionTo(target.Feet);
                if (heading.IsZeroApprox() || join > .95f) heading = target.Heading;
                walked = ReturnWalked + feet.DistanceTo(guard.Feet);
            }
            if (walked > 0f && !ClearGateFile(feet, i, ranks, ReturnFoot))
                feet = StepAside(feet, heading, i, ranks, feet, ReturnFoot);
            _gateFiles[i] = new(feet, heading, walked, target.Handoff, join < .5f ? i == 1 : target.Lamp, true);
        }
    }

    private static Vector2 ApproachLane(ReadOnlySpan<Vector2> route, float walked, out Vector2 heading)
    {
        for (int j = 1; j < route.Length; j++)
        {
            float length = route[j - 1].DistanceTo(route[j]);
            if (walked < length)
            {
                heading = route[j - 1].DirectionTo(route[j]);
                return route[j - 1] + heading * walked;
            }
            walked -= length;
        }
        heading = route[^2].DirectionTo(route[^1]);
        return route[^1];
    }

    private Vector2 StepAside(Vector2 feet, Vector2 heading, int slot, ReadOnlySpan<int> ranks, Vector2 fallback,
        Vector2 commander)
    {
        for (int radius = 4; radius <= 20; radius += 4)
        for (int step = 0; step < 8; step++)
        {
            Vector2 at = feet - heading.Rotated(step * Mathf.Pi / 4f) * radius;
            if (ClearGateFile(at, slot, ranks, commander)) return at;
        }
        return fallback;
    }

    private bool ClearGateFile(Vector2 at, int slot, ReadOnlySpan<int> ranks, Vector2 commander)
    {
        if (at.DistanceSquaredTo(commander) < 15 * 15 || _rackFeet?.DistanceSquaredTo(at) < 19 * 19) return false;
        if (OnGateMarch)
        {
            foreach (var (place, person, _) in _companyFile)
            {
                var companion = _followerMotion[place];
                if (companion.Gait.Person == person.Id && at.DistanceSquaredTo(companion.Feet) < 12 * 12) return false;
            }
        }
        Vector2 offset = (at - _gate).Abs();
        if (offset.DistanceSquaredTo(new Vector2(16, 20)) < 10 * 10) return false;
        for (int i = 0; i < ranks.Length; i++)
            if (i != slot && ranks[i] >= 0 && at.DistanceSquaredTo(_gateFiles[i].Feet) < 10 * 10) return false;
        foreach (var post in _townLights)
            if (at.DistanceSquaredTo(post.Feet) < 9 * 9) return false;
        foreach (var piece in _decor)
            if (at.DistanceSquaredTo(piece.Feet) < 8 * 8) return false;
        return Walkable(at);
    }
}
