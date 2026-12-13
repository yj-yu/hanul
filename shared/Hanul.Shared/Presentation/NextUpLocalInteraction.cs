namespace Hanul.Shared.Presentation;

/// <summary>Local presentation contexts in which a local interaction may be recommended or started from Next Up.</summary>
public static class NextUpLocalInteraction
{
    public static bool CanInteract(bool walkingField, bool innOpen) => !walkingField && !innOpen;
}
