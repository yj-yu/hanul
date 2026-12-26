using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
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
            view?.HideWorkBundle();
            return;
        }

        float lift = _moving && !UiFx.Still && !GameOptions.LowGraphics
            ? .65f * Mathf.Sin(_walked * Mathf.Tau / 24f) : 0f;
        if (view != null)
            view.ShowWorkBundle(_hero, 2, false, true, left, lift, view.RoomView ? RoomPersonScale / PersonScale : 1f);
        else if (flat != null)
            TownSpatialView.DrawFlatWorkBundle(flat, _hero, 2, false, true, left, lift);
    }
}
