using Godot;

namespace Hanul.Client.Ui;

/// <summary>
/// The Esc menu: pauses the game tree and offers resume, save, load, back to the title and quit. Saving and loading
/// open a list of the slots. Leaving asks once more, since anything not saved is lost. Screens hand it callbacks;
/// one without saving (a battle) passes none and the entry is greyed out.
/// </summary>
public sealed partial class GameMenu : CanvasLayer
{
    private const int Width = 640;
    private const int Height = 360;
    private const float PanelWidth = 300;

    private enum Page
    {
        Main,
        Save,
        Load,
        Options,
        Keys,
        Pad,
        Time,
        DemoEnd,
    }

    private Control? _root;
    private Panel? _panel;
    private Label? _heading;
    private Label? _footnote;
    private Label? _toast;
    private VBoxContainer? _list;
    private ScrollContainer? _scroll;
    private Page _page;
    private string? _armed;
    private readonly List<Button> _buttons = new();
    private readonly HashSet<Button> _primary = new();
    private readonly Dictionary<Button, (Func<string> Text, Action<int> Change)> _options = new();
    private int _selected;
    private readonly List<GeneralKey> _capture = new();

    /// <summary>Writes the game into a slot and returns an error message, or null when it worked. Null hides saving.</summary>
    public Func<string, string?>? SaveTo { get; set; }

    /// <summary>Opens a slot; the screen changes scene on success. Returns an error message, or null when it worked.</summary>
    public Func<string, string?>? LoadFrom { get; set; }

    /// <summary>Line under the heading, such as the scenario and the date.</summary>
    public string Caption { get; set; } = string.Empty;

    public bool IsOpen => _root is { Visible: true };

    /// <summary>The title screen opens only the load list: backing out of it closes the menu instead of showing the pause page.</summary>
    public bool LoadOnly { get; set; }

    /// <summary>False for screenshot tooling, which needs the scene to keep drawing frames behind the menu.</summary>
    public bool PauseTree { get; set; } = true;

