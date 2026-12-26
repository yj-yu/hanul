using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Dealings between people and with the house: interactions from content (a cup shared, a gift, an insult, a bout,
/// a duel, a lesson), the games of chance and the ventures a person founds and keeps.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Hours an interaction takes.</summary>
    public const int InteractionHours = 2;

    /// <summary>Hours a game of chance takes.</summary>
    public const int GambleHours = 1;

    /// <summary>The skill content tags as the one dice and cards train, if any.</summary>
    private int GamblingSkill => SkillByRole("gambling");

    /// <summary>The skill content tags as the one bouts and duels train, if any.</summary>
    private int ArmsSkill => SkillByRole("arms");

    private int SkillByRole(string role)
    {
        IReadOnlyList<SkillDef> skills = SkillList;
        for (int i = 0; i < skills.Count; i++)
        {
            if (skills[i].Role == role)
            {
                return i;
            }
        }

        return -1;
    }

    // ---------------------------------------------------------------- interactions

    /// <summary>
    /// Why the person cannot turn to the other with the interaction: a town-life state code, "target" (dead, absent,
    /// a child, oneself), "post", "relation", "cooldown", a requirement code; null when they can.
    /// </summary>
    public string? InteractionObstacle(Character person, Character other, InteractionDef def)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(other);
        ArgumentNullException.ThrowIfNull(def);
        string? state = LifeStateObstacle(person);
        if (state is not null)
        {
            return state;
        }

        // A rider retains the departure region until arrival; that does not make them a town interaction target.
        if (other.Id == person.Id || !other.IsAlive || !other.IsAdultAt(Day, DaysPerYear)
            || other.TravelTo >= 0 || LocationOf(other) != LocationOf(person))
        {
            return "target";
        }

        if (def.Posts.Count > 0 && !def.Posts.Contains(PostKeys[(int)other.Post]))
        {
            return "post";
        }

        int feeling = other.RelationWith(person.Id);
        if (feeling < def.MinRelation || feeling > def.MaxRelation)
        {
            return "relation";
        }

        if (AskedLately(person, other.Id, IndexOf(InteractionList, def), def.CooldownDays))
        {
            return "cooldown";
        }

        if (def.Special == InteractionSpecial.Teach && TeachableAbility(person, other) < 0)
        {
            return "teach";
        }

        if (def.Special is InteractionSpecial.PersonalSupport or InteractionSpecial.DeclinePersonalSupport)
        {
            if (PersonalSupportAskedOf(person, other) is not { } request)
                return "target";
            if (def.Special == InteractionSpecial.PersonalSupport && person.Silver < request.Silver)
                return "silver";
        }

        if (def.Special == InteractionSpecial.AcceptFavorProvisions && FavorProvisionsFrom(person, other) == 0)
            return "target";

        return RequireObstacle(person, def.Requires, def.Cost);
    }

    private bool AskedLately(Character person, int other, int interaction, int days)
    {
        if (LifeOf(person.Id) is not { } record)
        {
            return false;
        }

        for (int i = 0; i < record.Asked.Count; i++)
        {
            LifeAsked asked = record.Asked[i];
            if (asked.Other == other && asked.Interaction == interaction && Day - asked.Day < days)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The chance in a hundred that the interaction comes off: the person's ability (and skill) against the other's, warmed by their feeling and their traits.</summary>
    public int InteractionChance(Character person, Character other, InteractionDef def)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(other);
        ArgumentNullException.ThrowIfNull(def);
        if (def.Ability is null)
        {
            return 100;
        }

        int mine = person.Get(AbilityOf(def.Ability)) + SkillLevel(person.Id, def.Skill) * 5;
        int theirs = other.Get(AbilityOf(def.Against ?? def.Ability));
        int chance = 50 + mine - theirs + other.RelationWith(person.Id) / 4 + def.Bonus;
        foreach (KeyValuePair<string, int> trait in def.Traits)
        {
            if (TraitNamed(trait.Key) is { } named && other.HasTrait(named))
            {
                chance += trait.Value;
            }
        }

        return Math.Clamp(chance, 5, 95);
    }

    private void Interact(InteractCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        Character? other = CharacterById(command.Target);
        if (hero is null || other is null || !_content.TryGetInteraction(command.Interaction, out InteractionDef? def)
            || InteractionObstacle(hero, other, def!) is not null)
        {
            return;
        }

        PerformInteraction(hero, other, def!);
    }

    /// <summary>The person turns to the other with the interaction; both must be able to (tests call it directly).</summary>
    internal void PerformInteraction(Character person, Character other, InteractionDef def)
    {
        int where = LocationOf(person);
        int index = IndexOf(InteractionList, def);
        LifeRecord record = Life(person);
        if (def.Special is InteractionSpecial.PersonalSupport or InteractionSpecial.DeclinePersonalSupport)
        {
            if (PersonalSupportAskedOf(person, other) is not { } request)
                return;
            bool help = def.Special == InteractionSpecial.PersonalSupport;
            if (help && person.Silver < request.Silver)
                return;

            var support = new LifeTally(person, record.Heat) { Other = other.Id, Detail = request.Silver };
            ApplyPersonalSupport(other, person, where, request.Silver, help);
            if (help)
                record.BusyUntil = Tick + InteractionHours * TicksPerHour;
            Note(support.Close(Tick, LifeNoteKind.Interaction, index, true, where, -1, record.Heat));
            return;
        }

        if (def.Special == InteractionSpecial.AcceptFavorProvisions)
        {
            int rations = FavorProvisionsFrom(person, other);
            if (rations == 0)
                return;

            var provisions = new LifeTally(person, record.Heat) { Other = other.Id, Detail = rations };
            AcceptFavorProvisions(person, other, rations, where);
            Note(provisions.Close(Tick, LifeNoteKind.Interaction, index, true, where, -1, record.Heat));
            return;
        }

        record.Asked.Add(new LifeAsked(other.Id, index, Day));
        record.BusyUntil = Tick + InteractionHours * TicksPerHour;
        person.Silver -= def.Cost;
        var tally = new LifeTally(person, record.Heat);
        tally.Other = other.Id;
        bool success;
        switch (def.Special)
        {
            case InteractionSpecial.Spar:
                success = ArmsBout(person, other) > 0;
                Practise(person, ArmsSkill, 2);
                if (Random.NextInt(100) < (success ? 15 : 30))
                {
                    person.Raise(Ability.Valour, 1);
                }

                break;
            case InteractionSpecial.Duel:
            case InteractionSpecial.DeathDuel:
                success = Duel(person, other, where, def.Special == InteractionSpecial.DeathDuel);
                break;
            case InteractionSpecial.Teach:
            {
                int ability = TeachableAbility(person, other);
                success = Random.NextInt(100) < InteractionChance(person, other, def);
                if (success && ability >= 0)
                {
                    person.Raise((Ability)ability, 1 + Random.NextInt(2));
                    tally.Detail = ability;
                }

                break;
            }

            default:
                success = Random.NextInt(100) < InteractionChance(person, other, def);
                break;
        }

        if (person.IsAlive)
        {
            ApplyLife(person, other, where, success ? def.Success : def.Failure, ref tally);
            if (def.Skill is { } skill)
            {
                Practise(person, SkillIndex(skill), 1);
            }

            if (def.Crime && _regions[where].Owner >= 0)
            {
                AddHeat(person, success ? 4 : 12);
            }
        }

        // A rumour has its own note for the person being discussed. The
        // exchange itself always belongs to the person we spoke with.
        tally.Other = other.Id;
        Note(tally.Close(Tick, LifeNoteKind.Interaction, index, success, where, -1, record.Heat));
    }

    /// <summary>The ability (as an index) in which the other is at least ten ahead of the person and furthest ahead; -1 when none.</summary>
    public int TeachableAbility(Character person, Character other)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(other);
        int best = -1;
        int lead = 9;
        for (int a = 0; a < Character.AbilityCount; a++)
        {
            int gap = other.Get((Ability)a) - person.Get((Ability)a);
            if (gap > lead)
            {
                lead = gap;
                best = a;
            }
        }

        return best;
    }

    /// <summary>Three passes of arms; returns the person's margin (positive: they won). Valour, the arms skill and a roll of thirty decide each pass.</summary>
    private int ArmsBout(Character person, Character other)
    {
        int margin = 0;
        int mine = person.Valour + SkillLevel(person.Id, ArmsSkill) * 3;
        int theirs = other.Valour + SkillLevel(other.Id, ArmsSkill) * 3;
        for (int pass = 0; pass < 3; pass++)
        {
            int a = mine + Random.NextInt(30);
            int b = theirs + Random.NextInt(30);
            margin += a > b ? 1 : a < b ? -1 : 0;
        }

        return margin == 0 ? (person.Valour >= other.Valour ? 1 : -1) : margin;
    }

    /// <summary>
    /// A duel: renown passes from the loser to the winner and the loser may be scarred; a duel to the death kills the
    /// loser, and their kin will not forget it. Returns whether the person won.
    /// </summary>
    private bool Duel(Character person, Character other, int where, bool toTheDeath)
    {
        bool won = ArmsBout(person, other) > 0;
        Character winner = won ? person : other;
        Character loser = won ? other : person;
        int stake = Math.Max(3, loser.Fame / 10);
        winner.Fame += stake;
        loser.Fame = Math.Max(0, loser.Fame - stake);
        Practise(person, ArmsSkill, 3);
        person.ChangeRelation(other.Id, -10);
        other.ChangeRelation(person.Id, -10);
        if (!toTheDeath)
        {
            MaybeScar(loser, 25, where);
            AddStress(loser, 6);
            return won;
        }

        winner.Fame += 5 + loser.Fame / 4;
        BreakHouseTruce(winner, loser, where);
        RememberHouseDeed(winner, loser, -16);
        for (int i = 0; i < _people.Count; i++)
        {
            Character kin = _people[i];
            if (kin.IsAlive && kin.Id != loser.Id && (kin.Id == loser.Spouse || kin.Father == loser.Id || kin.Mother == loser.Id
                || loser.Father == kin.Id || loser.Mother == kin.Id))
            {
                kin.ChangeRelation(winner.Id, -50);
            }
        }

        if (_regions[where].Owner >= 0 && winner.Post != CharacterPost.Ruler)
        {
            AddHeat(winner, 30);
        }

        Die(loser, Day, CampaignEventKind.CharacterDied, loser.Faction);
        return won;
    }

    // ---------------------------------------------------------------- games of chance

    /// <summary>The most the house takes on one game where the person stands: by the town's size.</summary>
    public int StakeLimit(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        int where = LocationOf(person);
        return where < 0 ? 0 : 20 + 20 * _regionRealm[where].Development;
    }

    /// <summary>Why the person cannot play: a town-life state code, "town" (a hamlet has no gambling house), "stake"; null when they can.</summary>
    public string? GambleObstacle(Character person, int stake)
    {
        ArgumentNullException.ThrowIfNull(person);
        string? state = LifeStateObstacle(person);
        if (state is not null)
        {
            return state;
        }

        int where = LocationOf(person);
        if (_regionRealm[where].Development < 2 && _regions[where].Owner >= 0)
        {
            return "town";
        }

        return stake < 1 || stake > person.Silver || stake > StakeLimit(person) ? "stake" : null;
    }

    /// <summary>The odds in a hundred that cheating is caught: 35, three fewer per level of the gambling skill, never below 5.</summary>
    public int CheatCaughtChance(Character person) => Math.Max(5, 35 - 3 * SkillLevel(person.Id, GamblingSkill));

    /// <summary>Cards a gambler draws at 투전, keeping the best: one, and one more for every three levels of skill, at most four.</summary>
    public int CardsDrawn(Character person) => Math.Min(4, 1 + SkillLevel(person.Id, GamblingSkill) / 3);

    private void Gamble(GambleCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || GambleObstacle(hero, command.Stake) is not null)
        {
            return;
        }

        Play(hero, command.Game, command.Stake, command.Pick, command.Cheat);
    }

    /// <summary>Plays one game for the person (tests call it directly). Detail packs the dice or cards: the player's in the high byte, the house's in the low.</summary>
    internal void Play(Character person, GambleGame game, int stake, int pick, bool cheat)
    {
        int where = LocationOf(person);
        LifeRecord record = Life(person);
        record.BusyUntil = Tick + GambleHours * TicksPerHour;
        var tally = new LifeTally(person, record.Heat);
        int mine;
        int house;
        bool won;
        switch (game)
        {
            case GambleGame.OddEven:
            {
                mine = 1 + Random.NextInt(6);
                house = 1 + Random.NextInt(6);
                won = (mine + house) % 2 == (pick == 1 ? 1 : 0);
                break;
            }

            case GambleGame.HighLow:
            {
                mine = 1 + Random.NextInt(6);
                house = 1 + Random.NextInt(6);
                int sum = mine + house;
                won = sum != 7 && (sum > 7) == (pick == 1);
                break;
            }

            default:
            {
                mine = 0;
                for (int c = CardsDrawn(person); c > 0; c--)
                {
                    mine = Math.Max(mine, 1 + Random.NextInt(10));
                }

                house = Math.Max(1 + Random.NextInt(10), 1 + Random.NextInt(10));
                won = mine > house;
                break;
            }
        }

        bool caught = false;
        if (cheat)
        {
            caught = Random.NextInt(100) < CheatCaughtChance(person);
            won = !caught;
            Practise(person, GamblingSkill, 1);
        }

        if (caught)
        {
            person.Silver -= stake;
            AddHeat(person, 15);
            AddStress(person, 5);
            person.Fame = Math.Max(0, person.Fame - 2);
        }
        else if (won)
        {
            // The house keeps a tenth of the winnings.
            person.Silver += stake - stake / 10;
        }
        else
        {
            person.Silver -= stake;
        }

        Practise(person, GamblingSkill, 1);
        tally.Detail = mine * 256 + house;
        tally.Detail2 = caught ? 2 : won ? 1 : 0;
        Note(tally.Close(Tick, LifeNoteKind.Gamble, (int)game, won, where, pick, record.Heat));
    }

    // ---------------------------------------------------------------- ventures

    /// <summary>Why the person cannot found the venture where they stand: a town-life state code, a requirement code, "owned" (they keep one of the kind here already); null when they can.</summary>
    public string? FoundObstacle(Character person, VentureDef def)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(def);
        string? state = LifeStateObstacle(person);
        if (state is not null)
        {
            return state;
        }

        int where = LocationOf(person);
        int index = IndexOf(VentureList, def);
        for (int i = 0; i < _ventures.Count; i++)
        {
            if (_ventures[i].Owner == person.Id && _ventures[i].Def == index && _ventures[i].Region == where)
            {
                return "owned";
            }
        }

        return RequireObstacle(person, def.Requires, def.Cost);
    }

    /// <summary>Silver it costs to raise the venture to its next level; 0 when it stands at its highest.</summary>
    public int RaiseCost(Venture venture)
    {
        ArgumentNullException.ThrowIfNull(venture);
        VentureDef def = VentureList[venture.Def];
        return venture.Level >= def.MaxLevel ? 0 : def.Cost * (venture.Level + 1);
    }

    /// <summary>Silver a day the venture pays its owner now.</summary>
    public int VentureIncome(Venture venture)
    {
        ArgumentNullException.ThrowIfNull(venture);
        VentureDef def = VentureList[venture.Def];
        int income = (def.Income << (venture.Level - 1)) + def.PerDevelopment * _regionRealm[venture.Region].Development / 3 + def.PerTenMembers * venture.Members / 10;
        int skill = def.Skill is { } id ? SkillLevel(venture.Owner, id) : 0;
        return income * (10 + skill) / 10;
    }

    /// <summary>The ventures the person keeps, in founding order.</summary>
    public List<Venture> VenturesOf(int person)
    {
        var owned = new List<Venture>();
        for (int i = 0; i < _ventures.Count; i++)
        {
            if (_ventures[i].Owner == person)
            {
                owned.Add(_ventures[i]);
            }
        }

        return owned;
    }

    private Venture? VentureById(int id)
    {
        for (int i = 0; i < _ventures.Count; i++)
        {
            if (_ventures[i].Id == id)
            {
                return _ventures[i];
            }
        }

        return null;
    }

    private void FoundVenture(FoundVentureCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || !_content.TryGetVenture(command.Venture, out VentureDef? def) || FoundObstacle(hero, def!) is not null)
        {
            return;
        }

        Found(hero, def!);
    }

    /// <summary>The person founds the venture where they stand; they must be able to (tests call it directly).</summary>
    internal Venture Found(Character person, VentureDef def)
    {
        int where = LocationOf(person);
        person.Silver -= def.Cost;
        int holder = _regions[where].Owner;
        if (def.PaysHolder && ValidFaction(holder))
        {
            _factions[holder].Silver += def.Cost;
        }

        var venture = new Venture(_nextVentureId++, IndexOf(VentureList, def), person.Id, where, Day);
        _ventures.Add(venture);
        person.Fame += 2;
        LifeRecord record = Life(person);
        record.BusyUntil = Math.Max(record.BusyUntil, Tick) + 4 * TicksPerHour;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.VentureFounded, where, -1, -1, holder, person.Id, Value: venture.Id));
        Note(new LifeNote(Tick, person.Id, LifeNoteKind.Venture, venture.Def, true, Silver: -def.Cost, Fame: 2, Region: where, Detail: venture.Id, Detail2: 1));
        return venture;
    }

    /// <summary>Why the person cannot raise or sell the venture: a town-life state code, "venture" (not theirs), "place" (not standing there), "top" (at its highest), "silver"; null when they can.</summary>
    public string? VentureObstacle(Character person, Venture venture, bool selling)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(venture);
        string? state = LifeStateObstacle(person);
        if (state is not null)
        {
            return state;
        }

        if (venture.Owner != person.Id || !_ventures.Contains(venture))
        {
            return "venture";
        }

        if (LocationOf(person) != venture.Region)
        {
            return "place";
        }

        if (selling)
        {
            return null;
        }

        int cost = RaiseCost(venture);
        return cost == 0 ? "top" : person.Silver < cost ? "silver" : null;
    }

    private void RaiseVenture(RaiseVentureCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        Venture? venture = VentureById(command.VentureId);
        if (hero is null || venture is null || VentureObstacle(hero, venture, selling: false) is not null)
        {
            return;
        }

        int cost = RaiseCost(venture);
        hero.Silver -= cost;
        venture.Level++;
        hero.Fame += 2;
        Note(new LifeNote(Tick, hero.Id, LifeNoteKind.Venture, venture.Def, true, Silver: -cost, Fame: 2, Region: venture.Region, Detail: venture.Id, Detail2: venture.Level));
    }

    private void SellVenture(SellVentureCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        Venture? venture = VentureById(command.VentureId);
        if (hero is null || venture is null || VentureObstacle(hero, venture, selling: true) is not null)
        {
            return;
        }

        VentureDef def = VentureList[venture.Def];
        int price = def.Cost * venture.Level / 2;
        hero.Silver += price;
        _ventures.Remove(venture);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.VentureClosed, venture.Region, -1, -1, -1, hero.Id, Value: venture.Id));
        Note(new LifeNote(Tick, hero.Id, LifeNoteKind.Venture, venture.Def, false, Silver: price, Region: venture.Region, Detail: venture.Id, Detail2: 0));
    }

    private void VenturesDaily()
    {
        for (int i = _ventures.Count - 1; i >= 0; i--)
        {
            Venture venture = _ventures[i];
            Character owner = _people[venture.Owner];
            if (!owner.IsAlive)
            {
                _ventures.RemoveAt(i);
                continue;
            }

            VentureDef def = VentureList[venture.Def];
            int income = VentureIncome(venture);
            owner.Silver += income;
            venture.Earned += income;
            int cap = def.MembersPerLevel * venture.Level;
            if (venture.Members < cap && Random.NextInt(2) == 0)
            {
                venture.Members = Math.Min(cap, venture.Members + 1 + owner.Charm / 40);
            }

            if ((Day - venture.FoundedDay) % 10 == 9)
            {
                owner.Fame += def.Fame * venture.Level;
                if (def.Skill is { } skill)
                {
                    Practise(owner, SkillIndex(skill), 2);
                }

                if (def.Heat > 0)
                {
                    AddHeat(owner, def.Heat);
                }
            }
        }
    }

    /// <summary>
    /// The dead do no more of the town life: the scene they were in closes, and their ventures pass to the living
    /// spouse, else to the eldest living grown child, else close.
    /// </summary>
    private void LifeOnDeath(Character late)
    {
        if (EncounterOf(late.Id) is { } active)
        {
            _activeEncounters.Remove(active);
        }

        int heir = VentureHeir(late);
        for (int i = _ventures.Count - 1; i >= 0; i--)
        {
            Venture venture = _ventures[i];
            if (venture.Owner != late.Id)
            {
                continue;
            }

            if (heir >= 0)
            {
                venture.Owner = heir;
                continue;
            }

            _ventures.RemoveAt(i);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.VentureClosed, venture.Region, -1, -1, -1, late.Id, Value: venture.Id));
        }
    }

    private int VentureHeir(Character late)
    {
        if (late.Spouse >= 0 && _people[late.Spouse].IsAlive)
        {
            return late.Spouse;
        }

        int heir = -1;
        for (int i = 0; i < _people.Count; i++)
        {
            Character child = _people[i];
            if (child.IsAlive && child.Id != late.Id && (child.Father == late.Id || child.Mother == late.Id) && child.IsAdultAt(Day, DaysPerYear)
                && (heir < 0 || child.BirthDay < _people[heir].BirthDay))
            {
                heir = child.Id;
            }
        }

        return heir;
    }
}
