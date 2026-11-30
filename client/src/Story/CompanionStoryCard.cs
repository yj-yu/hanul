using System;
using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Story;

/// <summary>
/// The card that opens when a companion tells the hero their past: the painted scene, the chapter, what they ask, the
/// test and its price, and the hero's answer (help, turn away, or think it over while the days of waiting run).
/// </summary>
public partial class CompanionStoryCard : Panel
{
    private const int CardWidth = 420;
    private const int Banner = 62;
    private const int Lift = Banner - 20;
    private const int CardHeight = 222 + Lift;

    private CampaignRun? _run;
    private CompanionStory? _story;
    private Label? _chip;
    private PanelContainer? _chipBox;
    private Label? _title;
    private Label? _text;
    private Label? _test;
    private TextureRect? _scene;
    private Button? _help;
    private Tween? _tween;

    /// <summary>Raised when the card closes, so the map may run on.</summary>
    public event Action? Closed;

    public override void _Ready()
    {
        Position = new Vector2((640 - CardWidth) / 2f, (360 - CardHeight) / 2f);
        Size = new Vector2(CardWidth, CardHeight);
        MouseFilter = MouseFilterEnum.Stop;
        Widgets.Skin(this, "panel_title");
        Visible = false;

        var frame = new Control { Position = new Vector2(6, 6), Size = new Vector2(CardWidth - 12, Banner - 4), ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
        _scene = new TextureRect
        {
            Size = frame.Size,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            TextureFilter = TextureFilterEnum.Nearest,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        frame.AddChild(_scene);
        frame.AddChild(new ColorRect { Position = new Vector2(0, frame.Size.Y - 14), Size = new Vector2(frame.Size.X, 14), Color = new Color(0f, 0f, 0f, 0.35f), MouseFilter = MouseFilterEnum.Ignore });
        AddChild(frame);

        _chipBox = Widgets.Chip("chip_gold");
        _chipBox.Position = new Vector2(12, 8);
        _chip = new Label { MouseFilter = MouseFilterEnum.Ignore };
        Widgets.Style(_chip, TextStyle.Small, UiPalette.OnGold);
        _chipBox.AddChild(_chip);
        AddChild(_chipBox);

        _title = Widgets.Text(string.Empty, TextStyle.Title, new Vector2(12, 28 + Lift), new Vector2(CardWidth - 24, 20), UiPalette.GoldHi);
        _title.ClipText = true;
        AddChild(_title);
        AddChild(Widgets.Panel("well", new Vector2(8, 54 + Lift), new Vector2(CardWidth - 16, 70)));
        _text = Widgets.Text(string.Empty, TextStyle.Body, new Vector2(16, 59 + Lift), new Vector2(CardWidth - 32, 62));
        _text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _text.ClipText = true;
        AddChild(_text);
        _test = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(14, 128 + Lift), new Vector2(CardWidth - 28, 14));
        _test.ClipText = true;
        AddChild(_test);

        _help = Widgets.Button(Loc.T("1. 돕는다"), new Vector2(12, 148 + Lift), new Vector2(CardWidth - 24, 26), primary: true, icon: "heart");
        _help.Alignment = HorizontalAlignment.Left;
        _help.Pressed += () => Answer(true);
        AddChild(_help);
        Button away = Widgets.Button(Loc.T("2. 외면한다"), new Vector2(12, 180 + Lift), new Vector2(200, 26));
        away.Alignment = HorizontalAlignment.Left;
        away.Pressed += () => Answer(false);
        AddChild(away);
        Button later = Widgets.Button(Loc.T("생각해 본다"), new Vector2(CardWidth - 136, 180 + Lift), new Vector2(124, 26), small: true);
        later.TooltipText = Loc.F("{0}일 안에 대화 메뉴의 '동료의 사연'으로 답할 수 있다", CampaignWorld.StoryWait);
        later.Pressed += Close;
        AddChild(later);
    }

    /// <summary>Opens the card for a story the hero's companion just told; false when it is already open or not the viewer's.</summary>
    public bool Show(CampaignRun run, CompanionStory story)
    {
        _run = run ?? throw new ArgumentNullException(nameof(run));
        if (Visible || story.Hero != run.HeroId || story.Status != StoryStatus.Told)
        {
            return false;
        }

        _story = story;
        CampaignWorld world = run.World;
        StoryDef def = world.StoryDefOf(story);
        Character? companion = world.CharacterById(story.Person);
        int chapter = world.ChapterOf(def);
        _chip!.Text = chapter > 1
            ? Loc.F("동료의 사연 · {0}장 · {1}", chapter, run.PersonName(story.Person))
            : Loc.F("동료의 사연 · {0}", run.PersonName(story.Person));
        _chipBox!.Size = Vector2.Zero;
        _title!.Text = def.Names.Local();
        _scene!.Texture = StoryScenes.Get(def.Scene ?? "inn_lamp");
        _text!.Text = def.Text.Local();
        string test = Loc.F("함께 시험할 능력: {0} · 목표 {1}", def.Ability == "valour" ? Loc.T("무용") : CityText.AbilityName(def.Ability), def.Difficulty);
        if (run.Hero is { } hero && companion is not null)
        {
            test += Loc.F(" · 오늘의 점수 {0}", world.StoryScore(hero, companion, def, world.Day));
        }

        _test!.Text = test + (def.Cost > 0 ? Loc.F(" · 은 {0}", def.Cost) : string.Empty);
        bool silver = run.Hero is { } h && h.Silver < def.Cost;
        _help!.Disabled = silver;
        _help.Text = silver ? Loc.F("1. 돕는다 (은이 {0} 모자라다)", def.Cost - run.Hero!.Silver) : Loc.T("1. 돕는다");
        Visible = true;
        GameAudio.Play("bookOpen", -6f, 100);
        if (!UiFx.Still)
        {
            _tween?.Kill();
            PivotOffset = Size / 2;
            Modulate = new Color(1f, 1f, 1f, 0f);
            Scale = new Vector2(0.92f, 0.92f);
            _tween = CreateTween().SetParallel();
            _tween.TweenProperty(this, "modulate:a", 1f, 0.16);
            _tween.TweenProperty(this, "scale", Vector2.One, 0.22).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        }

        return true;
    }

    private void Answer(bool help)
    {
        if (_run is not { } run || _story is null || (help && _help!.Disabled))
        {
            return;
        }

        string who = run.PersonName(_story.Person);
        StoryDef def = run.World.StoryDefOf(_story);
        run.Note(help ? Loc.F("{0}의 사연 '{1}'을(를) 돕는다", who, def.Names.Local()) : Loc.F("{0}의 사연을 외면한다", who));
        run.AnswerStory(help);
        GameAudio.Play("bookFlip2", -6f, 100);
        Close();
    }

    private void Close()
    {
        Visible = false;
        _story = null;
        Closed?.Invoke();
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true })
        {
            AcceptEvent();
        }
    }

    /// <summary>Keys while the card is open: 1 helps, 2 turns away, Esc thinks it over; it keeps the rest.</summary>
    public bool HandleKey(InputEventKey key)
    {
        if (!Visible)
        {
            return false;
        }

        switch (key.Keycode)
        {
            case Key.Key1 or Key.Kp1:
                Answer(true);
                break;
            case Key.Key2 or Key.Kp2:
                Answer(false);
                break;
            case Key.Escape:
                Close();
                break;
        }

        return true;
    }
}
