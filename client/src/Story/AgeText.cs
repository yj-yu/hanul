using System.Collections.Generic;
using Hanul.Client.Campaign;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Story;

/// <summary>Words for 천추사: an age's name and ending, the places it left, and the lines the annals card reads out.</summary>
public static class AgeText
{
    /// <summary>"제3시대" / "the Third Age".</summary>
    public static string AgeName(int number) => Loc.IsEnglish ? $"the {Ordinal(number)} Age" : Loc.F("제{0}시대", number);

    /// <summary>The age's name at the head of a line.</summary>
    public static string AgeTitle(int number) => Loc.IsEnglish ? $"The {Ordinal(number)} Age" : Loc.F("제{0}시대", number);

    public static string Ending(AgeRecord age) => age.Ending switch
    {
        AgeEnding.Conquest => Loc.F("{0}의 천하 통일", age.Victor.Local()),
        AgeEnding.Prosperity => Loc.F("{0}의 태평성대", age.Victor.Local()),
        AgeEnding.Heavenspire => Loc.F("{0}의 천추 재건", age.Victor.Local()),
        AgeEnding.LineEnded => Loc.T("영웅의 가계가 끊겼다"),
        _ => Loc.T("직접 기록을 남겼다"),
    };

    public static string Fate(RealmFate fate) => fate switch
    {
        RealmFate.Triumphed => Loc.T("천하를 얻었다"),
        RealmFate.Fell => Loc.T("무너졌다"),
        _ => Loc.T("살아남았다"),
    };

    public static string RegionName(ContentDatabase content, ContentId region) =>
        region.Value is not null && content.TryGetRegion(region, out Region? found) && found is not null ? found.Names.Local() : Loc.T("잊힌 땅");

    /// <summary>The name of a place a past age left.</summary>
    public static string SiteName(CampaignWorld world, AgeSite mark)
    {
        if (world.AgeOf(mark.Age) is not { } age)
        {
            return Loc.T("옛 자취");
        }

        return mark.Kind switch
        {
            AgeSiteKind.Ruin when mark.Entry < age.Realms.Count => Loc.F("{0}의 옛 도읍", age.Realms[mark.Entry].Names.Local()),
            AgeSiteKind.Tomb when mark.Entry < age.People.Count => Loc.F("{0}의 무덤", age.People[mark.Entry].Names.Local()),
            AgeSiteKind.Field when mark.Entry < age.Fields.Count => Loc.F("원혼이 깃든 {0}의 들판", RegionName(world.Content, age.Fields[mark.Entry].Region)),
            AgeSiteKind.Inscription => Loc.T("옛 결정을 새긴 비석"),
            AgeSiteKind.Memorial => world.MemorialOf(mark)?.Names.Local() ?? Loc.T("옛 자취"),
            _ => world.KindOf(world.Sites[mark.Site]).Names.Local(),
        };
    }

    /// <summary>What the place remembers, for its card: whose it was, in which age, and what may still lie there.</summary>
    public static string SiteStory(CampaignWorld world, AgeSite mark, bool visited)
    {
        if (world.AgeOf(mark.Age) is not { } age)
        {
            return string.Empty;
        }

        if (mark.Kind == AgeSiteKind.Memorial && (uint)mark.Entry < (uint)age.Decisions.Count)
        {
            if (!visited)
            {
                return Loc.T("가까이 가면 비문을 읽을 수 있다.");
            }

            return world.MemorialOf(mark) is { } memorial
                ? memorial.Text.Local() + "\n\n" + DecisionLine(age.Decisions[mark.Entry])
                : DecisionLine(age.Decisions[mark.Entry]);
        }

        string line = mark.Kind switch
        {
            AgeSiteKind.Ruin when mark.Entry < age.Realms.Count => Loc.F("{0}, {1}의 도읍이었다. 그 나라는 {2}.", AgeName(age.Number), age.Realms[mark.Entry].Names.Local(), Fate(age.Realms[mark.Entry].Fate)),
            AgeSiteKind.Tomb when mark.Entry < age.People.Count => PersonLine(age, age.People[mark.Entry]),
            AgeSiteKind.Field when mark.Entry < age.Fields.Count => Loc.F("{0}에 이 들판에서 전투가 {1}번 벌어졌다.", AgeName(age.Number), age.Fields[mark.Entry].Battles),
            _ => string.Empty,
        };
        if (mark.Kind == AgeSiteKind.Inscription && mark.Entry < age.Decisions.Count)
        {
            if (!visited && world.KindOf(world.Sites[mark.Site]).Id == CampaignWorld.AgeInscriptionKind)
            {
                return Loc.T("가까이 가면 비문을 읽을 수 있다.");
            }

            var periods = world.InscribedDecisions(mark).GroupBy(record => record.Age.Number).ToArray();
            if (periods.Length <= 1)
            {
                line = Loc.F("이 비석은 {0}에 세워졌다.", AgeName(age.Number));
                foreach (var record in periods.SelectMany(period => period))
                {
                    line += "\n\n" + DecisionLine(record.Decision);
                }
            }
            else
            {
                line = string.Join("\n\n", periods.Select(period => AgeTitle(period.Key) + "\n"
                    + string.Join("\n\n", period.Select(record => DecisionLine(record.Decision)))));
            }

            if (visited)
            {
                string dates = string.Join("\n\n", world.LocalObservancesAt(world.Sites[mark.Site].Region).Select(observance =>
                {
                    FestivalDef festival = observance.Festival;
                    string date = Loc.F("해마다 {0} {1}일, {2}", observance.Season.Names.Local(), festival.Day, festival.Names.Local());
                    return festival.Description is { } description ? date + "\n" + description.Local() : date;
                }));
                if (dates.Length > 0)
                {
                    line = dates + "\n\n" + line;
                }
            }
        }

        if (mark.Relic >= 0 && mark.Relic < age.Relics.Count && !world.IsEmptied(world.Sites[mark.Site]))
        {
            line += " " + Loc.F("이곳 깊은 곳에 {0} 묻혀 있다고 한다.", PeopleText.Subject(age.Relics[mark.Relic].Names.Local()));
        }

        return line;
    }

