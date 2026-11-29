using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// The player's tally of achievements across every campaign they play: it reads the chronicle events as they come,
/// counts the ones each achievement names and reports those that reach their count. It is meta state kept by the
/// client beside the settings, never part of a world, so it neither hashes nor saves with a campaign.
/// </summary>
public sealed class AchievementLedger
{
    /// <summary>Most silver unlocked achievements may add to a new hero's purse.</summary>
    public const int MaxSilverBonus = 300;

    private readonly AchievementDef[] _defs;
    private readonly CampaignEventKind[] _kinds;
    private readonly int[] _counts;
    private readonly bool[] _unlocked;

    public AchievementLedger(ContentDatabase content)
    {
        ArgumentNullException.ThrowIfNull(content);
        _defs = content.Achievements.ToArray();
        _kinds = new CampaignEventKind[_defs.Length];
        for (int i = 0; i < _defs.Length; i++)
        {
            _kinds[i] = Enum.Parse<CampaignEventKind>(_defs[i].Event);
        }

        _counts = new int[_defs.Length];
        _unlocked = new bool[_defs.Length];
    }

    /// <summary>Every achievement, in id order.</summary>
    public IReadOnlyList<AchievementDef> All => _defs;

    public int UnlockedCount => _unlocked.Count(u => u);

    public bool IsUnlocked(int index) => _unlocked[index];

    /// <summary>How far the achievement has come, never past its count.</summary>
    public int Progress(int index) => Math.Min(_counts[index], _defs[index].Count);

    /// <summary>Silver the unlocked achievements add to a new hero's purse, capped at <see cref="MaxSilverBonus"/>.</summary>
    public int SilverBonus
    {
        get
        {
            int sum = 0;
            for (int i = 0; i < _defs.Length; i++)
            {
                if (_unlocked[i])
                {
                    sum += _defs[i].Silver;
                }
            }

            return Math.Min(sum, MaxSilverBonus);
        }
    }

    /// <summary>
    /// Counts the events that belong to the player (the hero <paramref name="hero"/>, -1 for none, or the court
    /// <paramref name="court"/>, -1 for none) and returns the achievements they unlocked just now, in id order.
    /// </summary>
    public List<AchievementDef> Observe(IEnumerable<CampaignEvent> events, int hero, int court)
    {
        ArgumentNullException.ThrowIfNull(events);
        var unlocked = new List<AchievementDef>();
        foreach (CampaignEvent e in events)
        {
            for (int i = 0; i < _defs.Length; i++)
            {
                if (_unlocked[i] || _kinds[i] != e.Kind || !Counts(_defs[i], e, hero, court))
                {
                    continue;
                }

                _counts[i]++;
                if (_counts[i] >= _defs[i].Count)
                {
                    _unlocked[i] = true;
                    unlocked.Add(_defs[i]);
                }
            }
        }

        unlocked.Sort((a, b) => a.Id.CompareTo(b.Id));
        return unlocked;
    }

    /// <summary>The tally as (id, count, unlocked) rows for the client to write down.</summary>
    public IEnumerable<(string Id, int Count, bool Unlocked)> Export()
    {
        for (int i = 0; i < _defs.Length; i++)
        {
            if (_counts[i] > 0 || _unlocked[i])
            {
                yield return (_defs[i].Id.ToString(), _counts[i], _unlocked[i]);
            }
        }
    }

    /// <summary>Takes back a row written by <see cref="Export"/>; rows for achievements no longer in the content are ignored.</summary>
    public void Restore(string id, int count, bool unlocked)
    {
        for (int i = 0; i < _defs.Length; i++)
        {
            if (_defs[i].Id.ToString() == id)
            {
                _counts[i] = Math.Max(0, count);
                _unlocked[i] = unlocked || _counts[i] >= _defs[i].Count;
                return;
            }
        }
    }

    private static bool Counts(AchievementDef def, CampaignEvent e, int hero, int court)
    {
        if (def.Value is { } value && e.Value != value)
        {
            return false;
        }

        return def.Subject switch
        {
            AchievementSubject.Hero => hero >= 0 && e.CharacterA == hero,
            AchievementSubject.HeroSecond => hero >= 0 && e.CharacterB == hero,
            _ => court >= 0 && e.Faction == court,
        };
    }
}