    public override void _Ready()
    {
        Layer = 90;
        ProcessMode = ProcessModeEnum.Always;
        _root = new Control { Size = new Vector2(Width, Height), MouseFilter = Control.MouseFilterEnum.Stop, Visible = false };
        AddChild(_root);
        _root.AddChild(new ColorRect { Size = new Vector2(Width, Height), Color = new Color(UiPalette.Void, 0.72f), MouseFilter = Control.MouseFilterEnum.Ignore });
        _panel = Widgets.Panel("panel", new Vector2((Width - PanelWidth) / 2f, 20), new Vector2(PanelWidth, 318));
        _panel.PivotOffset = _panel.Size / 2f;
        _root.AddChild(_panel);
        _heading = Widgets.Text(string.Empty, TextStyle.Title, new Vector2(0, 10), new Vector2(PanelWidth, 20), UiPalette.GoldHi, HorizontalAlignment.Center);
        _panel.AddChild(_heading);
        // The rows scroll when a page holds more than fit (settings, key bindings); the selected row is kept in view.
        _scroll = new ScrollContainer
        {
            Position = new Vector2(16, 44),
            Size = new Vector2(PanelWidth - 26, 248),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            ProcessMode = ProcessModeEnum.Always,
        };
        _panel.AddChild(_scroll);
        _list = new VBoxContainer { CustomMinimumSize = new Vector2(PanelWidth - 32, 0) };
        _list.AddThemeConstantOverride("separation", 3);
        _scroll.AddChild(_list);
        _footnote = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(12, 298), new Vector2(PanelWidth - 24, 14), align: HorizontalAlignment.Center);
        _footnote.ClipText = true;
        _panel.AddChild(_footnote);
        _toast = Widgets.Text(string.Empty, TextStyle.Overlay, new Vector2(0, 336), new Vector2(Width, 14), UiPalette.GoldHi, HorizontalAlignment.Center);
        _root.AddChild(_toast);
    }

    public void Open(bool toLoad = false, bool toSave = false)
    {
        if (_root is null)
        {
            return;
        }

        _root.Visible = true;
        GetTree().Paused = PauseTree;
        GameAudio.Play("bookOpen", -8f, 60);
        Show(toLoad ? Page.Load : toSave ? Page.Save : Page.Main);
        if (_panel is not null)
        {
            UiFx.PopIn(_panel);
        }
    }

    public void Close()
    {
        if (_root is null || !_root.Visible)
        {
            return;
        }

        _root.Visible = false;
        GetTree().Paused = false;
        GameAudio.Play("bookClose", -8f, 60);
    }

    /// <summary>Shows a short line at the bottom of the screen even when the menu is shut (the quick save uses it).</summary>
    public void Toast(string text, bool bad = false)
    {
        if (_toast is null || _root is null)
        {
            return;
        }

        bool wasOpen = _root.Visible;
        _root.Visible = true;
        _toast.Text = text;
        _toast.AddThemeColorOverride("font_color", bad ? UiPalette.Vermilion : UiPalette.GoldHi);
        _toast.Modulate = Colors.White;
        if (!wasOpen)
        {
            // Show only the toast: hide the dim and the panel while the game goes on underneath.
            _root.MouseFilter = Control.MouseFilterEnum.Ignore;
            foreach (Node child in _root.GetChildren())
            {
                if (child is CanvasItem item && child != _toast)
                {
                    item.Visible = false;
                }
            }
        }

        Tween tween = _toast.CreateTween();
        tween.TweenInterval(1.6);
        tween.TweenProperty(_toast, "modulate:a", 0f, 0.6);
        if (!wasOpen)
        {
            tween.TweenCallback(Callable.From(() =>
            {
                if (GetTree().Paused)
                {
                    return;
                }

                _root.Visible = false;
                _root.MouseFilter = Control.MouseFilterEnum.Stop;
                foreach (Node child in _root.GetChildren())
                {
                    if (child is CanvasItem item)
                    {
                        item.Visible = true;
                    }
                }
            }));
        }
    }

    /// <summary>Takes the screen's key presses while the menu is open; returns whether the key was used.</summary>
    public bool HandleKey(InputEventKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!IsOpen || !key.Pressed || key.Echo)
        {
            return false;
        }

        if (_capture.Count > 0)
        {
            CaptureKey(key.Keycode);
            return true;
        }

        switch (key.Keycode)
        {
            case Key.Escape when _page == Page.DemoEnd:
                break;
            case Key.Escape:
                if (_page == Page.Main || LoadOnly)
                {
                    Close();
                }
                else
                {
                    Show(Page.Main);
                }

                break;
            case Key.Left or Key.A when _page == Page.Options:
                Adjust(-1);
                break;
            case Key.Right or Key.D when _page == Page.Options:
                Adjust(+1);
                break;
            case Key.Up or Key.W:
                Select((_selected + _buttons.Count - 1) % Math.Max(1, _buttons.Count));
                break;
            case Key.Down or Key.S:
                Select((_selected + 1) % Math.Max(1, _buttons.Count));
                break;
            case Key.Enter or Key.KpEnter or Key.Space:
                if (_selected < _buttons.Count && !_buttons[_selected].Disabled)
                {
                    _buttons[_selected].EmitSignal(BaseButton.SignalName.Pressed);
                }

                break;
            default:
                break;
        }

        return true;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        // The map and the battle check HandleKey themselves; this catches keys while the tree is paused and they sleep.
        if (IsOpen && @event is InputEventKey key && GetTree().Paused && HandleKey(key))
        {
            GetViewport().SetInputAsHandled();
        }
    }

    private void Show(Page page)
    {
        _page = page;
        _armed = null;
        _capture.Clear();
        Clear();
        if (_heading is null || _footnote is null)
        {
            return;
        }

        switch (page)
        {
            case Page.Main:
                _heading.Text = Loc.T("잠시 멈춤");
                _footnote.Text = Caption;
                AddEntry(Loc.T("계속하기"), "play", Close, primary: true);
                AddEntry(Loc.T("저장하기"), "scroll", () => Show(Page.Save), disabled: SaveTo is null);
                AddEntry(Loc.T("불러오기"), "map", () => Show(Page.Load), disabled: LoadFrom is null);
                AddEntry(Loc.T("설정"), "star", () => Show(Page.Options));
                AddEntry(Loc.T("타이틀로"), "castle", () => Confirm("title", Loc.T("타이틀로 (저장 안 한 진행은 사라짐)"), ToTitle));
                AddEntry(Loc.T("게임 종료"), "pause", () => Confirm("quit", Loc.T("정말 끝낼까? 다시 누르면 종료"), () => GetTree().Quit()));
                break;
            case Page.DemoEnd:
                _heading.Text = Loc.T("체험판은 여기까지");
                _footnote.Text = Loc.T("해 보신 소감을 들려주세요 · 정식판에서 이어집니다");
                AddEntry(Loc.T("타이틀로"), "castle", ToTitle, primary: true);
                AddEntry(Loc.T("게임 종료"), "pause", () => GetTree().Quit());
                break;
            case Page.Options:
                _heading.Text = Loc.T("설정");
                _footnote.Text = Loc.T("←→ 또는 클릭으로 바꾼다 · 바로 저장된다");
                AddOption(() => Loc.F("화면 · {0}", GameOptions.ScreenName(GameOptions.Screen)), step => GameOptions.Screen = (GameOptions.ScreenMode)Wrap((int)GameOptions.Screen + step, 3));
                AddOption(() => Loc.F("창 크기 · {0}×{1}", GameOptions.WindowSizes[GameOptions.WindowSize].X, GameOptions.WindowSizes[GameOptions.WindowSize].Y), step => GameOptions.WindowSize = Wrap(GameOptions.WindowSize + step, GameOptions.WindowSizes.Count));
                AddOption(() => Loc.F("수직 동기화 · {0}", GameOptions.VSync ? Loc.T("켬") : Loc.T("끔")), _ => GameOptions.VSync = !GameOptions.VSync);
                AddOption(() => Loc.F("프레임 제한 · {0}", GameOptions.FrameCaps[GameOptions.FrameCap] == 0 ? Loc.T("없음") : GameOptions.FrameCaps[GameOptions.FrameCap].ToString(System.Globalization.CultureInfo.InvariantCulture)), step => GameOptions.FrameCap = Wrap(GameOptions.FrameCap + step, GameOptions.FrameCaps.Count));
                AddOption(() => Loc.F("그래픽 · {0}", GameOptions.LowGraphics ? Loc.T("가볍게 (저사양)") : Loc.T("높게")), _ => GameOptions.LowGraphics = !GameOptions.LowGraphics);
                AddOption(() => Loc.F("전장 지형 (다음 전투) · {0}|Battle terrain (next battle) · {0}",
                    GameOptions.BattleRelief ? "HD-2D" : "2D"), _ => GameOptions.BattleRelief = !GameOptions.BattleRelief);
                AddOption(() => Loc.F("화면 흔들림 · {0}", GameOptions.ScreenShake ? Loc.T("켬") : Loc.T("끔")), _ => GameOptions.ScreenShake = !GameOptions.ScreenShake);
                AddOption(() => Loc.F("자동 저장 · {0}", GameOptions.AutosaveDays == 0 ? Loc.T("끔 (전투 전에만)") : Loc.F("{0}일마다", GameOptions.AutosaveDays)), step => GameOptions.Autosave = Wrap(GameOptions.Autosave + step, GameOptions.AutosaveSteps.Count));
                AddOption(() => Loc.F("전체 음량 · {0}", Meter(GameOptions.MasterVolume)), step => GameOptions.MasterVolume = Math.Clamp(GameOptions.MasterVolume + step, 0, 10));
                AddOption(() => Loc.F("음악 · {0}", Meter(GameOptions.MusicVolume)), step => GameOptions.MusicVolume = Math.Clamp(GameOptions.MusicVolume + step, 0, 10));
                AddOption(() => Loc.F("효과음 · {0}", Meter(GameOptions.EffectsVolume)), step => GameOptions.EffectsVolume = Math.Clamp(GameOptions.EffectsVolume + step, 0, 10));
                AddEntry(Loc.T("시간 흐름 · 빠르기와 자동 멈춤"), null, () => Show(Page.Time), small: true);
                AddEntry(Loc.T("조작 키 · 전장의 장수"), null, () => Show(Page.Keys), small: true);
                AddEntry(Loc.T("돌아가기"), null, () =>
                {
                    if (LoadOnly)
                    {
                        Close();
                    }
                    else
                    {
                        Show(Page.Main);
                    }
                }, small: true);
                break;
            case Page.Time:
                _heading.Text = Loc.T("시간 흐름");
                _footnote.Text = Loc.T("Space 멈춤·흐름 · 1~4 빠르기 · 켜 둔 일이 생기면 시간이 저절로 멈춘다");
                AddOption(() => Loc.F("처음 빠르기 · {0} ({1})", Campaign.TimeText.LevelName(GameOptions.ClockLevel), Campaign.TimeText.DayLength(GameOptions.ClockLevel)), step => GameOptions.ClockLevel = Wrap(GameOptions.ClockLevel - 1 + step, Hanul.Shared.Time.WorldClock.Levels) + 1);
                foreach (Hanul.Shared.Time.AutoPauseKind kind in Hanul.Shared.Time.AutoPauseRules.All)
                {
                    Hanul.Shared.Time.AutoPauseKind stop = kind;
                    AddOption(() => Loc.F("{0}에 멈춤 · {1}", Campaign.TimeText.KindName(stop), (GameOptions.AutoPause & stop) != 0 ? Loc.T("켬") : Loc.T("끔")), _ => GameOptions.AutoPause ^= stop);
                }

                AddEntry(Loc.T("돌아가기"), null, () => Show(Page.Options), small: true);
                break;
            case Page.Keys:
                _heading.Text = Loc.T("조작 키");
                _footnote.Text = Loc.T("고르고 Enter, 새 키를 누른다 · Esc 취소");
                AddEntry(Loc.F("이동 · {0}", KeyBinds.MoveLabel()), null, () => StartCapture(GeneralKey.Up, GeneralKey.Left, GeneralKey.Down, GeneralKey.Right), small: true);
                foreach (GeneralKey control in KeyBinds.All)
                {
                    if (control is GeneralKey.Up or GeneralKey.Left or GeneralKey.Down or GeneralKey.Right)
                    {
                        continue;
                    }

                    GeneralKey bound = control;
                    AddEntry($"{KeyBinds.Name(control)} · {KeyBinds.Label(KeyBinds.Of(control))}", null, () => StartCapture(bound), small: true);
                }

                AddEntry(Loc.T("기본값으로"), null, () =>
                {
                    KeyBinds.Reset();
                    Show(Page.Keys);
                    Toast(Loc.T("기본 키로 돌렸다"));
                }, small: true);
                AddEntry(Loc.T("게임패드 배치 보기"), null, () => Show(Page.Pad), small: true);
                AddEntry(Loc.T("돌아가기"), null, () => Show(Page.Options), small: true);
                break;
            case Page.Pad:
                // The pad speaks the keyboard and mouse (GamepadBridge), so its layout follows the keys above.
                _heading.Text = Loc.T("게임패드");
                _footnote.Text = Loc.T("Xbox 배치 기준 · 장수의 키를 바꾸면 패드도 따라간다");
                foreach (string row in new[]
                {
                    Loc.T("왼쪽 스틱 · 이동"),
                    Loc.T("오른쪽 스틱 · 커서"),
                    Loc.T("RT · 클릭 (공격)"),
                    Loc.T("LT · 오른쪽 클릭 (막기)"),
                    Loc.T("A · 결정   B, Start · 취소"),
                    Loc.T("십자키 · 메뉴 고르기"),
                    Loc.T("X · 집결   Y · 돌진"),
                    Loc.T("LB, RB · 문화 기술"),
                    Loc.T("R3 · 일기토   Back · 다음 부대"),
                })
                {
                    AddEntry(row, null, () => { }, small: true);
                }

                AddEntry(Loc.T("돌아가기"), null, () => Show(Page.Keys), small: true);
                break;
            case Page.Save:
            case Page.Load:
                _heading.Text = page == Page.Save ? Loc.T("어느 칸에 저장할까") : Loc.T("어느 기록을 열까");
                _footnote.Text = SaveSlots.FolderOnDisk;
                foreach (SaveSlotInfo slot in SaveSlots.List())
                {
                    AddSlot(slot, page);
                }

                AddEntry(Loc.T("돌아가기"), null, () =>
                {
                    if (LoadOnly)
                    {
                        Close();
                    }
                    else
                    {
                        Show(Page.Main);
                    }
                }, small: true);
                break;
        }

        Select(0);
    }

    private void AddSlot(SaveSlotInfo slot, Page page)
    {
        string line = slot.Header is { } header
            ? $"{slot.Label} · {header.Subtitle} · {SaveSlots.Stamp(slot.ModifiedUnix)}"
            : slot.Problem is not null ? Loc.F("{0} · 열 수 없는 기록", slot.Label) : Loc.F("{0} · 비어 있음", slot.Label);
        bool disabled = page == Page.Save ? slot.Key == SaveSlots.Auto : slot.Header is null;
        Button button = AddEntry(line, null, () => PickSlot(slot, page), disabled: disabled, small: true);
        button.Alignment = HorizontalAlignment.Left;
        button.TooltipText = slot.Problem ?? slot.Header?.Title ?? string.Empty;
    }

    private void PickSlot(SaveSlotInfo slot, Page page)
    {
        if (page == Page.Save)
        {
            if (slot.Header is not null && _armed != slot.Key)
            {
                Arm(slot.Key, Loc.F("{0} 덮어쓰기? 다시 누르면 저장", slot.Label));
                return;
            }

            string? error = SaveTo?.Invoke(slot.Key);
            if (error is null)
            {
                Close();
                Toast(Loc.F("{0}에 저장했다", slot.Label));
                GameAudio.Play("confirmation_001", -6f, 80);
            }
            else
            {
                Toast(Loc.F("저장하지 못했다: {0}", error), bad: true);
            }

            return;
        }

        string? problem = LoadFrom?.Invoke(slot.Key);
        if (problem is not null)
        {
            Toast(Loc.F("불러오지 못했다: {0}", problem), bad: true);
        }
        else
        {
            GetTree().Paused = false;
        }
    }

    /// <summary>Asks once more before a step that loses progress: the first press relabels the entry, the second acts.</summary>
    private void Confirm(string key, string question, Action act)
    {
        if (_armed == key)
        {
            act();
            return;
        }

        Arm(key, question);
    }

    private void Arm(string key, string question)
    {
        _armed = key;
        if (_selected < _buttons.Count)
        {
            _buttons[_selected].Text = question;
            UiFx.Punch(_buttons[_selected], 0.06f);
        }

        GameAudio.Play("tick_001", -6f, 40);
    }

    private void ToTitle()
    {
        GetTree().Paused = false;
        Campaign.CampaignHandoff.Abandon();
        Campaign.CampaignHandoff.Run = null;
        SceneFade.Go(GetTree(), Main.TitleScenePath);
    }

    /// <summary>A settings row: its label comes from <paramref name="text"/>, a click or → steps forward, ← back; each change is applied and saved.</summary>
    private void AddOption(Func<string> text, Action<int> change)
    {
        Button button = AddEntry(text(), null, () => Step(+1), small: true);
        _options[button] = (text, change);
    }

    private void Adjust(int step) => Step(step);

    private void Step(int step)
    {
        if (_selected >= _buttons.Count || !_options.TryGetValue(_buttons[_selected], out (Func<string> Text, Action<int> Change) option))
        {
            return;
        }

        option.Change(step);
        GameOptions.Apply();
        GameOptions.Save();
        _buttons[_selected].Text = option.Text();
        GameAudio.Play("tick_001", -8f, 30);
    }

    private void StartCapture(params GeneralKey[] controls)
    {
        _capture.Clear();
        _capture.AddRange(controls);
        PromptCapture();
    }

    private void PromptCapture()
    {
        if (_selected < _buttons.Count && _capture.Count > 0)
        {
            _buttons[_selected].Text = Loc.F("{0}: 새 키를 누르세요…", KeyBinds.Name(_capture[0]));
            UiFx.Punch(_buttons[_selected], 0.06f);
        }
    }

    private void CaptureKey(Key key)
    {
        if (key == Key.Escape)
        {
            _capture.Clear();
            int keep = _selected;
            Show(Page.Keys);
            Select(keep);
            return;
        }

        if (KeyBinds.Assign(_capture[0], key) is { } problem)
        {
            Toast(problem, bad: true);
            return;
        }

        GameAudio.Play("tick_001", -6f, 40);
        _capture.RemoveAt(0);
        if (_capture.Count > 0)
        {
            PromptCapture();
            return;
        }

        int row = _selected;
        Show(Page.Keys);
        Select(row);
    }

    private static string Meter(int level) => new string('■', level) + new string('□', 10 - level);

    private static int Wrap(int value, int count) => ((value % count) + count) % count;

    /// <summary>The demo's closing card: the war stops here and the only ways on are the title or quitting.</summary>
    public void OpenDemoEnd()
    {
        Open();
        Show(Page.DemoEnd);
    }

    /// <summary>Opens straight onto the settings page (the title's settings entry).</summary>
    public void OpenOptions()
    {
        Open();
        Show(Page.Options);
    }

    /// <summary>Opens straight onto the key bindings (screenshot tooling).</summary>
    public void OpenKeys()
    {
        Open();
        Show(Page.Keys);
    }

    private Button AddEntry(string text, string? icon, Action pressed, bool primary = false, bool disabled = false, bool small = false)
    {
        Button button = Widgets.Button(text, Vector2.Zero, new Vector2(PanelWidth - 32, small ? 22 : 26), primary, icon, small);
        button.CustomMinimumSize = button.Size;
        button.ClipText = true; // a long row (or its English) must not widen the list past the panel
        button.ClipText = true;
        button.SizeFlagsHorizontal = Control.SizeFlags.Fill;
        button.Disabled = disabled;
        button.ProcessMode = ProcessModeEnum.Always;
        int index = _buttons.Count;
        button.MouseEntered += () => Select(index);
        button.Pressed += () =>
        {
            Select(index);
            pressed();
        };
        _list!.AddChild(button);
        _buttons.Add(button);
        if (primary)
        {
            _primary.Add(button);
        }
        return button;
    }

    private void Select(int index)
    {
        if (index != _selected && _armed is not null)
        {
            // Moving away disarms a pending question; rebuild the page so the labels read normally again.
            int keep = index;
            Show(_page);
            index = keep;
        }

        _selected = Math.Clamp(index, 0, Math.Max(0, _buttons.Count - 1));
        if (_scroll is not null && _selected < _buttons.Count)
        {
            Button shown = _buttons[_selected];
            Callable.From(() =>
            {
                // The page may have been rebuilt before this runs; a freed row is simply skipped.
                if (GodotObject.IsInstanceValid(shown) && shown.IsInsideTree() && GodotObject.IsInstanceValid(_scroll))
                {
                    _scroll.EnsureControlVisible(shown);
                }
            }).CallDeferred();
        }

        for (int i = 0; i < _buttons.Count; i++)
        {
            Button button = _buttons[i];
            button.Modulate = i == _selected || button.Disabled ? Colors.White : new Color(1f, 1f, 1f, 0.88f);
            if (!_primary.Contains(button))
            {
                button.AddThemeColorOverride("font_color", i == _selected && !button.Disabled ? UiPalette.GoldHi : UiPalette.Cream);
            }
        }
    }

    private void Clear()
    {
        _buttons.Clear();
        _primary.Clear();
        _options.Clear();
        if (_list is null)
        {
            return;
        }

        foreach (Node child in _list.GetChildren())
        {
            _list.RemoveChild(child);
            child.QueueFree();
        }
    }
}
