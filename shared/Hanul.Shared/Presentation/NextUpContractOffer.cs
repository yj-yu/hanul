namespace Hanul.Shared.Presentation;

/// <summary>A displayed invitation is tied to one captain, band and hiring court.</summary>
public readonly record struct NextUpContractOffer(int HeroId, int ArmyId, int FactionId)
{
    public static NextUpContractOffer? Create(int heroId, int armyId, int employer, int factionId, string? obstacle) =>
        heroId >= 0 && armyId >= 0 && employer < 0 && factionId >= 0 && obstacle is null
            ? new NextUpContractOffer(heroId, armyId, factionId)
            : null;

    public bool Matches(NextUpContractOffer? current) => current is { } offer && this == offer;
}