    internal static string DecisionLine(AgeDecision decision)
    {
        string line = Loc.F("‘{0}’에 남은 결정은 ‘{1}’였다.", decision.Scene.Local(), decision.Choice.Local());
        return decision.Echo is { } echo ? line + "\n" + echo.Local() : line;
    }

    private static string PersonLine(AgeRecord age, AgePerson person)
    {
        string name = person.Names.Local();
        string line = person.Played
            ? Loc.F("{0}에 그대가 이끌었던 {1} 여기 잠들어 있다. 명성 {2}, 승전 {3}회.", AgeName(age.Number), PeopleText.Subject(name), person.Fame, person.Victories)
            : Loc.F("{0}에 살았던 {1} 여기 잠들어 있다. 명성 {2}, 승전 {3}회.", AgeName(age.Number), PeopleText.Subject(name), person.Fame, person.Victories);
        if (person.Honour is { } honour)
        {
            line += " " + Loc.F("비문에는 ‘{0}’라는 칭호가 남아 있다.", honour.Local());
        }

        if (person.Realm.Ko.Length > 0)
        {
            line += " " + Loc.F("생전에는 {0}에 몸담았다.", person.Realm.Local());
        }
        return line;
    }

    /// <summary>The lines the annals card reads for one age, heading first.</summary>
    public static IReadOnlyList<(string Text, bool Heading)> Lines(ContentDatabase content, AgeRecord age)
    {
        var lines = new List<(string, bool)>
        {
            (Loc.F("{0} ({2}일) {1}", AgeTitle(age.Number), Ending(age), age.Days), true),
        };
        foreach (AgeRealm realm in age.Realms)
        {
            if (realm.Fate == RealmFate.Endured && realm.Regions == 0)
            {
                continue;
            }

            string ruler = realm.Ruler.Ko.Length > 0 ? Loc.F(" (마지막 군주 {0})", realm.Ruler.Local()) : string.Empty;
            lines.Add((Loc.F("  {0} ({1}, 고을 {2}곳) {3}{4}", realm.Names.Local(), RegionName(content, realm.Seat), realm.Regions, Fate(realm.Fate), ruler), false));
            if (lines.Count >= 7)
            {
                break;
            }
        }

        foreach (AgeDecision decision in age.Decisions)
        {
            lines.Add(("  " + DecisionLine(decision), false));
        }

        foreach (AgePerson person in age.People)
        {
            string name = person.Honour is { } honour
                ? $"{person.Names.Local()} ‘{honour.Local()}’" : person.Names.Local();
            if (person.Played)
            {
                name = Loc.F("{0} (내 영웅)", name);
            }

            string end = person.Died ? Loc.F("{0}에서 잠들었다", RegionName(content, person.Region)) : Loc.F("{0}에서 마지막으로 보였다", RegionName(content, person.Region));
            string relic = person.Relic >= 0 && person.Relic < age.Relics.Count ? Loc.F(" (유물 {0})", age.Relics[person.Relic].Names.Local()) : string.Empty;
            lines.Add((Loc.F("  {0} (명성 {1}) {2}{3}", name, person.Fame, end, relic), false));
        }

        foreach (AgeField field in age.Fields)
        {
            lines.Add((Loc.F("  {0}에서 전투 {1}회", RegionName(content, field.Region), field.Battles), false));
        }

        return lines;
    }

    private static string Ordinal(int n) => n switch
    {
        1 => "First",
        2 => "Second",
        3 => "Third",
        4 => "Fourth",
        5 => "Fifth",
        6 => "Sixth",
        7 => "Seventh",
        8 => "Eighth",
        9 => "Ninth",
        10 => "Tenth",
        11 => "Eleventh",
        12 => "Twelfth",
        _ => n % 10 == 1 && n % 100 != 11 ? $"{n}st" : n % 10 == 2 && n % 100 != 12 ? $"{n}nd" : n % 10 == 3 && n % 100 != 13 ? $"{n}rd" : $"{n}th",
    };
}
