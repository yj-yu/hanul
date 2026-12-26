using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    // PaintMap draws the road beneath buildings and the wings above the
    // marching figures. Both passes share this frame's projection.
    private (int From, int To, int Army, float Progress)? _mapNewsWing;

    // Only an actual departure earns a thread. Never project the end of
    // the rumour, or ask a route finder about the road beyond this leg.
    private bool DrawNewsTrail(CanvasItem canvas)
    {
        _mapNewsWing = null;
        if (_run is not { TrackedNewsRoad: { News: not null } tip, Hero: { IsAlive: true } hero } run
            || tip.Hero != hero.Id || (uint)tip.From >= (uint)_regionPixels.Length
            || (uint)tip.To >= (uint)_regionPixels.Length || !MapKnowsRegion(tip.From) || !MapKnowsRegion(tip.To))
            return false;

        float progress;
        if (hero.Army < 0)
        {
            if (hero.TravelTo != tip.To || World.LocationOf(hero) != tip.From) return false;
            progress = HeroLinkProgress(hero, tip.From);
        }
        else
        {
            if (ArmyRoad.Current(run) is not { } march || march.From != tip.From || march.To != tip.To)
                return false;
            progress = march.Progress;
        }

        DrawMapRouteLeg(canvas, tip.From, tip.To, SwallowTowerKnot, ShowArmyFigures ? 2f : 1.5f, progress, preview: false);

        _mapNewsWing = (tip.From, tip.To, hero.Army, progress);
        return true;
    }

    private void DrawNewsWing(CanvasItem canvas)
    {
        if (_mapNewsWing is not { } leg) return;
        Vector2 OnRoad(float at) => Screen(MapTravelPoint(leg.From, leg.To, at));

        // A marching figure is slid away from the gate to clear its roof.
        // Match that shift on the curve before giving the bird a lead.
        float progress = leg.Progress;
        if (leg.Army >= 0 && _armyPixels.TryGetValue(leg.Army, out var foot))
        {
            Vector2 onward = OnRoad(1f) - OnRoad(progress);
            float shift = (foot - OnRoad(progress)).Dot(onward) / Mathf.Max(1f, onward.LengthSquared());
            progress = Mathf.Lerp(progress, 1f, Mathf.Clamp(shift, 0f, .5f));
        }
        float left = OnRoad(progress).DistanceTo(OnRoad(1f));
        float t = Mathf.Lerp(progress, 1f, Mathf.Min(.58f, 40f / Mathf.Max(1f, left)));
        Vector2 ground = OnRoad(t);
        Vector2 heading = OnRoad(Mathf.Min(1f, t + .08f)) - OnRoad(Mathf.Max(0f, t - .08f));
        if (heading == Vector2.Zero) heading = OnRoad(1f) - OnRoad(0f);
        float scale = Mathf.Clamp(_fitScale * _zoom, .8f, 1.35f);
        float flap = UiFx.Still || GameOptions.LowGraphics ? 0f : Mathf.Sin(Time.GetTicksMsec() * .008f);
        Vector2 bird = (ground + Vector2.Up * ((ShowArmyFigures ? 21f : 12f) + flap)).Round();
        if (!MapFrame.Grow(-12f).HasPoint(bird)) return;

        canvas.DrawSetTransform(ground, 0f, new Vector2(scale, .35f * scale));
        canvas.DrawCircle(Vector2.Zero, 6f, new Color(UiPalette.Void, .58f));
        canvas.DrawCircle(Vector2.Zero, 3f, UiPalette.GoldHi);
        canvas.DrawSetTransform(bird, heading.Angle(), Vector2.One * scale);
        canvas.DrawTextureRectRegion(_swallowWings ??= PaintMapSwallow(), new Rect2(-10, -8, 20, 17),
            new Rect2(20 * (1 + Mathf.RoundToInt(flap)), 0, 20, 17));
        canvas.DrawSetTransform(Vector2.Zero);
    }
}
