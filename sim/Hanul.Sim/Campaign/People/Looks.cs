namespace Hanul.Sim.Campaign.People;

/// <summary>
/// One feature of a face that is passed down: the sim keeps two alleles of each and the client draws what they show.
/// The sim does not know what a variant looks like; the face tables in the client map variants to parts and colours.
/// </summary>
public enum LookGene : byte
{
    /// <summary>Skin tone along the culture's ramp; the two copies blend.</summary>
    Skin,

    HairColour,

    EyeColour,

    /// <summary>Face shape (round, oval, square jaw, pointed chin, broad).</summary>
    Face,

    /// <summary>Eye shape.</summary>
    Eyes,

    Brows,

    Nose,

    Mouth,

    /// <summary>Hair style; read against the person's sex.</summary>
    Hair,

    /// <summary>Beard style; shown only on grown men, carried by everybody.</summary>
    Beard,

    /// <summary>A family mark: freckles, a mole, rosy cheeks, a white lock, or nothing.</summary>
    Mark,

    /// <summary>A keepsake worn by habit: an earring, a hairpin, a headband, or nothing.</summary>
    Trinket,
}

/// <summary>
/// The face genome (용모): two alleles of every <see cref="LookGene"/>, one from each parent. An allele is a byte whose
/// top two bits are its dominance and low six bits the variant; the more dominant copy shows, ties show the lower
/// variant, and skin blends both. Kin therefore share features, and a recessive look can skip a generation.
/// </summary>
public sealed class Looks
{
    public const int GeneCount = 12;

    public const int VariantCount = 64;

    /// <summary>Dominance given to features a player picks for a hero: both copies are the same, so it always shows.</summary>
    public const int ChosenDominance = 2;

    private readonly byte[] _alleles = new byte[GeneCount * 2];

    /// <summary>Allele <paramref name="copy"/> (0 from the father, 1 from the mother) of a gene.</summary>
    public byte Allele(LookGene gene, int copy) => _alleles[(int)gene * 2 + (copy & 1)];

    public void SetAllele(LookGene gene, int copy, byte value) => _alleles[(int)gene * 2 + (copy & 1)] = value;

    /// <summary>Both copies set to the variant with the given dominance.</summary>
    public void SetBoth(LookGene gene, int variant, int dominance = ChosenDominance)
    {
        byte value = Make(variant, dominance);
        SetAllele(gene, 0, value);
        SetAllele(gene, 1, value);
    }

    /// <summary>The variant the gene shows, 0..63.</summary>
    public int Shown(LookGene gene)
    {
        byte a = Allele(gene, 0);
        byte b = Allele(gene, 1);
        if (gene == LookGene.Skin)
        {
            return (Variant(a) + Variant(b)) / 2;
        }

        int da = Dominance(a);
        int db = Dominance(b);
        if (da != db)
        {
            return Variant(da > db ? a : b);
        }

        return Math.Min(Variant(a), Variant(b));
    }

    /// <summary>The variant carried in a copy that does not show (equal to <see cref="Shown"/> for a pure gene).</summary>
    public int Hidden(LookGene gene)
    {
        int shown = Shown(gene);
        int a = Variant(Allele(gene, 0));
        return a == shown ? Variant(Allele(gene, 1)) : a;
    }

    public void CopyFrom(Looks other)
    {
        ArgumentNullException.ThrowIfNull(other);
        Array.Copy(other._alleles, _alleles, _alleles.Length);
    }

    /// <summary>How many genes show the same variant in both faces; kin share more than strangers.</summary>
    public int Shared(Looks other)
    {
        ArgumentNullException.ThrowIfNull(other);
        int same = 0;
        for (int g = 0; g < GeneCount; g++)
        {
            if (Shown((LookGene)g) == other.Shown((LookGene)g))
            {
                same++;
            }
        }

        return same;
    }

    public static byte Make(int variant, int dominance) => (byte)(((dominance & 3) << 6) | (variant & (VariantCount - 1)));

    public static int Variant(byte allele) => allele & (VariantCount - 1);

    public static int Dominance(byte allele) => allele >> 6;
}
