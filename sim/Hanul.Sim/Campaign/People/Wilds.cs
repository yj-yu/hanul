namespace Hanul.Sim.Campaign.People;

/// <summary>
/// The open country between two neighbouring land regions: its kind, how worn a path the world's traffic has trodden
/// through it (발길), how much game and how much to gather it holds, the leavings of a battle fought nearby, and whether
/// its spirit beast has been met this season or its game cursed by a spirit's killing.
/// </summary>
public sealed class Way
{
    public Way(int a, int b, int kind)
    {
        A = a;
        B = b;
        Kind = kind;
    }

    /// <summary>The lower region index of the two ends.</summary>
    public int A { get; }

    public int B { get; }

    /// <summary>Index of the kind in <see cref="CampaignWorld.WildList"/>.</summary>
    public int Kind { get; }

    /// <summary>0 (untrodden wilds) .. 1000 (a beaten highway).</summary>
    public int Worn { get; set; }

    /// <summary>0 .. 1000 game about.</summary>
    public int Game { get; set; }

    /// <summary>0 .. 1000 to gather.</summary>
    public int Bounty { get; set; }

    /// <summary>0 .. 1000 battle leavings (broken arms, banners, crows); fades over a month.</summary>
    public int Remains { get; set; }

    /// <summary>Wear the day's traffic has added, folded in at the day's end.</summary>
    public int Traffic { get; set; }

    /// <summary>The spirit beast is gone from the way until this day (met, spared or slain).</summary>
    public int SpiritGoneUntil { get; set; } = -1;

    /// <summary>The game will not come back until this day: a spirit beast was slain here.</summary>
    public int CursedUntil { get; set; } = -1;

    public int Other(int region) => region == A ? B : A;
}

/// <summary>What a hero carries off the wild ways and how they fare there: the catch in the satchel, whether they have stopped on the road, the spirits' blessing, and the count of their days in the wilds.</summary>
public sealed class Wayfarer
{
    public Wayfarer(int person, int commodities)
    {
        Person = person;
        Satchel = new int[commodities];
    }

    /// <summary>Most units of catch a satchel holds.</summary>
    public const int SatchelSize = 40;

    public int Person { get; }

    /// <summary>Units of each commodity carried, by commodity index.</summary>
    public int[] Satchel { get; }

    /// <summary>Stopped on the road: the journey waits while the hero hunts, gathers or looks about.</summary>
    public bool Halted { get; set; }

    /// <summary>A spared spirit walks with the hero until this day: no danger of the wilds touches them.</summary>
    public int BlessedUntil { get; set; } = -1;

    public int Hunts { get; set; }

    public int Kills { get; set; }

    public int Gathers { get; set; }

    public int Crossings { get; set; }

    public int Spared { get; set; }

    public int Slain { get; set; }

    public int Carried
    {
        get
        {
            int total = 0;
            for (int i = 0; i < Satchel.Length; i++)
            {
                total += Satchel[i];
            }

            return total;
        }
    }
}
