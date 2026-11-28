using Hanul.Sim.Hashing;

namespace Hanul.Sim.Core;

/// <summary>
/// Drives a <see cref="SimWorld"/>: queues commands, advances one tick at a time and records the state hash
/// after every tick. Servers, clients and replay checkers all run exactly this loop.
/// </summary>
public sealed class Simulation<TWorld>
    where TWorld : SimWorld
{
    private readonly StateHasher _hasher = new();

    public Simulation(TWorld world)
    {
        World = world ?? throw new ArgumentNullException(nameof(world));
    }

    public TWorld World { get; }

    public CommandQueue Commands { get; } = new();

    /// <summary>Hash of the world after the most recent <see cref="Step"/>; zero before the first step.</summary>
    public ulong LastHash { get; private set; }

    /// <summary>Commands executed by the most recent <see cref="Step"/>, in execution order.</summary>
    public IReadOnlyList<SimCommand> LastCommands { get; private set; } = Array.Empty<SimCommand>();

    /// <summary>Schedules a command. Commands for a tick that already ran are rejected.</summary>
    public void Submit(SimCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.Tick < World.Tick)
        {
            throw new InvalidOperationException(
                $"Command for tick {command.Tick} arrived after the world reached tick {World.Tick}.");
        }

        Commands.Enqueue(command);
    }

    /// <summary>Runs one tick and returns the resulting state hash.</summary>
    public ulong Step()
    {
        List<SimCommand> due = Commands.Drain(World.Tick);
        World.Advance(due);
        LastCommands = due;

        _hasher.Reset();
        _hasher.Add(World.Tick);
        World.WriteHash(_hasher);
        LastHash = _hasher.Finish();
        return LastHash;
    }

    public void Run(int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            Step();
        }
    }
}
