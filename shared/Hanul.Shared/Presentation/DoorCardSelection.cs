namespace Hanul.Shared.Presentation;

/// <summary>Identifies just the rows whose selection marker needs repainting.</summary>
public static class DoorCardSelection
{
    public static (int Previous, int Current)? Change(int current, int requested, int count)
    {
        if (requested < 0 || requested >= count || requested == current)
        {
            return null;
        }

        return (current >= 0 && current < count ? current : -1, requested);
    }
}
