using Hanul.Sim.Battle;
using Hanul.Sim.Battle.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Campaign;

/// <summary>One army's selection for a single pending battle. A second signature takes the other skill slot.</summary>
public readonly record struct BattleTechniqueChoice(int ArmyId, bool EquipSignature, ContentId? SignaturePath = null,
    int? SignatureSlot = null, ContentId? SecondSignaturePath = null);

/// <summary>
/// The hand-off between the map and the field: a <see cref="PendingBattle"/> becomes a <see cref="BattleSetup"/> with the
/// two armies' squads laid out, and a finished <see cref="BattleWorld"/> becomes the <see cref="BattleOutcome"/> the map
/// applies. Live and headless battles both pass through here, so the map sees the same rules either way.
/// </summary>
public static partial class CampaignBattles
{
    /// <summary>Seed of one battle: the world seed folded with the battle's id and tick, so replays reopen the same field.</summary>
    public static ulong SeedFor(ulong worldSeed, PendingBattle battle)
    {
        ArgumentNullException.ThrowIfNull(battle);
        return worldSeed ^ ((ulong)battle.Id * 0x9E3779B97F4A7C15UL) ^ ((ulong)battle.Tick << 20);
    }

    /// <summary>
    /// Army A fights from the left (side 0) and army B from the right (side 1), unless <paramref name="armyBOnLeft"/>
    /// swaps them so a player whose army is B still commands side 0.
    /// </summary>
    public static BattleSetup Setup(CampaignWorld world, PendingBattle battle, ulong seed, bool armyBOnLeft = false,
        BattleTechniqueChoice? technique = null, PledgeChoice? pledge = null) =>
        WithSpirit(world, battle, LaidOut(world, battle, seed, armyBOnLeft, technique), armyBOnLeft, pledge);

    /// <summary>Regional gratitude needed for townsfolk to offer a field survey to their benefactor.</summary>
    public const int LocalSurveyGratitude = 20;

    /// <summary>Terrain alone from the same field seed used by an eligible hero's waiting land battle.</summary>
    public static Battlefield? LocalSurveyOf(CampaignWorld world, PendingBattle battle, int heroId)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(battle);
        if (battle.Region < 0 || battle.Region >= world.Regions.Count || world.IsSea(battle.Region)
            || world.CharacterById(heroId) is not { IsAlive: true }
            || (world.ArmyById(battle.ArmyA)?.General != heroId && world.ArmyById(battle.ArmyB)?.General != heroId)
            || (world.GratitudeOf(heroId, battle.Region) < LocalSurveyGratitude
                && world.PledgeSurveyor(heroId, battle.Region) is null)
            || AssaultOf(world, battle) is not null)
        {
            return null;
        }

