using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    /// <summary>The one active delivery a retiring hero can hand to an eligible successor in the same town.</summary>
    public (int MissionId, int SuccessorId)? ReliefHandoffOf(Character elder)
    {
        ArgumentNullException.ThrowIfNull(elder);
        if (!IsHero(elder.Id) || RetireObstacle(elder) is not null || LifeStateObstacle(elder) is not null
            || MissionOf(elder.Id) is not { Kind: MissionKind.DeliverRelief, Public: true, OfferedTo: < 0 } mission
            || Day > mission.DueDay || ReliefCrisisOf(mission) is null
            || (OathOf(elder.Id) is { } oath && oath.Target == mission.Id
                && _content.TryGetOath(oath.Oath, out OathDef? vow) && vow is { Kind: OathKind.ReliefDelivery }))
        {
            return null;
        }

        int here = LocationOf(elder);
        if (!HasTown(here) || here == mission.Region || CharacterById(HeirOf(elder)) is not { } successor
            || successor.Region != here || LocationOf(successor) != here || successor.Army >= 0 || LifeStateObstacle(successor) is not null
            || MissionOf(successor.Id) is not null)
        {
            return null;
        }

        bool canCarry = successor.Post == CharacterPost.Companion && successor.Follows == elder.Id
            || successor.Follows < 0 && MayCarry(successor, mission)
                && (successor is { Post: CharacterPost.Drifter, Faction: < 0 } or { Post: CharacterPost.Courtier, Governs: < 0 });
        return canCarry ? (mission.Id, successor.Id) : null;
    }
}
