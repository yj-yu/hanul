using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private static readonly Color MoonAmbient = new("#c8ddfa");
    private Color _dayAmbient;
    private float _dayAmbientEnergy;
    private float _nightStrength;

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
        if (_nightStrength == strength || _outdoorEnvironment is not { } outdoor)
        {
            return;
        }

        if (_nightStrength == 0f)
        {
            _dayAmbient = outdoor.AmbientLightColor;
            _dayAmbientEnergy = outdoor.AmbientLightEnergy;
        }
        _nightStrength = strength;
        // Field and town share the same canvas pass. Apply the night palette here
        // even on a road without market lights, before the HUD is composited.
        ((ShaderMaterial)Material).SetShaderParameter("moonlight", strength);
        outdoor.AmbientLightColor = _dayAmbient.Lerp(MoonAmbient, strength);
        outdoor.AmbientLightEnergy = _dayAmbientEnergy + 0.105f * strength;
    }
}