        return FieldAt(world, battle.Region);
    }

    /// <summary>Morale points a campaign army brings to the field from its march alone: a quarter of how far its spirit stands from the muster's 70, from -12 to +6.</summary>
    public static int SpiritOf(Army army)
    {
        ArgumentNullException.ThrowIfNull(army);
        return Math.Clamp((army.Morale.FloorToInt() - 70) / 4, CampaignWorld.MinSpirit, 6);
    }

    /// <summary>The spirit of one army of a waiting battle as it faces the other.</summary>
    public static WarSpirit SpiritIn(CampaignWorld world, PendingBattle battle, Army army, PledgeChoice? pledge = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(battle);
        ArgumentNullException.ThrowIfNull(army);
        Army? foe = world.ArmyById(army.Id == battle.ArmyA ? battle.ArmyB : battle.ArmyA);
        WarSpirit spirit = world.SpiritOf(army, foe?.Faction ?? -1, battle.Region, foe);
        return pledge is { } choice && choice.Army == army.Id && world.PledgeFor(battle, choice) is { } offer
            ? spirit with { Pledge = Math.Min(offer.Spirit, CampaignWorld.MaxSpirit - spirit.Total) }
            : spirit;
    }

    private static BattleSetup WithSpirit(CampaignWorld world, PendingBattle battle, BattleSetup setup, bool armyBOnLeft, PledgeChoice? pledge = null)
    {
        Army a = world.ArmyById(battle.ArmyA)!;
        Army b = world.ArmyById(battle.ArmyB)!;
        (Army left, Army right) = armyBOnLeft ? (b, a) : (a, b);
        return setup.WithSpirit(SpiritIn(world, battle, left, pledge).Total, SpiritIn(world, battle, right, pledge).Total);
    }

    public static GeneralStats DeploymentStats(CampaignWorld world, PendingBattle battle, Army army, BattleTechniqueChoice? technique = null)
    {
        BattleTechniqueChoice? chosen = DeploymentChoice(world, battle, army, technique);
        return world.GeneralStatsFor(army, chosen?.EquipSignature, chosen?.SignaturePath, chosen?.SignatureSlot, chosen?.SecondSignaturePath);
    }

    public static BattleTechniqueChoice? DeploymentChoice(CampaignWorld world, PendingBattle battle, Army army,
        BattleTechniqueChoice? selected = null)
    {
        if (selected is { } choice && choice.ArmyId == army.Id && world.FitsTechniqueChoice(army, choice))
            return choice;
        return world.IsHero(army.General) ? null : RecommendTechnique(world, battle, army);
    }

    private static BattleSetup LaidOut(CampaignWorld world, PendingBattle battle, ulong seed, bool armyBOnLeft, BattleTechniqueChoice? technique)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(battle);
        Army a = world.ArmyById(battle.ArmyA) ?? throw new ArgumentException($"Army {battle.ArmyA} does not exist.", nameof(battle));
        Army b = world.ArmyById(battle.ArmyB) ?? throw new ArgumentException($"Army {battle.ArmyB} does not exist.", nameof(battle));
        (Army left, Army right) = armyBOnLeft ? (b, a) : (a, b);
        Terrain terrain = world.RegionData(battle.Region).Terrain;
        if (AssaultOf(world, battle) is Assault assault && assault.Attacker == left.Id)
        {
            return AssaultSetup(world, battle, seed, left, right, assault, Blocks(left), Blocks(right), technique: technique);
        }

        return BattleSetup.FromArmies(
            world.Content,
            seed,
            left.Culture,
            Blocks(left),
            right.Culture,
            Blocks(right),
            terrain,
            DeploymentStats(world, battle, left, technique),
            DeploymentStats(world, battle, right, technique),
            WeatherRules.Draw(seed, world.CurrentSeason?.Weather),
            Veterans(left, 1),
            Veterans(right, 1),
            FieldAt(world, battle.Region));
    }

    internal static Battlefield? FieldAt(CampaignWorld world, int region)
    {
        if (world.IsSea(region))
        {
            return null;
        }

        return Battlefield.GenerateRegional(world.Seed, world.RegionData(region), world.Content);
    }

    /// <summary>
    /// Reads a fought battle back: survivors per squad in army order, and who won. Soldiers who fled the field count
    /// as survivors: they lost the battle, not their lives. <paramref name="armyBOnLeft"/> must match what
    /// <see cref="Setup"/> was given so the sides map back to the right armies.
    /// </summary>
    public static BattleOutcome Outcome(BattleWorld battle, int squadsOnLeft, bool armyBOnLeft = false)
    {
        ArgumentNullException.ThrowIfNull(battle);
        var left = new List<int>();
        var right = new List<int>();
        var leftWounds = new List<int>();
        var rightWounds = new List<int>();
        foreach (Squad squad in battle.Squads)
        {
            (squad.Side == 0 ? left : right).Add(squad.Survivors);
            (squad.Side == 0 ? leftWounds : rightWounds).Add(battle.SeverelyWounded(squad));
        }
        IReadOnlyList<int> woundsLeft = leftWounds.Any(count => count > 0) ? leftWounds : [];
        IReadOnlyList<int> woundsRight = rightWounds.Any(count => count > 0) ? rightWounds : [];

        if (left.Count != squadsOnLeft)
        {
            throw new ArgumentException($"The battle fielded {left.Count} squads on the left, expected {squadsOnLeft}.", nameof(battle));
        }

        int winner = battle.Winner is 0 or 1 ? battle.Winner : BattleOutcome.Draw;
        var techniqueUses = TechniqueUseOf(battle, armyBOnLeft);
        if (!armyBOnLeft)
        {
            return new BattleOutcome(winner, left, right)
            {
                TechniquePractice = TechniquePracticeOf(battle, false), TechniqueUses = techniqueUses,
                SevereWoundsA = woundsLeft, SevereWoundsB = woundsRight,
            };
        }

        int byArmy = winner == BattleOutcome.Draw ? BattleOutcome.Draw : 1 - winner;
        return new BattleOutcome(byArmy, right, left)
        {
            TechniquePractice = TechniquePracticeOf(battle, true), TechniqueUses = techniqueUses,
            SevereWoundsA = woundsRight, SevereWoundsB = woundsLeft,
        };
    }

    /// <summary>
    /// Fights a pending battle with the battle AI on both sides, up to <paramref name="maxTicks"/>, and returns the
    /// result as the command the host submits. The battle seed comes from <see cref="SeedFor"/>, so every peer that
    /// fights it headless gets the same answer.
    /// </summary>
    public static BattleResultCommand FightHeadless(CampaignWorld world, PendingBattle battle, int maxTicks, int playerId, int sequence,
        BattleTechniqueChoice? technique = null, PledgeChoice? pledge = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(battle);
        ulong seed = SeedFor(world.Seed, battle);
        bool bLeft = AssaultFromB(world, battle);
        if (pledge is { } choice && world.PledgeFor(battle, choice) is null)
            throw new ArgumentException("Invalid pledge for this battle.", nameof(pledge));
        BattleSetup setup = Setup(world, battle, seed, bLeft, technique, pledge);
        BattleOutcome outcome = Fight(setup, seed, maxTicks, bLeft) with { Pledge = pledge };
        return ResultCommand(world, battle, outcome, playerId, sequence);
    }

    /// <summary>
    /// Fights several pending battles headless at once, one field per worker thread, and returns their result
    /// commands in the order given with sequences counting up from <paramref name="firstSequence"/>. Each field is
    /// its own world with its own seed and touches nothing shared (setups are read from the map first, on the
    /// calling thread), so the answers are exactly those of <see cref="FightHeadless"/> one after another.
    /// </summary>
    public static IReadOnlyList<BattleResultCommand> FightAllHeadless(CampaignWorld world, IReadOnlyList<PendingBattle> battles, int maxTicks, int playerId, int firstSequence, bool parallel = true)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(battles);
        int n = battles.Count;
        var setups = new BattleSetup[n];
        var seeds = new ulong[n];
        var bLeft = new bool[n];
        for (int i = 0; i < n; i++)
        {
            seeds[i] = SeedFor(world.Seed, battles[i]);
            bLeft[i] = AssaultFromB(world, battles[i]);
            setups[i] = Setup(world, battles[i], seeds[i], bLeft[i]);
        }

        var outcomes = new BattleOutcome[n];
        if (!parallel || n == 1 || Environment.ProcessorCount == 1)
        {
            for (int i = 0; i < n; i++)
            {
                outcomes[i] = Fight(setups[i], seeds[i], maxTicks, bLeft[i]);
            }
        }
        else
        {
            Parallel.For(0, n, i => outcomes[i] = Fight(setups[i], seeds[i], maxTicks, bLeft[i]));
        }

        var commands = new BattleResultCommand[n];
        for (int i = 0; i < n; i++)
        {
            commands[i] = ResultCommand(world, battles[i], outcomes[i], playerId, firstSequence + i);
        }

        return commands;
    }

    /// <summary>
    /// Whether a battle fought without a player should put army B on the left: only when B is assaulting walls (a
    /// manor whose ring is closed or a walled town), since the besiegers always come from the left. Every other
    /// battle keeps A on the left.
    /// </summary>
    public static bool AssaultFromB(CampaignWorld world, PendingBattle battle)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(battle);
        return AssaultOf(world, battle) is Assault assault && assault.Attacker == battle.ArmyB;
    }

    /// <summary>Town walls of this level or more are stormed as a siege; a lower level is a palisade fought over in the field.</summary>
    public const int TownSiegeWalls = 2;

    /// <summary>
    /// The assault this battle is, or null for a field battle: a manor whose ring is closed (its works from the
    /// manor's defences), else a town with walls of <see cref="TownSiegeWalls"/> or more whose owner's army stands in
    /// it against an enemy army. Either way the besiegers bring the engines their days camped at the walls built.
    /// </summary>
    public static Assault? AssaultOf(CampaignWorld world, PendingBattle battle)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(battle);
        if (world.ManorSiegeOf(battle) is ManorSiege siege)
        {
            SiegeWorks works = ManorWorks(siege.Defense, world.RegionData(battle.Region).Terrain);
            var preparation = SiegePreparation(world, battle.Region, siege.Attacker);
            return new Assault(siege.Attacker, siege.Defender, works, preparation.Kit, siege.Manor, preparation.Limit);
        }

        int walls = world.WallsOf(battle.Region);
        Army? a = world.ArmyById(battle.ArmyA);
        Army? b = world.ArmyById(battle.ArmyB);
        if (walls < TownSiegeWalls || a is null || b is null)
        {
            return null;
        }

        int owner = world.Regions[battle.Region].Owner;
        (Army? holder, Army? attacker) = a.Faction == owner && b.Faction != owner && a.Node == battle.Region ? (a, b)
            : b.Faction == owner && a.Faction != owner && b.Node == battle.Region ? (b, a)
            : (null, null);
        // Outlaws and free bands raid the countryside; they do not sit down before the walls.
        if (holder is null || attacker is null || attacker.Outlaw || attacker.Free)
        {
            return null;
        }

        var camp = SiegePreparation(world, battle.Region, attacker.Id);
        return new Assault(attacker.Id, holder.Id, TownWorks(walls, world.RegionData(battle.Region).Terrain),
            camp.Kit, Manor: null, CrewLimit: camp.Limit);
    }

    internal static SiegeWorks ManorWorks(ManorDefense defense, Terrain terrain)
    {
        bool ridge = defense.StoneRing && terrain is (Terrain.Hills or Terrain.Mountain);
        return new SiegeWorks(
            Thickness: (defense.StoneRing ? 3 : 2) + (ridge ? 1 : 0),
            Towers: defense.Towers,
            GatePercent: defense.Gates > 0 ? defense.GateStrength : 150,
            GateHalfWidth: defense.GateStrength >= 150 ? 3 : 4,
            WetApproach: terrain is Terrain.River or Terrain.Coast,
            RidgeCurtain: ridge);
    }

    /// <summary>Wall level sets strength and bastions; local terrain sets the shape of the fortifications.</summary>
    public static SiegeWorks TownWorks(int walls, Terrain terrain = Terrain.Plain)
    {
        bool upland = terrain is Terrain.Hills or Terrain.Mountain;
        int thickness = (walls >= 3 ? 3 : 2) + (upland ? 1 : 0);
        int gateHalfWidth = terrain switch
        {
            Terrain.Hills or Terrain.Mountain or Terrain.Forest or Terrain.Jungle => 3,
            Terrain.Steppe or Terrain.Desert => 5,
            _ => 4,
        };
        return new SiegeWorks(thickness, Math.Clamp((walls - 1) * 2, 0, 6), 50 + 25 * walls, gateHalfWidth,
            WetApproach: terrain is Terrain.River or Terrain.Coast, RidgeCurtain: upland);
    }

    /// <summary>
    /// The engines assembled during a campaign siege. Reinforcements can interrupt the works before a town falls;
    /// the capture window is measured in hours, so construction milestones are shares of that window.
    /// </summary>
    public static SiegeKit KitFor(CampaignWorld world, int region, int attackerArmy) => SiegePreparation(world, region, attackerArmy).Kit;

    public const int SiegeCrewFatigueLimit = 80;

    private static (SiegeKit Kit, SiegeCrewLimit Limit) SiegePreparation(CampaignWorld world, int region, int attackerArmy)
    {
        ArgumentNullException.ThrowIfNull(world);
        Army? attacker = world.ArmyById(attackerArmy);
        RegionState state = world.Regions[region];
        int quarters = attacker is not null && state.CapturingFaction == attacker.Faction
            ? state.CaptureTicks * 4 / world.CaptureTicksRequired(region) : 0;
        SiegeKit kit = new(Rams: quarters >= 1 ? 1 : 0, Towers: Math.Clamp(quarters - 1, 0, 2),
            Ladders: Math.Min(SiegeRules.MaxLadders, 3 + quarters));
        if (attacker is null || kit.Towers == 0)
        {
            return (kit, SiegeCrewLimit.None);
        }

        // Keeping the heavier towers moving takes fresh crews. The ram and ladders still give a tired army ways in.
        bool hungry = attacker.Food < Fix64.Half;
        bool tired = attacker.Fatigue >= Fix64.FromInt(SiegeCrewFatigueLimit);
        int limited = (hungry ? 1 : 0) + (tired ? 1 : 0);
        var reason = (hungry, tired) switch
        {
            (true, true) => SiegeCrewLimit.RationsAndFatigue,
            (true, false) => SiegeCrewLimit.Rations,
            (false, true) => SiegeCrewLimit.Fatigue,
            _ => SiegeCrewLimit.None,
        };
        return (kit with { Towers = Math.Max(0, kit.Towers - limited) }, reason);
    }

    private static IReadOnlyList<(ContentId Unit, int Count)> AssaultGarrison(CampaignWorld world, Assault? assault, Army army) =>
        assault?.Defender == army.Id && assault.Manor is int manorId && world.ManorById(manorId) is { } manor
            ? world.GarrisonBlocks(manor, army.Culture) : [];

    private static BattleSetup AssaultSetup(
        CampaignWorld world,
        PendingBattle battle,
        ulong seed,
        Army left,
        Army right,
        Assault assault,
        List<(ContentId Unit, int Count)> besiegers,
        List<(ContentId Unit, int Count)> holders,
        int divisor = 1,
        BattleTechniqueChoice? technique = null)
    {
        holders.AddRange(AssaultGarrison(world, assault, right));

        return BattleSetup.ManorSiege(
            world.Content,
            seed,
            left.Culture,
            besiegers,
            right.Culture,
            holders,
            assault.Works,
            world.RegionData(battle.Region).Terrain,
            DeploymentStats(world, battle, left, technique),
            DeploymentStats(world, battle, right, technique),
            WeatherRules.Draw(seed, world.CurrentSeason?.Weather),
            assault.Kit,
            Veterans(left, divisor),
            Veterans(right, divisor));
    }

    /// <summary>
    /// Fights a pending battle as a smaller field: every squad brought on at 1/<paramref name="divisor"/> of its men
    /// (at least one), the same rules, generals, terrain and weather, and the losses scaled back up to the full
    /// squads. A distant clash between two AI courts costs a fraction of a full fight and still answers with the
    /// battle rules rather than a formula; deterministic like <see cref="FightHeadless"/>.
    /// </summary>
    public static BattleResultCommand FightScaledHeadless(CampaignWorld world, PendingBattle battle, int divisor, int maxTicks, int playerId, int sequence)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(battle);
        if (divisor <= 1 || world.ManorSiegeOf(battle) is not null)
        {
            // an assault on a walled manor is fought at full size, at its walls
            return FightHeadless(world, battle, maxTicks, playerId, sequence);
        }

        ulong seed = SeedFor(world.Seed, battle);
        bool bLeft = AssaultFromB(world, battle);
        BattleOutcome small = Fight(ScaledSetup(world, battle, seed, divisor, bLeft), seed, maxTicks, bLeft);
        return ResultCommand(world, battle, Unscaled(world, battle, small, divisor), playerId, sequence);
    }

    internal static BattleSetup ScaledSetup(CampaignWorld world, PendingBattle battle, ulong seed, int divisor, bool armyBOnLeft = false)
    {
        if (divisor <= 1)
        {
            return Setup(world, battle, seed, armyBOnLeft);
        }

        // Scaled fields of two AI courts lay army A on the left unless an assault comes from B.
        bool bLeft = armyBOnLeft && AssaultOf(world, battle) is Assault storm && storm.Attacker == battle.ArmyB;
        return WithSpirit(world, battle, ScaledLaidOut(world, battle, seed, divisor, armyBOnLeft), bLeft);
    }

    private static BattleSetup ScaledLaidOut(CampaignWorld world, PendingBattle battle, ulong seed, int divisor, bool armyBOnLeft)
    {

        Army a = world.ArmyById(battle.ArmyA) ?? throw new ArgumentException($"Army {battle.ArmyA} does not exist.", nameof(battle));
        Army b = world.ArmyById(battle.ArmyB) ?? throw new ArgumentException($"Army {battle.ArmyB} does not exist.", nameof(battle));
        if (AssaultOf(world, battle) is Assault assault)
        {
            // A town stormed at a fraction of its size: both armies scaled, the same wall.
            (Army left, Army right) = armyBOnLeft ? (b, a) : (a, b);
            if (assault.Attacker == left.Id)
            {
                return AssaultSetup(world, battle, seed, left, right, assault, Scaled(left, divisor), Scaled(right, divisor), divisor);
            }
        }

        return BattleSetup.FromArmies(
            world.Content,
            seed,
            a.Culture,
            Scaled(a, divisor),
            b.Culture,
            Scaled(b, divisor),
            world.RegionData(battle.Region).Terrain,
            DeploymentStats(world, battle, a),
            DeploymentStats(world, battle, b),
            WeatherRules.Draw(seed, world.CurrentSeason?.Weather),
            Veterans(a, divisor),
            Veterans(b, divisor),
            FieldAt(world, battle.Region));
    }

    internal static BattleOutcome Unscaled(CampaignWorld world, PendingBattle battle, BattleOutcome small, int divisor) => divisor <= 1
        ? small
        : small with
        {
            SurvivorsA = Unscaled(world.ArmyById(battle.ArmyA)!, small.SurvivorsA, divisor),
            SurvivorsB = Unscaled(world.ArmyById(battle.ArmyB)!, small.SurvivorsB, divisor),
            SevereWoundsA = Unscaled(world.ArmyById(battle.ArmyA)!, small.SevereWoundsA, divisor),
            SevereWoundsB = Unscaled(world.ArmyById(battle.ArmyB)!, small.SevereWoundsB, divisor),
        };

    private static List<(ContentId Unit, int Count)> Scaled(Army army, int divisor)
    {
        var blocks = new List<(ContentId, int)>(army.Squads.Count);
        for (int i = 0; i < army.Squads.Count; i++)
        {
            blocks.Add((army.Squads[i].Unit, Math.Max(1, (army.Squads[i].Count + divisor - 1) / divisor)));
        }

        return blocks;
    }

    /// <summary>
    /// The veterans of each squad as they take the field, scaled like <see cref="Scaled"/> (rounded down, so a
    /// scaled squad never has more veterans than men).
    /// </summary>
    internal static List<int> Veterans(Army army, int divisor)
    {
        var veterans = new List<int>(army.Squads.Count);
        for (int i = 0; i < army.Squads.Count; i++)
        {
            veterans.Add(divisor <= 1 ? army.Squads[i].Veterans : army.Squads[i].Veterans / divisor);
        }

        return veterans;
    }

    private static List<int> Unscaled(Army army, IReadOnlyList<int> survivors, int divisor)
    {
        var full = new List<int>(survivors.Count);
        for (int i = 0; i < survivors.Count; i++)
        {
            int men = army.Squads[i].Count;
            int fielded = Math.Max(1, (men + divisor - 1) / divisor);
            // the share that lived, rounded to the nearest man and never more than marched in
            full.Add(Math.Min(men, ((survivors[i] * men * 2) + fielded) / (2 * fielded)));
        }

        return full;
    }

    internal static BattleOutcome Fight(BattleSetup setup, ulong seed, int maxTicks, bool armyBOnLeft = false,
        Action<int, BattleWorld>? observe = null)
    {
        var field = BattleWorld.Create(setup);
        var simulation = new Simulation<BattleWorld>(field);
        var commanders = new[] { new BattleAi(0, playerId: 0, seed ^ 0xA1), new BattleAi(1, playerId: 1, seed ^ 0xB2) };
        for (int ran = 0; ran < maxTicks && !field.IsOver; ran++)
        {
            foreach (BattleAi ai in commanders)
            {
                foreach (SimCommand command in ai.Think(field))
                {
                    simulation.Submit(command);
                }
            }

            simulation.Advance();
            // Observers sample a completed tick. They never submit commands or advance the battle.
            if (observe is not null && ((ran + 1) % 100 == 0 || field.IsOver))
            {
                observe(ran + 1, field);
            }
        }

        return Outcome(field, setup.Armies[0].Squads.Count, armyBOnLeft);
    }

    internal static BattleResultCommand ResultCommand(CampaignWorld world, PendingBattle battle, BattleOutcome outcome, int playerId, int sequence) => new()
    {
        Tick = world.Tick,
        PlayerId = playerId,
        Sequence = sequence,
        BattleId = battle.Id,
        Winner = outcome.Winner,
        SurvivorsA = outcome.SurvivorsA,
        SurvivorsB = outcome.SurvivorsB,
        TechniquePractice = world.EligibleBattleTechniquePractice(battle, outcome.TechniquePractice),
        TechniqueUses = outcome.TechniqueUses,
        Pledge = outcome.Pledge,
        SevereWoundsA = outcome.SevereWoundsA,
        SevereWoundsB = outcome.SevereWoundsB,
    };

    internal static List<(ContentId Unit, int Count)> Blocks(Army army)
    {
        var blocks = new List<(ContentId, int)>(army.Squads.Count);
        for (int i = 0; i < army.Squads.Count; i++)
        {
            blocks.Add((army.Squads[i].Unit, army.Squads[i].Count));
        }

        return blocks;
    }
}

