using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Campaign.Ai;

/// <summary>
/// The simplest commander for a faction on the map: every rested, fed army marches on the nearest enemy region,
/// an army running out of food heads for the nearest friendly one, and an army taking a region stays put. The
/// strongest army at the capital stays as its guard while another army can carry the war, sallying only against
/// enemies that come near. It reads the world and issues ordinary commands, so a player can replace it for any
/// army at any time.
/// </summary>
public sealed partial class CampaignAi
{
    private readonly List<int> _threatenedScratch = new();
    private MarchSearchWorkspace? _marchScratch;
    private CampaignWorld? _threatWorld;
    private int _threatTick = -1;
    private int[] _threatNear = Array.Empty<int>();
    private int[] _threatBound = Array.Empty<int>();

    private const int MinFoodDaysToAdvance = 2;
    private const int SupplyWithdrawalRange = 2 * CampaignWorld.TicksPerDay;

    /// <summary>Below this many men an army waits at home for recruits unless it is already near its establishment.</summary>
    public const int MinAdvanceStrength = 40;

    /// <summary>The capital guard answers threats to its own regions this far away (ticks of march) and no farther.</summary>
    public const int GuardReach = CampaignWorld.TicksPerDay;
    private int _sequence;

    public CampaignAi(int faction, int playerId)
    {
        Faction = faction;
        PlayerId = playerId;
    }

    /// <summary>
    /// The AI for a played court: it leaves the court, the treasury and diplomacy to the player and commands only the
    /// armies handed to it (<see cref="Army.Delegated"/>), numbering its orders apart from the player's own.
    /// </summary>
    public static CampaignAi ForDelegated(int faction, int playerId) => new(faction, playerId) { DelegatedOnly = true, _sequence = 1 << 23 };

    /// <summary>Commands only delegated armies and nothing else.</summary>
    public bool DelegatedOnly { get; private init; }

    /// <summary>Additional responsibilities the player has handed to this court's advisor.</summary>
    public CampaignDelegation Delegation { get; set; }

    public AdvisorProfile? Steward { get; set; }

    public StewardAdvice? LatestStewardAdvice { get; private set; }

    private bool HasAuthority(CampaignDelegation permission) => !DelegatedOnly || (Delegation & permission) != 0;

    public int Faction { get; }

    public int PlayerId { get; }

    /// <summary>Commands for the world's current tick.</summary>
    public IEnumerable<SimCommand> Think(CampaignWorld world, IReadOnlySet<int>? manualMarches = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        // the threat table holds for one look at the world; a caller may change it between two looks
        _threatWorld = null;
        LatestStewardAdvice = null;
        var commands = new List<SimCommand>();
        if (HasAuthority(CampaignDelegation.Government))
        {
            Court(world, commands);
        }

        bool managesArmies = HasAuthority(CampaignDelegation.Armies);
        if (managesArmies)
        {
            MergeRemnants(world, commands);
        }

        IReadOnlyList<Army> armies = world.Armies;
        int guard = managesArmies ? Guard(world) : -1;
        int capital = Capital(world);
        if (managesArmies)
        {
            Admiralty(world, commands);
        }

        for (int i = 0; i < armies.Count; i++)
        {
            Army army = armies[i];
            if (army.Faction != Faction || !army.IsAlive || army.Militia || world.IsHero(army.General)
                || (!managesArmies && !army.Delegated) || manualMarches?.Contains(army.Id) == true)
            {
                // An army a hero leads is theirs to command.
                continue;
            }

            if (WithdrawAfterDefeat(world, army) is { } retreat)
            {
                commands.Add(retreat);
                continue;
            }

            // A battle on the road leaves the victor marching. Let the general decide
            // before the old route carries the column through the pass.
            PassCommand? pass = world.PassCommandFor(army.Id);
            if (pass is { Order: PassOrder.Deciding } decision)
            {
                if (army.State != ArmyState.InBattle && world.FieldKitchenFor(decision.Commander) is null)
                {
                    commands.Add(new PassDecisionCommand
                    {
                        Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, ArmyId = army.Id, Battle = decision.Battle,
                    });
                }

                continue;
            }

            if (army.State != ArmyState.Idle || army.Node < 0)
                continue;

            int threat = pass is { Order: PassOrder.Hold } sentry && sentry.Region == army.Node
                ? ThreatAtPass(world, sentry)
                : Threat(world, army.Node);
            bool holdsCapital = army.Node == capital && world.Regions[capital].Owner == Faction;
            if (Outmatched(world, army, threat) && !(holdsCapital && !Overrun(army.Strength, threat)))
            {
                // A stronger enemy is here or on its way: fall back rather than be caught. The capital is held
                // against anything short of twice the army's numbers.
                int refuge = Nearest(world, army, friendly: true);
                if (refuge >= 0)
                {
                    commands.Add(Move(world, army, refuge));
                }

                continue;
            }

            if (army.GraceTicks > 0)
            {
                continue;
            }

            // A sentry stays at the gate until the town falls. The usual emergency
            // retreat above and the search for provisions below can still supersede this.
            bool hungry = army.Food < Fix64.FromInt(MinFoodDaysToAdvance) || army.Strength < CampaignWorld.MinCaptureStrength;
            if (pass.HasValue && !hungry)
                continue;

            if (threat == 0 && world.CanSettleNpcSpoils(army))
            {
                commands.Add(new SettleNpcSpoilsCommand
                {
                    Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, ArmyId = army.Id,
                });
                continue;
            }

            bool home = world.Regions[army.Node].Owner == Faction;
            if (threat == 0 && home && ShouldRecover(world, army))
            {
                // Idle upkeep restores fatigue and morale at home. Immediate threats still take priority.
                continue;
            }

            if (!hungry && OnMission(world, army, commands))
            {
                // The court's errand comes before the general plan of the war.
                continue;
            }

            if (army.Id == guard && !hungry)
            {
                int order = GuardOrder(world, army);
                if (order >= 0 && order != army.Node)
                {
                    commands.Add(Move(world, army, order));
                }

                continue;
            }

            if (home == hungry)
            {
                // At home and hungry (or a remnant): rations and recruits come from the granary. Abroad and fed: hold the ground.
                continue;
            }

            if (home && army.Strength < MinAdvanceStrength && army.Strength * 10 < army.FullStrength * 7)
            {
                // Too weak to attack: rest and take on recruits.
                continue;
            }

            if (holdsCapital && guard < 0 && HostileAtTheGates(world, capital))
            {
                // The last field army does not leave the capital while an enemy stands next door or marches on it,
                // except to crush a neighbour it clearly outnumbers before the enemy digs in; nothing marching on
                // the capital itself is left unanswered.
                int sally = Threat(world, capital) > 0 ? -1 : SallyTarget(world, army, capital);
                if (sally >= 0)
                {
                    commands.Add(Move(world, army, sally));
                }

                continue;
            }

            int target = Nearest(world, army, friendly: hungry);
            if (target < 0 || target == army.Node)
            {
                continue;
            }

            commands.Add(Move(world, army, target));
        }

        return commands;
    }

