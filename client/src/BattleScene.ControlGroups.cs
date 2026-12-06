using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Battle;

namespace Hanul.Client;

public partial class BattleScene
{
    private readonly int[]?[] _battleGroups = new int[9][];
    private readonly Button[] _battleGroupSlots = new Button[9];
    private HBoxContainer? _battleGroupBar;
    private Button? _saveBattleGroup;
    private bool _pickingBattleGroup;
    private int _lastRecalledBattleGroup = -1;
    private ulong _lastBattleGroupRecallAt;
    private const ulong BattleGroupFocusIntervalMs = 450;

    private Control BuildBattleGroupBar()
    {
        var bar = new HBoxContainer { Name = "BattleGroupBar", Alignment = BoxContainer.AlignmentMode.End,
            MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        bar.AddThemeConstantOverride("separation", 3);
        _battleGroupBar = bar;
        _saveBattleGroup = HotkeyButtons.Make(Loc.T("그룹 저장"), keyCaption: "Ctrl+1–9");
        _saveBattleGroup.Name = "SaveBattleGroup";
        _saveBattleGroup.ToggleMode = true;
        _saveBattleGroup.TooltipText = Loc.T("슬롯을 골라 현재 부대를 저장합니다. Ctrl+1~9로 바로 저장할 수 있습니다.");
        _saveBattleGroup.Pressed += () =>
        {
            _pickingBattleGroup = !_pickingBattleGroup;
            UpdateOrderBar();
        };
        bar.AddChild(_saveBattleGroup);
        for (int i = 0; i < _battleGroupSlots.Length; i++)
        {
            int slot = i;
            Button button = HotkeyButtons.Make((slot + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
            button.Name = $"BattleGroup{slot + 1}";
            button.ToggleMode = true;
            button.Pressed += () =>
            {
                if (_pickingBattleGroup || _battleGroups[slot] is null)
                    SaveBattleGroup(slot);
                else
                    RecallBattleGroup(slot, Input.IsKeyPressed(Key.Shift));
                UpdateOrderBar();
            };
            button.GuiInput += input =>
            {
                if (input is InputEventMouseButton { ButtonIndex: MouseButton.Right })
                {
                    if (input.IsPressed())
                    {
                        SaveBattleGroup(slot);
                        UpdateOrderBar();
                    }
                    button.AcceptEvent();
                }
            };
            _battleGroupSlots[i] = button;
            bar.AddChild(button);
        }
        return bar;
    }

    private void UpdateBattleGroups(int fighting)
    {
        if (_battleGroupBar is null)
            return;

        bool available = _commandMode && _session is { Ready: true, AcceptsInput: true } && !World.IsOver;
        _battleGroupBar.Visible = available;
        if (!available || fighting == 0)
            CancelBattleGroupPick();
        if (!available)
            return;

        _saveBattleGroup!.Disabled = fighting == 0;
        _saveBattleGroup.SetPressedNoSignal(_pickingBattleGroup);
        _saveBattleGroup.Text = _pickingBattleGroup ? Loc.T("슬롯 선택") : Loc.T("그룹 저장");
        for (int slot = 0; slot < _battleGroupSlots.Length; slot++)
        {
            int count = 0;
            int included = 0;
            if (_battleGroups[slot] is { } group)
            {
                foreach (int id in group)
                {
                    if (IsRecallableSquad(id))
                    {
                        count++;
                        if (_selectedSquads.Contains(id))
                            included++;
                    }
                }
                if (count == 0)
                    _battleGroups[slot] = null;
            }

            Button button = _battleGroupSlots[slot];
            button.Disabled = count == 0 && fighting == 0;
            button.SetPressedNoSignal(!_pickingBattleGroup && included > 0 && included == count && fighting == count);
            string label = count > 0 ? $"{slot + 1}  {count}" : $"{slot + 1}";
            if (button.Text != label || button.TooltipText.Length == 0)
            {
                button.Text = label;
                button.TooltipText = count > 0
                    ? Loc.F("그룹 {0}, {1}개 부대. 클릭하거나 숫자 키로 선택. 두 번 누르면 그룹 위치 보기. 우클릭하거나 Ctrl과 함께 눌러 덮어씁니다.", slot + 1, count)
                    : Loc.F("빈 그룹 {0}. 부대를 고른 상태에서 클릭하거나 Ctrl과 함께 숫자 키를 눌러 저장합니다.", slot + 1);
            }
        }
    }

    private bool CancelBattleGroupPick()
    {
        bool wasPicking = _pickingBattleGroup;
        _pickingBattleGroup = false;
        return wasPicking;
    }

    private bool IsRecallableSquad(int id) => (uint)id < (uint)World.Squads.Count
        && World.Squads[id] is { IsFighting: true } squad && squad.Side == LocalSide;

    private void SaveBattleGroup(int slot)
    {
        int[] selected = OwnSelected().Select(squad => squad.Id).ToArray();
        if (selected.Length > 0)
        {
            _battleGroups[slot] = selected;
            _lastRecalledBattleGroup = -1;
            CancelBattleGroupPick();
            _lastOrder = Loc.F("{0}번 부대 지정", slot + 1);
        }
    }

    private void RecallBattleGroup(int slot, bool add)
    {
        if (_battleGroups[slot] is not { } group)
            return;

        ulong now = Time.GetTicksMsec();
        bool focus = !add && _lastRecalledBattleGroup == slot
            && now - _lastBattleGroupRecallAt <= BattleGroupFocusIntervalMs
            && _selectedSquads.SetEquals(group.Where(IsRecallableSquad));
        _lastRecalledBattleGroup = add || focus ? -1 : slot;
        _lastBattleGroupRecallAt = now;
        if (!add)
            _selectedSquads.Clear();

        Vector2 centre = Vector2.Zero;
        int count = 0;
        foreach (int id in group)
        {
            if (!IsRecallableSquad(id))
                continue;

            _selectedSquads.Add(id);
            if (focus)
            {
                centre += SquadInspectionPoint(World.Squads[id]);
                count++;
            }
        }

        if (count > 0)
        {
            CancelChangedMoveTarget();
            if (!MoveTargeting)
                InspectBattlePoint(centre / count);
        }
        _lastOrder = SquadCountLabel(_selectedSquads.Count);
    }

    private bool HandleBattleGroupKey(InputEventKey key)
    {
        int slot = (int)key.Keycode - (int)Key.Key1;
        if (!_commandMode || (uint)slot >= _battleGroups.Length || key.AltPressed || key.MetaPressed)
            return false;

        if (key.CtrlPressed || _pickingBattleGroup)
            SaveBattleGroup(slot);
        else if (_battleGroups[slot] is not null)
            RecallBattleGroup(slot, key.ShiftPressed);
        else
            return false;

        UpdateOrderBar();
        return true;
    }
}
