using System;
using System.Text.RegularExpressions;
using Hanul.Client.Campaign;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Story;

/// <summary>Words for spreading legends: a legend's text with its subject, house and town filled in, and its theme.</summary>
public static class LegendText
{
    // The particle marks are built from their code points so the string-table extractor does not take them for words.
    private static readonly string SubjectMark = Mark(0xC774, 0xAC00);
    private static readonly string TopicMark = Mark(0xC740, 0xB294);
    private static readonly string ObjectMark = Mark(0xC744, 0xB97C);
    private static readonly Regex Token = new(
        @"\{(subject|house|place)\}(" + Regex.Escape(SubjectMark) + "|" + Regex.Escape(TopicMark) + "|" + Regex.Escape(ObjectMark) + ")?",
        RegexOptions.CultureInvariant);

    private static string Mark(int afterFinal, int afterVowel) => $"{(char)afterFinal}({(char)afterVowel})";

    /// <summary>The legend as the land tells it about its subject.</summary>
    public static string Fill(CampaignRun run, SpreadLegend legend)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(legend);
        string subject = run.PersonName(legend.Subject);
        string house = run.World.HouseById(legend.House)?.Shown() ?? subject;
        string place = run.RegionName(legend.Origin);
        return Fill(run.World.LegendDefOf(legend).Text.Local(), subject, house, place);
    }

    /// <summary>A legend's text with the given words, the Korean particles fitted to them.</summary>
    public static string Fill(string text, string subject, string house, string place) =>
        Token.Replace(text, m =>
        {
            string word = m.Groups[1].Value switch { "subject" => subject, "house" => house, _ => place };
            string mark = m.Groups[2].Value;
            return mark.Length == 0 ? word
                : mark == SubjectMark ? PeopleText.Subject(word)
                : mark == TopicMark ? PeopleText.Topic(word)
                : PeopleText.Object(word);
        });

    public static string Theme(LegendTheme theme) => theme switch
    {
        LegendTheme.Valour => Loc.T("무용담"),
        LegendTheme.Lineage => Loc.T("가문의 기원"),
        LegendTheme.Folk => Loc.T("민담"),
        _ => Loc.T("지혜담"),
    };

    /// <summary>Why the legend cannot be told now, in words.</summary>
    public static string Obstacle(string why, LegendDef def) => why switch
    {
        "fame" => Loc.F("명성 {0} 이상이어야 믿어 준다", def.MinFame),
        "house" => Loc.T("가문이 있어야 한다"),
        "busy" => Loc.T("이미 퍼지고 있는 전설이 있다"),
        "place" => Loc.T("고을에 있어야 한다"),
        _ => Loc.F("은 {0}이(가) 든다", def.Cost),
    };
}
