using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private static readonly Color MoonAmbient = new("#c8ddfa");
    private float _nightStrength;

    // Sample the street once. A door changes the camera, not the clock or
    // the regional dyes. Keep the silhouettes legible under the moon.
    internal readonly record struct StreetLight(Color Tint, Color Paving, Color People, float Day, float Moon)
    {
        public Color Traveller => People.Lerp(Colors.White, .47f * Moon);
    }

    internal static StreetLight LightOnStreet(float hour, Color grade)
    {
        Color sky = Daylight.Tint(hour);
        Color tint = sky * grade;
        float moon = OutdoorNightStrength(hour);
        Color ink = tint.Lerp(tint * new Color(.86f, .88f, 1f), moon);
        // The warm channel of the common day curve runs from .4 at night
        // to 1 at first light. Don't infer dawn from a region's palette.
        float day = Mathf.Clamp((sky.R - .4f) / .6f, 0f, 1f);
        return new(tint, OutdoorGroundMoonlight(tint, moon), OutdoorActorMoonlight(ink, moon), day, moon);
    }

    internal static float OutdoorNightStrength(float hour)
    {
        float overnight = hour < 12f ? hour + 24f : hour;
        return Mathf.SmoothStep(19.25f, 20.75f, overnight) * (1f - Mathf.SmoothStep(27.9f, 29.25f, overnight));
    }

    internal static Color OutdoorGroundMoonlight(Color original, float strength) =>
        new(original.R + 0.068f * strength, original.G + 0.116f * strength, original.B + 0.062f * strength, original.A);

    internal static Color OutdoorActorMoonlight(Color original, float strength) =>
        new(original.R + 0.276f * strength, original.G + 0.232f * strength, original.B + 0.092f * strength, original.A);

    internal void SetOutdoorNightAmbient(float strength)
    {
        if (_nightStrength == strength || _outdoorEnvironment is null)
        {
            return;
        }

        _lastLightHour = -1f;
        _nightStrength = strength;
        _bankDyes?.SetShaderParameter("moon", strength);
        // Field and town share the same canvas pass. Apply the night palette here
        // even on a road without market lights, before the HUD is composited.
        ((ShaderMaterial)Material).SetShaderParameter("moonlight", strength);
    }
}
