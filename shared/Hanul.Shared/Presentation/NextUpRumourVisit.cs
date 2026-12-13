namespace Hanul.Shared.Presentation;

/// <summary>A rumour investigation recommendation belongs to its original hero, rumour and town.</summary>
public readonly record struct NextUpRumourVisit(int HeroId, int RumourId, int Town)
{
    public static NextUpRumourVisit? Create(int heroId, int rumourId, int town, bool canRead) =>
        heroId >= 0 && rumourId >= 0 && town >= 0 && canRead
            ? new NextUpRumourVisit(heroId, rumourId, town)
            : null;

    public string Identity => $"rumour-visit:{HeroId}:{RumourId}:{Town}";

    public bool Matches(NextUpRumourVisit? current) => current is { } visit && this == visit;
}
