using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Harmony on the manor (어울림): each estate building names categories or buildings it is glad or sorry to stand near
/// (within <see cref="HarmonyReach"/> tiles). The mill by the fields, the bakery by the mill, homes round the well and
/// the shrine, the smithy away from them: a well-laid manor cheers its people, and the steward lays one out that way.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Points per building (tenths) a manor's mood counts from; below it the people grumble.</summary>
    public const int ManorHarmonyBaseline = 10;

    /// <summary>Compiled rules per estate: kind (0 category, 2 estate), the matched value, the points.</summary>
    private (int Kind, int Value, int Points)[][] _estateHarmony = Array.Empty<(int, int, int)[]>();

    private void InitManorHarmony()
    {
        _estateHarmony = new (int, int, int)[_estateDefs.Length][];
        for (int e = 0; e < _estateDefs.Length; e++)
        {
            var rules = new List<(int, int, int)>();
            foreach (HarmonyRule rule in _estateDefs[e].Harmony)
            {
                if (rule.With.Contains(':'))
                {
                    int other = EstateIndexOf(ContentId.Parse(rule.With));
                    if (other >= 0)
                    {
                        rules.Add((2, other, rule.Points));
                    }
                }
                else if (Enum.TryParse(rule.With, ignoreCase: true, out EstateCategory category))
                {
                    rules.Add((0, (int)category, rule.Points));
                }
            }

            _estateHarmony[e] = rules.ToArray();
        }
    }

    private bool EstateMatches(int kind, int value, int estate) =>
        kind == 0 ? (int)_estateDefs[estate].Category == value : kind == 2 && estate == value;

    /// <summary>
    /// What an estate building at (x, y) weighs: its own likings of the buildings near it (up to twice a rule) and their
    /// likings of it. The link's Lot is the neighbouring building's id; <paramref name="ignore"/> is left out.
    /// </summary>
    public List<HarmonyLink> ManorHarmonyAt(Manor manor, int[] cells, int estate, int x, int y, int ignore = -1)
    {
        ArgumentNullException.ThrowIfNull(manor);
        ArgumentNullException.ThrowIfNull(cells);
        var links = new List<HarmonyLink>();
        EstateDef def = _estateDefs[estate];
        int x0 = Math.Max(0, x - HarmonyReach);
        int y0 = Math.Max(0, y - HarmonyReach);
        int x1 = Math.Min(Manor.GridWidth - 1, x + def.Width - 1 + HarmonyReach);
        int y1 = Math.Min(Manor.GridHeight - 1, y + def.Height - 1 + HarmonyReach);
        var near = new List<int>();
        var nearAt = new List<(int X, int Y)>();
        for (int ty = y0; ty <= y1; ty++)
        {
            for (int tx = x0; tx <= x1; tx++)
            {
                if (tx >= x && tx < x + def.Width && ty >= y && ty < y + def.Height)
                {
                    continue;
                }

                int id = cells[ty * Manor.GridWidth + tx];
                if (id >= 0 && id != ignore && !near.Contains(id))
                {
                    near.Add(id);
                    nearAt.Add((tx, ty));
                }
            }
        }

        foreach ((int kind, int value, int points) in _estateHarmony[estate])
        {
            int matched = 0;
            for (int i = 0; i < near.Count && matched < HarmonyRepeats; i++)
            {
                if (manor.BuildingById(near[i]) is { } b && EstateMatches(kind, value, b.Estate))
                {
                    matched++;
                    links.Add(new HarmonyLink(b.Id, null, nearAt[i].X, nearAt[i].Y, points, false));
                }
            }
        }

        for (int i = 0; i < near.Count; i++)
        {
            if (manor.BuildingById(near[i]) is not { } b)
            {
                continue;
            }

            foreach ((int kind, int value, int points) in _estateHarmony[b.Estate])
            {
                if (EstateMatches(kind, value, estate))
                {
                    links.Add(new HarmonyLink(b.Id, null, nearAt[i].X, nearAt[i].Y, points, true));
                }
            }
        }

        return links;
    }

    /// <summary>A building's own harmony where it stands.</summary>
    public int BuildingHarmony(Manor manor, int[] cells, ManorBuilding building)
    {
        ArgumentNullException.ThrowIfNull(building);
        int sum = 0;
        foreach (HarmonyLink link in ManorHarmonyAt(manor, cells, building.Estate, building.X, building.Y, building.Id))
        {
            sum += link.Theirs ? 0 : link.Points;
        }

        return sum;
    }

    /// <summary>The change to the manor's harmony if the building stood there: its own likings plus its neighbours' likings of it.</summary>
    public int ManorHarmonyDelta(Manor manor, int[] cells, int estate, int x, int y, int ignore = -1)
    {
        int sum = 0;
        foreach (HarmonyLink link in ManorHarmonyAt(manor, cells, estate, x, y, ignore))
        {
            sum += link.Points;
        }

        return sum;
    }

    /// <summary>The manor's harmony: every standing building's own likings summed, and the buildings counted (the ring of walls aside).</summary>
    public TownHarmonyScore ManorHarmony(Manor manor)
    {
        ArgumentNullException.ThrowIfNull(manor);
        int[] cells = ManorCells(manor);
        int total = 0;
        int count = 0;
        foreach (ManorBuilding b in manor.Buildings)
        {
            if (!b.Standing || _estateDefs[b.Estate].Category == EstateCategory.Defense)
            {
                continue;
            }

            total += BuildingHarmony(manor, cells, b);
            count++;
        }

        return new TownHarmonyScore(total, count);
    }

    /// <summary>Mood the manor's layout gives its people: a point for every 0.6 of harmony per building above the baseline, -5..+6.</summary>
    public int ManorHarmonyMood(Manor manor)
    {
        TownHarmonyScore score = ManorHarmony(manor);
        return score.Lots == 0 ? 0 : Math.Clamp((score.Average - ManorHarmonyBaseline) / 6, -5, 6);
    }
}
