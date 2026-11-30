using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

/// <summary>
/// 평판, a person's good name town by town: kindness and work done in a town raise it, crimes there sully it. A good
/// name eases every check made in that town and makes its folk hide the person from the watch; a bad one does the
/// reverse; content opens doors (and encounters) by it.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>The best (and, negated, the worst) good name a town can hold of someone.</summary>
    public const int MaxRepute = 100;

    /// <summary>From this good name on, the town's folk hide the person: arrests there come half as often.</summary>
    public const int HidingRepute = 40;

    /// <summary>A good or bad name beyond this fades by one every <see cref="ReputeFadeDays"/> days; within it, it holds.</summary>
    public const int ReputeHold = 20;

    /// <summary>Days between two fadings of a good or bad name.</summary>
    public const int ReputeFadeDays = 10;

    /// <summary>The person's good name in the region (-100..100), 0 where no one has heard of them.</summary>
    public int ReputeIn(int person, int region) =>
        LifeOf(person) is { } record && record.Repute.TryGetValue(region, out int value) ? value : 0;

    /// <summary>The person's good name in the town where they stand.</summary>
    public int ReputeHere(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        return ReputeIn(person.Id, LocationOf(person));
    }

    /// <summary>The step of a good name for the screens: -3 (shunned) .. 3 (benefactor), 0 a stranger.</summary>
    public static int ReputeStep(int repute) => repute switch
    {
        <= -60 => -3,
        <= -30 => -2,
        <= -10 => -1,
        < 10 => 0,
        < 30 => 1,
        < 60 => 2,
        _ => 3,
    };

    /// <summary>Changes the person's good name in the region, keeping it within bounds and forgetting a name of nought.</summary>
    internal void AddRepute(Character person, int region, int amount)
    {
        if (amount == 0 || region < 0 || region >= _regions.Length)
        {
            return;
        }

        LifeRecord record = Life(person);
        int value = Math.Clamp((record.Repute.TryGetValue(region, out int was) ? was : 0) + amount, -MaxRepute, MaxRepute);
        if (value == 0)
        {
            record.Repute.Remove(region);
        }
        else
        {
            record.Repute[region] = value;
        }
    }

    /// <summary>What the good name where the person stands adds to the score of a check: a point for every ten, at most five either way.</summary>
    private int ReputeBonus(Character person) => Math.Clamp(ReputeHere(person) / 10, -5, 5);

    /// <summary>Every few days, good and bad names beyond the hold fade by one toward it.</summary>
    private void ReputeDaily()
    {
        if (Day % ReputeFadeDays != 0)
        {
            return;
        }

        var regions = new List<int>();
        foreach (LifeRecord record in _lives.Values)
        {
            regions.Clear();
            foreach (KeyValuePair<int, int> repute in record.Repute)
            {
                if (Math.Abs(repute.Value) > ReputeHold)
                {
                    regions.Add(repute.Key);
                }
            }

            for (int i = 0; i < regions.Count; i++)
            {
                record.Repute[regions[i]] -= Math.Sign(record.Repute[regions[i]]);
            }
        }
    }
}
