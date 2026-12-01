using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    public const int RumourInquiryFee = 1;
    public const int RumourInquiryHours = 2;

    public static bool IsRumourReport(MemoryKind kind) => kind is MemoryKind.RumourUnclear
        or MemoryKind.RumourCorroborated or MemoryKind.RumourFabricated or MemoryKind.RumourCorrected or MemoryKind.RumourNamed;

    public Memory? RumourReportOf(int person, int rumourId)
    {
        if (SoulOf(person) is not { } soul)
        {
            return null;
        }

        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = soul.Memories[i];
            if (IsRumourReport(memory.Kind) && memory.Value == rumourId)
            {
                return memory;
            }
        }

        return null;
    }

    public string? RumourInquiryObstacle(Character hero, Rumour rumour, RumourInquiryAction action)
    {
        if (!IsHero(hero.Id) || !Enum.IsDefined(action))
        {
            return "state";
        }

        if (rumour.Debunked || Day - rumour.Day > RumourDays)
        {
            return "rumour_closed";
        }

        if (LifeStateObstacle(hero) is { } obstacle)
        {
            return obstacle;
        }

        Army? army = ArmyById(hero.Army);
        if (army is { IsAlive: true, State: ArmyState.InBattle })
        {
            return "state";
        }

        // A marching army can still have a region node between links; that is not a stay in town.
        if (army is { IsAlive: true, State: ArmyState.Marching })
        {
            return "march";
        }

        int here = army is { IsAlive: true } ? army.Node : hero.Region;
        if (here != rumour.Region || !rumour.Knows(here))
        {
            return "rumour_origin";
        }

        if (rumour.Planter == hero.Id)
        {
            return "rumour_own";
        }

        Memory? report = RumourReportOf(hero.Id, rumour.Id);
        if (action == RumourInquiryAction.Investigate)
        {
            if (report.HasValue)
            {
                return "rumour_read";
            }

            return hero.Silver < RumourInquiryFee ? "silver" : null;
        }

        if (report is not { Kind: MemoryKind.RumourFabricated } proof || !rumour.Planted)
        {
            return "rumour_proof";
        }

        return action == RumourInquiryAction.NamePlanter && (proof.Other < 0 || proof.Other != rumour.Planter)
            ? "rumour_identity" : null;
    }

    private void ApplyRumourInquiry(RumourInquiryCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        Rumour? rumour = _rumours.FirstOrDefault(r => r.Id == command.RumourId);
        if (hero is null || rumour is null || SoulOf(hero.Id) is not { } soul
            || RumourInquiryObstacle(hero, rumour, command.Action) is not null)
        {
            return;
        }

        if (command.Action == RumourInquiryAction.Investigate)
        {
            hero.Silver -= RumourInquiryFee;
            Life(hero).BusyUntil = Tick + RumourInquiryHours * TicksPerHour;
            soul.Remember(InvestigateAtSource(hero, rumour));
            return;
        }

        rumour.Debunked = true;
        bool publicName = command.Action == RumourInquiryAction.NamePlanter;
        int named = publicName ? rumour.Planter : -1;
        soul.Remember(new Memory(Day, publicName ? MemoryKind.RumourNamed : MemoryKind.RumourCorrected, named, rumour.Region, rumour.Id));
        AddRepute(hero, rumour.Region, publicName ? 10 : 6);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.RumourCorrectedByHero, rumour.Region, -1, -1, hero.Faction,
            hero.Id, named, Amount: rumour.Id));
        if (publicName && CharacterById(named) is { IsAlive: true } planter)
        {
            planter.ChangeRelation(hero.Id, -14);
            ExposeRumourPlanter(rumour, planter, PlantedWile(rumour.Kind));
        }
    }

    private Memory InvestigateAtSource(Character hero, Rumour rumour)
    {
        if (!rumour.Planted)
        {
            return new Memory(Day, MemoryKind.RumourCorroborated, -1, rumour.Region, rumour.Id);
        }

        int concealment = CharacterById(rumour.Planter) is { } planter ? CunningOf(planter) : 30;
        int evidence = CunningOf(hero) + 14 + Math.Clamp(ReputeIn(hero.Id, rumour.Region) / 5, -10, 14);
        MemoryKind finding = evidence >= concealment ? MemoryKind.RumourFabricated : MemoryKind.RumourUnclear;
        int named = evidence >= concealment + 18 ? rumour.Planter : -1;
        return new Memory(Day, finding, named, rumour.Region, rumour.Id);
    }
}
