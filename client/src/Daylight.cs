using Godot;

namespace Hanul.Client;

/// <summary>Hour-of-day lighting for the map and the field: blue nights, warm dawns and dusks, clear days.</summary>
public static class Daylight
{
    private static readonly (float Hour, Color Tint)[] Keys =
    {
        (0f, new Color(0.40f, 0.46f, 0.72f)),
        (4f, new Color(0.40f, 0.46f, 0.72f)),
        (6f, new Color(1.00f, 0.80f, 0.68f)),
        (8f, Colors.White),
        (16f, Colors.White),
        (18f, new Color(1.00f, 0.74f, 0.58f)),
        (20f, new Color(0.52f, 0.52f, 0.76f)),
        (24f, new Color(0.40f, 0.46f, 0.72f)),
    };

    /// <summary>The modulate colour for an hour (fractions allowed, wraps at 24).</summary>
    public static Color Tint(float hour)
    {
        hour = ((hour % 24f) + 24f) % 24f;
        for (int i = 1; i < Keys.Length; i++)
        {
            if (hour <= Keys[i].Hour)
            {
                float t = (hour - Keys[i - 1].Hour) / (Keys[i].Hour - Keys[i - 1].Hour);
                return Keys[i - 1].Tint.Lerp(Keys[i].Tint, Mathf.SmoothStep(0f, 1f, t));
            }
        }

        return Keys[^1].Tint;
    }

    /// <summary>The field's light: a shade gentler than the raw curve so a night battle stays readable under the torches.</summary>
    public static Color FieldTint(float hour) => Colors.White.Lerp(Tint(hour), 0.85f);

    /// <summary>A gentler version for the campaign map, which must stay readable at night.</summary>
    public static Color MapTint(float hour) => Colors.White.Lerp(Tint(hour), 0.55f);

    /// <summary>True in the hours a torch would be lit.</summary>
    public static bool IsNight(float hour) => hour < 5.5f || hour >= 19.5f;
}
