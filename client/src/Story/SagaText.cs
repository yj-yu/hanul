using System.Collections.Generic;
using System.Linq;
using Hanul.Client.Campaign;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Story;

/// <summary>Words of the saga and the codex: category and act names, beat texts with their names filled in, discovery hints.</summary>
public static class SagaText
{
    /// <summary>The categories in the order the codex shows its tabs.</summary>
    public static readonly LoreCategory[] Categories =
    {
        LoreCategory.World, LoreCategory.History, LoreCategory.Realm, LoreCategory.People,
        LoreCategory.Figure, LoreCategory.Place, LoreCategory.Mystery, LoreCategory.Prophecy,
    };

    /// <summary>A category's tab name.</summary>
    public static string Category(LoreCategory category) => category switch
    {
        LoreCategory.World => Loc.T("세계"),
        LoreCategory.History => Loc.T("역사"),
        LoreCategory.Realm => Loc.T("나라"),
        LoreCategory.People => Loc.T("겨레"),
        LoreCategory.Figure => Loc.T("인물"),
        LoreCategory.Place => Loc.T("명소"),
        LoreCategory.Mystery => Loc.T("수수께끼"),
        _ => Loc.T("예언"),
    };

    /// <summary>The icon of a category.</summary>
    public static string Icon(LoreCategory category) => category switch
    {
        LoreCategory.World => "star",
        LoreCategory.History => "scroll",
        LoreCategory.Realm => "castle",
        LoreCategory.People => "men",
        LoreCategory.Figure => "crown",
        LoreCategory.Place => "pagoda",
        LoreCategory.Mystery => "lantern",
        _ => "bell",
    };

    /// <summary>"Act 2" of the five acts.</summary>
    public static string Act(int act) => Loc.F("제{0}막", act);

    /// <summary>The year of Strife a day of the war falls in.</summary>
    public static string Year(CampaignWorld world, int day) => Loc.F("난세 {0}년", CampaignWorld.FirstStrifeYear + day / world.DaysPerYear);

    /// <summary>A beat's text with its court, ruler, hero, region and year filled in.</summary>
    public static string Fill(CampaignRun run, SagaEntry entry)
    {
        CampaignWorld world = run.World;
        SagaBeatDef beat = world.SagaBeats[entry.Beat];
        // A world beat is told from where the viewer stands: their own court and ruler, when they have one.
        int courtOf = beat.Scope == SagaScope.World && run.ViewFaction >= 0 && Unowned(beat) ? run.ViewFaction : entry.Court;
        string court = courtOf >= 0 ? run.FactionName(courtOf) : Loc.T("천하");
        string ruler = courtOf >= 0 && world.RulerOf(courtOf) is { } person ? person.Shown() : court;
        string hero = entry.Hero >= 0 ? run.PersonName(entry.Hero) : Loc.T("누군가");
        string region = entry.Region >= 0 ? run.RegionName(entry.Region) : Loc.T("천하");
        string year = (CampaignWorld.FirstStrifeYear + entry.Day / world.DaysPerYear).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return beat.Text.Local().Replace("{court}", court).Replace("{ruler}", ruler).Replace("{hero}", hero)
            .Replace("{region}", region).Replace("{year}", year);
    }

    /// <summary>Whether a world beat belongs to nobody in particular: no shards, holdings, deeds or quest name its court.</summary>
    private static bool Unowned(SagaBeatDef beat)
    {
        SagaCondition when = beat.When;
        return beat.Quest is null && when.Shards == 0 && when.Holds.Count == 0 && !when.Wonder && !when.Victory
            && !when.LostSeat && !when.AtWar && when.Fallen == 0;
    }

    /// <summary>Where an unknown entry may be found, so the codex reads as a list of things to go and see.</summary>
    public static string Hint(CampaignRun run, LoreDef lore)
    {
        ContentDatabase content = run.World.Content;
        if (lore.Regions.Count > 0)
        {
            IEnumerable<string> names = lore.Regions.Take(3)
                .Select(id => content.TryGetRegion(id, out Region? region) && region is not null ? region.Names.Local() : id.Name);
            string list = string.Join(", ", names) + (lore.Regions.Count > 3 ? Loc.T(" 등") : string.Empty);
            return run.HeroMode ? Loc.F("단서: {0} 땅을 밟으면 알게 된다.", list) : Loc.F("단서: {0} 땅을 손에 넣으면 알게 된다.", list);
        }

        if (lore.People is { } people && content.TryGetPeople(people, out Folk? folk) && folk is not null)
        {
            return Loc.F("단서: {0}의 터전에 가 보면 알게 된다.", folk.Names.Local());
        }

        foreach (SagaBeatDef beat in run.World.SagaBeats)
        {
            if (beat.Lore.Contains(lore.Id))
            {
                return Loc.F("단서: {0}에 이야기가 흘러가면 드러난다.", Act(beat.Act));
            }
        }

        if (lore.Cultures.Count > 0)
        {
            return Loc.T("단서: 그 나라 사람들만 아는 이야기다.");
        }

        return Loc.T("단서: 아직 아무도 모른다.");
    }
}
