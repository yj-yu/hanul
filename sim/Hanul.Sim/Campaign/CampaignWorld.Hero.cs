using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// The made hero and the daily life of every hero claimed with needs: a person built from a <see cref="HeroSetup"/> when the
/// world starts, and the hours after that, in which a hero on the road gets hungry and tired, buys meals and rooms
/// (or sleeps rough and risks their purse), beds down at night by themselves and collapses when driven too far.
/// Heroes leading an army, in a lockup or in chains are fed and bedded by others and feel none of it.
/// </summary>
public sealed partial class CampaignWorld
{
    public const int NightHours = 8;

    /// <summary>Hour of the day a free hero turns in by themselves when tired enough.</summary>
    public const int BedHour = 22;

    public const int HungerPerHour = 3;

    public const int FatiguePerHour = 2;

    /// <summary>Fatigue a lodged hero sheds in an hour of sleep; sleeping rough sheds <see cref="RoughRestPerHour"/>.</summary>
    public const int RestPerHour = 12;

    public const int RoughRestPerHour = 7;

    /// <summary>Hunger from which a hero with silver buys a plain meal on their own.</summary>
    public const int AutoMealHunger = 60;

    public const int MealPrice = 1;

    public const int MealFill = 60;

    public const int DinnerPrice = 3;

    /// <summary>Fatigue from which a free hero turns in at <see cref="BedHour"/>.</summary>
    public const int SleepyFatigue = 30;

    /// <summary>At this fatigue a hero drops where they stand.</summary>
    public const int CollapseFatigue = 100;

    public const int WearyFatigue = 70;

    public const int HungryHunger = 70;

    /// <summary>Odds in a hundred that someone goes through a rough sleeper's things.</summary>
    public const int RoughRobberyOdds = 15;

    /// <summary>Regard the hero and each companion gain for one another over a night at the campfire.</summary>
    public const int CampfireWarmth = 1;

    /// <summary>Stress an evening at home with one's own people takes off, on top of <see cref="HomeComfort"/>.</summary>
    public const int FamilyComfort = 2;

    /// <summary>Hp and attack (in a hundred) a hungry or weary hero loses on the field; doubled when starving or near collapse.</summary>
    public const int ConditionPenalty = 10;

    public const int MaxNeed = 100;

    /// <summary>Share of a squad's green men that a day of drill seasons into veterans (at least one).</summary>
    public const int DrillPercent = 10;

    /// <summary>What a day on the drill ground costs the hero in fatigue.</summary>
    public const int DrillFatigue = 15;

    /// <summary>Stress a night in one's own home takes off.</summary>
    public const int HomeComfort = 2;

    /// <summary>The most meals of road food a hero carries.</summary>
    public const int MaxRations = 6;

    /// <summary>Hours one meal lasts on the road before the next is wanted.</summary>
    public const int HoursPerRation = MealFill / HungerPerHour;

    private readonly SortedDictionary<int, DailyRecord> _daily = new();
    private int _createdHero = -1;

    /// <summary>The person the setup's hero became, or -1 when none was asked for.</summary>
    public int CreatedHero => _createdHero;

    /// <summary>The daily record of a hero living the daily life (claimed with <see cref="ClaimHeroCommand.Needs"/>), or null.</summary>
    public DailyRecord? DailyOf(int person) => _daily.TryGetValue(person, out DailyRecord? record) ? record : null;

    public bool IsAsleep(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        return DailyOf(person.Id) is { } record && record.SleepUntil > Tick;
    }

    /// <summary>Whether the hero's needs count: alive, grown, free of army, chains and lockup.</summary>
    public bool FeelsNeeds(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.IsAlive && person.Post is not (CharacterPost.Child or CharacterPost.Prisoner) && person.HeldBy < 0 && person.Army < 0
            && IsAdultOrHero(person) && !IsJailed(person);
    }

    private bool IsAdultOrHero(Character person) => person.IsAdultAt(Day, DaysPerYear) || IsHero(person.Id);

    /// <summary>Price of a house in a town: sixty silver, and forty more for each step of development past a hamlet.</summary>
    public int HomePrice(int region) => region >= 0 && region < _regions.Length ? 60 + 40 * Math.Max(0, _regionRealm[region].Development - 1) : 60;

    /// <summary>Price of a night at an inn where the person stands: one silver, plus one for each step of the town's development past a hamlet.</summary>
    public int InnPrice(int region) => region >= 0 && region < _regions.Length ? (1 + Math.Max(0, _regionRealm[region].Development - 1)) * HardshipPrices(region) / 100 : 1;

