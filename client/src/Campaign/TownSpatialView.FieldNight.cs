using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private static readonly Color FieldMoonAmbient = new("#e6e8ef");
    private Color _fieldDayAmbient;
    private float _fieldDayAmbientEnergy;
    private float _fieldNightStrength;

    internal static float FieldNightStrength(float hour)
    {
        float overnight = hour < 12f ? hour + 24f : hour;
        return Mathf.SmoothStep(20.5f, 21.5f, overnight) * (1f - Mathf.SmoothStep(27.9f, 29f, overnight));
    }

    internal static Color FieldGroundMoonlight(Color original, float strength) =>
        new(original.R + 0.115f * strength, original.G + 0.104f * strength, original.B + 0.010f * strength, original.A);

    internal static Color FieldActorMoonlight(Color original, float strength) =>
        new(original.R + 0.191f * strength, original.G + 0.166f * strength, original.B + 0.038f * strength, original.A);

    internal void SetFieldNightAmbient(float strength)
    {
        if (_fieldNightStrength == strength || _outdoorEnvironment is not { } outdoor)
        {
            return;
        }

        if (_fieldNightStrength == 0f)
        {
            _fieldDayAmbient = outdoor.AmbientLightColor;
            _fieldDayAmbientEnergy = outdoor.AmbientLightEnergy;
        }
        _fieldNightStrength = strength;
        outdoor.AmbientLightColor = _fieldDayAmbient.Lerp(FieldMoonAmbient, strength);
        outdoor.AmbientLightEnergy = _fieldDayAmbientEnergy + 0.067f * strength;
    }
}
