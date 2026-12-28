using System;
using System.Collections.Generic;
using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The scene card of an encounter of the town life: the text of the scene, the answers with their odds and costs on the
/// keys 1 to 6, and what came of the answer once the encounter ends. Opens by itself when the hero meets one.
/// </summary>
public partial class EncounterDialog : Panel
{
    private const int DialogWidth = 440;
    private const int MaxOptions = 6;
    private const int FirstChoiceY = 115;
    private const int ChoicePitch = 22;
    private const int RoadInset = 164;
    private const int RoadExtraHeight = 33;

    private CampaignRun? _run;
    private int _encounter = -1;
    private int _dismissed = -1;
    private int _answeredAt = -1;
    private bool _outcome;
    private (int Id, int Def, int Scene, int Tick)? _drawn;
    private Label? _title;
    private Label? _where;
    private Label? _text;
    private Label? _footer;
    private Panel? _well;
    private RoadsideMiniature? _roadside;
    private ScrollContainer? _story;
    private Button? _continue;
    private readonly List<(Button Button, Label Caption, Label Detail)> _options = new();
    private Tween? _tween;
    private Control? _face;
    private int _faceOf = -1;

    /// <summary>Raised when the card closes, so the map may run on.</summary>
    public event Action? Closed;

    /// <summary>The encounter shown, or -1.</summary>
    public int Showing => Visible ? _encounter : -1;

    public override void _Ready()
    {
        Widgets.Skin(this, "panel_title");
        Visible = false;
        _title = Widgets.Text(string.Empty, TextStyle.Title, new Vector2(14, 9), new Vector2(DialogWidth - 44, 18), UiPalette.GoldHi);
        _title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        AddChild(_title);
        _where = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(15, 29), new Vector2(DialogWidth - 44, 12), UiPalette.Muted);
        _where.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        AddChild(_where);
        _well = Widgets.Panel("well", new Vector2(12, 47), new Vector2(DialogWidth - 24, 61));
        AddChild(_well);
        _story = new ScrollContainer
        {
            Position = new Vector2(19, 53),
            Size = new Vector2(DialogWidth - 38, 49),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _text = Widgets.Text(string.Empty, TextStyle.Body, Vector2.Zero);
        _text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _story.AddChild(_text);
        AddChild(_story);

        StyleBox focus = UiTheme.Flat(Colors.Transparent, UiTheme.Accent, UiTheme.RadiusControl);
        for (int i = 0; i < MaxOptions; i++)
        {
            int choice = i;
            Button button = Widgets.Button(string.Empty, new Vector2(12, FirstChoiceY + i * ChoicePitch), new Vector2(DialogWidth - 24, 20), small: true);
            button.FocusMode = FocusModeEnum.All;
            button.AddThemeStyleboxOverride("focus", focus);
            button.Pressed += () => Choose(choice);
            Label key = Widgets.Text((i + 1).ToString(), TextStyle.Small, new Vector2(8, 3), new Vector2(14, 14), UiPalette.Gold);
            Label caption = Widgets.Text(string.Empty, TextStyle.Body, new Vector2(24, 2), new Vector2(button.Size.X - 32, 16));
            caption.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            Label detail = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(0, 3), new Vector2(0, 14), UiPalette.CreamLo, HorizontalAlignment.Right);
            detail.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            button.AddChild(key);
            button.AddChild(caption);
            button.AddChild(detail);
            AddChild(button);
            _options.Add((button, caption, detail));
        }

