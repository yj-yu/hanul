using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

/// <summary>A report from the last daily wage calculation. Never used to determine the next one.</summary>
public sealed record CompanionPay(int Hero, int Person, int Region, int Tick, int Wage, bool Paid, bool Left)
{
    public const int TrailDays = 7;
    public const int Limit = CampaignWorld.MaxCompanions * TrailDays;

    public bool Fits(CampaignWorld world, int hero)
    {
        if (Hero != hero || Person == Hero || Wage <= 0 || Tick <= 0 || Tick > world.Tick
            || Tick % CampaignWorld.TicksPerDay != 0 || (uint)Region >= world.RegionCount
            || world.CharacterById(Person) is not { IsAlive: true } person) return false;

        int days = world.Day - Tick / CampaignWorld.TicksPerDay;
        return Left
            ? !Paid && days < TrailDays && person.Post == CharacterPost.Drifter && person.Follows < 0
                && person.Region == Region && person.TravelTo < 0
            : days == 0 && person.Post == CharacterPost.Companion && person.Follows == Hero;
    }
}

/// <summary>
/// Companions (길벗): people of the road a hero takes along. A companion serves no court and leads nothing; they stand
/// where the hero stands, are paid from the hero's purse each day, lend their valour and command to the hero in
/// battle, grow with the hero's victories and share the risks of a defeat. Unpaid or slighted long enough they walk,
/// and a hero who dies or is taken leaves them on the road where the company stood.
/// </summary>
public sealed partial class CampaignWorld
{
    // Transient, like Events. The client keeps only its own hero's reports.
    private readonly List<CompanionPay> _dailyPay = new();
    public IReadOnlyList<CompanionPay> DailyPay => _dailyPay;

    /// <summary>Companions a hero with no name yet can keep.</summary>
    public const int BaseCompanions = 2;

    /// <summary>Companions nobody keeps more of.</summary>
    public const int MaxCompanions = 6;

    /// <summary>Renown for each further companion a hero may keep.</summary>
    public const int FamePerCompanion = 40;

    /// <summary>Silver a companion is paid each day from the hero's purse; a spouse rides for nothing.</summary>
    public const int CompanionWage = 2;

    /// <summary>Goodwill a companion starts with; it grows a point a paid day and falls when the purse is empty.</summary>
    public const int CompanionStartingLoyalty = 50;

    /// <summary>Goodwill lost for each day without pay.</summary>
    public const int UnpaidCompanionLoyalty = 8;

    /// <summary>A companion whose feeling for the hero sinks to this or below leaves.</summary>
    public const int CompanionGrudge = -40;

    /// <summary>Odds in one that a wandering companion takes to the road again on a given day.</summary>
    public const int RestlessCompanionOdds = 240;

    /// <summary>Most the hero's hit points and attack grow in a hundred for the company riding with them.</summary>
    public const int MaxCompanionBonus = 40;

    /// <summary>Most defence the company adds.</summary>
    public const int MaxCompanionDefense = 6;

    /// <summary>In a hundred: a companion falls when the band they rode with is destroyed.</summary>
    public const int CompanionFallOdds = 10;

    /// <summary>In a hundred: a companion is taken when the band they rode with is destroyed (after the fall roll).</summary>
    public const int CompanionCaptureOdds = 15;

    /// <summary>Attack (in a hundred) each blade in the company adds before the cap.</summary>
    public const int BladeAttack = 3;

    /// <summary>Defence each lieutenant in the company adds before the cap.</summary>
    public const int LieutenantDefense = 1;

    /// <summary>Silver a steward saves on every companion's daily wage.</summary>
    public const int StewardSaving = 1;

    /// <summary>Every this many days a counsel eases the hero's stress by one.</summary>
    public const int CounselDays = 4;

    /// <summary>Every this many days a bard adds one to the hero's renown.</summary>
    public const int BardDays = 10;

    /// <summary>Most people a hero may swear kinship with.</summary>
    public const int SwornLimit = 3;

    /// <summary>Least regard, each for the other, before kinship can be sworn.</summary>
    public const int SwornRelation = 60;

    /// <summary>Attack (in a hundred) each sworn companion adds on top of their role, before the cap.</summary>
    public const int SwornAttack = 2;

    /// <summary>Regard for the hero from which a companion fights devoted: an extra <see cref="DevotedAttack"/> each, on top of the sworn bond.</summary>
    public const int DevotedRelation = 80;

    /// <summary>Attack (in a hundred) each devoted companion adds before the cap.</summary>
    public const int DevotedAttack = 1;

