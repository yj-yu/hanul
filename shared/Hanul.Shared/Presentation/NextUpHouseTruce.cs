namespace Hanul.Shared.Presentation;

/// <summary>A house truce recommendation tied to the displayed representative, destination and evidence.</summary>
public readonly record struct NextUpHouseTruce(int Hero, int Here, int Person, int Region, int Ends,
    (int Region, int Day, int Source, int HeardIn)? Trail, int TravelTicks)
{
    public static bool CanOffer(int town, bool localInteraction, bool battlePending, bool autoResolving) =>
        town >= 0 && localInteraction && !battlePending && !autoResolving;

    /// <summary>Travel estimates may change without replacing the invitation itself.</summary>
    public bool Matches(NextUpHouseTruce current) =>
        Hero == current.Hero && Here == current.Here && Person == current.Person
        && Region == current.Region && Ends == current.Ends && Trail == current.Trail;

    public string Identity => $"house-truce:{Hero}:{Here}:{Person}:{Region}:{Ends}:"
        + (Trail is { } trail ? $"{trail.Region}:{trail.Day}:{trail.Source}:{trail.HeardIn}" : "local");
}
