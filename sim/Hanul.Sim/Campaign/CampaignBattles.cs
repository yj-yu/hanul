using Hanul.Sim.Battle;
using Hanul.Sim.Battle.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

/// <summary>
/// The hand-off between the map and the field: a <see cref="PendingBattle"/> becomes a <see cref="BattleSetup"/> with the
/// two armies' squads laid out, and a finished <see cref="BattleWorld"/> becomes the <see cref="BattleOutcome"/> the map
/// applies. Live and headless battles both pass through here, so the map sees the same rules either way.
/// </summary>
public static class CampaignBattles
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
    public static BattleSetup Setup(CampaignWorld world, PendingBattle battle, ulong seed, bool armyBOnLeft = false)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(battle);
        Army a = world.ArmyById(battle.ArmyA) ?? throw new ArgumentException($"Army {battle.ArmyA} does not exist.", nameof(battle));
        Army b = world.ArmyById(battle.ArmyB) ?? throw new ArgumentException($"Army {battle.ArmyB} does not exist.", nameof(battle));
        (Army left, Army right) = armyBOnLeft ? (b, a) : (a, b);
        Terrain terrain = world.RegionData(battle.Region).Terrain;
        if (world.ManorSiegeOf(battle) is ManorSiege siege && siege.Attacker == left.Id && world.ManorById(siege.Manor) is Manor manor)
        {
            // The assault on a manor whose ring is closed is fought at its walls, its garrison beside the army.
            List<(ContentId Unit, int Count)> holders = Blocks(right);
            holders.AddRange(world.GarrisonBlocks(manor, right.Culture));
            ManorDefense d = siege.Defense;
            var works = new SiegeWorks(
                Thickness: d.StoneRing ? 3 : 2,
                Towers: d.Towers,
                GatePercent: d.Gates > 0 ? d.GateStrength : 150,
                GateHalfWidth: d.GateStrength >= 150 ? 3 : 4);
            return BattleSetup.ManorSiege(
                world.Content,
                seed,
                left.Culture,
                Blocks(left),
                right.Culture,
                holders,
                works,
                terrain,
                world.GeneralStatsFor(left),
                world.GeneralStatsFor(right),
                WeatherRules.Draw(seed, world.CurrentSeason?.Weather));
        }

        return BattleSetup.FromArmies(
            world.Content,
            seed,
            left.Culture,
            Blocks(left),
            right.Culture,
            Blocks(right),
            terrain,
            world.GeneralStatsFor(left),
            world.GeneralStatsFor(right),
            WeatherRules.Draw(seed, world.CurrentSeason?.Weather));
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
        for (int i = 0; i < battle.Squads.Count; i++)
        {
            Squad squad = battle.Squads[i];
            (squad.Side == 0 ? left : right).Add(squad.Survivors);
        }

        if (left.Count != squadsOnLeft)
        {
            throw new ArgumentException($"The battle fielded {left.Count} squads on the left, expected {squadsOnLeft}.", nameof(battle));
        }

        int winner = battle.Winner is 0 or 1 ? battle.Winner : BattleOutcome.Draw;
        if (!armyBOnLeft)
        {
            return new BattleOutcome(winner, left, right);
        }

        int byArmy = winner == BattleOutcome.Draw ? BattleOutcome.Draw : 1 - winner;
        return new BattleOutcome(byArmy, right, left);
    }

    /// <summary>
    /// Fights a pending battle with the battle AI on both sides, up to <paramref name="maxTicks"/>, and returns the
    /// result as the command the host submits. The battle seed comes from <see cref="SeedFor"/>, so every peer that
    /// fights it headless gets the same answer.
    /// </summary>
    public static BattleResultCommand FightHeadless(CampaignWorld world, PendingBattle battle, int maxTicks, int playerId, int sequence)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(battle);
        ulong seed = SeedFor(world.Seed, battle);
        bool bLeft = AssaultFromB(world, battle);
        BattleSetup setup = Setup(world, battle, seed, bLeft);
        BattleOutcome outcome = Fight(setup, seed, maxTicks, bLeft);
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
    /// Whether a battle fought without a player should put army B on the left: only when B is assaulting a manor whose
    /// ring is closed, since the besiegers always come from the left. Every other battle keeps A on the left.
    /// </summary>
    public static bool AssaultFromB(CampaignWorld world, PendingBattle battle)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(battle);
        return world.ManorSiegeOf(battle) is ManorSiege siege && siege.Attacker == battle.ArmyB;
    }

    private static BattleOutcome Fight(BattleSetup setup, ulong seed, int maxTicks, bool armyBOnLeft)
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
        }

        return Outcome(field, setup.Armies[0].Squads.Count, armyBOnLeft);
    }

    private static BattleResultCommand ResultCommand(CampaignWorld world, PendingBattle battle, BattleOutcome outcome, int playerId, int sequence) => new()
    {
        Tick = world.Tick,
        PlayerId = playerId,
        Sequence = sequence,
        BattleId = battle.Id,
        Winner = outcome.Winner,
        SurvivorsA = outcome.SurvivorsA,
        SurvivorsB = outcome.SurvivorsB,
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
