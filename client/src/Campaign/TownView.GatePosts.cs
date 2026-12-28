using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private (int Slot, float Side)? _gateFlag;

    private static void HideStreetFires(TownSpatialView view)
    {
        for (int i = 0; i < 2; i++) view.SetStreetFire(i, null, false, false);
    }

    private Vector2? NearbyGateWatch()
    {
        if (!LocalGate) return null;
        Vector2? focus = null;
        for (int i = 0; i < _innerPosts.Length; ++i)
        {
            if (_innerPosts[i] is not { } post) continue;
            var feet = _patrols[i] is { Travel: > 0 } patrol ? patrol.Feet : post.Feet;
            if (_hero.DistanceSquaredTo(feet) > 96f * 96f) continue;
            focus = focus?.Lerp(feet, .5f) ?? feet;
        }
        return focus;
    }

    private int StageGatePatrol(TownSpatialView? view, Color light,
        List<(float Y, int Kind, int Index)>? order, GateDuty watch)
    {
        Array.Clear(_innerFeet);
        _gateFlag = null;
        if (!LocalGate)
        {
            if (view != null) HideStreetFires(view);
            return 0;
        }
        int used = 0;
        var colours = watch.Company;
        for (int i = 0; i < 2; i++)
        {
            int side = 2 * i - 1;
            if (_innerPosts[i] is not { } p)
            {
                view?.SetStreetFire(i, null, false, false);
                continue;
            }
            var patrol = _patrols[i];
            bool lit = watch.Posted(side) && patrol is not { Relief: true };
            if (view != null)
            {
                view.SetStreetFire(i, p.Hearth, lit, watch.UnitAt(side) != null);
                var carrier = watch.Posted(side) && patrol is { Relief: true, Travel: > 0 } ? patrol : null;
                view.PassWatchFire(i, carrier?.Feet, carrier?.HandOff ?? 0f);
            }
            else order!.Add((p.Hearth.Y, 10, CompanyLimit + 2 + i));
            if (!watch.Posted(side)) continue;
            used |= 1 << i;
            if (patrol is { Relief: true, Travel: 0 }) continue;

            Vector2 feet = patrol?.Feet ?? p.Feet;
            Vector2 heading = patrol is { Stride: > 0 } or { Relief: true } ? patrol.Heading : _hero - feet;
            if (heading.LengthSquared() > 120 * 120) heading = new Vector2(-side, .65f);
            if (patrol == null || (!patrol.Relief && patrol.Stride == 0))
            {
                Vector2 aside = (feet - p.Hearth).Normalized();
                feet = YieldAtPost(feet, aside, aside.Orthogonal());
            }
            _innerFeet[i] = feet;
            var actor = new DutyPost(feet, heading, side, watch.UnitAt(side), colours, patrol?.Stride ?? 0);
            if (colours != null && actor.Unit != null && _sprites != null)
            {
                // Posted standards switch shoulders with projected facing.
                // Capture the displayed side even while the camera turns.
                var facing = FacingAlong(view?.FieldDirection(heading) ?? heading, side > 0, false);
                _gateFlag = (i, facing.Left ? 1f : -1f);
            }
            if (view != null)
                DrawDutyPost(actor, view, null, lit || patrol?.Relief == true ? light.Lerp(new Color(1.28f, 1.10f, .91f), .4f) : light);
            else
            {
                _flatPosts[i] = actor;
                order!.Add((feet.Y, 10, CompanyLimit + i));
            }
            colours = null;
        }
        return used;
    }

    private void DrawFlatHearth(Node2D canvas, int slot)
    {
        if (_innerPosts[slot] is not { } post) return;
        var watch = _run!.DutyAt(_region);
        int side = 2 * slot - 1;
        var top = post.Hearth + Vector2.Up * 10;
        WorldContactShadow.Draw(canvas, post.Hearth, PersonScale);
        canvas.DrawRect(new Rect2(top + new Vector2(-3, 0), new Vector2(6, 10)), new Color("#463835"));
        canvas.DrawRect(new Rect2(top + new Vector2(-6, 0), new Vector2(12, 3)),
            watch.UnitAt(side) != null ? new Color("#4cbdad") : new Color("#987857"));
        if (!watch.Posted(side) || _patrols[slot] is { Relief: true }) return;
        canvas.DrawRect(new Rect2(top - new Vector2(4, 5), new Vector2(8, 5)), new Color("#ef571d"));
        canvas.DrawRect(new Rect2(top - new Vector2(2, 8), new Vector2(4, 8)), new Color("#ffd237"));
    }

    private int GatePostAt(Vector2 pointer)
    {
        if (!CanOpenTownGuide || !LocalGate || _postHall == null ||
            TownActionBounds()?.HasPoint(pointer) == true) return -1;
        if (_gateFlag is { } flag && _innerFeet[flag.Slot] is { } bearer &&
            OverCompanyFlag(pointer, bearer, flag.Side)) return flag.Slot;
        for (int i = 0; i < 2; i++)
        {
            if (_innerPosts[i] is not { } post) continue;
            if (_innerFeet[i] is { } feet && Hit(feet, 18f)) return i;
            if (Hit(post.Hearth, 16f)) return i;
        }
        return -1;

        bool Hit(Vector2 at, float height) => CameraView is { } view
            ? view.TrySpritePixel(pointer, at, new Vector2(14, height), Vector2.Up * (height / 2), out _, out _)
            : new Rect2(at - new Vector2(7, height), new Vector2(14, height)).HasPoint(ToWorld(pointer));
    }

    private bool AskGatePost(Vector2 pointer)
    {
        int slot = GatePostAt(pointer);
        if (slot < 0 || NpcAtView(pointer) is { Id: >= 0 }) return false;
        _requestedPost = slot;
        WalkToGuidedDoor(_postHall!);
        _requestedPost = -1;
        return true;
    }
}