    /// <summary>Whether there is a town to buy a meal or a room in: a land region with an owner or a hamlet at least.</summary>
    public bool HasTown(int region) => region >= 0 && region < _regions.Length && !_sea[region];

    // ---------------------------------------------------------------- creation

    /// <summary>Makes the setup's hero as a drifter with the asked-for abilities and traits, standing in their origin.</summary>
    private int CreateHero(HeroSetup setup)
    {
        if (setup.Validate(_content) is { } why)
        {
            throw new ArgumentException($"The hero setup is not valid: {why}.", nameof(setup));
        }

        Culture culture = _content.GetCulture(setup.Culture);
        int region = HeroOrigin(setup);
        // Born half a year off the start, so the first birthday (and its yearly roll of the dice) is not day one.
        int birthDay = Day - setup.Age * DaysPerYear - DaysPerYear / 2;
        var person = new Character(_people.Count, culture.Id, setup.Sex, setup.GivenName.Trim(), setup.FamilyName.Trim(), culture.NameRules.FamilyFirst, culture.NameRules.Separator, birthDay)
        {
            Faction = -1,
            Post = CharacterPost.Drifter,
            Region = region,
            Silver = setup.Silver,
            TraitA = setup.TraitA,
            TraitB = setup.TraitB,
        };
        for (int a = 0; a < Character.AbilityCount; a++)
        {
            person.Set((Ability)a, setup.Abilities[a]);
        }

        FounderBlood(person);
        ChosenLooks(person, setup.Looks);
        AddPerson(person);
        House? house = FindHouse(culture.Id, person.FamilyName);
        if (house is null)
        {
            FoundHouse(person.FamilyName, culture.Id, person);
        }
        else
        {
            JoinHouse(person, house);
        }

        // The family home stands in the town they set out from: a free bed whenever they come back.
        Daily(person).Home = region;
        _createdHero = person.Id;
        return person.Id;
    }

    /// <summary>The region where the person has a home to sleep in for free, or -1.</summary>
    public int HomeOf(Character person) => DailyOf(person.Id)?.Home ?? -1;

    private int HeroOrigin(HeroSetup setup)
    {
        if (setup.Origin is { } origin && TryGetRegionIndex(origin, out int asked) && !_sea[asked])
        {
            return asked;
        }

        for (int i = 0; i < _landRegions.Length; i++)
        {
            if (_regionData[_landRegions[i]].Culture == setup.Culture)
            {
                return _landRegions[i];
            }
        }

        return _landRegions[0];
    }

    // ---------------------------------------------------------------- the hours

    private DailyRecord Daily(Character person)
    {
        if (!_daily.TryGetValue(person.Id, out DailyRecord? record))
        {
            record = new DailyRecord(person.Id);
            _daily.Add(person.Id, record);
        }

        return record;
    }

    /// <summary>Each hour, every hero living the daily life grows hungrier and wearier, eats when they can, and turns in at night.</summary>
    private void DailyHourly()
    {
        foreach (KeyValuePair<int, DailyRecord> pair in _daily)
        {
            Character? hero = CharacterById(pair.Key);
            if (hero is null || !hero.IsAlive)
            {
                continue;
            }

            DailyRecord record = pair.Value;
            if (!FeelsNeeds(hero))
            {
                // Somebody else feeds and beds them: the camp, the gaoler, the captor.
                record.Hunger = Math.Max(0, record.Hunger - MealFill);
                record.Fatigue = Math.Max(0, record.Fatigue - RestPerHour);
                record.SleepUntil = -1;
                continue;
            }

            int hourNext = (Tick + 1) % TicksPerDay / TicksPerHour;
            if (record.SleepUntil > Tick)
            {
                int rest = record.RoughSleep ? RoughRestPerHour : RestPerHour;
                record.Fatigue = Math.Max(0, record.Fatigue - rest);
                record.Hunger = Math.Min(MaxNeed, record.Hunger + 1);
                if (record.SleepUntil <= Tick + 1)
                {
                    record.SleepUntil = -1;
                    _events.Add(new CampaignEvent(Tick, CampaignEventKind.WokeUp, LocationOf(hero), -1, -1, -1, hero.Id, Value: record.Fatigue));
                }

                continue;
            }

            record.Hunger = Math.Min(MaxNeed, record.Hunger + HungerPerHour);
            record.Fatigue = Math.Min(MaxNeed, record.Fatigue + FatiguePerHour);
            int where = LocationOf(hero);
            if (record.Hunger >= AutoMealHunger && hero.Silver >= MealPrice && HasTown(where) && !IsBusy(hero) && hero.TravelTo < 0)
            {
                hero.Silver -= MealPrice;
                record.Hunger = Math.Max(0, record.Hunger - MealFill);
                record.Meals++;
            }
            else if (record.Hunger >= AutoMealHunger && hero.TravelTo >= 0 && record.Rations > 0)
            {
                // On the road the saddlebag feeds them.
                record.Rations--;
                record.Hunger = Math.Max(0, record.Hunger - MealFill);
                record.Meals++;
            }
            else if (record.Hunger >= AutoMealHunger && (hero.TravelTo >= 0 || !HasTown(where)) && !IsBusy(hero))
            {
                // Living off the land: the catch in the satchel feeds them when the saddlebag is empty.
                EatFromSatchel(hero, record);
            }

            // Say it once each time a line is crossed, so the chronicle warns before the body gives out.
            int hungerStage = record.Hunger >= MaxNeed ? 2 : record.Hunger >= HungryHunger ? 1 : 0;
            if (hungerStage > record.HungerWarned)
            {
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.Hungry, where, -1, -1, -1, hero.Id, Value: hungerStage));
            }

