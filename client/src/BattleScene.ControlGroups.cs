using Godot;
using Hanul.Sim.Battle;

namespace Hanul.Client;

public partial class BattleScene
{
    private readonly int[]?[] _battleGroups = new int[9][];

    private bool HandleBattleGroupKey(InputEventKey key)
    {
        int slot = (int)key.Keycode - (int)Key.Key1;
        if (!_commandMode || (uint)slot >= _battleGroups.Length || key.AltPressed || key.MetaPressed)
        {
            return false;
        }

        if (key.CtrlPressed)
        {
            int[] selected = OwnSelected().Select(squad => squad.Id).Order().ToArray();
            if (selected.Length > 0)
            {
                _battleGroups[slot] = selected;
                _lastOrder = Loc.F("{0}번 부대 지정", slot + 1);
            }
            return true;
        }

        if (_battleGroups[slot] is not { } group)
        {
            return false;
        }

        if (!key.ShiftPressed)
        {
            _selectedSquads.Clear();
        }

        foreach (int id in group)
        {
            Squad squad = World.Squads[id];
            if (squad.Side == LocalSide && squad.IsFighting)
            {
                _selectedSquads.Add(id);
            }
        }
        _lastOrder = SquadCountLabel(_selectedSquads.Count);
        return true;
    }
}

