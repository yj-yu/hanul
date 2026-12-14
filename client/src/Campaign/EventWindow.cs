using System;
using System.Collections.Generic;
using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The event window (사건 창), after the illustrated event pop-ups of the great dynasty games: a painted scene across the
/// top with the event's name, the faces of the people it concerns (and the artifact, when it is about one), the story,
/// then up to four answers, each showing what it does, the odds of its test and which of the person's traits lean to it
/// or balk at it. Choosing shows how it went (the outcome text, passed or failed) before the window closes. It opens by
/// itself whenever an event waits for the player, and holds the map still while it is open.
/// </summary>
public partial class EventWindow : Panel
{
    private const int W = 468;
    private const int H = 334;
    private const int ArtW = W - 8;
    private const int ArtH = 104;
    private const int Face = 40;
    private const int MaxOptions = 5;
    private const int OptionTop = 200;
    private const int OptionHigh = 29;

    private CampaignRun? _run;
    private PendingCourtEvent? _pending;
    private NextUpCourtEvent? _recommended;
    private CourtEventDef? _def;
    private int _chosen = -1;
    private int _mediator = -1;
    private int _dismissed = -1;
    private bool _outcome;
    private TextureRect? _art;
    private ColorRect? _artTint;
    private Label? _kind;
    private Label? _title;
    private Label? _text;
    private Label? _footer;
    private Control? _faces;
    private Label? _verdict;
    private Label? _outcomeText;
    private Label? _outcomeEffects;
    private readonly List<(Button Button, Label Name, Label Effects, Label Odds)> _options = new();
    private Tween? _tween;

    /// <summary>Raised when the window closes, so the map may run on.</summary>
    public event Action? Closed;

