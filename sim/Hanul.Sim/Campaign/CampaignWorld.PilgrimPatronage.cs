using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    public const int PilgrimSupportSilver = 12;
    public const int PilgrimSupportHours = 2;


    private bool PublicPilgrimageFaith(int faith) =>
        (uint)faith < (uint)_faithDefs.Length && !_faithDefs[faith].Secret && _faithDefs[faith].Pilgrimage != PilgrimageRule.Forbidden;

    /// <summary>The declared holy destination of a free traveller currently on pilgrimage, or -1.</summary>
    public int PilgrimDestination(Character pilgrim)
    {
        ArgumentNullException.ThrowIfNull(pilgrim);
        int faith = FaithOf(pilgrim);
        if (!HasOwnWill(pilgrim) || pilgrim.Post != CharacterPost.Drifter || !PublicPilgrimageFaith(faith)
            || SoulOf(pilgrim.Id) is not { } soul || AimOf(pilgrim) is not { Kind: AimKind.Pilgrimage, PreferHolySites: true }
            || !HolySitesOf(faith).Contains(soul.Target))
        {
            return -1;
        }

        return soul.Target;
    }

    public string? SupportPilgrimObstacle(Character hero, Character pilgrim)
    {
        ArgumentNullException.ThrowIfNull(hero);
        int destination = PilgrimDestination(pilgrim);
        if (!IsHero(hero.Id) || hero.Id == pilgrim.Id || destination < 0 || ArmyById(hero.Army) is { State: ArmyState.InBattle })
        {
            return "state";
        }

        if (LifeStateObstacle(hero) is { } obstacle)
        {
            return obstacle;
        }

        int here = LocationOf(hero);
        // A prisoner cannot meet a patron in the street or set out on a pilgrimage until released.
        if (IsJailed(pilgrim) || pilgrim.TravelTo >= 0 || LocationOf(pilgrim) != here || destination == here)
        {
            return "there";
        }

        Soul soul = SoulOf(pilgrim.Id)!;
        if (soul.TargetPerson >= 0)
        {
            return "pilgrim_sponsored";
        }

        if (OpinionOf(pilgrim, hero) < -25)
        {
            return "pilgrim_refused";
        }

        return hero.Silver < PilgrimSupportSilver ? "silver" : null;
    }

    private void SupportPilgrim(SupportPilgrimCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        Character? pilgrim = CharacterById(command.Pilgrim);
        if (hero is null || pilgrim is null || SupportPilgrimObstacle(hero, pilgrim) is not null)
        {
            return;
        }

        Soul soul = SoulOf(pilgrim.Id)!;
        int here = LocationOf(hero);
        // An active pilgrimage already has a persistent target-person slot; a busy memory cannot erase its sponsor.
        soul.TargetPerson = hero.Id;
        hero.Silver -= PilgrimSupportSilver;
        pilgrim.Silver += PilgrimSupportSilver;
        Life(hero).BusyUntil = Tick + PilgrimSupportHours * TicksPerHour;
        pilgrim.ChangeRelation(hero.Id, 9);
        soul.Remember(new Memory(Day, MemoryKind.PilgrimHelpReceived, hero.Id, here, soul.Target));
        SoulOf(hero.Id)?.Remember(new Memory(Day, MemoryKind.PilgrimHelpGiven, pilgrim.Id, here, soul.Target));
        See(ExplorerFor(hero), soul.Target, RegionKnowledge.Known);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.PilgrimSponsored, here, -1, -1, -1, hero.Id, pilgrim.Id, Value: soul.Target));
    }

    private void RememberPilgrimSupport(Character pilgrim, Soul soul, int here)
    {
        if (soul.TargetPerson < 0 || PilgrimDestination(pilgrim) != here
            || CharacterById(soul.TargetPerson) is not { IsAlive: true } sponsor || !IsHero(sponsor.Id))
        {
            return;
        }

        pilgrim.ChangeRelation(sponsor.Id, 4);
        int faithDistance = HostilityOf(FaithOf(pilgrim), FaithOf(sponsor));
        int requiredTrust = 8 + faithDistance * 5 - Math.Max(0, soul.FacetOf(Facet.Honor)) / 10;
        int faction = _regions[here].Owner;
        int seat = ValidFaction(faction) ? CapitalOf(faction) : -1;
        bool referral = OpinionOf(pilgrim, sponsor) >= requiredTrust && seat >= 0
            && RulerOf(faction) is { IsAlive: true } ruler && ruler.Id != sponsor.Id
            && (ServiceOf(sponsor) < 0 || !AtWar(ServiceOf(sponsor), faction))
            && AimOf(pilgrim)?.PatronReferral is { } referralQuest
            && _content.TryGetQuest(referralQuest, out QuestDef? letter) && letter is not null
            && PostPilgrimLetter(letter, sponsor, pilgrim, faction, seat);
        soul.Remember(new Memory(Day, referral ? MemoryKind.PilgrimLetterSent : MemoryKind.PilgrimThanked, sponsor.Id, here, faction));
        SoulOf(sponsor.Id)?.Remember(new Memory(Day, referral ? MemoryKind.PilgrimLetterReceived : MemoryKind.PilgrimThanksReceived, pilgrim.Id, here, faction));
        _events.Add(new CampaignEvent(Tick, referral ? CampaignEventKind.PilgrimReferred : CampaignEventKind.PilgrimThanked,
            here, -1, -1, faction, sponsor.Id, pilgrim.Id, Value: seat));
    }

    private bool PostPilgrimLetter(QuestDef def, Character sponsor, Character pilgrim, int faction, int seat)
    {
        if (_missions.Any(m => m.Quest == def.Id && m.OfferedTo == sponsor.Id && m.Faction == faction && !m.Closed))
        {
            return false;
        }

        Post(def, faction, seat, pilgrim.Id, sponsor.Id);
        See(ExplorerFor(sponsor), seat, RegionKnowledge.Known);
        return true;
    }

    /// <summary>Letters issued to this patron, independent of whether they heard the pilgrim's account.</summary>
    public IEnumerable<Mission> PilgrimReferralsOf(Character hero) =>
        IsHero(hero.Id) && hero.IsAlive
            ? _missions.Where(mission => mission.OfferedTo == hero.Id && IsPilgrimReferral(mission))
                .OrderBy(mission => mission.Closed).ThenByDescending(mission => mission.State == MissionState.Taken)
                .ThenBy(mission => mission.Closed ? -mission.ClosedDay : mission.DueDay).ThenBy(mission => mission.Id)
            : Enumerable.Empty<Mission>();

    private bool IsPilgrimReferral(Mission mission) =>
        mission.Quest is { } quest && _aimDefs.Any(aim => aim.PatronReferral == quest);

    private bool ReferralCourtStillOpen(Mission mission) =>
        (uint)mission.Region < (uint)_regions.Length && _regions[mission.Region].Owner == mission.Faction
        && CapitalOf(mission.Faction) == mission.Region && RulerOf(mission.Faction) is { IsAlive: true };
}

public sealed record SupportPilgrimCommand : SimCommand
{
    public required int Pilgrim { get; init; }
}
