using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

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

    /// <summary>Remarks kept for the screens; the oldest are forgotten.</summary>
    public const int MaxRemarks = 300;

    /// <summary>One in this many days a free person spends a stretch of it on a habit.</summary>
    public const int HabitOdds = 3;

    private const ulong TemperStream = 0x7E3B_E4A3_E17C_0A1DUL;
    private const ulong DayStream = 0xB5AD_4ECE_DA1C_E2A9UL;

    private readonly List<Remark> _remarks = new();
    private ReactionDef[] _reactionDefs = Array.Empty<ReactionDef>();
    private HabitDef[] _habitDefs = Array.Empty<HabitDef>();
    private int[][] _reactionsOf = Array.Empty<int[]>();
    private int[][] _habitsOfQuirk = Array.Empty<int[]>();

    private QuirkDef[] _quirkDefs = Array.Empty<QuirkDef>();
    private VoiceDef[] _voiceDefs = Array.Empty<VoiceDef>();
    private FacetDef?[] _facetDefs = new FacetDef?[Soul.FacetCount];
    private int[][] _quirkLikes = Array.Empty<int[]>();
    private int[][] _quirkDislikes = Array.Empty<int[]>();

    /// <summary>Quirks people may carry, in content order (souls name theirs by index).</summary>
    public IReadOnlyList<QuirkDef> QuirkList => _quirkDefs;

    /// <summary>Voices people may speak in, in content order (souls name theirs by index).</summary>
    public IReadOnlyList<VoiceDef> VoiceList => _voiceDefs;

    /// <summary>What people say when something happens to them, in content order.</summary>
    public IReadOnlyList<ReactionDef> ReactionList => _reactionDefs;

    /// <summary>Habits people fill their free hours with, in content order.</summary>
    public IReadOnlyList<HabitDef> HabitList => _habitDefs;

    /// <summary>What people have said aloud lately, oldest first, at most <see cref="MaxRemarks"/>.</summary>
    public IReadOnlyList<Remark> Remarks => _remarks;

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

        _reactionDefs = _content.Reactions.ToArray();
        _habitDefs = _content.Habits.ToArray();
        int kinds = Enum.GetValues<MemoryKind>().Length;
        _reactionsOf = new int[kinds][];
        for (int k = 0; k < kinds; k++)
        {
            MemoryKind kind = (MemoryKind)k;
            _reactionsOf[k] = Enumerable.Range(0, _reactionDefs.Length).Where(r =>
                _reactionDefs[r].Memory == kind
                || (kind == MemoryKind.MournedBattleDead && _reactionDefs[r].Memory == MemoryKind.Mourned)).ToArray();
        }

        _habitsOfQuirk = new int[_quirkDefs.Length][];
        for (int q = 0; q < _quirkDefs.Length; q++)
        {
            ContentId id = _quirkDefs[q].Id;
            _habitsOfQuirk[q] = Enumerable.Range(0, _habitDefs.Length).Where(h => _habitDefs[h].Quirk == id).ToArray();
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
        soul.Dread = DreadBaseline(person);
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
            int notable = -1;
            for (int m = from; m < soul.Memories.Count; m++)
            {
                Memory memory = soul.Memories[m];
                if (_reactionsOf.Length > (int)memory.Kind && _reactionsOf[(int)memory.Kind].Length > 0)
                {
                    notable = m;
                }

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
                    case MemoryKind.Mourned:
                    case MemoryKind.MournedBattleDead:
                        Drift(soul, Facet.Sociability, -1);
                        Drift(soul, Facet.Piety, 1);
                        break;
                    case MemoryKind.OutlivedFoe:
                        Drift(soul, Facet.Ambition, 1);
                        break;
                    case MemoryKind.PilgrimHelpReceived:
                        Drift(soul, Facet.Compassion, 1);
                        break;
                    case MemoryKind.PilgrimLetterSent:
                        Drift(soul, Facet.Honor, 1);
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
            if (notable >= 0 && i < _people.Count && _people[i].IsAlive)
            {
                React(_people[i], soul, soul.Memories[notable]);
            }
        }
    }

    /// <summary>A fresh random stream for one person on one day, so their small choices shift nobody else's.</summary>
    private DeterministicRandom DayRandom(int person, ulong salt) =>
        new(_soulSeed ^ DayStream ^ salt ^ ((ulong)(person + 1) * 0x9E37_79B9_7F4A_7C15UL) ^ ((ulong)(Day + 1) * 0xD6E8_FEB8_6659_FD93UL));

    /// <summary>The person says something about what just happened, as their temperament has them, and it eases or frets them.</summary>
    private void React(Character person, Soul soul, Memory memory)
    {
        int[] candidates = _reactionsOf[(int)memory.Kind];
        int total = 0;
        Span<int> weights = stackalloc int[candidates.Length];
        for (int c = 0; c < candidates.Length; c++)
        {
            weights[c] = ReactionWeight(_reactionDefs[candidates[c]], soul);
            total += weights[c];
        }

        if (total == 0)
        {
            return;
        }

        DeterministicRandom random = DayRandom(person.Id, 0x52);
        int roll = random.NextInt(total);
        for (int c = 0; c < candidates.Length; c++)
        {
            roll -= weights[c];
            if (roll < 0)
            {
                ReactionDef reaction = _reactionDefs[candidates[c]];
                _remarks.Add(new Remark(Day, person.Id, memory.Other, memory.Region, candidates[c]));
                if (_remarks.Count > MaxRemarks)
                {
                    _remarks.RemoveAt(0);
                }

                if (reaction.Stress != 0)
                {
                    AddStress(person, reaction.Stress);
                }

                return;
            }
        }
    }

    /// <summary>A reaction fits only a temperament meeting all its conditions, and one with conditions is three times as likely as a plain one.</summary>
    private static int ReactionWeight(ReactionDef reaction, Soul soul)
    {
        for (int f = 0; f < reaction.Facets.Count; f++)
        {
            if (!reaction.Facets[f].Holds(soul.FacetOf(reaction.Facets[f].Facet)))
            {
                return 0;
            }
        }

        return reaction.Weight * (reaction.Facets.Count > 0 ? 3 : 1);
    }

    /// <summary>Free people spend a stretch of the day on one of their habits, in id order.</summary>
    private void HabitsDaily()
    {
        if (_habitDefs.Length == 0)
        {
            return;
        }

        for (int i = 0; i < _souls.Count && i < _people.Count; i++)
        {
            Character person = _people[i];
            Soul soul = _souls[i];
            if (!person.IsAlive || person.HeldBy >= 0 || soul.Quirks.Count == 0 || IsHero(person.Id) || !person.IsAdultAt(Day, DaysPerYear))
            {
                continue;
            }

            DeterministicRandom random = DayRandom(person.Id, 0x48);
            if (random.NextInt(HabitOdds) != 0)
            {
                continue;
            }

            int quirk = soul.Quirks[random.NextInt(soul.Quirks.Count)];
            if (quirk >= _habitsOfQuirk.Length || _habitsOfQuirk[quirk].Length == 0)
            {
                continue;
            }

            int[] habits = _habitsOfQuirk[quirk];
            int pick = habits[random.NextInt(habits.Length)];
            HabitDef habit = _habitDefs[pick];
            if (habit.Silver > person.Silver)
            {
                continue;
            }

            person.Silver -= habit.Silver;
            soul.Habit = pick;
            soul.HabitDay = Day;
            if (habit.Stress != 0)
            {
                AddStress(person, habit.Stress);
            }
        }
    }

    /// <summary>The habit the person was seen at today or yesterday, or null.</summary>
    public HabitDef? HabitOf(Character person) =>
        SoulOf(person.Id) is { Habit: >= 0 } soul && soul.Habit < _habitDefs.Length && Day - soul.HabitDay <= 1 ? _habitDefs[soul.Habit] : null;

    /// <summary>Whether someone carries a quirk that loves this tag.</summary>
    public bool Loves(Character person, string tag)
    {
        if (SoulOf(person.Id) is not { } soul)
        {
            return false;
        }

        for (int i = 0; i < soul.Quirks.Count; i++)
        {
            if (soul.Quirks[i] < _quirkDefs.Length && _quirkDefs[soul.Quirks[i]].Likes.Contains(tag))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether two people both love one of the things a taste talk is about.</summary>
    private bool BothLove(TalkDef talk, Character a, Character b)
    {
        for (int i = 0; i < talk.Likes.Count; i++)
        {
            if (Loves(a, talk.Likes[i]) && Loves(b, talk.Likes[i]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether there is a taste talk two people could fall into.</summary>
    private bool HaveTasteTalk(Character a, Character b)
    {
        for (int t = 0; t < _talkDefs.Length; t++)
        {
            if (_talkDefs[t].Tone == TalkTone.Taste && BothLove(_talkDefs[t], a, b))
            {
                return true;
            }
        }

        return false;
    }

    private void WriteTemperHash(StateHasher hasher)
    {
        hasher.Add(_remarks.Count);
        for (int i = 0; i < _remarks.Count; i++)
        {
            Remark remark = _remarks[i];
            hasher.Add(remark.Day);
            hasher.Add(remark.Person);
            hasher.Add(remark.Other);
            hasher.Add(remark.Region);
            hasher.Add(remark.Reaction);
        }
    }

    private void SaveTemper(SimWriter writer)
    {
        writer.WriteInt32(_remarks.Count);
        for (int i = 0; i < _remarks.Count; i++)
        {
            Remark remark = _remarks[i];
            writer.WriteInt32(remark.Day);
            writer.WriteInt32(remark.Person);
            writer.WriteInt32(remark.Other);
            writer.WriteInt32(remark.Region);
            writer.WriteInt32(remark.Reaction);
        }
    }

    private void LoadTemper(SimReader reader)
    {
        _remarks.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            _remarks.Add(new Remark(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()));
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

    /// <summary>
    /// How the person weighs choices made for them by the AI, from facets, traits and wits. Cheap enough to read at every
    /// decision: nothing is stored, so it always follows the temperament as it drifts.
    /// </summary>
    public AiPersonality PersonalityOf(Character? person)
    {
        if (person is null || SoulOf(person.Id) is not { Tempered: true } soul)
        {
            return AiPersonality.Plain;
        }

        int courage = soul.FacetOf(Facet.Courage);
        int compassion = soul.FacetOf(Facet.Compassion);
        int ambition = soul.FacetOf(Facet.Ambition);
        int honor = soul.FacetOf(Facet.Honor);
        int curiosity = soul.FacetOf(Facet.Curiosity);
        int temperance = soul.FacetOf(Facet.Temperance);
        int sociability = soul.FacetOf(Facet.Sociability);
        int piety = soul.FacetOf(Facet.Piety);
        int T(CharacterTrait trait, int value) => person.HasTrait(trait) ? value : 0;
        return new AiPersonality(
            Boldness: Clamp(courage * 4 / 5 + ambition / 5 + T(CharacterTrait.Brave, 20) - T(CharacterTrait.Cautious, 20)),
            Compassion: Clamp(compassion + T(CharacterTrait.Kind, 15) - T(CharacterTrait.Cruel, 20)),
            Greed: Clamp(ambition / 2 - temperance / 3 - compassion / 5 + T(CharacterTrait.Greedy, 35)),
            Honor: Clamp(honor + T(CharacterTrait.Loyal, 15)),
            Rationality: Clamp(temperance / 2 + curiosity / 4 + (person.Wisdom - 50) / 2 - T(CharacterTrait.Stubborn, 15)),
            Sociability: Clamp(sociability + T(CharacterTrait.Charming, 15)),
            Vengefulness: Clamp(-compassion / 2 - temperance / 4 + honor / 5 + T(CharacterTrait.Stubborn, 20) + T(CharacterTrait.Cruel, 15)),
            Zeal: Clamp(piety + T(CharacterTrait.Pious, 15)),
            Energy: Clamp(ambition / 2 + curiosity / 4 - temperance / 8 + T(CharacterTrait.Ambitious, 20) + T(CharacterTrait.Wanderer, 10)));

        static int Clamp(int value) => Math.Clamp(value, -100, 100);
    }

    /// <summary>Dread worth being terrified of: someone fears another this much more than they are bold.</summary>
    public const int TerrifiedMargin = 60;

    /// <summary>Dread worth being cowed by: such a person joins a faction only when truly wronged.</summary>
    public const int IntimidatedMargin = 30;

    /// <summary>How much others fear the person, 0 to 100.</summary>
    public int DreadOf(Character? person) => person is not null && SoulOf(person.Id) is { } soul ? soul.Dread : 0;

    /// <summary>How far the person's dread outweighs the boldness of the one who might cross them; at or above <see cref="IntimidatedMargin"/> they are cowed.</summary>
    public int FearOf(Character subject, Character feared) => DreadOf(feared) - PersonalityOf(subject).Boldness;

    /// <summary>The dread a person's nature settles at when nothing is done to raise or spend it.</summary>
    public int DreadBaseline(Character person)
    {
        AiPersonality p = PersonalityOf(person);
        return Math.Clamp(Math.Max(0, -p.Compassion) / 3 + Math.Max(0, p.Vengefulness) / 5 + (person.HasTrait(CharacterTrait.Cruel) ? 20 : 0), 0, 70);
    }

    internal void AddDread(Character? person, int amount)
    {
        if (person is not null && SoulOf(person.Id) is { } soul)
        {
            soul.Dread = Math.Clamp(soul.Dread + amount, 0, 100);
        }
    }

    /// <summary>Every fourth day (by id) each person's dread creeps one point toward what their nature settles at.</summary>
    private void DreadDaily()
    {
        for (int i = (Day % 4 + 4) % 4; i < _souls.Count && i < _people.Count; i += 4)
        {
            Character person = _people[i];
            if (!person.IsAlive)
            {
                continue;
            }

            Soul soul = _souls[i];
            int baseline = DreadBaseline(person);
            soul.Dread += Math.Sign(baseline - soul.Dread);
        }
    }

    /// <summary>
    /// Stress from acting against one's nature, as the court or the player orders: a gentle or honourable soul plotting a
    /// killing, a peaceable one starting a war, a miser giving silver away.
    /// </summary>
    internal void AgainstNature(Character? person, NatureAct act)
    {
        if (person is null || !person.IsAlive)
        {
            return;
        }

        AiPersonality p = PersonalityOf(person);
        int stress = act switch
        {
            NatureAct.Murder => Math.Max(0, p.Compassion - 20) / 4 + Math.Max(0, p.Honor - 30) / 5,
            NatureAct.War => Math.Max(0, p.Compassion - 40) / 5 + Math.Max(0, -p.Boldness - 30) / 5,
            NatureAct.Gift => Math.Max(0, p.Greed - 40) / 6,
            NatureAct.Peace => Math.Max(0, p.Vengefulness - 50) / 5,
            _ => 0,
        };
        if (stress > 0)
        {
            AddStress(person, stress);
        }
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

/// <summary>Kinds of deeds a person's nature may rebel against.</summary>
internal enum NatureAct : byte
{
    Murder,
    War,
    Gift,
    Peace,
}
