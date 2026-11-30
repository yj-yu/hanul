using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Temperament: everyone's eight facets, quirks and voice. They are drawn once, from the person's traits, their parents
/// and a stream of their own (so a new person never shifts anyone else's draws), and then drift a little with each thing
/// the person lives through. They decide who gets on with whom, which aims call to a person, who picks a quarrel or a
/// fight, and who rides out to war unasked.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Facet strength at which a person counts as plainly one way or the other.</summary>
    public const int MarkedFacet = 40;

    private const ulong TemperStream = 0x7E3B_E4A3_E17C_0A1DUL;

    private QuirkDef[] _quirkDefs = Array.Empty<QuirkDef>();
    private VoiceDef[] _voiceDefs = Array.Empty<VoiceDef>();
    private FacetDef?[] _facetDefs = new FacetDef?[Soul.FacetCount];
    private int[][] _quirkLikes = Array.Empty<int[]>();
    private int[][] _quirkDislikes = Array.Empty<int[]>();

    /// <summary>Quirks people may carry, in content order (souls name theirs by index).</summary>
    public IReadOnlyList<QuirkDef> QuirkList => _quirkDefs;

    /// <summary>Voices people may speak in, in content order (souls name theirs by index).</summary>
    public IReadOnlyList<VoiceDef> VoiceList => _voiceDefs;

    /// <summary>The names of a facet and its ends, or null when the content has none.</summary>
    public FacetDef? FacetName(Facet facet) => _facetDefs[(int)facet];

    private void InitTemperament()
    {
        _quirkDefs = _content.Quirks.ToArray();
        _voiceDefs = _content.Voices.ToArray();
        _facetDefs = new FacetDef?[Soul.FacetCount];
        foreach (FacetDef facet in _content.Facets)
        {
            if (Enum.TryParse(facet.Id.Name, ignoreCase: true, out Facet which))
            {
                _facetDefs[(int)which] = facet;
            }
        }

        // Tags become small numbers, in ascending order of the text, so a fit is a walk over two sorted arrays.
        var tags = new SortedSet<string>(StringComparer.Ordinal);
        foreach (QuirkDef quirk in _quirkDefs)
        {
            tags.UnionWith(quirk.Likes);
            tags.UnionWith(quirk.Dislikes);
        }

        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string tag in tags)
        {
            index[tag] = index.Count;
        }

        _quirkLikes = new int[_quirkDefs.Length][];
        _quirkDislikes = new int[_quirkDefs.Length][];
        for (int q = 0; q < _quirkDefs.Length; q++)
        {
            _quirkLikes[q] = _quirkDefs[q].Likes.Select(t => index[t]).Distinct().OrderBy(t => t).ToArray();
            _quirkDislikes[q] = _quirkDefs[q].Dislikes.Select(t => index[t]).Distinct().OrderBy(t => t).ToArray();
        }
    }

    /// <summary>Draws the temperament of everyone who has none yet, in id order.</summary>
    private void EnsureTemperaments()
    {
        for (int i = 0; i < _souls.Count && i < _people.Count; i++)
        {
            if (!_souls[i].Tempered)
            {
                Temper(_people[i], _souls[i]);
            }
        }
    }

    private void Temper(Character person, Soul soul)
    {
        var random = new DeterministicRandom(_soulSeed ^ TemperStream ^ ((ulong)(person.Id + 1) * 0x9E37_79B9_7F4A_7C15UL));
        Soul? father = ParentSoul(person.Father);
        Soul? mother = ParentSoul(person.Mother);
        Span<int> facets = stackalloc int[Soul.FacetCount];
        for (int f = 0; f < Soul.FacetCount; f++)
        {
            int own = random.NextInt(-40, 41) + random.NextInt(-20, 21);
            int parents = 0;
            int count = 0;
            if (father is not null)
            {
                parents += father.Facets[f];
                count++;
            }

            if (mother is not null)
            {
                parents += mother.Facets[f];
                count++;
            }

            facets[f] = count == 0 ? own : (own + parents / count) / 2;
        }

        Lean(person.TraitA, facets);
        if (person.TraitB != person.TraitA)
        {
            Lean(person.TraitB, facets);
        }

        // Quirks: now and then one of a parent's, the rest drawn by how well they suit the person.
        soul.Quirks.Clear();
        foreach (Soul? parent in new[] { father, mother })
        {
            if (parent is { Quirks.Count: > 0 } && random.NextInt(3) == 0)
            {
                int q = parent.Quirks[random.NextInt(parent.Quirks.Count)];
                if (q < _quirkDefs.Length && Fits(soul.Quirks, q))
                {
                    soul.Quirks.Add(q);
                }
            }
        }

        int want = random.NextInt(3) == 0 ? Soul.MaxQuirks : 2;
        int[] weights = new int[_quirkDefs.Length];
        while (soul.Quirks.Count < want && _quirkDefs.Length > 0)
        {
            int total = 0;
            for (int q = 0; q < _quirkDefs.Length; q++)
            {
                weights[q] = Fits(soul.Quirks, q) ? Suits(_quirkDefs[q].Facets, facets) : 0;
                total += weights[q];
            }

            if (total == 0)
            {
                break;
            }

            int roll = random.NextInt(total);
            for (int q = 0; q < _quirkDefs.Length; q++)
            {
                roll -= weights[q];
                if (roll < 0)
                {
                    soul.Quirks.Add(q);
                    break;
                }
            }
        }

        for (int i = 0; i < soul.Quirks.Count; i++)
        {
            foreach (FacetValue nudge in _quirkDefs[soul.Quirks[i]].Facets)
            {
                facets[(int)nudge.Facet] += nudge.Value / 2;
            }
        }

        for (int f = 0; f < Soul.FacetCount; f++)
        {
            soul.Facets[f] = (sbyte)Math.Clamp(facets[f], -100, 100);
        }

        soul.Voice = -1;
        if (_voiceDefs.Length > 0)
        {
            int total = 0;
            int[] lean = new int[_voiceDefs.Length];
            for (int v = 0; v < _voiceDefs.Length; v++)
            {
                int w = 12;
                foreach (FacetValue by in _voiceDefs[v].Facets)
                {
                    w += by.Value * soul.Facets[(int)by.Facet] / 20;
                }

                lean[v] = Math.Max(1, w);
                total += lean[v];
            }

            int roll = random.NextInt(total);
            for (int v = 0; v < _voiceDefs.Length; v++)
            {
                roll -= lean[v];
                if (roll < 0)
                {
                    soul.Voice = v;
                    break;
                }
            }
        }

        soul.Fresh = 0;
        soul.Tempered = true;
    }

    private Soul? ParentSoul(int id) => id >= 0 && id < _souls.Count && _souls[id].Tempered ? _souls[id] : null;

    /// <summary>How a cast of character leans the facets.</summary>
    private static void Lean(CharacterTrait trait, Span<int> facets)
    {
        switch (trait)
        {
            case CharacterTrait.Brave:
                facets[(int)Facet.Courage] += 35;
                break;
            case CharacterTrait.Cautious:
                facets[(int)Facet.Courage] -= 25;
                facets[(int)Facet.Temperance] += 15;
                break;
            case CharacterTrait.Loyal:
                facets[(int)Facet.Honor] += 35;
                break;
            case CharacterTrait.Ambitious:
                facets[(int)Facet.Ambition] += 35;
                break;
            case CharacterTrait.Greedy:
                facets[(int)Facet.Ambition] += 15;
                facets[(int)Facet.Compassion] -= 15;
                facets[(int)Facet.Temperance] -= 15;
                break;
            case CharacterTrait.Scholarly:
                facets[(int)Facet.Curiosity] += 30;
                facets[(int)Facet.Temperance] += 10;
                break;
            case CharacterTrait.Charming:
                facets[(int)Facet.Sociability] += 35;
                break;
            case CharacterTrait.Cruel:
                facets[(int)Facet.Compassion] -= 40;
                break;
            case CharacterTrait.Pious:
                facets[(int)Facet.Piety] += 40;
                break;
            case CharacterTrait.Wanderer:
                facets[(int)Facet.Curiosity] += 25;
                facets[(int)Facet.Sociability] -= 5;
                break;
            case CharacterTrait.Stubborn:
                facets[(int)Facet.Honor] += 10;
                facets[(int)Facet.Curiosity] -= 20;
                break;
            case CharacterTrait.Kind:
                facets[(int)Facet.Compassion] += 35;
                break;
        }
    }

    /// <summary>Whether a quirk can sit beside the ones already carried (not the same, nothing one loves the other hates).</summary>
    private bool Fits(List<int> carried, int quirk)
    {
        for (int i = 0; i < carried.Count; i++)
        {
            int other = carried[i];
            if (other == quirk || Shared(_quirkLikes[other], _quirkDislikes[quirk]) > 0 || Shared(_quirkDislikes[other], _quirkLikes[quirk]) > 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>How readily a person of these facets picks up a quirk that leans them so: those already leaning that way more.</summary>
    private static int Suits(IReadOnlyList<FacetValue> nudges, ReadOnlySpan<int> facets)
    {
        int w = 10;
        for (int i = 0; i < nudges.Count; i++)
        {
            w += Math.Sign(nudges[i].Value) * facets[(int)nudges[i].Facet] / 8;
        }

        return Math.Clamp(w, 1, 30);
    }

    private static int Shared(int[] a, int[] b)
    {
        int count = 0;
        int i = 0;
        int j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (a[i] == b[j])
            {
                count++;
                i++;
                j++;
            }
            else if (a[i] < b[j])
            {
                i++;
            }
            else
            {
                j++;
            }
        }

        return count;
    }

    // ---------------------------------------------------------------- drift and fit

    /// <summary>Works the day's fresh memories into everyone's temperament, in id order.</summary>
    private void TemperDaily()
    {
        for (int i = 0; i < _souls.Count; i++)
        {
            Soul soul = _souls[i];
            if (soul.Fresh <= 0)
            {
                continue;
            }

            int from = Math.Max(0, soul.Memories.Count - soul.Fresh);
            for (int m = from; m < soul.Memories.Count; m++)
            {
                Memory memory = soul.Memories[m];
                switch (memory.Kind)
                {
                    case MemoryKind.WonDuel:
                    case MemoryKind.BeatInBattle:
                        Drift(soul, Facet.Courage, 2);
                        Drift(soul, Facet.Ambition, 1);
                        break;
                    case MemoryKind.LostDuel:
                    case MemoryKind.BeatenInBattle:
                        Drift(soul, Facet.Courage, -2);
                        Drift(soul, Facet.Temperance, 1);
                        break;
                    case MemoryKind.FoughtBeside:
                        Drift(soul, Facet.Honor, 1);
                        Drift(soul, Facet.Sociability, 1);
                        break;
                    case MemoryKind.RodeWith:
                        Drift(soul, Facet.Courage, 1);
                        break;
                    case MemoryKind.Befriended:
                        Drift(soul, Facet.Sociability, 2);
                        Drift(soul, Facet.Compassion, 1);
                        break;
                    case MemoryKind.Quarrelled:
                        Drift(soul, Facet.Temperance, -1);
                        Drift(soul, Facet.Compassion, -1);
                        break;
                    case MemoryKind.SwornKin:
                        Drift(soul, Facet.Honor, 3);
                        break;
                    case MemoryKind.Wed:
                        Drift(soul, Facet.Honor, 1);
                        Drift(soul, Facet.Temperance, 1);
                        break;
                    case MemoryKind.TakenIn:
                        Drift(soul, Facet.Honor, 2);
                        break;
                    case MemoryKind.TurnedAway:
                        Drift(soul, Facet.Compassion, -2);
                        Drift(soul, Facet.Ambition, 1);
                        break;
                    case MemoryKind.SawWonder:
                        Drift(soul, Facet.Piety, 3);
                        Drift(soul, Facet.Curiosity, 1);
                        break;
                    case MemoryKind.Studied:
                    case MemoryKind.SawNewLand:
                        Drift(soul, Facet.Curiosity, 2);
                        break;
                    case MemoryKind.MadeFortune:
                        Drift(soul, Facet.Ambition, 1);
                        break;
                    case MemoryKind.GaveUp:
                        Drift(soul, Facet.Ambition, -2);
                        break;
                    case MemoryKind.LeftCourt:
                        Drift(soul, Facet.Honor, -2);
                        break;
                    case MemoryKind.CameHome:
                        Drift(soul, Facet.Curiosity, -1);
                        Drift(soul, Facet.Piety, 1);
                        break;
                    case MemoryKind.Met:
                        if (memory.Value > 8)
                        {
                            Drift(soul, Facet.Sociability, 1);
                        }

                        break;
                }
            }

            soul.Fresh = 0;
        }
    }

    private static void Drift(Soul soul, Facet facet, int by) =>
        soul.Facets[(int)facet] = (sbyte)Math.Clamp(soul.Facets[(int)facet] + by, -100, 100);

    /// <summary>
    /// How two temperaments sit together, -12 to 12: alike in what they are plainly like, at odds where one is plainly one
    /// way and the other the other, and the things they love and cannot stand.
    /// </summary>
    public int TemperFit(Character a, Character b)
    {
        if (SoulOf(a.Id) is not { Tempered: true } sa || SoulOf(b.Id) is not { Tempered: true } sb)
        {
            return 0;
        }

        int score = 0;
        for (int f = 0; f < Soul.FacetCount; f++)
        {
            int x = sa.Facets[f];
            int y = sb.Facets[f];
            if (Math.Abs(x) < MarkedFacet || Math.Abs(y) < MarkedFacet)
            {
                continue;
            }

            bool alike = (x > 0) == (y > 0);
            if (alike)
            {
                // Two who are both quick to anger, or both grasping, do not grow closer for it.
                bool clash = x < 0 && (Facet)f is Facet.Temperance or Facet.Compassion || x > 0 && (Facet)f == Facet.Ambition;
                score += clash ? -1 : 2;
            }
            else
            {
                score -= (Facet)f is Facet.Compassion or Facet.Honor ? 3 : 2;
            }
        }

        int likes = 0;
        int grates = 0;
        for (int i = 0; i < sa.Quirks.Count; i++)
        {
            int qa = sa.Quirks[i];
            for (int j = 0; j < sb.Quirks.Count; j++)
            {
                int qb = sb.Quirks[j];
                if (qa >= _quirkDefs.Length || qb >= _quirkDefs.Length)
                {
                    continue;
                }

                likes += qa == qb ? 2 : Shared(_quirkLikes[qa], _quirkLikes[qb]);
                grates += Shared(_quirkLikes[qa], _quirkDislikes[qb]) + Shared(_quirkDislikes[qa], _quirkLikes[qb]);
            }
        }

        score += Math.Min(likes, 3) * 2 - Math.Min(grates, 3) * 2;
        return Math.Clamp(score, -12, 12);
    }

    /// <summary>The things two people both love, as tags (for the people screens and talk).</summary>
    public IReadOnlyList<string> SharedLikes(Character a, Character b)
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        if (SoulOf(a.Id) is { } sa && SoulOf(b.Id) is { } sb)
        {
            foreach (int qa in sa.Quirks)
            {
                foreach (int qb in sb.Quirks)
                {
                    if (qa < _quirkDefs.Length && qb < _quirkDefs.Length)
                    {
                        found.UnionWith(_quirkDefs[qa].Likes.Intersect(_quirkDefs[qb].Likes));
                    }
                }
            }
        }

        return found.ToArray();
    }

    /// <summary>The facet the person is most plainly marked by, with its value, or null when nothing stands out.</summary>
    public (Facet Facet, int Value)? Strongest(Character person)
    {
        if (SoulOf(person.Id) is not { Tempered: true } soul)
        {
            return null;
        }

        int best = -1;
        for (int f = 0; f < Soul.FacetCount; f++)
        {
            if (Math.Abs(soul.Facets[f]) >= MarkedFacet && (best < 0 || Math.Abs(soul.Facets[f]) > Math.Abs(soul.Facets[best])))
            {
                best = f;
            }
        }

        return best < 0 ? null : ((Facet)best, soul.Facets[best]);
    }
}
