namespace Hanul.Shared.Presentation;

/// <summary>Scopes personal and realm faith notices without treating unaffiliated people as one faction.</summary>
public static class FaithChroniclePolicy
{
    public static bool IsOwnFaction(int eventFaction, int viewFaction) =>
        viewFaction >= 0 && eventFaction == viewFaction;

    public static bool IsOwnEvent(int eventFaction, int eventPerson, int viewFaction, int heroId) =>
        IsOwnFaction(eventFaction, viewFaction) || (heroId >= 0 && eventPerson == heroId);
}