    public override void _Ready()
    {
        Position = new Vector2((640 - W) / 2f, (360 - H) / 2f - 6);
        Size = new Vector2(W, H);
        Widgets.Skin(this, "panel_title");
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        ZIndex = 20;

        // The painted scene, with a dark fade at its foot for the title.
        var frame = new Panel { Position = new Vector2(4, 4), Size = new Vector2(ArtW, ArtH), ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
        frame.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = UiPalette.Well });
        AddChild(frame);
        _art = new TextureRect
        {
            Position = Vector2.Zero,
            Size = new Vector2(ArtW, ArtH),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            TextureFilter = TextureFilterEnum.Nearest,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        frame.AddChild(_art);
        _artTint = new ColorRect { Position = Vector2.Zero, Size = new Vector2(ArtW, ArtH), Color = new Color(0, 0, 0, 0), MouseFilter = MouseFilterEnum.Ignore };
        frame.AddChild(_artTint);
        for (int i = 0; i < 18; i++)
        {
            // A stepped fade (pixel-friendly) from clear to ink under the title.
            frame.AddChild(new ColorRect { Position = new Vector2(0, ArtH - 36 + (i * 2)), Size = new Vector2(ArtW, 2), Color = new Color(UiPalette.Ink, i / 20f), MouseFilter = MouseFilterEnum.Ignore });
        }

        _kind = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, ArtH - 30), new Vector2(ArtW - 16, 12), UiPalette.Gold);
        AddChild(_kind);
        _title = Widgets.Text(string.Empty, TextStyle.Title, new Vector2(12, ArtH - 18), new Vector2(ArtW - 16, 20), UiPalette.GoldHi);
        _title.ClipText = true;
        AddChild(_title);
        AddChild(new ColorRect { Position = new Vector2(4, ArtH + 4), Size = new Vector2(ArtW, 1), Color = UiPalette.GoldLo, MouseFilter = MouseFilterEnum.Ignore });

        _faces = new Control { Position = new Vector2(8, ArtH + 10), Size = new Vector2(Face + 8, 92), MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_faces);
        _text = Widgets.Text(string.Empty, TextStyle.Body, new Vector2(Face + 20, ArtH + 10), new Vector2(W - Face - 30, 82), UiPalette.Cream);
        AddChild(_text);
        _text.ClipText = true;
        _text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _text.Size = new Vector2(W - Face - 30, 82);

        for (int i = 0; i < MaxOptions; i++)
        {
            int index = i;
            Button button = Widgets.Button(string.Empty, new Vector2(10, OptionTop + (i * OptionHigh)), new Vector2(W - 20, OptionHigh - 3), small: true);
            button.Pressed += () => Choose(index);
            AddChild(button);
            Label name = Widgets.Text(string.Empty, TextStyle.Body, new Vector2(8, 1), new Vector2(W - 150, 13), UiPalette.Cream);
            name.MouseFilter = MouseFilterEnum.Ignore;
            button.AddChild(name);
            name.ClipText = true;
            name.Size = new Vector2(W - 150, 13);
            Label effects = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(22, 14), new Vector2(W - 120, 10), UiPalette.CreamLo);
            effects.MouseFilter = MouseFilterEnum.Ignore;
            button.AddChild(effects);
            effects.ClipText = true;
            effects.Size = new Vector2(W - 140, 10);
            Label odds = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(W - 140, 3), new Vector2(110, 10), UiPalette.Sky, HorizontalAlignment.Right);
            odds.MouseFilter = MouseFilterEnum.Ignore;
            button.AddChild(odds);
            _options.Add((button, name, effects, odds));
        }

        _verdict = Widgets.Text(string.Empty, TextStyle.Title, new Vector2(10, OptionTop + 2), new Vector2(W - 20, 20), UiPalette.Jade, HorizontalAlignment.Center);
        AddChild(_verdict);
        _outcomeText = Widgets.Text(string.Empty, TextStyle.Body, new Vector2(20, OptionTop + 20), new Vector2(W - 40, 40), UiPalette.Cream, HorizontalAlignment.Center);
        AddChild(_outcomeText);
        _outcomeText.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _outcomeText.Size = new Vector2(W - 40, 40);
        _outcomeEffects = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(20, OptionTop + 62), new Vector2(W - 40, 12), UiPalette.Gold, HorizontalAlignment.Center);
        AddChild(_outcomeEffects);
        _outcomeEffects.ClipText = true;

        _footer = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(12, H - 16), new Vector2(W - 24, 12), UiPalette.Muted);
        AddChild(_footer);
        _footer.ClipText = true;
        AddChild(PanelChrome.CloseButton(W, "Esc", () => HotkeyButtons.Send(Key.Escape)));
    }

    /// <summary>The pending event shown, or -1.</summary>
    public int Showing => Visible && _pending is not null ? _pending.Id : -1;

    /// <summary>Reopens the exact recommended event, rather than the first automatic event in the queue.</summary>
    internal bool OpenRecommended(CampaignRun run, NextUpCourtEvent target)
    {
        if (Visible || _outcome || _chosen >= 0
            || !target.Matches(run.RecommendedCourtEvent(run.World.PendingCourtEventById(target.PendingId))))
            return false;

        _run = run;
        _recommended = target;
        return Watch(run);
    }

    /// <summary>Opens the window when an event waits for the player and was not set aside; true when it just opened.</summary>
    public bool Watch(CampaignRun run)
    {
        if (_recommended.HasValue && _run != run)
            Hide(notify: true);

        _run = run ?? throw new ArgumentNullException(nameof(run));
        if (_outcome)
        {
            return false;
        }

        if (_chosen >= 0 && _pending is not null)
        {
            if (run.World.PendingCourtEventById(_pending.Id) is null)
            {
                // The answer was taken: show what came of it until a key closes the window.
                _outcome = true;
                ShowOutcome();
            }

            return false;
        }

        PendingCourtEvent? pending;
        if (_recommended is { } target)
        {
            pending = run.World.PendingCourtEventById(target.PendingId);
            if (!target.Matches(run.RecommendedCourtEvent(pending)))
            {
                Hide(notify: true);
                return false;
            }
        }
        else
        {
            pending = run.PlayerPendingEvent();
        }

        if (pending is null || (!_recommended.HasValue && pending.Id == _dismissed)
            || !run.World.Content.TryGetCourtEvent(pending.EventId, out CourtEventDef? def))
        {
            if (Visible)
            {
                Hide(notify: true);
            }

            return false;
        }

        bool opened = !Visible || _pending?.Id != pending.Id;
        _pending = pending;
        _def = def;
        if (opened)
        {
            Fill();
            Visible = true;
            GameAudio.Play(def!.Tone == CourtEventTone.Trouble ? "bong_001" : "question_001", -5f, 200);
            if (!UiFx.Still)
            {
                _tween?.Kill();
                PivotOffset = Size / 2;
                Modulate = new Color(1f, 1f, 1f, 0f);
                Scale = new Vector2(0.9f, 0.9f);
                _tween = CreateTween().SetParallel();
                _tween.TweenProperty(this, "modulate:a", 1f, 0.16);
                _tween.TweenProperty(this, "scale", Vector2.One, 0.24).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                _tween.Chain().TweenCallback(Callable.From(() => _tween = null));
            }
        }
        else
        {
            RefreshFooter();
        }

        return opened;
    }

    /// <summary>Opens a set-aside event again (from the court panel or a menu).</summary>
    public void Recall()
    {
        _dismissed = -1;
    }

    private void Hide(bool notify)
    {
        Visible = false;
        _outcome = false;
        _chosen = -1;
        _pending = null;
        _recommended = null;
        if (notify)
        {
            Closed?.Invoke();
        }
    }

    // ---------------------------------------------------------------- drawing

    private void Fill()
    {
        CampaignRun run = _run!;
        CourtEventDef def = _def!;
        PendingCourtEvent pending = _pending!;
        CampaignWorld world = run.World;
        Character? subject = world.CharacterById(pending.Subject);
        string art = def.Art ?? def.Tone switch
        {
            CourtEventTone.Trouble => "night",
            CourtEventTone.Relief => "feast",
            _ => def.Subject == CourtEventSubject.Road ? "road" : "hall",
        };
        _art!.Texture = EventArt.Get(art);
        _artTint!.Color = def.Tone == CourtEventTone.Trouble ? new Color(0.35f, 0.05f, 0.08f, 0.18f) : new Color(0, 0, 0, 0);
        _kind!.Text = def switch
        {
            { Artifact: true } => Loc.T("보물 이야기"),
            { Other: "house_crown" or "house_favor" or "house_feud" or "house_aid" or "house_truce_review" or "house_memorial" or "house_pact_review" or "house_feud_mediation" } => Loc.T("가문 사건"),
            { Subject: CourtEventSubject.Road } => Loc.T("길 위의 사건"),
            _ => Loc.T("궁정 사건"),
        };
        _title!.Text = def.Names.Local();
        if (world.HouseConnectionForMeeting(pending.Id) is { } tie)
            _kind.Text = Loc.F("가문 사건, {0} {1} 사이에서 시작된 일",
                PeopleText.With(run.PersonName(tie.WitnessA)), run.PersonName(tie.WitnessB));
        _text!.Text = run.CourtEventText(pending);
        _verdict!.Text = string.Empty;
        _outcomeText!.Text = string.Empty;
        _outcomeEffects!.Text = string.Empty;

        // The faces of those it concerns, and the artifact.
        foreach (Node child in _faces!.GetChildren())
        {
            child.QueueFree();
        }

        Control own = Widgets.Portrait(FaceArt.ForHud(PortraitArt.ForCharacter(world, subject, run.HeroId, Face)), Face, UiPalette.Gold, Vector2.Zero);
        _faces.AddChild(own);
        Heraldry.Shared.Badge(own, world, run.Content, subject, new Vector2(Face, Face), small: true);
        float y = Face + 14;
        if (world.CharacterById(pending.Other) is { } other)
        {
            Control face = Widgets.Portrait(FaceArt.ForHud(PortraitArt.ForCharacter(world, other, run.HeroId, Face - 12)),
                Face - 12, UiPalette.Vermilion, new Vector2(6, y));
            _faces.AddChild(face);
            Heraldry.Shared.Badge(face, world, run.Content, other, new Vector2(Face - 12, Face - 12), small: true);
            y += Face;
        }
        else if (def.Artifact && world.EventItemOf(pending) is { } item)
        {
            var icon = new TextureRect
            {
                Texture = ItemIcons.For(item.Def),
                Position = new Vector2(8, y),
                Size = new Vector2(28, 28),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                TextureFilter = TextureFilterEnum.Nearest,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            _faces.AddChild(Widgets.Panel("well", new Vector2(4, y - 4), new Vector2(36, 36)));
            _faces.AddChild(icon);
            _faces.AddChild(Widgets.Text(new string('★', CampaignWorld.StageOf(item)), TextStyle.Small, new Vector2(2, y + 32), new Vector2(44, 10), UiPalette.Gold, HorizontalAlignment.Center));
        }

        HouseMediatorOffer? mediator = run.EventMediator(pending, def);
        _mediator = mediator?.Person.Id ?? -1;
        bool compact = mediator is not null && def.Options.Count >= MaxOptions;
        _text.Size = new Vector2(_text.Size.X, compact ? 76f : 82f);
        for (int i = 0; i < _options.Count; i++)
        {
            (Button button, Label name, Label effects, Label odds) = _options[i];
            if (subject is null || i >= def.Options.Count || !world.CanChooseCourtOption(pending, def.Options[i])
                || CampaignRun.IsMediationOption(def.Options[i]) && mediator is null)
            {
                button.Visible = false;
                continue;
            }

            CourtEventOption option = def.Options[i];
            button.Visible = true;
            button.Disabled = false;
            button.Position = new Vector2(10, compact ? 192 + i * 25 : OptionTop + i * OptionHigh);
            button.Size = new Vector2(W - 20, compact ? 24 : OptionHigh - 3);
            string nature = run.NatureWords(option, subject);
            string caption = run.CourtOptionName(option, mediator);
            name.Text = $"{i + 1}  {caption}{(nature.Length > 0 ? "   " + nature : string.Empty)}";
            name.AddThemeColorOverride("font_color", nature.Contains('★') ? UiPalette.GoldHi : nature.Contains('✕') ? new Color("#f08a80") : UiPalette.Cream);
            string what = run.EffectsLine(option.Effects, pending);
            string? householdHint = option.Effects.Select(effect => run.HousePersonalOptionHint(pending, effect.Kind))
                .FirstOrDefault(hint => hint is not null);
            effects.Text = householdHint ?? (what.Length > 0 ? what : Loc.T("별일 없다"));
            HouseNegotiationMood? mood = option.Check is null
                ? option.Effects.Select(effect => world.HouseProposalMood(pending, effect.Kind)).FirstOrDefault(hint => hint.HasValue)
                : null;
            string response = mood switch
            {
                HouseNegotiationMood.Receptive => Loc.T("동의할 듯함"),
                HouseNegotiationMood.Hesitant => Loc.T("망설이는 기색"),
                HouseNegotiationMood.Opposed => Loc.T("거절할 듯함"),
                _ => string.Empty,
            };
            bool mediation = CampaignRun.IsMediationOption(option) && mediator.HasValue;
            if (mediation)
                response = CampaignRun.HouseMediatorStandingText(mediator!.Value.Standing);
            odds.Text = mood.HasValue || mediation ? response : run.CheckWords(option, subject);
            int chance = world.CheckOdds(option, subject);
            odds.AddThemeColorOverride("font_color", mediation ? UiPalette.CreamLo : mood switch
            {
                HouseNegotiationMood.Receptive => UiPalette.Jade,
                HouseNegotiationMood.Hesitant => UiPalette.Gold,
                HouseNegotiationMood.Opposed => new Color("#f08a80"),
                _ => chance >= 70 ? UiPalette.Jade : chance >= 40 ? UiPalette.Gold : new Color("#f08a80"),
            });
            button.TooltipText = Tooltip(option, pending, subject, response, caption);
        }

        RefreshFooter();
    }

    private string Tooltip(CourtEventOption option, PendingCourtEvent pending, Character subject, string response, string caption)
    {
        CampaignRun run = _run!;
        var lines = new List<string> { caption };
        string effects = run.EffectsLine(option.Effects, pending);
        if (option.Check is not null)
        {
            lines.Add(Loc.F("성공하면: {0}", effects.Length > 0 ? effects : Loc.T("별일 없다")));
            string failure = run.EffectsLine(option.Failure, pending);
            lines.Add(Loc.F("실패하면: {0}", failure.Length > 0 ? failure : Loc.T("별일 없다")));
            lines.Add(run.CheckWords(option, subject));
        }
        else if (effects.Length > 0)
        {
            lines.Add(effects);
        }

        if (response.Length > 0)
            lines.Add(response);

        if (option.Effects.Any(effect => effect.Kind == CourtEffectKind.HouseReconciliation
            && run.World.HouseProposalMood(pending, effect.Kind) == HouseNegotiationMood.Hesitant)
            && run.World.Content.GetCourtEvent(pending.EventId).Other == "house_feud")
            lines.Add(Loc.T("상대가 망설이다 거절하면 다시 이야기할 기회가 앞당겨진다."));

        if (option.Against.Count > 0 && run.NatureWords(option, subject).Contains('✕'))
        {
            lines.Add(Loc.T("성품에 맞지 않아 근심이 늘어난다"));
        }

        if (option.Next is not null)
        {
            lines.Add(Loc.T("이 이야기는 이어진다…"));
        }

        return string.Join("\n", lines);
    }

    private void RefreshFooter()
    {
        if (_run is null || _pending is null || _footer is null)
        {
            return;
        }

        int left = Math.Max(0, _pending.ExpiresDay - _run.World.Day);
        _footer.Text = Loc.F("1~{0} 또는 클릭으로 답한다, Esc 미루기, {1}일 안에 답하지 않으면 성품대로 정해진다", _options.Count(option => option.Button.Visible), left);
    }

    private void ShowOutcome()
    {
        CampaignRun run = _run!;
        CourtEventDef def = _def!;
        PendingCourtEvent pending = _pending!;
        if (_chosen < 0 || _chosen >= def.Options.Count)
        {
            Hide(notify: true);
            return;
        }

        CourtEventOption option = def.Options[_chosen];
        bool? passed = run.OutcomeOf(pending.Id);
        foreach ((Button button, _, _, _) in _options)
        {
            button.Visible = false;
        }

        _verdict!.Text = passed switch
        {
            true => Loc.T("성공"),
            false => Loc.T("실패"),
            _ => option.Names.Local(),
        };
        Color verdictColor = passed == false ? UiPalette.Vermilion : passed == true ? UiPalette.Jade : UiPalette.GoldHi;
        LocalizedText? told = passed == false ? option.FailureText : option.SuccessText;
        _outcomeText!.Text = told is null ? string.Empty : run.EventWords(told.Local(), pending);
        _outcomeEffects!.Text = run.EffectsLine(passed == false ? option.Failure : option.Effects, pending);
        if (run.HouseOutcomeOf(pending.Id) is { HouseEcho: { } house } response)
        {
            (_verdict.Text, verdictColor) = house.Kind switch
            {
                HouseEcho.Mediated => (Loc.T("중재로 서로의 이야기를 들었다"), UiPalette.Jade),
                HouseEcho.MemorialRestored => (Loc.T("빠졌던 이름을 함께 불렀다"), UiPalette.Jade),
                HouseEcho.MemorialRefused => (Loc.T("함께 추모할 수 없었다"), UiPalette.Vermilion),
                HouseEcho.Reconciliation => (Loc.T("화해가 이루어졌다"), UiPalette.Jade),
                HouseEcho.ReconciliationRefused or HouseEcho.TruceReconciliationRefused => (Loc.T("화해를 거절했다"), UiPalette.Vermilion),
                HouseEcho.Truce => (Loc.T("두 집안이 휴전했다"), UiPalette.Jade),
                HouseEcho.TruceRefused => (Loc.T("휴전을 거절했다"), UiPalette.Vermilion),
                HouseEcho.TruceRenewed => (Loc.T("휴전을 연장했다"), UiPalette.Jade),
                HouseEcho.TruceRenewalRefused => (Loc.T("휴전 연장을 거절했다"), UiPalette.Vermilion),
                HouseEcho.PactRenewed => (Loc.T("협력 약속을 이었다"), UiPalette.Jade),
                HouseEcho.PactRenewalRefused => (Loc.T("협력 연장을 거절했다"), UiPalette.Vermilion),
                HouseEcho.Pact or HouseEcho.Repayment or HouseEcho.Aid => (Loc.T("두 집안의 회담"), UiPalette.Jade),
                _ => (Loc.T("두 집안의 회담"), UiPalette.GoldHi),
            };
            _outcomeText.Text = run.HouseEchoLine(response);
            if (house.Kind == HouseEcho.MemorialRestored)
            {
                _outcomeEffects.Text = house.Connection.Regard < 0
                    ? Loc.T("다른 일로 맺힌 원한은 아직 남아 있다.")
                    : Loc.T("두 집안을 갈라놓던 원한이 풀렸다.");
            }
            else
            {
                _outcomeEffects.Text = house.Kind is HouseEcho.Mediated or HouseEcho.ReconciliationRefused or HouseEcho.TruceRefused or HouseEcho.PactRefused
                    or HouseEcho.MemorialRefused && run.World.HouseDiscussionResume(house.Connection) is > 0 and var reopen
                    ? run.HouseDiscussionWait(reopen) : string.Empty;
            }
        }
        else if (option.Effects.Any(effect => effect.Kind is CourtEffectKind.HousePact or CourtEffectKind.HouseRepayment
            or CourtEffectKind.HouseAid or CourtEffectKind.HouseMemorial or CourtEffectKind.HouseMediation
            or CourtEffectKind.HouseReconciliation or CourtEffectKind.HouseRetaliation or CourtEffectKind.HouseTruce))
        {
            _verdict.Text = Loc.T("두 집안의 회담");
            _outcomeText.Text = Loc.T("이야기가 끊겨 아무 약속도 맺지 못했다.");
            _outcomeEffects.Text = string.Empty;
        }
        _verdict.AddThemeColorOverride("font_color", verdictColor);
        _footer!.Text = Loc.T("Enter, 클릭으로 닫는다");
        GameAudio.Play(passed == false ? "error_004" : "confirmation_002", -6f, 200);
        if (!UiFx.Still)
        {
            _verdict.Scale = new Vector2(1.4f, 1.4f);
            _verdict.PivotOffset = _verdict.Size / 2;
            CreateTween().TweenProperty(_verdict, "scale", Vector2.One, 0.25).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        }
    }

    // ---------------------------------------------------------------- input

    private void Choose(int option)
    {
        if (_run is null || _pending is null || _def is null || _chosen >= 0 || option < 0 || option >= _def.Options.Count)
        {
            return;
        }

        if (_recommended is { } target
            && !target.Matches(_run.RecommendedCourtEvent(_run.World.PendingCourtEventById(target.PendingId))))
        {
            Hide(notify: true);
            return;
        }

        bool mediation = CampaignRun.IsMediationOption(_def.Options[option]);
        if (!_run.World.CanChooseCourtOption(_pending, _def.Options[option])
            || mediation && (_mediator < 0 || _run.World.HouseMediatorFor(_pending)?.Id != _mediator))
        {
            Fill();
            return;
        }

        _chosen = option;
        foreach ((Button button, _, _, _) in _options)
        {
            button.Disabled = true;
        }

        _run.ChooseCourtEvent(_pending.Id, option, mediation ? _mediator : -1);
        if (_run.StepOnce() && _run.World.PendingCourtEventById(_pending.Id) is not null)
        {
            _chosen = -1;
            Fill();
        }
        GameAudio.Play("select_002", -8f, 60);
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            if (_outcome)
            {
                Hide(notify: true);
            }

            AcceptEvent();
        }
    }

    /// <summary>Keys while the window is open; returns true when the key was the window's.</summary>
    public bool HandleKey(InputEventKey key)
    {
        if (_run is null || !Visible)
        {
            return false;
        }

        if (_outcome)
        {
            if (key.Keycode is Key.Enter or Key.KpEnter or Key.Escape or Key.Space)
            {
                Hide(notify: true);
            }

            return true;
        }

        if (key.Keycode == Key.Escape)
        {
            // Set it aside: it waits until it runs out, answered by the person's nature if never taken up.
            _dismissed = _pending?.Id ?? -1;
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
            _ => -1,
        };
        if (option >= 0)
        {
            Choose(option);
        }

        return true;
    }
}

