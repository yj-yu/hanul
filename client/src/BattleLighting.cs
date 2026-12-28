using Godot;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;

namespace Hanul.Client;

/// <summary>The light shared by the relief ground, scenery and the air above a battle.</summary>
internal readonly record struct BattleLighting(Vector3 Direction, Color Sun, Color Sky, Color Haze, float Strength,
    float Moonlight, float Night)
{
    internal Color DistanceAir(Terrain terrain)
    {
        Color region = terrain switch
        {
            Terrain.Mountain => new Color("#8598b4"),
            Terrain.Forest => new Color("#809383"),
            Terrain.Coast => new Color("#8caeb9"),
            _ => new Color("#93a6ad"),
        };
        float density = terrain switch
        {
            Terrain.Mountain => 1.13f,
            Terrain.Forest => 1.30f,
            Terrain.Coast => 0.87f,
            _ => 1f,
        };
        return new Color(Haze.Lerp(region, Haze.A * 1.65f), Haze.A * density);
    }

    internal static BattleLighting At(float hour, BattleWeather weather)
    {
        float day = Mathf.Clamp((hour - 6f) / 12f, 0f, 1f);
        float height = Mathf.Sin(day * Mathf.Pi);
        float dusk = 1f - Mathf.SmoothStep(0.05f, 0.58f, height);
        bool night = Daylight.IsNight(hour);
        float cloud = weather switch
        {
            BattleWeather.Fog => 0.76f,
            BattleWeather.Rain => 0.66f,
            BattleWeather.Snow => 0.44f,
            _ => 0f,
        };

        Vector3 direction = night ? new Vector3(-0.46f, 0.67f, -0.58f).Normalized()
            : new Vector3(Mathf.Lerp(-0.98f, 0.98f, day), 0.36f + 0.89f * height, -0.62f).Normalized();
        Color sun = night ? new Color("#adbbf1")
            : new Color("#fff2d6").Lerp(new Color(hour < 12f ? "#ffcb8b" : "#ffc184"), dusk);
        Color sky = night ? new Color("#859fdb") : new Color("#b0c7d9");
        sun = sun.Lerp(sky, cloud * 0.70f);
        Color haze = weather switch
        {
            BattleWeather.Fog => new Color("#afc5ca"),
            BattleWeather.Rain => new Color("#8da8ba"),
            BattleWeather.Snow => new Color("#bbcedd"),
            _ when night => new Color("#466395"),
            _ => new Color("#a8c6cf").Lerp(new Color(hour < 12f ? "#d7bc92" : "#e3bc84"), dusk),
        };
        float density = weather switch
        {
            BattleWeather.Fog => 0.32f,
            BattleWeather.Rain => 0.21f,
            BattleWeather.Snow => 0.23f,
            _ when night => 0.16f,
            _ => 0.21f + dusk * 0.09f,
        };
        float strength = (night ? 0.48f : 0.81f + dusk * 0.16f) * (1f - cloud * 0.62f);
        // Clouds can hide the reflection on the water. The land still
        // follows the same twilight curve as the road outside the town.
        return new BattleLighting(direction, sun, sky, new Color(haze, density), strength, night ? 1f - cloud : 0f,
            Campaign.TownSpatialView.OutdoorNightStrength(hour));
    }
}