            record.HungerWarned = hungerStage;
            int fatigueStage = record.Fatigue >= 90 ? 2 : record.Fatigue >= WearyFatigue ? 1 : 0;
            if (fatigueStage > record.FatigueWarned)
            {
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.Weary, where, -1, -1, -1, hero.Id, Value: fatigueStage));
            }

            record.FatigueWarned = fatigueStage;

            bool exhausted = record.Fatigue >= CollapseFatigue;
            if (IsAfloat(hero))
            {
                if (exhausted || (hourNext == BedHour && record.Fatigue >= SleepyFatigue
                    && (hero.TravelTo < 0 || NeedsRoadCamp(record.Fatigue, Tick, hero.ArriveTick))))
                {
                    RestAfloat(hero, record);
                }
            }
            else if (exhausted)
            {
                BedDown(hero, record, NightHours, collapsed: true);
            }
            else if (hourNext == BedHour && record.Fatigue >= SleepyFatigue && !IsBusy(hero) && hero.TravelTo < 0)
            {
                BedDown(hero, record, NightHours, collapsed: false);
            }
            else if (hourNext == BedHour && hero.TravelTo >= 0 && NeedsRoadCamp(record.Fatigue, Tick, hero.ArriveTick))
            {
                // A night still on the road: make camp rather than ride until they drop.
                if (!RideThroughBedtime(hero))
                    MakeCamp(hero, record);
            }
        }
    }

    private static bool NeedsRoadCamp(int fatigue, long tick, long arrival) =>
        fatigue >= SleepyFatigue && arrival > tick + NightHours * TicksPerHour / 2;

    /// <summary>Puts the hero to sleep: in their paid room or home when they have one here, in a room they pay for now, or rough.</summary>
    private void BedDown(Character hero, DailyRecord record, int hours, bool collapsed)
    {
        int where = LocationOf(hero);
        bool lodged = HasPaidBed(record, where, Day);
        if (!lodged && !collapsed && HasTown(where) && hero.Silver >= InnPrice(where))
        {
            hero.Silver -= InnPrice(where);
            record.LodgedRegion = where;
            record.LodgedUntilDay = Day;
            lodged = true;
        }

        if (lodged)
        {
            // Every night under a roof counts, paid tonight, paid ahead or at home.
            record.Nights++;
            if (record.Home == where)
            {
                // One's own bed eases the mind a little: the reason to own a house beyond the free night.
                AddStress(hero, -HomeComfort);
                FamilyEvening(hero, where);
            }
        }

        BeginDailySleep(hero, record, hours, rough: !lodged);
        if (!lodged)
        {
            record.RoughNights++;
            if (Random.NextInt(100) < RoughRobberyOdds && hero.Silver > 0)
            {
                int taken = Math.Min(hero.Silver, 5 + Random.NextInt(10));
                hero.Silver -= taken;
                AddStress(hero, 2);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.Robbed, where, -1, -1, -1, hero.Id, Amount: taken));
            }
        }

        _events.Add(new CampaignEvent(Tick, collapsed ? CampaignEventKind.Collapsed : CampaignEventKind.Slept, where, -1, -1, -1, hero.Id, Value: lodged ? 1 : 0, Amount: hours));
    }

    private void RestAfloat(Character hero, DailyRecord record)
    {
        record.RoughSleep = false;
        record.SleepUntil = Tick + 1 + NightHours * TicksPerHour;
        record.Nights++;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.RestedAfloat, LocationOf(hero), -1, -1, -1, hero.Id));
    }

    private void WakeAshore(Character person, int shore, int restingUntil)
    {
        DailyRecord record = DailyOf(person.Id)!;
        record.SleepUntil = -1;
        // Older voyages shared the land camp's busy timer. Clear only the matching sleep timer.
        if (LifeOf(person.Id) is { } life && life.BusyUntil == restingUntil)
        {
            life.BusyUntil = Tick;
        }
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.WokeUp, shore, -1, -1, -1, person.Id, Value: record.Fatigue));
    }

    /// <summary>
    /// A night under the sky on the road: the hero sleeps the night hours rough, but a camp with food in the bag is a fair
    /// night (a full rest, nobody goes through their things), while an empty one is a cold ditch like any rough sleep.
    /// </summary>
    private void MakeCamp(Character hero, DailyRecord record, int? wake = null)
    {
        bool fair = record.Rations > 0;
        record.RoughSleep = !fair;
        record.SleepUntil = wake ?? Tick + 1 + NightHours * TicksPerHour;
        LifeOrNew(hero).BusyUntil = Math.Max(LifeOrNew(hero).BusyUntil, record.SleepUntil);
        if (fair)
        {
            record.Nights++;
        }
        else
        {
            record.RoughNights++;
        }

        // The night draws the company together: a little regard each way for every companion at the fire. With nobody to
        // keep watch, a hungry camp is also where a purse goes missing.
        int fellows = 0;
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.IsAlive && person.Post == CharacterPost.Companion && person.Follows == hero.Id)
            {
                hero.ChangeRelation(person.Id, CampfireWarmth);
                person.ChangeRelation(hero.Id, CampfireWarmth);
                fellows++;
            }
        }

        if (!fair && fellows == 0 && hero.Silver > 0 && Random.NextInt(100) < RoughRobberyOdds)
        {
            int taken = Math.Min(hero.Silver, 5 + Random.NextInt(10));
            hero.Silver -= taken;
            AddStress(hero, 2);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.Robbed, LocationOf(hero), -1, -1, -1, hero.Id, Amount: taken));
        }

        _events.Add(new CampaignEvent(Tick, wake.HasValue ? CampaignEventKind.ShortRoadCamp : CampaignEventKind.Camped,
            LocationOf(hero), -1, -1, -1, hero.Id, Value: fair ? 1 : 0, Amount: fellows));
    }

    /// <summary>
    /// How much of their fighting strength a played hero brings to the field, in a hundred: the full hundred when fed and
    /// rested, <see cref="ConditionPenalty"/> less for hunger past <see cref="HungryHunger"/> and again for fatigue past
    /// <see cref="WearyFatigue"/>, each doubled at the limit. The needs freeze while the hero rides with an army, so what
    /// counts is the state they rode out in: eat and sleep before a battle.
    /// </summary>
    public int ConditionPercent(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        if (!IsHero(person.Id) || DailyOf(person.Id) is not { } record)
        {
            return 100;
        }

        int penalty = 0;
        if (record.Hunger >= MaxNeed)
        {
            penalty += ConditionPenalty * 2;
        }
        else if (record.Hunger >= HungryHunger)
        {
            penalty += ConditionPenalty;
        }

        if (record.Fatigue >= CollapseFatigue)
        {
            penalty += ConditionPenalty * 2;
        }
        else if (record.Fatigue >= WearyFatigue)
        {
            penalty += ConditionPenalty;
        }

        return 100 - penalty;
    }

    /// <summary>Count the family currently available for an evening at home, writing a few names in stable order.</summary>
    public int FamilyAtHome(Character hero, Span<int> guests)
    {
        int home = HomeOf(hero);
        if (home < 0)
        {
            return 0;
        }

        int count = 0;
        foreach (Character person in _people)
        {
            if (!CanSpendEveningAtHome(hero, person, home))
            {
                continue;
            }

            if (count < guests.Length)
            {
                guests[count] = person.Id;
            }
            count++;
        }

        return count;
    }

    private bool CanSpendEveningAtHome(Character hero, Character person, int home)
    {
        if (person.Id == hero.Id || !person.IsAlive || person.Army >= 0 || person.TravelTo >= 0
            || person.Post == CharacterPost.Prisoner
            || (person.Id != hero.Spouse && person.Father != hero.Id && person.Mother != hero.Id))
        {
            return false;
        }

        return LocationOf(person) == home
            && (person.Follows < 0 || CharacterById(person.Follows) is not { TravelTo: >= 0 });
    }

    /// <summary>An evening at home brings the family a little closer and eases the hero's stress.</summary>
    private void FamilyEvening(Character hero, int home)
    {
        int present = 0;
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (CanSpendEveningAtHome(hero, person, home))
            {
                hero.ChangeRelation(person.Id, CampfireWarmth);
                person.ChangeRelation(hero.Id, CampfireWarmth);
                present++;
            }
        }

        if (present > 0)
        {
            AddStress(hero, -FamilyComfort);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.FamilyEvening, home, -1, -1, -1, hero.Id, Amount: present));
        }
    }

    /// <summary>The hero's spouse, when they are a drifter or courtier with no company of their own, moves into the new house.</summary>
    private void SettleHousehold(Character hero, int home)
    {
        if (hero.Spouse < 0 || CharacterById(hero.Spouse) is not { IsAlive: true } spouse || IsHero(spouse.Id) || spouse.Army >= 0 || spouse.TravelTo >= 0
            || spouse.Post is not (CharacterPost.Drifter or CharacterPost.Courtier) || LocationOf(spouse) == home)
        {
            return;
        }

        spouse.Region = home;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.FamilyMovedIn, home, -1, -1, -1, hero.Id, spouse.Id));
    }

    private (int Bought, int Given, SagaRoadMeal? Meal) RationsToPack(Character hero, DailyRecord? record, int ticksOnTheRoad)
    {
        if (record is null || !FeelsNeeds(hero) || !HasTown(hero.Region))
        {
            return default;
        }

        SagaRoadMeal? offered = null;
        if (record.Rations == 0 && RoadMealAt(hero.Region) is { } meal
            && (!meal.OnlyWithoutSilver || hero.Silver < MealPrice)
            && HasRoadMealGrain(hero.Region, meal) && !WarIn(hero.Region))
        {
            offered = meal;
        }

        // Pack one ration for every interval and one to spare, as far as the purse and bag allow.
        int given = offered is null ? 0 : 1;
        int hours = (ticksOnTheRoad + TicksPerHour - 1) / TicksPerHour;
        int wanted = hours / HoursPerRation + 1;
        int bought = Math.Max(0, Math.Min(Math.Min(wanted, MaxRations) - record.Rations - given, hero.Silver / MealPrice));
        return (bought, given, offered);
    }

    private void PackRations(Character hero, int ticksOnTheRoad)
    {
        DailyRecord? record = DailyOf(hero.Id);
        (int bought, int given, SagaRoadMeal? meal) = RationsToPack(hero, record, ticksOnTheRoad);
        if (bought + given == 0)
        {
            return;
        }

        hero.Silver -= bought * MealPrice;
        record!.Rations += bought + given;
        if (meal is not null)
        {
            _regions[hero.Region].Food -= meal.Grain;
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.RoadMealGiven, hero.Region, -1, -1, -1, hero.Id,
                Value: hero.TravelTo, RoadMealSource: meal.Place));
        }

        if (bought > 0)
        {
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.Packed, hero.Region, -1, -1, -1, hero.Id, Value: hero.TravelTo, Amount: bought));
        }
    }

    /// <summary>Once a day the needs take their toll: a weary or hungry hero frets, a starving one loses face.</summary>
    private void DailyNeeds()
    {
        foreach (KeyValuePair<int, DailyRecord> pair in _daily)
        {
            Character? hero = CharacterById(pair.Key);
            DailyRecord record = pair.Value;
            if (hero is null || !hero.IsAlive || !FeelsNeeds(hero))
            {
                continue;
            }

            if (record.Fatigue >= WearyFatigue)
            {
                AddStress(hero, record.Fatigue >= 90 ? 4 : 2);
            }

            if (record.Hunger >= HungryHunger)
            {
                AddStress(hero, record.Hunger >= MaxNeed ? 4 : 2);
            }

            if (record.Hunger >= MaxNeed)
            {
                record.StarvingDays++;
                if (record.StarvingDays >= 2 && hero.Fame > 0)
                {
                    hero.Fame--;
                }
            }
            else
            {
                record.StarvingDays = 0;
            }
        }
    }

    // ---------------------------------------------------------------- commands

    /// <summary>Why the hero cannot do a thing of the daily life now: "self", "state", "army", "jailed", "travel", "busy", "asleep", "place", or null.</summary>
    public string? DailyObstacle(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        if (!person.IsAlive)
        {
            return "self";
        }

        if (person.Post is CharacterPost.Child or CharacterPost.Prisoner || person.HeldBy >= 0 || !IsAdultOrHero(person))
        {
            return "state";
        }

        if (person.Army >= 0)
        {
            return "army";
        }

        if (IsJailed(person))
        {
            return "jailed";
        }

        if (person.TravelTo >= 0)
        {
            return "travel";
        }

        if (IsAsleep(person))
        {
            return "asleep";
        }

        if (IsBusy(person))
        {
            return "busy";
        }

        return HasTown(LocationOf(person)) ? null : "place";
    }

    /// <summary>
    /// Why the hero cannot drill their band now: "band" without a band of their own to captain, "march" while it
    /// moves, is at sea or stands in a battle, "weary" when too tired, "drilled" when it already drilled today.
    /// </summary>
    public string? DrillObstacle(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        if (!person.IsAlive)
        {
            return "self";
        }

        if (person.Post is CharacterPost.Child or CharacterPost.Prisoner || person.HeldBy >= 0)
        {
            return "state";
        }

        Army? band = person.Army >= 0 ? ArmyById(person.Army) : null;
        if (band is null || !band.IsAlive || band.General != person.Id)
        {
            return "band";
        }

        if (band.State != ArmyState.Idle || band.AtSea)
        {
            return "march";
        }

        DailyRecord? record = DailyOf(person.Id);
        if (record is not null && record.Fatigue >= WearyFatigue)
        {
            return "weary";
        }

        return record is not null && record.DrilledDay == Day ? "drilled" : null;
    }

    private void Drill(DrillCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || !IsHero(hero.Id) || DrillObstacle(hero) is not null)
        {
            return;
        }

        Army band = ArmyById(hero.Army)!;
        int seasoned = 0;
        for (int s = 0; s < band.Squads.Count; s++)
        {
            ArmySquad squad = band.Squads[s];
            int green = squad.Count - squad.Veterans;
            if (green <= 0)
            {
                continue;
            }

            int gained = Math.Max(1, green * DrillPercent / 100);
            band.Squads[s] = squad with { Veterans = squad.Veterans + gained };
            seasoned += gained;
        }

        DailyRecord record = Daily(hero);
        record.DrilledDay = Day;
        record.Fatigue = Math.Min(MaxNeed, record.Fatigue + DrillFatigue);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.Drilled, band.Node, band.Id, -1, band.Faction, hero.Id, Amount: seasoned));
    }

    public string? LodgeObstacle(Character person, int nights)
    {
        if (DailyObstacle(person) is { } why)
        {
            return why;
        }

        if (nights < 1 || nights > 30)
        {
            return "nights";
        }

        return person.Silver >= InnPrice(LocationOf(person)) * nights ? null : "silver";
    }

    private static bool HasPaidBed(DailyRecord record, int region, int day) =>
        record.Home == region || (record.LodgedRegion == region && record.LodgedUntilDay >= day);

    public string? DineObstacle(Character person) =>
        DailyObstacle(person) ?? (person.Silver >= DinnerPrice ? null : "silver");

    /// <summary>Why the hero cannot buy a house here: the daily obstacles, "home" when this is their home already, "silver" when they cannot pay.</summary>
    public string? HomeObstacle(Character person)
    {
        if (DailyObstacle(person) is { } why)
        {
            return why;
        }

        int where = LocationOf(person);
        if (HomeOf(person) == where)
        {
            return "home";
        }

        return person.Silver >= HomePrice(where) ? null : "silver";
    }

    /// <summary>Why the hero cannot buy road food here: the daily obstacles, "full" when the bag holds all it can, "silver" when they cannot pay for one meal.</summary>
    public string? PackObstacle(Character person)
    {
        if (DailyObstacle(person) is { } why)
        {
            return why;
        }

        if ((DailyOf(person.Id)?.Rations ?? 0) >= MaxRations)
        {
            return "full";
        }

        return person.Silver >= MealPrice ? null : "silver";
    }

    private void BeginDailySleep(Character hero, DailyRecord record, int hours, bool rough)
    {
        record.RoughSleep = rough;
        record.SleepUntil = Tick + 1 + hours * TicksPerHour;
        LifeRecord life = LifeOrNew(hero);
        life.BusyUntil = Math.Max(life.BusyUntil, record.SleepUntil);
    }

    private void Sleep(SleepCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || !IsHero(hero.Id) || DailyObstacle(hero) is not null || command.Hours < 1 || command.Hours > 16)
        {
            return;
        }

        BedDown(hero, Daily(hero), command.Hours, collapsed: false);
    }

    private void Lodge(LodgeCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || !IsHero(hero.Id) || LodgeObstacle(hero, command.Nights) is not null)
        {
            return;
        }

        int where = LocationOf(hero);
        DailyRecord record = Daily(hero);
        hero.Silver -= InnPrice(where) * command.Nights;
        int from = record.LodgedRegion == where && record.LodgedUntilDay >= Day ? record.LodgedUntilDay : Day - 1;
        record.LodgedRegion = where;
        record.LodgedUntilDay = from + command.Nights;
        record.Nights += command.Nights;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.Lodged, where, -1, -1, -1, hero.Id, Amount: command.Nights));
    }

    private void Dine(DineCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || !IsHero(hero.Id) || DineObstacle(hero) is not null)
        {
            return;
        }

        if (command.Table is { } table && !JoinTable(hero, table)) return;

        DailyRecord record = Daily(hero);
        hero.Silver -= DinnerPrice;
        record.Hunger = 0;
        record.Fatigue = Math.Max(0, record.Fatigue - 5);
        AddStress(hero, -2);
        record.Meals++;
        LifeOrNew(hero).BusyUntil = Math.Max(LifeOrNew(hero).BusyUntil, Tick + TicksPerHour);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.Dined, LocationOf(hero), -1, -1, -1, hero.Id, Amount: DinnerPrice));
    }

    private void Pack(PackCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || !IsHero(hero.Id) || PackObstacle(hero) is not null || command.Meals < 1)
        {
            return;
        }

        if (command.Sack is { } sack && (command.Meals != 1 || !OpenMarketSack(hero, sack)))
        {
            return;
        }

        DailyRecord record = Daily(hero);
        int bought = Math.Min(Math.Min(command.Meals, MaxRations - record.Rations), hero.Silver / MealPrice);
        hero.Silver -= bought * MealPrice;
        record.Rations += bought;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.Packed, hero.Region, -1, -1, -1, hero.Id, Value: -1, Amount: bought));
    }

    private void BuyHome(BuyHomeCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || !IsHero(hero.Id) || HomeObstacle(hero) is not null)
        {
            return;
        }

        int where = LocationOf(hero);
        int price = HomePrice(where);
        hero.Silver -= price;
        Daily(hero).Home = where;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.HomeBought, where, -1, -1, -1, hero.Id, Amount: price));
        SettleHousehold(hero, where);
    }

    // ---------------------------------------------------------------- hash and save

    private void WriteDailyHash(StateHasher hasher)
    {
        hasher.Add(_createdHero);
        hasher.Add(_daily.Count);
        foreach (KeyValuePair<int, DailyRecord> pair in _daily)
        {
            DailyRecord r = pair.Value;
            hasher.Add(r.Person);
            hasher.Add(r.Hunger);
            hasher.Add(r.Fatigue);
            hasher.Add(r.SleepUntil);
            hasher.Add(r.RoughSleep ? 1 : 0);
            hasher.Add(r.LodgedRegion);
            hasher.Add(r.LodgedUntilDay);
            hasher.Add(r.Home);
            hasher.Add(r.Meals);
            hasher.Add(r.Nights);
            hasher.Add(r.RoughNights);
            hasher.Add(r.StarvingDays);
            hasher.Add(r.HungerWarned);
            hasher.Add(r.FatigueWarned);
            hasher.Add(r.Rations);
            hasher.Add(r.Heir);
            hasher.Add(r.DrilledDay);
            hasher.Add(r.TaughtDay);
            hasher.Add(r.Disciples.Count);
            for (int d = 0; d < r.Disciples.Count; d++)
            {
                hasher.Add(r.Disciples[d]);
            }
        }
    }

    private void SaveDaily(SimWriter writer)
    {
        writer.WriteInt32(_createdHero);
        writer.WriteInt32(_daily.Count);
        foreach (KeyValuePair<int, DailyRecord> pair in _daily)
        {
            DailyRecord r = pair.Value;
            writer.WriteInt32(r.Person);
            writer.WriteInt32(r.Hunger);
            writer.WriteInt32(r.Fatigue);
            writer.WriteInt32(r.SleepUntil);
            writer.WriteInt32(r.RoughSleep ? 1 : 0);
            writer.WriteInt32(r.LodgedRegion);
            writer.WriteInt32(r.LodgedUntilDay);
            writer.WriteInt32(r.Home);
            writer.WriteInt32(r.Meals);
            writer.WriteInt32(r.Nights);
            writer.WriteInt32(r.RoughNights);
            writer.WriteInt32(r.StarvingDays);
            writer.WriteInt32(r.HungerWarned);
            writer.WriteInt32(r.FatigueWarned);
            writer.WriteInt32(r.Rations);
            writer.WriteInt32(r.Heir);
            writer.WriteInt32(r.DrilledDay);
            writer.WriteInt32(r.TaughtDay);
            writer.WriteInt32(r.Disciples.Count);
            for (int d = 0; d < r.Disciples.Count; d++)
            {
                writer.WriteInt32(r.Disciples[d]);
            }
        }
    }

    private void LoadDaily(SimReader reader)
    {
        _createdHero = reader.ReadInt32();
        _daily.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            var r = new DailyRecord(reader.ReadInt32())
            {
                Hunger = reader.ReadInt32(),
                Fatigue = reader.ReadInt32(),
                SleepUntil = reader.ReadInt32(),
                RoughSleep = reader.ReadInt32() != 0,
                LodgedRegion = reader.ReadInt32(),
                LodgedUntilDay = reader.ReadInt32(),
                Home = reader.ReadInt32(),
                Meals = reader.ReadInt32(),
                Nights = reader.ReadInt32(),
                RoughNights = reader.ReadInt32(),
                StarvingDays = reader.ReadInt32(),
                HungerWarned = reader.ReadInt32(),
                FatigueWarned = reader.ReadInt32(),
                Rations = reader.ReadInt32(),
                Heir = reader.ReadInt32(),
                DrilledDay = reader.ReadInt32(),
                TaughtDay = reader.ReadInt32(),
            };
            int disciples = reader.ReadInt32();
            for (int d = 0; d < disciples; d++)
            {
                r.Disciples.Add(reader.ReadInt32());
            }

            _daily.Add(r.Person, r);
        }
    }
}

