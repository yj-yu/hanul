namespace Hanul.Shared.Presentation;

/// <summary>A bounty recommendation belongs to the hero and town that supplied its offers.</summary>
public readonly record struct NextUpBanditTown(int HeroId, int Town)
{
    public static NextUpBanditTown? Create(int heroId, int town, bool walkingField, bool innOpen,
        bool awaitingBattle, bool autoResolvingBattle) =>
        heroId >= 0 && town >= 0 && !walkingField && !innOpen && !awaitingBattle && !autoResolvingBattle
            ? new NextUpBanditTown(heroId, town)
            : null;

    public string Identity => $"bandit-bounties:{HeroId}:{Town}";

    public bool Matches(NextUpBanditTown? current) => current is { } town && this == town;
}
