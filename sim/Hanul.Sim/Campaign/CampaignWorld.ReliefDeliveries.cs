using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    private const int MinimumReliefWindow = 5;
    private static readonly ContentId EmptyBowlVow = ContentId.Parse("core:oath/vow_of_the_empty_bowl");

    /// <summary>A crisis that the public delivery can still relieve, from those present when the court posted it.</summary>
    public Hardship? ReliefCrisisOf(Mission mission)
    {
        ArgumentNullException.ThrowIfNull(mission);
        if (mission.Kind != MissionKind.DeliverRelief || (uint)mission.Region >= (uint)_regions.Length
            || _regions[mission.Region].Owner != mission.Faction)
        {
            return null;
        }

        return _hardships.Where(h => h.Region == mission.Region && h.Since <= mission.IssuedDay && NeedsRelief(h)
                && (mission.ReliefCrisis is null || HardshipList[h.Def].Id == mission.ReliefCrisis))
            .OrderByDescending(ReliefUrgency)
            .ThenBy(h => h.Def)
            .Select(h => (Hardship?)h)
            .FirstOrDefault();
    }

    /// <summary>The relief delivery's authored crisis, even after its effects have ended.</summary>
    public HardshipDef? ReliefDefinitionOf(Mission mission) =>
        mission.ReliefCrisis is { } id && _content.TryGetHardship(id, out HardshipDef? posted) ? posted
            : ReliefCrisisOf(mission) is { } crisis ? HardshipList[crisis.Def] : null;

    private ReliefDeliveryProfile DeliveryProfile(int def) => HardshipList[def].Delivery ?? ReliefDeliveryProfile.Default;

    private bool NeedsRelief(Hardship hardship) =>
        hardship.Relieved < 0 && hardship.Until > Day && !HardshipList[hardship.Def].Boon && DeliveryProfile(hardship.Def).Available;

    private bool CanFundRelief(int faction, ReliefDeliveryProfile profile, int reward) =>
        _factions[faction].Silver >= profile.SupplySilver + reward;

    private long ReliefUrgency(Hardship hardship)
    {
        var def = HardshipList[hardship.Def];
        return (long)(hardship.Until - Day) * (100 - def.Food + 100 - def.Recruits + 5L * Math.Max(0, -def.Order) + 10);
    }

    private void PostReliefDelivery(int faction)
    {
        if (_hardships.Count == 0 || RulerOf(faction) is null

            || _missions.Any(m => m.Kind == MissionKind.DeliverRelief && m.Faction == faction && !m.Closed))
        {
            return;
        }

        Hardship? next = _hardships.Where(h => _regions[h.Region].Owner == faction && h.Until - Day > MinimumReliefWindow
                && NeedsRelief(h) && CanFundRelief(faction, DeliveryProfile(h.Def), DeliveryProfile(h.Def).RewardSilver)
                && !_missions.Any(m => m.Kind == MissionKind.DeliverRelief && m.Faction == faction && m.Region == h.Region
                    && m.IssuedDay >= h.Since && (m.ReliefCrisis is null || m.ReliefCrisis == HardshipList[h.Def].Id)))
            .OrderByDescending(ReliefUrgency)
            .ThenBy(h => h.Region)
            .ThenBy(h => h.Def)
            .Select(h => (Hardship?)h)
            .FirstOrDefault();
        if (next is not { } crisis)
        {
            return;
        }

        PostReliefFor(faction, crisis);
    }

    private void PostReliefFor(int faction, Hardship crisis, int offeredTo = -1)
    {
        ReliefDeliveryProfile profile = DeliveryProfile(crisis.Def);
        int due = Math.Min(crisis.Until - 1, Day + profile.WindowDays);
        Post(new Mission(_nextMissionId++, MissionKind.DeliverRelief, faction, crisis.Region, -1, Day, due,
            profile.RewardSilver, rewardFame: 3, merit: 6, isPublic: true, offeredTo: offeredTo, reliefCrisis: HardshipList[crisis.Def].Id));
    }

    private Hardship? StoryReliefCrisis(SagaEntry entry, ContentId id) => _hardships
        .Where(crisis => crisis.Region == entry.Region && crisis.Until - Day > 1 && NeedsRelief(crisis)
            && HardshipList[crisis.Def].Id == id)
        .Select(crisis => (Hardship?)crisis)
        .FirstOrDefault();

    private Mission? OpenStoryRelief(SagaEntry entry, ContentId id) => _missions.FirstOrDefault(item =>
        item.Kind == MissionKind.DeliverRelief && item.Faction == entry.Court && item.Region == entry.Region
        && item.ReliefCrisis == id && !item.Closed && Day <= item.DueDay);

    private string? StoryReliefObstacle(SagaEntry entry, ContentId id)
    {
        if (!ValidFaction(entry.Court) || (uint)entry.Region >= (uint)_regions.Length
            || _regions[entry.Region].Owner != entry.Court || RulerOf(entry.Court) is null)
        {
            return "held";
        }

        if (StoryReliefCrisis(entry, id) is not { } crisis)
        {
            return "reliefClosed";
        }

        if (OpenStoryRelief(entry, id) is { } open
            && ((open.OfferedTo >= 0 && open.OfferedTo != entry.Hero) || (open.Assignee >= 0 && open.Assignee != entry.Hero)))
        {
            return "reliefTaken";
        }

        ReliefDeliveryProfile profile = DeliveryProfile(crisis.Def);
        return CanFundRelief(entry.Court, profile, profile.RewardSilver) ? null : "silver";
    }

    private bool JudgeReliefDelivery(Mission mission, Character? courier)
    {
        if (ReliefCrisisOf(mission) is not { } crisis || !CanFundRelief(mission.Faction, DeliveryProfile(crisis.Def), mission.RewardSilver))
        {
            WithdrawMission(mission);
            return true;
        }

        if (courier is null || Day > mission.DueDay || !ReliefCourierAt(courier, mission.Region))
        {
            return false;
        }

        ReliefDeliveryProfile profile = DeliveryProfile(crisis.Def);
        OathDef? vow = ReliefVowFor(courier, mission);
        _factions[mission.Faction].Silver -= profile.SupplySilver + (vow is null ? 0 : mission.RewardSilver);
        RegionState region = _regions[mission.Region];
        int food = profile.Food + (vow?.ReliefGiftFood ?? 0);
        region.Food += Math.Min(food, Math.Max(0, FoodCap(mission.Region) - region.Food));
        RegionRealm realm = _regionRealm[mission.Region];
        realm.Order = Math.Min(MaxOrder, realm.Order + profile.Order);
        if (RelieveHardship(_hardships.IndexOf(crisis), profile.ShortenDays, mission.Faction))
        {
            WitnessChildhood(courier, mission.Region, ChildhoodExample.Relief);
        }

        CompleteMission(mission, courier, forgoReward: vow is not null);
        AddRepute(courier, mission.Region, 14);
        if (StartRumour(RumourKind.ReliefDelivered, courier.Id, -1, mission.Region, mission.Faction, reach: 3) is { } news)
        {
            news.NoteReliefCargo(crisis.Def);
        }
        if (IsHero(courier.Id))
        {
            RecordPublicRelief(courier, mission.Region, HardshipList[crisis.Def].Id);
        }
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

    private void ConsiderReliefVow(Character courier, Mission mission)
    {
        if (mission.Kind != MissionKind.DeliverRelief || IsHero(courier.Id)
            || !_content.TryGetOath(EmptyBowlVow, out OathDef? vow) || vow is not { Kind: OathKind.ReliefDelivery }
            || OathObstacle(courier, vow) is not null)
        {
            return;
        }

        int hops = Hops(courier.Region, mission.Region);
        int travelReserve = Math.Max(12, InnPrice(courier.Region) * (2 + hops));
        if (courier.Silver < travelReserve)
        {
            return;
        }

        AiPersonality nature = PersonalityOf(courier);
        int sacrifice = (int)(mission.RewardSilver * 24L / Math.Max(mission.RewardSilver, courier.Silver));
        int conviction = nature.Compassion + nature.Zeal / 2 + nature.Honor / 3 - nature.Greed;
        if (conviction >= 45 + sacrifice)
        {
            Swear(courier, vow);
        }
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
