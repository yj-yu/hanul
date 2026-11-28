using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public class DeterminismTests
{
    private const ulong Seed = 0xC0FFEE;
    private const int Entities = 64;
    private const int Ticks = 400;

    [Fact]
    public void IdenticalInputsProduceIdenticalHashSequences()
    {
        List<ulong> a = RunWithCommands(CommandsInOrder());
        List<ulong> b = RunWithCommands(CommandsInOrder());
        Assert.Equal(a, b);
        Assert.Equal(Ticks, a.Count);
    }

    [Fact]
    public void CommandArrivalOrderDoesNotMatter()
    {
        List<ulong> ordered = RunWithCommands(CommandsInOrder());
        List<SimCommand> reversed = CommandsInOrder();
        reversed.Reverse();
        List<ulong> shuffled = RunWithCommands(reversed);
        Assert.Equal(ordered, shuffled);
    }

    [Fact]
    public void ChangingOneCommandIsDetectedAtTheRightTick()
    {
        List<SimCommand> mutated = CommandsInOrder();
        int index = mutated.FindIndex(c => c.Tick == 200);
        var original = (TestWorld.MoveCommand)mutated[index];
        mutated[index] = original with { Velocity = original.Velocity + FixVec2.UnitX };

        var baseline = new ReplayLog(Seed, "test");
        baseline.TickHashes.AddRange(RunWithCommands(CommandsInOrder()));
        var changed = new ReplayLog(Seed, "test");
        changed.TickHashes.AddRange(RunWithCommands(mutated));

        Assert.Equal(200, baseline.FirstDivergence(changed));
        Assert.Equal(-1, baseline.FirstDivergence(baseline));
    }

    [Fact]
    public void SnapshotRestoreContinuesIdentically()
    {
        var reference = new Simulation<TestWorld>(new TestWorld(Seed, Entities));
        var resumed = new Simulation<TestWorld>(new TestWorld(Seed, Entities));
        foreach (SimCommand command in CommandsInOrder())
        {
            reference.Submit(command);
        }

        reference.Run(150);

        var writer = new SimWriter();
        reference.World.Save(writer);
        resumed.World.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(150, resumed.World.Tick);

        foreach (SimCommand command in CommandsInOrder().Where(c => c.Tick >= 150))
        {
            resumed.Submit(command);
        }

        for (int tick = 150; tick < Ticks; tick++)
        {
            Assert.Equal(reference.Step(), resumed.Step());
        }
    }

    [Fact]
    public void LateAndDuplicateCommandsAreRejected()
    {
        var sim = new Simulation<TestWorld>(new TestWorld(Seed, 4));
        sim.Run(10);

        var late = new TestWorld.MoveCommand { Tick = 5, PlayerId = 1, Sequence = 0, EntityId = 0, Velocity = FixVec2.UnitX };
        Assert.Throws<InvalidOperationException>(() => sim.Submit(late));

        var first = new TestWorld.MoveCommand { Tick = 12, PlayerId = 1, Sequence = 0, EntityId = 0, Velocity = FixVec2.UnitX };
        var duplicateKey = new TestWorld.MoveCommand { Tick = 12, PlayerId = 1, Sequence = 0, EntityId = 1, Velocity = FixVec2.UnitY };
        sim.Submit(first);
        Assert.Throws<InvalidOperationException>(() => sim.Submit(duplicateKey));
    }

    [Fact]
    public void CommandQueueOrdersByTickPlayerThenSequence()
    {
        var queue = new CommandQueue();
        queue.Enqueue(Cmd(tick: 3, player: 2, sequence: 0, entity: 0));
        queue.Enqueue(Cmd(tick: 3, player: 1, sequence: 1, entity: 1));
        queue.Enqueue(Cmd(tick: 3, player: 1, sequence: 0, entity: 2));
        queue.Enqueue(Cmd(tick: 4, player: 0, sequence: 0, entity: 3));

        Assert.Equal(3, queue.NextTick);
        List<SimCommand> due = queue.Drain(3);
        Assert.Equal(new[] { 2, 1, 0 }, due.Cast<TestWorld.MoveCommand>().Select(c => c.EntityId).ToArray());
        Assert.Equal(1, queue.Count);
        Assert.Empty(queue.Drain(2));
        Assert.Throws<InvalidOperationException>(() => queue.Drain(5));
    }

    private static List<ulong> RunWithCommands(List<SimCommand> commands)
    {
        var sim = new Simulation<TestWorld>(new TestWorld(Seed, Entities));
        foreach (SimCommand command in commands)
        {
            sim.Submit(command);
        }

        var hashes = new List<ulong>(Ticks);
        for (int i = 0; i < Ticks; i++)
        {
            hashes.Add(sim.Step());
        }

        return hashes;
    }

    private static List<SimCommand> CommandsInOrder()
    {
        var commands = new List<SimCommand>();
        var rng = new DeterministicRandom(777);
        for (int tick = 0; tick < Ticks; tick += 5)
        {
            for (int player = 0; player < 4; player++)
            {
                int entity = rng.NextInt(Entities);
                var velocity = new FixVec2(rng.NextFix64(Fix64.MinusOne, Fix64.One), rng.NextFix64(Fix64.MinusOne, Fix64.One));
                commands.Add(new TestWorld.MoveCommand
                {
                    Tick = tick,
                    PlayerId = player,
                    Sequence = 0,
                    EntityId = entity,
                    Velocity = velocity,
                });
            }
        }

        return commands;
    }

    private static TestWorld.MoveCommand Cmd(int tick, int player, int sequence, int entity) => new()
    {
        Tick = tick,
        PlayerId = player,
        Sequence = sequence,
        EntityId = entity,
        Velocity = FixVec2.Zero,
    };
}
