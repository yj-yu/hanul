using Godot;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // The field stays in the tree for the sortie. Borrow its rendered world
    // before hiding the campaign, leaving the clock, captions and cards behind.
    internal bool RallyFraming(out Texture2D? landscape, out Material? tint, out Rect2 frame,
        out Vector2 focus, out bool followsCart)
    {
        landscape = null;
        tint = null;
        frame = default;
        focus = default;
        followsCart = false;
        if (_spatialDirty || OutdoorView is not { } view || !view.IsVisibleInTree()) return false;

        // Projection already accounts for render density. Only apply the
        // campaign's canvas transform, including its expanded exploration view.
        var canvas = view.GetGlobalTransformWithCanvas();
        frame = new Rect2(canvas.Origin, canvas * new Vector2(Width, Height) - canvas.Origin);
        var visible = frame.Intersection(GetViewportRect());
        if (!visible.HasArea()) return false;

        landscape = view.LandscapeTexture;
        tint = view.TransitionGrade();
        if (view.RallyAnchor(returning: false) is { } axle && visible.HasPoint(canvas * axle))
        {
            focus = canvas * axle;
            followsCart = true;
        }
        else if (view.OpeningAnchor(FieldCommanderPose.Feet, 11f) is { } hero && visible.HasPoint(canvas * hero))
            focus = canvas * hero;
        else
            focus = visible.GetCenter();
        return true;
    }

    internal Vector2? ReturningCartUv()
    {
        // The battle still owns the root canvas. Use the restaged field's
        // own logical coordinates, independent of its render density.
        if (_spatialDirty || Peek || _rallyReport is not { Local: false } report
            || OutdoorView is not { } view) return null;
        if (!report.Won && (ColumnCartFeet == null || _searchPartyOut || _spentWreck.HasValue)) return null;
        var axle = report.Won ? view.RallyAnchor(returning: true) : view.RallyWreckAnchor();
        return axle / new Vector2(Width, Height);
    }

    internal void AlignRallyRoad(Tween crossing, double duration)
    {
        if (Peek || !RallyReady || _rallyWalk != CampaignHandoff.Rally
            || CampaignHandoff.Setup is not { GuardCart: true, Field: { IsFlat: false } battle }) return;
        // The escort road runs along the X axis at the axle on the battle map.
        float yaw = BattleScene.FieldAngles(battle.Terrain).Yaw;
        OutdoorView?.TurnRallyRoad(crossing, duration, FieldCommanderPose.Feet, -Mathf.DegToRad(yaw));
    }
}

internal sealed partial class TownSpatialView
{
    // A settled manual angle still has a visible axle. The transition may
    // track its projection, but only an untouched camera may turn the road.
    internal bool CanFrameRally => !SteadyCamera && !_scenicView && !_orbitDragging
        && _orbitRemainder.IsZeroApprox()
        && _fieldZoom == 1f && !_fromRoom.HasValue;

    internal Vector2? RallyAnchor(bool returning)
    {
        if (returning && !CanFrameRally) return null;
        if (_fieldCart is not { } cart || !AttachedToField(cart.Bed) || cart.Bed.IsQueuedForDeletion()
            || !cart.Bed.Visible || !returning && !cart.Bed.IsVisibleInTree()) return null;

        var axle = cart.Axle.GlobalPosition;
        if (_camera.IsPositionBehind(axle)) return null;
        var point = ProjectToView(axle);
        var bounds = new Rect2(Vector2.Zero, RenderSize);
        if (!bounds.HasPoint(point)) return null;

        // A guard or banner can hide just the middle of the load. Check
        // both side rails, using the same occlusion test as a road click.
        var pose = cart.Bed.GlobalTransform;
        bool VisibleAt(Vector3 local)
        {
            var sample = ProjectToView(pose * local);
            return bounds.HasPoint(sample) && HitsCart(cart, sample, field: true, cachedOnly: returning);
        }

        if (VisibleAt(new(0, 7f, 0))) return point;
        for (int side = -1; side <= 1; side += 2)
        {
            float across = side * 6.35f;
            if (VisibleAt(new(-6f, 9f, across)) || VisibleAt(new(6f, 9f, across))
                || VisibleAt(new(0, WatchWheelRadius, side * WatchWheelOffset))) return point;
        }
        return null;
    }

