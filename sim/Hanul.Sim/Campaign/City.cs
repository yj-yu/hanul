using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

/// <summary>A quarter laid out in a town; its workshops point back to it by index.</summary>
public sealed class CityDistrict
{
    public CityDistrict(int def) => Def = def;

    /// <summary>Index into <see cref="CampaignWorld.DistrictList"/>.</summary>
    public int Def { get; }
}

/// <summary>A workshop standing in a town, at a level that can keep rising.</summary>
public sealed class CityWorkshop
{
    public CityWorkshop(int def, int district)
    {
        Def = def;
        District = district;
    }

    /// <summary>Index into <see cref="CampaignWorld.WorkshopList"/>.</summary>
    public int Def { get; }

    /// <summary>Index into <see cref="City.Districts"/>.</summary>
    public int District { get; }

    /// <summary>0 while the first level is still being built.</summary>
    public int Level { get; set; }

    /// <summary>Per mille of full work at the last reckoning: staff, then inputs.</summary>
    public int Running { get; set; }
}

/// <summary>What a town work raises.</summary>
public enum CityWorkKind : byte
{
    /// <summary>A new district of <see cref="CityProject.Def"/>.</summary>
    District,

    /// <summary>A new workshop of <see cref="CityProject.Def"/> in district <see cref="CityProject.Target"/>.</summary>
    Workshop,

    /// <summary>One more level of the workshop at <see cref="CityProject.Target"/>.</summary>
    Level,
}

/// <summary>A work in the town's queue; only the first is worked on.</summary>
public sealed class CityProject
{
    public CityWorkKind Kind { get; init; }

    public int Def { get; init; }

    public int Target { get; init; }

    public int DaysLeft { get; set; }

    /// <summary>Silver paid, half of which a cancellation returns.</summary>
    public int Paid { get; init; }
    /// <summary>Refund in pun if the work is cancelled.</summary>
    public long CancellationRefund => Paid * 50L;

    /// <summary>Days the work takes at full pace, for the share of its materials each day uses.</summary>
    public int Days { get; init; } = 1;

    /// <summary>Thousandths of a day of work done toward the next whole day.</summary>
    public long Done { get; set; }

    /// <summary>What slowed it last: -1 nothing, -2 hands, else the commodity it ran short of.</summary>
    public int Lacking { get; set; } = -1;
}

/// <summary>
/// Whoever sits in an office: a person of the court (<see cref="Person"/>), or a local clerk (아전) named by the town
/// with an ability of their own. An empty seat has neither.
/// </summary>
public sealed class CityOfficial
{
    public int Person { get; set; } = -1;

    public string Given { get; set; } = "";

    public string Family { get; set; } = "";

    public int Ability { get; set; }

    /// <summary>0 (a thief) to 100 (spotless); a clerk's honesty lowers or raises what the town loses to skimming.</summary>
    public int Honesty { get; set; } = 50;

    /// <summary>Salary in 푼 not yet paid out to a person of the court.</summary>
    public int Owed { get; set; }

    public bool IsClerk => Person < 0 && Given.Length > 0;

    public bool IsEmpty => Person < 0 && Given.Length == 0;

    public void Clear()
    {
        Person = -1;
        Given = "";
        Family = "";
        Ability = 0;
        Honesty = 50;
        Owed = 0;
    }
}

/// <summary>A guild that formed in a town.</summary>
public sealed class CityGuild
{
    public CityGuild(int def, int formedDay)
    {
        Def = def;
        FormedDay = formedDay;
    }

    /// <summary>Index into <see cref="CampaignWorld.GuildList"/>.</summary>
    public int Def { get; }

    public int FormedDay { get; }

    /// <summary>0 to 100; once past half, an unmet want sours its class.</summary>
    public int Influence { get; set; }

    public bool Chartered { get; set; }
}

