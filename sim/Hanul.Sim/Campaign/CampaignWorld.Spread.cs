using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>A legend someone paid to have told about themselves, and the towns where it is told now.</summary>
public sealed class SpreadLegend
{
    public int Id { get; init; }

    public ContentId Kind { get; init; }

    /// <summary>Who the legend is about (the patron who paid for it).</summary>
    public int Subject { get; init; }

    /// <summary>The subject's house when it was first told, or -1.</summary>
    public int House { get; init; } = -1;

    /// <summary>Town where it was first told.</summary>
    public int Origin { get; init; }

    public int StartDay { get; init; }

    /// <summary>How hard it holds a town against another legend, fixed when it is first told.</summary>
    public int Strength { get; init; }

    /// <summary>Day it last reached a new town (or tried to).</summary>
    public int LastSpread { get; set; }

    /// <summary>Day it reached its last needed town, or -1 while it is still spreading.</summary>
    public int CompleteDay { get; set; } = -1;

    /// <summary>The towns where it is told now, in the order it reached them.</summary>
    public List<int> Regions { get; } = new();

    public bool Complete => CompleteDay >= 0;

    /// <summary>Spreading still: not yet complete and still told somewhere.</summary>
    public bool Spreading => !Complete && Regions.Count > 0;
}

/// <summary>
/// 퍼지는 전설 (after the spreading legends of the great dynasty games, in the world's own terms): a hero or a ruler
/// pays to have a legend told about themselves. It is first told where they stand and every few days reaches a town
/// next to one where it is told; a town keeps one legend, and a stronger one (by the subject's renown and the
/// patron's gift when it was first told) takes a town from a weaker one. While it lives in the land it pays its
/// subject renown and their house prestige each month, and once it reaches its number of towns it is complete: it pays
/// once more, stops spreading and stays in the chronicle. A legend that loses every town before it is complete is
/// forgotten. Nothing here draws from the world's random stream.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Days between the monthly payments of the legends.</summary>
    public const int LegendMonth = 30;

    /// <summary>Strength a legend needs over the one holding a town to take it.</summary>
    public const int LegendHold = 8;

    /// <summary>Most strength the subject's renown adds.</summary>
    public const int LegendFameStrength = 40;

    private readonly List<SpreadLegend> _spreadLegends = new();
    private int[] _legendAt = Array.Empty<int>();
    private LegendDef[]? _legendDefs;

    /// <summary>The kinds of legend, in id order.</summary>
    public IReadOnlyList<LegendDef> LegendDefs => _legendDefs ??= Content.Legends.ToArray();

    /// <summary>Every legend ever told, in the order told (an id is its index).</summary>
    public IReadOnlyList<SpreadLegend> SpreadLegends => _spreadLegends;

    /// <summary>The legend told in a town now, or null.</summary>
    public SpreadLegend? LegendAt(int region)
    {
        EnsureLegendMap();
        return region >= 0 && region < _legendAt.Length && _legendAt[region] >= 0 ? _spreadLegends[_legendAt[region]] : null;
    }

    /// <summary>The definition of a told legend.</summary>
    public LegendDef LegendDefOf(SpreadLegend legend)
    {
        ArgumentNullException.ThrowIfNull(legend);
        return LegendDefs[LegendIndexOf(legend.Kind)];
    }

    /// <summary>Index of a legend kind in <see cref="LegendDefs"/>, or -1.</summary>
    public int LegendIndexOf(ContentId id)
    {
        for (int i = 0; i < LegendDefs.Count; i++)
        {
            if (LegendDefs[i].Id == id)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The legend about this person that is still spreading, or null.</summary>
    public SpreadLegend? SpreadingLegendOf(int person)
    {
        for (int i = 0; i < _spreadLegends.Count; i++)
        {
            if (_spreadLegends[i].Subject == person && _spreadLegends[i].Spreading)
            {
                return _spreadLegends[i];
            }
        }

        return null;
    }

    /// <summary>The strength a legend of this kind about this person would have, told today.</summary>
    public int LegendStrength(Character patron, LegendDef def)
    {
        ArgumentNullException.ThrowIfNull(patron);
        ArgumentNullException.ThrowIfNull(def);
        return def.Strength + Math.Min(LegendFameStrength, patron.Fame / 4) + EffectiveAbility(patron, AbilityOf(def.Ability)) / 4
            + TraditionLegendStrength(patron, def.Theme);
    }

    /// <summary>
    /// Why the person cannot have this legend told now ("fame", "house", "busy", "place", "silver"), or null when they
    /// can; <paramref name="purse"/> is the silver that would pay for it.
    /// </summary>
    public string? LegendObstacle(Character patron, LegendDef def, int purse)
    {
        ArgumentNullException.ThrowIfNull(patron);
        ArgumentNullException.ThrowIfNull(def);
        if (patron.Fame < def.MinFame)
        {
            return "fame";
        }

        if (def.Theme == LegendTheme.Lineage && HouseOf(patron) is null)
        {
            return "house";
        }

        if (SpreadingLegendOf(patron.Id) is not null)
        {
            return "busy";
        }

        if (LocationOf(patron) is < 0)
        {
            return "place";
        }

        return purse < def.Cost ? "silver" : null;
    }

    private void TellLegend(TellLegendCommand command)
    {
        int index = LegendIndexOf(command.Legend);
        if (index < 0)
        {
            return;
        }

        LegendDef def = LegendDefs[index];
        int heroId = HeroOf(command.PlayerId);
        if (heroId >= 0)
        {
            Character? hero = CharacterById(heroId);
            if (hero is { IsAlive: true } && IsHero(hero.Id) && LegendObstacle(hero, def, hero.Silver) is null)
            {
                hero.Silver -= def.Cost;
                StartLegend(hero, def, -1);
            }

            return;
        }

        int f = command.PlayerId;
        if (!ValidFaction(f) || CharacterById(_factions[f].Ruler) is not { IsAlive: true } ruler || LegendObstacle(ruler, def, _factions[f].Silver) is not null)
        {
            return;
        }

        _factions[f].Silver -= def.Cost;
        StartLegend(ruler, def, f);
    }

    /// <summary>The legend is first told where the patron stands (taking the town from any legend there).</summary>
    internal SpreadLegend StartLegend(Character patron, LegendDef def, int faction)
    {
        EnsureLegendMap();
        int origin = LocationOf(patron);
        var legend = new SpreadLegend
        {
            Id = _spreadLegends.Count,
            Kind = def.Id,
            Subject = patron.Id,
            House = patron.House,
            Origin = origin,
            StartDay = Day,
            Strength = LegendStrength(patron, def),
            LastSpread = Day,
        };
        _spreadLegends.Add(legend);
        TakeTown(legend, origin);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.LegendTold, origin, -1, -1, faction >= 0 ? faction : patron.Faction, patron.Id, Value: LegendIndexOf(def.Id), Amount: def.Cost));
        return legend;
    }

    private void TakeTown(SpreadLegend legend, int region)
    {
        int held = _legendAt[region];
        if (held >= 0 && held != legend.Id)
        {
            SpreadLegend other = _spreadLegends[held];
            other.Regions.Remove(region);
            Character? subject = CharacterById(legend.Subject);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.LegendDisplaced, region, -1, -1, subject?.Faction ?? -1, legend.Subject, other.Subject, Value: LegendIndexOf(legend.Kind), Amount: LegendIndexOf(other.Kind)));
        }

        _legendAt[region] = legend.Id;
        legend.Regions.Add(region);
    }

    private void EnsureLegendMap()
    {
        if (_legendAt.Length != _regions.Length)
        {
            _legendAt = new int[_regions.Length];
            Array.Fill(_legendAt, -1);
        }
    }

    private void LegendsDaily()
    {
        if (_spreadLegends.Count == 0)
        {
            return;
        }

        EnsureLegendMap();
        for (int i = 0; i < _spreadLegends.Count; i++)
        {
            SpreadLegend legend = _spreadLegends[i];
            LegendDef def = LegendDefOf(legend);
            if (!legend.Spreading || Day - legend.LastSpread < def.SpreadDays)
            {
                continue;
            }

            legend.LastSpread = Day;
            int next = NextTown(legend);
            if (next < 0)
            {
                continue;
            }

            TakeTown(legend, next);
            if (legend.Regions.Count >= def.Regions)
            {
                CompleteLegend(legend, def);
            }
        }

        if (Day % LegendMonth == 0)
        {
            PayLegends();
        }
    }

    /// <summary>The town the legend reaches next: an untold town beside one where it is told, else a weaker legend's, lowest index first; -1 for none.</summary>
    private int NextTown(SpreadLegend legend)
    {
        int best = -1;
        bool bestFree = false;
        for (int i = 0; i < legend.Regions.Count; i++)
        {
            foreach (int link in LinksOf(legend.Regions[i]))
            {
                int held = _legendAt[link];
                if (held == legend.Id)
                {
                    continue;
                }

                bool free = held < 0;
                if (!free && _spreadLegends[held].Strength + LegendHold > legend.Strength)
                {
                    continue;
                }

                if (best < 0 || (free && !bestFree) || (free == bestFree && link < best))
                {
                    best = link;
                    bestFree = free;
                }
            }
        }

        return best;
    }

    private void CompleteLegend(SpreadLegend legend, LegendDef def)
    {
        legend.CompleteDay = Day;
        Character? subject = CharacterById(legend.Subject);
        if (subject is { IsAlive: true })
        {
            subject.Fame += def.CompleteFame;
        }

        AddPrestige(HouseById(legend.House), def.CompletePrestige);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.LegendComplete, legend.Origin, -1, -1, subject?.Faction ?? -1, legend.Subject, Value: LegendIndexOf(def.Id), Amount: legend.Regions.Count));
    }

    private void PayLegends()
    {
        for (int i = 0; i < _spreadLegends.Count; i++)
        {
            SpreadLegend legend = _spreadLegends[i];
            int towns = legend.Regions.Count;
            if (towns == 0)
            {
                continue;
            }

            LegendDef def = LegendDefOf(legend);
            if (CharacterById(legend.Subject) is { IsAlive: true } subject)
            {
                if (def.FameEvery > 0)
                {
                    subject.Fame += towns / def.FameEvery;
                }

                if (def.Theme == LegendTheme.Wisdom)
                {
                    AddStress(subject, -2);
                }
            }

            if (def.PrestigeEvery > 0)
            {
                AddPrestige(HouseById(legend.House), towns / def.PrestigeEvery);
            }
        }
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteLegendSpreadHash(StateHasher hasher)
    {
        hasher.Add(_spreadLegends.Count);
        for (int i = 0; i < _spreadLegends.Count; i++)
        {
            SpreadLegend legend = _spreadLegends[i];
            hasher.Add(legend.Kind.Value);
            hasher.Add(legend.Subject);
            hasher.Add(legend.House);
            hasher.Add(legend.Origin);
            hasher.Add(legend.StartDay);
            hasher.Add(legend.Strength);
            hasher.Add(legend.LastSpread);
            hasher.Add(legend.CompleteDay);
            hasher.Add(legend.Regions.Count);
            for (int r = 0; r < legend.Regions.Count; r++)
            {
                hasher.Add(legend.Regions[r]);
            }
        }
    }

    private void SaveLegendSpread(SimWriter writer)
    {
        writer.WriteInt32(_spreadLegends.Count);
        for (int i = 0; i < _spreadLegends.Count; i++)
        {
            SpreadLegend legend = _spreadLegends[i];
            writer.WriteString(legend.Kind.Value);
            writer.WriteInt32(legend.Subject);
            writer.WriteInt32(legend.House);
            writer.WriteInt32(legend.Origin);
            writer.WriteInt32(legend.StartDay);
            writer.WriteInt32(legend.Strength);
            writer.WriteInt32(legend.LastSpread);
            writer.WriteInt32(legend.CompleteDay);
            writer.WriteInt32(legend.Regions.Count);
            for (int r = 0; r < legend.Regions.Count; r++)
            {
                writer.WriteInt32(legend.Regions[r]);
            }
        }
    }

    private void LoadLegendSpread(SimReader reader)
    {
        _spreadLegends.Clear();
        _legendAt = Array.Empty<int>();
        EnsureLegendMap();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            var legend = new SpreadLegend
            {
                Id = i,
                Kind = ContentId.Parse(reader.ReadString()),
                Subject = reader.ReadInt32(),
                House = reader.ReadInt32(),
                Origin = reader.ReadInt32(),
                StartDay = reader.ReadInt32(),
                Strength = reader.ReadInt32(),
                LastSpread = reader.ReadInt32(),
                CompleteDay = reader.ReadInt32(),
            };
            int regions = reader.ReadInt32();
            for (int r = 0; r < regions; r++)
            {
                int region = reader.ReadInt32();
                legend.Regions.Add(region);
                _legendAt[region] = i;
            }

            _spreadLegends.Add(legend);
        }
    }
}
