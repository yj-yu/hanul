namespace Hanul.Shared.Presentation;

/// <summary>Local presentation contexts in which a pilgrim's account may be recommended or heard from Next Up.</summary>
public static class NextUpPilgrimAccount
{
    public static bool CanHear(bool walkingField, bool innOpen) => !walkingField && !innOpen;
}
