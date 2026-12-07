using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    public const int RumourInquiryFee = 1;
    public const int RumourInquiryHours = 2;
    private const int SourceEvidenceBonus = 14;
    private const int IndependentAccountBonus = 22;
    private const int WitnessHeadStartDays = 2;
    private const int WitnessInquiryWindowDays = 10;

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

    private static bool HeldMemorialInReport(Character person, Rumour rumour) =>
        rumour.Kind == RumourKind.SharedMemorial && rumour.Subject == person.Id;

    /// <summary>A traveller can follow current talk or an account previously written down in a town.</summary>
    public bool CanFollowRumour(Character hero, Rumour rumour, SavedRumourNote? note = null)
    {
        int here = LocationOf(hero);
        return IsHero(hero.Id) && hero.TravelTo < 0 && here != rumour.Region
            && (RumourKnownAt(rumour, here) || note is { } account && account.Fits(this, hero, rumour))
            && !rumour.Debunked && Day - rumour.Day <= RumourDays && rumour.Planter != hero.Id
            && !HeldMemorialInReport(hero, rumour) && RumourReportOf(hero.Id, rumour.Id) is null
            && LifeStateObstacle(hero) is null or "busy"
            && ArmyById(hero.Army) is not { State: ArmyState.Marching or ArmyState.InBattle };
    }

    public static RoadLead RumourSourceLead(Rumour rumour) =>
        new(RoadLeadKind.Rumour, rumour.Id, rumour.Region, null, -1, rumour.Day + RumourDays);

    public static RoadLead RumourWitnessLead(Rumour rumour, int region) => RumourSourceLead(rumour) with { Region = region };

    public bool IsRumourWitnessTown(Rumour rumour, int region) =>
        region != rumour.Region && HasTown(region) && RumourKnownAt(rumour, region);

    public bool CanCheckRumourWitness(Character hero, Rumour rumour, int region) =>
        IsRumourWitnessTown(rumour, region) && CanSeekRumourWitness(hero, rumour);

    public bool CanSeekRumourWitness(Character hero, Rumour rumour) =>
        IsHero(hero.Id) && !rumour.Debunked && Day - rumour.Day <= RumourDays && rumour.Planter != hero.Id
        && RumourReportOf(hero.Id, rumour.Id) is { Region: var source, Other: < 0,
            Kind: MemoryKind.RumourUnclear or MemoryKind.RumourFabricated } && source == rumour.Region;

    public bool CanFollowRumourLead(Character hero, Rumour rumour, int destination, SavedRumourNote? note = null) => destination == rumour.Region
        ? CanFollowRumour(hero, rumour, note)
        : destination != LocationOf(hero) && CanCheckRumourWitness(hero, rumour, destination)
            && LifeStateObstacle(hero) is null or "busy"
            && ArmyById(hero.Army) is not { State: ArmyState.Marching or ArmyState.InBattle };

    public int RumourWitnessTrust(Character hero, int region) => Math.Clamp(ReputeIn(hero.Id, region) / 5, -10, 14);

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
        if (rumour.Planter == hero.Id)
        {
            return "rumour_own";
        }

        if (HeldMemorialInReport(hero, rumour))
            return "rumour_own_memorial";

        Memory? report = RumourReportOf(hero.Id, rumour.Id);
        if (action is RumourInquiryAction.Investigate or RumourInquiryAction.CheckWitness)
        {
            if (action == RumourInquiryAction.Investigate && (here != rumour.Region || !rumour.Knows(here)))
                return "rumour_origin";
            if (action == RumourInquiryAction.CheckWitness && !CanCheckRumourWitness(hero, rumour, here))
                return "rumour_witness";
            if (action == RumourInquiryAction.Investigate && report.HasValue)
                return "rumour_read";

            if (RoadDeadlineMargin(RumourSourceLead(rumour), 0) is <= 0)
                return "rumour_time";
            return hero.Silver < RumourInquiryFee ? "silver" : null;
        }

        if (here != rumour.Region && (report is not { Region: var reportedAt } || reportedAt != here))
            return "rumour_origin";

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

        if (command.Action is RumourInquiryAction.Investigate or RumourInquiryAction.CheckWitness)
        {
            int here = LocationOf(hero);
            bool checkWitness = command.Action == RumourInquiryAction.CheckWitness;
            if (checkWitness && command.WitnessRegion != here)
                return;

            hero.Silver -= RumourInquiryFee;
            Life(hero).BusyUntil = Tick + RumourInquiryHours * TicksPerHour;
            soul.Remember(checkWitness
                ? AssessRumourEvidence(rumour, here, CunningOf(hero) + SourceEvidenceBonus + IndependentAccountBonus + RumourWitnessTrust(hero, here),
                    alreadyProven: RumourReportOf(hero.Id, rumour.Id) is { Kind: MemoryKind.RumourFabricated })
                : InvestigateAtSource(hero, rumour));
            return;
        }

        CorrectRumour(hero, soul, rumour, command.Action == RumourInquiryAction.NamePlanter);
    }

    private void CorrectRumour(Character investigator, Soul soul, Rumour rumour, bool publicName)
    {
        int here = LocationOf(investigator);
        rumour.Debunked = true;
        int named = publicName ? rumour.Planter : -1;
        soul.Remember(new Memory(Day, publicName ? MemoryKind.RumourNamed : MemoryKind.RumourCorrected, named, here, rumour.Id));
        AddRepute(investigator, here, publicName ? 10 : 6);

        if (rumour.Kind == RumourKind.Slander && CharacterById(rumour.Subject) is { IsAlive: true } subject && subject.Id != investigator.Id)
        {
            subject.ChangeRelation(investigator.Id, publicName ? 10 : 6);
            SoulOf(subject.Id)?.Remember(new Memory(Day, MemoryKind.ReputationDefended, investigator.Id, here, rumour.Id));
            soul.Remember(new Memory(Day, MemoryKind.DefendedReputation, subject.Id, here, rumour.Id));
        }

        CampaignEventKind kind = IsHero(investigator.Id) ? CampaignEventKind.RumourCorrectedByHero : CampaignEventKind.RumourCorrectedByWitness;
        _events.Add(new CampaignEvent(Tick, kind, here, -1, -1, investigator.Faction,
            investigator.Id, named, Value: rumour.Subject, Amount: rumour.Id));
        if (publicName && CharacterById(named) is { IsAlive: true } planter)
        {
            planter.ChangeRelation(investigator.Id, -14);
            SoulOf(planter.Id)?.Remember(new Memory(Day, MemoryKind.NamedByRumourInvestigator, investigator.Id, here, rumour.Id));
            ExposeRumourPlanter(rumour, planter, PlantedWile(rumour.Kind));
        }
    }

    private void WitnessesInvestigateRumours()
    {
        ILookup<int, Character>? witnesses = null;
        var acted = new HashSet<int>();
        foreach (Rumour rumour in _rumours)
        {
            if (rumour.Kind != RumourKind.Slander || rumour.Debunked
                || Day - rumour.Day is < WitnessHeadStartDays or > WitnessInquiryWindowDays
                || CharacterById(rumour.Subject) is not { IsAlive: true } subject)
            {
                continue;
            }

            witnesses ??= _people.Where(person => (person.Post is CharacterPost.Courtier or CharacterPost.Governor)
                && person.TravelTo < 0 && HasOwnWill(person)).ToLookup(LocationOf);
            Character? chosen = null;
            int best = int.MinValue;
            foreach (Character witness in witnesses[rumour.Region])
            {
                if (witness.Id == subject.Id || witness.Id == rumour.Planter || acted.Contains(witness.Id)
                    || SoulOf(witness.Id) is not { } soul)
                {
                    continue;
                }

                AiPersonality nature = PersonalityOf(witness);
                int loyalty = OpinionOf(witness, subject);
                int bond = AreKin(witness, subject) ? Math.Max(55, loyalty) : loyalty;
                int resolve = bond + (nature.Compassion + nature.Honor) / 4;
                if (resolve < 50)
                {
                    continue;
                }

                Memory? report = RumourReportOf(witness.Id, rumour.Id);
                if (report is { Kind: MemoryKind.RumourFabricated } proof && proof.Day < Day && rumour.Planted)
                {
                    bool named = proof.Other == rumour.Planter && proof.Other >= 0
                        && CharacterById(proof.Other) is { IsAlive: true } planter
                        && nature.Boldness + nature.Honor / 2 >= 20 && FearOf(witness, planter) < 40
                        && OpinionOf(witness, planter) < 40;
                    CorrectRumour(witness, soul, rumour, named);
                    acted.Add(witness.Id);
                    break;
                }

                int score = CunningOf(witness) + resolve / 2;
                if (!report.HasValue && witness.Silver >= RumourInquiryFee && score > best)
                {
                    chosen = witness;
                    best = score;
                }
            }

            if (!rumour.Debunked && chosen is not null && SoulOf(chosen.Id) is { } investigator)
            {
                chosen.Silver -= RumourInquiryFee;
                investigator.Remember(InvestigateAtSource(chosen, rumour));
                acted.Add(chosen.Id);
            }
        }
    }

    private Memory InvestigateAtSource(Character investigator, Rumour rumour) =>
        AssessRumourEvidence(rumour, rumour.Region, CunningOf(investigator) + SourceEvidenceBonus + RumourWitnessTrust(investigator, rumour.Region));

    private Memory AssessRumourEvidence(Rumour rumour, int region, int evidence, bool alreadyProven = false)
    {
        if (!rumour.Planted)
        {
            return new Memory(Day, MemoryKind.RumourCorroborated, -1, region, rumour.Id);
        }

        int concealment = CharacterById(rumour.Planter) is { } planter ? CunningOf(planter) : 30;
        MemoryKind finding = alreadyProven || evidence >= concealment ? MemoryKind.RumourFabricated : MemoryKind.RumourUnclear;
        int named = evidence >= concealment + 18 ? rumour.Planter : -1;
        return new Memory(Day, finding, named, region, rumour.Id);
    }
}