        Button close = PanelChrome.CloseButton(DialogWidth, "Esc", () => HotkeyButtons.Send(Key.Escape));
        close.Position = new Vector2(DialogWidth - 27, 8);
        close.TooltipText = Loc.T("미뤄 둔 이야기는 저잣거리에서 다시 열 수 있다") + " [Esc]";
        AddChild(close);
        _footer = Widgets.Text(string.Empty, TextStyle.Muted, Vector2.Zero, new Vector2(DialogWidth - 32, 13));
        AddChild(_footer);
        _continue = Widgets.Button(Loc.T("계속"), Vector2.Zero, new Vector2(65, 20), primary: true, small: true);
        _continue.Pressed += () => Hide(notify: true);
        _continue.Hide();
        AddChild(_continue);
        SizeCard(0);
    }

    /// <summary>Opens the card when the hero has an encounter waiting that was not set aside; true when it just opened.</summary>
    public bool Watch(CampaignRun run)
    {
        _run = run ?? throw new ArgumentNullException(nameof(run));
        if (_outcome)
        {
            return false;
        }

        ActiveEncounter? active = run.HeroMode && run.Hero is { IsAlive: true } hero ? run.World.EncounterOf(hero.Id) : null;
        if (active is null)
        {
            if (Visible && _answeredAt >= 0)
            {
                // The answer ended the encounter: show what came of it until a key closes the card.
                _outcome = true;
                Refresh();
            }
            else if (Visible)
            {
                Hide(notify: true);
            }

            return false;
        }

        if (active.Id == _dismissed)
        {
            return false;
        }

        bool opened = !Visible;
        _encounter = active.Id;
        if (opened)
        {
            _story!.ScrollVertical = 0;
        }

        var stamp = (active.Id, active.Def, active.Scene, run.World.Tick);
        if (opened || _drawn != stamp)
        {
            Refresh();
            _drawn = stamp;
        }

        if (opened)
        {
            Visible = true;
            GameAudio.Play("question_001", -6f, 200);
            if (!UiFx.Still)
            {
                _tween?.Kill();
                Modulate = new Color(1f, 1f, 1f, 0f);
                Scale = new Vector2(0.92f, 0.92f);
                _tween = CreateTween().SetParallel();
                _tween.TweenProperty(this, "modulate:a", 1f, 0.14);
                _tween.TweenProperty(this, "scale", Vector2.One, 0.2).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                _tween.Chain().TweenCallback(Callable.From(() => _tween = null));
            }
        }

        return opened;
    }

    private void Hide(bool notify)
    {
        Visible = false;
        _outcome = false;
        _answeredAt = -1;
        if (notify)
        {
            Closed?.Invoke();
        }
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            if (_outcome)
            {
                // The outcome card closes on a click as it does on a key.
                HotkeyButtons.Send(Key.Enter);
            }

            AcceptEvent();
        }
    }

    /// <summary>Keys while the card is open; returns true when the key was the card's.</summary>
    public bool HandleKey(InputEventKey key)
    {
        if (_run is null || !Visible)
        {
            return false;
        }

        if (_outcome)
        {
            if (key.Keycode is Key.Enter or Key.KpEnter or Key.Escape or Key.Space or Key.E)
            {
                Hide(notify: true);
            }

            return true;
        }

        if (key.Keycode == Key.Escape)
        {
            // Set the scene aside: it waits until it runs out, and the town screen can bring it back.
            _dismissed = _encounter;
            Hide(notify: true);
            return true;
        }

        int option = key.Keycode switch
        {
            Key.Key1 or Key.Kp1 => 0,
            Key.Key2 or Key.Kp2 => 1,
            Key.Key3 or Key.Kp3 => 2,
            Key.Key4 or Key.Kp4 => 3,
            Key.Key5 or Key.Kp5 => 4,
            Key.Key6 or Key.Kp6 => 5,
            _ => -1,
        };
        if (option < 0)
        {
            return key.Keycode is not (Key.Tab or Key.T or Key.C or Key.N);
        }

        Choose(option);
        return true;
    }

    private void Choose(int option)
    {
        if (_run?.Hero is not { } hero || _outcome || !Visible)
        {
            return;
        }

        CampaignWorld world = _run.World;
        if (world.EncounterOf(hero.Id) is not { } active)
        {
            return;
        }

        EncounterScene scene = world.SceneOf(active);
        if (option >= scene.Options.Count)
        {
            return;
        }

        string? why = world.AnswerObstacle(hero, scene.Options[option]);
        if (why is not null)
        {
            GameAudio.Play("error_001", -10f, 100);
            _footer!.Text = LifeText.Obstacle(why);
            _footer.AddThemeColorOverride("font_color", UiPalette.Vermilion);
            return;
        }

        _answeredAt = world.Tick;
        _run.AnswerEncounter(option);
        if (!_run.Time.Running)
        {
            _run.StepOnce();
        }

        GameAudio.Play("select_002", -6f, 100);
        _story!.ScrollVertical = 0;
        Watch(_run);
    }

    /// <summary>Brings back a scene set aside with Esc.</summary>
    public void Recall(CampaignRun run)
    {
        _dismissed = -1;
        _drawn = null;
        Watch(run);
    }

    /// <summary>The face of the one the hero meets beside the scene text, or none when the scene has nobody.</summary>
    private void ShowFace(CampaignWorld world, int other)
    {
        if (other == _faceOf && (_face is not null || other < 0))
        {
            return;
        }

        _face?.QueueFree();
        _face = null;
        _faceOf = other;
        Character? person = world.CharacterById(other);
        Texture2D? picture = PortraitArt.ForCharacter(world, person, _run!.HeroId, 64, bust: true);
        if (picture is not null && person is not null)
        {
            Color trim = new Color(world.Content.GetCulture(person.Culture).Palette.Accent1);
            _face = Widgets.Portrait(picture, 48, trim, new Vector2(DialogWidth - 68, 51), maxHeight: 48);
            AddChild(_face);
            ShaderMaterial? alive = PortraitLife.MaterialOf(_face);
            alive?.SetShaderParameter("motes", 1f);
            PortraitLife.Speak(alive, this, 2.6);
        }
    }

    private void LayoutStory(bool roadside)
    {
        if (roadside && _roadside is null)
        {
            _roadside = new RoadsideMiniature { Position = new Vector2(12, 47) };
            AddChild(_roadside);
        }

        if (_roadside is not null)
        {
            _roadside.Visible = roadside;
            _roadside.Stage = 0;
        }

        int inset = roadside ? RoadInset : 0;
        int extra = roadside ? RoadExtraHeight : 0;
        _well!.Position = new Vector2(12 + inset, 47);
        _well.Size = new Vector2(DialogWidth - 24 - inset, 61 + extra);
        _story!.Position = new Vector2(19 + inset, 53);
        _story.Size = new Vector2(DialogWidth - 38 - inset - (_face is null ? 0 : 57), 49 + extra);
        _text!.SizeFlagsVertical = roadside ? SizeFlags.ExpandFill : SizeFlags.Fill;
        _text.VerticalAlignment = roadside ? VerticalAlignment.Center : VerticalAlignment.Top;
        for (int i = 0; i < _options.Count; ++i)
            _options[i].Button.Position = new Vector2(12, FirstChoiceY + extra + i * ChoicePitch);
    }

    private void Refresh()
    {
        if (_run is null || _run.Hero is not { } hero)
        {
            return;
        }

        CampaignWorld world = _run.World;
        if (_outcome)
        {
            ShowOutcome(world, hero);
            return;
        }

        if (world.EncounterOf(hero.Id) is not { } active)
        {
            return;
        }

        EncounterDef def = world.EncounterList[active.Def];
        EncounterScene scene = world.SceneOf(active);
        _title!.Text = def.Names.Local();
        string other = world.CharacterById(active.Other) is { } o ? $"{o.Shown()}, " : string.Empty;
        if (active.Venture >= 0 && world.Ventures.FirstOrDefault(v => v.Id == active.Venture) is { } venture)
        {
            other = Loc.F("내 {0}, ", world.VentureList[venture.Def].Names.Local());
        }

        _where!.Text = Loc.F("{0}{1}, {2}까지", other, _run.RegionName(active.Region), _run.DayText(active.ExpiresDay));
        ShowFace(world, active.Other);
        LayoutStory(active.Other < 0 && def.Id.Value == "core:encounter/wounded_soldier"
            && active.Region >= 0 && world.RegionData(active.Region).Id.Value == "core:region/huinmoe");
        string said = LatestFresh(world, hero);
        string story = LifeText.Fill(_run, scene.Text.Local(), active.Other, active.Region);
        if (_roadside is { Visible: true })
            story = story.Replace(". ", ".\n", StringComparison.Ordinal);
        _text!.Text = (said.Length > 0 ? said + "\n\n" : string.Empty) + story;
        for (int i = 0; i < _options.Count; i++)
        {
            (Button button, Label caption, Label detail) = _options[i];
            button.Visible = i < scene.Options.Count;
            if (!button.Visible)
            {
                continue;
            }

            EncounterOption option = scene.Options[i];
            string? why = world.AnswerObstacle(hero, option);
            var parts = new List<string>();
            if (option.Cost > 0)
            {
                parts.Add(Loc.F("은 {0}", option.Cost));
            }

            if (option.Check is { } check)
            {
                parts.Add($"{LifeText.AbilityName(check.Ability)}{(check.Skill is not null ? "+" + LifeText.SkillName(world, check.Skill) : string.Empty)} {world.CheckChance(hero, check)}%");
            }

            button.Disabled = why is not null;
            caption.Text = LifeText.Fill(_run, option.Names.Local(), active.Other, active.Region);
            if (why is not null)
            {
                parts.Add(LifeText.Obstacle(why));
            }

            detail.Text = string.Join(", ", parts);
            float detailWidth = detail.Text.Length == 0 ? 0 : Math.Min(button.Size.X * 0.48f,
                PixelFont.Small.GetStringSize(detail.Text, fontSize: PixelFont.SmallSize).X + 10);
            detail.Position = new Vector2(button.Size.X - detailWidth - 8, detail.Position.Y);
            detail.Size = new Vector2(detailWidth, detail.Size.Y);
            detail.Visible = detailWidth > 0;
            caption.Size = new Vector2(detail.Position.X - caption.Position.X - 6, caption.Size.Y);
            caption.AddThemeColorOverride("font_color", why is null ? UiPalette.Cream : UiPalette.Muted);
            detail.AddThemeColorOverride("font_color", why is null ? UiPalette.CreamLo : UiPalette.Muted);
            button.AccessibilityName = caption.Text;
            button.AccessibilityDescription = detail.Text;
            button.TooltipText = detail.Text.Length == 0 ? caption.Text : $"{caption.Text}\n{detail.Text}";
        }

        SizeCard(scene.Options.Count);
        _continue!.Hide();
        _footer!.Text = Loc.T("답하는 동안 시간이 멈춘다");
        _footer.AddThemeColorOverride("font_color", UiPalette.Muted);
    }

    private void SizeCard(int choices)
    {
        int extra = _roadside is { Visible: true } ? RoadExtraHeight : 0;
        int height = FirstChoiceY + extra + choices * ChoicePitch + (_outcome ? 42 : 21);
        Position = new Vector2((640 - DialogWidth) / 2f, (360 - height) / 2f - 12);
        Size = new Vector2(DialogWidth, height);
        PivotOffset = Size / 2f;
        _footer!.Position = new Vector2(14, height - 19);
        _continue!.Position = new Vector2(DialogWidth - 12 - _continue.Size.X, height - 8 - _continue.Size.Y);
    }

    /// <summary>What the hero's last answer brought, when it was given from this card.</summary>
    private string LatestFresh(CampaignWorld world, Character hero)
    {
        if (_answeredAt < 0)
        {
            return string.Empty;
        }

        IReadOnlyList<LifeNote> notes = world.LifeNotes;
        for (int i = notes.Count - 1; i >= 0; i--)
        {
            LifeNote note = notes[i];
            if (note.Person == hero.Id && note.Tick >= _answeredAt && note.Kind == LifeNoteKind.Encounter)
            {
                // The one met shows how it went: glad at a success, cross at a failure.
                ShaderMaterial? face = PortraitLife.MaterialOf(_face);
                PortraitLife.SetMood(face, note.Success ? 0.85f : 0f, note.Success ? 0f : 0.6f, 0f);
                return OutcomeLine(world, note);
            }
        }

        return string.Empty;
    }

    private string OutcomeLine(CampaignWorld world, LifeNote note)
    {
        if (note.Def < 0 || note.Def >= world.EncounterList.Count)
        {
            return string.Empty;
        }

        EncounterDef def = world.EncounterList[note.Def];
        if (note.Detail < 0 || note.Detail >= def.Scenes.Count || note.Option < 0 || note.Option >= def.Scenes[note.Detail].Options.Count)
        {
            return string.Empty;
        }

        EncounterOption option = def.Scenes[note.Detail].Options[note.Option];
        // The rider illustrates the route the soldier describes after receiving care.
        if (_outcome && _roadside is { Visible: true } && note.Success
            && def.Id.Value == "core:encounter/wounded_soldier"
            && option.Effects.Any(e => e.Kind == LifeEffectKind.Skill && e.Skill?.Value == "core:skill/medicine"))
            _roadside.Stage = 1;
        LocalizedText? said = note.Success ? option.Text : option.FailText ?? option.Text;
        string verdict = option.Check is null ? string.Empty : note.Success ? Loc.T("[성공] ") : Loc.T("[실패] ");
        string numbers = LifeText.Deltas(note with { Silver = note.Silver - option.Cost });
        string body = said is null ? string.Empty : LifeText.Fill(_run!, said.Local(), note.Other, note.Region);
        if (_outcome && _roadside is { Visible: true } && body.Length > 0 && numbers.Length > 0)
            return $"{verdict}{body}\n\n({numbers})";
        return $"{verdict}{body}{(numbers.Length > 0 ? $" ({numbers})" : string.Empty)}";
    }

    private void ShowOutcome(CampaignWorld world, Character hero)
    {
        string said = LatestFresh(world, hero);
        _text!.Text = said.Length > 0 ? said : Loc.T("일이 끝났다.");
        foreach (var choice in _options)
        {
            choice.Button.Hide();
        }

        SizeCard(0);
        _footer!.Text = string.Empty;
        _continue!.Show();
    }
}
