using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// 자아: everyone who is not played has a mind of their own. A person of the road takes up an aim that fits their
/// nature (a lord to serve, a name to make, a holy height to see, a foe to run down, someone to love, a home to go
/// back to) and rides there region by region; court members keep aims of their own that tilt their loyalty. People
/// who stand in the same place meet and talk, and grow friends, sworn kin, spouses or bitter foes, and settle a feud
/// with a duel. What anybody does becomes talk that spreads from the place it happened a region every couple of days,
/// and what people have heard steers where they go: the lord whose victories they hear of, the foe last seen at a
/// ford. New wanderers keep coming down onto the roads so the world never runs out of people.
/// The daily thinking reads the world only, each person with a random stream of their own, so it can run on many
/// cores and come out the same; what it decides is then done in id order with the souls' own stream.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Days a rumour is told before it is forgotten.</summary>
    public const int RumourDays = 40;

    /// <summary>Rumours the world keeps at once; the oldest go first.</summary>
    public const int MaxRumours = 240;

    /// <summary>Days a rumour takes to travel one region further.</summary>
    public const int RumourSpreadDays = 2;

    /// <summary>Conversations kept in the log for the client.</summary>
    public const int MaxTalks = 200;

    /// <summary>One in this many days two people standing in the same place sit down together.</summary>
    public const int MeetOdds = 4;

    /// <summary>Days before the same two meet again.</summary>
    public const int MeetAgainDays = 12;

    /// <summary>People who think in parallel at once; below this the day is thought through on one core.</summary>
    public const int ParallelSouls = 384;

    private const ulong SoulSeedSalt = 0x5017_A1E5_C0DE_B00BUL;
    private const int Unreachable = short.MaxValue;

    private readonly List<Soul> _souls = new();
    private readonly List<Rumour> _rumours = new();
    private readonly List<Conversation> _talks = new();
    private AimDef[] _aimDefs = Array.Empty<AimDef>();
    private RumourDef[] _rumourDefs = Array.Empty<RumourDef>();
    private TalkDef[] _talkDefs = Array.Empty<TalkDef>();
    private static readonly ContentId MarketCoworkerTalk = ContentId.Parse("core:talk/v_zz_market_coworkers");
    private int _marketCoworkerTalk = -1;
    private int[][] _rumourLinesOf = Array.Empty<int[]>();
    private short[] _hops = Array.Empty<short>();
    private int[][] _nearbySettlements = Array.Empty<int[]>();
    private int[][] _nearbyLand = Array.Empty<int[]>();
    private int[][] _nearbyWander = Array.Empty<int[]>();
    private int[][] _overseasWander = Array.Empty<int[]>();
    private List<Character>?[]? _localBlades;
    private DeterministicRandom _soulRandom = new(1);
    private ulong _soulSeed;
    private int _nextRumourId;
    private int _roadTarget;
    private int _eventScan;
    private SoulPlan[] _plans = Array.Empty<SoulPlan>();

    /// <summary>For tests: think on many cores (true) or one (false) whatever the head count; null leaves it to the count.</summary>
    internal bool? ThinkInParallel { get; set; }

    /// <summary>Aims people take up, in content order (souls name theirs by index).</summary>
    public IReadOnlyList<AimDef> AimList => _aimDefs;

    /// <summary>The lines rumours are told in, in content order.</summary>
    public IReadOnlyList<RumourDef> RumourLines => _rumourDefs;

    /// <summary>Conversations people can have, in content order.</summary>
    public IReadOnlyList<TalkDef> TalkList => _talkDefs;

    /// <summary>Every rumour still going round, oldest first.</summary>
    public IReadOnlyList<Rumour> Rumours => _rumours;

    /// <summary>The latest conversations held anywhere, oldest first.</summary>
    public IReadOnlyList<Conversation> Talks => _talks;

    /// <summary>The inner life of the person, or null for someone who has not had a day of their own yet.</summary>
    public Soul? SoulOf(int person) => person >= 0 && person < _souls.Count ? _souls[person] : null;

    /// <summary>The aim the person pursues now, or null.</summary>
    public AimDef? AimOf(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        return SoulOf(person.Id) is { Aim: >= 0 } soul && soul.Aim < _aimDefs.Length ? _aimDefs[soul.Aim] : null;
    }

    /// <summary>Regions between two regions over land and sea links; <see cref="short.MaxValue"/> when there is no way.</summary>
    public int Hops(int from, int to)
    {
        int n = _regions.Length;
        if (from < 0 || to < 0 || from >= n || to >= n || _hops.Length != n * n)
        {
            return Unreachable;
        }

        return _hops[from * n + to];
    }

    /// <summary>Whether the rumour has been carried as far as the region.</summary>
    public bool RumourKnownAt(Rumour rumour, int region)
    {
        ArgumentNullException.ThrowIfNull(rumour);
        return rumour.Knows(region);
    }

    /// <summary>What one hears in the region, newest first, at most <paramref name="max"/>.</summary>
    public List<Rumour> RumoursHeardAt(int region, int max = 12)
    {
        var heard = new List<Rumour>();
        for (int i = _rumours.Count - 1; i >= 0 && heard.Count < max; i--)
        {
            if (!_rumours[i].Debunked && RumourKnownAt(_rumours[i], region))
            {
                heard.Add(_rumours[i]);
            }
        }

        return heard;
    }

    /// <summary>The conversations the person took part in lately, newest first.</summary>
    public List<Conversation> TalksOf(int person, int max = 8)
    {
        var found = new List<Conversation>();
        for (int i = _talks.Count - 1; i >= 0 && found.Count < max; i--)
        {
            if (_talks[i].A == person || _talks[i].B == person)
            {
                found.Add(_talks[i]);
            }
        }

        return found;
    }

    /// <summary>Whether the person's own will is taking them somewhere, so the idle wandering of the road leaves them be.</summary>
    private bool SoulSteers(Character person) =>
        person.TravelTo >= 0 || IsOfficer(person) || (SoulOf(person.Id) is { Aim: >= 0 } soul && soul.Aim < _aimDefs.Length && IsRoadAim(_aimDefs[soul.Aim].Kind));

    private static bool IsRoadAim(AimKind kind) => kind is not (AimKind.Duty or AimKind.Rank);

    // ---------------------------------------------------------------- setting up

    private void InitSouls(ulong seed, int drifters)
    {
        _aimDefs = _content.Aims.ToArray();
        _rumourDefs = _content.Rumours.ToArray();
        _talkDefs = _content.Talks.ToArray();
        _marketCoworkerTalk = Array.FindIndex(_talkDefs, talk => talk.Id == MarketCoworkerTalk);
        int kinds = Enum.GetValues<RumourKind>().Length;
        var lines = new List<int>[kinds];
        for (int k = 0; k < kinds; k++)
        {
            lines[k] = new List<int>();
        }

        for (int i = 0; i < _rumourDefs.Length; i++)
        {
            lines[(int)_rumourDefs[i].Kind].Add(i);
        }

        _rumourLinesOf = new int[kinds][];
        for (int k = 0; k < kinds; k++)
        {
            _rumourLinesOf[k] = lines[k].ToArray();
        }

        _soulSeed = seed ^ SoulSeedSalt;
        _soulRandom = new DeterministicRandom(_soulSeed);
        _roadTarget = Math.Max(4, drifters);
        InitTemperament();
        BuildHops();
        EnsureSouls();
    }

    /// <summary>Breadth-first from every region over the links: the road distances people reckon by.</summary>
    private void BuildHops()
    {
        int n = _regions.Length;
        _hops = new short[n * n];
        Array.Fill(_hops, (short)Unreachable);
        var queue = new int[n];
        _nearbySettlements = new int[n][];
        _nearbyLand = new int[n][];
        _nearbyWander = new int[n][];
        _overseasWander = new int[n][];
        for (int s = 0; s < n; s++)
        {
            int head = 0;
            int tail = 0;
            _hops[s * n + s] = 0;
            queue[tail++] = s;
            while (head < tail)
            {
                int r = queue[head++];
                short d = _hops[s * n + r];
                int[] links = _links[r];
                for (int k = 0; k < links.Length; k++)
                {
                    int to = links[k];
                    if (_hops[s * n + to] == Unreachable)
                    {
                        _hops[s * n + to] = (short)(d + 1);
                        queue[tail++] = to;
                    }
                }
            }

            // Build the same candidate order the planner used when scanning the map. Its seeded picks keep
            // the same order and only look at the local row when a person needs a destination.
            var settlements = new List<int>();
            var land = new List<int>();
            var wander = new List<int>();
            var overseas = new List<int>();
            int continent = _sea[s] ? -1 : ContinentOf(s);
            for (int r = 0; r < n; r++)
            {
                if (_sea[r])
                {
                    continue;
                }

                int distance = _hops[s * n + r];
                if (distance <= 4)
                {
                    settlements.Add(r);
                }
                if (distance <= 6)
                {
                    land.Add(r);
                    if (distance >= 3)
                    {
                        wander.Add(r);
                    }
                }
                if (r != s && distance <= 16 && ContinentOf(r) != continent)
                {
                    overseas.Add(r);
                }
            }

            _nearbySettlements[s] = settlements.ToArray();
            _nearbyLand[s] = land.ToArray();
            _nearbyWander[s] = wander.ToArray();
            _overseasWander[s] = overseas.ToArray();
        }
    }

    private void EnsureSouls()
    {
        while (_souls.Count < _people.Count)
        {
            _souls.Add(new Soul(_souls.Count));
        }

        EnsureTemperaments();
    }

    // ---------------------------------------------------------------- every tick: talk from what happened

    /// <summary>Turns what happened since the last look into talk; runs at the end of every tick.</summary>
    private void SoulsStep()
    {
        OfficersStep();
        if (_eventScan > _events.Count)
        {
            _eventScan = 0;
        }

        int end = _events.Count;
        for (int i = _eventScan; i < end; i++)
        {
            RumourOfEvent(_events[i]);
        }

        _eventScan = _events.Count;
    }

    private void RumourOfEvent(CampaignEvent e)
    {
        switch (e.Kind)
        {
            case CampaignEventKind.Arrived:
                RememberDiscipleSchoolArrival(e);
                break;
            case CampaignEventKind.Marriage:
                StartRumour(RumourKind.Wed, e.CharacterA, e.CharacterB, e.Region, e.Faction, 3);
                break;
            case CampaignEventKind.TournamentHeld:
                StartRumour(RumourKind.Tournament, e.CharacterA, e.CharacterB, e.Region, e.Faction, 7);
                break;
            case CampaignEventKind.OutlawsGathered:
                StartRumour(RumourKind.Outlaws, e.CharacterA, -1, e.Region, -1, 3);
                break;
            case CampaignEventKind.LegendWon:
                StartRumour(RumourKind.Legend, e.CharacterA, -1, e.Region, e.Faction, 7);
                break;
            case CampaignEventKind.RegionCaptured:
                StartRumour(RumourKind.Conquest, -1, -1, e.Region, e.Faction, 4);
                break;
            case CampaignEventKind.CharacterLeft:
                if (Famous(e.CharacterA, 8))
                {
                    StartRumour(RumourKind.Left, e.CharacterA, -1, e.Region, e.Faction, 3);
                }

                break;
            case CampaignEventKind.CharacterRecruited:
                if (Famous(e.CharacterA, 8))
                {
                    StartRumour(RumourKind.Joined, e.CharacterA, -1, e.Region, e.Faction, 3);
                }

                break;
            case CampaignEventKind.NemesisAvenged:
                StartRumour(RumourKind.Avenged, e.CharacterA, e.CharacterB, e.Region, e.Faction, 5);
                break;
            case CampaignEventKind.SiteCleared:
                StartRumour(RumourKind.Cleared, e.CharacterA, -1, e.Region, -1, 4);
                break;
            case CampaignEventKind.Landfall:
                StartRumour(RumourKind.Landfall, e.CharacterA, -1, e.Region, -1, 4);
                break;
            case CampaignEventKind.CharacterDied:
                if (Famous(e.CharacterA, 20))
                {
                    StartRumour(RumourKind.Death, e.CharacterA, -1, e.Region, e.Faction, 4);
                }

                break;
            case CampaignEventKind.CharacterFell:
                StartRumour(RumourKind.Fell, e.CharacterA, -1, e.Region, e.Faction, 5);
                break;
            case CampaignEventKind.CharacterCaptured:
                if (Famous(e.CharacterA, 10))
                {
                    StartRumour(RumourKind.Captured, e.CharacterA, -1, e.Region, e.Faction, 4);
                }

                break;
            default:
                break;
        }
    }

    private bool Famous(int person, int fame) => CharacterById(person) is { } who && (who.Fame >= fame || IsHero(who.Id));

    /// <summary>Starts a piece of talk at the region: farther for the greater news and the better known.</summary>
    internal Rumour? StartRumour(RumourKind kind, int subject, int other, int region, int faction, int reach, int planter = -1)
    {
        if (region < 0 || region >= _regions.Length)
        {
            return null;
        }

        int fame = CharacterById(subject)?.Fame ?? 0;
        int maxReach = Math.Clamp(reach + Math.Min(3, fame / 30), 1, 12);
        int[] lines = _rumourLinesOf.Length > (int)kind ? _rumourLinesOf[(int)kind] : Array.Empty<int>();
        int line = -1;
        if (lines.Length > 0)
        {
            int total = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                total += _rumourDefs[lines[i]].Weight;
            }

            int roll = _soulRandom.NextInt(total);
            for (int i = 0; i < lines.Length; i++)
            {
                roll -= _rumourDefs[lines[i]].Weight;
                if (roll < 0)
                {
                    line = lines[i];
                    break;
                }
            }
        }

        var rumour = new Rumour(_nextRumourId++, Day, kind, subject, other, region, faction, line, maxReach)
        {
            Planter = planter,
            Swell = planter >= 0 ? 40 + (int)(RumourMix(_nextRumourId, region, Day) % 40) : 10 + (int)(RumourMix(_nextRumourId, region, Day) % 35),
        };
        rumour.Tell(region);
        _rumours.Add(rumour);
        if (_rumours.Count > MaxRumours)
        {
            _rumours.RemoveAt(0);
        }

        return rumour;
    }

    /// <summary>The generals of a decided battle remember it, and the talk of it starts where it was fought.</summary>
    private void SoulsAfterBattle(Character? winner, Character? loser, int region)
    {
        if (winner is null)
        {
            return;
        }

        EnsureSouls();
        int loserId = loser?.Id ?? -1;
        _souls[winner.Id].Remember(new Memory(Day, MemoryKind.BeatInBattle, loserId, region, 0));
        if (loser is not null)
        {
            _souls[loser.Id].Remember(new Memory(Day, MemoryKind.BeatenInBattle, winner.Id, region, 0));
        }

        if (winner.Fame >= 15 || (loser?.Fame ?? 0) >= 15 || IsHero(winner.Id) || (loser is not null && IsHero(loser.Id)))
        {
            StartRumour(RumourKind.Victory, winner.Id, loserId, region, winner.Faction, 4);
        }
    }

    /// <summary>The person walked out of a court: court aims end there, and they remember the court they left.</summary>
    private void SoulsOnLeave(Character person, int faction)
    {
        EnsureSouls();
        Soul soul = _souls[person.Id];
        if (soul.Aim >= 0 && soul.Aim < _aimDefs.Length && !IsRoadAim(_aimDefs[soul.Aim].Kind))
        {
            soul.ClearAim();
        }

        soul.Remember(new Memory(Day, MemoryKind.LeftCourt, RulerOf(faction)?.Id ?? -1, person.Region, faction));
        soul.RestUntil = Day + 2;
    }

    // ---------------------------------------------------------------- court aims and loyalty

    /// <summary>What a court member's own aim does to the loyalty they drift toward.</summary>
    private int SoulLoyaltyShift(Character person) => CourtCompanyShift(person) + AimLoyaltyShift(person);

    private int AimLoyaltyShift(Character person)
    {
        if (SoulOf(person.Id) is not { Aim: >= 0 } soul || soul.Aim >= _aimDefs.Length)
        {
            return 0;
        }

        AimDef aim = _aimDefs[soul.Aim];
        switch (aim.Kind)
        {
            case AimKind.Duty:
                return 6;
            case AimKind.Rank:
                return Day - soul.Since < aim.Days / 2 ? 4 : -6;
            case AimKind.Homecoming:
                return -12;
            case AimKind.Wander:
                return -8;
            case AimKind.Vengeance:
            {
                Character? foe = CharacterById(soul.TargetPerson);
                if (foe is null || foe.Faction < 0 || person.Faction < 0)
                {
                    return 0;
                }

                return AtWar(person.Faction, foe.Faction) ? 6 : -4;
            }

            default:
                return 0;
        }
    }

    // ---------------------------------------------------------------- the daily round

    /// <summary>What a person decided in the morning: a new aim and where it leads, a step on the road, or an aim reached or given up.</summary>
    private struct SoulPlan
    {
        public SoulAct Act;
        public int Aim;
        public int Target;
        public int TargetPerson;
        public int TargetFaction;
        public int Hop;
        public int Mission;
    }

    private enum SoulAct : byte
    {
        None,
        Choose,
        Ride,
        Arrive,
        Retarget,
        GiveUp,
        Drop,
    }

    /// <summary>Once a day, after the rest of the world has had its day.</summary>
    private void SoulsDaily()
    {
        EnsureSouls();
        TemperDaily();
        HabitsDaily();
        DreadDaily();
        OfficersDaily();
        SpreadRumours();

        // Those who stand somewhere at day's end sit down together before the morning takes them on.
        Meetings();
        HeroGreetings();
        GatherLocalBlades();
        int n = _people.Count;
        if (_plans.Length < n)
        {
            _plans = new SoulPlan[Math.Max(n, _plans.Length * 2)];
        }

        SoulPlan[] plans = _plans;
        if (ThinkInParallel ?? n >= ParallelSouls)
        {
            Parallel.For(0, n, i => plans[i] = Think(_people[i], _souls[i]));
        }
        else
        {
            for (int i = 0; i < n; i++)
            {
                plans[i] = Think(_people[i], _souls[i]);
            }
        }

        for (int i = 0; i < n; i++)
        {
            Act(_people[i], _souls[i], plans[i]);
        }

        NewWanderers();
    }

    private void GatherLocalBlades()
    {
        var byRegion = _localBlades ??= new List<Character>?[_regions.Length];
        foreach (var blades in byRegion)
        {
            blades?.Clear();
        }

        // Snapshot after the day's meetings, before planning. Workers only read these lists.
        foreach (Character person in _people)
        {
            if (person.IsAlive && person.Fame >= 40)
            {
                int region = LocationOf(person);
                if ((uint)region < (uint)_regions.Length && !_sea[region])
                {
                    (byRegion[region] ??= new List<Character>()).Add(person);
                }
            }
        }
    }

    /// <summary>Whether the person has a will the souls play out: grown, free, not played, not riding in someone's company.</summary>
    private bool HasOwnWill(Character person) =>
        person.IsAlive && !IsHero(person.Id) && person.HeldBy < 0 && person.Follows < 0 && person.IsAdultAt(Day, DaysPerYear)
        && (person.Spouse < 0 || !IsHero(person.Spouse))
        && person.Post is CharacterPost.Drifter or CharacterPost.Courtier or CharacterPost.General or CharacterPost.Governor;

    private DeterministicRandom MorningRandom(int person)
    {
        ulong x = _soulSeed ^ ((ulong)(uint)Day * 0x9E37_79B9_7F4A_7C15UL) ^ ((ulong)(uint)person * 0xBF58_476D_1CE4_E5B9UL);
        x ^= x >> 31;
        x *= 0x94D0_49BB_1331_11EBUL;
        x ^= x >> 29;
        return new DeterministicRandom(x);
    }

    /// <summary>The morning's thinking: reads the world, decides, changes nothing.</summary>
    private SoulPlan Think(Character person, Soul soul)
    {
        var plan = new SoulPlan { Act = SoulAct.None, Aim = -1, Target = -1, TargetPerson = -1, TargetFaction = -1, Hop = -1, Mission = -1 };
        if (soul.Officer >= 0)
        {
            // Riding to war beside someone: the campaign is their road until they are let go.
            return plan;
        }

        if (!HasOwnWill(person))
        {
            if (soul.Aim >= 0 && (!person.IsAlive || IsHero(person.Id) || person.Post is CharacterPost.Prisoner or CharacterPost.Companion or CharacterPost.Captain or CharacterPost.Chief or CharacterPost.Ruler))
            {
                plan.Act = SoulAct.Drop;
            }

            return plan;
        }

        bool road = person.Post == CharacterPost.Drifter;
        if (road && person.TravelTo < 0 && ReliefReturnIntentOf(soul) is { } returning
            && person.Region != returning.Region && MissionOf(person.Id) is null
            && MayTravel(person) && !InnStaysOrReturns(soul) && !InnKeepingRoom(soul))
        {
            // Continue a homecoming even if an intermediate stop was also the person's old aim.
            plan.Hop = RefugeeHomeHop(person.Region, returning.Region, returning.Value);
            plan.Act = plan.Hop >= 0 ? SoulAct.Ride : SoulAct.None;
            return plan;
        }

        DeterministicRandom rng = MorningRandom(person.Id);
        if (soul.Aim >= 0 && soul.Aim < _aimDefs.Length)
        {
            AimDef aim = _aimDefs[soul.Aim];
            if (IsRoadAim(aim.Kind) != road && !(aim.Kind is AimKind.Homecoming or AimKind.Wander or AimKind.Vengeance))
            {
                plan.Act = SoulAct.Drop;
                return plan;
            }

            if (Day - soul.Since > aim.Days)
            {
                plan.Act = SoulAct.GiveUp;
                return plan;
            }

            if (!road)
            {
                // A court member pursues their aim at court; only reaching it is news.
                plan.Act = CourtAimReached(person, soul, aim) ? SoulAct.Arrive : SoulAct.None;
                return plan;
            }

            if (person.TravelTo >= 0 || !MayTravel(person))
            {
                return plan;
            }

            int here = person.Region;
            if (aim.Kind is AimKind.Vengeance or AimKind.Love && soul.TargetPerson >= 0)
            {
                Character? other = CharacterById(soul.TargetPerson);
                if (other is null || !other.IsAlive || (aim.Kind == AimKind.Love && other.Spouse >= 0 && other.Spouse != person.Id))
                {
                    plan.Act = SoulAct.GiveUp;
                    return plan;
                }

                int heard = HeardWhere(other, here);
                if (heard >= 0 && heard != soul.Target)
                {
                    plan.Act = SoulAct.Retarget;
                    plan.Target = heard;
                    return plan;
                }
            }

            if (soul.Target < 0 || soul.Target == here)
            {
                plan.Act = SoulAct.Arrive;
                return plan;
            }

            int hop = NextHop(here, soul.Target, rng);
            if (hop < 0)
            {
                plan.Act = SoulAct.GiveUp;
                return plan;
            }

            plan.Act = SoulAct.Ride;
            plan.Hop = hop;
            return plan;
        }

        if (Day < soul.RestUntil || rng.NextInt(3) != 0)
        {
            return plan;
        }

        if (road && person.Region >= 0 && FindReliefErrand(person, person.Region) is { } relief)
        {
            AiPersonality nature = PersonalityOf(person);
            bool hasReason = person.Silver <= relief.RewardSilver * 3L || nature.Greed >= 25
                || nature.Compassion + Math.Max(0, nature.Zeal) / 2 >= 45;
            int index = hasReason ? Array.FindIndex(_aimDefs, aim => aim.Kind == AimKind.Fortune) : -1;
            if (index >= 0)
            {
                plan.Act = SoulAct.Choose;
                plan.Aim = index;
                PlanReliefDelivery(ref plan, relief);
                return plan;
            }
        }

        if (road && ChooseFavorReunionHop(person, soul) is >= 0 and var reunion)
        {
            plan.Hop = reunion;
            plan.Act = SoulAct.Ride;
            return plan;
        }

        // Former commanders can visit their contacts between commitments. The personal route is planned in the
        // same read-only morning pass as other journeys, before any traveller leaves.
        if (road && person.Battles > 0 && person.Relations.Count > 0
            && ChooseUncommittedRide(person) is >= 0 and var visit)
        {
            plan.Hop = visit;
            plan.Act = SoulAct.Ride;
            return plan;
        }

        ChooseAim(person, soul, road, rng, ref plan);
        return plan;
    }

    private bool CourtAimReached(Character person, Soul soul, AimDef aim) => aim.Kind switch
    {
        AimKind.Rank => person.Rank > soul.Target,
        AimKind.Duty => Day - soul.Since >= aim.Days / 2 && person.Loyalty >= 60,
        _ => false,
    };

    /// <summary>A safe seasonal shortcut or the next step on the ordinary road toward the goal.</summary>
    private int NextHop(int from, int to, DeterministicRandom rng)
    {
        int d = Hops(from, to);
        if (d == 0)
        {
            return -1;
        }

        int crossing = SeasonalRoadShortcut(from, to, d);
        if (crossing >= 0 || d >= Unreachable)
        {
            return crossing;
        }

        int[] links = _links[from];
        int count = 0;
        for (int k = 0; k < links.Length; k++)
        {
            if (Hops(links[k], to) == d - 1)
            {
                count++;
            }
        }

        if (count == 0)
        {
            return -1;
        }

        int pick = rng.NextInt(count);
        for (int k = 0; k < links.Length; k++)
        {
            if (Hops(links[k], to) == d - 1 && pick-- == 0)
            {
                return links[k];
            }
        }

        return -1;
    }

    private int SeasonalRoadShortcut(int from, int target, int ordinaryHops)
    {
        if (!_travelLinks.TryGetValue(from, out int[]? links))
        {
            return -1;
        }

        int crossing = -1;
        for (int i = _links[from].Length; i < links.Length; i++)
        {
            int shore = links[i];
            int hops = Hops(shore, target) + 1;
            if (hops < ordinaryHops && CanCompleteSeasonalCrossing(from, shore, Tick, TravelTicks(from, shore)))
            {
                crossing = shore;
                ordinaryHops = hops;
            }
        }

        return crossing;
    }

    /// <summary>Where the person was last heard of, by the newest talk known at the region; their real place when they are near; else -1.</summary>
    private int HeardWhere(Character other, int region)
    {
        int real = LocationOf(other);
        if (real >= 0 && Hops(region, real) <= 2)
        {
            return real;
        }

        for (int i = _rumours.Count - 1; i >= 0; i--)
        {
            Rumour rumour = _rumours[i];
            if ((rumour.Subject == other.Id || rumour.Other == other.Id) && RumourKnownAt(rumour, region))
            {
                return rumour.Region;
            }
        }

        return -1;
    }

    /// <summary>How the talk heard in the region speaks of the court: victories and prizes for, defeats and slights against.</summary>
    private int KnownRenown(int region, int faction)
    {
        int score = 0;
        for (int i = 0; i < _rumours.Count; i++)
        {
            Rumour rumour = _rumours[i];
            if (rumour.Faction != faction || !RumourKnownAt(rumour, region))
            {
                continue;
            }

            // Talk that has swollen on its way weighs more than the plain truth would.
            int weight = (2 + TwistAt(rumour, region)) / 2;
            score += weight * rumour.Kind switch
            {
                RumourKind.Victory or RumourKind.Tournament or RumourKind.Legend or RumourKind.Conquest or RumourKind.Joined or RumourKind.Praise or RumourKind.ReliefDelivered => 1,
                RumourKind.Spurned or RumourKind.Left or RumourKind.Fell or RumourKind.Captured or RumourKind.Slander or RumourKind.Unrest or RumourKind.Burned
                    or RumourKind.Misled or RumourKind.Ambushed => -1,
                _ => 0,
            };
        }

        return Math.Clamp(score, -5, 8);
    }

    private void ChooseAim(Character person, Soul soul, bool road, DeterministicRandom rng, ref SoulPlan plan)
    {
        Span<int> weights = stackalloc int[_aimDefs.Length];
        int total = 0;
        for (int a = 0; a < _aimDefs.Length; a++)
        {
            int w = AimWeight(person, soul, _aimDefs[a], road);
            weights[a] = w;
            total += w;
        }

        // A few tries: the first pick may find nowhere to go.
        for (int attempt = 0; attempt < 3 && total > 0; attempt++)
        {
            int roll = rng.NextInt(total);
            int pick = 0;
            while (roll >= weights[pick])
            {
                roll -= weights[pick];
                pick++;
            }

            if (AimTarget(person, soul, _aimDefs[pick], rng, ref plan))
            {
                plan.Act = SoulAct.Choose;
                plan.Aim = pick;
                return;
            }

            total -= weights[pick];
            weights[pick] = 0;
        }
    }

    /// <summary>How strongly the person leans to the aim now; 0 when it does not fit their life at all.</summary>
    private int AimWeight(Character person, Soul soul, AimDef aim, bool road)
    {
        int age = person.AgeAt(Day, DaysPerYear);
        int here = LocationOf(person);
        bool court = !road;
        switch (aim.Kind)
        {
            case AimKind.Duty:
            case AimKind.Rank:
                if (!court || (aim.Kind == AimKind.Rank && person.Rank >= Character.MaxRank))
                {
                    return 0;
                }

                break;
            case AimKind.Homecoming:
                if (here < 0 || _regionData[here].Culture == person.Culture || (age < 30 && person.Stress < 40))
                {
                    return 0;
                }

                if (court && (person.Faction < 0 || _factions[person.Faction].Culture == person.Culture || age < 40))
                {
                    return 0;
                }

                break;
            case AimKind.Wander:
                if (court && !person.HasTrait(CharacterTrait.Wanderer))
                {
                    return 0;
                }

                break;
            case AimKind.Vengeance:
                if (Foe(person) is null)
                {
                    return 0;
                }

                break;
            case AimKind.Love:
                if (!road || person.Spouse >= 0 || age < 18 || age > 45)
                {
                    return 0;
                }

                break;
            default:
                if (court)
                {
                    return 0;
                }

                break;
        }

        int weight = aim.Weight;
        for (int t = 0; t < aim.Traits.Count; t++)
        {
            if (person.HasTrait(aim.Traits[t].Trait))
            {
                weight += aim.Traits[t].Weight;
            }
        }

        for (int f = 0; f < aim.Facets.Count; f++)
        {
            weight += aim.Facets[f].Weight * soul.FacetOf(aim.Facets[f].Facet) / 50;
        }

        if (aim.Kind == AimKind.Service)
        {
            if (Sought(person.Id))
            {
                return 0;
            }

            weight += person.Fame >= 20 ? 2 : 0;
            weight += soul.Fulfilled >= 2 ? 2 : 0;
        }
        else if (aim.Kind == AimKind.Glory && person.Valour >= 50)
        {
            weight += 2;
        }
        else if (aim.Kind == AimKind.Fortune && person.Silver < 40)
        {
            weight += 3;
        }

        weight += AspirationAimBias(person.Id, aim.Kind);
        return Math.Max(0, weight);
    }

    /// <summary>The nemesis, or the person most hated (relation -60 or worse), alive; else null.</summary>
    private Character? Foe(Character person)
    {
        if (CharacterById(person.Nemesis) is { IsAlive: true } nemesis)
        {
            return nemesis;
        }

        Character? worst = null;
        int low = -59;
        for (int i = 0; i < person.Relations.Count; i++)
        {
            Relation relation = person.Relations[i];
            if (relation.Value < low && CharacterById(relation.Other) is { IsAlive: true } other)
            {
                low = relation.Value;
                worst = other;
            }
        }

        return worst;
    }

    /// <summary>Picks where the aim takes the person; false when there is nowhere it could.</summary>
    private bool AimTarget(Character person, Soul soul, AimDef aim, DeterministicRandom rng, ref SoulPlan plan)
    {
        int here = LocationOf(person);
        if (here < 0)
        {
            return false;
        }

        switch (aim.Kind)
        {
            case AimKind.Duty:
                return true;
            case AimKind.Rank:
                plan.Target = person.Rank;
                return true;
            case AimKind.Service:
                return ServiceTarget(person, soul, here, aim.Friend, rng, ref plan);
            case AimKind.Fortune:
                return FortuneTarget(person, here, rng, ref plan);
            case AimKind.Glory:
                return GloryTarget(person, here, rng, ref plan);
            case AimKind.Pilgrimage:
                return PilgrimTarget(person, here, aim, rng, ref plan);
            case AimKind.Vengeance:
            {
                Character? foe = Foe(person);
                if (foe is null)
                {
                    return false;
                }

                plan.TargetPerson = foe.Id;
                plan.Target = HeardWhere(foe, here);
                if (plan.Target < 0)
                {
                    // Nothing heard: ask at the nearest seat.
                    plan.Target = NearestSeat(here);
                }

                return plan.Target >= 0;
            }

            case AimKind.Love:
                return LoveTarget(person, here, ref plan);
            case AimKind.Homecoming:
            {
                int best = -1;
                int bestScore = int.MaxValue;
                for (int r = 0; r < _regions.Length; r++)
                {
                    if (_sea[r] || _regionData[r].Culture != person.Culture)
                    {
                        continue;
                    }

                    int score = Hops(here, r) * 2 - (_regionData[r].Capital ? 3 : 0);
                    if (Hops(here, r) < Unreachable && score < bestScore)
                    {
                        bestScore = score;
                        best = r;
                    }
                }

                plan.Target = best;
                return best >= 0;
            }

            case AimKind.Learning:
            {
                Ability skill = AbilityNamed(aim.Ability) ?? Ability.Wisdom;
                int best = -1;
                int bestScore = int.MinValue;
                for (int f = 0; f < _factions.Length; f++)
                {
                    int seat = CapitalOf(f);
                    if (seat < 0 || RulerOf(f) is not { IsAlive: true } ruler || Hops(here, seat) >= Unreachable || seat == here)
                    {
                        continue;
                    }

                    int teacher = BestAtCourt(f, skill);
                    if (teacher <= person.Get(skill))
                    {
                        continue;
                    }

                    int score = teacher - Hops(here, seat) * 3 + rng.NextInt(8);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = seat;
                        plan.TargetFaction = f;
                        plan.TargetPerson = ruler.Id;
                    }
                }

                plan.Target = best;
                return best >= 0;
            }

            case AimKind.Wander:
            {
                int[] destinations = aim.Abroad ? _overseasWander[here] : _nearbyWander[here];
                if (destinations.Length == 0)
                {
                    return false;
                }

                Explorer? explorer = ExplorerOf(person.Id);
                int fresh = 0;
                foreach (int region in destinations)
                {
                    fresh += explorer?.Regions[region] == RegionKnowledge.Visited ? 0 : 1;
                }

                int pick = rng.NextInt(fresh > 0 ? fresh : destinations.Length);
                foreach (int region in destinations)
                {
                    if ((fresh == 0 || explorer?.Regions[region] != RegionKnowledge.Visited) && pick-- == 0)
                    {
                        plan.Target = region;
                        return true;
                    }
                }

                return false;
            }

            default:
                return false;
        }
    }

    /// <summary>The best the court has at an ability: its ruler and the generals and courtiers about them.</summary>
    private int BestAtCourt(int faction, Ability ability)
    {
        int best = 0;
        for (int i = 0; i < _people.Count; i++)
        {
            Character other = _people[i];
            if (other.IsAlive && other.Faction == faction && other.Post is CharacterPost.Ruler or CharacterPost.General or CharacterPost.Courtier or CharacterPost.Governor)
            {
                best = Math.Max(best, other.Get(ability));
            }
        }

        return best;
    }

    private int NearestSeat(int here)
    {
        int best = -1;
        int bestHops = Unreachable;
        for (int f = 0; f < _factions.Length; f++)
        {
            int seat = CapitalOf(f);
            if (seat >= 0 && seat != here && Hops(here, seat) < bestHops)
            {
                bestHops = Hops(here, seat);
                best = seat;
            }
        }

        return best;
    }

    private bool ServiceTarget(Character person, Soul soul, int here, bool followFriend, DeterministicRandom rng, ref SoulPlan plan)
    {
        int best = -1;
        int bestScore = int.MinValue;
        for (int f = 0; f < _factions.Length; f++)
        {
            int seat = CapitalOf(f);
            Character? ruler = RulerOf(f);
            if (seat < 0 || ruler is null || !ruler.IsAlive || Hops(here, seat) >= Unreachable)
            {
                continue;
            }

            int regard = person.RelationWith(ruler.Id);
            if (regard <= -30 || Spurned(soul, f, 120))
            {
                continue;
            }

            int score = 20 + ruler.Charm / 3 + Math.Min(30, ruler.Fame / 3) + OwnedRegions(f) * 2 + regard / 2 + KnownRenown(here, f) * 5 - Hops(here, seat) * 3;
            if (_factions[f].Culture == person.Culture)
            {
                score += 25;
            }

            if (followFriend)
            {
                // Someone dear serves there.
                int friend = 0;
                for (int i = 0; i < person.Relations.Count; i++)
                {
                    if (person.Relations[i].Value >= 40 && CharacterById(person.Relations[i].Other) is { IsAlive: true } dear && dear.Faction == f)
                    {
                        friend = Math.Max(friend, person.Relations[i].Value);
                    }
                }

                if (friend == 0)
                {
                    continue;
                }

                score += friend;
            }

            score += rng.NextInt(12);
            if (score > bestScore)
            {
                bestScore = score;
                best = f;
            }
        }

        if (best < 0)
        {
            return false;
        }

        plan.TargetFaction = best;
        plan.Target = CapitalOf(best);
        plan.TargetPerson = RulerOf(best)!.Id;
        return true;
    }

    /// <summary>Whether the person left the court, or was turned away by it, in the last <paramref name="days"/> days.</summary>
    private bool Spurned(Soul soul, int faction, int days)
    {
        for (int i = soul.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = soul.Memories[i];
            if (Day - memory.Day > days)
            {
                break;
            }

            if (memory.Kind is MemoryKind.TurnedAway or MemoryKind.LeftCourt && memory.Value == faction)
            {
                return true;
            }
        }

        return false;
    }

    private static void PlanReliefDelivery(ref SoulPlan plan, Mission mission)
    {
        plan.Mission = mission.Id;
        plan.Target = mission.Region;
        plan.TargetFaction = mission.Faction;
    }

    private bool FortuneTarget(Character person, int here, DeterministicRandom rng, ref SoulPlan plan)
    {
        // An errand off the board of the land's court, once it has hung there a few days unclaimed.
        if (!_sea[here] && _regions[here].Owner >= 0)
        {
            if (FindReliefErrand(person, here) is { } relief)
            {
                PlanReliefDelivery(ref plan, relief);
                return true;
            }

            for (int i = 0; i < _missions.Count; i++)
            {
                Mission mission = _missions[i];
                if (mission.Public && mission.Kind == MissionKind.Courier && mission.Faction == _regions[here].Owner && mission.OfferedTo < 0
                    && Day - mission.IssuedDay >= 3 && TakeObstacle(person, mission) is null && Hops(here, mission.Region) < Unreachable)
                {
                    plan.Mission = mission.Id;
                    plan.Target = mission.Region;
                    return true;
                }
            }
        }

        int best = -1;
        int bestScore = int.MinValue;
        foreach (int r in _nearbySettlements[here])
        {
            if (r == here)
            {
                continue;
            }

            int d = Hops(here, r);
            int score = _regionRealm[r].Development * 6 - d * 3 + rng.NextInt(6);
            if (score > bestScore)
            {
                bestScore = score;
                best = r;
            }
        }

        plan.Target = best;
        return best >= 0;
    }

    private bool GloryTarget(Character person, int here, DeterministicRandom rng, ref SoulPlan plan)
    {
        if (_tournamentHost >= 0 && CapitalOf(_tournamentHost) is int seat and >= 0 && Hops(here, seat) <= 10 && person.Valour >= TournamentMinValour)
        {
            plan.Target = seat;
            plan.TargetFaction = _tournamentHost;
            return true;
        }

        int best = -1;
        int bestScore = int.MaxValue;
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (!army.IsAlive || !army.Outlaw || army.Node < 0)
            {
                continue;
            }

            int d = Hops(here, army.Node);
            int score = d * 4 + rng.NextInt(4);
            if (d <= 6 && score < bestScore)
            {
                bestScore = score;
                best = army.Node;
            }
        }

        if (best < 0)
        {
            // The same nearest blade wins. At equal distance, the lowest person id still wins.
            foreach (int region in _nearbyLand[here])
            {
                int score = Hops(here, region) * 4;
                if (region == here || score > bestScore || _localBlades![region] is not { } blades)
                {
                    continue;
                }

                foreach (Character other in blades)
                {
                    if (other.Id != person.Id && other.Valour > person.Valour - 10
                        && (score < bestScore || other.Id < plan.TargetPerson))
                    {
                        bestScore = score;
                        best = region;
                        plan.TargetPerson = other.Id;
                        break;
                    }
                }
            }
        }

        plan.Target = best;
        return best >= 0;
    }

    private bool PilgrimTarget(Character person, int here, AimDef aim, DeterministicRandom rng, ref SoulPlan plan)
    {
        int faith = FaithOf(person);
        if (aim.PreferHolySites && PublicPilgrimageFaith(faith))
        {
            int[] holy = HolySitesOf(faith).Where(site => Hops(here, site) is >= 2 and <= 14).ToArray();
            if (holy.Length > 0)
            {
                plan.Target = holy[rng.NextInt(holy.Length)];
                return true;
            }
        }

        int count = 0;
        for (int s = 0; s < _sites.Count; s++)
        {
            if (PilgrimFits(_sites[s], here, aim))
            {
                count++;
            }
        }

        if (count == 0)
        {
            return false;
        }

        int pick = rng.NextInt(count);
        for (int s = 0; s < _sites.Count; s++)
        {
            if (PilgrimFits(_sites[s], here, aim) && pick-- == 0)
            {
                plan.Target = _sites[s].Region;
                plan.Mission = s;
                return true;
            }
        }

        return false;
    }

    private bool PilgrimFits(Site site, int here, AimDef aim)
    {
        SiteCategory category = _siteKindDefs[site.Kind].Category;
        bool fits = aim.Sites.Count > 0 ? Contains(aim.Sites, category) : category is SiteCategory.Shrine or SiteCategory.Wonder || site.Landmark >= 0;
        int d = Hops(here, site.Region);
        return fits && d is >= 2 and <= 14;
    }

    private static bool Contains(IReadOnlyList<SiteCategory> list, SiteCategory category)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] == category)
            {
                return true;
            }
        }

        return false;
    }

    private bool LoveTarget(Character person, int here, ref SoulPlan plan)
    {
        int age = person.AgeAt(Day, DaysPerYear);
        Character? best = null;
        int bestScore = 9;
        int maximumPeaceBonus = _housePeace.Count == 0 ? 0 : SharedMealMarriageBonus;
        for (int i = 0; i < person.Relations.Count; i++)
        {
            Relation relation = person.Relations[i];
            if (relation.Value + maximumPeaceBonus <= bestScore
                || CharacterById(relation.Other) is not { } other || !MayCourt(person, other, age))
            {
                continue;
            }

            int score = relation.Value + HouseMarriagePeaceBonus(person, other);
            if (score <= bestScore)
                continue;

            int at = LocationOf(other);
            if (at < 0 || Hops(here, at) > 8)
            {
                continue;
            }

            bestScore = score;
            best = other;
        }

        if (best is not null)
        {
            plan.TargetPerson = best.Id;
            plan.Target = LocationOf(best);
            return true;
        }

        // Nobody in mind yet: go where people gather.
        int seat = -1;
        int crowd = 0;
        foreach (int r in _nearbySettlements[here])
        {
            int folk = _regionRealm[r].Development * 2 + (_regionData[r].Capital ? 3 : 0);
            if (folk > crowd)
            {
                crowd = folk;
                seat = r;
            }
        }

        plan.Target = seat;
        return seat >= 0;
    }

    private bool MayCourt(Character person, Character other, int age)
    {
        if (!other.IsAlive || other.Sex == person.Sex || other.Spouse >= 0 || IsHero(other.Id) || AreKin(person, other)
            || other.Post is not (CharacterPost.Drifter or CharacterPost.Captain) || other.Follows >= 0)
        {
            return false;
        }

        int otherAge = other.AgeAt(Day, DaysPerYear);
        return otherAge >= 18 && otherAge <= 50 && Math.Abs(otherAge - age) <= 15;
    }

    // ---------------------------------------------------------------- doing what was decided

    private void Act(Character person, Soul soul, SoulPlan plan)
    {
        switch (plan.Act)
        {
            case SoulAct.Drop:
                soul.ClearAim();
                break;
            case SoulAct.GiveUp:
            {
                int aim = soul.Aim;
                soul.ClearAim();
                soul.Abandoned++;
                soul.RestUntil = Day + 4;
                soul.Remember(new Memory(Day, MemoryKind.GaveUp, -1, LocationOf(person), aim));
                AddStress(person, 5);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.AimAbandoned, LocationOf(person), -1, -1, person.Faction, person.Id, Value: aim));
                break;
            }

            case SoulAct.Choose:
            {
                Mission? proposed = plan.Mission >= 0 ? MissionById(plan.Mission) : null;
                if (proposed is { Kind: MissionKind.DeliverRelief } && TakeObstacle(person, proposed) is not null)
                {
                    // Another courier may have accepted this relief job during the same planning step.
                    break;
                }

                soul.Aim = plan.Aim;
                soul.Target = plan.Target;
                soul.TargetPerson = plan.TargetPerson;
                soul.TargetFaction = plan.TargetFaction;
                soul.Since = Day;
                if (_aimDefs[plan.Aim].Kind == AimKind.Fortune && proposed is { } mission && TakeObstacle(person, mission) is null)
                {
                    mission.State = MissionState.Taken;
                    mission.Assignee = person.Id;
                    _events.Add(new CampaignEvent(Tick, CampaignEventKind.MissionTaken, mission.Region, mission.TargetArmy, -1, mission.Faction, person.Id, Value: (int)mission.Kind));
                    ConsiderReliefVow(person, mission);
                }

                _events.Add(new CampaignEvent(Tick, CampaignEventKind.AimTaken, LocationOf(person), -1, -1, person.Faction, person.Id, soul.TargetPerson, Value: plan.Aim, Amount: plan.Target));
                break;
            }

            case SoulAct.Retarget:
                soul.Target = plan.Target;
                break;
            case SoulAct.Ride:
                if (!IsWorkingMarketShift(person) && MayTravel(person) && person.TravelTo < 0 && Adjacent(person.Region, plan.Hop) && !InnKeepingRoom(soul))
                {
                    int hop = InnReturnHop(person, soul, plan.Hop) ?? RefugeeReturnHop(person, soul, plan.Hop);
                    if (hop < 0)
                    {
                        break;
                    }

                    int ticks = TravelTicks(person.Region, hop);
                    if (CanCompleteSeasonalCrossing(person.Region, hop, Tick, ticks))
                    {
                        person.TravelTo = hop;
                        person.ArriveTick = Tick + ticks;
                        soul.Steps++;
                    }
                }

                break;
            case SoulAct.Arrive:
                Arrive(person, soul);
                break;
            default:
                break;
        }
    }

    /// <summary>The person stands where their aim took them (or, for a court aim, has got what they wanted): what it comes to.</summary>
    private void Arrive(Character person, Soul soul)
    {
        if (soul.Aim < 0 || soul.Aim >= _aimDefs.Length)
        {
            return;
        }

        AimDef aim = _aimDefs[soul.Aim];
        int here = LocationOf(person);
        switch (aim.Kind)
        {
            case AimKind.Service:
                OfferService(person, soul, aim, here);
                return;
            case AimKind.Fortune:
            {
                if (MissionOf(person.Id) is not null)
                {
                    // The errand's own reckoning pays when it is judged.
                    return;
                }

                int earned = 8 + _regionRealm[Math.Max(0, here)].Development * 4 + person.Governance / 10 + _soulRandom.NextInt(10);
                person.Silver += earned;
                soul.Remember(new Memory(Day, MemoryKind.MadeFortune, -1, here, earned));
                if (earned >= 25)
                {
                    StartRumour(RumourKind.Fortune, person.Id, -1, here, -1, 2);
                }

                break;
            }

            case AimKind.Glory:
                if (_tournamentHost >= 0 && soul.TargetFaction == _tournamentHost)
                {
                    // Waits in the seat for the lists to open.
                    return;
                }

                StartRumour(RumourKind.Glory, person.Id, -1, here, -1, 3);
                break;
            case AimKind.Pilgrimage:
                soul.Remember(new Memory(Day, MemoryKind.SawWonder, -1, here, 0));
                StartRumour(RumourKind.Pilgrimage, person.Id, -1, here, -1, 3);
                RememberPilgrimSupport(person, soul, here);
                break;
            case AimKind.Vengeance:
            {
                Character? foe = CharacterById(soul.TargetPerson);
                if (foe is null || !foe.IsAlive)
                {
                    break;
                }

                if (LocationOf(foe) != here || foe.Army >= 0 || foe.HeldBy >= 0 || foe.Post == CharacterPost.Prisoner)
                {
                    // Not here after all: ask around again tomorrow.
                    int heard = HeardWhere(foe, here);
                    soul.Target = heard >= 0 && heard != here ? heard : -1;
                    if (soul.Target < 0)
                    {
                        soul.Target = NearestSeat(here);
                    }

                    return;
                }

                if (!Duel(person, foe, here))
                {
                    // Beaten: the aim is not over, but it waits a while.
                    soul.RestUntil = Day + 10;
                    return;
                }

                if (person.Nemesis == foe.Id)
                {
                    person.Nemesis = -1;
                    Record(person, DeedKind.AvengedNemesis, foe.Id);
                    _events.Add(new CampaignEvent(Tick, CampaignEventKind.NemesisAvenged, here, -1, -1, person.Faction, person.Id, foe.Id));
                }

                break;
            }

            case AimKind.Love:
                if (person.Spouse < 0)
                {
                    // Waits here; meetings do the rest. The aim keeps until it is given up.
                    if (soul.TargetPerson < 0)
                    {
                        soul.TargetPerson = SweetheartHere(person, here);
                    }

                    if (soul.TargetPerson >= 0 && CharacterById(soul.TargetPerson) is { } beloved && LocationOf(beloved) == here
                        && DaysSince(soul, beloved.Id, MemoryKind.Met) >= 3 && Mingles(beloved))
                    {
                        Meet(person, beloved, here, forced: true);
                    }

                    soul.Target = -1;
                    return;
                }

                break;
            case AimKind.Homecoming:
                soul.Remember(new Memory(Day, MemoryKind.CameHome, -1, here, 0));
                StartRumour(RumourKind.Homecoming, person.Id, -1, here, -1, 2);
                break;
            case AimKind.Learning:
                soul.Remember(new Memory(Day, MemoryKind.Studied, soul.TargetPerson, here, 0));
                if (_soulRandom.NextInt(2) == 0)
                {
                    StartRumour(RumourKind.Learned, person.Id, -1, here, soul.TargetFaction, 2);
                }

                break;
            case AimKind.Wander:
                soul.Remember(new Memory(Day, MemoryKind.SawNewLand, -1, here, 0));
                if (aim.Abroad || _soulRandom.NextInt(3) == 0)
                {
                    StartRumour(RumourKind.Wandered, person.Id, -1, here, -1, aim.Abroad ? 4 : 2);
                }

                break;
            default:
                break;
        }

        Fulfil(person, soul, aim, here);
    }

    private void Fulfil(Character person, Soul soul, AimDef aim, int here)
    {
        int index = soul.Aim;
        person.Fame += aim.Fame;
        if (aim.Stress != 0)
        {
            AddStress(person, aim.Stress);
        }

        if (AbilityNamed(aim.Ability) is { } ability)
        {
            person.Raise(ability, aim.Gain);
        }

        if (aim.Kind == AimKind.Duty || aim.Kind == AimKind.Rank)
        {
            person.Loyalty = Math.Min(Character.MaxLoyalty, person.Loyalty + 10);
        }

        soul.Fulfilled++;
        soul.ClearAim();
        soul.RestUntil = Day + 3;
        Record(person, DeedKind.FulfilledAim, index);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.AimFulfilled, here, -1, -1, person.Faction, person.Id, Value: index));
    }

    /// <summary>At the seat of the lord they came for: the court takes them in or turns them away.</summary>
    private void OfferService(Character person, Soul soul, AimDef aim, int here)
    {
        int f = soul.TargetFaction;
        Character? ruler = RulerOf(f);
        if (!ValidFaction(f) || ruler is null || !ruler.IsAlive || CapitalOf(f) != here || person.Post != CharacterPost.Drifter || !MayTravel(person))
        {
            // The court moved or fell while they rode: they think again.
            soul.ClearAim();
            soul.RestUntil = Day + 1;
            return;
        }

        if (Sought(person.Id))
        {
            // A court has posted for someone to bring them in: that introduction is the way, not the gate.
            soul.ClearAim();
            soul.RestUntil = Day + 5;
            return;
        }

        int chance = RecruitChance(f, person) + (_factions[f].Culture == person.Culture ? 10 : 0) + Math.Min(15, person.Fame / 4);
        if (_soulRandom.NextInt(100) >= chance)
        {
            soul.Remember(new Memory(Day, MemoryKind.TurnedAway, ruler.Id, here, f));
            person.ChangeRelation(ruler.Id, -10);
            AddStress(person, 8);
            soul.ClearAim();
            soul.Abandoned++;
            soul.RestUntil = Day + 3;
            person.LastApproach = Day;
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.SoughtService, here, -1, -1, f, person.Id, ruler.Id, Value: 0));
            StartRumour(RumourKind.Spurned, person.Id, ruler.Id, here, f, 2);
            return;
        }

        person.TravelTo = -1;
        person.ArriveTick = -1;
        person.Faction = f;
        person.Post = CharacterPost.Courtier;
        person.Loyalty = 55 + ruler.Charm / 5;
        person.LastApproach = Day;
        person.ChangeRelation(ruler.Id, 15);
        ruler.ChangeRelation(person.Id, 5);
        soul.Remember(new Memory(Day, MemoryKind.TakenIn, ruler.Id, here, f));
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.SoughtService, here, -1, -1, f, person.Id, ruler.Id, Value: 1));
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CharacterRecruited, here, -1, -1, f, person.Id, ruler.Id));
        Record(person, DeedKind.Recruited, f);
        Fulfil(person, soul, aim, here);
    }

    /// <summary>
    /// Two settle it with blades: valour, a roll of 0..29 each, the brave +3; the loser is shamed and may carry a scar.
    /// True when the first one wins.
    /// </summary>
    internal bool Duel(Character challenger, Character foe, int region)
    {
        int a = challenger.Valour + (challenger.HasTrait(CharacterTrait.Brave) ? 3 : 0) + _soulRandom.NextInt(30);
        int b = foe.Valour + (foe.HasTrait(CharacterTrait.Brave) ? 3 : 0) + _soulRandom.NextInt(30);
        bool won = a >= b;
        Character winner = won ? challenger : foe;
        Character loser = won ? foe : challenger;
        winner.Fame += 5;
        loser.Fame = Math.Max(0, loser.Fame - 3);
        AddStress(winner, -8);
        AddStress(loser, 15);
        loser.ChangeRelation(winner.Id, -10);
        bool scarred = _soulRandom.NextInt(5) == 0 && !loser.Has(Scar.FaceScar);
        if (scarred)
        {
            loser.Scars |= Scar.FaceScar;
            Record(loser, DeedKind.Scarred, (int)Scar.FaceScar);
        }

        EnsureSouls();
        _souls[winner.Id].Remember(new Memory(Day, MemoryKind.WonDuel, loser.Id, region, 0));
        _souls[loser.Id].Remember(new Memory(Day, MemoryKind.LostDuel, winner.Id, region, 0));
        Record(winner, DeedKind.WonDuel, loser.Id);
        Record(loser, DeedKind.LostDuel, winner.Id);
        int talk = PickTalk(TalkTone.Challenge, challenger, foe, AimKind.Vengeance);
        LogTalk(challenger, foe, region, talk);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.Duelled, region, -1, -1, -1, winner.Id, loser.Id, Value: scarred ? 1 : 0, Amount: talk));
        StartRumour(RumourKind.Duel, winner.Id, loser.Id, region, -1, IsHero(winner.Id) || IsHero(loser.Id) ? 5 : 3);
        return won;
    }

    // ---------------------------------------------------------------- meetings

    /// <summary>People who stand in the same place now and then sit down together.</summary>
    private void Meetings()
    {
        var byRegion = new List<int>?[_regions.Length];
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (!Mingles(person))
            {
                continue;
            }

            int at = person.Region;
            if (at < 0 || _sea[at])
            {
                continue;
            }

            (byRegion[at] ??= new List<int>()).Add(i);
        }

        HoldIndependentSchoolLessons(byRegion);
        for (int r = 0; r < byRegion.Length; r++)
        {
            List<int>? here = byRegion[r];
            if (here is null || here.Count < 2)
            {
                continue;
            }

            int limit = Math.Min(here.Count, 8);
            int odds = MeetOdds * Math.Max(1, limit / 3);
            for (int x = 0; x < limit; x++)
            {
                for (int y = x + 1; y < limit; y++)
                {
                    if (_soulRandom.NextInt(odds) != 0)
                    {
                        continue;
                    }

                    Character a = _people[here[x]];
                    Character b = _people[here[y]];
                    if (DaysSince(_souls[a.Id], b.Id, MemoryKind.Met) < MeetAgainDays)
                    {
                        continue;
                    }

                    Meet(a, b, r, forced: false);
                    if (a.Faction >= 0 && b.Faction >= 0 && a.Faction != b.Faction
                        && GoodTermsForReunion(a, b) && RecentReturnedFavor(a, b) is var favor && favor != int.MinValue)
                    {
                        ReportReunionToCourts(a, b, r, favor);
                    }
                }
            }

            TryPersonalSupport(r, here);
        }
    }

    /// <summary>
    /// Who mixes with others at the inns, crossroads and halls: the grown of the road who are not riding, and court
    /// members at home rather than in the field; played heroes are greeted, never moved.
    /// </summary>
    private bool Mingles(Character person) =>
        person.IsAlive && !IsHero(person.Id) && person.HeldBy < 0 && person.TravelTo < 0 && person.Army < 0 && !IsOfficer(person)
        && person.Post is CharacterPost.Drifter or CharacterPost.Courtier or CharacterPost.General or CharacterPost.Governor
        && person.Follows < 0 && person.IsAdultAt(Day, DaysPerYear) && !IsJailed(person);

    /// <summary>How two natures get on: a kindred trait warms, a cruel heart and a kind one jar.</summary>
    private int Compatibility(Character a, Character b)
    {
        int score = TemperFit(a, b);
        if (a.HasTrait(b.TraitA) || a.HasTrait(b.TraitB))
        {
            score += 5;
        }

        score += Clash(a, b) + Clash(b, a);
        if (a.HasTrait(CharacterTrait.Charming))
        {
            score += 4;
        }

        if (b.HasTrait(CharacterTrait.Charming))
        {
            score += 4;
        }

        if (a.HasTrait(CharacterTrait.Ambitious) && b.HasTrait(CharacterTrait.Ambitious))
        {
            score -= 6;
        }

        if (a.HasTrait(CharacterTrait.Greedy) && b.HasTrait(CharacterTrait.Greedy))
        {
            score -= 4;
        }

        return score;

        static int Clash(Character x, Character y)
        {
            int s = 0;
            if (x.HasTrait(CharacterTrait.Cruel) && (y.HasTrait(CharacterTrait.Kind) || y.HasTrait(CharacterTrait.Pious)))
            {
                s -= 10;
            }

            if (x.HasTrait(CharacterTrait.Kind) && y.HasTrait(CharacterTrait.Kind))
            {
                s += 3;
            }

            if (x.HasTrait(CharacterTrait.Stubborn) && y.HasTrait(CharacterTrait.Stubborn))
            {
                s -= 3;
            }

            return s;
        }
    }

    /// <summary>Two sit down together: they talk, their feelings move, and the talk may end in friendship, an oath, a wedding or a duel.</summary>
    internal void Meet(Character a, Character b, int region, bool forced)
    {
        int before = (a.RelationWith(b.Id) + b.RelationWith(a.Id)) / 2;
        int delta = Compatibility(a, b) + (a.Charm + b.Charm) / 25 - 3 + _soulRandom.NextInt(16);
        bool workReunion = !forced && RecentSharedMarketDay(a, b) is int shift && _souls[a.Id].LastWith(b.Id, MemoryKind.Met) < shift;
        if (workReunion)
        {
            delta += 3;
        }
        if (forced)
        {
            delta = Math.Max(delta, 6);
        }

        a.ChangeRelation(b.Id, delta);
        b.ChangeRelation(a.Id, delta);
        Soul sa = _souls[a.Id];
        Soul sb = _souls[b.Id];
        sa.Remember(new Memory(Day, MemoryKind.Met, b.Id, region, delta));
        sb.Remember(new Memory(Day, MemoryKind.Met, a.Id, region, delta));
        int ab = OpinionOf(a, b);
        int ba = OpinionOf(b, a);
        int now = (ab + ba) / 2;

        TalkTone tone;
        bool first = before == 0 && sa.LastWith(b.Id, MemoryKind.Befriended) == int.MinValue;
        if (CourtingPair(a, b) && now >= 30)
        {
            tone = TalkTone.Romance;
        }
        else if (now >= 55)
        {
            tone = TalkTone.Friendly;
        }
        else if (now <= -40)
        {
            tone = TalkTone.Grudge;
        }
        else if (now <= -10)
        {
            tone = TalkTone.Rivalry;
        }
        else if ((Day + a.Id + b.Id) % 2 == 0 && HaveTasteTalk(a, b))
        {
            tone = TalkTone.Taste;
        }
        else if (Math.Abs(a.AgeAt(Day, DaysPerYear) - b.AgeAt(Day, DaysPerYear)) >= 20 && Math.Max(a.Wisdom, b.Wisdom) >= 50 && _soulRandom.NextInt(2) == 0)
        {
            tone = TalkTone.Advice;
        }
        else if ((a.HasTrait(CharacterTrait.Brave) || a.HasTrait(CharacterTrait.Ambitious)) && a.Victories + a.Fame / 10 > 2 && _soulRandom.NextInt(2) == 0)
        {
            tone = TalkTone.Boast;
        }
        else
        {
            tone = first ? TalkTone.Greeting : TalkTone.Banter;
        }

        Character speaker = a;
        Character listener = b;
        if (tone == TalkTone.Advice && b.AgeAt(Day, DaysPerYear) > a.AgeAt(Day, DaysPerYear))
        {
            speaker = b;
            listener = a;
        }

        if (tone == TalkTone.Romance)
        {
            sa.Remember(new Memory(Day, MemoryKind.Courted, b.Id, region, now));
            sb.Remember(new Memory(Day, MemoryKind.Courted, a.Id, region, now));
        }

        int talk = PickTalk(tone, speaker, listener, AimOf(speaker)?.Kind);
        if (workReunion && _marketCoworkerTalk >= 0
            && tone is TalkTone.Banter or TalkTone.Friendly or TalkTone.Greeting or TalkTone.Taste or TalkTone.Advice
            && TalkFitsMind(_talkDefs[_marketCoworkerTalk], speaker, listener))
        {
            talk = _marketCoworkerTalk;
        }
        LogTalk(speaker, listener, region, talk);
        if (!forced && !IsHero(a.Id) && !IsHero(b.Id))
        {
            TryNpcSiblingReunion(a, b);
            TryNpcHousePeaceMeal(a, b);
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.SoulsMet, region, -1, -1, -1, speaker.Id, listener.Id, Value: talk, Amount: delta));

        if (ab >= 50 && ba >= 50 && sa.LastWith(b.Id, MemoryKind.Befriended) == int.MinValue)
        {
            sa.Remember(new Memory(Day, MemoryKind.Befriended, b.Id, region, now));
            sb.Remember(new Memory(Day, MemoryKind.Befriended, a.Id, region, now));
            RememberHouseDeed(a, b, 6);
        }

        if (ab >= 75 && ba >= 75 && !a.IsSwornTo(b.Id) && a.Sworn.Count < 3 && b.Sworn.Count < 3 && !CourtingPair(a, b)
            && !AtSpouseVisit(a, b) && _soulRandom.NextInt(3) == 0)
        {
            SwearAmongThemselves(a, b, region);
            return;
        }

        if (CourtingPair(a, b) && ab >= 45 && ba >= 45 && (AimOf(a)?.Kind == AimKind.Love || AimOf(b)?.Kind == AimKind.Love))
        {
            if (HouseConnectionOf(a, b) is { } tie && FeudBarsMarriage(a, b, tie))
            {
                RememberMarriageRefusal(a, b, tie, region);
            }
            else
            {
                Wed(a, b, region);
                return;
            }
        }

        int fuse = sa.FacetOf(Facet.Temperance) <= -MarkedFacet || sb.FacetOf(Facet.Temperance) <= -MarkedFacet ? -30 : -40;
        if (ab <= fuse && ba <= fuse && sa.LastWith(b.Id, MemoryKind.Quarrelled) == int.MinValue)
        {
            sa.Remember(new Memory(Day, MemoryKind.Quarrelled, b.Id, region, now));
            sb.Remember(new Memory(Day, MemoryKind.Quarrelled, a.Id, region, now));
            RememberHouseDeed(a, b, -10);
            if (_soulRandom.NextInt(2) == 0)
            {
                StartRumour(RumourKind.Feud, a.Id, b.Id, region, -1, 2);
            }
        }

        // Blades come out where someone is bold or cruel, quick to anger, or after this very foe; a temperate soul walks away.
        bool hot = (a.HasTrait(CharacterTrait.Brave) || a.HasTrait(CharacterTrait.Cruel) || sa.FacetOf(Facet.Courage) >= 60 || sa.FacetOf(Facet.Temperance) <= -50
            || AimOf(a)?.Kind == AimKind.Vengeance && sa.TargetPerson == b.Id) && sa.FacetOf(Facet.Temperance) < 60;
        if (ab <= -60 && hot && HouseTruceEndOf(a, b) == 0 && _soulRandom.NextInt(2) == 0)
        {
            Duel(a, b, region);
        }
    }

    /// <summary>The best-liked person standing here the person could court (regard 10 or more), or -1.</summary>
    private int SweetheartHere(Character person, int here)
    {
        int age = person.AgeAt(Day, DaysPerYear);
        int best = -1;
        int bestRegard = 9;
        for (int i = 0; i < _people.Count; i++)
        {
            Character other = _people[i];
            if (other.Id == person.Id || other.Region != here || !MayCourt(person, other, age))
            {
                continue;
            }

            int regard = person.RelationWith(other.Id);
            if (HouseConnectionOf(person, other) is { } tie)
            {
                regard += tie.Regard;
            }
            regard += HouseMarriagePeaceBonus(person, other);

            if (regard > bestRegard)
            {
                bestRegard = regard;
                best = other.Id;
            }
        }

        return best;
    }

    /// <summary>Days since the person last remembered this with the other; a very large number when never.</summary>
    private int DaysSince(Soul soul, int other, MemoryKind kind)
    {
        int last = soul.LastWith(other, kind);
        return last == int.MinValue ? int.MaxValue : Day - last;
    }

    private bool CourtingPair(Character a, Character b) =>
        a.Sex != b.Sex && a.Spouse < 0 && b.Spouse < 0 && MayCourt(a, b, a.AgeAt(Day, DaysPerYear));

    private void SwearAmongThemselves(Character a, Character b, int region)
    {
        InsertSorted(a.Sworn, b.Id);
        InsertSorted(b.Sworn, a.Id);
        Record(a, DeedKind.SworeKinship, b.Id);
        Record(b, DeedKind.SworeKinship, a.Id);
        RememberSwearingKinship(a, b, region);
        RememberHouseDeed(a, b, 10);
        int talk = PickTalk(TalkTone.Oath, a, b, null);
        LogTalk(a, b, region, talk);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.SwornKinship, region, -1, -1, -1, a.Id, b.Id, Value: talk));
        StartRumour(RumourKind.Sworn, a.Id, b.Id, region, -1, 3);
    }

    private void RememberSwearingKinship(Character a, Character b, int region)
    {
        SoulOf(a.Id)?.Remember(new Memory(Day, MemoryKind.SwornKin, b.Id, region, 0));
        SoulOf(b.Id)?.Remember(new Memory(Day, MemoryKind.SwornKin, a.Id, region, 0));
    }

    private void RememberFightingBeside(Character a, Character b, int region, bool won)
    {
        int result = won ? 1 : 0;
        SoulOf(a.Id)?.Remember(new Memory(Day, MemoryKind.FoughtBeside, b.Id, region, result));
        SoulOf(b.Id)?.Remember(new Memory(Day, MemoryKind.FoughtBeside, a.Id, region, result));
    }

    private static void InsertSorted(List<int> list, int value)
    {
        int at = 0;
        while (at < list.Count && list[at] < value)
        {
            at++;
        }

        if (at < list.Count && list[at] == value)
        {
            return;
        }

        list.Insert(at, value);
    }

    private void Wed(Character a, Character b, int region)
    {
        int talk = PickTalk(TalkTone.Romance, a, b, AimKind.Love);
        LogTalk(a, b, region, talk);
        Marry(a, b);
        _souls[a.Id].Remember(new Memory(Day, MemoryKind.Wed, b.Id, region, 0));
        _souls[b.Id].Remember(new Memory(Day, MemoryKind.Wed, a.Id, region, 0));
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.Marriage, region, -1, -1, -1, a.Id, b.Id));
        if (_souls[a.Id] is { Aim: >= 0 } soulA && _aimDefs[soulA.Aim].Kind == AimKind.Love)
        {
            Fulfil(a, soulA, _aimDefs[soulA.Aim], region);
        }

        if (_souls[b.Id] is { Aim: >= 0 } soulB && _aimDefs[soulB.Aim].Kind == AimKind.Love)
        {
            Fulfil(b, soulB, _aimDefs[soulB.Aim], region);
        }
    }

    /// <summary>People of the road with an aim come up to a played hero standing in the same place and tell them about it.</summary>
    private void HeroGreetings()
    {
        for (int h = 0; h < _heroes.Count; h++)
        {
            Character? hero = CharacterById(_heroes[h]);
            if (hero is null || !hero.IsAlive)
            {
                continue;
            }

            int at = LocationOf(hero);
            if (at < 0 || _sea[at] || _soulRandom.NextInt(2) != 0)
            {
                continue;
            }

            for (int i = 0; i < _people.Count; i++)
            {
                Character other = _people[i];
                if (!Mingles(other) || other.Region != at || AimOf(other) is not { } aim || !IsRoadAim(aim.Kind)
                    || DaysSince(_souls[other.Id], hero.Id, MemoryKind.MetHero) < MeetAgainDays)
                {
                    continue;
                }

                EnsureSouls();
                int delta = Compatibility(other, hero) / 2 + 2;
                other.ChangeRelation(hero.Id, delta);
                _souls[other.Id].Remember(new Memory(Day, MemoryKind.MetHero, hero.Id, at, delta));
                _souls[hero.Id].Remember(new Memory(Day, MemoryKind.Met, other.Id, at, delta));
                int talk = PickTalk(TalkTone.Aim, other, hero, aim.Kind);
                LogTalk(other, hero, at, talk);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.SoulsMet, at, -1, -1, -1, other.Id, hero.Id, Value: talk, Amount: delta));
                break;
            }
        }
    }

    /// <summary>When the roads grow empty, a newcomer comes down from the hills: the world never runs out of people.</summary>
    private void NewWanderers()
    {
        if (Day % 3 != 0 || _landRegions.Length == 0)
        {
            return;
        }

        int road = 0;
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.IsAlive && person.Post == CharacterPost.Drifter && !IsHero(person.Id) && person.IsAdultAt(Day, DaysPerYear))
            {
                road++;
            }
        }

        if (road * 4 >= _roadTarget * 3)
        {
            return;
        }

        int region = _landRegions[_soulRandom.NextInt(_landRegions.Length)];
        Culture culture = _content.GetCulture(_regionData[region].Culture);
        Character stranger = NewPerson(culture, faction: -1, 16 + _soulRandom.NextInt(15), CharacterPost.Drifter, region);
        stranger.Fame = _soulRandom.NextInt(0, 12);
        stranger.Silver = 40 + _soulRandom.NextInt(100);
        AssignBackground(stranger);
        EnsureSouls();
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.WandererAppeared, region, -1, -1, -1, stranger.Id));
    }

    // ---------------------------------------------------------------- opinions and bonds

    /// <summary>
    /// Why <paramref name="of"/> thinks what they do of <paramref name="about"/>: the feeling their life together has
    /// left, how their natures fit, blood, oaths and marriage, and the moments they remember. Zero parts are left out.
    /// </summary>
    public List<OpinionPart> OpinionParts(Character of, Character about)
    {
        ArgumentNullException.ThrowIfNull(of);
        ArgumentNullException.ThrowIfNull(about);
        var parts = new List<OpinionPart>();
        void Add(OpinionReason reason, int value)
        {
            if (value != 0)
            {
                parts.Add(new OpinionPart(reason, value));
            }
        }

        if (of.Id == about.Id)
        {
            return parts;
        }

        Add(OpinionReason.History, of.RelationWith(about.Id));
        Add(OpinionReason.Nature, Compatibility(of, about));
        Add(OpinionReason.Culture, of.Culture == about.Culture ? 5 : 0);
        Add(OpinionReason.Spouse, of.Spouse == about.Id ? 25 : 0);
        Add(OpinionReason.Kin, IsCloseKin(of, about) ? 15 : 0);
        Add(OpinionReason.Sworn, of.IsSwornTo(about.Id) ? 30 : 0);
        Add(OpinionReason.Nemesis, of.Nemesis == about.Id ? -40 : 0);
        if (SoulOf(of.Id) is { } soul)
        {
            int friendship = 0;
            int quarrel = 0;
            int shamed = 0;
            int beaten = 0;
            int takenIn = 0;
            int turnedAway = 0;
            int taught = 0;
            int comrades = 0;
            int spoils = 0;
            int memorial = 0;
            for (int i = 0; i < soul.Memories.Count; i++)
            {
                Memory memory = soul.Memories[i];
                if (memory.Other != about.Id)
                {
                    continue;
                }

                switch (memory.Kind)
                {
                    case MemoryKind.Befriended:
                        friendship = 10;
                        break;
                    case MemoryKind.Quarrelled:
                        quarrel = -10;
                        break;
                    case MemoryKind.LostDuel:
                        shamed -= 10;
                        break;
                    case MemoryKind.BeatenInBattle:
                        beaten -= 5;
                        break;
                    case MemoryKind.TakenIn:
                        takenIn = 10;
                        break;
                    case MemoryKind.TurnedAway:
                        turnedAway = -10;
                        break;
                    case MemoryKind.Studied:
                        taught = 10;
                        break;
                    case MemoryKind.FoughtBeside:
                        comrades += memory.Value == 1 ? 8 : 5;
                        break;
                    case MemoryKind.RodeWith:
                        comrades += 3;
                        break;
                    case var kind when IsSpoilsImpression(kind) && Day - memory.Day <= SpoilsRegardDays:
                        spoils = memory.Value;
                        break;
                    case var memorialKind when IsMemorialWitnessMemory(memorialKind) && Day - memory.Day <= MemorialRegardDays:
                        memorial = memorialKind switch
                        {
                            MemoryKind.HonoredMyFallen => 8,
                            MemoryKind.HeardMyFallenHonored => DistantMemorialFavor,
                            _ => -6,
                        };
                        break;
                    default:
                        break;
                }
            }

            Add(OpinionReason.Friendship, friendship);
            Add(OpinionReason.Quarrel, quarrel);
            Add(OpinionReason.Shamed, Math.Max(-30, shamed));
            Add(OpinionReason.Beaten, Math.Max(-20, beaten));
            Add(OpinionReason.TakenIn, takenIn);
            Add(OpinionReason.TurnedAway, turnedAway);
            Add(OpinionReason.Taught, taught);
            Add(OpinionReason.Comrades, Math.Min(24, comrades));
            Add(OpinionReason.Spoils, spoils);
            Add(OpinionReason.MemorialRite, memorial);
        }

        if (of.Faction >= 0 && of.Post != CharacterPost.Ruler && RulerOf(of.Faction)?.Id == about.Id)
        {
            Add(OpinionReason.Lord, of.Loyalty / 5 - 10);
        }

        return parts;
    }

    /// <summary>What <paramref name="of"/> thinks of <paramref name="about"/>, -100..100: the sum of <see cref="OpinionParts"/>.</summary>
    public int OpinionOf(Character of, Character about)
    {
        int total = 0;
        foreach (OpinionPart part in OpinionParts(of, about))
        {
            total += part.Value;
        }

        return Math.Clamp(total, -100, 100);
    }

    /// <summary>The strongest bond <paramref name="of"/> has with <paramref name="about"/>.</summary>
    public BondKind BondOf(Character of, Character about)
    {
        ArgumentNullException.ThrowIfNull(of);
        ArgumentNullException.ThrowIfNull(about);
        if (of.Id == about.Id)
        {
            return BondKind.None;
        }

        if (of.Spouse == about.Id)
        {
            return BondKind.Spouse;
        }

        if (of.IsSwornTo(about.Id))
        {
            return BondKind.Sworn;
        }

        if (IsCloseKin(of, about))
        {
            return BondKind.Kin;
        }

        if (of.Nemesis == about.Id || about.Nemesis == of.Id)
        {
            return BondKind.Nemesis;
        }

        int opinion = OpinionOf(of, about);
        if (opinion >= 40 && of.Sex != about.Sex && of.Spouse < 0 && about.Spouse < 0 && !AreKin(of, about)
            && SoulOf(of.Id) is { } soul && (soul.LastWith(about.Id, MemoryKind.Courted) != int.MinValue || (AimOf(of)?.Kind == AimKind.Love && soul.TargetPerson == about.Id)))
        {
            return BondKind.Lover;
        }

        if (SoulOf(of.Id) is { } learner && learner.LastWith(about.Id, MemoryKind.Studied) != int.MinValue && opinion >= 0)
        {
            return BondKind.Mentor;
        }

        if (opinion >= 20 && SoulOf(of.Id) is { } veteran && veteran.LastWith(about.Id, MemoryKind.FoughtBeside) != int.MinValue)
        {
            return BondKind.Comrade;
        }

        if (opinion >= 50)
        {
            return BondKind.Friend;
        }

        if (opinion <= -30)
        {
            return BondKind.Rival;
        }

        return BondKind.None;
    }

    /// <summary>The people <paramref name="person"/> has a bond with, strongest bond first, then by how much they care.</summary>
    public List<(Character Other, BondKind Bond, int Opinion)> BondsOf(Character person, int max = 16)
    {
        ArgumentNullException.ThrowIfNull(person);
        var found = new List<(Character, BondKind, int)>();
        var seen = new HashSet<int>();
        void Consider(int id)
        {
            if (id < 0 || id == person.Id || !seen.Add(id) || CharacterById(id) is not { IsAlive: true } other)
            {
                return;
            }

            BondKind bond = BondOf(person, other);
            if (bond != BondKind.None)
            {
                found.Add((other, bond, OpinionOf(person, other)));
            }
        }

        Consider(person.Spouse);
        Consider(person.Father);
        Consider(person.Mother);
        Consider(person.Nemesis);
        for (int i = 0; i < person.Sworn.Count; i++)
        {
            Consider(person.Sworn[i]);
        }

        for (int i = 0; i < person.Relations.Count; i++)
        {
            Consider(person.Relations[i].Other);
        }

        if (SoulOf(person.Id) is { } soul)
        {
            for (int i = 0; i < soul.Memories.Count; i++)
            {
                Consider(soul.Memories[i].Other);
            }
        }

        found.Sort(static (x, y) => x.Item2 != y.Item2 ? x.Item2.CompareTo(y.Item2) : y.Item3 != x.Item3 ? y.Item3.CompareTo(x.Item3) : x.Item1.Id.CompareTo(y.Item1.Id));
        if (found.Count > max)
        {
            found.RemoveRange(max, found.Count - max);
        }

        return found;
    }

    private bool IsCloseKin(Character a, Character b) =>
        a.Father == b.Id || a.Mother == b.Id || b.Father == a.Id || b.Mother == a.Id
        || (a.Father >= 0 && a.Father == b.Father) || (a.Mother >= 0 && a.Mother == b.Mother);

    /// <summary>Friends and foes at the same court tilt how a court member feels about staying.</summary>
    private int CourtCompanyShift(Character person)
    {
        int shift = 0;
        for (int i = 0; i < person.Relations.Count; i++)
        {
            Relation relation = person.Relations[i];
            if (CharacterById(relation.Other) is not { IsAlive: true } other || other.Faction != person.Faction)
            {
                continue;
            }

            if (relation.Value >= 50)
            {
                shift += 2;
            }
            else if (relation.Value <= -40)
            {
                shift -= 2;
            }
        }

        if (RulerOf(person.Faction) is { } ruler && person.Nemesis == ruler.Id)
        {
            shift -= 15;
        }

        return Math.Clamp(shift, -10, 8);
    }

    // ---------------------------------------------------------------- conversations

    /// <summary>A conversation fitting the tone, the speaker's nature and (for an aim talk) the aim; -1 when the content has none.</summary>
    private int PickTalk(TalkTone tone, Character speaker, Character listener, AimKind? aim)
    {
        int total = 0;
        for (int i = 0; i < _talkDefs.Length; i++)
        {
            total += TalkWeight(_talkDefs[i], tone, speaker, listener, aim);
        }

        if (total == 0)
        {
            return -1;
        }

        int roll = _soulRandom.NextInt(total);
        for (int i = 0; i < _talkDefs.Length; i++)
        {
            roll -= TalkWeight(_talkDefs[i], tone, speaker, listener, aim);
            if (roll < 0)
            {
                return i;
            }
        }

        return -1;
    }

    private int TalkWeight(TalkDef talk, TalkTone tone, Character speaker, Character listener, AimKind? aim)
    {
        if (talk.Tone != tone || talk.Id == MarketCoworkerTalk || (talk.Aim is { } wanted && wanted != aim)
            || (talk.Likes.Count > 0 && !BothLove(talk, speaker, listener)))
        {
            return 0;
        }

        int weight = talk.Weight;
        if (talk.Voices.Count > 0 || talk.Facets.Count > 0 || talk.MinRelation is not null || talk.MaxRelation is not null || talk.Recalls.Count > 0 || talk.Cultures.Count > 0 || talk.Lifestyles.Count > 0)
        {
            if (!TalkFitsMind(talk, speaker, listener))
            {
                return 0;
            }

            weight *= talk.Recalls.Count > 0 ? 6 : talk.Voices.Count > 0 || talk.Cultures.Count > 0 || talk.Lifestyles.Count > 0 ? 4 : 2;
        }

        if (talk.Traits.Count == 0)
        {
            return weight;
        }

        for (int t = 0; t < talk.Traits.Count; t++)
        {
            if (speaker.HasTrait(talk.Traits[t]))
            {
                return weight * 3;
            }
        }

        return 0;
    }

    /// <summary>Whether the opener's voice, temperament and feeling for the other fit a talk that asks for them.</summary>
    private bool TalkFitsMind(TalkDef talk, Character speaker, Character listener)
    {
        Soul? soul = SoulOf(speaker.Id);
        if (talk.Cultures.Count > 0)
        {
            bool ours = false;
            for (int c = 0; c < talk.Cultures.Count && !ours; c++)
            {
                ours = talk.Cultures[c] == speaker.Culture;
            }

            if (!ours)
            {
                return false;
            }
        }

        if (talk.Lifestyles.Count > 0 && !WalksOneOf(speaker, talk.Lifestyles))
        {
            return false;
        }

        if (talk.Voices.Count > 0)
        {
            if (soul is not { Voice: >= 0 } || soul.Voice >= _voiceDefs.Length)
            {
                return false;
            }

            string voice = _voiceDefs[soul.Voice].Id.Name;
            bool found = false;
            for (int v = 0; v < talk.Voices.Count && !found; v++)
            {
                found = string.Equals(talk.Voices[v], voice, StringComparison.Ordinal);
            }

            if (!found)
            {
                return false;
            }
        }

        for (int f = 0; f < talk.Facets.Count; f++)
        {
            if (soul is null || !talk.Facets[f].Holds(soul.FacetOf(talk.Facets[f].Facet)))
            {
                return false;
            }
        }

        if (talk.Recalls.Count > 0 && (soul is null || RecalledBy(soul, talk.Recalls, listener.Id) is null))
        {
            return false;
        }

        if (talk.MinRelation is not null || talk.MaxRelation is not null)
        {
            int opinion = OpinionOf(speaker, listener);
            if ((talk.MinRelation is { } min && opinion < min) || (talk.MaxRelation is { } max && opinion > max))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The newest of the soul's memories that answers one of the cues, spoken to <paramref name="other"/>, or null.</summary>
    public Memory? RecalledBy(Soul soul, IReadOnlyList<MemoryCue> cues, int other)
    {
        ArgumentNullException.ThrowIfNull(soul);
        ArgumentNullException.ThrowIfNull(cues);
        for (int m = soul.Memories.Count - 1; m >= 0; m--)
        {
            for (int c = 0; c < cues.Count; c++)
            {
                if (cues[c].Matches(soul.Memories[m], Day, other))
                {
                    return soul.Memories[m];
                }
            }
        }

        return null;
    }

    private void LogTalk(Character a, Character b, int region, int talk)
    {
        if (talk < 0)
        {
            return;
        }

        _talks.Add(new Conversation(Day, a.Id, b.Id, region, talk));
        if (_talks.Count > MaxTalks)
        {
            _talks.RemoveAt(0);
        }
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteSoulHash(StateHasher hasher)
    {
        hasher.Add(_souls.Count);
        for (int i = 0; i < _souls.Count; i++)
        {
            Soul soul = _souls[i];
            hasher.Add(soul.Aim);
            hasher.Add(soul.Target);
            hasher.Add(soul.TargetPerson);
            hasher.Add(soul.TargetFaction);
            hasher.Add(soul.Since);
            hasher.Add(soul.RestUntil);
            hasher.Add(soul.Fulfilled);
            hasher.Add(soul.Abandoned);
            hasher.Add(soul.Steps);
            hasher.Add(soul.Officer);
            hasher.Add(soul.OfficerSince);
            hasher.Add(soul.Tempered ? 1 : 0);
            hasher.Add(soul.Voice);
            hasher.Add(soul.Fresh);
            hasher.Add(soul.Habit);
            hasher.Add(soul.HabitDay);
            hasher.Add(soul.Dread);
            for (int f = 0; f < Soul.FacetCount; f++)
            {
                hasher.Add((int)soul.Facets[f]);
            }

            hasher.Add(soul.Quirks.Count);
            for (int q = 0; q < soul.Quirks.Count; q++)
            {
                hasher.Add(soul.Quirks[q]);
            }

            hasher.Add(soul.Memories.Count);
            for (int m = 0; m < soul.Memories.Count; m++)
            {
                Memory memory = soul.Memories[m];
                hasher.Add(memory.Day);
                hasher.Add((int)memory.Kind);
                hasher.Add(memory.Other);
                hasher.Add(memory.Region);
                hasher.Add(memory.Value);
            }
        }

        hasher.Add(_rumours.Count);
        for (int i = 0; i < _rumours.Count; i++)
        {
            Rumour rumour = _rumours[i];
            hasher.Add(rumour.Id);
            hasher.Add(rumour.Day);
            hasher.Add((int)rumour.Kind);
            hasher.Add(rumour.Subject);
            hasher.Add(rumour.Other);
            hasher.Add(rumour.Region);
            hasher.Add(rumour.Faction);
            hasher.Add(rumour.Line);
            hasher.Add(rumour.Reach);
            hasher.Add(rumour.MaxReach);
            hasher.Add(rumour.Planter);
            hasher.Add(rumour.Swell);
            hasher.Add(rumour.Target);
            hasher.Add(rumour.Effect);
            hasher.Add(rumour.Debunked ? 1 : 0);
            hasher.Add(rumour.Regions.Count);
            for (int r = 0; r < rumour.Regions.Count; r++)
            {
                hasher.Add(rumour.Regions[r]);
            }
        }

        hasher.Add(_talks.Count);
        for (int i = 0; i < _talks.Count; i++)
        {
            Conversation talk = _talks[i];
            hasher.Add(talk.Day);
            hasher.Add(talk.A);
            hasher.Add(talk.B);
            hasher.Add(talk.Region);
            hasher.Add(talk.Talk);
        }

        WriteTemperHash(hasher);
        WriteReignHash(hasher);
        WriteAmbitionHash(hasher);
        WriteLifestyleHash(hasher);
        hasher.Add(_nextRumourId);
        hasher.Add(_roadTarget);
        RandomState state = _soulRandom.State;
        hasher.Add((long)state.S0);
        hasher.Add((long)state.S1);
        hasher.Add((long)state.S2);
        hasher.Add((long)state.S3);
    }

    private void SaveSouls(SimWriter writer)
    {
        writer.WriteInt32(_souls.Count);
        for (int i = 0; i < _souls.Count; i++)
        {
            Soul soul = _souls[i];
            writer.WriteInt32(soul.Aim);
            writer.WriteInt32(soul.Target);
            writer.WriteInt32(soul.TargetPerson);
            writer.WriteInt32(soul.TargetFaction);
            writer.WriteInt32(soul.Since);
            writer.WriteInt32(soul.RestUntil);
            writer.WriteInt32(soul.Fulfilled);
            writer.WriteInt32(soul.Abandoned);
            writer.WriteInt32(soul.Steps);
            writer.WriteInt32(soul.Officer);
            writer.WriteInt32(soul.OfficerSince);
            writer.WriteBool(soul.Tempered);
            writer.WriteInt32(soul.Voice);
            writer.WriteInt32(soul.Fresh);
            writer.WriteInt32(soul.Habit);
            writer.WriteInt32(soul.HabitDay);
            writer.WriteInt32(soul.Dread);
            for (int f = 0; f < Soul.FacetCount; f++)
            {
                writer.WriteInt32(soul.Facets[f]);
            }

            writer.WriteInt32(soul.Quirks.Count);
            for (int q = 0; q < soul.Quirks.Count; q++)
            {
                writer.WriteInt32(soul.Quirks[q]);
            }

            writer.WriteInt32(soul.Memories.Count);
            for (int m = 0; m < soul.Memories.Count; m++)
            {
                Memory memory = soul.Memories[m];
                writer.WriteInt32(memory.Day);
                writer.WriteInt32((int)memory.Kind);
                writer.WriteInt32(memory.Other);
                writer.WriteInt32(memory.Region);
                writer.WriteInt32(memory.Value);
            }
        }

        writer.WriteInt32(_rumours.Count);
        for (int i = 0; i < _rumours.Count; i++)
        {
            Rumour rumour = _rumours[i];
            writer.WriteInt32(rumour.Id);
            writer.WriteInt32(rumour.Day);
            writer.WriteInt32((int)rumour.Kind);
            writer.WriteInt32(rumour.Subject);
            writer.WriteInt32(rumour.Other);
            writer.WriteInt32(rumour.Region);
            writer.WriteInt32(rumour.Faction);
            writer.WriteInt32(rumour.Line);
            writer.WriteInt32(rumour.Reach);
            writer.WriteInt32(rumour.MaxReach);
            writer.WriteInt32(rumour.Planter);
            writer.WriteInt32(rumour.Swell);
            writer.WriteInt32(rumour.Target);
            writer.WriteInt32(rumour.Effect);
            writer.WriteBool(rumour.Debunked);
            writer.WriteInt32(rumour.Regions.Count);
            for (int r = 0; r < rumour.Regions.Count; r++)
            {
                writer.WriteInt32(rumour.Regions[r]);
            }
        }

        writer.WriteInt32(_talks.Count);
        for (int i = 0; i < _talks.Count; i++)
        {
            Conversation talk = _talks[i];
            writer.WriteInt32(talk.Day);
            writer.WriteInt32(talk.A);
            writer.WriteInt32(talk.B);
            writer.WriteInt32(talk.Region);
            writer.WriteInt32(talk.Talk);
        }

        SaveTemper(writer);
        SaveReign(writer);
        SaveAmbitions(writer);
        SaveLifestyles(writer);
        writer.WriteInt32(_nextRumourId);
        writer.WriteInt32(_roadTarget);
        writer.WriteUInt64(_soulSeed);
        RandomState state = _soulRandom.State;
        writer.WriteUInt64(state.S0);
        writer.WriteUInt64(state.S1);
        writer.WriteUInt64(state.S2);
        writer.WriteUInt64(state.S3);
    }

    private void LoadSouls(SimReader reader, Func<SimReader, MemoryKind>? readMemoryKind)
    {
        _souls.Clear();
        int count = reader.ReadInt32();
        if (count > _people.Count)
        {
            throw new InvalidDataException($"Snapshot has {count} souls for {_people.Count} people.");
        }

        for (int i = 0; i < count; i++)
        {
            var soul = new Soul(i)
            {
                Aim = reader.ReadInt32(),
                Target = reader.ReadInt32(),
                TargetPerson = reader.ReadInt32(),
                TargetFaction = reader.ReadInt32(),
                Since = reader.ReadInt32(),
                RestUntil = reader.ReadInt32(),
                Fulfilled = reader.ReadInt32(),
                Abandoned = reader.ReadInt32(),
                Steps = reader.ReadInt32(),
                Officer = reader.ReadInt32(),
                OfficerSince = reader.ReadInt32(),
                Tempered = reader.ReadBool(),
                Voice = reader.ReadInt32(),
                Fresh = reader.ReadInt32(),
                Habit = reader.ReadInt32(),
                HabitDay = reader.ReadInt32(),
                Dread = reader.ReadInt32(),
            };
            for (int f = 0; f < Soul.FacetCount; f++)
            {
                soul.Facets[f] = (sbyte)reader.ReadInt32();
            }

            int quirks = reader.ReadInt32();
            for (int q = 0; q < quirks; q++)
            {
                soul.Quirks.Add(reader.ReadInt32());
            }

            int memories = reader.ReadInt32();
            for (int m = 0; m < memories; m++)
            {
                int day = reader.ReadInt32();
                MemoryKind kind = readMemoryKind?.Invoke(reader) ?? (MemoryKind)reader.ReadInt32();
                soul.Memories.Add(new Memory(day, kind, reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()));
            }

            _souls.Add(soul);
        }

        _rumours.Clear();
        int rumours = reader.ReadInt32();
        for (int i = 0; i < rumours; i++)
        {
            int id = reader.ReadInt32();
            int day = reader.ReadInt32();
            var kind = (RumourKind)reader.ReadInt32();
            int subject = reader.ReadInt32();
            int other = reader.ReadInt32();
            int region = reader.ReadInt32();
            int faction = reader.ReadInt32();
            int line = reader.ReadInt32();
            int reach = reader.ReadInt32();
            int maxReach = reader.ReadInt32();
            var rumour = new Rumour(id, day, kind, subject, other, region, faction, line, maxReach)
            {
                Reach = reach,
                Planter = reader.ReadInt32(),
                Swell = reader.ReadInt32(),
                Target = reader.ReadInt32(),
                Effect = reader.ReadInt32(),
                Debunked = reader.ReadBool(),
            };
            int told = reader.ReadInt32();
            for (int r = 0; r < told; r++)
            {
                rumour.Regions.Add(reader.ReadInt32());
            }

            _rumours.Add(rumour);
        }

        _talks.Clear();
        int talks = reader.ReadInt32();
        for (int i = 0; i < talks; i++)
        {
            _talks.Add(new Conversation(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()));
        }

        LoadTemper(reader);
        LoadReign(reader);
        LoadAmbitions(reader);
        LoadLifestyles(reader);
        _nextRumourId = reader.ReadInt32();
        _roadTarget = reader.ReadInt32();
        _soulSeed = reader.ReadUInt64();
        _soulRandom = DeterministicRandom.FromState(new RandomState(reader.ReadUInt64(), reader.ReadUInt64(), reader.ReadUInt64(), reader.ReadUInt64()));
        _eventScan = 0;
    }
}
