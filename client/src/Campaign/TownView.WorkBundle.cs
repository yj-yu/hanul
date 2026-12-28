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
        _framedHip = null;
        if (_run is not { HeroMode: true, Hero: { IsAlive: true, Army: < 0 } hero } run || Building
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

        // A work pack takes precedence. When there is no other luggage,
        // the red knot means there is still food for the next road.
        var traveller = run.World.WayfarerOf(hero.Id);
        bool meal = traveller is not { Carried: > 0 };
        if (traveller is { Held: true } || meal && (run.World.DailyOf(hero.Id) is not { Rations: > 0 }
            || Inside && _served == InnOrder.Pack && _time - _servedAt < 3f && AtInnKeeper))
        {
            _satchelRoute = null;
            view?.HideWorkBundle();
            return;
        }

        // A short dogleg can reverse the projected facing twice. Carry the
        // pack across the back instead of swapping hips in one picture.
        var route = !Inside && !UiFx.Still && _errandWalk is { Following: true } walk ? walk.Route : null;
        float hip = TownSpatialView.BundleHip(left);
        if (view != null && _thresholdPose is { Hip: float from } turn)
            hip = Mathf.Lerp(from, hip, Mathf.SmoothStep(0f, DoorTurnTime, turn.Age));
        else if (route != null && route == _satchelRoute)
            hip = Mathf.MoveToward(_satchelHip, hip, Math.Min(3f, (_time - _satchelTime) * 30f));
        _satchelRoute = route;
        _satchelHip = hip;
        _satchelTime = _time;

        float lift = (view != null ? _framedWalking : _moving) && !UiFx.Still && !GameOptions.LowGraphics
            ? .65f * Mathf.Sin(_walked * Mathf.Tau / 24f) : 0f;
        if (view != null)
        {
            _framedHip = hip;
            float size = view.RoomView ? RoomPersonScale / PersonScale : 1f;
            if (meal) view.ShowPackedMeal(_hero, hip, lift, size);
            else view.ShowWorkBundle(_hero, 2, false, true, hip, lift, size);
        }
        else if (meal && flat != null)
            TownSpatialView.DrawFlatPackedMeal(flat, _hero, hip, lift);
        else if (flat != null)
            TownSpatialView.DrawFlatWorkBundle(flat, _hero, 2, false, true, hip, lift);
    }
}