    internal Vector2? RallyWreckAnchor()
    {
        // This is the tilted axle on the gate road, before any search party
        // sets out. Use the same visible mesh a player can click after return.
        if (!CanFrameRally || _fieldWreck is not { Overturned: true } wreck
            || !AttachedToField(wreck.Root) || wreck.Root.IsQueuedForDeletion() || !wreck.Root.Visible)
            return null;
        var axle = wreck.AxleCentre;
        if (_camera.IsPositionBehind(axle)) return null;
        var point = ProjectToView(axle);
        return HitsFieldWreck(point, cachedOnly: true) ? point : null;
    }

    internal void TurnRallyRoad(Tween crossing, double duration, Vector2 hero, float bearing)
    {
        if (!CanFrameRally || LocalTurn != 0 || _orbitYaw != 0f || _orbitTilt != 0f
            || _fieldCart is not { } cart || !AttachedToField(cart.Bed)) return;

        // Measure the projected road through the shafts, including the hill's
        // grade. Either end may lead into battle. Never turn the long way round.
        var pose = cart.Bed.GlobalTransform;
        var pivot = cart.Axle.GlobalPosition;
        var original = _camera.GlobalTransform;
        var foot = ProjectToView(pivot);
        var shaft = pose.Basis.X * WatchShaftLength;
        var along = ProjectToView(pivot + shaft) - foot;
        float error = Mathf.Wrap(bearing - along.Angle(), -Mathf.Pi / 2f, Mathf.Pi / 2f);
        if (Mathf.Abs(error) < Mathf.DegToRad(2f) || Mathf.Abs(error) > Mathf.DegToRad(62f)) return;

        // Rotating the shaft in the opposite direction predicts its projected
        // bearing without touching the live lens. Limit both yaw and screen arc.
        float turn = Mathf.DegToRad(GameOptions.LowGraphics ? 7f : 11f) * Mathf.Sign(error);
        float arc = along.AngleTo(ProjectToView(pivot + shaft.Rotated(Vector3.Up, -turn)) - foot);
        if (arc * error <= 0f) return;
        turn *= Mathf.Min(1f, Mathf.Min(Mathf.Abs(error), Mathf.DegToRad(13f)) / Mathf.Abs(arc));

        Transform3D At(float angle)
        {
            var spin = new Basis(Vector3.Up, angle);
            return new Transform3D(spin * original.Basis, pivot + spin * (original.Origin - pivot));
        }

        // Keep both the cart and its commander visible through the turn.
        try
        {
            _camera.GlobalTransform = At(turn);
            if (RallyAnchor(returning: false) == null || OpeningAnchor(hero, 11f) == null) return;
        }
        finally { _camera.GlobalTransform = original; }

        // Only lend the camera to the outgoing picture. A manual draw may
        // span several tween steps. Restore once it actually reached the GPU.
        bool pending = false;
        void Restore()
        {
            pending = false;
            RenderingServer.FramePostDraw -= Restore;
            TreeExiting -= Restore;
            if (_camera.IsInsideTree() && _viewport.RenderTargetUpdateMode != SubViewport.UpdateMode.Always)
                _camera.GlobalTransform = original;
        }

        void Render(float angle)
        {
            _camera.GlobalTransform = At(angle);
            HoldOpeningFrame();
            if (pending) return;
            pending = true;
            TreeExiting += Restore;
            RenderingServer.FramePostDraw += Restore;
        }

        crossing.Parallel().TweenMethod(Callable.From<float>(Render), 0f, turn, duration)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
    }
}
