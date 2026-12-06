namespace Hanul.Shared.Presentation;

/// <summary>Do not apply a journal wait button after its traveller or active wait has changed.</summary>
public static class EscortWaitSelection
{
    public static bool CanApply(int offeredHero, int currentHero, int? offeredWait, int? currentWait) =>
        offeredHero >= 0 && offeredHero == currentHero && offeredWait == currentWait;
}
