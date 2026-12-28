using System;
using System.Collections.Generic;
using Godot;
using Hanul.Client.KeyMap;
using Hanul.Client.Ui;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private RoadTale? _roadTale;

    private bool CanReadOnRoad() =>
        _run is { HeroMode: true, Autoplay: false, AwaitingBattle: null, Hero.IsAlive: true }
        && !_focusGuideOpen && !CampaignOverlayOpen
        && (_fieldView is { Active: true, Visible: true, InteractionOpen: false, OnContact: false }
            || _townView is { CanOpenTownGuide: true } or { CanReadAtRest: true });
}

// The upper margin next to the existing lore notice stays outside the
// walking surface. Only the book link takes clicks. The road, including the
// space behind the subtitle, remains usable for orders and camera motion.
internal sealed partial class RoadTale : Control
{
    internal Func<bool>? CanRead;
    internal Func<bool>? ShowPassage;
    internal Func<bool>? Wide;
    internal event Action<int>? Read;
    private readonly Queue<int> _pending = new();
    private CampaignRun? _run;
    private Button? _heading;
    private Label? _words;
    private Panel? _caption;
    private int _current = -1;
    private double _left;
    private bool _showingPassage;
    private string _title = "";

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _heading = Widgets.Button("", new Vector2(240, 17), new Vector2(252, 14), small: true, padding: 1);
        _heading.FocusMode = FocusModeEnum.None;
        _heading.ClipText = true;
        _heading.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _heading.Icon = UiKit.Icon("book");
        _heading.Pressed += ReadNow;
        AddChild(_heading);
        _caption = new Panel { MouseFilter = MouseFilterEnum.Ignore };
        _caption.AddThemeStyleboxOverride("panel", UiTheme.Flat(new Color("#0b1423e8"), new Color("#997c4e"), 3));
        _words = Widgets.Text("", TextStyle.Body, new Vector2(9, 4), new Vector2(402, 0), UiPalette.Cream,
            HorizontalAlignment.Center);
        _words.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _caption.AddChild(_words);
        AddChild(_caption);
        Hide();
        SetProcess(false);
    }

    internal void Tell(CampaignRun run, int index)
    {
        _run = run;
        _pending.Enqueue(index);
        SetProcess(true);
    }

    internal void ReadNow()
    {
        if (!Visible || _current < 0 || CanRead?.Invoke() != true) return;
        int entry = _current;
        _current = -1;
        Hide();
        Read?.Invoke(entry);
    }

    public override void _Process(double delta)
    {
        if (CanRead?.Invoke() != true)
        {
            Hide();
            return;
        }
        if (_current < 0 || _left <= 0)
        {
            if (!_pending.TryDequeue(out _current))
            {
                _current = -1;
                Hide();
                SetProcess(false);
                return;
            }
            var run = _run!;
            var entry = run.World.SagaLog[_current];
            var beat = run.World.SagaBeats[entry.Beat];
            string who = beat.Scope switch
            {
                SagaScope.World => Loc.T("천추 이야기"),
                SagaScope.Court => run.FactionName(entry.Court),
                _ => run.PersonName(entry.Hero),
            };
            _showingPassage = false;
            _title = $"{who}    {beat.Names.Local()}";
            _heading!.Text = _title;
            string body = run.SagaText(_current);
            _heading.TooltipText = _title + "\n" + body;
            _words!.Text = body;
            _words.Size = new Vector2(402, 0);
            float height = _words.GetCombinedMinimumSize().Y + 9;
            _caption!.Size = new Vector2(420, height);
            _left = Math.Clamp(body.Length / (Loc.IsEnglish ? 16.0 : 8.0), 7, 22);
        }

        // At the gate signs take over the ground. Leave the title available
        // for reading, without covering a branch or a mustering soldier.
        bool wide = Wide?.Invoke() == true;
        _heading!.Position = wide ? new Vector2(240, 17) : new Vector2(12, 271);
        _caption!.Position = new Vector2(wide ? 110 : 48, (wide ? 292 : 232) - _caption.Size.Y);
        bool passage = ShowPassage?.Invoke() == true;
        if (passage != _showingPassage)
        {
            string key = Hotkeys.Caption("map.codex") + "   ";
            _heading!.Text = passage ? key + _title : _title;
            _showingPassage = passage;
        }
        _caption!.Visible = passage && _caption.Size.Y <= 66;
        Show();
        if (!_heading!.IsHovered()) _left -= delta;
    }
}
