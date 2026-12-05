using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private (CampaignWorld World, int Way, int Tick, Vector2 Feet)? _mealFire;
    private (CampaignWorld World, int Way, int Wake, Vector2? Fire, Vector2? Bedding)? _sleepCamp;
    private const string BeddingSpritePath = "res://assets/town/outdoors/trail-bedding.png";
    private Texture2D? _beddingSprite;
    private bool _beddingSpriteLoaded;

    // Keep the small fire beside the people who actually stopped here, off the road and clear of water.
    private void LightMealFire(int tick)
    {
        _mealFire = _run is { } run && FindTrailFireFeet() is { } feet ? (run.World, _way, tick, feet) : null;
    }

    private void SyncRoadCampFire(int? restUntil)
    {
        if (_run is not { } run || restUntil is not int wake)
        {
            _sleepCamp = null;
            return;
        }
        if (_sleepCamp is not { } camp || !ReferenceEquals(camp.World, run.World) || camp.Way != _way || camp.Wake != wake)
        {
            Vector2? fire = FindTrailFireFeet();
            _sleepCamp = (run.World, _way, wake, fire, fire is { } at ? FindBeddingFeet(at) : null);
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
            if (!NearRoad(feet, 10f) && DryCampGround(feet) && DryCampGround(feet + side * 4f) && DryCampGround(feet - side * 4f))
            {
                return feet;
            }
        }
        return null;
    }

    private Vector2? FindBeddingFeet(Vector2 fire)
    {
        Vector2 away = (fire - _hero).Normalized();
        Vector2 flank = away.Orthogonal();
        ReadOnlySpan<Vector2> candidates = stackalloc Vector2[]
        {
            flank * 14f,
            -flank * 14f,
            away * 9f + flank * 12f,
            away * 9f - flank * 12f,
            away * 17f,
        };
        ReadOnlySpan<Vector2> corners = stackalloc Vector2[]
        {
            new(-9f, -4.5f), new(9f, -4.5f), new(-9f, 4.5f), new(9f, 4.5f),
        };
        foreach (Vector2 offset in candidates)
        {
            Vector2 at = fire + offset;
            if (NearRoad(at, 17f) || !DryCampGround(at))
            {
                continue;
            }
            bool fits = true;
            foreach (Vector2 corner in corners)
            {
                if (!DryCampGround(at + corner) || NearRoad(at + corner, 8f))
                {
                    fits = false;
                    break;
                }
            }
            if (fits)
            {
                return at;
            }
        }
        return null;
    }

    private bool DryCampGround(Vector2 at) => Walkable(at) && !IsWater(at) && !InMud(at);

    private Vector2? TrailFireAt(CampaignWorld world) =>
        _sleepCamp is { Fire: { } feet } camp && ReferenceEquals(camp.World, world) && camp.Way == _way
        && world.Tick < camp.Wake && InView(feet, 46f) ? feet : MealFireAt(world);

    private Vector2? RoadBeddingAt(CampaignWorld world) =>
        _sleepCamp is { Bedding: { } feet } camp && ReferenceEquals(camp.World, world) && camp.Way == _way
        && world.Tick < camp.Wake && InView(feet, 32f) ? feet : null;

    private void DrawFlatRoadBedding(Vector2 coordinate)
    {
        if (!_beddingSpriteLoaded)
        {
            _beddingSpriteLoaded = true;
            using var image = new Image();
            if (image.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(BeddingSpritePath)) == Error.Ok)
            {
                _beddingSprite = ImageTexture.CreateFromImage(image);
            }
        }
        if (_beddingSprite is { } bedding)
        {
            DrawTextureRect(bedding, new Rect2(coordinate - new Vector2(15.5f, 14f), new Vector2(31f, 22.4f)), false);
        }
    }

    private Vector2? MealFireAt(CampaignWorld world) =>
        _mealFire is { } fire && ReferenceEquals(fire.World, world) && _way >= 0 && _way == fire.Way
        && world.Tick >= fire.Tick && world.Tick < fire.Tick + CampaignWorld.TicksPerHour * CampaignWorld.TrailMealHours
        && _run?.Hero is { } hero && world.IsHalted(hero) && world.IsBusy(hero) && InView(fire.Feet, 46f)
            ? fire.Feet
            : null;

    private void DrawFlatMealFire(Vector2 at) => DrawSitePiece("campfire", at, Colors.White);

    private void DrawFlatMealFireGlow(Vector2 at)
    {
        float flicker = GameOptions.LowGraphics || Ui.UiFx.Still ? 0.92f : 0.92f + 0.08f * Mathf.Sin(_time * 13f);
        WorldLight.Draw(this, at + new Vector2(0f, -3f), 20f * flicker, new Color(1f, 0.6f, 0.3f, 0.35f));
    }
}
