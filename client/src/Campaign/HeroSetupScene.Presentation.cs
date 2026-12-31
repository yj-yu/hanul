using Godot;
using Hanul.Client.Story;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class HeroSetupScene
{
    private const int AbilityBarWidth = 54;
    private const int PortraitWidth = 144;

    private readonly Vector2[] _rowPositions = new Vector2[(int)Row.Origin + 1];
    private readonly LineEdit[] _nameFields = new LineEdit[2];
    private readonly int[] _drawnLooks = new int[Looks.GeneCount];
    private readonly List<Button> _createButtons = new();
    private (int Culture, Sex Sex, int Age, int Face, int Tone)? _drawnAppearance;
    private JourneyVista? _vista;
    private Label? _place;
    private Button? _west, _east;
    private Label? _heroName;
    private Label? _heroOrigin;
    private Label? _choiceImpact;
    private Control? _resident;
    private TextureRect? _residentFace;
    private Label? _residentPlace, _residentName, _residentLife, _residentDetails;
    private int _drawnResident = -1;
    private Panel? _pickMarker;
    private Button? _createTab;
    private Button? _existingTab;

    private void Build()
    {
        var layer = new CanvasLayer { Visible = !TouchDeck.Portrait };
        AddChild(layer);
        var root = new Control { Size = new Vector2(Width, Height), MouseFilter = Control.MouseFilterEnum.Ignore };
        layer.AddChild(root);
        root.AddChild(new ColorRect { Size = root.Size, Color = UiPalette.Void, MouseFilter = Control.MouseFilterEnum.Ignore });
        if (TownSpatialView.ExplorationEnabled && !TouchDeck.Portrait)
            _vista = JourneyVista.Attach(root, setup: true);
        else if (!TouchDeck.Portrait && KeyArt.Load(KeyArt.HeroCreation) is { } backdrop)
        {
            root.AddChild(new TextureRect
            {
                Texture = backdrop,
                Size = root.Size,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                TextureFilter = TextureFilterEnum.Linear,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            });
        }

        root.AddChild(TitleScene.Shade(Vector2.Zero, new Vector2(Width, 94), vertical: true, 0.88f, reverse: true));
        root.AddChild(TitleScene.Shade(new Vector2(0, 220), new Vector2(Width, 140), vertical: true, 0.94f));
        root.AddChild(new ColorRect { Position = new Vector2(0, 319), Size = new Vector2(Width, 41), Color = new Color(UiPalette.Void, 0.68f),
            MouseFilter = Control.MouseFilterEnum.Ignore });

        _title = Widgets.Text(string.Empty, TextStyle.Title, new Vector2(15, 14), new Vector2(322, 22), UiPalette.GoldHi);
        _title.ClipText = true;
        root.AddChild(_title);
        _createTab = AddTab(root, Loc.T("새 인물"), 390, 0);
        _existingTab = AddTab(root, Loc.T("세상의 인물"), 508, 1);

        _createPanel = new Control { Size = root.Size, MouseFilter = Control.MouseFilterEnum.Ignore };
        root.AddChild(_createPanel);
        BuildCreation(_createPanel);
        BuildPick(root);

        _hint = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(89, 334), new Vector2(161, 14), UiPalette.CreamLo);
        _hint.ClipText = true;
        root.AddChild(_hint);
        _notice = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(89, 327), new Vector2(161, 27), UiPalette.Vermilion);
        _notice.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        root.AddChild(_notice);

        Button back = Widgets.Button(Loc.T("돌아가기"), new Vector2(12, 326), new Vector2(69, 23), small: true, padding: 2);
        // The editor can leave the tree while the pointer is still over a shortcut.
        // Keep its hints in the editor canvas, separate from the travelling vista.
        ClipTips.Inline(back, root, "Esc");
        back.Pressed += () => SceneFade.Go(GetTree(), Main.TitleScenePath);
        root.AddChild(back);
        AddCreationButton(root, Loc.T("전체 무작위"), new Vector2(254, 326), new Vector2(102, 23),
            "F2", () => { RandomizeAll(); Refresh(); });
        AddCreationButton(root, Loc.T("얼굴 무작위"), new Vector2(362, 326), new Vector2(108, 23),
            "F3", () => { RollLooks(); Refresh(); });

        Button start = Widgets.Button(Loc.T("길을 나선다"), new Vector2(480, 324), new Vector2(148, 27), primary: true, icon: "star", padding: 3);
        start.Name = "BeginJourney";
        ClipTips.Inline(start, root, "Enter");
        start.Pressed += SetOut;
        root.AddChild(start);
    }

    private Button AddTab(Control root, string caption, float x, int tab)
    {
        var button = Widgets.Button(caption, new Vector2(x, 10), new Vector2(114, 24), small: true, padding: 3);
        button.ClipText = true;
        ClipTips.Inline(button, root, $"{caption}  [Tab]");
        button.Pressed += () => ShowTab(tab);
        root.AddChild(button);
        return button;
    }

    private void AddCreationButton(Control root, string caption, Vector2 position, Vector2 size, string key, Action action)
    {
        var button = Widgets.Button(caption, position, size, small: true, padding: 3);
        ClipTips.Inline(button, root, key);
        button.Pressed += action;
        root.AddChild(button);
        _createButtons.Add(button);
    }

    private void ShowTab(int value)
    {
        if (_tab == value || Drafting && value != 0)
            return;

        _tab = value;
        if (_tab == 1)
            EnsurePreview();
        GameAudio.Play("bookFlip1", -10f, 100);
        Refresh();
    }

    private void BuildCreation(Control root)
    {
        Panel nameplate = Widgets.Panel("panel_glass", new Vector2(12, 274), new Vector2(221, 39));
        root.AddChild(nameplate);
        _heroName = Widgets.Text(string.Empty, TextStyle.Title, new Vector2(6, 2), new Vector2(209, 20), UiPalette.GoldHi, HorizontalAlignment.Center);
        _heroName.ClipText = true;
        _heroName.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        nameplate.AddChild(_heroName);
        _heroOrigin = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(6, 21), new Vector2(209, 14), UiPalette.Cream, HorizontalAlignment.Center);
        _heroOrigin.ClipText = true;
        nameplate.AddChild(_heroOrigin);

        var place = Widgets.Panel("panel_glass", new Vector2(12, 38), new Vector2(221, 30));
        root.AddChild(place);
        _place = Widgets.Text("", TextStyle.Heading, new(32, 6), new(157, 18), UiPalette.GoldHi, HorizontalAlignment.Center);
        _place.ClipText = true;
        _place.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        place.AddChild(_place);
        _west = Step(-1, 4, "◀");
        _east = Step(1, 191, "▶");
        Button Step(int delta, int x, string arrow)
        {
            var button = Widgets.Button(arrow, new(x, 4), new(26, 22), small: true, padding: 1);
            button.Pressed += () => { _row = Row.Origin; Adjust(delta); };
            button.AccessibilityName = $"{Loc.T("출신 고을")} {arrow}";
            place.AddChild(button);
            return button;
        }

        Panel editor = Widgets.Panel("panel_glass", new Vector2(245, 50), new Vector2(383, 262));
        root.AddChild(editor);
        editor.AddChild(Widgets.Text(Loc.T("신상"), TextStyle.Heading, new Vector2(12, 9), color: UiPalette.GoldHi));
        editor.AddChild(Widgets.Text(Loc.T("능력과 성품"), TextStyle.Heading, new Vector2(196, 9), color: UiPalette.GoldHi));
        _budget = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(283, 12), new Vector2(86, 14), UiPalette.Gold, HorizontalAlignment.Right);
        editor.AddChild(_budget);

        editor.AddChild(new ColorRect { Position = new Vector2(186, 29), Size = new Vector2(1, 164), Color = UiPalette.Line,
            MouseFilter = Control.MouseFilterEnum.Ignore });

        _highlight = Widgets.Panel("card_selected", Vector2.Zero, new Vector2(178, RowHeight), 0.8f);
        editor.AddChild(_highlight);
        string[] labels =
        [
            Loc.T("이름"), Loc.T("성씨"), Loc.T("문화"), Loc.T("성별"), Loc.T("나이"), Loc.T("용모"), Loc.T("빛깔"),
            Loc.T("무 (용맹)"), Loc.T("지 (지혜)"), Loc.T("통 (통솔)"), Loc.T("정 (정치)"), Loc.T("매 (매력)"),
            Loc.T("성품 하나"), Loc.T("성품 둘"), Loc.T("출신 고을"),
        ];
        for (int index = 0; index < labels.Length; index++)
            BuildCreationRow(editor, (Row)index, labels[index]);

        Panel explanation = Widgets.Panel("well", new Vector2(9, 197), new Vector2(365, 32));
        editor.AddChild(explanation);
        _choiceImpact = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(7, 3), new Vector2(351, 25), UiPalette.Cream);
        _choiceImpact.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        explanation.AddChild(_choiceImpact);

        editor.AddChild(Widgets.Text(Loc.T("추천 배분"), TextStyle.Small, new Vector2(13, 240), color: UiPalette.CreamLo));
        AddPreset(editor, "Vanguard", Loc.T("선봉"), 72, [75, 35, 72, 32, 36]);
        AddPreset(editor, "Strategist", Loc.T("책사"), 148, [32, 80, 61, 42, 35]);
        AddPreset(editor, "Steward", Loc.T("경세가"), 224, [30, 58, 34, 83, 45]);
        AddPreset(editor, "Envoy", Loc.T("사절"), 300, [35, 45, 45, 45, 80]);
    }

    private void BuildCreationRow(Control editor, Row row, string title)
    {
        bool right = row is >= Row.Valour and <= Row.TraitB;
        int slot = right ? (int)row - (int)Row.Valour : row == Row.Origin ? 7 : (int)row;
        Vector2 at = new(right ? 193 : 9, 32 + slot * RowHeight);
        _rowPositions[(int)row] = at;

        bool isAbility = row is >= Row.Valour and <= Row.Charm;
        var label = Widgets.Text(title, TextStyle.Small, at + new Vector2(4, 4), new Vector2(55, 12), UiPalette.CreamLo);
        label.ClipText = true;
        editor.AddChild(label);
        var value = Widgets.Text(string.Empty, TextStyle.Small, at + new Vector2(75, 4), new Vector2(isAbility ? 23 : 78, 12), UiPalette.Cream);
        value.ClipText = true;
        editor.AddChild(value);
        _rowLabels.Add(label);
        _rowValues.Add(value);

        if (row is Row.Given or Row.Family)
        {
            value.Hide();
            var input = new LineEdit
            {
                Name = $"Hero{row}Name",
                FocusMode = Control.FocusModeEnum.Click,
                MaxLength = HeroSetup.MaxNameLength,
                Position = at + new Vector2(57, 1),
                Size = new Vector2(96, 17),
            };
            ClipTips.Inline(input, editor, title);
            input.AddThemeFontOverride("font", PixelFont.Small);
            input.AddThemeFontSizeOverride("font_size", PixelFont.SmallSize);
            input.AddThemeColorOverride("font_color", UiPalette.Cream);
            input.AddThemeStyleboxOverride("normal", UiKit.Box("well", 3));
            input.AddThemeStyleboxOverride("focus", UiKit.Box("card_selected", 3));
            input.SetDeferred(Control.PropertyName.Size, new Vector2(96, 17));
            input.FocusEntered += () => { _row = row; RefreshCreate(); };
            input.TextChanged += text =>
            {
                if (row == Row.Given)
                    _given = text;
                else
                    _family = text;
                RefreshCreate();
            };
            input.TextSubmitted += _ => input.ReleaseFocus();
            input.GuiInput += inputEvent =>
            {
                if (inputEvent is InputEventKey { Pressed: true, Keycode: Key.Escape or Key.Tab } key)
                {
                    input.ReleaseFocus();
                    input.AcceptEvent();
                    if (key.Keycode == Key.Tab)
                        ShowTab(1);
                }
            };
            editor.AddChild(input);
            _nameFields[(int)row] = input;
            AddAdjustButton(editor, row, 1, "↻", title, at + new Vector2(157, 1));
            return;
        }

        AddAdjustButton(editor, row, -1, "−", title, at + new Vector2(53, 1));
        AddAdjustButton(editor, row, 1, "+", title, at + new Vector2(157, 1));
        if (isAbility)
        {
            (Panel track, ColorRect fill) = Widgets.Bar(at + new Vector2(99, 7), new Vector2(AbilityBarWidth, 6), UiPalette.Gold);
            editor.AddChild(track);
            _abilityFills.Add(fill);
        }
    }

    private void AddAdjustButton(Control editor, Row row, int delta, string mark, string title, Vector2 at)
    {
        var button = Widgets.Button(mark, at, new Vector2(17, 17), small: true, padding: 1);
        button.Name = $"Hero{row}{(delta > 0 ? "Increase" : "Decrease")}";
        button.AccessibilityName = $"{title} {mark}";
        button.Pressed += () => { _row = row; Adjust(delta); };
        editor.AddChild(button);
    }

    private void AddPreset(Control editor, string id, string name, int x, int[] abilities)
    {
        var button = Widgets.Button(name, new Vector2(x, 234), new Vector2(71, 20), small: true, padding: 2);
        button.Name = "HeroPreset" + id;
        ClipTips.Inline(button, editor, Loc.F("능력 배분 적용  무 {0} / 지 {1} / 통 {2} / 정 {3} / 매 {4}",
            abilities[0], abilities[1], abilities[2], abilities[3], abilities[4]));
        button.Pressed += () =>
        {
            abilities.CopyTo(_abilities, 0);
            _row = (Row)((int)Row.Valour + Array.IndexOf(abilities, abilities.Max()));
            RefreshCreate();
        };
        editor.AddChild(button);
    }

    private void BuildPick(Control root)
    {
        _resident = new Control { Size = new(240, 320), MouseFilter = Control.MouseFilterEnum.Ignore };
        root.AddChild(_resident);
        var place = Widgets.Panel("panel_glass", new(12, 38), new(221, 30));
        _resident.AddChild(place);
        _residentPlace = Center(place, TextStyle.Heading, 6, UiPalette.GoldHi);
        _residentFace = new TextureRect
        {
            Position = new(6, 161), Size = new(119, 113),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest, MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _resident.AddChild(_residentFace);
        var plate = Widgets.Panel("panel_glass", new(12, 274), new(221, 39));
        _resident.AddChild(plate);
        _residentName = Center(plate, TextStyle.Title, 1, UiPalette.GoldHi);
        _residentLife = Center(plate, TextStyle.Small, 19, UiPalette.Cream);
        static Label Center(Panel owner, TextStyle style, int y, Color tint)
        {
            var text = Widgets.Text("", style, new(6, y), new(209, 19), tint, HorizontalAlignment.Center);
            text.ClipText = true;
            text.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            owner.AddChild(text);
            return text;
        }

        _pickPanel = Widgets.Panel("panel_glass", new(245, 50), new(383, 262));
        root.AddChild(_pickPanel);
        _pickMarker = Widgets.Panel("card_selected", Vector2.Zero, new Vector2(373, 13), 0.85f);
        _pickPanel.AddChild(_pickMarker);
        for (int i = 0; i <= PickRows; i++)
        {
            int index = i - 1;
            var cells = new List<Label>();
            for (int c = 0; c < ColumnX.Length; c++)
            {
                float width = (c + 1 < ColumnX.Length ? ColumnX[c + 1] : 379) - ColumnX[c] - 5;
                Label cell = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(ColumnX[c], 8 + i * 13), new Vector2(width, 12), i == 0 ? UiPalette.Muted : UiPalette.Cream);
                cell.ClipText = true;
                cell.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
                _pickPanel.AddChild(cell);
                cells.Add(cell);
            }
            _pickRows.Add(cells);
            if (index < 0)
                continue;

            var hit = new Control
            {
                Position = new Vector2(5, 8 + i * 13), Size = new Vector2(373, 13),
                MouseFilter = Control.MouseFilterEnum.Stop, MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            };
            hit.GuiInput += input =>
            {
                if (input is not InputEventMouseButton { Pressed: true } mouse)
                    return;
                if (mouse.ButtonIndex == MouseButton.Left && _scroll + index < _candidates.Count)
                {
                    _pick = _scroll + index;
                    RefreshPick();
                    if (mouse.DoubleClick)
                        SetOut();
                }
                else if (mouse.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
                {
                    Move(mouse.ButtonIndex == MouseButton.WheelUp ? -3 : 3);
                }
            };
            _pickPanel.AddChild(hit);
            _pickHits.Add(hit);
        }
        var below = Widgets.Panel("well", new(8, 220), new(367, 34));
        _pickPanel.AddChild(below);
        _residentDetails = Widgets.Text("", TextStyle.Small, new(7, 4), new(353, 27), UiPalette.Cream);
        _residentDetails.ClipText = true;
        below.AddChild(_residentDetails);
    }

    private void Refresh()
    {
        if (_content is null || _setup is null)
            return;

        bool creating = _tab == 0;
        _title!.Text = _content.GetScenario(CampaignSetup.ScenarioId(_scenario)).Names.Local();
        _createTab!.Modulate = creating ? UiPalette.GoldHi : Colors.White;
        _existingTab!.Modulate = creating ? Colors.White : UiPalette.GoldHi;
        _hint!.Text = creating ? Loc.T("↑↓ 항목  ←→ 조절") : Loc.T("↑↓ 선택  PgUp/PgDn 넘기기");
        _createPanel!.Visible = creating;
        _pickPanel!.Visible = !creating;
        _resident!.Visible = !creating && _candidates.Count > 0;
        foreach (Button button in _createButtons)
            button.Visible = creating;
        if (creating)
            RefreshCreate();
        else
            RefreshPick();
    }

    private void RefreshCreate()
    {
        Culture culture = Current;
        string origin = _origins.Count == 0 ? "—" : _origins[_origin].Names.Local();
        string[] values =
        [
            _given, _family, culture.Names.Local(), _sex == Sex.Male ? Loc.T("남") : Loc.T("여"), Loc.F("{0}살", _age),
            LookText(), ShadeText(),
            Bar(_abilities[0]), Bar(_abilities[1]), Bar(_abilities[2]), Bar(_abilities[3]), Bar(_abilities[4]),
            PeopleText.Trait(_traitA), PeopleText.Trait(_traitB), origin,
        ];
        for (int i = 0; i < values.Length; i++)
        {
            _rowValues[i].Text = values[i];
            bool selected = (int)_row == i;
            _rowLabels[i].AddThemeColorOverride("font_color", selected ? UiPalette.GoldHi : UiPalette.CreamLo);
            _rowValues[i].AddThemeColorOverride("font_color", selected ? UiPalette.GoldHi : UiPalette.Cream);
        }
        for (int i = 0; i < _nameFields.Length; i++)
        {
            LineEdit input = _nameFields[i];
            if (input.Text != values[i])
                input.Text = values[i];
        }
        for (int i = 0; i < _abilityFills.Count; i++)
        {
            ColorRect fill = _abilityFills[i];
            fill.Size = new Vector2(Mathf.Round((AbilityBarWidth - 2) * _abilities[i] / 100f), fill.Size.Y);
            fill.Color = _abilities[i] >= 70 ? UiPalette.GoldHi : UiPalette.Gold;
        }

        _highlight!.Position = _rowPositions[(int)_row];
        _budget!.Text = Loc.F("남은 점수 {0}", HeroSetup.PointBudget - Points);
        _heroName!.Text = (culture.NameRules.FamilyFirst
            ? _family + culture.NameRules.Separator + _given
            : _given + culture.NameRules.Separator + _family).Trim();
        Region? region = _origins.Count == 0 ? null : _origins[_origin];
        _vista?.Visit(region);
        _west!.Disabled = _east!.Disabled = _origins.Count < 2;
        _place!.Text = origin;
        var home = new List<string> { culture.Names.Local() };
        if (region != null)
        {
            home.Add(CampaignScene.TerrainName(region.Terrain));
            if (region.Port) home.Add(Loc.IsEnglish ? "Port" : "항구");
            if (region.Capital) home.Add(Loc.T("도읍"));
            if (region.Goods.Count != 0) home.Add(_content!.GetGood(region.Goods[0]).Names.Local());
        }
        _heroOrigin!.Text = string.Join("    ", home);
        _choiceImpact!.Text = _row switch
        {
            Row.TraitA => TraitText(_traitA),
            Row.TraitB => TraitText(_traitB),
            Row.Origin => FirstRoads(region, origin),
            >= Row.Valour and <= Row.Charm => StrengthText((Ability)((int)_row - (int)Row.Valour)),
            Row.Look or Row.Shape => $"{LookText()}   {ShadeText()}",
            _ => StrengthText(),
        };
        RefreshPortrait(culture);
    }

    // 보행을 시작했을 때 성문 밖에 나오는 실제 이웃 고을을 먼저 보여 준다.
    private string FirstRoads(Region? home, string origin)
    {
        string line = Loc.F("{0}에서 시작한다. 소지금 은 {1}.", origin, StartingSilver);
        if (home == null) return line;
        var neighbours = home.Neighbours
            .Select(link => _setup!.Regions.FirstOrDefault(r => r.Id == link.Region))
            .Where(r => r is { IsSea: false }).Take(3).Select(r => r!.Names.Local());
        string roads = string.Join("    ", neighbours);
        return roads.Length == 0 ? line : $"{line}\n{Loc.T("길목")}    {roads}";
    }

    private int StartingSilver => HeroSetup.StartingSilver + Achievements.Ledger(_content!).SilverBonus;

    private void RefreshPortrait(Culture culture)
    {
        var appearance = (_culture, _sex, _age, _face, _tone);
        if (_drawnAppearance == appearance && _drawnLooks.AsSpan().SequenceEqual(_lookPick))
            return;

        _drawnAppearance = appearance;
        _lookPick.CopyTo(_drawnLooks, 0);
        if (_portrait is not null)
        {
            _createPanel!.RemoveChild(_portrait);
            _portrait.QueueFree();
        }

        Texture2D? face = FacePreview() ?? PortraitArt.Hero(culture.Id.Name, _sex == Sex.Female, PortraitWidth)
            ?? (Texture2D?)PortraitArt.General(culture.Id, PortraitWidth);
        var picture = new TextureRect
        {
            Name = "HeroPreview",
            Texture = face,
            Position = new Vector2(4, 155),
            Size = new Vector2(122, 120),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _createPanel!.AddChild(picture);
        _createPanel.MoveChild(picture, 0);
        _portrait = picture;
        if (face is not null)
            PortraitLife.Attach(picture, face, animate: true, dissolve: false);
        BuildStrip();
    }
}