/// <summary>
/// AI battles split so their fields can run off the map's thread: <see cref="Prepare"/> reads the armies from the
/// world (on the thread that steps it), <see cref="Fight"/> plays every field side by side touching only its own
/// fields and the read-only content, and <see cref="Commands"/> hands back the results in the order given, exactly
/// as <see cref="CampaignBattles.FightAllHeadless"/> would. The map must not step between Prepare and submitting.
/// </summary>
public sealed class HeadlessBatch
{
    private readonly PendingBattle[] _battles;
    private readonly BattleSetup[] _setups;
    private readonly ulong[] _seeds;
    private readonly int[] _divisors;
    private readonly bool[] _bLeft;
    private readonly BattleOutcome?[] _outcomes;
    private readonly PledgeChoice? _pledge;
    private readonly int _maxTicks;

    private HeadlessBatch(PendingBattle[] battles, BattleSetup[] setups, ulong[] seeds, int[] divisors, bool[] bLeft, int maxTicks, PledgeChoice? pledge)
    {
        _pledge = pledge;
        _bLeft = bLeft;
        _battles = battles;
        _setups = setups;
        _seeds = seeds;
        _divisors = divisors;
        _outcomes = new BattleOutcome?[battles.Length];
        _maxTicks = maxTicks;
    }

