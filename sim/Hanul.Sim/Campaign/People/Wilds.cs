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

    /// <summary>Strength of the bandit camp on the way (산적 소굴), 0 when there is none.</summary>
    public int Camp { get; set; }

    /// <summary>Which of the bandits' gang names the camp goes by.</summary>
    public int Gang { get; set; }

    /// <summary>Silver the camp has taken from the road and not yet spent.</summary>
    public int Loot { get; set; }

    /// <summary>The day the camp last robbed someone (it starves and breaks up when the road gives it nothing).</summary>
    public int LastRobbed { get; set; } = -1;

    /// <summary>Folk who crossed lately, in tenths, fading by a tenth a day: bandits camp where the road is worth robbing.</summary>
    public int Passed { get; set; }

    /// <summary>The traffic has stamped the way into a highway (큰길): quicker, safer, busier, and no camp can hold it.</summary>
    public bool Paved { get; set; }

    /// <summary>Days the way has been worn enough to harden into a highway, or (once paved) left to grow over.</summary>
    public int PaveDays { get; set; }

    /// <summary>A highway once ran here and the wilds took it back (옛길): its stones still show.</summary>
    public bool OldRoad { get; set; }

    /// <summary>Toll a court's gate takes on the way (길세), 0 (none) .. 3, set by <see cref="TollBy"/>.</summary>
    public int Toll { get; set; }

    /// <summary>The court that keeps the toll gate, or -1.</summary>
    public int TollBy { get; set; } = -1;

    /// <summary>Silver the gate has taken in all.</summary>
    public int TollTaken { get; set; }

    /// <summary>푼 retained until cargo tolls add up to a whole silver.</summary>
    internal byte CargoTollRemainder { get; set; }

    /// <summary>Silver a court has put up for whoever breaks the camp on the way (현상금).</summary>
    public int Reward { get; set; }

    /// <summary>The court that put up the reward, or -1.</summary>
    public int RewardBy { get; set; } = -1;

    public int Other(int region) => region == A ? B : A;
}

/// <summary>Someone walking a wild way between two towns (길손): a peddler, a caravan, pilgrims, a hunter, a courier, refugees, carrying goods from one market to the other.</summary>
public sealed class Passer
{
    public Passer(int id, int kind, int way, int from, int to)
    {
        Id = id;
        Kind = kind;
        Way = way;
        From = from;
        To = to;
    }

    public int Id { get; }

    /// <summary>Index of the kind in <see cref="CampaignWorld.PasserList"/>.</summary>
    public int Kind { get; }

    public int Way { get; }

    public int From { get; }

    public int To { get; }

    /// <summary>The tick they set out (they may not be on the way yet).</summary>
    public int Start { get; set; }

    public int Arrive { get; set; }

    /// <summary>Commodity index of the goods they carry, or -1.</summary>
    public int Goods { get; set; } = -1;

    public int Units { get; set; }

    public int Silver { get; set; }

    /// <summary>The hero walking with them as an escort, or -1.</summary>
    public int Escort { get; set; } = -1;

    /// <summary>The sponsor who paid for this relief shipment, if recorded.</summary>
    public int ReliefSponsor { get; internal set; } = -1;

    /// <summary>What the hero has already had of them, as a mask of <see cref="People.PasserAct"/> bits: news and alms are given once.</summary>
    public int Done { get; set; }

    /// <summary>Line of their kind's talk they greet with.</summary>
    public int Line { get; set; }
}

/// <summary>What a hero does with someone met on the road.</summary>
public enum PasserAct
{
    Buy,
    Sell,
    News,
    Escort,
    Alms,
    Provisions,
    HearBanditWarning,
}

/// <summary>What the traveller heard. The event value identifies a way or, for food news, the town.</summary>
public enum PasserNewsKind
{
    Bandits,
    Spirit,
    Game,
    Highway,
    Nothing,
    MarketShortage,
    MarketShortageWithClosures,
    CarriedBanditWarning,
}

/// <summary>How a hero answers bandits who bar the road.</summary>
public enum BanditAnswer
{
    Pay,
    Fight,
    Sneak,
    TurnBack,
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

    /// <summary>Bandits bar the road until the hero deals with them or turns back.</summary>
    public bool Held { get; set; }

    /// <summary>The tick the hero reaches the bandits' camp on this crossing, or -1.</summary>
    public int CampAt { get; set; } = -1;

    /// <summary>Camps the hero has broken.</summary>
    public int Camps { get; set; }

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