/// <summary>
/// The life of one town (고을 살림): its people by class and their contentment, the market's stock and prices, the
/// districts and workshops, the office and its clerks, policies, taxes, guilds and coffer. Stock is counted in
/// thousandths of a unit and money in 푼 (a hundredth of a silver) so nothing is lost to rounding.
/// </summary>
public sealed class City
{
    public City(int region, int classes, int commodities, int offices, int policies, int taxes, int guilds, int specialties, ulong seed)
    {
        Premium = new int[commodities];
        Famed = new bool[specialties];
        Region = region;
        People = new int[classes];
        Approval = new int[classes];
        Basic = new int[classes];
        Comfort = new int[classes];
        Luxury = new int[classes];
        Housing = new int[classes];
        Stock = new long[commodities];
        Price = new int[commodities];
        Desired = new long[commodities];
        Made = new long[commodities];
        Used = new long[commodities];
        Moved = new long[commodities];
        Carried = new long[commodities];
        Offices = new CityOfficial[offices];
        for (int i = 0; i < offices; i++)
        {
            Offices[i] = new CityOfficial();
        }

        Policies = new bool[policies];
        TaxLevels = new int[taxes];
        GuildBanUntil = new int[guilds];
        Random = new DeterministicRandom(seed);
        Array.Fill(Approval, 55);
        Array.Fill(Basic, 1000);
        Array.Fill(Price, 100);
    }

    public int Region { get; }

    /// <summary>This year's harvest in percent of a fair one: what the grain fields bring in.</summary>
    public int Harvest { get; set; } = 100;

    /// <summary>The year the harvest was drawn for; a new year draws a new one.</summary>
    public int HarvestYear { get; set; } = -1;

    /// <summary>The market shock striking the town now (an index into the shock list), or -1.</summary>
    public int Shock { get; set; } = -1;

    /// <summary>The day the shock's want ends.</summary>
    public int ShockUntil { get; set; }

    /// <summary>Whether the shock is only the news of one in a town down the road: half the want, none of the loss.</summary>
    public bool ShockEcho { get; set; }

    /// <summary>How near the war is: 0 none, 1 an enemy army in a neighbouring region, 2 one in the town's own; at 2 its roads close.</summary>
    public int Peril { get; set; }

    /// <summary>Hard times in the town's land today (0 none, 1 or more); folk hoard grain and seek medicine and prayers.</summary>
    public int Hard { get; set; }

    /// <summary>How holy the town is today: 0 none, 1 a holy site of a faith, 2 one with pilgrims on the road to it.</summary>
    public int Holy { get; set; }

    /// <summary>Soldiers of the holder's own armies standing in the region today; they buy at the market.</summary>
    public int Garrison { get; set; }

    /// <summary>Per mille of what the garrison wanted that the market had for it at the last reckoning.</summary>
    public int Provisioned { get; set; } = 1000;

    /// <summary>푼 the garrison has bought and its court has not yet paid the town.</summary>
    public long ArmyBought { get; set; }

    /// <summary>Silver the court paid the town for its garrison's wants at the last settling.</summary>
    public int LastArmyPaid { get; set; }

    /// <summary>Per specialty, whether the town is famed for it now.</summary>
    public bool[] Famed { get; }

    /// <summary>Per commodity, the percent over price the town's own make fetches abroad (its fame).</summary>
    public int[] Premium { get; }

    public int[] People { get; }

    /// <summary>Contentment of each class, 0 to 100.</summary>
    public int[] Approval { get; }

    /// <summary>Per mille of each class's basic, comfort and luxury needs met at the last reckoning.</summary>
    public int[] Basic { get; }

    public int[] Comfort { get; }

    public int[] Luxury { get; }

    /// <summary>Homes for each class at the last reckoning.</summary>
    public int[] Housing { get; }

    /// <summary>Thousandths of a unit of each commodity in the market.</summary>
    public long[] Stock { get; }

    /// <summary>Price of each commodity as a percent of its base price, 25 to 400.</summary>
    public int[] Price { get; }

