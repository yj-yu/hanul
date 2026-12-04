using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Story;

/// <summary>
/// The card that opens when the saga turns for the viewer: a world beat, one of their court's or their hero's.
/// It holds the map still until it is read; several beats at once wait in turn.
/// </summary>
public partial class SagaCard : Panel
{
    private const int CardWidth = 420;
    private const int Banner = 62;
    // The act chip sits on the picture, so the rest of the card moves down by less than the picture's height.
    private const int Lift = Banner - 20;
    private const int CardHeight = 178 + Lift;
    private const int TextHeight = 80;
    private const int AnswerStride = 32;
    private const int VisibleAnswers = 4;
    private const int MaxReadingHeight = 340;

    private readonly Queue<int> _waiting = new();
    private CampaignRun? _run;
    private int _showing = -1;
    private Label? _act;
    private PanelContainer? _actChip;
    private Label? _title;
    private Label? _text;
    private ScrollContainer? _textScroll;
    private ScrollContainer? _answerScroll;
    private VBoxContainer? _answerRows;
    private Button? _moreAnswers;
    private Label? _more;
    private Button? _read;
    private Button? _go;
    private Button? _defer;
    private Button? _readMore;
    private HBoxContainer? _hints;
    private Panel? _well;
    private TextureRect? _scene;
    private readonly List<(int Option, Button Button)> _answers = new();
    private bool _asking;
    private Tween? _tween;

    /// <summary>Raised when the last waiting card closes, so the map may run on.</summary>
    public event Action? Closed;

    /// <summary>Raised when the player asks to read the beat in the codex.</summary>
    public event Action<int>? ReadPressed;

    public override void _Ready()
    {
        Position = new Vector2((640 - CardWidth) / 2f, 70);
        Size = new Vector2(CardWidth, CardHeight);
        MouseFilter = MouseFilterEnum.Stop;
        Widgets.Skin(this, "panel_title");
        Visible = false;

        // The painted scene of the beat, a strip cut from the middle of the 320x150 picture.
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
        var fade = new ColorRect { Position = new Vector2(0, frame.Size.Y - 14), Size = new Vector2(frame.Size.X, 14), Color = new Color(0f, 0f, 0f, 0.35f), MouseFilter = MouseFilterEnum.Ignore };
        frame.AddChild(fade);
        AddChild(frame);

        _actChip = Widgets.Chip("chip_gold");
        _actChip.Position = new Vector2(12, 8);
        _act = new Label { MouseFilter = MouseFilterEnum.Ignore };
        Widgets.Style(_act, TextStyle.Small, UiPalette.OnGold);
        _actChip.AddChild(_act);
        AddChild(_actChip);
        _more = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(CardWidth - 112, 32 + Lift), new Vector2(100, 12), align: HorizontalAlignment.Right);
        AddChild(_more);
        _title = Widgets.Text(string.Empty, TextStyle.Title, new Vector2(12, 28 + Lift), new Vector2(CardWidth - 130, 20), UiPalette.GoldHi);
        _title.ClipText = true;
        AddChild(_title);
        _well = Widgets.Panel("well", new Vector2(8, 54 + Lift), new Vector2(CardWidth - 16, TextHeight + 8));
        AddChild(_well);
        _textScroll = new ScrollContainer
        {
            Position = new Vector2(16, 59 + Lift),
            Size = new Vector2(CardWidth - 32, TextHeight),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        AddChild(_textScroll);
        _text = Widgets.Text(string.Empty, TextStyle.Body, Vector2.Zero);
        _text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _textScroll.AddChild(_text);

        _answerScroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            FollowFocus = true,
            Visible = false,
        };
        AddChild(_answerScroll);
        Widgets.StyleVerticalScroll(_answerScroll);
        _answerRows = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _answerRows.AddThemeConstantOverride("separation", AnswerStride - 26);
        _answerScroll.AddChild(_answerRows);

        Button read = Widgets.Button(Loc.T("도감에서 보기"), new Vector2(CardWidth - 214, CardHeight - 30), new Vector2(110, 22), icon: "book", small: true);
        _read = read;
        read.Pressed += () =>
        {
            int beat = _showing;
            _waiting.Clear();
            Hide(notify: true);
            ReadPressed?.Invoke(beat);
        };
        AddChild(read);
        Button go = Widgets.Button(Loc.T("계속"), new Vector2(CardWidth - 98, CardHeight - 30), new Vector2(86, 22), primary: true);
        go.Pressed += Next;
        _go = go;
        AddChild(go);
        _defer = Widgets.Button(Loc.T("나중에 선택"), Vector2.Zero, new Vector2(118, 22), small: true);
        _defer.TooltipText = Loc.T("기한이 지나면 답이 정해집니다.");
        _defer.Pressed += Next;
        _defer.Hide();
        AddChild(_defer);
        HBoxContainer hints = Widgets.KeyHints(Loc.T("Enter:계속|G:도감"), 5);
        hints.Position = new Vector2(14, CardHeight - 25);
        _hints = hints;
        AddChild(hints);

