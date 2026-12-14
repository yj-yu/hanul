using Hanul.Sim.Campaign.People;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

public readonly record struct BanditComplaint(int Way, int Town, int Court, int EvidenceDay, int Silver);

public sealed record SubmitBanditComplaintCommand : SimCommand
{
    public required BanditComplaint Complaint { get; init; }
}

public sealed partial class CampaignWorld
{
    private const int BanditTestimonyDays = 4;

    /// <summary>The bounty a town will fund after a traveller brings recent firsthand evidence.</summary>
    public BanditComplaint? QuoteBanditComplaint(Character hero, int wayIndex)
    {
        if ((uint)wayIndex >= (uint)_ways.Count || !IsHero(hero.Id) || !MayTravel(hero)
            || DailyObstacle(hero) is not null || ExplorerOf(hero.Id) is not { } explorer
            || CityAt(hero.Region) is not { Peril: 0 })
            return null;

        Way way = _ways[wayIndex];
        int town = hero.Region;
        int court = _regions[town].Owner;
        if (town != way.A && town != way.B || way.Camp <= 0 || way.Reward > 0 || !ValidFaction(court)
            || ValidFaction(hero.Faction) && AtWar(hero.Faction, court))
            return null;

        int silver = MinReward + Math.Min(way.Camp, 3) * 2;
        if (_factions[court].Silver < silver * 3)
            return null;

        return BanditTestimony(explorer, wayIndex, JournalKind.BanditComplaint) is { } evidence
            ? new BanditComplaint(wayIndex, town, court, evidence.Day, silver) : null;
    }

    private JournalEntry? BanditTestimony(Explorer explorer, int wayIndex, JournalKind receipt)
    {
        Way way = _ways[wayIndex];
        JournalEntry? fallbackEvidence = null;
        for (int i = explorer.Journal.Count - 1; i >= 0; i--)
        {
            JournalEntry entry = explorer.Journal[i];
            if (Day - entry.Day > BanditTestimonyDays)
                break;
            if (entry.Value != wayIndex || entry.Day > Day)
                continue;

            switch (entry.Kind)
            {
                case var kind when kind == receipt || entry.IsBanditClearance:
                    return fallbackEvidence;
                case JournalKind.BanditEncountered:
                    return entry.Site == way.Gang ? entry : null;
                case JournalKind.BanditRetreat:
                    fallbackEvidence ??= entry;
                    break;
                case JournalKind.BanditWitnessReport when receipt == JournalKind.BanditRoadNoticePosted:
                    if (!_banditClearances.TryGetValue(wayIndex, out var clearance) || clearance.Day < entry.Day)
                        fallbackEvidence ??= entry;
                    break;
            }
        }
        return fallbackEvidence;
    }

    private void RecordBanditEncounter(Character hero, int wayIndex)
    {
        if (ExplorerOf(hero.Id) is not { } explorer)
            return;

        Way way = _ways[wayIndex];
        See(explorer, way.A, RegionKnowledge.Known);
        See(explorer, way.B, RegionKnowledge.Known);
        AddJournal(explorer, JournalKind.BanditEncountered, hero.Region, site: way.Gang, value: wayIndex);
    }

    private void SubmitBanditComplaint(SubmitBanditComplaintCommand command)
    {
        BanditComplaint offer = command.Complaint;
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero || QuoteBanditComplaint(hero, offer.Way) != offer)
            return;

        PostReward(new PostRewardCommand
        {
            Tick = Tick, PlayerId = offer.Court, Sequence = command.Sequence, Way = offer.Way, Silver = offer.Silver,
        });
        AddJournal(ExplorerOf(hero.Id)!, JournalKind.BanditComplaint, offer.Town, site: offer.Silver, value: offer.Way);
    }
}
