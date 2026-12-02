using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private (CampaignWorld World, int Way, int Tick, Vector2 Feet)? _mealFire;
    private (CampaignWorld World, int Way, int Wake, Vector2? Feet)? _sleepFire;

    // Keep the small fire beside the people who actually stopped here, off the road and clear of water.
    private void LightMealFire(int tick)
    {
        _mealFire = _run is { } run && FindTrailFireFeet() is { } feet ? (run.World, _way, tick, feet) : null;
    }

    private void SyncRoadCampFire(int? restUntil)
    {
        if (_run is not { } run || restUntil is not int wake)
        {
            _sleepFire = null;
            return;
        }
        if (_sleepFire is not { } fire || !ReferenceEquals(fire.World, run.World) || fire.Way != _way || fire.Wake != wake)
        {
            _sleepFire = (run.World, _way, wake, FindTrailFireFeet());
        }
    }

    private Vector2? FindTrailFireFeet()
    {
        if (_waySea)
        {
            return null;
        }
        Vector2 forward = _fieldHeading.LengthSquared() > 0.01f ? _fieldHeading.Normalized() : Vector2.Right;
        Vector2 side = forward.Orthogonal();
        ReadOnlySpan<Vector2> offsets = stackalloc Vector2[]
        {
            side * 22f + forward * 8f,
            side * -22f + forward * 8f,
            side * 29f - forward * 9f,
            side * -29f - forward * 9f,
        };

        foreach (Vector2 offset in offsets)
        {
            Vector2 feet = _hero + offset;
            if (!NearRoad(feet, 10f) && IsDryGround(feet) && IsDryGround(feet + side * 4f) && IsDryGround(feet - side * 4f))
            {
                return feet;
            }
        }
        return null;

        bool IsDryGround(Vector2 at) => Walkable(at) && !IsWater(at) && !InMud(at);
    }

    private Vector2? TrailFireAt(CampaignWorld world) =>
        _sleepFire is { Feet: { } feet } camp && ReferenceEquals(camp.World, world) && camp.Way == _way
        && world.Tick < camp.Wake && InView(feet, 46f) ? feet : MealFireAt(world);

    private Vector2? MealFireAt(CampaignWorld world) =>
        _mealFire is { } fire && ReferenceEquals(fire.World, world) && _way >= 0 && _way == fire.Way
        && world.Tick >= fire.Tick && world.Tick < fire.Tick + CampaignWorld.TicksPerHour * CampaignWorld.TrailMealHours
        && _run?.Hero is { } hero && world.IsHalted(hero) && world.IsBusy(hero) && InView(fire.Feet, 46f)
            ? fire.Feet
            : null;

    private void DrawFlatMealFire(Vector2 at)
    {
        float flicker = 0.92f + 0.08f * Mathf.Sin(_time * 13f);
        WorldLight.Draw(this, at + new Vector2(0f, -3f), 20f * flicker, new Color(1f, 0.6f, 0.3f, 0.35f));
        DrawSitePiece("campfire", at, Colors.White);
    }
}
