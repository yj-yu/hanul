using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;

namespace Hanul.Client.Campaign;

// The threshold links two terrain meshes. Carry the projected footprint,
// scale and wheel travel, never a world coordinate or a saved zoom.
internal readonly record struct GateFrame(Vector2 Pixel, float Scale, float WheelTravel = 0f);

public partial class TownView
{
    internal GateFrame? IncomingGate { private get; set; }
    internal GateFrame? OutgoingGate => SpatialActive ? _spatial!.GateProjection(_hero) : null;
    internal Vector2 GateScreenFoot => ToView(_hero);
}

internal sealed partial class TownSpatialView
{
    internal GateFrame? GateProjection(Vector2 feet)
    {
        if (UiFx.Still || !_followReady || _orbitDragging) return null;
        var pixel = GroundToView(feet);
        if (pixel.X < 48f || pixel.Y < 40f || pixel.X > TownView.Width - 48 || pixel.Y > TownView.Height - 24)
            return null;
        return new GateFrame(pixel, _opticalZoom / _framing);
    }

    internal void ContinueThroughGate(Vector2 feet, GateFrame frame)
    {
        if (UiFx.Still || _orbitDragging) return;
        _followReady = false;
        ReturnFromRoom(feet, frame.Pixel, Mathf.Clamp(frame.Scale, .72f, 2.2f), true);
    }

    private Vector2 _anchorFeet, _anchorPixel;
    private float _anchorWeight;

    internal void SetScreenAnchor(Vector2 feet, Vector2 pixel, float weight)
    {
        if (_anchorWeight == 0f && weight > 0f) _followReady = false;
        _anchorFeet = feet;
        _anchorPixel = pixel;
        _anchorWeight = weight;
    }
}

public partial class FieldView
{
    internal GateFrame? IncomingGate { private get; set; }
    internal GateFrame? OutgoingGate => SpatialActive && !OnWay && _hero.DistanceSquaredTo(_gate) < Reach * Reach
        && _spatial!.GateProjection(_hero) is { } frame
        ? frame with { WheelTravel = CartState > 0 ? ColumnCartRoll : 0f } : null;

    private bool _leadingSortie;
    private bool FromBarracks { get; set; }
    private float? SortieProgress { get; set; }
    private Vector2 _gateScreenFoot, _sortieStart, _sortieEnd;

    private void ResetSortie()
    {
        _leadingSortie = FromBarracks = false;
        SortieProgress = null;
        _spatial?.SetScreenAnchor(default, default, 0f);
    }

    // Only a completed walk from the barracks brings the file through
    // the opening. Map entry and automatic homecoming use the normal ranks.
    internal void LeadFromTown(int army, Vector2 feet)
    {
        if (!Active || !ChoosingSortie || _sortieCompany!.Id != army || _sea) return;
        FromBarracks = true;
        if (UiFx.Still || _hero.DistanceSquaredTo(_gate) > Reach * Reach) return;

        _sortieEnd = _hero;
        _gateScreenFoot = feet.Clamp(new Vector2(115f, 86f), new Vector2(Width - 115f, Height - 54f));
        for (int y = -8; y <= 6; y += 2)
        {
            var first = _gate + Vector2.Down * y;
            if (!Walkable(first) || !CanWalkStraight(first, _sortieEnd)) continue;
            _hero = _sortieStart = first;
            _leadingSortie = true;
            SortieProgress = 0f;
            ResetFieldTrail();
            return;
        }
    }

    // A local sidestep frees the player immediately. The files continue
    // to their posts even if the player orders a road while still paused.
    private bool AdvanceSortie(float delta, bool onWay)
    {
        if (SortieProgress is not float phase) return false;
        bool atStart = OnGateMarch && !GateInbound && GateDistance <= GateStart + 1f;
        if (UiFx.Still || (onWay ? !atStart : !ChoosingSortie))
        {
            SortieProgress = null;
            _leadingSortie = false;
            return true;
        }
        if (!AcceptsWorldInput || InteractionOpen) return false;
        phase = Mathf.Min(1f, phase + Mathf.Min(delta, .1f) * _run!.Time.LocalWalkMultiplier / 1.25f);
        SortieProgress = phase < 1f ? phase : null;
        if (atStart)
        {
            if (_leadingSortie) _hero = _sortieStart.Lerp(_hero, phase);
            _leadingSortie &= phase < 1f;
        }
        return true;
    }

    private void StepBeyondGate()
    {
        var from = _hero;
        _hero = _sortieStart.Lerp(_sortieEnd, SortieProgress ?? 1f);
        _localRouteTravelled = from.DistanceTo(_hero);
        _leadingSortie = _moving = SortieProgress.HasValue;
        if (_localRouteTravelled > 0f)
        {
            FaceTravel(_hero - from);
            AdvanceFieldStride(_localRouteTravelled);
            FieldFollowerMotion.RecordManualStep(_trail, from, _hero, static (a, b) => a.DistanceTo(b),
                this, static (view, a, b) => view.CanWalkStraight(a, b));
        }
    }
}
