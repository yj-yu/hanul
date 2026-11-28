using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

public sealed record FactionSetup(ContentId Culture, LocalizedText Names);

/// <summary>An army placed at a region when the world starts.</summary>
public sealed record ArmyPlacement(int Faction, ContentId Region, IReadOnlyList<ArmySquad> Squads, int FoodDays = 10);

/// <summary>Everything a campaign world starts from: content, seed, factions and where their armies stand.</summary>
public sealed class CampaignSetup
{
    public CampaignSetup(ContentDatabase content, ulong seed, IReadOnlyList<FactionSetup> factions, IReadOnlyList<ArmyPlacement> armies)
    {
        Content = content ?? throw new ArgumentNullException(nameof(content));
        ArgumentNullException.ThrowIfNull(factions);
        ArgumentNullException.ThrowIfNull(armies);
        if (factions.Count == 0)
        {
            throw new ArgumentException("A campaign needs at least one faction.", nameof(factions));
        }

        foreach (ArmyPlacement army in armies)
        {
            if (army.Faction < 0 || army.Faction >= factions.Count)
            {
                throw new ArgumentException($"Army faction {army.Faction} does not exist.", nameof(armies));
            }

            if (army.Squads.Count == 0)
            {
                throw new ArgumentException("An army needs at least one squad.", nameof(armies));
            }
        }

        Seed = seed;
        Factions = factions;
        Armies = armies;
    }

    public ContentDatabase Content { get; }

    public ulong Seed { get; }

    public IReadOnlyList<FactionSetup> Factions { get; }

    public IReadOnlyList<ArmyPlacement> Armies { get; }

    /// <summary>
    /// The vertical-slice war: every region goes to the faction of its culture, and each of the two cultures fields a
    /// full army at its capital and a half-strength army at its frontier city.
    /// </summary>
    public static CampaignSetup BorderWar(ContentDatabase content, ulong seed, ContentId left, ContentId right)
    {
        ArgumentNullException.ThrowIfNull(content);
        var factions = new[]
        {
            new FactionSetup(left, content.GetCulture(left).Names),
            new FactionSetup(right, content.GetCulture(right).Names),
        };

        var armies = new List<ArmyPlacement>();
        for (int side = 0; side < 2; side++)
        {
            ContentId culture = factions[side].Culture;
            Region? capital = null;
            Region? frontier = null;
            foreach (Region region in content.Regions)
            {
                if (region.Culture != culture)
                {
                    continue;
                }

                if (region.Capital)
                {
                    capital ??= region;
                }
                else if (BordersAnotherCulture(content, region))
                {
                    frontier ??= region;
                }
            }

            if (capital is null)
            {
                throw new ArgumentException($"Culture {culture} holds no capital region.", nameof(left));
            }

            armies.Add(new ArmyPlacement(side, capital.Id, StandardArmy(content, culture, 1)));
            if (frontier is not null)
            {
                armies.Add(new ArmyPlacement(side, frontier.Id, StandardArmy(content, culture, 2)));
            }
        }

        return new CampaignSetup(content, seed, factions, armies);
    }

    /// <summary>The same four-squad army a skirmish fields, divided by <paramref name="divisor"/>.</summary>
    public static IReadOnlyList<ArmySquad> StandardArmy(ContentDatabase content, ContentId culture, int divisor)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (divisor <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(divisor));
        }

        IReadOnlyList<UnitType> units = content.UnitsOf(culture);
        var squads = new List<ArmySquad>();
        void Add(UnitRole role, int count)
        {
            UnitType? unit = units.FirstOrDefault(u => u.Role == role);
            if (unit is not null)
            {
                squads.Add(new ArmySquad(unit.Id, Math.Max(1, count / divisor)));
            }
        }

        Add(UnitRole.Infantry, 60);
        Add(UnitRole.Spear, 60);
        Add(UnitRole.Archer, 40);
        Add(UnitRole.Cavalry, 30);
        if (squads.Count == 0)
        {
            throw new ArgumentException($"Culture {culture} has no units.", nameof(culture));
        }

        return squads;
    }

    private static bool BordersAnotherCulture(ContentDatabase content, Region region)
    {
        foreach (RegionLink link in region.Neighbours)
        {
            if (content.GetRegion(link.Region).Culture != region.Culture)
            {
                return true;
            }
        }

        return false;
    }
}