    public IReadOnlyList<PendingBattle> Battles => _battles;

    /// <param name="divisorOf">
    /// Optional: how much smaller to field each battle (1 = full size); see <see cref="CampaignBattles.FightScaledHeadless"/>.
    /// The result is the same command that call would give.
    /// </param>
    /// <param name="technique">An optional one-battle technique choice for an army fielded at full strength.</param>
    /// <param name="pledge">A commitment for a single full-size player engagement.</param>
    public static HeadlessBatch Prepare(CampaignWorld world, IReadOnlyList<PendingBattle> battles, int maxTicks,
        Func<PendingBattle, int>? divisorOf = null, BattleTechniqueChoice? technique = null, PledgeChoice? pledge = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(battles);
        if (pledge is { } choice && (battles.Count != 1 || world.PledgeFor(battles[0], choice) is null))
            throw new ArgumentException("A pledge must belong to a single battle.", nameof(pledge));
        var list = new PendingBattle[battles.Count];
        var setups = new BattleSetup[battles.Count];
        var seeds = new ulong[battles.Count];
        var divisors = new int[battles.Count];
        var bLeft = new bool[battles.Count];
        for (int i = 0; i < battles.Count; i++)
        {
            list[i] = battles[i];
            seeds[i] = CampaignBattles.SeedFor(world.Seed, battles[i]);
            // an assault on a walled manor is fought at full size, at its walls; every assault has the besiegers on the left
            bool manor = world.ManorSiegeOf(battles[i]) is not null;
            divisors[i] = manor ? 1 : Math.Max(1, divisorOf?.Invoke(battles[i]) ?? 1);
            if (pledge.HasValue && divisors[i] != 1)
                throw new ArgumentException("A pledged battle must be fought at full size.", nameof(divisorOf));
            bLeft[i] = CampaignBattles.AssaultFromB(world, battles[i]);
            setups[i] = divisors[i] == 1
                ? CampaignBattles.Setup(world, battles[i], seeds[i], bLeft[i], technique, pledge)
                : CampaignBattles.ScaledSetup(world, battles[i], seeds[i], divisors[i], bLeft[i]);
        }

        return new HeadlessBatch(list, setups, seeds, divisors, bLeft, maxTicks, pledge);
    }

