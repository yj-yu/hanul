using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>How hard the storyteller pushes: how often court events come and how soon a quiet court is tested.</summary>
public enum Storyteller : byte
{
    /// <summary>균형: the default pace.</summary>
    Balanced,

    /// <summary>잔잔: fewer events, gentler ones under strain, and outlaws never sent to break the calm.</summary>
    Gentle,

    /// <summary>혹독: more events, and a long calm is broken sooner.</summary>
    Harsh,
}

/// <summary>
/// 이야기꾼: paces each court's story by its tension. Tension (0..100) is read daily from the court's state: the
/// ruler's stress, the wars it fights and the ground it lost from its widest reach. A strained court is offered
/// relief (events whose tone is relief weigh triple, trouble half); a calm one is offered trouble, and a court that
/// has fought nobody for long enough has outlaws rise on its border.
/// </summary>
public sealed partial class CampaignWorld
{
    public const int HighTension = 60;

    public const int LowTension = 20;

    /// <summary>Quiet days after which a calm court is tested, for the balanced and harsh storytellers.</summary>
    public const int BalancedQuietDays = 48;

    public const int HarshQuietDays = 30;

    private Storyteller _storyteller;
    private int[] _tension = Array.Empty<int>();
    private int[] _quietDays = Array.Empty<int>();
    private int[] _peakRegions = Array.Empty<int>();

    public Storyteller StorytellerKind => _storyteller;

    /// <summary>The court's tension as last read, 0..100.</summary>
    public int TensionOf(int faction) => faction >= 0 && faction < _tension.Length ? _tension[faction] : 0;

    /// <summary>Days since the court last stood in a battle or was tested.</summary>
    public int QuietDaysOf(int faction) => faction >= 0 && faction < _quietDays.Length ? _quietDays[faction] : 0;

    internal void SetStoryteller(Storyteller storyteller) => _storyteller = storyteller;

    private void EnsureStoryTables()
    {
        if (_tension.Length != _factions.Length)
        {
            _tension = new int[_factions.Length];
            _quietDays = new int[_factions.Length];
            _peakRegions = new int[_factions.Length];
        }
    }

    private void StorytellerDaily()
    {
        EnsureStoryTables();
        var held = new int[_factions.Length];
        for (int r = 0; r < _regions.Length; r++)
        {
            if (ValidFaction(_regions[r].Owner))
            {
                held[_regions[r].Owner]++;
            }
        }

        var fighting = new bool[_factions.Length];
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (army.IsAlive && army.State == ArmyState.InBattle && ValidFaction(army.Faction))
            {
                fighting[army.Faction] = true;
            }
        }

        for (int f = 0; f < _factions.Length; f++)
        {
            _peakRegions[f] = Math.Max(_peakRegions[f], held[f]);
            _tension[f] = ReadTension(f, held[f]);
            _quietDays[f] = fighting[f] ? 0 : _quietDays[f] + 1;
            if (held[f] > 0 && RulerOf(f) is not null && _tension[f] <= LowTension && _quietDays[f] >= QuietLimit())
            {
                TestTheCalm(f);
            }
        }
    }

    private int QuietLimit() => _storyteller switch
    {
        Storyteller.Gentle => int.MaxValue,
        Storyteller.Harsh => HarshQuietDays,
        _ => BalancedQuietDays,
    };

    private int ReadTension(int f, int held)
    {
        Character? ruler = RulerOf(f);
        int stress = ruler is null ? 50 : ruler.Stress / 2;
        int wars = 0;
        for (int g = 0; g < _factions.Length; g++)
        {
            if (g != f && AtWar(f, g) && RulerOf(g) is not null)
            {
                wars++;
            }
        }

        int peak = _peakRegions[f];
        int loss = peak > 0 ? (peak - held) * 40 / peak : 0;
        return Math.Clamp(stress + 12 * Math.Min(wars, 3) + loss, 0, 100);
    }

    /// <summary>Outlaws rise in the court's emptiest held region with no army in it; the calm is reset either way.</summary>
    private void TestTheCalm(int f)
    {
        _quietDays[f] = 0;
        int pick = -1;
        for (int r = 0; r < _regions.Length; r++)
        {
            if (_regions[r].Owner != f || r == CapitalOf(f) || ArmyStandsIn(r))
            {
                continue;
            }

            if (pick < 0 || _regions[r].Recruits < _regions[pick].Recruits)
            {
                pick = r;
            }
        }

        if (pick < 0)
        {
            return;
        }

        Army? band = SpawnOutlaws(pick);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CalmBroken, pick, band?.Id ?? -1, -1, f, Value: _tension[f], Amount: band?.Strength ?? 0));
    }

    private bool ArmyStandsIn(int region)
    {
        for (int i = 0; i < _armies.Count; i++)
        {
            if (_armies[i].IsAlive && _armies[i].Node == region)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>One court in this many has an event on a given day, by storyteller and by how long the court has been quiet.</summary>
    internal int StoryOdds(int f)
    {
        int odds = _storyteller switch
        {
            Storyteller.Gentle => CourtEventOdds * 3 / 2,
            Storyteller.Harsh => CourtEventOdds * 2 / 3,
            _ => CourtEventOdds,
        };
        return QuietDaysOf(f) >= BalancedQuietDays / 2 ? Math.Max(2, odds / 2) : odds;
    }

    /// <summary>An event's weight at this court today: relief weighs triple under strain, trouble triple in a calm.</summary>
    internal int StoryWeight(int f, CourtEventDef def)
    {
        int tension = TensionOf(f);
        int weight = def.Weight;
        if (tension >= HighTension)
        {
            return def.Tone switch
            {
                CourtEventTone.Relief => weight * 3,
                CourtEventTone.Trouble => Math.Max(1, _storyteller == Storyteller.Harsh ? weight : weight / 2),
                _ => weight,
            };
        }

        if (tension <= LowTension)
        {
            return def.Tone switch
            {
                CourtEventTone.Trouble => weight * (_storyteller == Storyteller.Gentle ? 2 : 3),
                _ => weight,
            };
        }

        return weight;
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteStoryHash(StateHasher hasher)
    {
        hasher.Add((int)_storyteller);
        hasher.Add(_tension.Length);
        for (int f = 0; f < _tension.Length; f++)
        {
            hasher.Add(_tension[f]);
            hasher.Add(_quietDays[f]);
            hasher.Add(_peakRegions[f]);
        }
    }

    private void SaveStory(SimWriter writer)
    {
        writer.WriteInt32((int)_storyteller);
        writer.WriteInt32(_tension.Length);
        for (int f = 0; f < _tension.Length; f++)
        {
            writer.WriteInt32(_tension[f]);
            writer.WriteInt32(_quietDays[f]);
            writer.WriteInt32(_peakRegions[f]);
        }
    }

    private void LoadStory(SimReader reader)
    {
        _storyteller = (Storyteller)reader.ReadInt32();
        int n = reader.ReadInt32();
        _tension = new int[n];
        _quietDays = new int[n];
        _peakRegions = new int[n];
        for (int f = 0; f < n; f++)
        {
            _tension[f] = reader.ReadInt32();
            _quietDays[f] = reader.ReadInt32();
            _peakRegions[f] = reader.ReadInt32();
        }
    }
}