    /// <summary>Regard for the hero below which a companion fights half-heartedly: their valour and command count half.</summary>
    public const int ColdRelation = 20;

    /// <summary>
    /// Why the hero cannot swear kinship with the person now: "self", "state" (a child or a prisoner), "post" (only a
    /// companion riding with the hero), "sworn" (already), "full" (three sworn already), "bond" (regard short on either
    /// side) or null when they can.
    /// </summary>
    public string? SwearObstacle(Character hero, Character person)
    {
        ArgumentNullException.ThrowIfNull(hero);
        ArgumentNullException.ThrowIfNull(person);
        if (!hero.IsAlive || !person.IsAlive || hero.Id == person.Id)
        {
            return "self";
        }

        if (hero.Post is CharacterPost.Child or CharacterPost.Prisoner)
        {
            return "state";
        }

        if (person.Post != CharacterPost.Companion || person.Follows != hero.Id)
        {
            return "post";
        }

        if (hero.IsSwornTo(person.Id))
        {
            return "sworn";
        }

        if (hero.Sworn.Count >= SwornLimit)
        {
            return "full";
        }

        return hero.RelationWith(person.Id) < SwornRelation || person.RelationWith(hero.Id) < SwornRelation ? "bond" : null;
    }

    private void SwearKinship(SwearKinshipCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        Character? person = CharacterById(command.CharacterId);
        if (hero is null || person is null || SwearObstacle(hero, person) is not null)
        {
            return;
        }

        Swear(hero, person.Id);
        Swear(person, hero.Id);
        hero.ChangeRelation(person.Id, 20);
        person.ChangeRelation(hero.Id, 20);
        hero.Fame += 2;
        person.Loyalty = Character.MaxLoyalty;
        int region = LocationOf(hero);
        RememberSwearingKinship(hero, person, region);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.SwornKinship, region, -1, -1, hero.Faction, hero.Id, person.Id));
        Record(hero, DeedKind.SworeKinship, person.Id);
        Record(person, DeedKind.SworeKinship, hero.Id);
    }

    private static void Swear(Character person, int other)
    {
        int at = 0;
        while (at < person.Sworn.Count && person.Sworn[at] < other)
        {
            at++;
        }

        person.Sworn.Insert(at, other);
    }

    /// <summary>What a companion is to the company: by the ability they are best at.</summary>
    public static CompanionRole RoleOf(Character companion)
    {
        ArgumentNullException.ThrowIfNull(companion);
        return companion.BestAbility() switch
        {
            Ability.Valour => CompanionRole.Blade,
            Ability.Wisdom => CompanionRole.Counsel,
            Ability.Command => CompanionRole.Lieutenant,
            Ability.Governance => CompanionRole.Steward,
            _ => CompanionRole.Bard,
        };
    }

    /// <summary>Whether somebody in the leader's company fills the role.</summary>
    public bool HasRole(int leader, CompanionRole role)
    {
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.IsAlive && person.Post == CharacterPost.Companion && person.Follows == leader && RoleOf(person) == role)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>What a companion of the leader's company is paid a day: the wage, less what a steward saves, never nothing.</summary>
    public int WageOf(Character leader)
    {
        ArgumentNullException.ThrowIfNull(leader);
        return HasRole(leader.Id, CompanionRole.Steward) ? Math.Max(1, CompanionWage - StewardSaving) : CompanionWage;
    }

    /// <summary>The companions riding with a person, in ascending id order.</summary>
    public int CompanionsOf(int leader, List<Character> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        int count = 0;
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.IsAlive && person.Post == CharacterPost.Companion && person.Follows == leader)
            {
                into.Add(person);
                count++;
            }
        }

        return count;
    }

    public int CompanionCount(int leader)
    {
        int count = 0;
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.IsAlive && person.Post == CharacterPost.Companion && person.Follows == leader)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>How many companions the hero may keep: two, one more for every forty renown, one more at the head of a band, one more for every two court ranks.</summary>
    public static int CompanionSlots(Character hero)
    {
        ArgumentNullException.ThrowIfNull(hero);
        int slots = BaseCompanions + hero.Fame / FamePerCompanion + hero.Rank / 2 + (hero.Post is CharacterPost.Captain or CharacterPost.Chief ? 1 : 0);
        return Math.Min(MaxCompanions, slots);
    }

    /// <summary>The joining gift a drifter asks of the hero: nothing from a spouse, otherwise by ability and name.</summary>
    public static int CompanionFee(Character hero, Character person)
    {
        ArgumentNullException.ThrowIfNull(hero);
        ArgumentNullException.ThrowIfNull(person);
        return person.Spouse == hero.Id ? 0 : 15 + person.AbilitySum / 10 + person.Fame / 2;
    }

    /// <summary>
    /// The odds in a hundred that a drifter rides with the hero: the hero's charm, name and friendship speak for it; a
    /// bigger name than the hero's speaks against it; wanderers come gladly, the brave follow a captain, the cautious
    /// shun an outlaw, the ambitious want a leader with men, and the greedy count the hero's purse. A spouse always comes.
    /// </summary>
    public int CompanionChance(Character hero, Character person)
    {
        ArgumentNullException.ThrowIfNull(hero);
        ArgumentNullException.ThrowIfNull(person);
        if (person.Spouse == hero.Id)
        {
            return 100;
        }

        int chance = 35 + EffectiveAbility(hero, Ability.Charm) / 2 + person.RelationWith(hero.Id) / 2 + hero.RelationWith(person.Id) / 4 + Math.Min(25, hero.Fame / 6);
        if (person.Fame > hero.Fame)
        {
            chance -= Math.Min(25, (person.Fame - hero.Fame) / 2);
        }

        bool leadsMen = hero.Post is CharacterPost.Captain or CharacterPost.Chief;
        if (person.HasTrait(CharacterTrait.Wanderer))
        {
            chance += 15;
        }

        if (person.HasTrait(CharacterTrait.Brave) && leadsMen)
        {
            chance += 10;
        }

        if (person.HasTrait(CharacterTrait.Cautious) && hero.Post == CharacterPost.Chief)
        {
            chance -= 15;
        }

        if (person.HasTrait(CharacterTrait.Ambitious) && !leadsMen)
        {
            chance -= 10;
        }

        if (person.HasTrait(CharacterTrait.Greedy))
        {
            chance += Math.Min(15, hero.Silver / 40);
        }

        if (person.HasTrait(CharacterTrait.Charming) || hero.HasTrait(CharacterTrait.Charming))
        {
            chance += 5;
        }

        return Math.Clamp(chance, 5, 95);
    }

    /// <summary>
    /// Why the hero cannot take this person along now: "self", "state" (the hero is a child or a prisoner), "post" (only a
    /// drifter of the road comes along), "hero" (another player's), "age", "full" (no room in the company), "place" (not
    /// standing together), "silver" (the joining gift), "wait" (refused lately) or null when they can ask.
    /// </summary>
    public string? CompanionObstacle(Character hero, Character person)
    {
        ArgumentNullException.ThrowIfNull(hero);
        ArgumentNullException.ThrowIfNull(person);
        if (!hero.IsAlive || !person.IsAlive || hero.Id == person.Id)
        {
            return "self";
        }

        if (hero.Post is CharacterPost.Child or CharacterPost.Prisoner)
        {
            return "state";
        }

        if (person.Post != CharacterPost.Drifter)
        {
            return "post";
        }

        if (IsHero(person.Id))
        {
            return "hero";
        }

        if (!person.IsAdultAt(Day, DaysPerYear) || !hero.IsAdultAt(Day, DaysPerYear))
        {
            return "age";
        }

        if (CompanionCount(hero.Id) >= CompanionSlots(hero))
        {
            return "full";
        }

        int where = LocationOf(hero);
        // Riders keep their departure region until arrival, but cannot recruit or be recruited there.
        if (hero.TravelTo >= 0 || person.TravelTo >= 0 || where < 0 || LocationOf(person) != where)
        {
            return "place";
        }

        if (hero.Silver < HireFee(hero, person))
        {
            return "silver";
        }

        return Day - person.LastApproach < RefusalDays ? "wait" : null;
    }

    private void HireCompanion(HireCompanionCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        Character? person = CharacterById(command.CharacterId);
        if (hero is null || person is null || CompanionObstacle(hero, person) is not null)
        {
            return;
        }

        int where = LocationOf(hero);
        if (Random.NextInt(100) >= CompanionChance(hero, person))
        {
            // Only a refusal closes the door; a yes leaves the hero free to ask for more, a hand included.
            person.LastApproach = Day;
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.CompanionRefused, where, -1, -1, hero.Faction, person.Id, hero.Id));
            return;
        }

        int fee = HireFee(hero, person);
        hero.Silver -= fee;
        person.Silver += fee;
        person.Post = CharacterPost.Companion;
        person.Faction = -1;
        person.Follows = hero.Id;
        person.Region = where;
        person.Army = -1;
        person.Governs = -1;
        JoinWithBackground(person);
        person.ChangeRelation(hero.Id, 10);
        hero.ChangeRelation(person.Id, 10);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CompanionJoined, where, -1, -1, hero.Faction, person.Id, hero.Id, Amount: fee));
        Record(person, DeedKind.JoinedCompany, hero.Id);
        Record(hero, DeedKind.TookCompanion, person.Id);
    }

    private void DismissCompanion(DismissCompanionCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        Character? person = CharacterById(command.CharacterId);
        if (hero is null || person is null || !person.IsAlive || person.Post != CharacterPost.Companion || person.Follows != hero.Id)
        {
            return;
        }

        person.ChangeRelation(hero.Id, -5);
        hero.ChangeRelation(person.Id, -5);
        PartWays(person, hero, CompanionParting.Dismissed, LocationOf(hero));
    }

    /// <summary>The companion stays behind on the road as a drifter where the company stands.</summary>
    private void PartWays(Character companion, Character? leader, CompanionParting why, int where)
    {
        int leaderId = companion.Follows;
        companion.Follows = -1;
        companion.Post = CharacterPost.Drifter;
        companion.Faction = -1;
        companion.Loyalty = 0;
        companion.Region = where >= 0 ? where : Math.Max(0, companion.Region);
        if (why == CompanionParting.Dismissed)
        {
            companion.LastApproach = Day;
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CompanionLeft, companion.Region, -1, -1, leader?.Faction ?? -1, companion.Id, leaderId, Value: (int)why));
        Record(companion, DeedKind.PartedWays, leaderId);
        RememberDiscipleParting(companion, leader, where);
    }

    /// <summary>A hero who dies, is taken or otherwise cannot lead leaves their companions on the road where they stood.</summary>
    private void ReleaseCompanions(Character leader, int where, CompanionParting why)
    {
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.IsAlive && person.Post == CharacterPost.Companion && person.Follows == leader.Id)
            {
                PartWays(person, leader, why, where);
            }
        }
    }

    /// <summary>
    /// Once a day: every companion moves with their hero, draws their wage or loses heart, warms to the hero as the
    /// days pass and learns a little from them; a wanderer or someone the hero has wronged walks away.
    /// </summary>
    private void CompanionsDaily()
    {
        _dailyPay.Clear();
        _hearthReceipts.Clear();
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (!person.IsAlive || person.Post != CharacterPost.Companion)
            {
                continue;
            }

            Character? leader = CharacterById(person.Follows);
            if (leader is null || !leader.IsAlive || !IsHero(leader.Id) || leader.Post is CharacterPost.Child or CharacterPost.Prisoner)
            {
                PartWays(person, leader, CompanionParting.LeaderLost, leader is null ? person.Region : LocationOf(leader));
                continue;
            }

            int where = LocationOf(leader);
            if (where >= 0)
            {
                person.Region = where;
            }

            bool stayed = false;
            if (DrawsCompanionWage(person, leader))
            {
                // A spouse and sworn kin share the purse; everyone else draws a wage.
                int wage = WageOf(leader, person);
                if (leader.Silver >= wage)
                {
                    leader.Silver -= wage;
                    person.Silver += wage;
                    _dailyPay.Add(new(leader.Id, person.Id, person.Region, Tick + 1, wage, Paid: true, Left: false));
                    if (_firesides.Count > 0)
                        _hearthReceipts[person.Id] = (leader.Id, Tick + 1, wage);
                    person.Loyalty = Math.Min(Character.MaxLoyalty, person.Loyalty + 1);
                }
                else
                {
                    person.Loyalty = Math.Max(0, person.Loyalty - UnpaidCompanionLoyalty);
                    person.ChangeRelation(leader.Id, -2);
                    var decision = MissedHearthPay(leader, person, wage);
                    stayed = decision is { Left: false };
                    bool leaves = person.Loyalty == 0 || decision is { Left: true };
                    _dailyPay.Add(new(leader.Id, person.Id, person.Region, Tick + 1, wage, Paid: false, Left: leaves));
                    if (leaves)
                    {
                        PartWays(person, leader, CompanionParting.Unpaid, where);
                        continue;
                    }
                }
            }

            if (!stayed && !person.IsSwornTo(leader.Id) && (person.RelationWith(leader.Id) <= CompanionGrudge || (person.HasTrait(CharacterTrait.Wanderer) && Random.NextInt(RestlessCompanionOdds) == 0)))
            {
                PartWays(person, leader, CompanionParting.Restless, where);
                continue;
            }

            if (Day % 10 == person.Id % 10)
            {
                person.ChangeRelation(leader.Id, 1);
                leader.ChangeRelation(person.Id, 1);
            }

            if ((Day + person.Id) % 45 == 0)
            {
                // Days on the road beside a hero teach what the hero is best at.
                person.Raise(leader.BestAbility(), 1);
            }
        }

        // What the company does for its hero: a counsel's calm, a bard's tales.
        for (int h = 0; h < _heroes.Count; h++)
        {
            Character? hero = CharacterById(_heroes[h]);
            if (hero is null || !hero.IsAlive)
            {
                continue;
            }

            if (Day % CounselDays == 0 && HasRole(hero.Id, CompanionRole.Counsel))
            {
                AddStress(hero, -1);
            }

            if (Day % BardDays == BardDays / 2 && HasRole(hero.Id, CompanionRole.Bard))
            {
                hero.Fame++;
            }
        }
    }

    /// <summary>
    /// What the company adds to the hero's fighting: hit points and attack by the companions' valour (both in a hundred,
    /// capped), defence by their command; every blade adds attack and every lieutenant defence on top, under the same caps.
    /// Regard counts: a companion who thinks little of the hero (under <see cref="ColdRelation"/>) brings half their valour
    /// and command, and one devoted to them (<see cref="DevotedRelation"/> and up) adds <see cref="DevotedAttack"/>.
    /// </summary>
    public (int HpPercent, int AttackPercent, int Defense) CompanionBonus(Character general)
    {
        ArgumentNullException.ThrowIfNull(general);
        int valour = 0;
        int command = 0;
        int blades = 0;
        int lieutenants = 0;
        int sworn = 0;
        int devoted = 0;
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.IsAlive && person.Post == CharacterPost.Companion && person.Follows == general.Id)
            {
                int regard = person.RelationWith(general.Id);
                int heart = regard < ColdRelation ? 2 : 1;
                valour += EffectiveAbility(person, Ability.Valour) / heart;
                command += EffectiveAbility(person, Ability.Command) / heart;
                if (person.IsSwornTo(general.Id))
                {
                    sworn++;
                }

                if (regard >= DevotedRelation)
                {
                    devoted++;
                }

                switch (RoleOf(person))
                {
                    case CompanionRole.Blade:
                        blades++;
                        break;
                    case CompanionRole.Lieutenant:
                        lieutenants++;
                        break;
                    default:
                        break;
                }
            }
        }

        return (Math.Min(MaxCompanionBonus, valour / 6), Math.Min(MaxCompanionBonus * 3 / 4, valour / 8 + blades * BladeAttack + sworn * SwornAttack + devoted * DevotedAttack), Math.Min(MaxCompanionDefense, command / 50 + lieutenants * LieutenantDefense));
    }

    /// <summary>Every companion of a general who fought counts the battle.</summary>
    private void CompanionsFought(Character? general)
    {
        if (general is null)
        {
            return;
        }

        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.IsAlive && person.Post == CharacterPost.Companion && person.Follows == general.Id)
            {
                person.Battles++;
            }
        }
    }

    /// <summary>The companions of a winning general share the glory: renown, a cut of the spoils, warmer feelings and, every other victory, a point of valour.</summary>
    private void CompanionsAfterVictory(Character general, int region)
    {
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (!person.IsAlive || person.Post != CharacterPost.Companion || person.Follows != general.Id)
            {
                continue;
            }

            CreditCharacterVictory(person);
            person.Fame += 3;
            person.Silver += VictorySpoils / 3;
            RememberFightingBeside(general, person, region, won: true);
            person.ChangeRelation(general.Id, 3);
            general.ChangeRelation(person.Id, 2);
            if (person.Victories % 2 == 0)
            {
                person.Raise(GrowthOf(person), 1);
            }

            AddStress(person, -3);
            Record(person, DeedKind.Victory, region);
        }
    }

    /// <summary>
    /// The companions of a beaten general lose a little name and sleep; when the band is destroyed under them, one in
    /// ten falls and some of the rest are taken by the victor's court.
    /// </summary>
    private void CompanionsAfterDefeat(Character general, bool routed, int captor, int armyId, int region)
    {
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (!person.IsAlive || person.Post != CharacterPost.Companion || person.Follows != general.Id)
            {
                continue;
            }

            person.Fame = Math.Max(0, person.Fame - 1);
            AddStress(person, 6);
            Record(person, DeedKind.Defeat, region);
            RememberFightingBeside(general, person, region, won: false);
            if (!routed)
            {
                continue;
            }

            int roll = Random.NextInt(100);
            if (roll < CompanionFallOdds)
            {
                Die(person, Day, CampaignEventKind.CharacterFell, -1, armyId);
            }
            else if (roll < CompanionFallOdds + CompanionCaptureOdds && ValidFaction(captor))
            {
                Capture(person, captor, region);
            }
        }
    }
}
