using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;

namespace Hanul.Client.Campaign;

// The threshold links two terrain meshes. Carry the projected footprint,
// scale and travel along the stone, never a saved position or zoom.
internal readonly record struct GateFrame(Vector2 Pixel, float Scale, float WheelTravel = 0f, Vector2? Bearing = null,
    bool Surveyed = false, (ulong Stamp, Vector2I Arch)? Exit = null, float StoneInset = 0f, GateParty? Party = null);

public partial class TownView
{
    internal GateFrame? LeavingGate { get; private set; }
    internal GateFrame? OutgoingGate => StreetDeparture() ?? (SpatialActive ? _spatial!.GateProjection(_hero) : null);
    internal Vector2 GateScreenFoot => ToView(_hero);

    private GateFrame? StreetDeparture(bool escape = false)
    {
        if (!SpatialActive || Building || _streetSurvey is not { } gate) return null;
        // Allow a couple of steps either side of this opening. An Esc from
        // deeper in town still resumes the ordinary view over the region.
        Vector2 offset = _hero - Vector2.Down * 4f - gate.Centre;
        float halfWidth = gate.Span / (2f * (gate.South ? 1f : TownSpatialView.DepthScale));
        if (Mathf.Abs(offset.Dot(gate.Inward)) > Tile * 2.5f
            || Mathf.Abs(offset.Cross(gate.Inward)) > halfWidth + Tile) return null;

        var foot = _framedHero.DistanceSquaredTo(_hero) < 48f * 48f ? _framedHero : _hero;
        if (_spatial!.GateProjection(foot, exitSide: gate.Inward.X) is not { } frame) return null;
        return frame with { Exit = (gate.Stamp, gate.Arch), StoneInset = escape ? LastGateStep(gate, foot) : 0f,
            Party = PartyLeavingStreet(gate) };
    }
}

internal sealed partial class TownSpatialView
{
    internal GateFrame? GateProjection(Vector2 feet, bool enteringTown = false, int? exitSide = null)
    {
        if (exitSide.HasValue && !CanReturnThroughGate) return null;
        bool surveyed = exitSide.HasValue || enteringTown && _fieldSurvey != null && UntouchedGateLens;
        if (SteadyCamera && !surveyed || !_followReady || _orbitDragging) return null;
        // A walk commits its final move just before switching scenes. Use
        // the visible foot, not that new world point in the previous camera.
        var foot = enteringTown && surveyed && _displayedGateFeet is { } shown && shown.DistanceSquaredTo(feet) < 48f * 48f
            ? shown : enteringTown && _followingArch ? _anchorFeet : feet;
        var pixel = GroundToView(foot);
        if (pixel.X < 48f || pixel.Y < 40f || pixel.X > TownView.Width - 48 || pixel.Y > TownView.Height - 24)
            return null;
        // Undo AlignEntrance's quarter turn when returning to the field.
        Vector2? bearing = (enteringTown || exitSide.HasValue) && UntouchedGateLens && _appliedCameraOrbit is { } pose
            ? new Vector2(pose.Degrees.Y + 90f * exitSide.GetValueOrDefault(), -pose.Degrees.X) : null;
        float scale = _opticalZoom / _framing;
        if (bearing.HasValue && surveyed && _visibleGroundPose is { } lens)
        {
            // The coastal camera looks past the feet toward the water. A
            // scale measured at its focus makes the whole street grow on
            // that step. Anchor the new focus at the walker's actual depth.
            float depth = lens.Basis.Z.Dot(lens.Origin - GroundActorSpatial(foot));
            if (depth > _camera.Near)
                scale = TownView.Height / (2f * _cameraHalfSlope * depth);
        }
        return new GateFrame(pixel, scale, Bearing: bearing, Surveyed: surveyed);
    }

    // Retain the nearest quarter turn when a surveyed door faces away
    // from the harbour. The remaining yaw only lasts through the approach.
    private static (float RestYaw, float Offset) GateYaw(float bearing, float basis, bool surveyed)
    {
        float angle = Mathf.Wrap(bearing - basis, -180f, 180f);
        float rest = surveyed && Mathf.Abs(angle) > 48f ? Mathf.Round(angle / 90f) * 90f : 0f;
        return (rest, Mathf.Clamp(angle - rest, -48f, 48f));
    }

    internal void ContinueThroughGate(Vector2 feet, GateFrame frame)
    {
        if (_orbitDragging || SteadyCamera && !frame.Surveyed) return;
        if (frame.Exit is { } exit && (!CanReturnThroughGate || _fieldSurvey is not { } gate
            || exit != (gate.Stamp, gate.Arch))) return;
        _gateTurn = null;
        if (frame.Bearing is { } entry && UntouchedGateLens)
        {
            var (rest, yaw) = GateYaw(entry.X, _baseCameraYaw, frame.Surveyed);
            // An automatic return only has the residual turn to unwind.
            // Home can already have dropped the town's retained quarter turn.
            if (frame.Exit.HasValue && rest != 0f) return;
            float tilt = Mathf.Clamp(entry.Y - _baseCameraTilt, -9f, 9f);
            _gateTurn = new GateTurn(new Vector2(yaw, tilt), .73f + Mathf.Abs(yaw) * .019f, feet, rest)
            {
                Held = SteadyCamera,
                Quiet = SteadyCamera ? (frame.Pixel, feet, 1f) : null,
                QuietZoom = SteadyCamera && frame.Surveyed && _fieldZoom == 1f
                    ? Mathf.Clamp(frame.Scale * _framing, .72f, 2.2f) : null,
            };
        }
        _followReady = false;
        if (SteadyCamera) return;
        ReturnFromRoom(feet, frame.Pixel, Mathf.Clamp(frame.Scale, .72f, 2.2f), throughGate: true);
    }

