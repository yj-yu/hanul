using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    private const int ReliefDeliveryCost = 24;
    private const int ReliefDeliveryReward = 12;
    private const int ReliefDeliveryDays = 8;
    private const int ReliefDeliveryFood = 20;
    private const int ReliefDeliveryOrder = 2;
    private const int MinimumReliefWindow = 5;
    private const int MaximumReliefWindow = 18;

    /// <summary>A crisis that the public delivery can still relieve, from those present when the court posted it.</summary>
    public Hardship? ReliefCrisisOf(Mission mission)
    {
        ArgumentNullException.ThrowIfNull(mission);
        if (mission.Kind != MissionKind.DeliverRelief || (uint)mission.Region >= (uint)_regions.Length
            || _regions[mission.Region].Owner != mission.Faction)
        {
            return null;
        }

        return _hardships.Where(h => h.Region == mission.Region && h.Since <= mission.IssuedDay && NeedsRelief(h))
            .OrderByDescending(ReliefUrgency)
            .ThenBy(h => h.Def)
            .Select(h => (Hardship?)h)
            .FirstOrDefault();
    }

    private bool NeedsRelief(Hardship hardship) =>
        hardship.Relieved < 0 && hardship.Until > Day && !HardshipList[hardship.Def].Boon;

    private long ReliefUrgency(Hardship hardship)
    {
        var def = HardshipList[hardship.Def];
        return (long)(hardship.Until - Day) * (100 - def.Food + 100 - def.Recruits + 5L * Math.Max(0, -def.Order) + 10);
    }

    private void PostReliefDelivery(int faction)
    {
        if (_hardships.Count == 0 || RulerOf(faction) is null
            || _factions[faction].Silver < ReliefDeliveryCost + ReliefDeliveryReward
            || _missions.Any(m => m.Kind == MissionKind.DeliverRelief && m.Faction == faction && !m.Closed))
        {
            return;
        }

        Hardship? next = _hardships.Where(h => _regions[h.Region].Owner == faction && h.Until - Day > MinimumReliefWindow
                && NeedsRelief(h) && !_missions.Any(m => m.Kind == MissionKind.DeliverRelief && m.Faction == faction
                    && m.Region == h.Region && m.IssuedDay >= h.Since))
            .OrderByDescending(ReliefUrgency)
            .ThenBy(h => h.Region)
            .ThenBy(h => h.Def)
            .Select(h => (Hardship?)h)
            .FirstOrDefault();
        if (next is not { } crisis)
        {
            return;
        }

        int due = Math.Min(crisis.Until - 1, Day + MaximumReliefWindow);
        Post(new Mission(_nextMissionId++, MissionKind.DeliverRelief, faction, crisis.Region, -1, Day, due,
            ReliefDeliveryReward, rewardFame: 3, merit: 6, isPublic: true));
    }

    private bool JudgeReliefDelivery(Mission mission, Character? courier)
    {
        if (ReliefCrisisOf(mission) is not { } crisis || _factions[mission.Faction].Silver < ReliefDeliveryCost + mission.RewardSilver)
        {
            WithdrawMission(mission);
            return true;
        }

        if (courier is null || Day > mission.DueDay || !ReliefCourierAt(courier, mission.Region))
        {
            return false;
        }

        _factions[mission.Faction].Silver -= ReliefDeliveryCost;
        RegionState region = _regions[mission.Region];
        region.Food += Math.Min(ReliefDeliveryFood, Math.Max(0, FoodCap(mission.Region) - region.Food));
        RegionRealm realm = _regionRealm[mission.Region];
        realm.Order = Math.Min(MaxOrder, realm.Order + ReliefDeliveryOrder);
        RelieveHardship(_hardships.IndexOf(crisis), ReliefDeliveryDays, mission.Faction);
        CompleteMission(mission, courier);
        AddRepute(courier, mission.Region, 14);
        StartRumour(RumourKind.ReliefDelivered, courier.Id, -1, mission.Region, mission.Faction, reach: 3);
        return true;
    }

    internal Mission? FindReliefErrand(Character person, int origin)
    {
        if (person.Post != CharacterPost.Drifter || !HasOwnWill(person) || !MayTravel(person) || person.TravelTo >= 0)
        {
            return null;
        }

        int faction = _regions[origin].Owner;
        foreach (Mission mission in _missions)
        {
            if (mission.Kind == MissionKind.DeliverRelief && mission.Faction == faction && mission.State == MissionState.Open
                && Day - mission.IssuedDay >= 3 && TakeObstacle(person, mission) is null)
            {
                int hops = Hops(origin, mission.Region);
                if (hops < Unreachable && Day + 2 * hops + 1 <= mission.DueDay)
                {
                    return mission;
                }
            }
        }

        return null;
    }

    private void FinishReliefAim(Mission mission)
    {
        if (mission.Kind != MissionKind.DeliverRelief || CharacterById(mission.Assignee) is not { } person || IsHero(person.Id)
            || SoulOf(person.Id) is not { Aim: >= 0 } soul || soul.Aim >= _aimDefs.Length || soul.Target != mission.Region
            || soul.TargetFaction != mission.Faction || _aimDefs[soul.Aim] is not { Kind: AimKind.Fortune } aim)
        {
            return;
        }

        if (mission.State == MissionState.Done)
        {
            Fulfil(person, soul, aim, mission.Region);
        }
        else
        {
            soul.ClearAim();
            soul.RestUntil = Day + 2;
        }
    }

    private void ReliefDeliveryArrived(Character person, int region)
    {
        if (MissionOf(person.Id) is { Kind: MissionKind.DeliverRelief } mission && mission.Region == region
            && person.IsAlive && person.Post != CharacterPost.Prisoner && MayCarry(person, mission))
        {
            JudgeReliefDelivery(mission, person);
        }
    }

    private bool ReliefCourierAt(Character courier, int region) =>
        ArmyById(courier.Army) is { IsAlive: true } army ? army.Node == region
            : courier.TravelTo < 0 && courier.Region == region;
}
