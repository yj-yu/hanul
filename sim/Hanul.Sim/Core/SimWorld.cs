using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Core;

/// <summary>
/// Base class for every simulated world (a battle, a world-map zone, a city). Rules for subclasses:
/// integer and <see cref="Numerics.Fix64"/> math only, randomness only from <see cref="Random"/>,
/// iteration in a fixed order (sorted ids, never dictionary order), and no wall-clock time.
/// </summary>
public abstract class SimWorld
{
    protected SimWorld(ulong seed)
    {
        Seed = seed;
        Random = new DeterministicRandom(seed);
    }

    public ulong Seed { get; }

    /// <summary>Number of completed steps. Commands scheduled for this tick run on the next <see cref="Advance"/>.</summary>
    public int Tick { get; private set; }

    public DeterministicRandom Random { get; private set; }

    /// <summary>
    /// Counts the moments the state may have changed (each <see cref="Advance"/> and each load), so read-only queries
    /// between two steps can be remembered for that stretch. Not part of the state: it is never hashed or saved.
    /// </summary>
    public int Revision { get; private set; }

    /// <summary>True while commands apply and the world steps: state is in flux and nothing read may be remembered.</summary>
    protected bool Advancing { get; private set; }

    /// <summary>Applies the given commands (already in execution order) and then steps the world once.</summary>
    public void Advance(IReadOnlyList<SimCommand> commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        Revision++;
        Advancing = true;
        try
        {
            for (int i = 0; i < commands.Count; i++)
            {
                SimCommand command = commands[i];
                if (command.Tick != Tick)
                {
                    throw new InvalidOperationException($"Command scheduled for tick {command.Tick} applied at tick {Tick}.");
                }

                Apply(command);
            }

            Step();
            Tick++;
        }
        finally
        {
            Advancing = false;
            Revision++;
        }
    }

    /// <summary>Tells remembered queries that the state changed outside a step (a test or tool editing it directly).</summary>
    public void Touch() => Revision++;

    /// <summary>Feeds all state that defines the world into the hasher, in a fixed order.</summary>
    public abstract void WriteHash(StateHasher hasher);

    /// <summary>Writes a full snapshot. Call <see cref="SaveHeader"/> first.</summary>
    public abstract void Save(SimWriter writer);

    /// <summary>Restores a snapshot written by <see cref="Save"/>. Call <see cref="LoadHeader"/> first.</summary>
    public abstract void Load(SimReader reader);

    protected abstract void Apply(SimCommand command);

    protected abstract void Step();

    protected void SaveHeader(SimWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteUInt64(Seed);
        writer.WriteInt32(Tick);
        RandomState state = Random.State;
        writer.WriteUInt64(state.S0);
        writer.WriteUInt64(state.S1);
        writer.WriteUInt64(state.S2);
        writer.WriteUInt64(state.S3);
    }

    protected void LoadHeader(SimReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        Revision++;
        ulong seed = reader.ReadUInt64();
        if (seed != Seed)
        {
            throw new InvalidDataException($"Snapshot seed {seed} does not match world seed {Seed}.");
        }

        Tick = reader.ReadInt32();
        ulong s0 = reader.ReadUInt64();
        ulong s1 = reader.ReadUInt64();
        ulong s2 = reader.ReadUInt64();
        ulong s3 = reader.ReadUInt64();
        Random = DeterministicRandom.FromState(new RandomState(s0, s1, s2, s3));
    }
}