    private bool UntouchedGateLens => !_scenicView && !_orbitDragging && _orbitYaw == 0f && _orbitTilt == 0f;
    internal bool CanReturnThroughGate => UntouchedGateLens && _orbitRemainder == Vector2.Zero && _viewFov == DefaultCameraFov;
    internal bool CanGuideGate => !SteadyCamera && UntouchedGateLens;
    private record struct GateTurn(Vector2 Offset, float Duration, Vector2 Entry, float RestYaw)
    {
        internal float Age;
        internal bool Held;
        internal (Vector2 Pixel, Vector2 Feet, float Weight)? Quiet;
        internal float? QuietZoom;
        internal (Vector2 Goal, Vector2 Last)? Walk;
    }

    private GateTurn? _gateTurn;

    // Keep the foot where it was on the road without a timed pan or zoom.
    // Only the walk releases this frame. Backtracking never tightens it.
    internal void TrackQuietGate(Vector2 feet)
    {
        if (_gateTurn is not { Quiet: { } quiet } turn) return;
        float weight = Mathf.Min(quiet.Weight, 1f - Mathf.SmoothStep(0f, 96f, feet.DistanceTo(turn.Entry)));
        turn.Quiet = SteadyCamera && weight > 0f ? (quiet.Pixel, feet, weight) : null;
        _gateTurn = turn;
    }

    private Vector2 GateTurnOffset()
    {
        if (_gateTurn is not { } turn) return Vector2.Zero;
        return Vector2.Right * turn.RestYaw + turn.Offset * (1f - Mathf.SmoothStep(0f, turn.Duration, turn.Age));
    }

    // If the player takes the wheel during the turn, carry the visible
    // pose into the manual controls, without fighting or restarting it.
    private void TakeOverGateTurn()
    {
        if (_gateTurn is null) return;
        Vector2 offset = GateTurnOffset();
        _gateTurn = null;
        _orbitYaw += offset.X;
        _orbitTilt += offset.Y;
    }

    private Vector2? _displayedGateFeet;
    private Vector2 _anchorFeet, _anchorPixel;
    private float _anchorWeight;
    private bool _followingArch;

    internal void SetScreenAnchor(Vector2 feet, Vector2 pixel, float weight, bool arch = false, bool continuous = false)
    {
        _followingArch = arch && weight > .85f;
        if (_anchorWeight == 0f && weight > 0f && !arch && !continuous) _followReady = false;
        _anchorFeet = feet;
        _anchorPixel = pixel;
        _anchorWeight = weight;
    }
}

public partial class FieldView
{
    internal GateFrame? IncomingGate { private get; set; }
    private (GateSurvey Gate, Vector2 Foot, float Inset)? _returnStone;

    internal GateFrame? OutgoingGate
    {
        get
        {
            var stone = _returnStone;
            _returnStone = null;
            if (!SpatialActive || OnWay || _hero.DistanceSquaredTo(_gate) >= Reach * Reach
                || _spatial!.GateProjection(_hero, enteringTown: true) is not { } frame) return null;
            float step = frame.Surveyed && stone is { } last && _hero == last.Foot
                && ReferenceEquals(last.Gate, _spatial.SurveyedGate) ? last.Inset : 0f;
            return frame with { WheelTravel = CartState > 0 ? ColumnCartRoll : 0f, StoneInset = step,
                Party = frame.Surveyed && _spatial.SurveyedGate is { } gate ? PartyEnteringStreet(gate) : null };
        }
    }

    // Resume has already discarded the old trail. A short turn back may
    // keep the same stone, but never place the party past a pier or guest.
    internal void ResumeAtGate(GateFrame frame)
    {
        IncomingGate = frame;
        _returnStone = null;
        if (ReturningParty(frame) is { } party) _walked = party.Phase;
        if (frame.StoneInset <= 0f || frame.Exit is not { } exit || _spatialDirty || OnWay || Peek || _sea
            || _run is not { Autoplay: false, HeroInCustody: false, Hero: { Army: < 0, TravelTo: < 0 } }
            || _spatial is not { CanReturnThroughGate: true, SurveyedGate: { } gate } view
            || exit != (gate.Stamp, gate.Arch)) return;

        Vector2 at = gate.ToField(gate.Landing + (Vector2)gate.Inward * frame.StoneInset);
        if (_hero.X != at.X || _hero.Y < at.Y || _hero.Y > gate.FieldFoot.Y
            || at.DistanceSquaredTo(_gate) >= Reach * Reach || !CanWalkStraight(_hero, at)
            || IsWater(at) || !view.OnLevelSoil(at) || NearGatePost(at) || CrowdsEscort(at)
            || Near(_waitingFeet) || Near(ReturningPorterFeet) || Near(_searchLead?.Feet)
            || _gateGuide is { Visible: true } guide && Near(guide.Feet)
            || _watchFeet.Any(Near) || _decor.Exists(prop => Near(prop.Feet))) return;
        _hero = at;
        _returnStone = (gate, at, frame.StoneInset);

        bool Near(Vector2? point) => point?.DistanceSquaredTo(at) < 12f * 12f;
    }

    private bool _leadingSortie;
    private bool FromBarracks { get; set; }
    private float? SortieProgress { get; set; }
    private Vector2 _gateScreenFoot, _sortieStart, _sortieEnd;

    private void ResetSortie()
    {
        _returnStone = null;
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