    /// <summary>Only strained bands consult the individual commander's risk tolerance.</summary>
    internal static bool ShouldRecover(CampaignWorld world, Army army)
    {
        if (army.Fatigue < Fix64.FromInt(48) && army.Morale >= Fix64.FromInt(46))
            return false;

        AiPersonality nature = world.PersonalityOf(world.CharacterById(army.General));
        int caution = Math.Clamp((nature.Rationality + nature.Compassion - nature.Boldness) / 20, -10, 10);
        return army.Fatigue >= Fix64.FromInt(58 - caution)
            || army.Morale < Fix64.FromInt(36 + caution);
    }

    /// <summary>Silver a court keeps in hand before it pays navigators to chart the sea.</summary>
    public const int ExploreReserve = 250;

    /// <summary>
    /// Every third day a court with silver to spare sends navigators over the known, open sea region that borders the
    /// most unseen water and land (ties to the lower index).
    /// </summary>
    private void Navigators(CampaignWorld world, List<SimCommand> commands)
    {
        if (!world.HasSea || (world.Day + Faction) % 3 != 0 || world.Factions[Faction].Silver < ExploreReserve + CampaignWorld.ExploreCost)
        {
            return;
        }

        for (int r = 0; r < world.RegionCount; r++)
        {
            if (world.WorthExploring(Faction, r))
            {
                commands.Add(new ExploreCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = world.RegionData(r).Id });
                return;
            }
        }
    }

    /// <summary>Silver a court keeps in hand beyond the price of a fleet before it raises one.</summary>
    public const int FleetReserve = 400;

    /// <summary>
    /// Once a day, at war, a court with harbours keeps one fleet on station (two with four harbours or more) on the sea
    /// off its own coast that borders the most enemy harbours and hostile fleets, raising it there when the treasury
    /// and the shipyards allow; no field army is taken from the war on land.
    /// </summary>
    private void Admiralty(CampaignWorld world, List<SimCommand> commands)
    {
        if (!world.HasSea || world.Tick % CampaignWorld.TicksPerDay != CampaignWorld.TicksPerHour * (CourtHour + 1)
            || world.Factions[Faction].Silver < CampaignWorld.FleetCost + FleetReserve || !world.AtWarWithAnyone(Faction))
        {
            return;
        }

        int ports = world.PortsHeld(Faction);
        IReadOnlyList<Army> armies = world.Armies;
        int stations = 0;
        for (int i = 0; i < armies.Count; i++)
        {
            Army army = armies[i];
            if (army.Faction == Faction && world.OnStation(army))
            {
                stations++;
            }
        }

        if (ports == 0 || stations >= (ports >= 4 ? 2 : 1))
        {
            return;
        }

        int sea = -1;
        int bestScore = 0;
        for (int s = 0; s < world.RegionCount; s++)
        {
            if (!world.IsSea(s) || !world.CanRaiseFleet(Faction, s) || Stationed(world, s))
            {
                continue;
            }

            int score = 2 * EnemyHarbours(world, s);
            foreach (int r in world.LinksOf(s))
            {
                if (world.IsSea(r))
                {
                    // An enemy harbour one sea further on still sends its fleets past.
                    score += EnemyHarbours(world, r);
                }
            }

            for (int i = 0; i < armies.Count; i++)
            {
                Army other = armies[i];
                int zone = other.IsAlive && other.Faction >= 0 && world.AtWar(other.Faction, Faction) ? world.SeaZone(other) : -1;
                if (zone == s)
                {
                    score += 3;
                }
                else if (zone >= 0 && world.LinksOf(s).Contains(zone))
                {
                    score += 1;
                }
            }

            if (score > bestScore)
            {
                bestScore = score;
                sea = s;
            }
        }

        if (sea >= 0)
        {
            commands.Add(new RaiseFleetCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = world.RegionData(sea).Id });
        }
    }

    private int EnemyHarbours(CampaignWorld world, int sea)
    {
        int count = 0;
        foreach (int r in world.LinksOf(sea))
        {
            int owner = world.IsSea(r) ? -1 : world.Regions[r].Owner;
            if (owner >= 0 && owner != Faction && world.AtWar(owner, Faction) && world.RegionData(r).Port)
            {
                count++;
            }
        }

        return count;
    }

    private bool Stationed(CampaignWorld world, int sea)
    {
        IReadOnlyList<Army> armies = world.Armies;
        for (int i = 0; i < armies.Count; i++)
        {
            Army army = armies[i];
            if (army.Faction == Faction && army.IsAlive && (army.Node == sea || (army.Path.Count > 0 && army.Path[^1] == sea)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Hour of the day at which the court sits.</summary>
    public const int CourtHour = 6;

    /// <summary>
    /// Court business, once a day: a governor for every held region but the seat, a general for every leaderless army
    /// resting at home, the ablest drifter in reach hired when the treasury allows, a marriage every third day, prisoners
    /// dealt with and every child given a tutor in what they are best at.
    /// </summary>
    private void Court(CampaignWorld world, List<SimCommand> commands)
    {
        if (world.Tick % CampaignWorld.TicksPerDay != CampaignWorld.TicksPerHour * CourtHour)
        {
            return;
        }

        bool armies = HasAuthority(CampaignDelegation.Armies);
        bool realm = HasAuthority(CampaignDelegation.Realm);
        bool court = HasAuthority(CampaignDelegation.Court);
        if (armies)
        {
            HireBands(world, commands);
        }
        if (realm)
        {
            Navigators(world, commands);
        }
        if (armies)
        {
            Missions(world, commands);
        }
        if (court)
        {
            Fiefs(world, commands);
        }
        if (realm)
        {
            Realm(world, commands);
            State(world, commands);
            Faith(world, commands);
            Culture(world, commands);
            Roads(world, commands);
        }

        Character? ruler = world.RulerOf(Faction);
        if (court)
        {
            AppointmentsAndHouseholds(world, commands, ruler);
        }

        if (HasAuthority(CampaignDelegation.Diplomacy))
        {
            if (ruler is not null && world.Day % 8 == Faction % 8)
            {
                Gift(world, ruler, commands);
            }

            Diplomacy(world, ruler, commands);
            Intrigue(world, ruler, commands);
        }
    }

    private void AppointmentsAndHouseholds(CampaignWorld world, List<SimCommand> commands, Character? ruler)
    {
        IReadOnlyList<Character> people = world.People;
        var taken = new List<int>();
        int seat = world.CapitalOf(Faction);
        for (int r = 0; r < world.RegionCount; r++)
        {
            if (world.Regions[r].Owner != Faction || r == seat || world.GovernorOf(r) is not null)
            {
                continue;
            }

            ContentId land = world.RegionData(r).Culture;
            ContentId? kin = land != world.Factions[Faction].Culture && world.AcceptanceOf(Faction, land) < CampaignWorld.FullAcceptance ? land : null;
            Character? pick = BestCourtier(world, taken, Ability.Governance, Ability.Wisdom, kin);
            if (pick is null)
            {
                break;
            }

            taken.Add(pick.Id);
            commands.Add(new AppointCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, CharacterId = pick.Id, Post = CharacterPost.Governor, Target = r });
        }

        IReadOnlyList<Army> armies = world.Armies;
        for (int i = 0; i < armies.Count; i++)
        {
            Army army = armies[i];
            if (army.Faction != Faction || !army.IsAlive || army.Militia || army.General >= 0 || army.Node < 0
                || army.State != ArmyState.Idle || world.Regions[army.Node].Owner != Faction)
            {
                continue;
            }

            Character? pick = BestFieldCommander(world, army, taken);
            if (pick is null)
            {
                continue;
            }

            taken.Add(pick.Id);
            commands.Add(new AppointCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, CharacterId = pick.Id, Post = CharacterPost.General, Target = army.Id });
        }

        int silver = world.Factions[Faction].Silver;
        Character? hire = null;
        int hireScore = -1;
        for (int i = 0; i < people.Count; i++)
        {
            Character person = people[i];
            if (!person.IsAlive || person.Post != CharacterPost.Drifter || person.Region < 0
                || person.TravelTo >= 0 || world.Day - person.LastApproach < CampaignWorld.RefusalDays)
            {
                continue;
            }

            if (world.Regions[person.Region].Owner != Faction && !world.FactionArmyAt(person.Region, Faction))
            {
                continue;
            }

            if (CampaignWorld.RecruitCost(person) > silver)
            {
                continue;
            }

            int score = person.AbilitySum + person.Fame;
            if (score > hireScore)
            {
                hireScore = score;
                hire = person;
            }
        }

        if (hire is not null)
        {
            commands.Add(new RecruitCharacterCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, CharacterId = hire.Id });
        }

        if (world.Day % 3 == 0)
        {
            Character? single = null;
            for (int i = 0; i < people.Count && single is null; i++)
            {
                Character person = people[i];
                if (person.IsAlive && person.Faction == Faction && person.Spouse < 0 && Grown(person) && world.AgeOf(person) < 45)
                {
                    single = person;
                }
            }

            Character? match = single is null ? null : Match(world, single);
            if (single is not null && match is not null)
            {
                commands.Add(new ProposeMarriageCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, CharacterId = single.Id, SpouseId = match.Id });
            }
        }

        for (int i = 0; i < people.Count; i++)
        {
            Character person = people[i];
            if (!person.IsAlive)
            {
                continue;
            }

            if (person.Post == CharacterPost.Prisoner && person.HeldBy == Faction)
            {
                int held = world.Day - person.HeldSince;
                if (ruler is not null && ruler.HasTrait(CharacterTrait.Cruel) && person.Fame >= 20 && held >= 3)
                {
                    commands.Add(new PrisonerCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, CharacterId = person.Id, Fate = PrisonerFate.Execute });
                }
                else if (held >= 30)
                {
                    commands.Add(new PrisonerCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, CharacterId = person.Id, Fate = PrisonerFate.Release });
                }
                else if (held >= 6 && held % 8 == 6 && person.Faction >= 0 && person.Faction != Faction && (person.AbilitySum + person.Fame * 2 >= 150 || world.HouseOf(person)?.Rank >= HouseRank.Great))
                {
                    commands.Add(new PrisonerCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, CharacterId = person.Id, Fate = PrisonerFate.Ransom });
                }
                else if (held >= 3 && world.Day - person.LastApproach >= CampaignWorld.RefusalDays)
                {
                    commands.Add(new PrisonerCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, CharacterId = person.Id, Fate = PrisonerFate.Recruit });
                }
            }
            else if (person.Post == CharacterPost.Child && person.Faction == Faction && person.Education < 0)
            {
                commands.Add(new EducateCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, CharacterId = person.Id, Focus = person.BestAbility() });
            }
        }
    }

    /// <summary>Every open errand of the court goes to the nearest general who can carry it and is not the capital's guard.</summary>
    private void Missions(CampaignWorld world, List<SimCommand> commands)
    {
        IReadOnlyList<Mission> missions = world.Missions;
        var busy = new List<int>();
        for (int i = 0; i < missions.Count; i++)
        {
            Mission mission = missions[i];
            if (mission.Faction != Faction || mission.State != MissionState.Open || mission.Public)
            {
                // Quests of the road are for the road; the court's generals have wars to fight.
                continue;
            }

            Character? pick = PickForMission(world, mission, busy);
            if (pick is null)
            {
                continue;
            }

            busy.Add(pick.Id);
            commands.Add(new TakeMissionCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, CharacterId = pick.Id, MissionId = mission.Id });
        }
    }

    private Character? PickForMission(CampaignWorld world, Mission mission, List<int> busy)
    {
        int goal = MissionGoal(world, mission);
        if (goal < 0)
        {
            return null;
        }

        int need = mission.Kind switch
        {
            MissionKind.HuntOutlaws => (world.ArmyById(mission.TargetArmy)?.Strength ?? 0) * 5 / 4,
            MissionKind.DriveOut => world.InvaderStrengthAt(Faction, mission.Region),
            _ => HostileStrengthAt(world, mission.Region),
        };
        int guard = Guard(world);
        Character? best = null;
        Fix64 bestCost = Fix64.MaxValue;
        IReadOnlyList<Army> armies = world.Armies;
        for (int i = 0; i < armies.Count; i++)
        {
            Army army = armies[i];
            if (army.Faction != Faction || !army.IsAlive || army.Militia || army.General < 0 || army.Node < 0 || army.Id == guard
                || army.State != ArmyState.Idle || army.Strength < CampaignWorld.MinCaptureStrength || world.IsHero(army.General)
                || world.PassCommandFor(army.Id).HasValue || Outmatched(world, army, need))
            {
                continue;
            }

            Character general = world.People[army.General];
            if (general.Faction != Faction || busy.Contains(general.Id) || world.MissionOf(general.Id) is not null)
            {
                continue;
            }

            MarchTable table = MarchTable(world, army);
            if (table.Reaches(goal) && table.Cost[goal] < bestCost)
            {
                bestCost = table.Cost[goal];
                best = general;
            }
        }

        return best;
    }

    /// <summary>Where an errand takes an army: the region, or wherever the hunted band is now; -1 when it is gone.</summary>
    public static int MissionGoal(CampaignWorld world, Mission mission)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(mission);
        if (mission.Kind != MissionKind.HuntOutlaws)
        {
            return mission.Region;
        }

        Army? target = world.ArmyById(mission.TargetArmy);
        return target is null || !target.IsAlive ? -1 : target.Node >= 0 ? target.Node : target.EdgeTo;
    }

    /// <summary>
    /// Carries the general's errand: closes on and chases the hunted band, marches to the region of a relief or conquest
    /// and holds there, and waits where it stands while a stronger enemy holds the goal. False when the general has none.
    /// </summary>
    private bool OnMission(CampaignWorld world, Army army, List<SimCommand> commands)
    {
        Mission? mission = world.MissionOf(army.General);
        if (mission is null)
        {
            return false;
        }

        int goal = MissionGoal(world, mission);
        if (goal < 0)
        {
            return false;
        }

        if (mission.Kind == MissionKind.HuntOutlaws)
        {
            Army target = world.ArmyById(mission.TargetArmy)!;
            if (target.Node >= 0 && (target.Node == army.Node || world.LinksOf(army.Node).Contains(target.Node)))
            {
                if (army.Pursuing != target.Id)
                {
                    commands.Add(new ArmyPursueCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, ArmyId = army.Id, TargetArmyId = target.Id });
                }

                return true;
            }
        }

        if (goal == army.Node || Outmatched(world, army, HostileStrengthAt(world, goal)))
        {
            return true;
        }

        commands.Add(Move(world, army, goal));
        return true;
    }

    /// <summary>One region a day, at most: the court's richest unheld land goes to its most deserving member of fief rank.</summary>
    private void Fiefs(CampaignWorld world, List<SimCommand> commands)
    {
        int seat = world.CapitalOf(Faction);
        int region = -1;
        for (int r = 0; r < world.RegionCount; r++)
        {
            if (world.Regions[r].Owner != Faction || r == seat || world.FiefHolderOf(r) is not null)
            {
                continue;
            }

            if (region < 0 || world.RegionData(r).Food > world.RegionData(region).Food)
            {
                region = r;
            }
        }

        if (region < 0)
        {
            return;
        }

        Character? pick = null;
        IReadOnlyList<Character> people = world.People;
        for (int i = 0; i < people.Count; i++)
        {
            Character person = people[i];
            if (!person.IsAlive || person.Faction != Faction || person.Fief >= 0 || person.Rank < Character.FiefRank
                || person.Post is not (CharacterPost.General or CharacterPost.Governor or CharacterPost.Courtier))
            {
                continue;
            }

            if (pick is null || person.Merit > pick.Merit || (person.Merit == pick.Merit && person.Fame > pick.Fame))
            {
                pick = person;
            }
        }

        if (pick is not null)
        {
            commands.Add(new GrantFiefCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, CharacterId = pick.Id, Region = region });
        }
    }

    /// <summary>
    /// The court's foreign policy, once a day: answer every offer by the common rule, sue for peace when weary or
    /// outmatched, pick a fight with a weaker, disliked neighbour when at peace with everyone, court an ally against a
    /// shared enemy, and buy goodwill from a sour neighbour when the treasury is full.
    /// </summary>
    private void Diplomacy(CampaignWorld world, Character? ruler, List<SimCommand> commands)
    {
        IReadOnlyList<DiplomaticOffer> offers = world.Offers;
        for (int i = 0; i < offers.Count; i++)
        {
            if (offers[i].To == Faction)
            {
                commands.Add(new AnswerOfferCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, OfferId = offers[i].Id, Accept = world.WouldAccept(offers[i]) });
            }
        }

        int n = world.Factions.Count;
        int mine = Math.Max(1, world.Strength(Faction));
        int weary = world.WearinessOf(Faction);
        AiPersonality nature = world.PersonalityOf(ruler);
        int silver = world.Factions[Faction].Silver;
        int wars = 0;
        for (int g = 0; g < n; g++)
        {
            if (g == Faction || !world.AtWar(Faction, g))
            {
                continue;
            }

            wars++;
            int theirs = world.Strength(g);
            int days = world.Day - world.WarSince(Faction, g);
            bool losing = mine * 10 < theirs * 6;
            // The bold and the vengeful hold on longer; a clear head sues for peace sooner, and so does a ruler whose vow
            // is kept at home; one sworn to take land or to pay back this very court holds on.
            int tired = 50 + (nature.Boldness + nature.Vengefulness - nature.Rationality) / 6 + VowWar(world, g) * 10;
            if (PressTerms(world, g, days, nature, commands))
            {
                continue;
            }

            if ((weary >= tired || losing || (days > world.DaysPerYear && weary >= tired / 2)) && world.Day % 4 == Faction % 4 && !Pending(world, Faction, g, DiplomaticAction.OfferPeace))
            {
                commands.Add(new DiplomacyCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, Target = g, Action = DiplomaticAction.OfferPeace, Silver = losing ? Math.Min(silver / 4, 150) : 0 });
            }
        }

        if (wars == 0 && weary < 20 && ruler is not null && world.Day % 8 == Faction % 8)
        {
            // A fight is picked with the least liked neighbour that is clearly weaker. How much weaker, and how little liked,
            // is the ruler's nature: the bold and the grasping take on equals, the gentle need a real grudge.
            int bold = Math.Clamp(8 + (nature.Boldness + nature.Greed) / 50 + (ruler.HasTrait(CharacterTrait.Ambitious) || ruler.HasTrait(CharacterTrait.Cruel) ? 1 : 0), 6, 12);
            int target = -1;
            int worst = 30 + (nature.Vengefulness + nature.Greed) / 10 - Math.Max(0, nature.Compassion) / 4 - Math.Max(0, nature.Honor) / 10;
            for (int g = 0; g < n; g++)
            {
                if (g == Faction || world.StanceOf(Faction, g) != Stance.Peace || world.AtTruce(Faction, g) || !world.Neighbours(Faction, g))
                {
                    continue;
                }

                // The ruler's vow moves the reckoning: sworn to conquer, a smaller grudge and a closer match will do; sworn
                // against this court, it is the target; sworn to peaceful works, only an easy war is worth it.
                int vow = VowWar(world, g);
                int opinion = world.OpinionOf(Faction, g) - vow * 25;
                if (opinion < worst && world.Strength(g) * 10 <= mine * Math.Clamp(bold + vow * 2, 5, 14))
                {
                    worst = opinion;
                    target = g;
                }
            }

            if (target >= 0)
            {
                commands.Add(new DiplomacyCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, Target = target, Action = DiplomaticAction.DeclareWar });
            }
        }

        if (world.Day % 16 == Faction % 16)
        {
            for (int g = 0; g < n; g++)
            {
                if (g == Faction || world.StanceOf(Faction, g) != Stance.Peace
                    || Pending(world, Faction, g, DiplomaticAction.ProposeAlliance))
                {
                    continue;
                }

                int referral = world.CourtReferralBonus(Faction, g);
                if (world.OpinionOf(Faction, g) + referral >= 30 - nature.Sociability / 5
                    && (world.SharedEnemy(Faction, g) || (referral > 0 && world.Neighbours(Faction, g))))
                {
                    commands.Add(new DiplomacyCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, Target = g, Action = DiplomaticAction.ProposeAlliance });
                    break;
                }
            }
        }

        if (silver > 500 + Math.Max(0, nature.Greed) * 4 && world.Day % 16 == (Faction + 8) % 16)
        {
            for (int g = 0; g < n; g++)
            {
                if (g != Faction && world.StanceOf(Faction, g) == Stance.Peace && world.Neighbours(Faction, g) && world.OpinionOf(g, Faction) < -10)
                {
                    commands.Add(new DiplomacyCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, Target = g, Action = DiplomaticAction.SendGift, Silver = 100 });
                    break;
                }
            }
        }
    }

    /// <summary>How the ruler's vow and life's work bear on a war with this court: 2 sworn against it or bent on conquest, down to -2 for a ruler bent on peace.</summary>
    private int VowWar(CampaignWorld world, int other) => Math.Clamp(world.AspirationWarOf(Faction) + (world.AmbitionOf(Faction) is not { } vow ? 0 : world.AmbitionDefs[vow.Ambition].Kind switch
    {
        AmbitionKind.Vengeance => vow.Target == other ? 2 : 0,
        AmbitionKind.Conquest => 1,
        AmbitionKind.Wealth or AmbitionKind.Order or AmbitionKind.Harmony or AmbitionKind.Learning => -1,
        _ => 0,
    }), -2, 2);

    /// <summary>
    /// Ahead on the war score, the court presses terms every fourth day once the war has run its first days: the goal
    /// region when the loser would give it up, else tribute when they would pay it. The greedy ask sooner; a court that
    /// would be refused keeps fighting.
    /// </summary>
    private bool PressTerms(CampaignWorld world, int g, int days, AiPersonality nature, List<SimCommand> commands)
    {
        int score = world.WarScoreOf(Faction, g);
        if (score <= 0 || days < CampaignWorld.MinWarDays || world.Day % 4 != (Faction + 2) % 4
            || Pending(world, Faction, g, DiplomaticAction.DemandCession) || Pending(world, Faction, g, DiplomaticAction.DemandTribute))
        {
            return false;
        }

        int goal = world.WarGoalOf(Faction, g);
        DiplomaticOffer probe = new(-1, Faction, g, DiplomaticAction.DemandCession, 0, -1, world.Day, world.Day + 1);
        if (goal >= 0 && world.Regions[goal].Owner == g && world.WouldAccept(probe))
        {
            commands.Add(new DiplomacyCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, Target = g, Action = DiplomaticAction.DemandCession });
            return true;
        }

        // Silver ends a war the court is tired of, one that has dragged on, or one already won on the ground; a fresh
        // court still ahead keeps marching for more land. The greedy settle for silver a little sooner.
        int tribute = world.TributeAsked(Faction, g);
        probe = new(-1, Faction, g, DiplomaticAction.DemandTribute, tribute, -1, world.Day, world.Day + 1);
        int weary = world.WearinessOf(Faction) + Math.Max(0, nature.Greed) / 5;
        bool settle = weary >= 30 || days > world.DaysPerYear / 2 || (world.HoldsWarGoal(Faction, g) && score >= 50);
        if (settle && tribute > 0 && world.WouldAccept(probe))
        {
            commands.Add(new DiplomacyCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, Target = g, Action = DiplomaticAction.DemandTribute });
            return true;
        }

        return false;
    }

    private static bool Pending(CampaignWorld world, int from, int to, DiplomaticAction action)
    {
        IReadOnlyList<DiplomaticOffer> offers = world.Offers;
        for (int i = 0; i < offers.Count; i++)
        {
            if (offers[i].From == from && offers[i].To == to && offers[i].Action == action)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A spare piece the ruler does not wear goes to the least loyal general or governor: a gift is cheaper than a defection.</summary>
    private void Gift(CampaignWorld world, Character ruler, List<SimCommand> commands)
    {
        Item? spare = null;
        IReadOnlyList<Item> items = world.Items;
        for (int i = 0; i < items.Count && spare is null; i++)
        {
            Item item = items[i];
            if (item.Owner == ruler.Id && !item.Equipped && item.Heirloom < 0)
            {
                spare = item;
            }
        }

        if (spare is null)
        {
            return;
        }

        Character? needy = null;
        IReadOnlyList<Character> people = world.People;
        for (int i = 0; i < people.Count; i++)
        {
            Character person = people[i];
            if (person.IsAlive && person.Faction == Faction && person.Id != ruler.Id && person.Post is CharacterPost.General or CharacterPost.Governor
                && person.Loyalty < 60 && (needy is null || person.Loyalty < needy.Loyalty))
            {
                needy = person;
            }
        }

        if (needy is not null)
        {
            commands.Add(new GiveItemCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, ItemId = spare.Id, CharacterId = needy.Id });
        }
    }

    private static bool Grown(Character person) =>
        person.Post is CharacterPost.Courtier or CharacterPost.General or CharacterPost.Governor or CharacterPost.Ruler;

    /// <summary>The ablest idle courtier of the faction not already given a post this sitting, by the two abilities that matter.</summary>
    /// <summary>Points a courtier born to a not yet accepted land earns toward governing it (a native speeds acceptance).</summary>
    private const int KinGovernorScore = 20;

    private Character? BestCourtier(CampaignWorld world, List<int> taken, Ability first, Ability second, ContentId? kin = null)
    {
        IReadOnlyList<Character> people = world.People;
        Character? best = null;
        int bestScore = -1;
        for (int i = 0; i < people.Count; i++)
        {
            Character person = people[i];
            if (!person.IsAlive || person.Faction != Faction || person.Post != CharacterPost.Courtier || taken.Contains(person.Id))
            {
                continue;
            }

            int score = person.Get(first) + person.Get(second) + (kin is { } culture && person.Culture == culture ? KinGovernorScore : 0);
            if (score > bestScore)
            {
                bestScore = score;
                best = person;
            }
        }

        return best;
    }

    private Character? BestFieldCommander(CampaignWorld world, Army army, List<int> taken)
    {
        Character? best = null;
        int bestScore = int.MinValue;
        foreach (Character candidate in world.People)
        {
            if (candidate.Faction != Faction || candidate.Post != CharacterPost.Courtier || taken.Contains(candidate.Id)
                || !world.CanAppoint(Faction, candidate, CharacterPost.General, army.Id)
                || candidate.HeldBy >= 0 || candidate.Follows >= 0 || candidate.TravelTo >= 0
                || world.IsHero(candidate.Id) || world.IsJailed(candidate)
                || world.OfficerArmyOf(candidate) is { } otherArmy && otherArmy.Id != army.Id)
            {
                continue;
            }

            int score = world.AssessFieldCommand(army, candidate).Total;
            if (score > bestScore)
            {
                best = candidate;
                bestScore = score;
            }
        }

        return best;
    }

    /// <summary>A grown, unmarried person of the other sex for <paramref name="single"/>: one of the court first, else a drifter in a held region.</summary>
    /// <summary>
    /// Hires one mercenary band a day when an army rests where a people lives, the people are at least neutral and
    /// the treasury keeps a reserve after the price; an army carries at most <see cref="CampaignWorld.MaxBandsPerArmy"/> bands.
    /// </summary>
    private void HireBands(CampaignWorld world, List<SimCommand> commands)
    {
        Faction faction = world.Factions[Faction];
        IReadOnlyList<Army> armies = world.Armies;
        for (int i = 0; i < armies.Count; i++)
        {
            Army army = armies[i];
            if (army.Faction != Faction || !army.IsAlive || army.Militia || army.Node < 0 || army.Raiding)
            {
                continue;
            }

            int bands = 0;
            for (int s = 0; s < army.Squads.Count; s++)
            {
                if (army.Squads[s].Mercenary)
                {
                    bands++;
                }
            }

            if (bands >= CampaignWorld.MaxBandsPerArmy)
            {
                continue;
            }

            IReadOnlyList<int> peoples = world.RegionPeoples(army.Node);
            for (int p = 0; p < peoples.Count; p++)
            {
                int people = peoples[p];
                if (world.Standing(Faction, people) < 0)
                {
                    continue;
                }

                int bandCount = world.FolkOf(people).Bands.Count;
                for (int band = 0; band < bandCount; band++)
                {
                    int price = world.BandPrice(Faction, people, band);
                    if (price < 0 || faction.Silver < price * 2 + CampaignWorld.StartingSilver / 2)
                    {
                        continue;
                    }

                    commands.Add(new HireBandCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, ArmyId = army.Id, People = world.PeopleIds[people], Band = band });
                    return;
                }
            }
        }
    }

    private Character? Match(CampaignWorld world, Character single)
    {
        IReadOnlyList<Character> people = world.People;
        Character? drifter = null;
        Character? best = null;
        int bestScore = int.MinValue;
        for (int i = 0; i < people.Count; i++)
        {
            Character person = people[i];
            if (!person.IsAlive || person.Id == single.Id || person.Sex == single.Sex || person.Spouse >= 0 || world.AgeOf(person) < Character.AdultAge
                || person.Father == single.Father && person.Father >= 0 || person.Mother == single.Mother && person.Mother >= 0
                || person.Id == single.Father || person.Id == single.Mother || single.Id == person.Father || single.Id == person.Mother)
            {
                continue;
            }

            if (person.Faction == Faction && Grown(person))
            {
                // A court weds for the children: the best blood for the next generation, with youth breaking ties.
                int score = world.BloodScore(single, person) - world.AgeOf(person);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = person;
                }

                continue;
            }

            if (drifter is null && person.Post == CharacterPost.Drifter && person.Region >= 0 && world.Regions[person.Region].Owner == Faction
                && world.Day - person.LastApproach >= CampaignWorld.RefusalDays)
            {
                drifter = person;
            }
        }

        return best ?? drifter;
    }

    /// <summary>
    /// Two of the faction's armies resting in the same friendly region, one of them too weak to advance, become one:
    /// the weaker marches into the stronger (ties go into the lower id), so a remnant keeps its men in the field
    /// instead of waiting for recruits or disbanding.
    /// </summary>
    private void MergeRemnants(CampaignWorld world, List<SimCommand> commands)
    {
        IReadOnlyList<Army> armies = world.Armies;
        for (int i = 0; i < armies.Count; i++)
        {
            Army weak = armies[i];
            if (!Resting(world, weak) || weak.Strength >= MinAdvanceStrength || weak.Strength * 10 >= weak.FullStrength * 7 || world.IsHero(weak.General))
            {
                continue;
            }

            Army? host = null;
            for (int j = 0; j < armies.Count; j++)
            {
                Army other = armies[j];
                if (j == i || other.Node != weak.Node || !Resting(world, other))
                {
                    continue;
                }

                bool stronger = other.Strength > weak.Strength || (other.Strength == weak.Strength && other.Id < weak.Id);
                if (stronger && (host is null || other.Strength > host.Strength))
                {
                    host = other;
                }
            }

            if (host is not null)
            {
                commands.Add(new ArmyMergeCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, ArmyId = weak.Id, IntoArmyId = host.Id });
            }
        }
    }

    private bool Resting(CampaignWorld world, Army army) =>
        army.Faction == Faction && army.IsAlive && !army.Militia && army.State == ArmyState.Idle && army.Node >= 0
        && world.Regions[army.Node].Owner == Faction && !world.PassCommandFor(army.Id).HasValue;

    /// <summary>
    /// An army is outmatched unless it brings a quarter again as many men as the enemy: the AI wants that margin
    /// before it attacks, and gives ground without it.
    /// </summary>
    public static bool Outmatched(int own, int hostile) => own * 4 < hostile * 5;

    /// <summary>
    /// The same reckoning as the general of this army makes it: a bold one rides in with as little as a tenth more men
    /// than the enemy, a timid one wants two fifths more.
    /// </summary>
    public static bool Outmatched(CampaignWorld world, Army army, int hostile)
    {
        int bold = world.PersonalityOf(world.CharacterById(army.General)).Boldness;
        return army.Strength * 400 < hostile * (500 - bold * 3 / 5);
    }

    /// <summary>An army is overrun when the enemy brings twice its numbers; even a capital's guard gives way then.</summary>
    public static bool Overrun(int own, int hostile) => own * 2 < hostile;

    /// <summary>The neighbouring region holding the largest hostile force the army can still crush, or -1 when there is none.</summary>
    private int SallyTarget(CampaignWorld world, Army army, int capital)
    {
        IReadOnlyList<int> links = world.LinksOf(capital);
        int best = -1;
        int bestThreat = 0;
        for (int k = 0; k < links.Count; k++)
        {
            int threat = Threat(world, links[k], includeDestinations: true);
            if (threat > bestThreat && !Outmatched(world, army, threat))
            {
                best = links[k];
                bestThreat = threat;
            }
        }

        return best;
    }

    /// <summary>True when a hostile field army stands in the region or next to it, or marches on either.</summary>
    private bool HostileAtTheGates(CampaignWorld world, int region)
    {
        if (Threat(world, region) > 0)
        {
            return true;
        }

        IReadOnlyList<int> links = world.LinksOf(region);
        for (int k = 0; k < links.Count; k++)
        {
            if (Threat(world, links[k]) > 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The army that guards the capital: the faction's strongest field army (ties to the lower id), as long as another
    /// field army is fit to carry the war; -1 when there is none (the last fit army attacks like any other) or the
    /// map has no capital for the faction. The guard keeps to the capital and answers threats nearby.
    /// </summary>
    public int Guard(CampaignWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (Capital(world) < 0)
        {
            return -1;
        }

        Army? guard = null;
        int fit = 0;
        IReadOnlyList<Army> armies = world.Armies;
        for (int i = 0; i < armies.Count; i++)
        {
            Army army = armies[i];
            if (army.Faction != Faction || !army.IsAlive || army.Militia || world.OnStation(army))
            {
                // A fleet on station keeps the sea, not the capital.
                continue;
            }

            if (FitToAdvance(army))
            {
                fit++;
            }

            // The victor still counts as a field force, but the pass keeps its commander away from the capital.
            if ((guard is null || army.Strength > guard.Strength) && !world.PassCommandFor(army.Id).HasValue)
            {
                guard = army;
            }
        }

        return guard is not null && fit >= 2 ? guard.Id : -1;
    }

    /// <summary>
    /// Where the guard should be: a nearby own region under threat if it can face it, else the capital (to hold it,
    /// or to retake it when it is lost and not too strongly held), else where it stands.
    /// </summary>
    private int GuardOrder(CampaignWorld world, Army army)
    {
        int capital = Capital(world);
        int threatened = NearestThreatenedOwnRegion(world, army);
        if (threatened >= 0)
        {
            return threatened;
        }

        if (army.Node == capital)
        {
            return capital;
        }

        if (world.Regions[capital].Owner == Faction || !Outmatched(world, army, HostileStrengthAt(world, capital)))
        {
            MarchTable table = MarchTable(world, army);
            if (table.Reaches(capital) && !PathIsBlocked(world, army, table, capital))
            {
                return capital;
            }
        }

        return army.Node;
    }

    private static bool FitToAdvance(Army army) =>
        army.Food >= Fix64.FromInt(MinFoodDaysToAdvance)
        && (army.Strength >= MinAdvanceStrength || army.Strength * 10 >= army.FullStrength * 7);

    /// <summary>A minor lord's seat, else the capital region of the faction's culture, or -1 when the map has none.</summary>
    private int Capital(CampaignWorld world)
    {
        if (world.Factions[Faction].Seat is int seat and >= 0)
        {
            return seat;
        }

        ContentId culture = world.Factions[Faction].Culture;
        for (int r = 0; r < world.RegionCount; r++)
        {
            Region region = world.RegionData(r);
            if (region.Capital && region.Culture == culture)
            {
                return r;
            }
        }

        return -1;
    }

    /// <summary>Nearest own region within <see cref="GuardReach"/> that an enemy stands in or marches on, if the army can face it.</summary>
    private int NearestThreatenedOwnRegion(CampaignWorld world, Army army)
    {
        // Most ticks nothing of ours is threatened: find the candidates first and only then pay for the march table.
        List<int> threatened = _threatenedScratch;
        threatened.Clear();
        for (int r = 0; r < world.RegionCount; r++)
        {
            if (world.Regions[r].Owner != Faction)
            {
                continue;
            }

            int threat = Threat(world, r, includeDestinations: true);
            if (threat == 0 || Outmatched(world, army, threat))
            {
                continue;
            }

            threatened.Add(r);
        }

        if (threatened.Count == 0)
        {
            return -1;
        }

        int best = -1;
        Fix64 bestCost = Fix64.FromInt(GuardReach);
        MarchTable table = MarchTable(world, army);
        foreach (int r in threatened)
        {
            if (!table.Reaches(r))
            {
                continue;
            }

            // A land where the camp sickens or starves (a plague) is worth a longer road around.
            Fix64 cost = table.Cost[r];
            int sickness = world.HardshipMorale(r);
            if (sickness > 0)
            {
                cost = cost * (2 + sickness) / 2;
            }
            if (cost < bestCost && !PathIsBlocked(world, army, table, r))
            {
                bestCost = cost;
                best = r;
            }
        }

        return best;
    }

    private ArmyMoveCommand? WithdrawAfterDefeat(CampaignWorld world, Army army)
    {
        // Check just after a defeat, then once an hour in case the situation at the rally point changes.
        if (army.GraceTicks <= 0 || (army.GraceTicks < CampaignWorld.RetreatGraceTicks - 1
                && world.Tick % CampaignWorld.TicksPerHour != 0)
            || world.WithdrawalOf(army) is not { } retreat)
            return null;

        int threat = Threat(world, retreat.Rally, includeDestinations: true);
        bool threatened = Outmatched(world, army, threat);
        Fix64 stores = world.SupplyAtArmyCamp(army, retreat.Rally)?.RationsAvailable ?? Fix64.Zero;
        bool shortOfSupply = army.Food < Fix64.One && stores < Fix64.One;
        if (!threatened && !shortOfSupply)
            return null;

        ArmyWithdrawalRefuge[] refuges = world.WithdrawalRefuges(army, retreat.Rally, retreat.Battlefield).ToArray();
        if (refuges.Length == 0)
            return null;

        ArmyMarchForecast? rallyMarch = refuges[0].Region == retreat.Rally ? refuges[0].March : null;
        var destination = refuges.Where(refuge => refuge.Region != retreat.Rally
                && (threatened || (rallyMarch is { } first
                    && refuge.March.ArrivalTick - first.ArrivalTick <= SupplyWithdrawalRange
                    && refuge.Stores >= Fix64.Max(Fix64.One, refuge.March.RationsNeeded - first.RationsNeeded))))
            .Select(refuge => (Refuge: refuge, Threat: Threat(world, refuge.Region, includeDestinations: true)))
            .Where(option => !Outmatched(world, army, option.Threat))
            .OrderBy(option => option.Threat)
            .ThenBy(option => option.Refuge.March.FirstShortfallTick.HasValue)
            .ThenBy(option => option.Refuge.March.ArrivalTick)
            .ThenByDescending(option => option.Refuge.Walls)
            .ThenBy(option => option.Refuge.Region)
            .Select(option => (int?)option.Refuge.Region).FirstOrDefault();
        return destination is int target
            ? Move(world, army, target) with { Via = world.RegionData(retreat.Rally).Id } : null;
    }

    private ArmyMoveCommand Move(CampaignWorld world, Army army, int target) => new()
    {
        Tick = world.Tick,
        PlayerId = PlayerId,
        Sequence = _sequence++,
        ArmyId = army.Id,
        Target = world.RegionData(target).Id,
    };

    private MarchTable MarchTable(CampaignWorld world, Army army)
    {
        if (_marchScratch?.Cost.Length != world.RegionCount)
        {
            _marchScratch = new MarchSearchWorkspace(world.RegionCount);
        }

        return world.MarchTable(army, army.Node, _marchScratch);
    }

    /// <summary>Nearest region by march time that is friendly (<paramref name="friendly"/>) or enemy-held; ties go to the lower index.</summary>
    private int Nearest(CampaignWorld world, Army army, bool friendly)
    {
        int best = -1;
        Fix64 bestCost = Fix64.MaxValue;
        // On sea maps CanEnterTerrain requires a known destination for every
        // edge, even inland. A court with no known target needs no route search.
        MarchTable? table = null;
        for (int r = 0; r < world.RegionCount; r++)
        {
            if (r == army.Node || world.HasSea && !world.Knows(army.Faction, r))
            {
                continue;
            }

            int owner = world.Regions[r].Owner;
            bool unclaimed = world.HasSea && owner < 0 && !world.IsSea(r);
            bool matches = friendly ? owner == Faction : (owner >= 0 && world.Hostile(owner, Faction)) || unclaimed;
            if (!matches)
            {
                continue;
            }

            table ??= MarchTable(world, army);
            if (!table.Reaches(r))
            {
                continue;
            }

            if (!friendly && Outmatched(world, army, HostileStrengthAt(world, r)))
            {
                // Do not walk into a stronger garrison.
                continue;
            }

            if (friendly && Outmatched(world, army, Threat(world, r)))
            {
                // No refuge where a stronger enemy already waits or is heading.
                continue;
            }

            // A land where the camp sickens or starves (a plague) is worth a longer road around.
            Fix64 cost = table.Cost[r];
            int sickness = world.HardshipMorale(r);
            if (sickness > 0)
            {
                cost = cost * (2 + sickness) / 2;
            }

            if (cost < bestCost && !PathIsBlocked(world, army, table, r))
            {
                bestCost = cost;
                best = r;
            }
        }

        return best;
    }

    /// <summary>True when the quickest route passes a region where a stronger enemy stands; the army would never arrive.</summary>
    private bool PathIsBlocked(CampaignWorld world, Army army, MarchTable table, int target)
    {
        for (int node = table.Previous[target]; node >= 0 && node != table.From; node = table.Previous[node])
        {
            if (Outmatched(world, army, HostileStrengthAt(world, node)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Hostile men standing in a region or marching toward it; with <paramref name="includeDestinations"/> also those
    /// whose whole march ends there, which is what a guard watching the roads reacts to.
    /// </summary>
    private int Threat(CampaignWorld world, int region, bool includeDestinations = false)
    {
        RefreshThreats(world);
        return includeDestinations ? _threatBound[region] : _threatNear[region];
    }

    /// <summary>
    /// Hostile strength standing in or marching on every region, gathered in one pass over the armies and kept until
    /// the next <see cref="Think"/> (the world does not change while the AI thinks; its commands apply next step).
    /// </summary>
    private void RefreshThreats(CampaignWorld world)
    {
        if (ReferenceEquals(_threatWorld, world) && _threatTick == world.Tick && _threatNear.Length == world.RegionCount)
        {
            return;
        }

        _threatWorld = world;
        _threatTick = world.Tick;
        if (_threatNear.Length != world.RegionCount)
        {
            _threatNear = new int[world.RegionCount];
            _threatBound = new int[world.RegionCount];
        }

        Array.Clear(_threatNear);
        Array.Clear(_threatBound);
        IReadOnlyList<Army> armies = world.Armies;
        for (int i = 0; i < armies.Count; i++)
        {
            Army other = armies[i];
            if (!other.IsAlive || !world.HostileTo(other, Faction))
            {
                continue;
            }

            if (other.Node >= 0)
            {
                _threatNear[other.Node] += other.Strength;
                _threatBound[other.Node] += other.Strength;
                continue;
            }

            if (other.EdgeTo >= 0)
            {
                _threatNear[other.EdgeTo] += other.Strength;
                _threatBound[other.EdgeTo] += other.Strength;
            }

            if (other.Path.Count > 0 && other.Path[^1] >= 0 && other.Path[^1] != other.EdgeTo)
            {
                _threatBound[other.Path[^1]] += other.Strength;
            }
        }
    }

    // Count relief that can reach the gate before it falls. The ordinary threat table
    // includes every army on an incoming road, even one still several days away.
    private int ThreatAtPass(CampaignWorld world, PassCommand sentry)
    {
        int region = sentry.Region;
        RegionState town = world.Regions[region];
        int progress = town.CapturingFaction == Faction ? town.CaptureTicks : 0;
        int deadline = Math.Min(sentry.Until, world.Tick + world.CaptureTicksRequired(region) - progress);
        int total = 0;
        IReadOnlyList<Army> armies = world.Armies;
        for (int i = 0; i < armies.Count; i++)
        {
            Army other = armies[i];
            if (!other.IsAlive || !world.HostileTo(other, Faction))
                continue;
            if (other.Node == region || (other.Node < 0 && other.EdgeTo == region
                && world.ForecastMarch(other, []) is { } march && march.ArrivalTick <= deadline))
                total += other.Strength;
        }

        return total;
    }

    private int HostileStrengthAt(CampaignWorld world, int region)
    {
        int total = 0;
        IReadOnlyList<Army> armies = world.Armies;
        for (int i = 0; i < armies.Count; i++)
        {
            Army other = armies[i];
            if (other.IsAlive && other.Node == region && world.HostileTo(other, Faction))
            {
                total += other.Strength;
            }
        }

        return total;
    }
}
