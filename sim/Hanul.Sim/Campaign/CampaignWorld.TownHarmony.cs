using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// One reason a lot is glad or sorry where it stands: a neighbouring lot (<see cref="Lot"/>) or a feature of the plan
/// (<see cref="Feature"/>: water, plaza, road, wall) at tile (X, Y), worth <see cref="Points"/>. <see cref="Theirs"/>
/// marks a neighbour's liking of the structure being judged rather than the structure's own.
/// </summary>
public readonly record struct HarmonyLink(int Lot, string? Feature, int X, int Y, int Points, bool Theirs);

/// <summary>A town's harmony (어울림): the sum of every lot's likings, the lots counted, and the order and growth it gives a kept town.</summary>
public readonly record struct TownHarmonyScore(int Total, int Lots)
{
    /// <summary>Points per lot, in tenths.</summary>
    public int Average => Lots <= 0 ? 0 : Total * 10 / Lots;

    /// <summary>Points per lot (in tenths) of a town that grew by itself: the mark a holder's arranging is measured from.</summary>
    public const int Baseline = 30;

    /// <summary>Order a hand-arranged town lends its region: a point for every 0.3 of harmony per lot above or below a town grown by itself, -6..+8.</summary>
    public int Order => Math.Clamp((Average - Baseline) / 3, -6, 8);

    /// <summary>Growth a day a well-arranged town adds (one at four points per lot or more).</summary>
    public int Growth => Average >= 40 ? 1 : 0;
}

