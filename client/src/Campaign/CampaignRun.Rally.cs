using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Numerics;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal bool ReturnFromRally { get; set; }

    // Only valid while crossing the gate. A save or a later map visit must not
    // silently enroll the player in the porters' walk.
    internal RallyReport? ReturningWithWatch { get; set; }

    internal RallyReport? ReturningPorters(int region)
    {
        if (Autoplay || Sleeping || AwaitingBattle != null || AutoResolvingBattle != null
            || Hero is not { IsAlive: true, Army: < 0, TravelTo: < 0 } hero
            || World.RallyAt(region) is not { Won: true } report || report.Offer.Hero != hero.Id
            || report.Offer.Day != World.Day || RecentRiceHandoff(region) != null || MarketGrain(region) != null
            || ArrivedWatches.GetValueOrDefault(region) == report
            || World.LocationOf(hero) != region || World.IsWorkingMarketShift(hero)) return null;
        return report;
    }

    private bool CanLeaveBarracks => HeroMode && !Autoplay && AwaitingBattle is null && AutoResolvingBattle is null
        && !World.PendingBattles.Any(battle => !_answeredBattles.Contains(battle.Id) && InvolvesPlayer(battle));

    internal bool CanLeadRally(RallyOffer offer) =>
        CanLeaveBarracks && Hero is { } hero && World.QuoteRally(hero) == offer;

    // A ruler issues march orders as the faction, but takes command as a person.
    // Resolve the appointment before a same-tick faction order can move the army away.
    internal bool TryTakeFieldNow(int id)
    {
        if (!CanLeaveBarracks || Hero is not { } hero || World.ArmyById(id) is not { } army
            || World.TakeFieldObstacle(hero, army, AwaitingInitialClaim) != null) return false;
        TakeField(id);
        return StepOnce() && hero.Army == id && army.General == hero.Id;
    }

    // A queued handover is lost on a paused quick save. Resolve it at the
    // same boundary as taking command, against the officer's original offer.
    internal bool TryStandDownNow(int id, int region)
    {
        if (!CanLeaveBarracks || Hero is not { IsAlive: true } hero || hero.Army != id
            || World.ArmyById(id) is not { IsAlive: true, Free: false } army
            || army.General != hero.Id || army.Faction != hero.Faction
            || army.Node != region || region < 0 || army.State == ArmyState.InBattle) return false;

        StandDown();
        return StepOnce() && hero.Army < 0 && hero.Region == region && army.General != hero.Id;
    }

    internal void FinishRally(RallyOffer offer, bool won, int losses, int cartDamage)
    {
        Time.Pause();
        ReturnFromRally = true;
        if (!CanLeadRally(offer)) return;
        _simulation.Submit(new ResolveRallyCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++,
            Offer = offer, Won = won, Losses = losses, CartDamage = cartDamage,
        });
        StepOnce();
    }

    internal (UnitType? Front, UnitType? Support) RallyUnits(int region)
    {
        var locals = World.Content.UnitsOf(World.RegionData(region).Culture);
        var front = locals.FirstOrDefault(u => u.Role == UnitRole.Infantry)
            ?? locals.FirstOrDefault(u => u.Role == UnitRole.Spear);
        var support = locals.FirstOrDefault(u => u.Role is UnitRole.Archer or UnitRole.Crossbow);
        return (front, support);
    }

    internal BattleSetup? RallyField(RallyOffer offer)
    {
        var hero = Hero!;
        var town = World.RegionData(offer.Town);
        ContentDatabase content = World.Content;
        var (front, support) = RallyUnits(offer.Town);
        var raiders = content.Units.Where(u => u.Culture != town.Culture && u.Role == UnitRole.Infantry)
            .OrderBy(u => u.Id).ToArray();
        if (front == null || raiders.Length == 0) return null;

        // The same road always has the same bend. Weather and the opposing party vary by day.
        ulong roadSeed = World.Seed ^ ((ulong)(uint)offer.Way << 32) ^ (uint)offer.Town;
        ulong seed = roadSeed ^ ((ulong)(uint)offer.Day * 0x9E3779B97F4A7C15UL);
        // A mercenary unit can belong to a people with no army colours or
        // general archetype. Keep existing seed picks, skipping only invalid hosts.
        int first = (int)(seed % (ulong)raiders.Length);
        UnitType? raider = null;
        for (int i = 0; i < raiders.Length; i++)
        {
            var candidate = raiders[(first + i) % raiders.Length];
            if (!content.TryGetCulture(candidate.Culture, out _)) continue;
            raider = candidate;
            break;
        }
        if (raider == null) return null;
        int rear = support == null ? 0 : offer.Guards / 3;
        var watch = new List<SquadSetup>
        {
            new(front.Id, offer.Guards - rear, FixVec2.FromInts(92, 100), Fix64.Zero),
        };
        if (support != null)
            watch.Add(new SquadSetup(support.Id, rear, FixVec2.FromInts(84, 95), Fix64.Zero));
        // A few scouts on an open road. A camp left standing on that same road
        // fields more people and a seasoned captain the next time the town calls.
        int camp = World.Ways[offer.Way].Camp;
        int party = Math.Min(offer.Guards, (offer.Guards + 1) / 2 + camp);
        var captain = BattleSetup.GeneralStatsOf(content, raider.Culture);
        if (camp == 0)
            captain = captain with { Hp = captain.Hp * 3 / 5, Attack = captain.Attack * 2 / 3 };
        var attackers = new SquadSetup(raider.Id, party, FixVec2.FromInts(108, 100), Fix64.Pi);

        var leader = BattleSetup.GeneralStatsOf(content, hero.Culture);
        int condition = World.ConditionPercent(hero);
        int valour = World.EffectiveAbility(hero, Ability.Valour);
        leader = leader with
        {
            Hp = Math.Max(100, leader.Hp * (30 + valour) / 100 * condition / 100),
            Attack = Math.Max(5, leader.Attack * (30 + valour) / 100 * condition / 100),
            Defense = Math.Max(0, leader.Defense + (World.EffectiveAbility(hero, Ability.Command) - 50) / 10),
            Skills = World.GrownSkills(hero, leader.Skills),
        };
        return new BattleSetup(content, seed, new ArmySetup(0, town.Culture, watch),
            new ArmySetup(1, raider.Culture, [attackers]),
            [new GeneralSetup(0, 0, FixVec2.FromInts(88, 100), Fix64.Zero, leader),
             new GeneralSetup(1, 1, FixVec2.FromInts(112, 100), Fix64.Pi, captain)],
            field: CartRoad(roadSeed, town.Terrain), weather: WeatherRules.Draw(seed, World.CurrentSeason?.Weather)) { GuardCart = true };
    }

    private static Battlefield CartRoad(ulong seed, Terrain terrain)
    {
        var field = Battlefield.Generate(seed, terrain);
        byte[] cells = field.Cells.ToArray();
        // Keep the cart at (81,100) on a real traversable road. Join the flanks of the
        // generated field along a shallow bend and keep deployment footprints clear.
        for (int x = 0; x < field.Size; x++)
        {
            int y = 100 + Math.Clamp((x - 80) / 8, -6, 0) + Math.Clamp((x - 116) / 10, 0, 5);
            for (int row = y - 1; row <= y; row++)
                cells[row * field.Size + x] = (byte)(field.At(x, row) == Ground.Water ? Ground.Ford : Ground.Road);
            if (x is >= 79 and <= 96 or >= 104 and <= 115)
            {
                for (int row = 91; row <= 106; row++)
                {
                    int at = row * field.Size + x;
                    if ((Ground)cells[at] is Ground.Water or Ground.Cliff or Ground.Forest)
                        cells[at] = (byte)Ground.Open;
                }
            }
        }
        return Battlefield.FromCells(field.Size, terrain, cells);
    }
}