    /// <summary>Thousandths the market wants to hold, from the last reckoning.</summary>
    public long[] Desired { get; }

    /// <summary>Thousandths made, used and carried in (positive) or out (negative) a day, as of the last reckoning; for the screens.</summary>
    public long[] Made { get; }

    public long[] Used { get; }

    public long[] Moved { get; }

    /// <summary>Thousandths carried in (positive) or out (negative) since the last reckoning.</summary>
    public long[] Carried { get; }

    public List<CityDistrict> Districts { get; } = new();

    public List<CityWorkshop> Workshops { get; } = new();

    public List<CityProject> Projects { get; } = new();

    /// <summary>One seat per office in the office list.</summary>
    public CityOfficial[] Offices { get; }

    public bool[] Policies { get; }

    /// <summary>The policy the steward temporarily put into force for a shortage, or -1.</summary>
    public int EmergencyFoodPolicy { get; internal set; } = -1;

    // Existing snapshots used 0 or 1 in this byte. An older reader treats 2 as an ordinary active policy.
    internal byte PolicyFlag(int policy) => Policies[policy] ? (byte)(EmergencyFoodPolicy == policy ? 2 : 1) : (byte)0;

    /// <summary>The level each tax is laid at (an index into its levels).</summary>
    public int[] TaxLevels { get; }

    public List<CityGuild> Guilds { get; } = new();

    /// <summary>Day before which each guild may not form again after it was put down.</summary>
    public int[] GuildBanUntil { get; }

    /// <summary>The town's own purse in 푼.</summary>
    public long Coffer { get; set; }

    /// <summary>푼 owed to the court and not yet sent as whole silver.</summary>
    public long Owing { get; set; }

    /// <summary>Percent of the taxes sent up to the court (상납).</summary>
    public int Remit { get; set; } = CampaignWorld.DefaultRemit;

    /// <summary>The clerks run the town by themselves: they build, fill the offices and keep the coffer.</summary>
    public bool Steward { get; set; } = true;

    /// <summary>Rank of the tier the town has reached.</summary>
    public int Tier { get; set; }

    public int LastStepDay { get; set; }

    /// <summary>Worth in 푼 of goods carried in and out since the last reckoning (the toll's base).</summary>
    public long TradeValue { get; set; }

    /// <summary>Units a day merchants can carry on each of the town's roads, from the last reckoning.</summary>
    public int TradeCapacity { get; set; }

    /// <summary>Points the town adds to its region's order, from the last reckoning.</summary>
    public int OrderBonus { get; set; }

    /// <summary>What a day brought in and cost at the last reckoning, in 푼, and the silver last sent to the court.</summary>
    public long LastTaxes { get; set; }

    public long LastUpkeep { get; set; }

    public long LastSkimmed { get; set; }

    public int LastRemitted { get; set; }

    /// <summary>The highest number of people the town ever held.</summary>
    public int Peak { get; set; }

    public DeterministicRandom Random { get; set; }

    /// <summary>Events of the last reckoning, waiting to be told in order; not state.</summary>
    internal List<CampaignEvent> News { get; } = new();

    public int Population
    {
        get
        {
            int n = 0;
            for (int i = 0; i < People.Length; i++)
            {
                n += People[i];
            }

            return n;
        }
    }

    /// <summary>Average contentment weighted by people.</summary>
    public int AverageApproval
    {
        get
        {
            long sum = 0;
            long n = 0;
            for (int i = 0; i < People.Length; i++)
            {
                sum += (long)Approval[i] * People[i];
                n += People[i];
            }

            return n == 0 ? 50 : (int)(sum / n);
        }
    }

    public int LevelsOf(int workshopDef)
    {
        int n = 0;
        for (int i = 0; i < Workshops.Count; i++)
        {
            if (Workshops[i].Def == workshopDef)
            {
                n += Workshops[i].Level;
            }
        }

        return n;
    }

