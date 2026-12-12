namespace Hanul.Shared.Presentation;

/// <summary>A displayed first-manor recommendation belongs to one hero, command authority and region.</summary>
public readonly record struct NextUpManorOffer(int HeroId, int PlayerId, int RegionId)
{
    public static NextUpManorOffer? Create(int heroId, int playerId, int regionId, bool hasManor, string? obstacle) =>
        heroId >= 0 && regionId >= 0 && !hasManor && obstacle is null
            ? new NextUpManorOffer(heroId, playerId, regionId)
            : null;

    public string Identity => $"found-manor:{HeroId}:{PlayerId}:{RegionId}";

    public bool Matches(NextUpManorOffer? current) => current is { } offer && this == offer;
}
