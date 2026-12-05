namespace Hanul.Shared.Presentation;

/// <summary>Finds a caravan's facing from unrounded projected road samples, not its snapped draw position.</summary>
public static class CaravanFacing
{
    public static (float Earlier, float Later) SampleWindow(float progress)
    {
        // At either end use a one-sided sample instead of collapsing the heading to zero.
        return (Math.Clamp(progress - 0.01f, 0f, 1f), Math.Clamp(progress + 0.01f, 0f, 1f));
    }

    public static bool FacesLeft(float earlierScreenX, float laterScreenX, bool back)
    {
        return back ? earlierScreenX < laterScreenX : laterScreenX < earlierScreenX;
    }
}
