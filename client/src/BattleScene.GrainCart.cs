using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.Ui;
using Hanul.Sim.Battle;

namespace Hanul.Client;

public partial class BattleScene
{
    private const float CartOpeningZoom = .76f;
    private bool _manualCartZoom;
    private bool _frameCartResult;

    internal Vector2? RallyReturnAxle()
    {
        // Finish has released the campaign hand-off. The displayed battle
        // still owns its winning side, submitted poses and camera transform.
        if (!_resultShown || !_frameCartResult || !World.IsOver
            || !Mathf.IsEqualApprox(_viewYaw, _defaultBattleYaw)
            || !Mathf.IsEqualApprox(_viewPitch, _defaultBattlePitch)
            || !Mathf.IsEqualApprox(_viewYawTarget, _defaultBattleYaw)
            || !Mathf.IsEqualApprox(_viewPitchTarget, _defaultBattlePitch)
            || _groundLayer?.Relief?.VisibleGrainAxle(overturned: World.Winner != LocalSide) is not { } axle)
            return null;

        Vector2 screen = GetCanvasTransform() * axle;
        // Enter is valid while the camera is still moving behind the card.
        return GetViewportRect().HasPoint(screen) && screen.X < 2f * BattleResultPanel.ObjectiveCentreX
            ? screen : null;
    }

    private Vector2 FrameCartResult(BattleRelief relief)
    {
        // Keep the live field beside the result. Enter and Escape still
        // work from the first frame, even while the lens eases in.
        if (UiFx.Still || GameOptions.ReduceCameraMotion) return _camPos;
        _zoomTarget = 1.36f;
        return relief.FrameGroundPoint(ToPixels(BattleWorld.CartPosition),
            (BattleResultPanel.ObjectiveCentreX - GetViewportRect().GetCenter().X) / _zoom);
    }

    // Leave room for the cart on the left and the command strip on the
    // right. Only the automatic follow camera closes in as the lines meet.
    // AdvanceBattleZoom eases the new target on the next frame.
    private Vector2 CartViewPoint(Vector2 leader)
    {
        Vector2 cart = ToPixels(BattleWorld.CartPosition);
        float far = cart.X + 31 * PixelsPerTile;
        if (!UiFx.Still && !GameOptions.ReduceCameraMotion)
        {
            float front = Mathf.Max(leader.X, cart.X + 10 * PixelsPerTile);
            foreach (var squad in World.Squads)
                if (squad.IsFighting && !Unseen(squad)) front = Mathf.Max(front, ToPixels(squad.Anchor).X);
            foreach (var captain in World.Generals)
                if (captain.IsAlive) front = Mathf.Max(front, ToPixels(captain.Position).X);
            far = Mathf.Min(cart.X + 41 * PixelsPerTile, front);
            if (!_manualCartZoom && !_zoomGiven)
            {
                float span = (far - cart.X) / PixelsPerTile;
                _zoomTarget = Mathf.Clamp(31f * CartOpeningZoom / span, .64f, 1f);
            }
        }
        var centre = new Vector2((cart.X + far) * .5f + PixelsPerTile, cart.Y);
        var follow = centre - Vector2.Down.Rotated(_viewYawRadians) * (51f / _zoom);
        // A commander breaking away from the road takes the camera with them.
        float overview = (1f - Mathf.SmoothStep(1f, 1.15f, _zoom))
            * (1f - Mathf.SmoothStep(210, 390, leader.DistanceTo(follow) * _zoom));
        if (overview > 0f && _groundLayer?.Relief is { } relief)
        {
            // The departing road leaves the axle near mid-height. A fixed
            // depth offset puts it behind the squad cards on a rising road.
            // Keep the visible front's horizontal span, then yield to orbit.
            float turn = Mathf.Max(Mathf.Abs(WrapBattleYaw(_viewYaw - _defaultBattleYaw)),
                Mathf.Abs(_viewPitch - _defaultBattlePitch));
            if (turn < 20f)
            {
                float offsetX = ToViewAxes(cart - centre).X;
                follow = relief.FrameGroundPoint(cart, offsetX).Lerp(follow, Mathf.SmoothStep(0f, 20f, turn));
            }
        }
        return leader.Lerp(follow, overview);
    }

    private static readonly Vector2 CartPennantOffset = new(-28, -7);
    private static Vector2 CartCorner(Vector2 feet, Texture2D sprite) =>
        feet - new Vector2(sprite.GetWidth() / 2, sprite.GetHeight() - 1);

    private bool HitsGrainCart(Vector2 screen)
    {
        if (!World.GuardCart || World.IsOver || CampaignHandoff.Rally is not { } offer) return false;
        Vector2 canvas = PointerToCanvas(screen);
        Vector2 feet = ToPixels(BattleWorld.CartPosition);
        var flag = TownSpatialView.RallyTexture(false, 0, true);
        Vector2 flagFeet = feet + CartPennantOffset;
        if (_groundLayer?.Relief is { } relief)
            return relief.HitsGrainCart(canvas, flag);

        var wagon = TownSpatialView.RallyCartTexture(0, offer.Delivery(World.CartDamage), World.CartDangerTicks > 0);
        return TownSpatialView.RallyInk(wagon, canvas - CartCorner(feet, wagon))
            || TownSpatialView.RallyInk(flag, canvas - CartCorner(flagFeet, flag));
    }

    // The escort's wagon stays on the road behind the two starting squads.
    private void DrawGrainCart(BattleRelief? relief)
    {
        if (CampaignHandoff.Rally is not { } offer) return;
        var feet = ToPixels(BattleWorld.CartPosition);
        bool lost = World.IsOver && World.Winner != CampaignHandoff.PlayerSide;
        int sacks = offer.Delivery(World.CartDamage);
        bool threatened = !World.IsOver && World.CartDangerTicks > 0;
        var flagFeet = feet + CartPennantOffset;
        if (relief == null)
        {
            if (!lost)
            {
                var flag = TownSpatialView.RallyTexture(false, 0, true);
                DrawTexture(flag, CartCorner(flagFeet, flag));
            }
            var cart = TownSpatialView.RallyCartTexture(lost ? -1 : 0, sacks, threatened);
            DrawTexture(cart, CartCorner(feet, cart));
            return;
        }

        relief.ShowGrainCart(feet, sacks, threatened, lost);
        if (lost) return;
        var (shadow, anchor) = FootShadow(LocalSide, FootShadowStyle.HorseWedge, true);
        var pennant = TownSpatialView.RallyTexture(false, 0, true);
        relief.AddTerrainFootMark(shadow, anchor, flagFeet, Colors.White, alignToSlope: true);
        relief.AddTerrainTroop(pennant, new Rect2(Vector2.Zero, pennant.GetSize()), flagFeet, true, Colors.White, 1f, false);
    }
}
