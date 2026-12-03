using Hanul.Sim.Numerics;

namespace Hanul.Sim.Content;

/// <summary>Ground an army marches over; each kind scales march speed and shapes the battlefield it opens.</summary>
public enum Terrain
{
    Plain,
    River,
    Coast,
    Forest,
    Hills,
    Mountain,
    Steppe,
    Desert,
    Jungle,
}

/// <summary>Whether a region is ground armies stand on or open water ships cross.</summary>
public enum RegionKind
{
    /// <summary>Land with a city: it is held, fed from, recruited in and fought over.</summary>
    Land,

    /// <summary>Open water: only fleets pass through, nobody holds it, and its lanes may close with the seasons.</summary>
    Sea,
}

/// <summary>Integer map coordinates of a region; distances between neighbours come from these.</summary>
public readonly record struct MapPoint(int X, int Y)
{
    public FixVec2 ToFixVec2() => FixVec2.FromInts(X, Y);
}

/// <summary>A march link to a neighbouring region; <see cref="Road"/> marks a long-road segment.</summary>
public sealed record SeasonalCrossing
{
    public required ContentId Region { get; init; }
    public required string Season { get; init; }

    public bool IceRoad { get; init; }
}

public sealed record RegionLink
{
    public required ContentId Region { get; init; }

    public bool Road { get; init; }
}

/// <summary>The city at the heart of a region: its name and how long its walls hold an uncontested army off.</summary>
public sealed record Settlement
{
    public required LocalizedText Names { get; init; }

    public required int Walls { get; init; }
}

/// <summary>
/// One territory of the campaign map, loaded from <c>content/&lt;pack&gt;/regions/</c>. A region knows who holds it at
/// the start, its terrain, its city and the neighbours an army can march to; everything that changes during
/// play lives in the campaign world, not here.
/// </summary>
public sealed record Region
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    /// <summary>Land or sea; sea regions are crossed by fleets only and never held.</summary>
    public RegionKind Kind { get; init; } = RegionKind.Land;

    public bool IsSea => Kind == RegionKind.Sea;

    /// <summary>Landmass (or ocean) the region belongs to, or null for content that predates continents.</summary>
    public ContentId? Continent { get; init; }

    /// <summary>A land region with a harbour: armies embark here onto the sea regions it links to.</summary>
    public bool Port { get; init; }

    /// <summary>Goods the region produces; holding them pays silver and opens trade with those who lack them.</summary>
    public IReadOnlyList<ContentId> Goods { get; init; } = Array.Empty<ContentId>();

    /// <summary>Sea regions only: ids of the calendar seasons in which no fleet may sail in (ice, typhoons).</summary>
    public IReadOnlyList<string> Closed { get; init; } = Array.Empty<string>();

    /// <summary>Sea regions only: campaign day from which the lane is known to be sailable; before it, no fleet sets out into it.</summary>
    public int OpensDay { get; init; }

    /// <summary>Culture that holds the region when a world starts.</summary>
    public required ContentId Culture { get; init; }

    public required Terrain Terrain { get; init; }

    public required MapPoint Position { get; init; }

    public bool Capital { get; init; }

    /// <summary>The region keeps one of the seven star shards of Heavenspire in its great vein.</summary>
    public bool Shard { get; init; }

    public required Settlement City { get; init; }

    /// <summary>Days of food the region can hand to armies that rest in it.</summary>
    public required int Food { get; init; }

    public required IReadOnlyList<RegionLink> Neighbours { get; init; }

    /// <summary>Temporary walking links, kept separate from the persistent roads and trade network.</summary>
    public IReadOnlyList<SeasonalCrossing> SeasonalLinks { get; init; } = Array.Empty<SeasonalCrossing>();

    /// <summary>Peoples with a village in the region; their mercenary bands can be hired here.</summary>
    public IReadOnlyList<ContentId> Peoples { get; init; } = Array.Empty<ContentId>();

    /// <summary>March speed factor of the terrain: plains are the reference, mountains halve the pace.</summary>
    public static Fix64 MarchFactor(Terrain terrain) => terrain switch
    {
        Terrain.Plain or Terrain.Steppe => Fix64.One,
        Terrain.River or Terrain.Coast => Fix64.FromFraction(9, 10),
        Terrain.Hills => Fix64.FromFraction(3, 4),
        Terrain.Forest or Terrain.Desert => Fix64.FromFraction(7, 10),
        Terrain.Mountain or Terrain.Jungle => Fix64.FromFraction(1, 2),
        _ => Fix64.One,
    };
}
