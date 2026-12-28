using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private readonly record struct WorkBundle(Vector2 Feet, int Fold, bool Home, bool Carried, float Lift,
        bool PackedMeal = false);

    // Follow the staged leader, never the road riders, army, boat or a
    // remembered stop. A visible work parcel always owns the hip first.
    private WorkBundle? WorkBundlePose()
    {
        if (_sea || OnWay && _waySea || _march != null || _postcardFrame || Peek || OnContact || InCustody
            || _run is not { HeroMode: true, Hero: { IsAlive: true } hero } run
            || SpatialActive && !_stagedFieldActors.Contains(hero.Id)) return null;
        var world = run.World;
        var traveller = world.WayfarerOf(hero.Id);
        if (traveller is { Held: true } || world.IsAsleep(hero)) return null;

        bool home = WorkReturnActive;
        if (!OnWay || _workedNode is not { } work || world.Tick >= _workUntil)
        {
            // Buying provisions does not create a wilderness satchel.
            bool meal = traveller is not { Carried: > 0 };
            if (meal && (world.DailyOf(hero.Id) is not { Rations: > 0 } || OnWay && world.IsBusy(hero)
                || !hero.IsAdultAt(world.Day, world.DaysPerYear)
                || hero.Army >= 0 || _sortieCompany != null || world.IsOfficer(hero))) return null;
            var leader = FieldCommanderPose;
            float sway = !UiFx.Still && !GameOptions.LowGraphics && leader.Moving
                ? .65f * Mathf.Sin(leader.Walked * Mathf.Tau / 24f) : 0;
            return new(leader.Feet, 2, home, true, sway, meal);
        }

        // Use the accepted job clock, including after pausing or loading.
        if (!world.IsHalted(hero) || world.WayOfTraveller(hero) != _way) return null;
        if (world.LifeOf(hero.Id)?.BusyUntil != _workUntil || _hero.DistanceSquaredTo(work.Feet) > Reach * Reach) return null;
        var wild = world.WildOf(world.Ways[_way]);
        int hours = work.Def < 0 ? wild.Remains?.Hours ?? 0 : wild.Gathers[work.Def].Hours;
        if (hours < 1) return null;
        float fraction = 1f - (_workUntil - world.Tick) / (float)(hours * CampaignWorld.TicksPerHour);
        int fold = fraction < .38f ? 0 : fraction < .74f ? 1 : 2;

        // Leave a hand's width beside the boot. Keep the bundle on dry ground
        // even on the far bank, where the walking order reverses.
        float side = _reverseFord == home ? 1 : -1;
        // When the road runs down the screen, a load directly ahead falls
        // under the work prompt. Set it on the shoulder on that same side.
        var road = FieldScreenDirection(Vector2.Right * side);
        var shoulder = FieldScreenDirection(Vector2.Down);
        float edge = road.X * shoulder.X < 0 ? -1 : 1;
        bool steep = Mathf.Abs(road.Y) > Mathf.Abs(road.X) * .45f;
        for (int i = 0; i < 4; i++)
        {
            var offset = steep && i % 2 == 0
                ? new Vector2(side * 8, edge * 13)
                : new Vector2(side * 16, i % 2 == 0 ? -2 : -9);
            Vector2 at = _hero + (i < 2 ? offset : -offset);
            if (!CanWalkStraight(_hero, at) || !Walkable(at + Vector2.Left * 5) || !Walkable(at + Vector2.Right * 5)
                || _roadWreckFoot is { } wreck && at.DistanceSquaredTo(wreck) < 24 * 24) continue;
            return new(at, fold, home, false, 0);
        }
        return null;
    }

    private void StageWorkBundle(TownSpatialView view)
    {
        if (WorkBundlePose() is not { } bag) { view.HideWorkBundle(); return; }
        float hip = TownSpatialView.BundleHip(_fieldSpriteFacings[0].Facing?.Left ?? _faceLeft);
        float scale = FieldActorScale / PersonScale;
        if (bag.PackedMeal) view.ShowPackedMeal(bag.Feet, hip, bag.Lift, scale);
        else view.ShowWorkBundle(bag.Feet, bag.Fold, bag.Home, bag.Carried, hip, bag.Lift, scale);
    }

    private void OrderFlatWorkBundle(List<(float Y, Action Draw)> order)
    {
        if (SpatialActive || WorkBundlePose() is not { } bag) return;
        order.Add((FieldDepth(bag.Feet) + (bag.Carried ? .05f : 0f), () =>
        {
            float hip = TownSpatialView.BundleHip(_faceLeft);
            Vector2 foot = bag.Feet - _camera;
            if (bag.PackedMeal) TownSpatialView.DrawFlatPackedMeal(this, foot, hip, bag.Lift);
            else TownSpatialView.DrawFlatWorkBundle(this, foot, bag.Fold, bag.Home, bag.Carried, hip, bag.Lift);
        }));
    }
}
