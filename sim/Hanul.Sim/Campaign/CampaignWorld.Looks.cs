using Hanul.Sim.Campaign.People;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

// The face (용모): every person carries two alleles of each look gene, drawn fresh for the first generation and one
// from each parent for a child, with a rare mutation. The draws come from a stream of their own so that adding faces
// to the world moves no other system's dice.
public sealed partial class CampaignWorld
{
    /// <summary>Per mille chance that an inherited look allele is replaced by a fresh one.</summary>
    public const int LookMutationPerMille = 30;

    private const ulong LooksStream = 0xFACE_5EED_0B10_0D11UL;

    private DeterministicRandom? _looksRandom;

    private DeterministicRandom LooksRandom => _looksRandom ??= new DeterministicRandom(Seed ^ LooksStream);

    /// <summary>A face nobody passed down: every allele drawn fresh.</summary>
    private void FounderLooks(Character person)
    {
        for (int g = 0; g < Looks.GeneCount; g++)
        {
            for (int copy = 0; copy < 2; copy++)
            {
                person.Looks.SetAllele((LookGene)g, copy, FreshAllele());
            }
        }
    }

    /// <summary>A child's face: one allele of each gene from the father and one from the mother, now and then a new one.</summary>
    private void InheritLooks(Character child, Character father, Character mother)
    {
        DeterministicRandom random = LooksRandom;
        for (int g = 0; g < Looks.GeneCount; g++)
        {
            var gene = (LookGene)g;
            byte fromFather = father.Looks.Allele(gene, random.NextInt(2));
            byte fromMother = mother.Looks.Allele(gene, random.NextInt(2));
            if (random.NextInt(1000) < LookMutationPerMille)
            {
                fromFather = FreshAllele();
            }

            if (random.NextInt(1000) < LookMutationPerMille)
            {
                fromMother = FreshAllele();
            }

            child.Looks.SetAllele(gene, 0, fromFather);
            child.Looks.SetAllele(gene, 1, fromMother);
        }
    }

    /// <summary>A hero's face: drawn like anyone's, then the features the player picked set in both copies.</summary>
    private void ChosenLooks(Character person, IReadOnlyList<int>? chosen)
    {
        FounderLooks(person);
        if (chosen is null)
        {
            return;
        }

        for (int g = 0; g < Looks.GeneCount && g < chosen.Count; g++)
        {
            if (chosen[g] >= 0)
            {
                person.Looks.SetBoth((LookGene)g, chosen[g]);
            }
        }
    }

    private byte FreshAllele()
    {
        DeterministicRandom random = LooksRandom;
        int dominance = random.NextInt(4);
        return Looks.Make(random.NextInt(Looks.VariantCount), dominance);
    }

    // ---------------------------------------------------------------- state

    private void WriteLooksHash(StateHasher hasher)
    {
        RandomState state = LooksRandom.State;
        hasher.Add(state.S0);
        hasher.Add(state.S1);
        hasher.Add(state.S2);
        hasher.Add(state.S3);
        for (int i = 0; i < _people.Count; i++)
        {
            Looks looks = _people[i].Looks;
            for (int g = 0; g < Looks.GeneCount; g++)
            {
                hasher.Add(looks.Allele((LookGene)g, 0));
                hasher.Add(looks.Allele((LookGene)g, 1));
            }
        }
    }

    private void SaveLooks(SimWriter writer)
    {
        RandomState state = LooksRandom.State;
        writer.WriteUInt64(state.S0);
        writer.WriteUInt64(state.S1);
        writer.WriteUInt64(state.S2);
        writer.WriteUInt64(state.S3);
        for (int i = 0; i < _people.Count; i++)
        {
            Looks looks = _people[i].Looks;
            for (int g = 0; g < Looks.GeneCount; g++)
            {
                writer.WriteInt32(looks.Allele((LookGene)g, 0) | (looks.Allele((LookGene)g, 1) << 8));
            }
        }
    }

    private void LoadLooks(SimReader reader)
    {
        _looksRandom = DeterministicRandom.FromState(new RandomState(reader.ReadUInt64(), reader.ReadUInt64(), reader.ReadUInt64(), reader.ReadUInt64()));
        for (int i = 0; i < _people.Count; i++)
        {
            Looks looks = _people[i].Looks;
            for (int g = 0; g < Looks.GeneCount; g++)
            {
                int pair = reader.ReadInt32();
                looks.SetAllele((LookGene)g, 0, (byte)(pair & 0xFF));
                looks.SetAllele((LookGene)g, 1, (byte)((pair >> 8) & 0xFF));
            }
        }
    }
}
