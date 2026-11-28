using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Tests;

/// <summary>
/// Minimal world used to exercise the core loop: entities drift with a velocity plus random jitter
/// inside a wrapping square. It is intentionally tiny; real battle rules live in later sprints.
/// </summary>
internal sealed class TestWorld : SimWorld
{
    private static readonly Fix64 Size = Fix64.FromInt(100);
    private static readonly Fix64 Jitter = Fix64.FromFraction(1, 100);

    private FixVec2[] _positions;
    private FixVec2[] _velocities;

    public TestWorld(ulong seed, int entityCount)
        : base(seed)
    {
        _positions = new FixVec2[entityCount];
        _velocities = new FixVec2[entityCount];
        for (int i = 0; i < entityCount; i++)
        {
            _positions[i] = new FixVec2(Random.NextFix64(Fix64.Zero, Size), Random.NextFix64(Fix64.Zero, Size));
        }
    }

    public int EntityCount => _positions.Length;

    public FixVec2 PositionOf(int entityId) => _positions[entityId];

    public override void WriteHash(StateHasher hasher)
    {
        hasher.Add(_positions.Length);
        for (int i = 0; i < _positions.Length; i++)
        {
            hasher.Add(_positions[i]);
            hasher.Add(_velocities[i]);
        }
    }

    public override void Save(SimWriter writer)
    {
        SaveHeader(writer);
        writer.WriteInt32(_positions.Length);
        for (int i = 0; i < _positions.Length; i++)
        {
            writer.WriteFixVec2(_positions[i]);
            writer.WriteFixVec2(_velocities[i]);
        }
    }

    public override void Load(SimReader reader)
    {
        LoadHeader(reader);
        int count = reader.ReadInt32();
        _positions = new FixVec2[count];
        _velocities = new FixVec2[count];
        for (int i = 0; i < count; i++)
        {
            _positions[i] = reader.ReadFixVec2();
            _velocities[i] = reader.ReadFixVec2();
        }
    }

    protected override void Apply(SimCommand command)
    {
        if (command is MoveCommand move)
        {
            _velocities[move.EntityId] = move.Velocity;
        }
    }

    protected override void Step()
    {
        for (int i = 0; i < _positions.Length; i++)
        {
            var jitter = new FixVec2(Random.NextFix64(-Jitter, Jitter), Random.NextFix64(-Jitter, Jitter));
            FixVec2 next = _positions[i] + _velocities[i] + jitter;
            _positions[i] = new FixVec2(Wrap(next.X), Wrap(next.Y));
        }
    }

    private static Fix64 Wrap(Fix64 value)
    {
        Fix64 r = value % Size;
        return r < Fix64.Zero ? r + Size : r;
    }

    public sealed record MoveCommand : SimCommand
    {
        public required int EntityId { get; init; }

        public required FixVec2 Velocity { get; init; }
    }
}
