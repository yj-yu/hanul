using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>A hidden spot of a town: a street tile a hero may search (a dead-end lane, steps by the water, a corner under the wall).</summary>
public readonly record struct TownSpot(int X, int Y, string Kind);

/// <summary>A played hero searches a hidden spot of the town they stand in, at tile (X, Y); what they find is an encounter of venue "hidden".</summary>
public sealed record SearchTownSpotCommand : SimCommand
{
    public required int Region { get; init; }

    public required int X { get; init; }

    public required int Y { get; init; }
}

/// <summary>
/// Hidden spots: every town keeps a few corners worth a look, drawn from its plan, and searching one opens a find from
/// content (many of them doors into the folktales). A searched spot stays bare for <see cref="SpotRenewDays"/> days.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Days a searched spot stays bare before it may hold something again.</summary>
    public const int SpotRenewDays = 24;

    private const ulong SecretStream = 0x5345435245545350UL;
    private const int SpotGap = 8;

    /// <summary>Searches kept: (region, x, y, day), in the order they were made.</summary>
    private List<(int Region, int X, int Y, int Day)> _townSearches = new();

    /// <summary>The hidden spots of a town, in a fixed order: dead-end lanes, steps by the water, corners under the wall; at least <see cref="SpotGap"/> tiles apart.</summary>
    public IReadOnlyList<TownSpot> TownSpotsOf(int region)
    {
        var spots = new List<TownSpot>();
        if (region < 0 || region >= _regions.Length || _sea[region])
        {
            return spots;
        }

        TownPlan plan = TownPlanOf(region);
        var found = new List<TownSpot>();
        for (int y = 1; y < plan.Height - 1; y++)
        {
            for (int x = 1; x < plan.Width - 1; x++)
            {
                if (SpotKind(plan, x, y) is { } kind)
                {
                    found.Add(new TownSpot(x, y, kind));
                }
            }
        }

        var rng = new DeterministicRandom(Seed ^ SecretStream ^ ((ulong)(region + 1) * 0x9E3779B97F4A7C15UL) ^ ((ulong)plan.Width << 40));
        for (int i = found.Count - 1; i > 0; i--)
        {
            int j = rng.NextInt(i + 1);
            (found[i], found[j]) = (found[j], found[i]);
        }

        int most = Math.Min(6, 2 + TownTier(region));
        foreach (TownSpot spot in found)
        {
            if (spots.Count >= most)
            {
                break;
            }

            bool far = true;
            foreach (TownSpot taken in spots)
            {
                if (Math.Abs(taken.X - spot.X) + Math.Abs(taken.Y - spot.Y) < SpotGap)
                {
                    far = false;
                    break;
                }
            }

            if (far && Math.Abs(spot.X - plan.CenterX) + Math.Abs(spot.Y - plan.CenterY) >= 4)
            {
                spots.Add(spot);
            }
        }

        return spots;
    }

    private static string? SpotKind(TownPlan plan, int x, int y)
    {
        TownTile tile = plan[x, y];
        if (tile is not (TownTile.Road or TownTile.Lane))
        {
            return null;
        }

        int streets = 0;
        bool water = false;
        bool wall = false;
        foreach ((int dx, int dy) in Around)
        {
            TownTile next = plan[x + dx, y + dy];
            streets += TownPlan.IsStreet(next) ? 1 : 0;
            water |= next == TownTile.Water;
            wall |= next is TownTile.Wall or TownTile.Tower;
        }

        if (tile == TownTile.Lane && streets == 1)
        {
            return "lane";
        }

        return water ? "water" : wall ? "wall" : null;
    }

    private static readonly (int, int)[] Around = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    /// <summary>The day the spot was last searched, or -1.</summary>
    public int TownSpotSearchedOn(int region, int x, int y)
    {
        for (int i = _townSearches.Count - 1; i >= 0; i--)
        {
            (int r, int sx, int sy, int day) = _townSearches[i];
            if (r == region && sx == x && sy == y)
            {
                return day;
            }
        }

        return -1;
    }

    /// <summary>Whether the spot holds something to find now (it was never searched, or long enough ago).</summary>
    public bool TownSpotFresh(int region, int x, int y)
    {
        int day = TownSpotSearchedOn(region, x, y);
        return day < 0 || Day - day >= SpotRenewDays;
    }

    /// <summary>Why the hero cannot search the spot now (null when they can): "self", "place", "spot", "searched", or a life state.</summary>
    public string? TownSpotObstacle(Character hero, int region, int x, int y)
    {
        if (!IsHero(hero.Id))
        {
            return "self";
        }

        string? state = LifeStateObstacle(hero);
        if (state is not null and not "busy")
        {
            return state;
        }

        if (LocationOf(hero) != region)
        {
            return "place";
        }

        bool listed = false;
        foreach (TownSpot spot in TownSpotsOf(region))
        {
            listed |= spot.X == x && spot.Y == y;
        }

        if (!listed)
        {
            return "spot";
        }

        return TownSpotFresh(region, x, y) ? null : "searched";
    }

    private void SearchTownSpot(SearchTownSpotCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || TownSpotObstacle(hero, command.Region, command.X, command.Y) is not null)
        {
            return;
        }

        _townSearches.RemoveAll(s => Day - s.Day >= SpotRenewDays || (s.Region == command.Region && s.X == command.X && s.Y == command.Y));
        _townSearches.Add((command.Region, command.X, command.Y, Day));
        DrawEncounter(hero, "hidden", command.Region);
    }

    private void WriteTownSearchHash(StateHasher hasher)
    {
        hasher.Add(_townSearches.Count);
        foreach ((int region, int x, int y, int day) in _townSearches)
        {
            hasher.Add(region);
            hasher.Add(x);
            hasher.Add(y);
            hasher.Add(day);
        }
    }

    private void SaveTownSearches(SimWriter writer)
    {
        writer.WriteInt32(_townSearches.Count);
        foreach ((int region, int x, int y, int day) in _townSearches)
        {
            writer.WriteString(_regionData[region].Id.Value);
            writer.WriteInt32(x);
            writer.WriteInt32(y);
            writer.WriteInt32(day);
        }
    }

    private void LoadTownSearches(SimReader reader)
    {
        _townSearches = new List<(int, int, int, int)>();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int region = RegionIndexOf(ContentId.Parse(reader.ReadString()));
            int x = reader.ReadInt32();
            int y = reader.ReadInt32();
            int day = reader.ReadInt32();
            if (region >= 0)
            {
                _townSearches.Add((region, x, y, day));
            }
        }
    }
}