/// <summary>
/// Harmony: each structure names districts, plan features or other structures it is glad or sorry to stand near
/// (within <see cref="HarmonyReach"/> tiles). A town whose holder arranged it well (a kept plan) gains order and growth;
/// towns that grow by themselves lean toward the lots their new buildings like.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Tiles round a footprint that count as near.</summary>
    public const int HarmonyReach = 2;

    private const int HarmonyRepeats = 2;
    private const int FeatureWater = 0;
    private const int FeaturePlaza = 1;
    private const int FeatureRoad = 2;
    private const int FeatureWall = 3;
    private static readonly string[] FeatureNames = { "water", "plaza", "road", "wall" };

    /// <summary>Compiled rules per structure: kind (0 district, 1 feature, 2 structure), the matched value, the points.</summary>
    private (int Kind, int Value, int Points)[][] _harmonyRules = Array.Empty<(int, int, int)[]>();

    private void InitHarmony()
    {
        _harmonyRules = new (int, int, int)[_structureDefs.Length][];
        for (int s = 0; s < _structureDefs.Length; s++)
        {
            var rules = new List<(int, int, int)>();
            foreach (HarmonyRule rule in _structureDefs[s].Harmony)
            {
                int feature = Array.IndexOf(FeatureNames, rule.With);
                if (feature >= 0)
                {
                    rules.Add((1, feature, rule.Points));
                }
                else if (rule.With.Contains(':'))
                {
                    int other = StructureIndexOf(ContentId.Parse(rule.With));
                    if (other >= 0)
                    {
                        rules.Add((2, other, rule.Points));
                    }
                }
                else if (Enum.TryParse(rule.With, ignoreCase: true, out TownDistrict district))
                {
                    rules.Add((0, (int)district, rule.Points));
                }
            }

            _harmonyRules[s] = rules.ToArray();
        }
    }

    /// <summary>
    /// The harmony of a structure standing at (x, y) facing <paramref name="facing"/>: its own likings of what is near
    /// and its neighbours' likings of it. <paramref name="ignoreLot"/> is left out (the lot being moved).
    /// </summary>
    public List<HarmonyLink> HarmonyAt(TownPlan plan, int[] occupied, int structure, int x, int y, Facing facing, int ignoreLot = -1)
    {
        var links = new List<HarmonyLink>();
        StructureDef def = _structureDefs[structure];
        (int w, int h) = TownPlan.Footprint(def.Width, def.Depth, facing);
        int x0 = Math.Max(0, x - HarmonyReach);
        int y0 = Math.Max(0, y - HarmonyReach);
        int x1 = Math.Min(plan.Width - 1, x + w - 1 + HarmonyReach);
        int y1 = Math.Min(plan.Height - 1, y + h - 1 + HarmonyReach);

        // What stands near, in the order first met (rows then columns), and the nearest tile of each feature.
        var near = new List<int>();
        var nearAt = new List<(int X, int Y)>();
        var featureAt = new (int X, int Y)?[FeatureNames.Length];
        for (int ty = y0; ty <= y1; ty++)
        {
            for (int tx = x0; tx <= x1; tx++)
            {
                bool inside = tx >= x && tx < x + w && ty >= y && ty < y + h;
                if (inside)
                {
                    continue;
                }

                int lotId = occupied[ty * plan.Width + tx] - 1;
                if (lotId >= 0 && lotId != ignoreLot && !near.Contains(lotId))
                {
                    near.Add(lotId);
                    nearAt.Add((tx, ty));
                }

                int feature = plan[tx, ty] switch
                {
                    TownTile.Water or TownTile.Bridge => FeatureWater,
                    TownTile.Plaza => FeaturePlaza,
                    TownTile.Road or TownTile.Gate => FeatureRoad,
                    TownTile.Wall or TownTile.Tower => FeatureWall,
                    _ => -1,
                };
                if (feature >= 0 && featureAt[feature] is null)
                {
                    featureAt[feature] = (tx, ty);
                }
            }
        }

        foreach ((int kind, int value, int points) in _harmonyRules[structure])
        {
            if (kind == 1)
            {
                if (featureAt[value] is { } at)
                {
                    links.Add(new HarmonyLink(-1, FeatureNames[value], at.X, at.Y, points, false));
                }

                continue;
            }

            int matched = 0;
            for (int i = 0; i < near.Count && matched < HarmonyRepeats; i++)
            {
                if (plan.LotById(near[i]) is not { } lot || !Matches(kind, value, lot.Structure))
                {
                    continue;
                }

                matched++;
                links.Add(new HarmonyLink(lot.Id, null, nearAt[i].X, nearAt[i].Y, points, false));
            }
        }

        // The neighbours' likings of this structure (each neighbour judges it once per rule).
        for (int i = 0; i < near.Count; i++)
        {
            if (plan.LotById(near[i]) is not { } lot)
            {
                continue;
            }

            foreach ((int kind, int value, int points) in _harmonyRules[lot.Structure])
            {
                if (kind != 1 && Matches(kind, value, structure))
                {
                    links.Add(new HarmonyLink(lot.Id, null, nearAt[i].X, nearAt[i].Y, points, true));
                }
            }
        }

        return links;
    }

    private bool Matches(int kind, int value, int structure) =>
        kind == 0 ? (int)_structureDefs[structure].District == value : kind == 2 && structure == value;

    /// <summary>A lot's own harmony where it stands (its likings only, so a town's total counts every liking once).</summary>
    public int LotHarmony(TownPlan plan, int[] occupied, TownLot lot)
    {
        int sum = 0;
        foreach (HarmonyLink link in HarmonyAt(plan, occupied, lot.Structure, lot.X, lot.Y, lot.Facing, lot.Id))
        {
            sum += link.Theirs ? 0 : link.Points;
        }

        return sum;
    }

    /// <summary>The harmony of a town's plan: every lot's own likings summed.</summary>
    public TownHarmonyScore HarmonyOf(TownPlan plan)
    {
        int[] occupied = plan.Occupancy(_structureDefs);
        int total = 0;
        foreach (TownLot lot in plan.Lots)
        {
            total += LotHarmony(plan, occupied, lot);
        }

        return new TownHarmonyScore(total, plan.Lots.Count);
    }

    /// <summary>The harmony of the region's town as it stands now.</summary>
    public TownHarmonyScore TownHarmony(int region) => HarmonyOf(TownPlanOf(region));

    /// <summary>Order the region's town lends it: only a town its holder has arranged (a kept plan) counts.</summary>
    public int TownOrder(int region) => KeptTownPlan(region) is { } plan ? HarmonyOf(plan).Order : 0;

    /// <summary>Growth a day the region's arranged town adds.</summary>
    public int TownGrowth(int region) => KeptTownPlan(region) is { } plan ? HarmonyOf(plan).Growth : 0;

    /// <summary>The change to the town's harmony if the structure stood there: its own likings plus its neighbours' likings of it.</summary>
    public int HarmonyDelta(TownPlan plan, int[] occupied, int structure, int x, int y, Facing facing, int ignoreLot = -1)
    {
        int sum = 0;
        foreach (HarmonyLink link in HarmonyAt(plan, occupied, structure, x, y, facing, ignoreLot))
        {
            sum += link.Points;
        }

        return sum;
    }
}
