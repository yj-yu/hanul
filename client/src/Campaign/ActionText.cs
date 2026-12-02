using Hanul.Client.KeyMap;
using Hanul.Client.Ui;
using Hanul.Shared.Actions;

namespace Hanul.Client.Campaign;

/// <summary>Words and icons of the action menu: the big groups, and what the advisor says back.</summary>
public static class ActionText
{
    /// <summary>The dock menu that shares a group's name and icon, so the map's doors and the action menu agree.</summary>
    public static MenuGroup Group(ActionCategory category) => category switch
    {
        ActionCategory.Talk => MenuGroup.Talk,
        ActionCategory.Work => MenuGroup.Work,
        ActionCategory.War => MenuGroup.War,
        ActionCategory.Rule => MenuGroup.Realm,
        ActionCategory.Travel => MenuGroup.Travel,
        _ => MenuGroup.Life,
    };

    /// <summary>The group's words, the same as its dock menu's.</summary>
    public static string Category(ActionCategory category) => Loc.T(CommandDock.Title(Group(category)));

    /// <summary>Icon of the UI kit sheet for a group, the same as its dock menu's door.</summary>
    public static string Icon(ActionCategory category) => CommandDock.IconOf(Group(category));

    /// <summary>The short facts under an option: hours, silver, then why it is closed or recommended, or what it is.</summary>
    public static string Meta(ActionOption option, ActionCatalog catalog, bool recommended, string other)
    {
        if (option.CraftSale is { } sale)
        {
            string gear = sale.EquippedBySeller ? Loc.F("{0} (내 장착 중)", sale.Gear.Names.Local()) : sale.Gear.Names.Local();
            return Loc.F("은 {0}, {1}에게 {2}", sale.Silver, other, gear);
        }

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

        return string.Join("  |  ", parts);
    }
}
