namespace Hanul.Shared.Presentation;

/// <summary>Classification of a chronicle row before applying the routine-news expansion preference.</summary>
public enum ChronicleRowKind
{
    Excluded,
    AlwaysVisible,
    Foldable,
}

public static class ChronicleRowFilter
{
    public static ChronicleRowKind Classify(int tab, int topic, bool ours, bool headline, bool matchesSearch, bool searching = false)
    {
        // Tabs: all, our news, then the four topics in ChronicleTopic order.
        bool matchesTab = tab switch
        {
            0 => true,
            1 => ours,
            _ => topic == tab - 2,
        };
        if (!matchesTab || !matchesSearch)
        {
            return ChronicleRowKind.Excluded;
        }

        // A search shows every matching line. Our news is also always expanded on its own tab.
        return headline || tab == 1 || searching ? ChronicleRowKind.AlwaysVisible : ChronicleRowKind.Foldable;
    }
}
