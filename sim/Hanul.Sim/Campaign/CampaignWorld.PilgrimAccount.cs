using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

public readonly record struct PilgrimAccountOffer(int Witness, int Region, int CompletedDay, int Lore);

public sealed record HearPilgrimAccountCommand : SimCommand
{
    public required PilgrimAccountOffer Offer { get; init; }
}

public sealed partial class CampaignWorld
{
    public const int PilgrimAccountHours = 1;
    public const int PilgrimAccountPractice = 1;
    private static readonly ContentId PilgrimAccountSkill = ContentId.Parse("core:skill/faith");

    /// <summary>The most recent supported pilgrim who finished here and is available to talk in person.</summary>
    public PilgrimAccountOffer? PilgrimAccountOf(Character hero)
    {
        if (!IsHero(hero.Id) || hero.Follows >= 0 || IsAsleep(hero) || LifeStateObstacle(hero) is not null
            || (hero.Army >= 0 && ArmyById(hero.Army) is not { IsAlive: true, State: ArmyState.Idle })
            || SoulOf(hero.Id) is not { } soul)
        {
            return null;
        }

        int here = LocationOf(hero);
        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = soul.Memories[i];
            if (memory.Region != here || memory.Kind is not (MemoryKind.PilgrimThanksReceived or MemoryKind.PilgrimLetterReceived)
                || CharacterById(memory.Other) is not { } pilgrim || !Mingles(pilgrim) || pilgrim.Region != here
                || IsAsleep(pilgrim) || IsBusy(pilgrim) || OpinionOf(pilgrim, hero) < -25
                || SoulOf(pilgrim.Id) is not { } traveler)
            {
                continue;
            }

            // The newer heard marker and the earlier receipt share the same FIFO memory.
            // The receipt cannot outlast the marker and reopen the same offer.
            if (soul.Memories.Any(m => m.Kind == MemoryKind.PilgrimAccountHeard && m.Other == pilgrim.Id))
            {
                continue;
            }

            MemoryKind completion = memory.Kind == MemoryKind.PilgrimLetterReceived ? MemoryKind.PilgrimLetterSent : MemoryKind.PilgrimThanked;
            if (!traveler.Memories.Any(m => m.Kind == completion && m.Other == hero.Id && m.Region == here && m.Day == memory.Day))
            {
                continue;
            }

            int faith = FaithOf(pilgrim);
            int lore = CreationMythOf(faith);
            if (lore >= 0 && PublicPilgrimageFaith(faith) && HolySitesOf(faith).Contains(here))
            {
                return new PilgrimAccountOffer(pilgrim.Id, here, memory.Day, lore);
            }
        }

        return null;
    }

    private void HearPilgrimAccount(HearPilgrimAccountCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero || PilgrimAccountOf(hero) != command.Offer)
        {
            return;
        }

        PilgrimAccountOffer offer = command.Offer;
        Character pilgrim = CharacterById(offer.Witness)!;
        if (!KnowsLore(offer.Lore, -1, hero.Id))
        {
            TeachLore(-1, hero.Id, offer.Lore, offer.Region);
        }

        Practise(hero, SkillIndex(PilgrimAccountSkill), PilgrimAccountPractice);
        Busy(hero, PilgrimAccountHours);
        Busy(pilgrim, PilgrimAccountHours);
        Soul patron = SoulOf(hero.Id)!;
        bool referral = patron.Memories.Any(memory => memory is { Kind: MemoryKind.PilgrimLetterReceived }
            && memory.Other == offer.Witness && memory.Region == offer.Region && memory.Day == offer.CompletedDay);
        patron.Remember(new Memory(Day, MemoryKind.PilgrimAccountHeard, pilgrim.Id, offer.Region, offer.Lore));
        RecordPilgrimAccount(hero, pilgrim, offer.Region, referral ? PilgrimAccountReception.Referral : PilgrimAccountReception.Thanks);
    }
}
