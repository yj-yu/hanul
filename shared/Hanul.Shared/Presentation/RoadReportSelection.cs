namespace Hanul.Shared.Presentation;

/// <summary>Keep a road comparison attached to the traveller and destination named by its button.</summary>
public static class RoadReportSelection
{
    public static bool CanCompare(int offeredHero, int currentHero, int offeredDestination, int currentDestination) =>
        offeredHero >= 0 && offeredHero == currentHero
        && offeredDestination >= 0 && offeredDestination == currentDestination;
}
