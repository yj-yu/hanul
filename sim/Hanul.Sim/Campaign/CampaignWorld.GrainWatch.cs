using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    /// <summary>The resident willing to lead the porters or search party today. Query on entry or
    /// when time advances. No new assignment is made and the existing rally report is sufficient.</summary>
    public Character? GrainWatchLeader(int town)
    {
        if (RallyAt(town) is not { } report || Day - report.Offer.Day is < 0 or > 1
            || CharacterById(report.Offer.Hero) is not { } escort)
            return null;

        int owner = _regions[town].Owner;
        Character? leader = null;
        int best = int.MinValue;
        // The same neighbour can meet either outcome. People are in ID order, including after load.
        foreach (Character person in _people)
        {
            if (person.Region != town || person.Id == escort.Id || person.Governs >= 0
                || person.Post is not (CharacterPost.Drifter or CharacterPost.Courtier) || !Mingles(person)
                || IsBusy(person) || IsAsleep(person) || MissionOf(person.Id) != null
                || (owner >= 0 && person.Faction >= 0 && AtWar(owner, person.Faction))
                || person.Nemesis == escort.Id || escort.Nemesis == person.Id || person.Stress >= 70
                || _kitchenVisits.Any(v => v.Visitor == person.Id)
                || (SoulOf(person.Id) is { } soul && (InnStaysOrReturns(soul) || ReliefReturnIntentOf(soul) != null)))
                continue;

            // Opinion includes shared memories, old quarrels and family ties. A rival declines.
            int regard = OpinionOf(person, escort);
            if (regard <= -30) continue;
            var nature = PersonalityOf(person);
            int score = regard + (nature.Compassion + nature.Honor) / 4 - person.Stress / 2;
            if (person.Has(Scar.Lame)) score -= 10;
            if (score <= best) continue;
            best = score;
            leader = person;
        }
        return leader;
    }
}
