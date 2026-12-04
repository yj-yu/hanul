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
        LoreCategory.World, LoreCategory.Myth, LoreCategory.Era, LoreCategory.History, LoreCategory.Realm, LoreCategory.Dynasty,
        LoreCategory.People, LoreCategory.Figure, LoreCategory.Legend, LoreCategory.Folktale, LoreCategory.Place, LoreCategory.Mystery,
        LoreCategory.Prophecy,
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
        LoreCategory.Era => Loc.T("연표"),
        LoreCategory.Dynasty => Loc.T("왕조 연대기"),
        LoreCategory.Legend => Loc.T("전설"),
        LoreCategory.Folktale => Loc.T("설화"),
        LoreCategory.Myth => Loc.T("신화"),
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
        LoreCategory.Era => "clock",
        LoreCategory.Dynasty => "seal",
        LoreCategory.Legend => "lamp",
        LoreCategory.Folktale => "sprout",
        LoreCategory.Myth => "fire",
        _ => "bell",
    };

    /// <summary>"Act 2" of the five acts.</summary>
    public static string Act(int act) => Loc.F("제{0}막", act);

    /// <summary>The year of Strife a day of the war falls in.</summary>
    public static string Year(CampaignWorld world, int day) => Loc.F("난세 {0}년", world.StrifeYearOf(day));

    /// <summary>A beat's text with its court, ruler, hero, region and year filled in.</summary>
    public static string Fill(CampaignRun run, int entryIndex)
    {
        CampaignWorld world = run.World;
        SagaEntry entry = world.SagaLog[entryIndex];
        SagaBeatDef beat = world.SagaBeats[entry.Beat];
        // A world beat is told from where the viewer stands: their own court and ruler, when they have one.
        int courtOf = beat.Scope == SagaScope.World && run.ViewFaction >= 0 && Unowned(beat) ? run.ViewFaction : entry.Court;
        string court = courtOf >= 0 ? run.FactionName(courtOf) : Loc.T("천하");
        string ruler = courtOf >= 0 && world.RulerOf(courtOf) is { } person ? person.Shown() : court;
        string hero = entry.Hero >= 0 ? run.PersonName(entry.Hero) : Loc.T("누군가");
        string region = entry.Region >= 0 ? run.RegionName(entry.Region) : Loc.T("천하");
        string year = world.StrifeYearOf(entry.Day).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return NamedPeople(run, entry, Tokens(world.SagaNarration(entryIndex).Local(), court, ruler, hero, region, year));
    }

    /// <summary>An answer's name and what it led to, with the same names filled in as its beat.</summary>
    public static (string Name, string Text) Option(CampaignRun run, SagaEntry entry, int option)
    {
        CampaignWorld world = run.World;
        SagaOption chosen = world.SagaBeats[entry.Beat].Options[option];
        string court = entry.Court >= 0 ? run.FactionName(entry.Court) : Loc.T("천하");
        string ruler = entry.Court >= 0 && world.RulerOf(entry.Court) is { } person ? person.Shown() : court;
        string hero = entry.Hero >= 0 ? run.PersonName(entry.Hero) : Loc.T("누군가");
        string region = entry.Region >= 0 ? run.RegionName(entry.Region) : Loc.T("천하");
        string year = world.StrifeYearOf(entry.Day).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return (chosen.Names.Local(), NamedPeople(run, entry, Tokens(chosen.Text.Local(), court, ruler, hero, region, year)));
    }

    /// <summary>A prologue panel's text: the year of Strife the war opens in.</summary>
    public static string Prologue(string text, int year) =>
        text.Replace("{year}", year.ToString(System.Globalization.CultureInfo.InvariantCulture));

    private static string NamedPeople(CampaignRun run, SagaEntry entry, string text)
    {
        if (text.Contains("{subject"))
        {
            string name = entry.Subject >= 0 ? run.PersonName(entry.Subject) : Loc.T("누군가");
            text = text.Replace("{subject}", name)
                .Replace("{subjectTopic}", PeopleText.Topic(name))
                .Replace("{subjectNominative}", PeopleText.Subject(name));
        }

        return text.Contains("{rival}") ? text.Replace("{rival}", Rival(run, entry.Hero)) : text;
    }

    /// <summary>The hero's nemesis as the story names them, or a plain word when they have none now.</summary>
    private static string Rival(CampaignRun run, int hero) =>
        hero >= 0 && run.World.CharacterById(hero) is { Nemesis: >= 0 } person ? run.PersonName(person.Nemesis) : Loc.T("숙적");

    private static string Tokens(string text, string court, string ruler, string hero, string region, string year) =>
        text.Replace("{court}", court).Replace("{ruler}", ruler).Replace("{hero}", hero).Replace("{region}", region).Replace("{year}", year);

    /// <summary>Whether a world beat belongs to nobody in particular: no shards, holdings, deeds or quest name its court.</summary>
    private static bool Unowned(SagaBeatDef beat)
    {
        SagaCondition when = beat.When;
        return beat.Quest is null && when.Shards == 0 && when.Holds.Count == 0 && !when.Wonder && !when.Victory
            && !when.LostSeat && !when.AtWar && when.Fallen == 0;
    }

    /// <summary>Where an unknown entry may be found, so the codex reads as a list of things to go and see.</summary>
    public static string Hint(CampaignRun run, LoreDef lore) =>
        Hint(run.World.Content, run.World.SagaBeats, run.HeroMode, lore, id => run.World.RegionIndexOf(id) >= 0);

    /// <summary>Where an unknown entry may be found, from the content alone (the title's codex).</summary>
    public static string Hint(ContentDatabase content, IEnumerable<SagaBeatDef> beats, bool heroMode, LoreDef lore,
        System.Func<ContentId, bool>? inScenario = null)
    {
        if (lore.Regions.Count > 0)
        {
            IEnumerable<string> names = lore.Regions.Take(3)
                .Select(id => content.TryGetRegion(id, out Region? region) && region is not null ? region.Names.Local() : id.Name);
            string list = string.Join(", ", names) + (lore.Regions.Count > 3 ? Loc.T(" 등") : string.Empty);
            string where = heroMode ? Loc.F("단서: {0} 땅을 밟으면 알게 된다.", list) : Loc.F("단서: {0} 땅을 손에 넣으면 알게 된다.", list);
            return TellerOf(content, lore) is { } told ? where + " " + Loc.F("'{0}'에게서 들을 수도 있다.", told) : where;
        }

        if (TellerOf(content, lore) is { } teller)
        {
            return Loc.F("단서: 떠돌다 보면 '{0}'에게서 듣게 된다.", teller);
        }

        if (lore.People is { } people && content.TryGetPeople(people, out Folk? folk) && folk is not null)
        {
            return Loc.F("단서: {0}의 터전에 가 보면 알게 된다.", folk.Names.Local());
        }

        if (heroMode)
        {
            string[] archives = content.Books.Where(book => book.Teaches.Contains(lore.Id)).SelectMany(book => book.ArchiveCopies)
                .Distinct().Where(copy => inScenario?.Invoke(copy.Region) != false).Take(2)
                .Select(copy => Loc.F("{0} {1}", content.GetRegion(copy.Region).Names.Local(), content.GetStructure(copy.Structure).Names.Local()))
                .ToArray();
            if (archives.Length > 0)
            {
                return Loc.F("단서: {0}에서 필사본을 읽을 수 있다.", string.Join(", ", archives));
            }
        }

        foreach (SagaBeatDef beat in beats)
        {
            if (beat.Lore.Contains(lore.Id) || beat.Options.Any(o => o.Lore.Contains(lore.Id)))
            {
                if (heroMode && beat.When.KnowsAll.Count > 0)
                {
                    string[] towns = beat.When.Reach.Where(id => inScenario?.Invoke(id) != false).Take(2)
                        .Select(id => content.GetRegion(id).Names.Local()).ToArray();
                    if (towns.Length > 0)
                    {
                        return Loc.F("단서: 관련 기록을 모두 확인한 뒤 {0}에서 증언을 들을 수 있다.", string.Join(", ", towns));
                    }
                }

                return Loc.F("단서: {0}에 이야기가 흘러가면 드러난다.", Act(beat.Act));
            }
        }

        if (lore.Cultures.Count > 0)
        {
            return Loc.T("단서: 그 나라 사람들만 아는 이야기다.");
        }

        return Loc.T("단서: 아직 아무도 모른다.");
    }

    /// <summary>The name of the first scene of the town or the road that tells the entry, or null.</summary>
    private static string? TellerOf(ContentDatabase content, LoreDef lore)
    {
        foreach (EncounterDef encounter in content.Encounters)
        {
            foreach (EncounterScene scene in encounter.Scenes)
            {
                if (scene.Options.Any(o => o.Effects.Any(e => e.Lore == lore.Id) || o.FailEffects.Any(e => e.Lore == lore.Id)))
                {
                    return encounter.Names.Local();
                }
            }
        }

        return null;
    }

    /// <summary>The kind of a story chain, as the codex names it.</summary>
    public static string ChainKind(SagaChainDef chain) => chain.Kind switch
    {
        "realm" => Loc.T("나라의 큰 갈등"),
        "world" => Loc.T("천하의 이야기"),
        _ => Loc.T("영웅의 이야기"),
    };
}
