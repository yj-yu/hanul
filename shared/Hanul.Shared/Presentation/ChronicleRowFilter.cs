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
    public static ChronicleRowKind Classify(int tab, int topic, bool ours, bool headline, bool matchesSearch)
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

        // Our news is never folded, even when it is routine.
        return headline || tab == 1 ? ChronicleRowKind.AlwaysVisible : ChronicleRowKind.Foldable;
    }
}
