using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    // Omit the whole extension (including its tag) when no general has observed a withdrawal.
    private SimWriter? PassCommandBlock()
    {
        if (_passCommands.Count == 0)
            return null;

        var block = new SimWriter();
        foreach (var p in _passCommands)
        {
            block.WriteInt32(p.Battle);
            block.WriteInt32(p.Winner);
            block.WriteInt32(p.General);
            block.WriteInt32(p.Loser);
            block.WriteInt32(p.Commander);
            block.WriteInt32(p.Region);
            block.WriteInt32(p.Refuge);
            block.WriteInt32(p.Started);
            block.WriteInt32(p.Until);
            block.WriteInt32(p.Returning);
            block.WriteInt32((int)p.Order);
            block.WriteInt32((int)p.Reason);
            block.WriteInt32(p.Grain);
            block.WriteInt32((int)p.Finish);
            block.WriteInt32(p.Opponent);
            block.WriteInt32(p.Opposed);
            block.WriteInt32(p.Clash);
            block.WriteInt32(p.Remaining);
            block.WriteInt32(p.AtGate ? 1 : 0);
        }
        return block;
    }

    private void LoadPassCommands(SimReader reader)
    {
        _passCommands.Clear();
        if (!reader.TryReadTag(PassCommandTag))
            return;
        var input = new SimReader(reader.ReadBytes());
        const int size = 19 * sizeof(int);
        if (input.Remaining == 0 || input.Remaining % size != 0 || input.Remaining / size > _nextBattleId)
            throw new InvalidDataException("Invalid pass ledger size.");

        var battles = new HashSet<int>();
        var active = new HashSet<int>();
        while (!input.EndOfData)
        {
            int Read() => input.ReadInt32();
            var p = new PassCommand(Read(), Read(), Read(), Read(), Read(), Read(), Read(), Read(), Read(), Read(),
                (PassOrder)Read(), (PassReason)Read(), Read(), (PassFinish)Read(), Read(), Read(), Read(), Read(),
                Read() switch { 0 => false, 1 => true, _ => throw new InvalidDataException("Invalid gate flag.") });
            bool deciding = p.Order == PassOrder.Deciding;
            if (!Enum.IsDefined(p.Order) || !Enum.IsDefined(p.Reason) || !Enum.IsDefined(p.Finish)
                || !battles.Add(p.Battle) || (uint)p.Battle >= _nextBattleId
                || ArmyById(p.Winner) is not { } army || ArmyById(p.Loser) is null || p.Winner == p.Loser
                || CharacterById(p.General) is null || CharacterById(p.Commander) is null || p.General == p.Commander
                || (uint)p.Region >= _regions.Length || (uint)p.Refuge >= _regions.Length
                || !IsLinked(p.Region, p.Refuge) || p.Region == p.Refuge || IsSea(p.Region) || IsSea(p.Refuge)
                || p.Started < 0 || p.Started > Tick || Tick - p.Started >= PassMemoryTicks || p.Returning <= 0
                || (p.Grain != 0 && p.Grain != p.Returning) || p.Until <= p.Started
                || (deciding != (p.Reason == PassReason.None)) || (deciding && p.Finish != PassFinish.None)
                || (deciding ? p.Until - p.Started != TicksPerHour + 2
                    : p.Until - p.Started - TicksPerDay is < 0 or > TicksPerHour + 1)
                || (p.AtGate && (p.Order != PassOrder.Hold || p.Clash < 0))
                || (p.Finish is PassFinish.Lost or PassFinish.Clash && p.Clash < 0)
                || (p.Clash == -1 ? p.Opponent != -1 || p.Opposed != 0 || p.Remaining != -1
                    : p.Clash < 0 || p.Clash >= _nextBattleId || p.Clash == p.Battle || p.Remaining < -1
                        || p.Opponent == p.Winner || ArmyById(p.Opponent) is null || p.Opposed < 1)
                || (p.Active && (p.Until <= Tick || !active.Add(p.Winner) || !army.IsAlive || army.General != p.General)))
                throw new InvalidDataException("Invalid pass command.");
            _passCommands.Add(p);
        }
    }
}
