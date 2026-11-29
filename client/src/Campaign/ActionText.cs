using Hanul.Shared.Actions;

namespace Hanul.Client.Campaign;

/// <summary>Words and icons of the action menu: the big groups, and what the advisor says back.</summary>
public static class ActionText
{
    public static string Category(ActionCategory category) => category switch
    {
        ActionCategory.Talk => Loc.T("대화·관계"),
        ActionCategory.Work => Loc.T("일·생계"),
        ActionCategory.War => Loc.T("전쟁·군사"),
        ActionCategory.Rule => Loc.T("내정·경영"),
        ActionCategory.Travel => Loc.T("여행·탐험"),
        _ => Loc.T("생활"),
    };

    /// <summary>Icon of the UI kit sheet for a group.</summary>
    public static string Icon(ActionCategory category) => category switch
    {
        ActionCategory.Talk => "handshake",
        ActionCategory.Work => "silver",
        ActionCategory.War => "sword",
        ActionCategory.Rule => "crown",
        ActionCategory.Travel => "map",
        _ => "heart",
    };

    /// <summary>The short facts under an option: hours, silver, then why it is closed or recommended, or what it is.</summary>
    public static string Meta(ActionOption option, ActionCatalog catalog, bool recommended, string other)
    {
        var parts = new System.Collections.Generic.List<string>();
        if (option.Entry.Hours > 0)
        {
            parts.Add(Loc.F("{0}시간", option.Entry.Hours));
        }

        if (option.Entry.Cost > 0)
        {
            parts.Add(Loc.F("은 {0}", option.Entry.Cost));
        }

        if (!option.Open)
        {
            parts.Add(LifeText.Obstacle(option.Obstacle));
        }
        else if (recommended && option.Reason >= 0 && catalog.Intents[option.Reason].Reason is { } reason)
        {
            parts.Add(reason.Local());
        }
        else if (option.Entry.Text is { } text)
        {
            parts.Add(text.Local().Replace("{other}", other, System.StringComparison.Ordinal));
        }

        return string.Join(" · ", parts);
    }
}