        _readMore = Widgets.Button(Loc.T("본문 더 읽기"), new Vector2(14, CardHeight - 30), new Vector2(118, 22), small: true);
        _readMore.FocusMode = FocusModeEnum.None;
        _readMore.TooltipText = "Page Down";
        _readMore.Pressed += () => _textScroll.ScrollVertical += ReadingPage;
        _readMore.Hide();

        _moreAnswers = Widgets.Button(Loc.T("다른 선택지"), Vector2.Zero, new Vector2(104, 22), small: true);
        _moreAnswers.FocusMode = FocusModeEnum.None;
        _moreAnswers.TooltipText = Loc.T("Tab 키로 선택지를 이동합니다.");
        _moreAnswers.Pressed += () =>
        {
            VScrollBar bar = _answerScroll.GetVScrollBar();
            _answerScroll.ScrollVertical = bar.Value + bar.Page < bar.MaxValue - 1
                ? _answerScroll.ScrollVertical + AnswerStride * VisibleAnswers : 0;
        };
        _moreAnswers.Hide();
        AddChild(_moreAnswers);
        AddChild(_readMore);
        VScrollBar scroll = _textScroll.GetVScrollBar();
        scroll.Changed += UpdateReadingControls;
        scroll.ValueChanged += _ => UpdateReadingControls();
    }

    private int ReadingPage => (int)_textScroll!.Size.Y - 16;

    private void UpdateReadingControls()
    {
        VScrollBar scroll = _textScroll!.GetVScrollBar();
        bool more = scroll.Value + scroll.Page < scroll.MaxValue - 1;
        _readMore!.Visible = more;
        _hints!.Visible = !_asking && !more;
    }

    private void FitCard(int answers)
    {
        int displayed = Math.Min(answers, VisibleAnswers);
        int baseHeight = CardHeight + displayed * AnswerStride;
        float extra = Math.Clamp(MaxReadingHeight - baseHeight, -40, 36);
        float height = baseHeight + extra;
        Size = new Vector2(CardWidth, height);
        Position = new Vector2(Position.X, Mathf.Max(4f, (360f - height) / 2f));
        _well!.Size = new Vector2(_well.Size.X, TextHeight + 8 + extra);
        _textScroll!.Size = new Vector2(_textScroll.Size.X, TextHeight + extra);

        _read!.Visible = !_asking;
        _go!.Visible = !_asking;
        _read.Position = new Vector2(CardWidth - 214, height - 34);
        _go.Position = new Vector2(CardWidth - 98, height - 34);
        _defer!.Visible = _asking;
        _defer.Position = new Vector2(CardWidth - 244, height - 34);
        _readMore!.Position = new Vector2(14, height - 34);
        _hints!.Position = new Vector2(14, height - 25);
        _answerScroll!.Position = new Vector2(16, CardHeight + extra - 34);
        _answerScroll.Size = new Vector2(CardWidth - 32, Math.Max(0, displayed * AnswerStride - 6));
        _answerScroll.ScrollVertical = 0;
        _answerScroll.Visible = answers > 0;
        _moreAnswers!.Position = new Vector2(CardWidth - 116, height - 34);
        _moreAnswers.Visible = answers > displayed;
        UpdateReadingControls();
    }

    /// <summary>Lays the card out for a plain beat, or for a question with an answer button per option.</summary>
    private void Layout(CampaignRun run, int logIndex)
    {
        foreach (var answer in _answers)
        {
            _answerRows!.RemoveChild(answer.Button);
            answer.Button.QueueFree();
        }

        _answers.Clear();
        SagaEntry entry = run.World.SagaLog[logIndex];
        SagaBeatDef beat = run.World.SagaBeats[entry.Beat];
        _asking = beat.Options.Count > 0 && run.CanAnswer(logIndex);
        int[] choices = _asking
            ? Enumerable.Range(0, beat.Options.Count).Where(option => run.World.SagaChoiceKnown(entry, beat.Options[option])).ToArray()
            : Array.Empty<int>();
        FitCard(choices.Length);
        for (int i = 0; i < choices.Length; i++)
        {
            int row = i;
            int option = choices[row];
            (string name, _) = SagaText.Option(run, entry, option);
            SagaOption choice = beat.Options[option];
            if (run.World.PreviewSagaBuildDays(entry, choice) is int constructionDays)
            {
                name += Loc.F(" ({0}일 공사)", constructionDays);
            }

            if (choice.RegionalJudgment is { Cost: > 0 } judgment)
            {
                name += Loc.F(" (국고 {0}푼)", judgment.Cost);
            }

            if (choice.ConstructionTrial is { } trial)
            {
                name += Loc.F(" (국고 {0}푼)", trial.Cost);
            }

            if (choice.TaxEdict is { Cost: > 0 } edict)
            {
                name += Loc.F(" (국고 {0}푼)", edict.Cost);
            }

            if (choice.PeaceTribute is { } tribute)
            {
                name += Loc.F(" (국고 {0}푼)", tribute);
            }

            if (choice.PersonalCost > 0)
            {
                name += Loc.F(" (소지금 {0}푼)", choice.PersonalCost);
            }

            if (choice.RationCost > 0)
            {
                name += Loc.F(" (길양식 {0}끼)", choice.RationCost);
            }

            if (choice.RegionalJudgment is { Grain: > 0 } grant)
            {
                name += Loc.F(" (곳간 식량 {0})", grant.Grain);
            }

            if (choice.ObservanceAid is { Grain: > 0 } aid)
            {
                name += Loc.F(" (곳간 식량 {0})", aid.Grain);
            }

            var answerSize = new Vector2(0, 26);
            Button answer = Widgets.Button(string.Empty, Vector2.Zero, answerSize, primary: i == 0);
            answer.CustomMinimumSize = answerSize;
            answer.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            SetChoiceAvailability(answer, choice, run.World.SagaChoiceObstacle(entry, choice));
            answer.Alignment = HorizontalAlignment.Left;
            answer.FocusMode = FocusModeEnum.All;
            var focus = new StyleBoxFlat { BgColor = Colors.Transparent, BorderColor = UiPalette.GoldHi };
            focus.SetBorderWidthAll(1);
            focus.SetCornerRadiusAll(5);
            answer.AddThemeStyleboxOverride("focus", focus);
            answer.ClipText = true;
            answer.Text = $"{i + 1}. {name}";
            answer.Size = answerSize;
            answer.Pressed += () => Answer(row);
            _answerRows!.AddChild(answer);
            _answers.Add((option, answer));
        }
    }

    private static void SetChoiceAvailability(Button button, SagaOption choice, string? obstacle)
    {
        button.Disabled = obstacle is not null;
        button.TooltipText = obstacle switch
        {
            "held" => Loc.T("이 고을을 다스리는 조정만 판결을 집행할 수 있다."),
            "silver" => Loc.T("국고가 부족하다."),
            "peaceOffer" => Loc.T("이 조건으로 휴전할 상대가 없다."),
            "houseOffer" => Loc.T("가주와 같은 고을에 머물러야 하며, 그 가문에 다른 후계자가 없어야 한다."),
            "personalSilver" => Loc.T("소지금이 부족하다."),
            "rationVisit" => Loc.T("이 고을에 머물러야 길양식을 건넬 수 있다."),
            "packedRations" => Loc.T("챙겨 둔 길양식이 부족하다."),
            "observanceVisit" => Loc.T("현장에 있어야 배급을 도울 수 있다."),
            "observanceShared" => Loc.T("이미 다른 사람이 배급을 열었다."),
            "observanceGrain" => Loc.T("곳간에 배급할 식량이 부족하다."),
            "judgmentGrain" when choice.RegionalJudgment is { GrainReserve: > 0 } cost =>
                Loc.F("곳간에 식량 {0}을 남겨야 한다.", cost.GrainReserve),
            "judgmentGrain" => Loc.T("곳간에 배급할 식량이 부족하다."),
            "grainRoute" => Loc.T("식량을 보낼 길이 막혀 있다."),
            "grainCapacity" => Loc.T("받는 고을에 식량을 들일 자리가 부족하다."),
            "spared" => Loc.T("이 고을의 재해가 이미 끝났다."),
            "reliefTaken" => Loc.T("다른 사람이 이미 구호를 맡았다."),
            "reliefClosed" => Loc.T("지금은 이 재해에 새 구호 의뢰를 낼 수 없다."),
            "work" => Loc.T("지금은 대업에 이 조건을 적용할 수 없다."),
            "workTerms" => Loc.T("이 대업의 조건은 이미 정해졌다."),
            "reliefBorder" => Loc.T("지금은 이 관문으로 구호 수레를 보낼 수 없다."),
            "reliefNeutral" => Loc.T("양쪽 관문을 드나들 수 있는 사람이 수레를 보내야 한다."),
            _ when choice.ConstructionHold is { } hold => Loc.F("답장까지 공사 중단, 회의일부터 최대 {0}일", hold.Days),
            _ when choice.ConstructionTrial is { Days: > 0 } trial => Loc.F("공사 기간 {0}일 연장", trial.Days),
            _ when choice.WonderTerms is { } terms => Loc.F("대업 유지 기간 {0:+0;-0;0}일, 지역 질서 {1:+0;-0;0}", terms.Days, terms.Order),
            _ when choice.RegionalJudgment is { ReliefDays: > 0 } local => Loc.F("피해 기간 최대 {0}일 단축, 지역 질서 {1:+0;-0;0}", local.ReliefDays, local.Order),
            _ when choice.RegionalJudgment is { Grain: > 0, GrainReserve: > 0 } local =>
                Loc.F("곳간에 식량 {0}을 남긴다. 지역 질서 {1:+0;-0;0}", local.GrainReserve, local.Order),
            _ when choice.RegionalJudgment is { Order: not 0 } local => Loc.F("지역 질서 {0:+0;-0;0}", local.Order),
            _ => string.Empty,
        };
    }

    /// <summary>The viewer answers the question on the card: the choice goes to the war, and the card tells what came of it.</summary>
    private void Answer(int row)
    {
        CampaignRun run = _run!;
        if (!_asking || _showing < 0 || _answers[row].Button.Disabled)
        {
            return;
        }

        (int option, Button button) = _answers[row];
        SagaEntry entry = run.World.SagaLog[_showing];
        SagaOption choice = run.World.SagaBeats[entry.Beat].Options[option];
        if (run.World.SagaChoiceObstacle(entry, choice) is { } obstacle)
        {
            SetChoiceAvailability(button, choice, obstacle);
            return;
        }

        run.AnswerSaga(_showing, option);
        if (!run.StepOnce())
        {
            Hide(notify: true);
            return;
        }

        if (run.World.SagaChosen(_showing) != option)
        {
            Layout(run, _showing);
            return;
        }

        (string name, string text) = SagaText.Option(run, run.World.SagaLog[_showing], option);
        _text!.Text = $"“{name}”\n{text}";
        _textScroll!.ScrollVertical = 0;
        _asking = false;
        foreach (var answer in _answers)
        {
            _answerRows!.RemoveChild(answer.Button);
            answer.Button.QueueFree();
        }

        _answers.Clear();
        FitCard(0);
        GameAudio.Play("bookFlip2", -6f, 100);
        if (!UiFx.Still)
        {
            UiFx.Punch(this, 0.04f);
        }
    }

    /// <summary>Queues the beats of the saga log the viewer has not seen yet; true when the card just opened.</summary>
    public bool Watch(CampaignRun run)
    {
        _run = run ?? throw new ArgumentNullException(nameof(run));
        IReadOnlyList<SagaEntry> log = run.World.SagaLog;
        while (run.SagaShown < log.Count)
        {
            int index = run.SagaShown++;
            if (index != _showing && run.Concerns(log[index]))
            {
                _waiting.Enqueue(index);
            }
        }

        if (Visible || _waiting.Count == 0)
        {
            if (Visible)
            {
                ShowCount();
                if (_asking)
                {
                    SagaEntry current = log[_showing];
                    var options = run.World.SagaBeats[current.Beat].Options;
                    foreach (var answer in _answers)
                    {
                        SagaOption choice = options[answer.Option];
                        string? obstacle = run.World.SagaChoiceObstacle(current, choice);
                        if (answer.Button.Disabled || obstacle is not null)
                        {
                            SetChoiceAvailability(answer.Button, choice, obstacle);
                        }
                    }
                }
            }

            return false;
        }

        Show(_waiting.Dequeue());
        return true;
    }

    /// <summary>Reopens a question that still belongs to this player, even if they already read its card.</summary>
    public bool ReopenPending(CampaignRun run, int logIndex)
    {
        if (Visible || !run.CanAnswer(logIndex))
        {
            return false;
        }

        _run = run;
        int count = _waiting.Count;
        for (int i = 0; i < count; i++)
        {
            int queued = _waiting.Dequeue();
            if (queued != logIndex)
            {
                _waiting.Enqueue(queued);
            }
        }

        Show(logIndex);
        return true;
    }

    /// <summary>Skips every beat already in the log, so a loaded war or an autoplayed one does not replay them.</summary>
    public static void Catchup(CampaignRun run) => run.SagaShown = run.World.SagaLog.Count;

    private void Show(int logIndex)
    {
        CampaignRun run = _run!;
        SagaEntry entry = run.World.SagaLog[logIndex];
        SagaBeatDef beat = run.World.SagaBeats[entry.Beat];
        _showing = logIndex;
        string who = beat.Scope switch
        {
            SagaScope.World => Loc.T("천추 이야기"),
            SagaScope.Court => run.FactionName(entry.Court),
            _ => run.PersonName(entry.Hero),
        };
        _act!.Text = $"{SagaText.Act(beat.Act)}, {who}, {SagaText.Year(run.World, entry.Day)}";
        _actChip!.Size = Vector2.Zero;
        _title!.Text = beat.Names.Local();
        _scene!.Texture = StoryScenes.Get(StoryScenes.Of(run, entry));
        _text!.Text = run.SagaText(logIndex);
        _textScroll!.ScrollVertical = 0;
        Layout(run, logIndex);
        ShowCount();
        bool opening = !Visible;
        Visible = true;
        GameAudio.Play(beat.Scope == SagaScope.World ? "bookOpen" : "bookFlip3", -6f, 100);
        if (opening && !UiFx.Still)
        {
            _tween?.Kill();
            PivotOffset = Size / 2;
            Modulate = new Color(1f, 1f, 1f, 0f);
            Scale = new Vector2(0.92f, 0.92f);
            _tween = CreateTween().SetParallel();
            _tween.TweenProperty(this, "modulate:a", 1f, 0.16);
            _tween.TweenProperty(this, "scale", Vector2.One, 0.22).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        }
        else if (!UiFx.Still)
        {
            UiFx.Punch(this, 0.05f);
        }
    }

    private void ShowCount() => _more!.Text = _waiting.Count > 0 ? Loc.F("이어서 {0}장", _waiting.Count) : string.Empty;

    private void Next()
    {
        if (_waiting.Count > 0)
        {
            Show(_waiting.Dequeue());
            return;
        }

        Hide(notify: true);
    }

    private void Hide(bool notify)
    {
        Visible = false;
        _showing = -1;
        if (notify)
        {
            Closed?.Invoke();
        }
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true })
        {
            AcceptEvent();
        }
    }

    /// <summary>Keys while the card is open; it keeps them all but the war's pause and speed.</summary>
    public bool HandleKey(InputEventKey key)
    {
        if (!Visible)
        {
            return false;
        }

        if (key.Keycode is Key.Up or Key.Down or Key.Pageup or Key.Pagedown)
        {
            _textScroll!.ScrollVertical += key.Keycode switch
            {
                Key.Up => -16,
                Key.Down => 16,
                Key.Pageup => -ReadingPage,
                _ => ReadingPage,
            };
            return true;
        }

        if (_asking)
        {
            if (key.Keycode == Key.Escape)
            {
                Next();
                return true;
            }

            if (key.Keycode == Key.Tab)
            {
                Button[] enabled = _answers.Select(answer => answer.Button).Where(button => !button.Disabled).ToArray();
                if (enabled.Length > 0)
                {
                    int from = Array.FindIndex(enabled, button => button.HasFocus());
                    int next = from < 0 ? (key.ShiftPressed ? enabled.Length - 1 : 0)
                        : (from + (key.ShiftPressed ? -1 : 1) + enabled.Length) % enabled.Length;
                    enabled[next].GrabFocus();
                    _answerScroll!.EnsureControlVisible(enabled[next]);
                }
                return true;
            }

            int pick = key.Keycode switch
            {
                Key.Key1 or Key.Kp1 => 0,
                Key.Key2 or Key.Kp2 => 1,
                Key.Key3 or Key.Kp3 => 2,
                Key.Key4 or Key.Kp4 => 3,
                Key.Key5 or Key.Kp5 => 4,
                Key.Key6 or Key.Kp6 => 5,
                Key.Key7 or Key.Kp7 => 6,
                Key.Key8 or Key.Kp8 => 7,
                Key.Key9 or Key.Kp9 => 8,
                Key.Enter or Key.KpEnter => _answers.FindIndex(answer => answer.Button.HasFocus()),
                _ => -1,
            };
            if (pick >= 0 && pick < _answers.Count)
            {
                Answer(pick);
            }

            return true;
        }

        switch (key.Keycode)
        {
            case Key.Enter or Key.KpEnter or Key.Space or Key.Escape or Key.E:
                Next();
                return true;
            case Key.G:
            {
                int beat = _showing;
                _waiting.Clear();
                Hide(notify: true);
                ReadPressed?.Invoke(beat);
                return true;
            }
        }

        return true;
    }
}