    public CityGuild? GuildOf(int guildDef)
    {
        for (int i = 0; i < Guilds.Count; i++)
        {
            if (Guilds[i].Def == guildDef)
            {
                return Guilds[i];
            }
        }

        return null;
    }
}

/// <summary>A road merchants take between two towns: along a land link, or across a few sea regions between harbours.</summary>
public sealed class TradeRoute
{
    public TradeRoute(int a, int b, int[] seas)
    {
        A = a;
        B = b;
        Seas = seas;
    }

    public int A { get; }

    public int B { get; }

    /// <summary>The sea regions crossed, in order; empty for a land road.</summary>
    public int[] Seas { get; }

    public bool BySea => Seas.Length > 0;

    /// <summary>Per mille of a cargo's worth lost to carriage.</summary>
    public int Cost => BySea ? 60 + 25 * Seas.Length : 90;

    public int LastDay { get; set; }

    /// <summary>Worth in 푼 carried at the last reckoning, for the screens; not part of the state's meaning beyond that.</summary>
    public long LastValue { get; set; }
}

/// <summary>Why a town order cannot be given now; each is a short code the client turns into words.</summary>
public static class CityObstacle
{
    public const string Authority = "authority";
    public const string Place = "place";
    public const string Tier = "tier";
    public const string Slots = "slots";
    public const string Silver = "silver";
    public const string Requires = "requires";
    public const string MaxLevel = "max_level";
    public const string Queue = "queue";
    public const string Person = "person";
}

/// <summary>
/// A merchant house (상단): a family firm based in a town that runs carts on the town's roads for profit, grows its
/// capital and its train, and in a lean year may buy up grain and hold it back until the price is high.
/// </summary>
public sealed class MerchantHouse
{
    public MerchantHouse(int id, int home, string family, ContentId culture, int commodities, int foundedDay)
    {
        Id = id;
        Home = home;
        Family = family;
        Culture = culture;
        Hoard = new long[commodities];
        FoundedDay = foundedDay;
    }

    public int Id { get; }

    /// <summary>The region whose town the house is based in.</summary>
    public int Home { get; }

    /// <summary>The family name the house trades under.</summary>
    public string Family { get; }

    public ContentId Culture { get; }

    public int FoundedDay { get; }

    /// <summary>Money in 푼.</summary>
    public long Capital { get; set; }

    /// <summary>Carts (or boats) in its train; each carries goods on the roads from home.</summary>
    public int Carts { get; set; }

    /// <summary>Profit in 푼 over the last day it traded.</summary>
    public long LastProfit { get; set; }

    /// <summary>Profit in 푼 over its life; how famous the house is.</summary>
    public long Earned { get; set; }

    /// <summary>Grain it holds back, per commodity in thousandths of a unit.</summary>
    public long[] Hoard { get; }

    /// <summary>What it paid for the grain it holds, in 푼.</summary>
    public long HoardCost { get; set; }

    /// <summary>The court that owes the house a war loan, or -1.</summary>
    public int LentTo { get; set; } = -1;

    /// <summary>푼 the court still owes on its war loan, interest included.</summary>
    public long Lent { get; set; }

    /// <summary>The day the war loan was made.</summary>
    public int LentDay { get; set; }

    /// <summary>The last day the governor levied the house; once a season.</summary>
    public int LastLevyDay { get; set; } = int.MinValue / 2;

    public long LevyAmount => Math.Max(0, Capital / 5);

    public int LevyWaitDays(int day) => (int)Math.Clamp((long)LastLevyDay + CampaignWorld.LevyDays - day, 0, int.MaxValue);

    /// <summary>Thousandths of a unit held back in all.</summary>
    public long Hoarded
    {
        get
        {
            long sum = 0;
            for (int c = 0; c < Hoard.Length; c++)
            {
                sum += Hoard[c];
            }

            return sum;
        }
    }
}
