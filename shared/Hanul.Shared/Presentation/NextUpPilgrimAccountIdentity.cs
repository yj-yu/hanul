using Hanul.Sim.Campaign;

namespace Hanul.Shared.Presentation;

/// <summary>Stable row identity for the exact pilgrim account offered to a hero.</summary>
public static class NextUpPilgrimAccountIdentity
{
    public static string For(int hero, PilgrimAccountOffer offer) =>
        FormattableString.Invariant($"pilgrim-account:{hero}:{offer.Witness}:{offer.Shrine}:{offer.CompletedDay}:{offer.Lore}:{offer.Meeting}");
}
