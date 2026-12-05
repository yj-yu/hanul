using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Battle;

namespace Hanul.Client;

public partial class BattleScene
{
    private readonly List<(General Officer, Button Button)> _officerButtons = new();
    private VBoxContainer? _officerRoster;
    private HBoxContainer? _officerRow;
    private Button? _officerFold;
    private BattleWorld? _officerWorld;
    private int _officerSide = -1;

    private Control BuildOfficerRoster()
    {
        var roster = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        roster.AddThemeConstantOverride("separation", 2);
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        row.AddThemeConstantOverride("separation", 1);
        Button fold = Widgets.Button(Loc.T("군단 장수") + "  ▸", Vector2.Zero, Vector2.Zero, small: true);
        fold.Alignment = HorizontalAlignment.Left;
        fold.Pressed += () =>
        {
            row.Visible = !row.Visible;
            fold.Text = Loc.T("군단 장수") + (row.Visible ? "  ▾" : "  ▸");
        };
        roster.AddChild(fold);
        roster.AddChild(row);
        _officerRoster = roster;
        _officerRow = row;
        _officerFold = fold;
        return roster;
    }

    private void UpdateOfficerRoster()
    {
        if (!_commandMode)
        {
            _officerRoster!.Hide();
            return;
        }

        if (!ReferenceEquals(_officerWorld, World) || _officerSide != LocalSide)
        {
            _officerWorld = World;
            _officerSide = LocalSide;
            _officerRow!.Hide();
            _officerFold!.Text = Loc.T("군단 장수") + "  ▸";
            foreach (var (_, button) in _officerButtons)
            {
                _officerRow.RemoveChild(button);
                button.QueueFree();
            }
            _officerButtons.Clear();

            foreach (General officer in World.Generals.Where(g => g.Side == LocalSide && g.FieldCorps > 0).OrderBy(g => g.FieldCorps))
            {
                var button = Widgets.Button(CorpsNumbers[officer.FieldCorps - 1], Vector2.Zero, Vector2.Zero, small: true);
                button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                button.TooltipText = Loc.F("{0}군단 장수 위치와 선봉 선택. Ctrl+클릭으로 선봉 추가.", officer.FieldCorps);
                button.Pressed += () => FocusFieldOfficer(officer);
                _officerRow.AddChild(button);
                _officerButtons.Add((officer, button));
            }
        }

        _officerRoster!.Visible = _officerButtons.Count > 0;
        if (!_officerRow!.Visible)
        {
            return;
        }

        foreach (var (officer, button) in _officerButtons)
        {
            Squad lead = World.Squads[officer.LeadSquadId];
            button.Disabled = !officer.IsAlive && !lead.IsFighting;
            button.Modulate = _selectedSquads.Contains(lead.Id) ? UiPalette.GoldHi
                : officer.IsAlive ? Colors.White : Colors.Gray;
        }
    }

    private void FocusFieldOfficer(General officer)
    {
        if (!_commandMode || !ReferenceEquals(_officerWorld, World))
        {
            return;
        }

        Squad lead = World.Squads[officer.LeadSquadId];
        EndBattleCameraDrag();
        _zoomAnchor = null;
        _commandCam = ToPixels(officer.IsAlive ? officer.Position : lead.Anchor);
        if (!Input.IsKeyPressed(Key.Ctrl))
        {
            _selectedSquads.Clear();
        }
        if (lead.IsFighting)
        {
            _selectedSquads.Add(lead.Id);
        }
        _lastOrder = Loc.F(lead.IsFighting ? "{0}군단 선봉 선택" : "{0}군단 장수에 시점 이동", officer.FieldCorps);
        GameAudio.Play("tick_001", -12f, 40);
    }
}
