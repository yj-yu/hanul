using Godot;

namespace Hanul.Client;

public partial class BattleScene
{
    // Keep the commander and the moving line in the same shot. Weight by
    // survivors so a straggler cannot drag the lens away from the battle.
    private Vector2 FieldLineViewPoint(Vector2 leader)
    {
        Vector2 centre = default;
        int troops = 0;
        foreach (var squad in World.Squads)
        {
            if (squad.Side != LocalSide || !squad.IsFighting) continue;
            centre += ToPixels(squad.Anchor) * squad.Alive;
            troops += squad.Alive;
        }
        if (troops == 0) return leader;
        centre /= troops;

        // Let an approaching enemy enter the frame ahead of the first clash.
        float weight = 0f;
        Vector2 approach = default;
        foreach (var squad in World.Squads)
        {
            if (squad.Side == LocalSide || !squad.IsFighting || Unseen(squad)) continue;
            Vector2 gap = ToPixels(squad.Anchor) - centre;
            float proximity = 1f - Mathf.SmoothStep(135f, 310f, gap.Length());
            approach += gap * (proximity * proximity);
            weight += proximity;
        }

        Vector2 span = centre + approach * (.5f / Math.Max(1f, weight)) - leader;
        float distanceToLine = span.Length();
        _zoomTarget = Mathf.Clamp(205f / Math.Max(1f, distanceToLine), .44f, .86f);
        // Panorama foreshortening magnifies the near edge. Blend back to
        // the commander at eye level, even when the player turns the lens.
        float follow = Mathf.SmoothStep(10f, 21f, _viewPitch);
        Vector2 offset = (span * .64f).LimitLength(132f / _zoom).Rotated(-_viewYawRadians);
        offset.Y = Mathf.Clamp(offset.Y, -78f / _zoom, 78f / _zoom);
        return leader + offset.Rotated(_viewYawRadians) * follow;
    }
}