/// <summary>What the days do to one played hero: how hungry and tired they are, where they sleep and what they have paid for.</summary>
public sealed class DailyRecord
{
    public DailyRecord(int person)
    {
        Person = person;
    }

    public int Person { get; }

    /// <summary>0 (fed) .. 100 (starving).</summary>
    public int Hunger { get; set; }

    /// <summary>0 (fresh) .. 100 (dropping).</summary>
    public int Fatigue { get; set; }

    /// <summary>Tick the hero wakes at, or -1 while awake.</summary>
    public int SleepUntil { get; set; } = -1;

    /// <summary>Whether the current sleep is under the sky.</summary>
    public bool RoughSleep { get; set; }

    /// <summary>Region of the inn room paid for, or -1.</summary>
    public int LodgedRegion { get; set; } = -1;

    /// <summary>Last campaign day the room is paid through.</summary>
    public int LodgedUntilDay { get; set; } = -1;

    /// <summary>Region of a home of the hero's own, or -1.</summary>
    public int Home { get; set; } = -1;

    public int Meals { get; set; }

    public int Nights { get; set; }

    public int RoughNights { get; set; }

    public int StarvingDays { get; set; }

    /// <summary>The hunger stage last announced (0 fed, 1 hungry, 2 starving), so each line is called out once.</summary>
    public int HungerWarned { get; set; }

    /// <summary>The fatigue stage last announced (0 fresh, 1 weary, 2 near collapse).</summary>
    public int FatigueWarned { get; set; }

    /// <summary>Meals of road food in the saddlebag, eaten on the way between towns.</summary>
    public int Rations { get; set; }

    /// <summary>The person the hero named to take up their story, or -1 to let the custom decide.</summary>
    public int Heir { get; set; } = -1;

    /// <summary>The last day the hero drilled their band (-1 never): one drill a day.</summary>
    public int DrilledDay { get; set; } = -1;

    /// <summary>The people the hero took as disciples, in the order they were taken; the first grown one inherits after children and spouse.</summary>
    public List<int> Disciples { get; } = new();

    /// <summary>The last day the hero taught their disciples (-1 never): one lesson a day.</summary>
    public int TaughtDay { get; set; } = -1;
}
