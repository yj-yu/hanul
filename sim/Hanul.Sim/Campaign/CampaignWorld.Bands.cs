using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Life outside the courts: outlaw bands that gather in unguarded land and live off it, captains who raise free bands
/// for silver and hire them out to courts at war, the purses people carry, and the heroes players live through. A hero
/// commands the army they lead whatever flag it marches under, and the courts' AI leaves those armies to them.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Player ids from here up belong to heroes: the player of character N issues commands as HeroPlayerBase + N.</summary>
    public const int HeroPlayerBase = 1000;

    /// <summary>Silver an outlaw band takes from the holder's treasury for every hour it raids.</summary>
    public const int OutlawSilverPerHour = 1;

    /// <summary>One outlaw band at most per this many regions.</summary>
    public const int RegionsPerOutlawBand = 4;

    /// <summary>A captain pays this much a day for every ten men, rounded up.</summary>
    public const int WagePerTenMen = 1;

    /// <summary>Silver a day of food costs a band at market.</summary>
    public const int FoodPrice = 1;

    /// <summary>Days a contract runs.</summary>
    public const int ContractDays = 30;

    /// <summary>Men a band needs before a court takes it under contract.</summary>
    public const int MinContractStrength = 10;

    /// <summary>A captain pays a unit's raising cost divided by this per man.</summary>
    public const int RecruitPriceDivisor = 5;

    /// <summary>Silver the land's holder pays for a scattered outlaw band, plus half a silver a head.</summary>
    public const int OutlawBountyBase = 20;

    /// <summary>Unpaid men desert at one in this many a day, at least one.</summary>
    public const int DesertionDivisor = 10;

    /// <summary>Silver a winning general pockets after a battle, over and above any item taken.</summary>
    public const int VictorySpoils = 12;

    /// <summary>Silver a drifter earns a day by their sword or their letters.</summary>
    public const int DrifterWage = 1;

    private static readonly Fix64 UnpaidMorale = Fix64.FromInt(10);
    private static readonly Fix64 OutlawMorale = Fix64.FromInt(60);
    private static readonly Fix64 BandStartingFood = Fix64.FromInt(3);

    private readonly List<int> _heroes = new();

    /// <summary>Characters played by people, in ascending id order.</summary>
    public IReadOnlyList<int> Heroes => _heroes;

    public bool IsHero(int characterId) => characterId >= 0 && _heroes.BinarySearch(characterId) >= 0;

    /// <summary>The player id the player of a character issues commands with.</summary>
    public static int HeroPlayerId(int characterId) => HeroPlayerBase + characterId;

    /// <summary>The hero a player id stands for, or -1 for a faction's or the host's id.</summary>
    public static int HeroOf(int playerId) => playerId >= HeroPlayerBase ? playerId - HeroPlayerBase : -1;

    /// <summary>
    /// The faction whose cause an army fights: its own, or its employer's for a band under contract; -1 for a band on
    /// its own and for outlaws.
    /// </summary>
    public int SideOf(Army army)
    {
        ArgumentNullException.ThrowIfNull(army);
        if (army.Outlaw)
        {
            return -1;
        }

        return army.Faction >= 0 ? army.Faction : army.Employer;
    }

    /// <summary>Whether two armies fight on meeting: outlaws fight everyone but each other, the rest fight when their sides are at war.</summary>
    public bool Hostile(Army a, Army b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        if (a.Outlaw || b.Outlaw)
        {
            return a.Outlaw != b.Outlaw;
        }

        int sideA = SideOf(a);
        int sideB = SideOf(b);
        return sideA >= 0 && sideB >= 0 && sideA != sideB && AtWar(sideA, sideB);
    }

    /// <summary>Whether an army would fight a faction's men.</summary>
    public bool HostileTo(Army army, int faction)
    {
        ArgumentNullException.ThrowIfNull(army);
        if (army.Outlaw)
        {
            return true;
        }

        int side = SideOf(army);
        return side >= 0 && ValidFaction(faction) && side != faction && AtWar(side, faction);
    }

    /// <summary>
    /// Whether an army may raid or take land held by <paramref name="owner"/>: outlaws prey on anything, nobody defends
    /// unclaimed land, and courts with the bands they hire take only an enemy's.
    /// </summary>
    internal bool HostileToLand(Army army, int owner)
    {
        if (army.Outlaw || owner < 0)
        {
            return true;
        }

        int side = SideOf(army);
        return side >= 0 && side != owner && AtWar(side, owner);
    }

    /// <summary>An army of a court resting in that court's own land, where it is fed and reinforced.</summary>
    private bool AtHome(Army army) => army.Node >= 0 && army.Faction >= 0 && _regions[army.Node].Owner == army.Faction;

    /// <summary>At home, or a free band resting in land whose holder does not fight it; morale mends here.</summary>
    private bool Resting(Army army)
    {
        if (army.Node < 0)
        {
            return false;
        }

        int owner = _regions[army.Node].Owner;
        return owner >= 0 && (army.Faction == owner || (army.Free && !army.Outlaw && !HostileToLand(army, owner)));
    }

    private bool ArmyStandsAt(int region)
    {
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (army.IsAlive && army.Node == region && !army.Militia)
            {
                return true;
            }
        }

        return false;
    }

    // ---------------------------------------------------------------- prices and obstacles

    /// <summary>Silver a captain pays per man of a unit: a fifth of its raising cost, at least one.</summary>
    public static int RecruitPrice(UnitType unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        return Math.Max(1, unit.Stats.Cost / RecruitPriceDivisor);
    }

    /// <summary>What a band's men cost their captain a day.</summary>
    public static int WagesOf(Army band)
    {
        ArgumentNullException.ThrowIfNull(band);
        return (band.Strength + 9) / 10 * WagePerTenMen;
    }

    /// <summary>Silver a day a court pays a band of this size.</summary>
    public static int ContractPay(Army band)
    {
        ArgumentNullException.ThrowIfNull(band);
        return 5 + band.Strength / 4;
    }

    /// <summary>The units a region's people will join: those of the land's culture.</summary>
    public IReadOnlyList<UnitType> RecruitsOf(int region) => _content.UnitsOf(_regionData[region].Culture);

    /// <summary>Whether a faction has an enemy anywhere.</summary>
    public bool AtWarWithAnyone(int faction)
    {
        for (int g = 0; g < _factions.Length; g++)
        {
            if (g != faction && AtWar(faction, g))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Why a person cannot raise or grow a band here with <paramref name="count"/> men of <paramref name="unit"/>:
    /// "post" (not a drifter, nor a captain resting in a region), "unit" (not a unit of the land's culture), "hostile"
    /// (the land's holder is at war with the band), "recruits" (too few men waiting) or "silver"; null when it would go through.
    /// </summary>
    public string? RaiseObstacle(Character person, ContentId unit, int count)
    {
        ArgumentNullException.ThrowIfNull(person);
        if (!person.IsAlive || count <= 0)
        {
            return "post";
        }

        int region;
        Army? band = null;
        if (person.Post == CharacterPost.Drifter)
        {
            region = person.Region;
        }
        else if (person.Post == CharacterPost.Captain)
        {
            band = ArmyById(person.Army);
            if (band is null || !band.IsAlive || band.State != ArmyState.Idle || band.Node < 0)
            {
                return "post";
            }

            region = band.Node;
        }
        else
        {
            return "post";
        }

        if (region < 0)
        {
            return "post";
        }

        if (!_content.TryGetUnit(unit, out UnitType? type) || type is null || !RecruitsOf(region).Contains(type))
        {
            return "unit";
        }

        if (band is not null && HostileToLand(band, _regions[region].Owner))
        {
            return "hostile";
        }

        if (_regions[region].Recruits < count)
        {
            return "recruits";
        }

        return person.Silver < RecruitPrice(type) * count ? "silver" : null;
    }

    /// <summary>
    /// Why a court would not take a captain's band under contract now: "band" (no band resting in a region), "bound"
    /// (already under contract), "place" (not in the court's land nor beside its army), "peace" (the court fights nobody),
    /// "small" or "silver"; null when it would.
    /// </summary>
    public string? ContractObstacle(int faction, Character captain)
    {
        ArgumentNullException.ThrowIfNull(captain);
        if (!ValidFaction(faction) || !captain.IsAlive || captain.Post != CharacterPost.Captain)
        {
            return "band";
        }

        Army? band = ArmyById(captain.Army);
        if (band is null || !band.IsAlive || band.Node < 0 || band.State != ArmyState.Idle)
        {
            return "band";
        }

        if (band.Employer >= 0)
        {
            return "bound";
        }

        if (_regions[band.Node].Owner != faction && !FactionArmyAt(band.Node, faction))
        {
            return "place";
        }

        if (!AtWarWithAnyone(faction))
        {
            return "peace";
        }

        if (band.Strength < MinContractStrength)
        {
            return "small";
        }

        return _factions[faction].Silver < ContractPay(band) * 10 ? "silver" : null;
    }

    // ---------------------------------------------------------------- commands

    private void ClaimHero(ClaimHeroCommand command)
    {
        Character? person = CharacterById(command.CharacterId);
        if (person is null || !person.IsAlive || HeroOf(command.PlayerId) != person.Id || person.Post == CharacterPost.Child)
        {
            return;
        }

        int at = _heroes.BinarySearch(person.Id);
        if (at < 0)
        {
            _heroes.Insert(~at, person.Id);
        }
    }

    private void RaiseBand(RaiseBandCommand command)
    {
        Character? person = CharacterById(command.CharacterId);
        if (person is null || HeroOf(command.PlayerId) != person.Id || RaiseObstacle(person, command.Unit, command.Count) is not null)
        {
            return;
        }

        UnitType unit = _content.GetUnit(command.Unit);
        int count = command.Count;
        person.Silver -= RecruitPrice(unit) * count;
        if (person.Post == CharacterPost.Drifter)
        {
            int region = person.Region;
            _regions[region].Recruits -= count;
            var band = new Army(_nextArmyId++, -1, _regionData[region].Culture, new List<ArmySquad> { new(unit.Id, count) })
            {
                Node = region,
                EdgeFrom = region,
                Food = BandStartingFood,
                Morale = StartingMorale,
                General = person.Id,
            };
            _armies.Add(band);
            person.Post = CharacterPost.Captain;
            person.Army = band.Id;
            person.Region = -1;
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.BandRaised, region, band.Id, -1, -1, person.Id, Amount: count));
            Record(person, DeedKind.RaisedBand, region);
            return;
        }

        Army army = ArmyById(person.Army)!;
        _regions[army.Node].Recruits -= count;
        AddMen(army, unit.Id, count);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.BandGrew, army.Node, army.Id, -1, SideOf(army), person.Id, Amount: count));
    }

    /// <summary>Men of a unit join an army: the first block of that unit that is the army's own grows, or a new block forms.</summary>
    private static void AddMen(Army army, ContentId unit, int count)
    {
        for (int s = 0; s < army.Squads.Count; s++)
        {
            ArmySquad squad = army.Squads[s];
            if (squad.Unit == unit && !squad.Mercenary)
            {
                army.Squads[s] = squad with { Count = squad.Count + count, Full = Math.Max(squad.Full, squad.Count + count) };
                return;
            }
        }

        army.Squads.Add(new ArmySquad(unit, count));
    }

    private void Contract(ContractCommand command)
    {
        Character? captain = CharacterById(command.CharacterId);
        if (captain is null || HeroOf(command.PlayerId) != captain.Id || !captain.IsAlive || captain.Post != CharacterPost.Captain)
        {
            return;
        }

        Army? band = ArmyById(captain.Army);
        if (band is null || !band.IsAlive)
        {
            return;
        }

        if (command.Faction < 0)
        {
            if (band.Employer >= 0)
            {
                EndContract(band, captain, ContractEnd.Quit);
            }

            return;
        }

        if (ContractObstacle(command.Faction, captain) is not null)
        {
            return;
        }

        int f = command.Faction;
        band.Employer = f;
        band.ContractUntil = Day + ContractDays;
        if (RulerOf(f) is { } lord)
        {
            captain.ChangeRelation(lord.Id, 5);
            lord.ChangeRelation(captain.Id, 5);
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.ContractSigned, band.Node, band.Id, -1, f, captain.Id, Value: ContractDays, Amount: ContractPay(band)));
        Record(captain, DeedKind.TookContract, f);
    }

    private void EndContract(Army band, Character? captain, ContractEnd why)
    {
        int f = band.Employer;
        band.Employer = -1;
        band.ContractUntil = 0;
        if (band.Raiding && band.Node >= 0 && !HostileToLand(band, _regions[band.Node].Owner))
        {
            band.Raiding = false;
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.ContractEnded, RegionOf(band), band.Id, -1, f, captain?.Id ?? -1, Value: (int)why));
    }

    private void EnterService(EnterServiceCommand command)
    {
        Character? person = CharacterById(HeroOf(command.PlayerId));
        int f = command.Faction;
        if (person is null || !person.IsAlive || !ValidFaction(f) || person.Post is not (CharacterPost.Drifter or CharacterPost.Captain))
        {
            return;
        }

        int where = LocationOf(person);
        if (where < 0 || (_regions[where].Owner != f && !FactionArmyAt(where, f)))
        {
            return;
        }

        Character? ruler = RulerOf(f);
        if (ruler is null)
        {
            return;
        }

        Army? band = person.Post == CharacterPost.Captain ? ArmyById(person.Army) : null;
        if (band is not null && band.IsAlive)
        {
            if (band.State == ArmyState.InBattle)
            {
                return;
            }

            if (band.Employer >= 0)
            {
                EndContract(band, person, ContractEnd.Enlisted);
            }

            band.Faction = f;
            person.Post = CharacterPost.General;
        }
        else
        {
            person.Post = CharacterPost.Courtier;
            person.Region = where;
            person.Army = -1;
        }

        ResetService(person, FiefLoss.Left);
        person.Faction = f;
        person.Loyalty = 70;
        person.LastApproach = Day;
        person.ChangeRelation(ruler.Id, 10);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.EnteredService, where, band is not null && band.IsAlive ? band.Id : -1, -1, f, person.Id, ruler.Id));
        Record(person, DeedKind.SworeService, f);
    }

    private void LeaveService(LeaveServiceCommand command)
    {
        Character? person = CharacterById(HeroOf(command.PlayerId));
        if (person is null || !person.IsAlive || person.Faction < 0 || person.Post is not (CharacterPost.Courtier or CharacterPost.General or CharacterPost.Governor))
        {
            return;
        }

        Army? army = person.Army >= 0 ? ArmyById(person.Army) : null;
        if (army is not null && army.IsAlive && army.State == ArmyState.InBattle)
        {
            return;
        }

        Leave(person, Day);
    }

    // ---------------------------------------------------------------- the daily step

    /// <summary>
    /// Once a day: courts pay their hired bands, captains pay wages and buy food, unpaid men desert, a band without its
    /// captain goes home, outlaws forage, raid, move on, and new bands gather where no army stands.
    /// </summary>
    private void BandsDaily()
    {
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (!army.IsAlive || !army.Free)
            {
                continue;
            }

            if (army.Outlaw)
            {
                OutlawDaily(army);
            }
            else
            {
                BandDaily(army);
            }
        }

        GatherOutlaws();
    }

    private void BandDaily(Army band)
    {
        if (band.State == ArmyState.InBattle)
        {
            // Nothing changes hands while the battle waits; the men are paid tomorrow.
            return;
        }

        Character? captain = CharacterById(band.General);
        if (captain is null || !captain.IsAlive || captain.Army != band.Id)
        {
            // A band without its captain goes home.
            Disband(band);
            return;
        }

        if (band.Employer >= 0)
        {
            if (Day > band.ContractUntil)
            {
                EndContract(band, captain, ContractEnd.Expired);
            }
            else
            {
                int pay = ContractPay(band);
                if (_factions[band.Employer].Silver < pay)
                {
                    EndContract(band, captain, ContractEnd.Unpaid);
                }
                else
                {
                    _factions[band.Employer].Silver -= pay;
                    captain.Silver += pay;
                }
            }
        }

        int wages = WagesOf(band);
        if (captain.Silver >= wages)
        {
            captain.Silver -= wages;
        }
        else
        {
            captain.Silver = 0;
            band.Morale = Fix64.Max(Fix64.Zero, band.Morale - UnpaidMorale);
            int gone = 0;
            for (int s = band.Squads.Count - 1; s >= 0; s--)
            {
                ArmySquad squad = band.Squads[s];
                int lost = Math.Max(1, squad.Count / DesertionDivisor);
                gone += Math.Min(lost, squad.Count);
                if (squad.Count - lost <= 0)
                {
                    band.Squads.RemoveAt(s);
                }
                else
                {
                    band.Squads[s] = squad with { Count = squad.Count - lost };
                }
            }

            _events.Add(new CampaignEvent(Tick, CampaignEventKind.Deserted, RegionOf(band), band.Id, -1, SideOf(band), captain.Id, Amount: gone));
            if (band.Squads.Count == 0)
            {
                Destroy(band);
                return;
            }
        }

        if (band.Node >= 0 && band.State == ArmyState.Idle)
        {
            int owner = _regions[band.Node].Owner;
            if (owner >= 0 && !HostileToLand(band, owner))
            {
                int need = MaxFoodDays - band.Food.FloorToInt();
                int bought = Math.Min(Math.Min(need, _regions[band.Node].Food), captain.Silver / FoodPrice);
                if (bought > 0)
                {
                    _regions[band.Node].Food -= bought;
                    captain.Silver -= bought * FoodPrice;
                    band.Food += Fix64.FromInt(bought);
                }
            }
        }
    }

    private void OutlawDaily(Army band)
    {
        band.Food = Fix64.FromInt(MaxFoodDays);
        if (band.State != ArmyState.Idle || band.Node < 0)
        {
            return;
        }

        int r = band.Node;
        if (GuardedAgainst(r, band))
        {
            Roam(band, flee: true);
            return;
        }

        RegionState region = _regions[r];
        if (region.Owner >= 0 && !band.Raiding && (region.Food > 0 || region.Recruits > 0))
        {
            band.Raiding = true;
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.RaidBegun, r, band.Id, -1, -1));
            return;
        }

        if (!band.Raiding || Random.NextInt(6) == 0)
        {
            Roam(band, flee: false);
        }
    }

    /// <summary>An army that is not outlaw and at least three quarters the band's size stands in the region.</summary>
    private bool GuardedAgainst(int region, Army band)
    {
        for (int i = 0; i < _armies.Count; i++)
        {
            Army other = _armies[i];
            if (other.IsAlive && other.Id != band.Id && !other.Outlaw && other.Node == region && other.Strength * 4 >= band.Strength * 3)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The band moves on to a neighbouring region, one with no army standing in it when there is such a one.</summary>
    private void Roam(Army band, bool flee)
    {
        int[] links = _links[band.Node];
        if (links.Length == 0)
        {
            return;
        }

        int start = Random.NextInt(links.Length);
        int pick = -1;
        for (int k = 0; k < links.Length; k++)
        {
            int to = links[(start + k) % links.Length];
            if (!ArmyStandsAt(to) && !_sea[to])
            {
                pick = to;
                break;
            }
        }

        if (pick < 0)
        {
            if (flee || _sea[links[start]])
            {
                // Outlaws have no ships: the shore is as far as they run.
                return;
            }

            pick = links[start];
        }

        band.Raiding = false;
        band.Path.Clear();
        band.Path.Add(pick);
        band.State = ArmyState.Marching;
    }

    /// <summary>
    /// Where no army stands, outlaws may gather: a chance in a hundred a day for every twenty-five points of the
    /// holder's war weariness and one besides, three in a hundred on unclaimed land, up to one band per four regions.
    /// </summary>
    private void GatherOutlaws()
    {
        int alive = 0;
        for (int i = 0; i < _armies.Count; i++)
        {
            if (_armies[i].IsAlive && _armies[i].Outlaw)
            {
                alive++;
            }
        }

        int cap = Math.Max(1, _regionData.Length / RegionsPerOutlawBand);
        for (int r = 0; r < _regions.Length && alive < cap; r++)
        {
            if (_sea[r])
            {
                continue;
            }

            int owner = _regions[r].Owner;
            int chance = owner >= 0 ? 1 + WearinessOf(owner) / 25 : 3;
            if (Random.NextInt(100) >= chance || ArmyStandsAt(r))
            {
                continue;
            }

            if (SpawnOutlaws(r) is not null)
            {
                alive++;
            }
        }
    }

    /// <summary>An outlaw band of the land's culture takes shape in a region: a dozen to two dozen foot, a third of them archers when the culture has any.</summary>
    internal Army? SpawnOutlaws(int region)
    {
        ContentId culture = _regionData[region].Culture;
        IReadOnlyList<UnitType> units = _content.UnitsOf(culture);
        UnitType? foot = Cheapest(units, UnitRole.Infantry) ?? Cheapest(units, UnitRole.Spear);
        UnitType? bows = Cheapest(units, UnitRole.Archer);
        if (foot is null && bows is null)
        {
            return null;
        }

        int men = 12 + Random.NextInt(16);
        var squads = new List<ArmySquad>();
        if (foot is not null && bows is not null)
        {
            int archers = men / 3;
            squads.Add(new ArmySquad(foot.Id, men - archers));
            if (archers > 0)
            {
                squads.Add(new ArmySquad(bows.Id, archers));
            }
        }
        else
        {
            squads.Add(new ArmySquad((foot ?? bows)!.Id, men));
        }

        var band = new Army(_nextArmyId++, -1, culture, squads)
        {
            Node = region,
            EdgeFrom = region,
            Food = Fix64.FromInt(MaxFoodDays),
            Morale = OutlawMorale,
            Outlaw = true,
        };
        _armies.Add(band);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.OutlawsGathered, region, band.Id, -1, -1, Amount: men));
        return band;
    }

    private static UnitType? Cheapest(IReadOnlyList<UnitType> units, UnitRole role)
    {
        UnitType? best = null;
        for (int i = 0; i < units.Count; i++)
        {
            if (units[i].Role == role && (best is null || units[i].Stats.Cost < best.Stats.Cost))
            {
                best = units[i];
            }
        }

        return best;
    }

    // ---------------------------------------------------------------- after battles

    /// <summary>
    /// An outlaw band wiped out: the land's holder pays a bounty, the band's loot changes hands, and the general who did
    /// it is talked about; a band or a court without a general takes the silver into its treasury.
    /// </summary>
    private void ScatterOutlaws(Army outlaws, int outlawMen, Army victor, int victorGeneral, int region)
    {
        int owner = region >= 0 ? _regions[region].Owner : -1;
        int bounty = OutlawBountyBase + outlawMen / 2;
        int paid = ValidFaction(owner) ? Math.Min(bounty, _factions[owner].Silver) : 0;
        if (paid > 0)
        {
            _factions[owner].Silver -= paid;
        }

        int prize = paid + outlaws.Loot;
        outlaws.Loot = 0;
        Character? general = CharacterById(victorGeneral);
        if (general is not null && general.IsAlive)
        {
            general.Silver += prize;
            general.Fame += 4;
            Record(general, DeedKind.ScatteredOutlaws, region);
            if (ValidFaction(owner) && RulerOf(owner) is { } lord && lord.Id != general.Id)
            {
                lord.ChangeRelation(general.Id, 4);
            }
        }
        else
        {
            int side = SideOf(victor);
            if (ValidFaction(side))
            {
                _factions[side].Silver += prize;
            }
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.OutlawsScattered, region, outlaws.Id, victor.Id, SideOf(victor), general?.Id ?? -1, Amount: prize));
        OnOutlawsScattered(outlaws, victor, general is { IsAlive: true } ? general : null);
    }

    /// <summary>
    /// A band keeps no prisoners: the beaten general's court buys them free on the spot at half the ransom, into the
    /// victor's purse. False when nobody pays, and the general's fate is the captor's to decide.
    /// </summary>
    private bool FieldRansom(Character general, Character victor, int region)
    {
        int home = general.Faction;
        int price = RansomPrice(general) / 2;
        if (!ValidFaction(home) || _factions[home].Silver < price)
        {
            return false;
        }

        _factions[home].Silver -= price;
        victor.Silver += price;
        victor.Fame += 2;
        general.ChangeRelation(victor.Id, -5);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.FieldRansom, region, -1, -1, home, general.Id, victor.Id, Amount: price));
        return true;
    }

    // ---------------------------------------------------------------- hash and snapshots

    private void WriteBandsHash(StateHasher hasher)
    {
        hasher.Add(_heroes.Count);
        for (int i = 0; i < _heroes.Count; i++)
        {
            hasher.Add(_heroes[i]);
        }
    }

    private void SaveBands(SimWriter writer)
    {
        writer.WriteInt32(_heroes.Count);
        for (int i = 0; i < _heroes.Count; i++)
        {
            writer.WriteInt32(_heroes[i]);
        }
    }

    private void LoadBands(SimReader reader)
    {
        _heroes.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            _heroes.Add(reader.ReadInt32());
        }
    }
}
