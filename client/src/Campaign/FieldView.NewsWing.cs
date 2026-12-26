using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private Vector2? _flatJourneyWing;

    private bool ContactWingReady => _guide == null && _directions != null && !JourneyHeader
        && TownWalkAllowed && !OnContact && CacheMark == null && _foxFeet == null
        && (_seeking != null || CanTakeTownRoad && _nearSite == null && _nearExit == null)
        && SoughtContact() != null;

    // At the far milestone a bird on the inward bend offers the same walk
    // as E. After accepting, follow the actual steps, including any detour.
    private bool TraceContactRoad(out Vector2 feet, out Vector2 heading)
    {
        Vector2 cursor = _hero, forward = Vector2.Zero;
        float remaining = 78f;
        void Advance(Vector2 point)
        {
            var offset = point - cursor;
            float length = offset.Length();
            if (length < .01f) return;
            forward = offset / length;
            cursor += forward * Mathf.Min(remaining, length);
            remaining -= length;
        }

        if ((_seeking != null || _onTownRoad && _directions is { Market: true }) && _walkTo is { } first)
        {
            Advance(first);
            foreach (var step in _exitSteps)
            {
                if (remaining <= 0) break;
                Advance(step);
            }
        }
        else
        {
            int branch = TownRoadUnderfoot(out int index);
            if (branch >= 0)
            {
                var road = RegionalRoadPath(branch);
                for (int i = index; i >= 0 && remaining > 0; --i) Advance(road[i]);
            }
        }
        feet = cursor;
        heading = forward;
        return feet.DistanceSquaredTo(_hero) > 22 * 22;
    }

    // A confirmed journey has no local walk or clickable perch. Follow the
    // visible traveller, including the gate bends on both sides of a march.
    private bool TryNewsWing(out Vector2 feet, out Vector2 heading, out float gateArc)
    {
        feet = heading = default;
        gateArc = 0f;
        if (!JourneyHeader || OnGateMarch && _turnQueued || _run?.TrackedNewsRoad is not { } tip || tip.From != _wayFrom || tip.To != _wayTo
            || OnContact || InteractionOpen || _foxFeet.HasValue || _run.Hero is not { } hero) return false;

        float lead = 48f;
        float station = GateDistance;
        if (MarchArmy is { } army)
        {
            int scouts = ScoutCount(ColumnCount(army));
            if (scouts > 0) lead = FileGap(scouts - 1) + 30f;
            if (OnGateMarch)
            {
                // At muster the first soldiers still stand across the branch.
                // Clear their helmets, then let the files catch up on the bend.
                if (!GateInbound) lead += 25f * (1f - Mathf.SmoothStep(GateStart, 62f, station));
                lead *= GateFileScale(station);
            }
            else station = RoadDistance(MarchProgress);
        }
        else
        {
            var world = _run.World;
            if (_resuming || _pendingHaltTick == world.Tick || world.IsHalted(hero) || world.IsBusy(hero)
                || world.RoadRestUntil(hero) != null || world.WayfarerOf(hero.Id) is { Held: true }) return false;
            // The rider eases towards the simulated position between ticks.
            // Road samples are evenly spaced on X, including a reversed ford.
            float t = (_hero.X - _wayRoad[0].X) / (_wayRoad[^1].X - _wayRoad[0].X);
            station = RoadDistance(_reverseFord ? 1f - t : t);
        }

        // An end-on camera leaves less visible road beyond the ranks. Shorten
        // the lead along the lane so the shadow never slides off a switchback.
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (OnGateMarch)
            {
                gateArc = station + (GateInbound ? -lead : lead);
                feet = GatePoint(gateArc, out heading);
                if (GateInbound) heading = -heading;
            }
            else
            {
                feet = RoadCentre(Mathf.Min(station + lead, _roadDistance[^1]), out heading);
                if (_reverseFord) heading = -heading;
            }
            if (feet.DistanceSquaredTo(_hero) < 24f * 24f) return false;
            Vector2 point = SpatialActive ? _spatial!.SwallowFlightPoint(feet) : feet - _camera + Vector2.Up * 16f;
            var bounds = new Rect2(point - Vector2.One * 14f, Vector2.One * 28f);
            if (bounds.Position.Y >= WayHeaderHeight && bounds.End.Y <= Height && bounds.Position.X >= 0
                && bounds.End.X <= Width && !_captionClockBounds.Intersects(bounds) && !FieldActionOverlaps(bounds))
                return true;
            lead *= .68f;
        }
        return false;
    }

    private void DrawJourneyWing(Vector2 offset)
    {
        _flatJourneyWing = null;
        if (!TryJourneyWing(out var feet, out var heading, out var rise, out var scale)) return;
        Vector2 bird = feet + offset + Vector2.Up * (16f + rise);
        _flatJourneyWing = bird;
        WorldContactShadow.Draw(this, feet + offset, .6f * scale);
        DrawSetTransform(bird.Round(), 0f, Vector2.One * scale);
        DrawPaperSwallow(Vector2.Zero, -heading.Y, UiFx.Still || GameOptions.LowGraphics, heading.X < 0);
        DrawSetTransform(Vector2.Zero);
    }
}
