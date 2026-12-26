namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    /// <summary>Troops currently within land encounter range, before choosing sides.
    /// The caller checks visibility. Movement and orders may still change the next tick.</summary>
    public bool InGateContact(Army guard, Army other) =>
        guard != other && guard.Node >= 0 && !guard.AtSea && !other.AtSea
        && CanFight(guard) && CanFight(other) && MeetingRegion(guard, other) == guard.Node;
}
