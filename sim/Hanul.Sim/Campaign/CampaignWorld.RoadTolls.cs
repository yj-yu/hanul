using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Who profits from the roads and who keeps them safe. A court that holds an end of a highway or a road may set a toll
/// gate on it (관문, 통행세): every traveller pays as they pass and the silver goes to its treasury, but a dear gate thins the
/// traffic (and with it the wear that keeps a highway a highway), and its guards keep bandits from camping there. A
/// court may also put up a reward (현상금) for a bandit camp on its roads, and the folk of the world take it up: drifters
/// and captains of bands standing at either end ride out against the camp, and whoever breaks it takes its hoard and
/// the reward. Unspent rewards go back to the court when the camp breaks up some other way.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Highest toll a gate may ask.</summary>
    public const int MaxToll = 3;

    /// <summary>Least reward worth posting.</summary>
    public const int MinReward = 5;

    /// <summary>Valour a person needs before they ride out against a camp for its reward.</summary>
    public const int BountyHunterValour = 55;

    /// <summary>One in this many days someone takes up the reward of a camp, when anyone fit stands at its ends.</summary>
    public const int BountyHuntOdds = 6;

    /// <summary>The ways out of a region, by index (-1 where a link is no way).</summary>
    public IReadOnlyList<int> WaysOf(int region) => region >= 0 && region < _wayOf.Length ? _wayOf[region] : Array.Empty<int>();

    /// <summary>Whether the way is a road worth gating: a highway, or a road between two towns.</summary>
    public bool Gateable(Way way)
    {
        ArgumentNullException.ThrowIfNull(way);
        return way.Paved || IsRoad(way.A, way.B);
    }

    /// <summary>Silver a traveller of the kind pays at the way's gate (a caravan pays double).</summary>
    public static int TollFee(Way way, bool caravan = false)
    {
        ArgumentNullException.ThrowIfNull(way);
        return way.Toll * (caravan ? 4 : 2);
    }

    /// <summary>Whether a toll gate can currently charge travellers and cargo.</summary>
    public bool HasActiveToll(Way way)
    {
        ArgumentNullException.ThrowIfNull(way);
        return way.Toll > 0 && ValidFaction(way.TollBy) && Gateable(way)
            && (_regions[way.A].Owner == way.TollBy || _regions[way.B].Owner == way.TollBy);
    }

    /// <summary>Silver due for the directed leg, using the hero's current departure if no direction or time is supplied.</summary>
    public int HeroToll(Character hero, int wayIndex, int destination = -1, int? departureTick = null)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (wayIndex < 0 || wayIndex >= _ways.Count)
        {
            return 0;
        }

        Way way = _ways[wayIndex];
        if (!HasActiveToll(way) || hero.Faction == way.TollBy)
        {
            return 0;
        }

        if (destination < 0)
        {
            destination = hero.Region == way.A ? way.B : hero.Region == way.B ? way.A : -1;
        }

        return (destination == way.A || destination == way.B)
            && HasDestinationTollWrit(hero, way.TollBy, destination, (departureTick ?? Tick) / TicksPerDay) ? 0 : way.Toll * 3;
    }

    private bool HasDestinationTollWrit(Character hero, int issuer, int destination, int day)
    {
        return _regions[destination].Owner == issuer && (!ValidFaction(hero.Faction) || !AtWar(hero.Faction, issuer))
            && MissionOf(hero.Id) is { Kind: MissionKind.Courier } mission
            && mission.Faction == issuer && mission.Region == destination && day <= mission.DueDay
            && QuestOf(mission) is { DestinationTollWrit: true };
    }

    /// <summary>Why the court cannot set the toll: "faction", "way", "hold" (holds neither end), "road" (not a highway or road), "rate", "gate" (another court keeps the gate); null when it can.</summary>
    public string? TollObstacle(int faction, int wayIndex, int rate)
    {
        if (!ValidFaction(faction))
        {
            return "faction";
        }

        if (wayIndex < 0 || wayIndex >= _ways.Count)
        {
            return "way";
        }

        Way way = _ways[wayIndex];
        if (_regions[way.A].Owner != faction && _regions[way.B].Owner != faction)
        {
            return "hold";
        }

        if (!Gateable(way))
        {
            return "road";
        }

        if (rate is < 0 or > MaxToll)
        {
            return "rate";
        }

        return way.TollBy != faction && HasActiveToll(way) ? "gate" : null;
    }

    /// <summary>Why the court cannot put up the reward: "faction", "way", "hold", "camp" (no camp there), "silver" (too little, or more than the treasury holds); null when it can.</summary>
    public string? RewardObstacle(int faction, int wayIndex, int silver)
    {
        if (!ValidFaction(faction))
        {
            return "faction";
        }

        if (wayIndex < 0 || wayIndex >= _ways.Count)
        {
            return "way";
        }

        Way way = _ways[wayIndex];
        if (_regions[way.A].Owner != faction && _regions[way.B].Owner != faction)
        {
            return "hold";
        }

        if (way.Camp <= 0)
        {
            return "camp";
        }

        return silver < MinReward || silver > _factions[faction].Silver ? "silver" : null;
    }

    private bool SetToll(SetTollCommand command)
    {
        if (TollObstacle(command.PlayerId, command.Way, command.Rate) is not null)
        {
            return false;
        }

        Way way = _ways[command.Way];
        if (way.TollBy != command.PlayerId || command.Rate == 0)
        {
            way.CargoTollRemainder = 0;
        }

        way.Toll = command.Rate;
        way.TollBy = command.Rate > 0 ? command.PlayerId : -1;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.TollSet, way.A, -1, -1, command.PlayerId, Value: command.Way, Amount: command.Rate));
        return true;
    }

    private void PostReward(PostRewardCommand command)
    {
        if (RewardObstacle(command.PlayerId, command.Way, command.Silver) is not null)
        {
            return;
        }

        Way way = _ways[command.Way];
        _factions[command.PlayerId].Silver -= command.Silver;
        if (way.Reward > 0 && way.RewardBy >= 0 && way.RewardBy != command.PlayerId && ValidFaction(way.RewardBy))
        {
            // One purse at a time: the earlier court's reward goes home.
            _factions[way.RewardBy].Silver += way.Reward;
            way.Reward = 0;
        }

        way.Reward += command.Silver;
        way.RewardBy = command.PlayerId;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.RewardPosted, way.A, -1, -1, command.PlayerId, Value: command.Way, Amount: way.Reward));
    }

    /// <summary>A traveller arrives through the gate: the court takes its toll from their purse.</summary>
    private void PayToll(Way way, Passer passer, PasserDef def)
    {
        if (!HasActiveToll(way))
        {
            return;
        }

        int fee = Math.Min(passer.Silver, TollFee(way, def.Role == "caravan"));
        if (fee <= 0)
        {
            return;
        }

        passer.Silver -= fee;
        _factions[way.TollBy].Silver += fee;
        way.TollTaken += fee;
    }

    private int PayableHeroToll(Character hero, int way, int destination, int silver) =>
        Math.Clamp(silver, 0, HeroToll(hero, way, destination));

    /// <summary>The hero passes the gate as they set out.</summary>
    private void HeroPaysToll(Character hero)
    {
        int w = WayOfTraveller(hero);
        int fee = PayableHeroToll(hero, w, hero.TravelTo, hero.Silver);
        if (fee <= 0)
        {
            return;
        }

        Way way = _ways[w];
        hero.Silver -= fee;
        _factions[way.TollBy].Silver += fee;
        way.TollTaken += fee;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.TollPaid, hero.Region, -1, -1, way.TollBy, hero.Id, Value: w, Amount: fee));
    }

    /// <summary>At the day's end, for a way: a gate whose court lost both ends (or whose road went wild) is gone, and someone may ride out for the reward on its camp.</summary>
    private void TollsAndRewards(int index, Way way)
    {
        if (way.TollBy >= 0 && !HasActiveToll(way))
        {
            way.Toll = 0;
            way.TollBy = -1;
            way.CargoTollRemainder = 0;
        }

        if (way.Camp <= 0)
        {
            if (way.Reward > 0)
                PostBanditClearance(index, hunter: -1);
            ReturnReward(way);
            return;
        }

        if (way.Reward <= 0 || _roadRandom.NextInt(BountyHuntOdds) != 0)
        {
            return;
        }

        Character? hunter = BountyHunter(way);
        if (hunter is null)
        {
            return;
        }

        int odds = Math.Clamp(50 + hunter.Get(Ability.Valour) - 50 - (way.Camp * 4) + (hunter.Post == CharacterPost.Captain ? 20 : 0), 5, 90);
        if (_roadRandom.NextInt(100) < odds)
        {
            int prize = way.Loot + way.Reward;
            hunter.Silver += prize;
            hunter.Fame += 3;
            PostBanditClearance(index, hunter.Id);
            way.Camp = 0;
            way.Loot = 0;
            way.Reward = 0;
            way.RewardBy = -1;
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.BanditsHunted, hunter.Region, -1, -1, -1, hunter.Id, Value: index, Amount: prize));
            return;
        }

        way.Camp = Math.Min(MaxCamp, way.Camp + 1);
        AddStress(hunter, 10);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.BanditsRepelled, hunter.Region, -1, -1, -1, hunter.Id, Value: index));
    }

    /// <summary>The boldest person standing at either end of the way who would ride out for a reward: a drifter or a band's captain, grown, not the player's hero, valour enough.</summary>
    private Character? BountyHunter(Way way)
    {
        Character? best = null;
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (!person.IsAlive || IsHero(person.Id) || person.TravelTo >= 0 || (person.Region != way.A && person.Region != way.B)
                || person.Post is not (CharacterPost.Drifter or CharacterPost.Captain) || !person.IsAdultAt(Day, DaysPerYear)
                || person.Get(Ability.Valour) < BountyHunterValour)
            {
                continue;
            }

            if (best is null || person.Get(Ability.Valour) > best.Get(Ability.Valour))
            {
                best = person;
            }
        }

        return best;
    }

    private void ReturnReward(Way way)
    {
        if (way.Reward > 0 && ValidFaction(way.RewardBy))
        {
            _factions[way.RewardBy].Silver += way.Reward;
        }

        way.Reward = 0;
        way.RewardBy = -1;
    }
}
