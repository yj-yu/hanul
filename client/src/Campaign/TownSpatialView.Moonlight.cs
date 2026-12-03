using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private static readonly Color MoonAmbient = new("#e6e8ef");
    private Color _dayAmbient;
    private float _dayAmbientEnergy;
    private float _nightStrength;

    internal static float OutdoorNightStrength(float hour)
    {
        float overnight = hour < 12f ? hour + 24f : hour;
        return Mathf.SmoothStep(20.5f, 21.5f, overnight) * (1f - Mathf.SmoothStep(27.9f, 29f, overnight));
    }

    internal static Color OutdoorGroundMoonlight(Color original, float strength) =>
        new(original.R + 0.115f * strength, original.G + 0.104f * strength, original.B + 0.010f * strength, original.A);

    internal static Color OutdoorActorMoonlight(Color original, float strength) =>
        new(original.R + 0.191f * strength, original.G + 0.166f * strength, original.B + 0.038f * strength, original.A);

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
        outdoor.AmbientLightColor = _dayAmbient.Lerp(MoonAmbient, strength);
        outdoor.AmbientLightEnergy = _dayAmbientEnergy + 0.067f * strength;
    }
}
