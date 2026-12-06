using Hanul.Sim.Campaign.People;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

public enum RumourAftermathChoice { KeepPrivate, AskForGoodWord, OfferTruce }

public readonly record struct RumourAftermath(int Person, int Region, int Rumour, RumourAftermathChoice Choice,
    bool WasPublic, bool Warm, bool Accepted, int Regard, int Repute);

public sealed record DiscussRumourAftermathCommand : SimCommand
{
    public required RumourAftermath Offer { get; init; }
}

public sealed partial class CampaignWorld
{
    private const int RumourAftermathDays = 90;

    public RumourAftermath? QuoteRumourAftermath(Character hero, Character other, RumourAftermathChoice choice)
    {
        int where = LocationOf(hero);
        if (!Enum.IsDefined(choice) || !IsHero(hero.Id) || IsHero(other.Id) || !CanDiscussRumour(hero)
            || !CanDiscussRumour(other) || where != LocationOf(other) || !HasTown(where)
            || hero.Faction >= 0 && other.Faction >= 0 && AtWar(hero.Faction, other.Faction)
            || SoulOf(other.Id) is not { } soul)
        {
            return null;
        }

        bool truce = choice == RumourAftermathChoice.OfferTruce;
        var kind = truce ? MemoryKind.NamedByRumourInvestigator : MemoryKind.ReputationDefended;
        Memory? record = RecentCorrection(soul, kind, hero.Id);
        // Older saves recorded the disclosure from the investigator's side only.
        if (record is null && truce && SoulOf(hero.Id) is { } investigator)
            record = RecentCorrection(investigator, MemoryKind.RumourNamed, other.Id);
        if (record is not { Value: var rumour })
            return null;
        if (soul.Memories.Any(memory => memory.Kind == MemoryKind.RumourAftermathDiscussed && memory.Other == hero.Id && memory.Value == rumour))
            return null;

        int opinion = OpinionOf(other, hero);
        bool warm = opinion >= 20;
        AiPersonality nature = PersonalityOf(other);
        bool accepted = choice switch
        {
            RumourAftermathChoice.AskForGoodWord => opinion >= 0,
            RumourAftermathChoice.OfferTruce => opinion >= -40
                && opinion + nature.Honor + nature.Compassion / 2 - nature.Vengefulness / 2 >= 0,
            _ => true,
        };
        int regard = accepted ? choice switch
        {
            RumourAftermathChoice.KeepPrivate => 7,
            RumourAftermathChoice.AskForGoodWord => 2,
            _ => 9,
        } : 0;
        regard = Math.Min(regard, 100 - other.RelationWith(hero.Id));
        int repute = accepted && choice == RumourAftermathChoice.AskForGoodWord
            ? Math.Min(7, MaxRepute - ReputeIn(hero.Id, where)) : 0;
        return new RumourAftermath(other.Id, where, rumour, choice,
            truce || RumourReportOf(hero.Id, rumour) is { Kind: MemoryKind.RumourNamed }, warm, accepted, regard, repute);
    }

    private Memory? RecentCorrection(Soul soul, MemoryKind kind, int other)
    {
        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = soul.Memories[i];
            if (memory.Kind == kind && memory.Other == other && Day - memory.Day <= RumourAftermathDays)
                return memory;
        }
        return null;
    }

    private bool CanDiscussRumour(Character person) =>
        AtRestForSaga(person) && !IsBusy(person) && !IsAsleep(person) && !Awaiting(person.Id)
        && ArmyById(person.Army) is not { IsAlive: true, State: ArmyState.Marching };

    private void DiscussRumourAftermath(DiscussRumourAftermathCommand command)
    {
        RumourAftermath offer = command.Offer;
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero || CharacterById(offer.Person) is not { } other
            || QuoteRumourAftermath(hero, other, offer.Choice) != offer)
        {
            return;
        }

        if (offer.Regard > 0)
            other.ChangeRelation(hero.Id, offer.Regard);
        if (offer.Repute > 0)
            AddRepute(hero, offer.Region, offer.Repute);
        SoulOf(other.Id)!.Remember(new Memory(Day, MemoryKind.RumourAftermathDiscussed, hero.Id, offer.Region, offer.Rumour));
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.RumourAftermathDiscussed, offer.Region, -1, -1, hero.Faction,
            hero.Id, other.Id, RumourAftermath: offer));
    }
}
