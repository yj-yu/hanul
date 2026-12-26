using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private List<Vector2I>? _satchelRoute;
    private float _satchelHip, _satchelTime;

    // Use the live satchel, even after loading or selling the last item.
    // The guide's market pack and the porter's sacks belong to other people.
    private void StageTownSatchel(TownSpatialView? view, Node2D? flat, bool left)
    {
        if (_run is not { HeroMode: true, Hero: { IsAlive: true, Army: < 0 } hero } run || Building
            || run.World.WayfarerOf(hero.Id) is not { Held: false, Carried: > 0 }
            || !hero.IsAdultAt(run.World.Day, run.World.DaysPerYear) || run.World.IsAsleep(hero) || run.HeroInCustody
            || (Inside
                ? _soloLoad is { Progress: < 1f } || _roomPartner is { Together: > 0f, Leaving: false }
                    || !UiFx.Still && _parcelUntil > _time
                : _parcelTime > 0f && AtFoodStall))
        {
            _satchelRoute = null;
            view?.HideWorkBundle();
            return;
        }

        // A short dogleg can reverse the projected facing twice. Carry the
        // pack across the back instead of swapping hips in one picture.
        var route = !Inside && !UiFx.Still && _errandWalk is { Following: true } walk ? walk.Route : null;
        float hip = TownSpatialView.BundleHip(left);
        if (route != null && route == _satchelRoute)
            hip = Mathf.MoveToward(_satchelHip, hip, Math.Min(3f, (_time - _satchelTime) * 30f));
        _satchelRoute = route;
        _satchelHip = hip;
        _satchelTime = _time;

        float lift = _moving && !UiFx.Still && !GameOptions.LowGraphics
            ? .65f * Mathf.Sin(_walked * Mathf.Tau / 24f) : 0f;
        if (view != null)
            view.ShowWorkBundle(_hero, 2, false, true, hip, lift, view.RoomView ? RoomPersonScale / PersonScale : 1f);
        else if (flat != null)
            TownSpatialView.DrawFlatWorkBundle(flat, _hero, 2, false, true, hip, lift);
    }
}
