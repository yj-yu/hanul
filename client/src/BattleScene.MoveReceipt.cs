using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client;

public partial class BattleScene
{
    private readonly HashSet<int> _moveReceiptBlocked = new();
    private readonly HashSet<int> _moveReceiptSelection = new();
    private string? _moveReceiptMessage;
    private Button? _selectBlockedMarch;

    private Button BuildMoveReceipt()
    {
        var select = HotkeyButtons.Make(string.Empty);
        select.Name = "SelectBlockedMarchSquads";
        select.Visible = false;
        select.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        select.TooltipText = Loc.T("직전 이동에서 길을 찾지 못한 부대만 고릅니다.");
        select.Pressed += () =>
        {
            UpdateMoveReceipt();
            if (!select.Visible)
            {
                return;
            }

            _swallowLeft = true;
            _selectedSquads.Clear();
            _selectedSquads.UnionWith(_moveReceiptBlocked);
            _lastOrder = SquadCountLabel(_selectedSquads.Count);
            ClearMoveReceipt();
            UpdateOrderBar();
        };
        _selectBlockedMarch = select;
        return select;
    }

    private void ShowMoveReceipt(string message, IReadOnlyList<int> blocked)
    {
        _lastOrder = message;
        ClearMoveReceipt();
        if (blocked.Count == 0)
        {
            return;
        }

        _moveReceiptBlocked.UnionWith(blocked);
        _moveReceiptSelection.UnionWith(_selectedSquads);
        _moveReceiptMessage = message;
    }

    private void UpdateMoveReceipt()
    {
        if (_moveReceiptMessage is not { } message)
        {
            return;
        }

        if (_session is not { Ready: true, AcceptsInput: true } || World.IsOver || MoveTargeting
            || _lastOrder != message || !_moveReceiptSelection.SetEquals(_selectedSquads))
        {
            ClearMoveReceipt();
            return;
        }

        _moveReceiptBlocked.RemoveWhere(id => (uint)id >= (uint)World.Squads.Count
            || World.Squads[id].Side != LocalSide || !World.Squads[id].IsFighting);
        if (_moveReceiptBlocked.Count == 0)
        {
            ClearMoveReceipt();
            return;
        }

        if (_selectBlockedMarch is { } button)
        {
            button.Visible = _selectedSquads.Count > _moveReceiptBlocked.Count;
            if (button.Visible)
            {
                button.Text = Loc.F("길이 막힌 부대 {0}개만 선택", _moveReceiptBlocked.Count);
            }
        }
    }

    private void ClearMoveReceipt()
    {
        _moveReceiptMessage = null;
        _moveReceiptBlocked.Clear();
        _moveReceiptSelection.Clear();
        _selectBlockedMarch?.Hide();
    }
}
