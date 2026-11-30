using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// The ways of a culture (문화): every court keeps a handful of traditions, starting with those of its culture, and its
/// ruler spends renown to adopt more as the court's age opens slots (an age opens once the court has learned enough
/// doctrines). A tradition's effects act like a doctrine's on every court that keeps it. A court also comes to accept
/// the foreign cultures it rules, month by month while it holds their land: the unrest a foreign region feels fades
/// with that acceptance, and a culture fully accepted is ruled like a sister of the court's own.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Days between the steps of acceptance and the ages.</summary>
    public const int CultureMonth = 30;

    /// <summary>Acceptance (0 to this) a court has of a culture once it is fully at home among it.</summary>
    public const int FullAcceptance = 100;

    /// <summary>Acceptance a month a court gains of a culture it rules, before its regions and its acceptance stat.</summary>
    public const int AcceptanceGain = 2;

    /// <summary>Most a court gains each month toward a culture from governors born to it, one per such governor.</summary>
    public const int KinGovernorGain = 2;

    /// <summary>Order a held region of another culture loses with no acceptance, and gains once fully accepted.</summary>
    public const int ForeignCultureOrder = -10;

    public const int AcceptedCultureOrder = 5;

    private AgeDef[] _ageDefs = Array.Empty<AgeDef>();
    private TraditionDef[] _traditionDefs = Array.Empty<TraditionDef>();
    private ContentId[] _cultureIds = Array.Empty<ContentId>();
    private readonly Dictionary<ContentId, int> _traditionIndex = new();
    private readonly Dictionary<ContentId, int> _cultureSlot = new();

    // Per court: the traditions it keeps (ascending), its age, and its acceptance of every culture (by _cultureIds).
    private List<int>[] _courtTraditions = Array.Empty<List<int>>();
    private int[] _courtAge = Array.Empty<int>();
    private int[][] _acceptance = Array.Empty<int[]>();

    public IReadOnlyList<AgeDef> AgeList => _ageDefs;

    public IReadOnlyList<TraditionDef> TraditionList => _traditionDefs;

    public int TraditionIndexOf(ContentId id) => _traditionIndex.TryGetValue(id, out int i) ? i : -1;

    /// <summary>The traditions the court keeps, as indexes into <see cref="TraditionList"/> in ascending order.</summary>
    public IReadOnlyList<int> TraditionsOf(int faction) => ValidFaction(faction) && faction < _courtTraditions.Length ? _courtTraditions[faction] : Array.Empty<int>();

    public bool Keeps(int faction, int tradition) => TraditionsOf(faction).Contains(tradition);

    /// <summary>The age the court has reached (0 the first), as last counted at the turn of a culture month.</summary>
    public int CultureAgeOf(int faction) => ValidFaction(faction) && faction < _courtAge.Length ? _courtAge[faction] : 0;

    /// <summary>The age the court's doctrines would put it in now.</summary>
    public int AgeEarnedBy(int faction)
    {
        if (_ageDefs.Length == 0 || !ValidFaction(faction) || faction >= _factionRealm.Length)
        {
            return 0;
        }

        int known = _factionRealm[faction].Doctrines.Count;
        int age = 0;
        while (age + 1 < _ageDefs.Length && known >= _ageDefs[age + 1].Doctrines)
        {
            age++;
        }

        return age;
    }

    /// <summary>Traditions the court may keep at its age.</summary>
    public int TraditionSlotsOf(int faction) => _ageDefs.Length == 0 ? 0 : _ageDefs[CultureAgeOf(faction)].Slots;

    /// <summary>How far the court has come to accept a culture: 0 strangers, <see cref="FullAcceptance"/> at home; its own culture always full.</summary>
    public int AcceptanceOf(int faction, ContentId culture)
    {
        if (!ValidFaction(faction))
        {
            return 0;
        }

        if (_factions[faction].Culture == culture)
        {
            return FullAcceptance;
        }

        return faction < _acceptance.Length && _cultureSlot.TryGetValue(culture, out int c) ? _acceptance[faction][c] : 0;
    }

    /// <summary>The cultures of the regions the court holds, other than its own, in ascending id order.</summary>
    public IReadOnlyList<ContentId> ForeignCulturesOf(int faction)
    {
        var found = new SortedSet<ContentId>();
        if (ValidFaction(faction))
        {
            for (int r = 0; r < _regions.Length; r++)
            {
                if (_regions[r].Owner == faction && !_sea[r] && _regionData[r].Culture != _factions[faction].Culture)
                {
                    found.Add(_regionData[r].Culture);
                }
            }
        }

        return found.ToList();
    }

    /// <summary>Why the court may not adopt the tradition now, or null when it may.</summary>
    public TraditionBlock? TraditionObstacle(int faction, int tradition)
    {
        if (!ValidFaction(faction) || tradition < 0 || tradition >= _traditionDefs.Length || RulerOf(faction) is not { } ruler)
        {
            return TraditionBlock.NoCourt;
        }

        TraditionDef def = _traditionDefs[tradition];
        if (Keeps(faction, tradition))
        {
            return TraditionBlock.Kept;
        }

        if (CultureAgeOf(faction) < def.NeedsAge)
        {
            return TraditionBlock.Age;
        }

        if (def.NeedsTerrain is { } ground && HeldOfTerrain(faction, ground) < def.NeedsCount)
        {
            return TraditionBlock.Ground;
        }

        if (TraditionsOf(faction).Count >= TraditionSlotsOf(faction))
        {
            return TraditionBlock.Slots;
        }

        return ruler.Fame < TraditionCostOf(faction, tradition) ? TraditionBlock.Renown : null;
    }

    /// <summary>Renown the tradition costs the court's ruler: its price, a quarter more for each tradition beyond the culture's own.</summary>
    public int TraditionCostOf(int faction, int tradition)
    {
        if (tradition < 0 || tradition >= _traditionDefs.Length || !ValidFaction(faction))
        {
            return 0;
        }

        int adopted = 0;
        IReadOnlyList<int> kept = TraditionsOf(faction);
        for (int i = 0; i < kept.Count; i++)
        {
            if (!_traditionDefs[kept[i]].StartCultures.Contains(_factions[faction].Culture))
            {
                adopted++;
            }
        }

        return _traditionDefs[tradition].Cost * (4 + adopted) / 4;
    }

    public int HeldOfTerrain(int faction, Terrain terrain)
    {
        int n = 0;
        for (int r = 0; r < _regions.Length; r++)
        {
            if (_regions[r].Owner == faction && !_sea[r] && _regionData[r].Terrain == terrain)
            {
                n++;
            }
        }

        return n;
    }

    // ---------------------------------------------------------------- setup

    private void InitCulture()
    {
        _ageDefs = _content.Ages.OrderBy(a => a.Order).ThenBy(a => a.Id).ToArray();
        _traditionDefs = _content.Traditions.OrderBy(t => t.Order).ThenBy(t => t.Id).ToArray();
        _cultureIds = _content.Cultures.Select(c => c.Id).OrderBy(c => c).ToArray();
        _traditionIndex.Clear();
        _cultureSlot.Clear();
        for (int t = 0; t < _traditionDefs.Length; t++)
        {
            _traditionIndex[_traditionDefs[t].Id] = t;
        }

        for (int c = 0; c < _cultureIds.Length; c++)
        {
            _cultureSlot[_cultureIds[c]] = c;
        }

        _courtTraditions = new List<int>[_factions.Length];
        _courtAge = new int[_factions.Length];
        _acceptance = new int[_factions.Length][];
        for (int f = 0; f < _factions.Length; f++)
        {
            _courtTraditions[f] = new List<int>();
            _acceptance[f] = new int[_cultureIds.Length];
            for (int t = 0; t < _traditionDefs.Length; t++)
            {
                if (_traditionDefs[t].StartCultures.Contains(_factions[f].Culture))
                {
                    _courtTraditions[f].Add(t);
                }
            }

            _courtAge[f] = AgeEarnedBy(f);
        }
    }

    // ---------------------------------------------------------------- commands

    private void AdoptTradition(AdoptTraditionCommand command)
    {
        int f = command.PlayerId;
        int t = TraditionIndexOf(command.Tradition);
        if (TraditionObstacle(f, t) is not null || RulerOf(f) is not { } ruler)
        {
            return;
        }

        int cost = TraditionCostOf(f, t);
        ruler.Fame -= cost;
        List<int> kept = _courtTraditions[f];
        int at = kept.BinarySearch(t);
        kept.Insert(~at, t);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.TraditionAdopted, CapitalOf(f), -1, -1, f, ruler.Id, Value: t, Amount: cost));
    }

    private void DropTradition(DropTraditionCommand command)
    {
        int f = command.PlayerId;
        int t = TraditionIndexOf(command.Tradition);
        if (!ValidFaction(f) || f >= _courtTraditions.Length || !_courtTraditions[f].Remove(t))
        {
            return;
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.TraditionDropped, CapitalOf(f), -1, -1, f, RulerOf(f)?.Id ?? -1, Value: t));
    }

    // ---------------------------------------------------------------- what the traditions add to the realm

    /// <summary>What the court's traditions add to a stat, for the realm (no ground) or a region of the given ground.</summary>
    private int CultureStat(int faction, RealmStat stat, Terrain? terrain, bool seat)
    {
        if (faction >= _courtTraditions.Length)
        {
            return 0;
        }

        List<int> kept = _courtTraditions[faction];
        int sum = 0;
        for (int i = 0; i < kept.Count; i++)
        {
            IReadOnlyList<RealmModifier> effects = _traditionDefs[kept[i]].Effects;
            for (int k = 0; k < effects.Count; k++)
            {
                RealmModifier m = effects[k];
                if (m.Stat == stat && (terrain is null ? m.Terrain is null && !m.Seat : (m.Terrain is null || m.Terrain == terrain) && (!m.Seat || seat)))
                {
                    sum += m.Value;
                }
            }
        }

        return sum;
    }

    /// <summary>Order a region feels from its culture under its holder: the court's own is at home, a foreign one less restless the more it is accepted.</summary>
    private int CultureOrder(int region)
    {
        int owner = _regions[region].Owner;
        ContentId culture = _regionData[region].Culture;
        if (_factions[owner].Culture == culture)
        {
            return 10;
        }

        int accepted = AcceptanceOf(owner, culture);
        return ForeignCultureOrder + (AcceptedCultureOrder - ForeignCultureOrder) * accepted / FullAcceptance;
    }

    // ---------------------------------------------------------------- the month

    private void CultureDaily()
    {
        if (_courtTraditions.Length == 0 || Day % CultureMonth != CultureMonth - 1)
        {
            return;
        }

        var held = new int[_cultureIds.Length];
        var kin = new int[_cultureIds.Length];
        var kinGoverned = new bool[_regions.Length];
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.IsAlive && person.Governs >= 0 && person.Governs < _regions.Length && person.Culture == _regionData[person.Governs].Culture)
            {
                kinGoverned[person.Governs] = true;
            }
        }

        for (int f = 0; f < _factions.Length; f++)
        {
            int age = AgeEarnedBy(f);
            if (age > _courtAge[f])
            {
                _courtAge[f] = age;
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.AgeReached, CapitalOf(f), -1, -1, f, RulerOf(f)?.Id ?? -1, Value: age));
            }

            if (RegionsHeld(f) == 0)
            {
                continue;
            }

            Array.Clear(held);
            Array.Clear(kin);
            for (int r = 0; r < _regions.Length; r++)
            {
                if (_regions[r].Owner == f && !_sea[r] && _cultureSlot.TryGetValue(_regionData[r].Culture, out int c))
                {
                    held[c]++;
                    if (kinGoverned[r])
                    {
                        kin[c]++;
                    }
                }
            }

            int speed = 100 + Math.Clamp(RealmStatOf(f, RealmStat.Acceptance), -50, 200);
            int[] accepted = _acceptance[f];
            for (int c = 0; c < _cultureIds.Length; c++)
            {
                if (_cultureIds[c] == _factions[f].Culture)
                {
                    continue;
                }

                int before = accepted[c];
                if (held[c] > 0)
                {
                    int gain = (AcceptanceGain + Math.Min(3, held[c] / 3) + Math.Min(KinGovernorGain, kin[c])) * speed / 100;
                    accepted[c] = Math.Min(FullAcceptance, before + Math.Max(1, gain));
                    if (before < FullAcceptance && accepted[c] == FullAcceptance)
                    {
                        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CultureAccepted, CapitalOf(f), -1, -1, f, RulerOf(f)?.Id ?? -1, Value: c));
                    }
                }
                else if (before > 0)
                {
                    accepted[c] = before - 1;
                }
            }
        }
    }

    /// <summary>Whether a region is governed by someone born to its own culture, which speeds its holder's acceptance of that culture.</summary>
    public bool GovernedByKin(int region) =>
        region >= 0 && region < _regions.Length && GovernorOf(region) is { } governor && governor.Culture == _regionData[region].Culture;

    /// <summary>The culture at an index of <see cref="CampaignEvent.Value"/> in a <see cref="CampaignEventKind.CultureAccepted"/> event.</summary>
    public ContentId CultureAt(int index) => index >= 0 && index < _cultureIds.Length ? _cultureIds[index] : default;

    internal void ForceAcceptance(int faction, ContentId culture, int value) => _acceptance[faction][_cultureSlot[culture]] = Math.Clamp(value, 0, FullAcceptance);

    /// <summary>Teaches the court doctrines it may learn (its own or shared, their needs met), in content order, until it knows <paramref name="count"/>.</summary>
    internal void ForceDoctrines(int faction, int count)
    {
        FactionRealm realm = _factionRealm[faction];
        bool added = true;
        while (realm.Doctrines.Count < count && added)
        {
            added = false;
            for (int d = 0; d < _doctrineDefs.Length && realm.Doctrines.Count < count; d++)
            {
                DoctrineDef def = _doctrineDefs[d];
                if (realm.Known[d] || realm.Researching == d || (def.Culture is { } culture && culture != _factions[faction].Culture)
                    || def.Requires.Any(need => !realm.Doctrines.Any(k => _doctrineDefs[k].Id == need)))
                {
                    continue;
                }

                realm.Known[d] = true;
                realm.Doctrines.Add(d);
                added = true;
            }
        }
    }

    // ---------------------------------------------------------------- snapshot

    private void WriteCultureHash(StateHasher hasher)
    {
        hasher.Add(_courtTraditions.Length);
        for (int f = 0; f < _courtTraditions.Length; f++)
        {
            hasher.Add(_courtAge[f]);
            hasher.Add(_courtTraditions[f].Count);
            for (int i = 0; i < _courtTraditions[f].Count; i++)
            {
                hasher.Add(_courtTraditions[f][i]);
            }

            for (int c = 0; c < _acceptance[f].Length; c++)
            {
                hasher.Add(_acceptance[f][c]);
            }
        }
    }

    private void SaveCulture(SimWriter writer)
    {
        writer.WriteInt32(_courtTraditions.Length);
        writer.WriteInt32(_traditionDefs.Length);
        writer.WriteInt32(_cultureIds.Length);
        for (int f = 0; f < _courtTraditions.Length; f++)
        {
            writer.WriteInt32(_courtAge[f]);
            writer.WriteInt32(_courtTraditions[f].Count);
            for (int i = 0; i < _courtTraditions[f].Count; i++)
            {
                writer.WriteInt32(_courtTraditions[f][i]);
            }

            for (int c = 0; c < _acceptance[f].Length; c++)
            {
                writer.WriteInt32(_acceptance[f][c]);
            }
        }
    }

    private void LoadCulture(SimReader reader)
    {
        int courts = reader.ReadInt32();
        int traditions = reader.ReadInt32();
        int cultures = reader.ReadInt32();
        if (courts != _courtTraditions.Length || traditions != _traditionDefs.Length || cultures != _cultureIds.Length)
        {
            throw new InvalidDataException("Snapshot's traditions do not match this content.");
        }

        for (int f = 0; f < courts; f++)
        {
            _courtAge[f] = reader.ReadInt32();
            int n = reader.ReadInt32();
            _courtTraditions[f].Clear();
            for (int i = 0; i < n; i++)
            {
                _courtTraditions[f].Add(reader.ReadInt32());
            }

            for (int c = 0; c < cultures; c++)
            {
                _acceptance[f][c] = reader.ReadInt32();
            }
        }
    }
}

/// <summary>Why a court may not adopt a tradition.</summary>
public enum TraditionBlock : byte
{
    NoCourt,
    Kept,
    Age,
    Ground,
    Slots,
    Renown,
}
