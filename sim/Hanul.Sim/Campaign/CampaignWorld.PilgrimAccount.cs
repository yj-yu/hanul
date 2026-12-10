using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

public readonly record struct PilgrimAccountOffer(int Witness, int Shrine, int CompletedDay, int Lore, int Meeting);
public readonly record struct PilgrimPatronageLead(int Pilgrim, int Shrine, int Day, bool Arrived, bool Referral = false);

public sealed record HearPilgrimAccountCommand : SimCommand
{
    public required PilgrimAccountOffer Offer { get; init; }
}

public sealed partial class CampaignWorld
{
    public const int PilgrimAccountHours = 1;
    public const int PilgrimAccountPractice = 1;
    private const int PilgrimAccountTrust = 2;
    private static readonly ContentId PilgrimAccountSkill = ContentId.Parse("core:skill/faith");

    /// <summary>Sponsored journeys and unread accounts, based on what the patron has been told.</summary>
    public IEnumerable<PilgrimPatronageLead> PilgrimPatronageLeads(Character hero)
    {
        if (!IsHero(hero.Id) || !hero.IsAlive || SoulOf(hero.Id) is not { } patron)
            yield break;

        var seen = new HashSet<int>();
        foreach (var (receipt, pilgrim, _) in UnheardPilgrimAccounts(hero, patron))
        {
            if (seen.Add(pilgrim.Id))
                yield return new PilgrimPatronageLead(pilgrim.Id, receipt.Region, receipt.Day, Arrived: true,
                    Referral: receipt.Kind == MemoryKind.PilgrimLetterReceived);
        }

        for (int i = patron.Memories.Count - 1; i >= 0; i--)
        {
            Memory support = patron.Memories[i];
            if (support.Kind == MemoryKind.PilgrimHelpGiven && CharacterById(support.Other) is { } pilgrim
                && PilgrimDestination(pilgrim) is >= 0 and var shrine && shrine == support.Value
                && SoulOf(pilgrim.Id)?.TargetPerson == hero.Id && seen.Add(pilgrim.Id))
            {
                yield return new PilgrimPatronageLead(pilgrim.Id, shrine, support.Day, Arrived: false);
            }
        }
    }

    /// <summary>A supported pilgrim who completed the journey and can talk at the current meeting place.</summary>
    public PilgrimAccountOffer? PilgrimAccountOf(Character hero, int witness = -1)
    {
        if (!IsHero(hero.Id) || hero.Follows >= 0 || IsAsleep(hero) || LifeStateObstacle(hero) is not null
            || (hero.Army >= 0 && ArmyById(hero.Army) is not { IsAlive: true, State: ArmyState.Idle })
            || SoulOf(hero.Id) is not { } patron)
        {
            return null;
        }

        int here = LocationOf(hero);
        foreach (var (receipt, pilgrim, lore) in UnheardPilgrimAccounts(hero, patron))
        {
            if ((witness < 0 || witness == pilgrim.Id) && pilgrim.Region == here
                && Mingles(pilgrim) && !IsAsleep(pilgrim) && !IsBusy(pilgrim) && OpinionOf(pilgrim, hero) >= -25)
            {
                return new PilgrimAccountOffer(pilgrim.Id, receipt.Region, receipt.Day, lore, here);
            }
        }

        return null;
    }

    private IEnumerable<(Memory Receipt, Character Pilgrim, int Lore)> UnheardPilgrimAccounts(Character hero, Soul patron)
    {
        for (int i = patron.Memories.Count - 1; i >= 0; i--)
        {
            Memory receipt = patron.Memories[i];
            if (receipt.Kind is not (MemoryKind.PilgrimThanksReceived or MemoryKind.PilgrimLetterReceived)
                || CharacterById(receipt.Other) is not { IsAlive: true } pilgrim
                || SoulOf(pilgrim.Id) is not { } traveller
                || patron.Memories.Any(m => m.Kind == MemoryKind.PilgrimAccountHeard
                    && m.Other == pilgrim.Id && m.Day >= receipt.Day))
            {
                continue;
            }

            MemoryKind completion = receipt.Kind == MemoryKind.PilgrimLetterReceived ? MemoryKind.PilgrimLetterSent : MemoryKind.PilgrimThanked;
            if (!traveller.Memories.Any(m => m.Kind == completion && m.Other == hero.Id && m.Region == receipt.Region && m.Day == receipt.Day))
                continue;

            int faith = FaithOf(pilgrim);
            int lore = CreationMythOf(faith);
            if (lore >= 0 && PublicPilgrimageFaith(faith) && HolySitesOf(faith).Contains(receipt.Region))
                yield return (receipt, pilgrim, lore);
        }
    }

    private void HearPilgrimAccount(HearPilgrimAccountCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero || PilgrimAccountOf(hero, command.Offer.Witness) != command.Offer)
        {
            return;
        }

        PilgrimAccountOffer offer = command.Offer;
        Character pilgrim = CharacterById(offer.Witness)!;
        if (!KnowsLore(offer.Lore, -1, hero.Id))
        {
            TeachLore(-1, hero.Id, offer.Lore, offer.Meeting);
        }

        Practise(hero, SkillIndex(PilgrimAccountSkill), PilgrimAccountPractice);
        Busy(hero, PilgrimAccountHours);
        Busy(pilgrim, PilgrimAccountHours);
        Soul patron = SoulOf(hero.Id)!;
        bool referral = patron.Memories.Any(memory => memory is { Kind: MemoryKind.PilgrimLetterReceived }
            && memory.Other == offer.Witness && memory.Region == offer.Shrine && memory.Day == offer.CompletedDay);
        patron.Remember(new Memory(Day, MemoryKind.PilgrimAccountHeard, pilgrim.Id, offer.Meeting, offer.Lore));
        SoulOf(pilgrim.Id)!.Remember(new Memory(Day, MemoryKind.PilgrimAccountShared, hero.Id, offer.Meeting, offer.Shrine));
        pilgrim.ChangeRelation(hero.Id, PilgrimAccountTrust);
        RecordPilgrimAccount(hero, pilgrim, offer, referral ? PilgrimAccountReception.Referral : PilgrimAccountReception.Thanks);
    }
}