    /// <summary>Plays every field to its end, one per core. Safe to call off the map's thread.</summary>
    public void Fight()
    {
        if (_setups.Length == 1)
        {
            _outcomes[0] = CampaignBattles.Fight(_setups[0], _seeds[0], _maxTicks, _bLeft[0]);
        }
        else if (_setups.Length > 1)
        {
            Parallel.For(0, _setups.Length, i => _outcomes[i] = CampaignBattles.Fight(_setups[i], _seeds[i], _maxTicks, _bLeft[i]));
        }
    }

    public IReadOnlyList<BattleResultCommand> Commands(CampaignWorld world, int playerId, int firstSequence)
    {
        ArgumentNullException.ThrowIfNull(world);
        var commands = new BattleResultCommand[_battles.Length];
        for (int i = 0; i < _battles.Length; i++)
        {
            BattleOutcome outcome = _outcomes[i] ?? throw new InvalidOperationException("The batch has not been fought yet.");
            outcome = CampaignBattles.Unscaled(world, _battles[i], outcome, _divisors[i]);
            if (_pledge.HasValue)
                outcome = outcome with { Pledge = _pledge };
            commands[i] = CampaignBattles.ResultCommand(world, _battles[i], outcome, playerId, firstSequence + i);
        }

        return commands;
    }
}

/// <summary>
/// A battle fought at walls: which army attacks and which holds, the works on the field, the engines the attackers
/// built, and the manor when the walls are a manor's ring.
/// </summary>
public sealed record Assault(int Attacker, int Defender, SiegeWorks Works, SiegeKit Kit, int? Manor, SiegeCrewLimit CrewLimit = SiegeCrewLimit.None);

public enum SiegeCrewLimit : byte { None, Rations, Fatigue, RationsAndFatigue }
