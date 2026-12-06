using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>How a comrade interprets the division of the army's spoils.</summary>
public readonly record struct SpoilsReaction(int Witness, MemoryKind Kind, int Regard);

public sealed partial class CampaignWorld
{
    private const int SpoilsRegardDays = 90;

    /// <summary>Only comrades who fought in the most recent victory and still ride with the army judge the choice.</summary>
    public IEnumerable<SpoilsReaction> SpoilsReactions(SpoilsShareQuote quote)
    {
        if ((uint)quote.Revel >= (uint)RevelDefs.Count || ArmyById(quote.Pool.Army) is not { } army)
            yield break;

        int kept = RevelDefs[quote.Revel].Keep;
        if (kept is > 25 and < 70)
            yield break;

        foreach (Character person in _people)
        {
            if (!person.IsAlive || person.Id == army.General || SoulOf(person.Id) is not { } soul
                || (soul.Officer != army.Id && !(person.Post == CharacterPost.Companion && person.Follows == army.General))
                || !soul.Memories.Any(memory => memory.Kind == MemoryKind.FoughtBeside && memory.Other == army.General
                    && memory.Value == 1 && memory.Day == quote.Pool.Day))
            {
                continue;
            }

            AiPersonality nature = PersonalityOf(person);
            int inclination = (nature.Compassion + nature.Honor) / 2 - soul.FacetOf(Facet.Ambition);
            int regard = kept <= 25 ? 4 + inclination / 12 : -4 - inclination / 12;
            if (regard == 0)
                continue;

            MemoryKind kind = kept <= 25
                ? regard > 0 ? MemoryKind.SpoilsCaredForTroops : MemoryKind.SpoilsSpentTooFreely
                : regard > 0 ? MemoryKind.SpoilsKeptAuthority : MemoryKind.SpoilsKeptTooMuch;
            yield return new SpoilsReaction(person.Id, kind, Math.Clamp(regard, -10, 10));
        }
    }

    public Memory? RememberedSpoils(int witness, int general)
    {
        if (SoulOf(witness) is not { } soul)
            return null;

        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = soul.Memories[i];
            if (Day - memory.Day > SpoilsRegardDays)
                break;

            if (memory.Other == general && IsSpoilsImpression(memory.Kind))
                return memory;
        }

        return null;
    }

    private static bool IsSpoilsImpression(MemoryKind kind) => kind is MemoryKind.SpoilsCaredForTroops
        or MemoryKind.SpoilsKeptAuthority or MemoryKind.SpoilsSpentTooFreely or MemoryKind.SpoilsKeptTooMuch;
}
