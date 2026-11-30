using Hanul.Sim.Content;
using Xunit;

namespace Hanul.Sim.Tests;

public class StreetTalkContentTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    private static readonly string[] Placeholders = { "town", "hero", "lord", "place", "way", "festival", "rumour", "legend", "tale" };

    [Fact]
    public void EveryTopicTheTownAsksForHasSomethingAnyoneCanSay()
    {
        var any = Content.Value.Chatter.Where(c => c.Roles.Count == 0 && !c.Watch).Select(c => c.Topic).ToHashSet();
        foreach (string topic in new[] { "greeting", "farewell", "morning", "day", "evening", "night", "festival", "eve", "famous", "stranger", "directions", "rumour" })
        {
            Assert.Contains(topic, any);
        }
    }

    [Fact]
    public void StreetTalkOnlyUsesPlaceholdersTheTownFills()
    {
        foreach (ChatterDef chatter in Content.Value.Chatter)
        {
            foreach (LocalizedText line in chatter.Lines)
            {
                foreach (string text in new[] { line.Ko, line.En })
                {
                    foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, "\\{([a-z]+)(:[^}]*)?\\}"))
                    {
                        Assert.True(Placeholders.Contains(m.Groups[1].Value), $"{chatter.Id}: unknown placeholder {m.Value}");
                    }
                }
            }
        }
    }

    [Fact]
    public void ElderlyFolkKnowOldTales()
    {
        Assert.Contains(Content.Value.Chatter, c => c.Topic == "legend" && c.Roles.Contains("elder"));
    }
}
