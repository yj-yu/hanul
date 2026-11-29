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

    /// <summary>
    /// Hash of the world after the most recent <see cref="Step"/> or <see cref="Advance"/>; zero before the first step.
    /// After <see cref="Advance"/> it is worked out when first read.
    /// </summary>
    public ulong LastHash
    {
        get
        {
            if (_hashStale)
            {
                _lastHash = HashNow();
                _hashStale = false;
            }

            return _lastHash;
        }
    }

    private ulong _lastHash;
    private bool _hashStale;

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
        Advance();
        return LastHash;
    }

    /// <summary>
    /// Runs one tick without hashing it. For single-player loops that do not compare hashes every tick (the campaign
    /// map hashes three hundred regions and every living person); lockstep peers use <see cref="Step"/>.
    /// </summary>
    public void Advance()
    {
        List<SimCommand> due = Commands.Drain(World.Tick);
        World.Advance(due);
        LastCommands = due;
        _hashStale = true;
    }

    private ulong HashNow()
    {
        _hasher.Reset();
        _hasher.Add(World.Tick);
        World.WriteHash(_hasher);
        return _hasher.Finish();
    }

    public void Run(int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            Step();
        }
    }
}
