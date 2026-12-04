using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign.People;

/// <summary>How a culture's courts pass a seat on when its holder dies or is taken.</summary>
public enum SuccessionLaw : byte
{
    /// <summary>장자: the eldest grown child, then the spouse, then the house.</summary>
    Eldest,

    /// <summary>추대: the court raises its ablest member; the ruling house and a named heir weigh in the choice.</summary>
    Elective,

    /// <summary>지명: whoever the ruler named, else the eldest grown child.</summary>
    Chosen,

    /// <summary>무용: the most valorous of the ruler's children and house.</summary>
    Strongest,

    /// <summary>공개 활쏘기: any sworn adult officer can win the trial.</summary>
    OpenBow,

    /// <summary>성주 활쏘기: sitting governors compete, with an open trial if none can stand.</summary>
    LandedBow,

    /// <summary>The best tournament showing among governors of held towns.</summary>
    DucalJoust,

    /// <summary>The tournament also weighs the temple's support for a candidate in good standing.</summary>
    ChurchJoust,
}

/// <summary>Standing of a house, read off its prestige: 평민, 이름난 가문, 명문, 왕가.</summary>
public enum HouseRank : byte
{
    Common,
    Notable,
    Great,
    Royal,
}

/// <summary>
/// A house: the people who share a family name, its head and named heir, and the prestige its members gathered.
/// A house is founded when someone without one enters the world and keeps its record after the last member dies.
/// </summary>
public sealed class House
{
    public const int NotablePrestige = 100;
    public const int GreatPrestige = 300;
    public const int RoyalPrestige = 700;

    public House(int id, string name, ContentId culture, int founder, int foundedDay)
    {
        Id = id;
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Culture = culture;
        Founder = founder;
        FoundedDay = foundedDay;
        Head = founder;
    }

    public int Id { get; }

    /// <summary>The family name every member carries.</summary>
    public string Name { get; }

    public ContentId Culture { get; }

    public int Founder { get; }

    public int FoundedDay { get; }

    /// <summary>Id of the head of the house, or -1 once nobody is left.</summary>
    public int Head { get; set; }

    /// <summary>Id of the member the head named to follow them, or -1.</summary>
    public int Heir { get; set; } = -1;

    /// <summary>명망: never below zero; victories, seats and marriages raise it and the years wear it down.</summary>
    public int Prestige { get; set; }

    /// <summary>Region the house calls home, or -1.</summary>
    public int Seat { get; set; } = -1;

    /// <summary>How many times the headship passed from parent to child, counting the founder's.</summary>
    public int Generations { get; set; } = 1;

    /// <summary>위업: renown the house has earned and not yet spent on its legacies; every gain of prestige adds as much.</summary>
    public int Renown { get; set; }

    public const int LegacyTracks = 5;

    public const int MaxLegacy = 3;

    private readonly int[] _legacy = new int[LegacyTracks];

    /// <summary>Steps taken on a legacy track, 0..<see cref="MaxLegacy"/>.</summary>
    public int Legacy(LegacyTrack track) => _legacy[(int)track];

    public void SetLegacy(LegacyTrack track, int level) => _legacy[(int)track] = Math.Clamp(level, 0, MaxLegacy);

    /// <summary>Renown the next step on a track costs.</summary>
    public int LegacyCost(LegacyTrack track) => 150 * (Legacy(track) + 1);

    public HouseRank Rank => RankOf(Prestige);

    public static HouseRank RankOf(int prestige) =>
        prestige >= RoyalPrestige ? HouseRank.Royal : prestige >= GreatPrestige ? HouseRank.Great : prestige >= NotablePrestige ? HouseRank.Notable : HouseRank.Common;
}
