namespace Hanul.Shared.Presentation;

/// <summary>Local presentation contexts in which a travel conversation may be recommended or started from Next Up.</summary>
public static class NextUpLocalConversation
{
    public static bool CanInteract(bool walkingField, bool innOpen) => !walkingField && !innOpen;
}
