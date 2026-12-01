namespace Hanul.Sim.Battle;

/// <summary>A stratagem a side pulled off in a battle, counted for the after-battle report.</summary>
public enum StratagemKind : byte
{
    /// <summary>Blows landed in enemy flanks.</summary>
    Flank = 0,

    /// <summary>Blows landed in enemy backs.</summary>
    Rear = 1,

    /// <summary>Ambushes sprung from the woods.</summary>
    Ambush = 2,

    /// <summary>Enemy squads hemmed in on most sides.</summary>
    Encirclement = 3,

    /// <summary>Blows on pursuers strung out by a retreat: the feigned retreat.</summary>
    FeignedRetreat = 4,

    /// <summary>Single combats won by this side's generals.</summary>
    Duel = 5,

    /// <summary>The town gate battered down.</summary>
    GateBreached = 6,
}

/// <summary>One stratagem and how often it came off.</summary>
public readonly record struct StratagemTally(StratagemKind Kind, int Count);

/// <summary>
/// The after-battle report of one side: a grade from S to D for how well it fought, and the stratagems it pulled
/// off. Computed from the finished world, so it is the same on every machine and can drive rewards.
/// </summary>
public sealed record BattleReport(int Side, char Grade, int Score, IReadOnlyList<StratagemTally> Stratagems)
{
    /// <summary>How many times a stratagem must come off before it counts in the report.</summary>
    public static int Threshold(StratagemKind kind) => kind switch
    {
        StratagemKind.Flank => 30,
        StratagemKind.Rear => 10,
        StratagemKind.FeignedRetreat => 10,
        _ => 1,
    };

    /// <summary>
    /// Builds the report: the score is the share of this side's men who walked away (up to 100), the share of the
    /// enemy who did not (up to 60) and 8 for every stratagem that came off; a loss halves it. S is 150 or more,
    /// A 120, B 90, C 60, below that D.
    /// </summary>
    public static BattleReport For(BattleWorld world, int side)
    {
        ArgumentNullException.ThrowIfNull(world);
        int ownTotal = 0;
        int ownSurvivors = 0;
        int enemyTotal = 0;
        int enemyAlive = 0;
        int flank = 0;
        int rear = 0;
        int ambush = 0;
        int encircled = 0;
        int disordered = 0;
        foreach (Squad squad in world.Squads)
        {
            if (squad.Side == side)
            {
                ownTotal += squad.SoldierCount;
                ownSurvivors += squad.Survivors;
                ambush += squad.Ambushes;
            }
            else
            {
                enemyTotal += squad.SoldierCount;
                enemyAlive += squad.State == SquadState.Routing ? 0 : squad.Alive;
                flank += squad.FlankHits;
                rear += squad.RearHits;
                encircled += squad.TimesEncircled;
                disordered += squad.DisorderedHits;
            }
        }

        int duels = 0;
        foreach (General general in world.Generals)
        {
            if (general.Side == side)
            {
                duels += general.DuelsWon;
            }
        }

        var tallies = new List<StratagemTally>();
        Add(tallies, StratagemKind.Flank, flank);
        Add(tallies, StratagemKind.Rear, rear);
        Add(tallies, StratagemKind.Ambush, ambush);
        Add(tallies, StratagemKind.Encirclement, encircled);
        Add(tallies, StratagemKind.FeignedRetreat, disordered);
        Add(tallies, StratagemKind.Duel, duels);
        Add(tallies, StratagemKind.GateBreached, world.IsSiege && side == 0 && world.GateStartingHp > 0 && !world.GateStands ? 1 : 0);

        int score = 100 * ownSurvivors / System.Math.Max(1, ownTotal)
            + 60 * (enemyTotal - enemyAlive) / System.Math.Max(1, enemyTotal)
            + 8 * tallies.Count;
        if (world.Winner != side)
        {
            score /= 2;
        }

        char grade = score >= 150 ? 'S' : score >= 120 ? 'A' : score >= 90 ? 'B' : score >= 60 ? 'C' : 'D';
        return new BattleReport(side, grade, score, tallies);
    }

    private static void Add(List<StratagemTally> tallies, StratagemKind kind, int count)
    {
        if (count >= Threshold(kind))
        {
            tallies.Add(new StratagemTally(kind, count));
        }
    }
}
