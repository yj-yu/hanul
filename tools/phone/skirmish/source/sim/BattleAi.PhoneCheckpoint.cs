using Hanul.Sim.Core;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Battle.Ai;

/// <summary>Only the phone's field battle uses this checkpoint. Siege plans and caches for the current
/// decision are not portable between battles. Route buffers are recomputed by the next AI call.</summary>
public sealed partial class BattleAi
{
    public void SaveFieldCommander(SimWriter writer)
    {
        RandomState state = _random.State;
        writer.WriteUInt64(state.S0);
        writer.WriteUInt64(state.S1);
        writer.WriteUInt64(state.S2);
        writer.WriteUInt64(state.S3);
        writer.WriteInt32(_sequence);
        writer.WriteInt32(_reserveId);
        writer.WriteBool(_reserveReleased);
        foreach (Dictionary<int, int> orders in new[] { _firstOrderTick, _feignUntil, _regrouping })
        {
            writer.WriteInt32(orders.Count);
            foreach ((int id, int tick) in orders.OrderBy(item => item.Key))
            {
                writer.WriteInt32(id);
                writer.WriteInt32(tick);
            }
        }

        writer.WriteInt32(_hasWithdrawn.Count);
        foreach (int id in _hasWithdrawn.Order())
        {
            writer.WriteInt32(id);
        }

        writer.WriteBool(_reserveScreen.HasValue);
        if (_reserveScreen is { } screen)
        {
            writer.WriteInt32(screen.HorseId);
            writer.WriteInt32(screen.GuardedId);
            writer.WriteFixVec2(screen.Home);
            writer.WriteFixVec2(screen.Post);
            writer.WriteInt32(screen.SeenAt);
        }
    }

    public BattleAi(int side, int playerId, SimReader reader, int squads)
    {
        _side = side;
        _playerId = playerId;
        _random = DeterministicRandom.FromState(new RandomState(
            reader.ReadUInt64(), reader.ReadUInt64(), reader.ReadUInt64(), reader.ReadUInt64()));
        _sequence = reader.ReadInt32();
        _reserveId = reader.ReadInt32();
        _reserveReleased = reader.ReadBool();
        if (_reserveId < -2 || _reserveId >= squads || _sequence < 0)
        {
            throw new InvalidDataException("Field plan is not for this skirmish.");
        }

        int ReadBounded(int max)
        {
            int value = reader.ReadInt32();
            return value >= 0 && value <= max ? value : throw new InvalidDataException("Unknown squad.");
        }

        foreach (Dictionary<int, int> orders in new[] { _firstOrderTick, _feignUntil, _regrouping })
        {
            int count = ReadBounded(squads);
            for (int i = 0; i < count; i++)
            {
                orders.Add(ReadBounded(squads - 1), reader.ReadInt32());
            }
        }

        int withdrawn = ReadBounded(squads);
        for (int i = 0; i < withdrawn; i++)
        {
            _hasWithdrawn.Add(ReadBounded(squads - 1));
        }

        if (reader.ReadBool())
        {
            _reserveScreen = new ReserveScreen(ReadBounded(squads - 1), ReadBounded(squads - 1),
                reader.ReadFixVec2(), reader.ReadFixVec2(), reader.ReadInt32());
        }
    }
}
