namespace Hanul.Sim.Campaign;

/// <summary>
/// A court's state (조정·국법·신분): its authority, the ministers in its council seats and their duties, the laws in force
/// with the reform under way, and how each estate of the realm regards it.
/// </summary>
public sealed class FactionState
{
    public FactionState(int seats, int groups, int blocs)
    {
        Ministers = new int[seats];
        Duties = new int[seats];
        Laws = new int[groups];
        Approval = new int[blocs];
        Unrest = new bool[blocs];
        Array.Fill(Ministers, -1);
        Array.Fill(Laws, -1);
        Array.Fill(Approval, 50);
    }

    /// <summary>Authority (권위), spent on reforms, gathered by the crown, its council and its contented estates.</summary>
    public int Authority { get; set; }

    /// <summary>Character id of the minister in each seat, or -1.</summary>
    public int[] Ministers { get; }

    /// <summary>Index of the duty each seat's minister is on.</summary>
    public int[] Duties { get; }

    /// <summary>Index into <see cref="CampaignWorld.LawList"/> of the law in force in each law group.</summary>
    public int[] Laws { get; }

    /// <summary>Law the court is reforming toward, or -1.</summary>
    public int Reform { get; set; } = -1;

    /// <summary>Days of the reform still to go.</summary>
    public int ReformLeft { get; set; }

    /// <summary>Days the reform takes in all (for the screens).</summary>
    public int ReformDays { get; set; }

    /// <summary>0 (fury) to 100 (devotion) for each estate.</summary>
    public int[] Approval { get; }

    /// <summary>The estate has fallen into unrest and has not yet calmed down (so it is announced once).</summary>
    public bool[] Unrest { get; }

    /// <summary>Authority gathered at the last daily reckoning (for the screens).</summary>
    public int LastAuthority { get; set; }
}

/// <summary>What a piece of council advice (진언) proposes.</summary>
public enum AdviceKind
{
    /// <summary>A seat stands empty; Subject is the person to seat.</summary>
    FillSeat,

    /// <summary>Someone fits the seat far better; Subject is that person.</summary>
    BetterMinister,

    /// <summary>The minister should take up duty Subject.</summary>
    ChangeDuty,

    /// <summary>The minister's loyalty has worn thin.</summary>
    Disloyal,

    /// <summary>Reform toward law Subject, with council support Value.</summary>
    Reform,

    /// <summary>Estate Subject is angry; Target is a law that would please it, or -1.</summary>
    BlocAngry,

    /// <summary>Change the tax to level Subject.</summary>
    Tax,

    /// <summary>Study doctrine Subject.</summary>
    Research,

    /// <summary>Raise building Target in region Subject.</summary>
    Build,

    /// <summary>Affair Subject (its id) waits for an answer.</summary>
    Affair,
}

/// <summary>One piece of advice a minister gives the court: what to do, who says it and how pressing it is.</summary>
/// <param name="Kind">What is proposed.</param>
/// <param name="Seat">Index of the seat whose minister speaks, or -1 for the court's clerks.</param>
/// <param name="Priority">Higher first.</param>
/// <param name="Subject">The person, law, estate, tax level, doctrine, region or affair the advice is about.</param>
/// <param name="Target">A second subject (the building to raise, the law that would please an estate), or -1.</param>
/// <param name="Value">A number to show (support, gain), or 0.</param>
public sealed record CouncilAdvice(AdviceKind Kind, int Seat, int Priority, int Subject, int Target = -1, int Value = 0);
