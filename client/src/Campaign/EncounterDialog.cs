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
    private const int DialogHeight = 220;
    private const int MaxOptions = 6;

    private CampaignRun? _run;
    private int _encounter = -1;
    private int _dismissed = -1;
    private int _answeredAt = -1;
    private bool _outcome;
    private Label? _title;
    private Label? _where;
    private Label? _text;
    private Label? _footer;
    private readonly List<Label> _options = new();
    private Tween? _tween;
    private Control? _face;
    private int _faceOf = -1;

    /// <summary>Raised when the card closes, so the map may run on.</summary>
    public event Action? Closed;

    /// <summary>The encounter shown, or -1.</summary>
    public int Showing => Visible ? _encounter : -1;

    public override void _Ready()
    {
        Position = new Vector2((640 - DialogWidth) / 2f, (360 - DialogHeight) / 2f - 14);
        Size = new Vector2(DialogWidth, DialogHeight);
        Widgets.Skin(this, "panel_title");
        Visible = false;
        _title = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(12, 6), new Vector2(DialogWidth - 24, 14), UiPalette.GoldHi);
        AddChild(_title);
        _where = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, 6), new Vector2(DialogWidth - 24, 14), UiPalette.Muted, HorizontalAlignment.Right);
        AddChild(_where);
        AddChild(Widgets.Panel("well", new Vector2(8, 26), new Vector2(DialogWidth - 16, 86)));
        _text = Widgets.Text(string.Empty, TextStyle.Body, new Vector2(14, 30), new Vector2(DialogWidth - 28, 78), UiPalette.Cream);
        _text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _text.ClipText = true;
        AddChild(_text);
        for (int i = 0; i < MaxOptions; i++)
        {
            Label option = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(14, 118 + i * 13), new Vector2(DialogWidth - 28, 12));
            option.ClipText = true;
            option.MouseFilter = MouseFilterEnum.Stop;
            option.MouseDefaultCursorShape = CursorShape.PointingHand;
            Key answer = Key.Key1 + i;
            option.MouseEntered += () => option.Modulate = new Color(1.25f, 1.15f, 0.8f);
            option.MouseExited += () => option.Modulate = Colors.White;
            option.GuiInput += input =>
            {
                if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } && option.Text.Length > 0)
                {
                    // Clicking an answer is the same as pressing its number.
                    HotkeyButtons.Send(answer);
                    option.AcceptEvent();
                }
            };
            AddChild(option);
            _options.Add(option);
        }

        AddChild(PanelChrome.CloseButton(DialogWidth, "Esc", () => HotkeyButtons.Send(Key.Escape)));

        _footer = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(12, DialogHeight - 18), new Vector2(DialogWidth - 24, 12));
        AddChild(_footer);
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
            Visible = true;
            GameAudio.Play("question_001", -6f, 200);
            if (!UiFx.Still)
            {
                _tween?.Kill();
                PivotOffset = Size / 2;
                Modulate = new Color(1f, 1f, 1f, 0f);
                Scale = new Vector2(0.92f, 0.92f);
                _tween = CreateTween().SetParallel();
                _tween.TweenProperty(this, "modulate:a", 1f, 0.14);
                _tween.TweenProperty(this, "scale", Vector2.One, 0.2).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                _tween.Chain().TweenCallback(Callable.From(() => _tween = null));
            }
        }

        Refresh();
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
        CampaignWorld world = _run.World;
        if (option < 0 || _run.Hero is not { } hero || world.EncounterOf(hero.Id) is not { } active)
        {
            return key.Keycode is not (Key.Tab or Key.T or Key.C or Key.N);
        }

        EncounterScene scene = world.SceneOf(active);
        if (option >= scene.Options.Count)
        {
            return true;
        }

        string? why = world.AnswerObstacle(hero, scene.Options[option]);
        if (why is not null)
        {
            GameAudio.Play("error_001", -10f, 100);
            _footer!.Text = LifeText.Obstacle(why);
            return true;
        }

        _answeredAt = world.Tick;
        _run.AnswerEncounter(option);
        if (!_run.Time.Running)
        {
            _run.StepOnce();
        }

        GameAudio.Play("select_002", -6f, 100);
        Watch(_run);
        return true;
    }

    /// <summary>Brings back a scene set aside with Esc.</summary>
    public void Recall(CampaignRun run)
    {
        _dismissed = -1;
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
        float textWidth = DialogWidth - 28;
        if (picture is not null && person is not null)
        {
            Color trim = new Color(world.Content.GetCulture(person.Culture).Palette.Accent1);
            _face = Widgets.Portrait(picture, 64, trim, new Vector2(DialogWidth - 8 - 74, 30));
            AddChild(_face);
            ShaderMaterial? alive = PortraitLife.MaterialOf(_face);
            alive?.SetShaderParameter("motes", 1f);
            PortraitLife.Speak(alive, this, 2.6);
            textWidth -= 78;
        }

        _text!.Size = new Vector2(textWidth, _text.Size.Y);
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
        string other = world.CharacterById(active.Other) is { } o ? $"{o.Shown()} · " : string.Empty;
        if (active.Venture >= 0 && world.Ventures.FirstOrDefault(v => v.Id == active.Venture) is { } venture)
        {
            other = Loc.F("내 {0} · ", world.VentureList[venture.Def].Names.Local());
        }

        _where!.Text = Loc.F("{0}{1} · {2}까지", other, _run.RegionName(active.Region), _run.DayText(active.ExpiresDay));
        ShowFace(world, active.Other);
        string said = LatestFresh(world, hero);
        _text!.Text = (said.Length > 0 ? said + "\n\n" : string.Empty) + LifeText.Fill(_run, scene.Text.Local(), active.Other, active.Region);
        for (int i = 0; i < _options.Count; i++)
        {
            Label label = _options[i];
            if (i >= scene.Options.Count)
            {
                label.Text = string.Empty;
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

            if (why is not null)
            {
                parts.Add(LifeText.Obstacle(why));
            }

            string tail = parts.Count > 0 ? $"  [{string.Join(" · ", parts)}]" : string.Empty;
            label.Text = $"{i + 1}. {LifeText.Fill(_run, option.Names.Local(), active.Other, active.Region)}{tail}";
            label.AddThemeColorOverride("font_color", why is null ? UiPalette.Cream : UiPalette.Muted);
        }

        _footer!.Text = Loc.T("1~6 답하기 · Esc 미뤄두기 (저잣거리 T에서 다시) · 답하는 동안 시간이 멈춘다");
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
        LocalizedText? said = note.Success ? option.Text : option.FailText ?? option.Text;
        string verdict = option.Check is null ? string.Empty : note.Success ? Loc.T("[성공] ") : Loc.T("[실패] ");
        string numbers = LifeText.Deltas(note);
        string body = said is null ? string.Empty : LifeText.Fill(_run!, said.Local(), note.Other, note.Region);
        return $"{verdict}{body}{(numbers.Length > 0 ? $" ({numbers})" : string.Empty)}";
    }

    private void ShowOutcome(CampaignWorld world, Character hero)
    {
        string said = LatestFresh(world, hero);
        _text!.Text = said.Length > 0 ? said : Loc.T("일이 끝났다.");
        foreach (Label label in _options)
        {
            label.Text = string.Empty;
        }

        _footer!.Text = Loc.T("Enter/Esc 닫기");
    }
}
