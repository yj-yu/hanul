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

        JournalEntry? oldRetreat = null;
        for (int i = explorer.Journal.Count - 1; i >= 0; i--)
        {
            JournalEntry entry = explorer.Journal[i];
            if (Day - entry.Day > BanditTestimonyDays)
                break;
            if (entry.Value != wayIndex || entry.Day > Day)
                continue;

            switch (entry.Kind)
            {
                case JournalKind.BanditComplaint:
                case JournalKind.BanditCampCleared:
                case JournalKind.BanditClearanceHeard:
                    return oldRetreat is { } retreat
                        ? new BanditComplaint(wayIndex, town, court, retreat.Day, silver) : null;
                case JournalKind.BanditEncountered:
                    return entry.Site == way.Gang ? new BanditComplaint(wayIndex, town, court, entry.Day, silver) : null;
                case JournalKind.BanditRetreat:
                    oldRetreat ??= entry;
                    break;
            }
        }
        return oldRetreat is { } older ? new BanditComplaint(wayIndex, town, court, older.Day, silver) : null;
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
