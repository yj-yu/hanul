using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// 전설 원정: a culture's courts post a chain of quests (scout, clear, final stand) whose last step forges one of the
/// culture's legendary items for whoever carries it out. A court posts only the chains of its own culture, and none
/// whose prize is already in the world. Chains are ordinary quests with follow-ups, so they keep no state of their own.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Deepest a quest chain is followed when looking for its prize.</summary>
    private const int ChainDepth = 6;

    /// <summary>Whether the court may post the quest today: it is of the court's culture (or of none) and its chain's prize, if unique, is not yet in the world.</summary>
    public bool CourtMayPost(int f, QuestDef def)
    {
        ArgumentNullException.ThrowIfNull(def);
        if (def.Culture is { } culture && (!ValidFaction(f) || _factions[f].Culture != culture))
        {
            return false;
        }

        return ChainPrize(def) is not { } prize || !_content.TryGetItem(prize, out ItemDef? item) || !item!.Unique || !Exists(prize);
    }

    /// <summary>The item at the end of the quest's chain (its own or a follow-up's, first found in order), or null.</summary>
    public ContentId? ChainPrize(QuestDef def)
    {
        ArgumentNullException.ThrowIfNull(def);
        QuestDef current = def;
        for (int depth = 0; depth < ChainDepth; depth++)
        {
            if (current.RewardItem is { } prize)
            {
                return prize;
            }

            if (current.FollowUps.Count == 0 || !_content.TryGetQuest(current.FollowUps[0].Quest, out QuestDef? next) || next is null)
            {
                return null;
            }

            current = next;
        }

        return null;
    }

    /// <summary>A quest with a prize forges it for the person who carried it out; a unique prize already taken pays its worth from the court's treasury instead.</summary>
    private void GrantQuestPrize(Mission mission, Character person)
    {
        if (QuestOf(mission) is not { } quest)
        {
            return;
        }

        foreach (ContentId lore in quest.RewardLore)
        {
            HearTale(person, lore, mission.Region);
        }

        if (quest.RewardItem is not { } prize || !_content.TryGetItem(prize, out ItemDef? def) || def is null)
        {
            return;
        }

        if (def.Unique && Exists(prize))
        {
            int worth = Math.Min(def.Value / 2, _factions[mission.Faction].Silver);
            _factions[mission.Faction].Silver -= worth;
            person.Silver += worth;
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.LegendWon, mission.Region, -1, -1, mission.Faction, person.Id, Value: -1, Amount: worth));
            return;
        }

        Item item = Forge(def, person);
        person.Fame += 10;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.LegendWon, mission.Region, -1, -1, mission.Faction, person.Id, Value: item.Id));
    }
}
