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
        BattleSetup setup = Setup(world, battle, SeedFor(world.Seed, battle));
        return ResultCommand(world, battle, Fight(setup, maxTicks), playerId, sequence);
    }

    /// <summary>
    /// Fights several pending battles at once, one per core, and returns their result commands in the order given
    /// with sequences counting up from <paramref name="firstSequence"/>. The answers are exactly those of
    /// <see cref="FightHeadless"/> called one by one.
    /// </summary>
    public static IReadOnlyList<BattleResultCommand> FightAllHeadless(CampaignWorld world, IReadOnlyList<PendingBattle> battles, int maxTicks, int playerId, int firstSequence)
    {
        HeadlessBatch batch = HeadlessBatch.Prepare(world, battles, maxTicks);
        batch.Fight();
        return batch.Commands(world, playerId, firstSequence);
    }

    /// <summary>Plays a laid-out field to its end (or <paramref name="maxTicks"/>) with the battle AI on both sides.</summary>
    public static BattleOutcome Fight(BattleSetup setup, int maxTicks)
    {
        ArgumentNullException.ThrowIfNull(setup);
        var field = BattleWorld.Create(setup);
        var simulation = new Simulation<BattleWorld>(field);
        var commanders = new[] { new BattleAi(0, playerId: 0, setup.Seed ^ 0xA1), new BattleAi(1, playerId: 1, setup.Seed ^ 0xB2) };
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

        return Outcome(field, setup.Armies[0].Squads.Count);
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
    };

    private static List<(ContentId Unit, int Count)> Blocks(Army army)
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
/// Battles the AI fights on its own, split so the field can run off the map's thread: <see cref="Prepare"/> reads the
/// armies from the world (on the thread that steps it), <see cref="Fight"/> plays every field side by side and touches
/// nothing but its own fields and the read-only content, and <see cref="Commands"/> hands back the results in the
/// order the battles were given. The map must not step between <see cref="Prepare"/> and submitting the commands.
/// </summary>
public sealed class HeadlessBatch
{
    private readonly PendingBattle[] _battles;
    private readonly BattleSetup[] _setups;
    private readonly BattleOutcome?[] _outcomes;
    private readonly int _maxTicks;

    private HeadlessBatch(PendingBattle[] battles, BattleSetup[] setups, int maxTicks)
    {
        _battles = battles;
        _setups = setups;
        _outcomes = new BattleOutcome?[battles.Length];
        _maxTicks = maxTicks;
    }

    public IReadOnlyList<PendingBattle> Battles => _battles;

    public static HeadlessBatch Prepare(CampaignWorld world, IReadOnlyList<PendingBattle> battles, int maxTicks)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(battles);
        var list = new PendingBattle[battles.Count];
        var setups = new BattleSetup[battles.Count];
        for (int i = 0; i < battles.Count; i++)
        {
            list[i] = battles[i];
            setups[i] = CampaignBattles.Setup(world, battles[i], CampaignBattles.SeedFor(world.Seed, battles[i]));
        }

        return new HeadlessBatch(list, setups, maxTicks);
    }

    /// <summary>Plays every field to its end, one per core. Safe to call off the map's thread.</summary>
    public void Fight()
    {
        if (_setups.Length == 1)
        {
            _outcomes[0] = CampaignBattles.Fight(_setups[0], _maxTicks);
        }
        else if (_setups.Length > 1)
        {
            Parallel.For(0, _setups.Length, i => _outcomes[i] = CampaignBattles.Fight(_setups[i], _maxTicks));
        }
    }

    public IReadOnlyList<BattleResultCommand> Commands(CampaignWorld world, int playerId, int firstSequence)
    {
        ArgumentNullException.ThrowIfNull(world);
        var commands = new BattleResultCommand[_battles.Length];
        for (int i = 0; i < _battles.Length; i++)
        {
            BattleOutcome outcome = _outcomes[i] ?? throw new InvalidOperationException("The batch has not been fought yet.");
            commands[i] = CampaignBattles.ResultCommand(world, _battles[i], outcome, playerId, firstSequence + i);
        }

        return commands;
    }
}