/// <summary>The paintings of the event window (client/assets/events), with the story scenes standing in for any not painted.</summary>
public static class EventArt
{
    private static readonly Dictionary<string, Texture2D?> Cache = new();

    /// <summary>The story scene that stands in for an art key with no painting of its own.</summary>
    private static readonly Dictionary<string, string> StandIns = new()
    {
        ["hall"] = "throne_hall", ["court"] = "throne_hall", ["forge"] = "gathering_fire", ["night"] = "moon_pass",
        ["shrine"] = "sea_shrine", ["road"] = "road", ["feast"] = "inn_lamp", ["duel"] = "duel_dusk",
        ["garden"] = "lantern_market", ["battle"] = "strife", ["study"] = "old_towers", ["market"] = "lantern_market",
    };

    public static Texture2D? Get(string key)
    {
        if (Cache.TryGetValue(key, out Texture2D? cached))
        {
            return cached;
        }

        Texture2D? texture = null;
        byte[] bytes = Godot.FileAccess.GetFileAsBytes($"res://assets/events/{key}.png");
        var image = new Image();
        if (bytes.Length > 0 && image.LoadPngFromBuffer(bytes) == Error.Ok)
        {
            texture = ImageTexture.CreateFromImage(image);
        }
        else if (StandIns.TryGetValue(key, out string? scene))
        {
            texture = Hanul.Client.Story.StoryScenes.Get(scene);
        }

        Cache[key] = texture;
        return texture;
    }
}
