using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.Ui;

namespace Hanul.Client;

/// <summary>
/// The world and the menus use independent cameras. The engine keeps its 640×360 world
/// coordinates for hit testing, picking and camera tracking. A phone point is 1/360 of
/// the short side. Only the scene is reframed; the deck always covers the safe screen.
/// </summary>
public partial class TouchDeck
{
    internal static bool Portrait { get; private set; }
    internal static bool PhoneStream { get; private set; }

    private enum Page
    {
        Play, Pause, Settings, Guide, Library, Save, Load, Leave, Details, Journal, Training, Candidates, Forces, MarchPlan, Chart,
    }

    private enum TouchKind { Button, Stick, Key, Pan, Action }

    private sealed record Target(Rect2 Box, Action? Run, Key Key = Key.None, TouchKind Kind = TouchKind.Button,
        bool Round = false, Action<Vector2>? Pick = null)
    {
        internal bool Contains(Vector2 at) => Round ? at.DistanceTo(Box.GetCenter()) <= Box.Size.X / 2 : Box.HasPoint(at);
    }

    private const float PhoneWidth = 360f;
    private const float Middle = PhoneWidth / 2;
    private const float Margin = 16;
    private const float Across = PhoneWidth - 2 * Margin;
    private static readonly Vector2 WorldCenter = new(320, 180);
    private readonly List<Target> _targets = new(32);
    private readonly Dictionary<int, Target> _presses = [];
    private readonly Dictionary<int, Vector2> _dragAt = [];
    private readonly Stack<Page> _pages = [];
    private Page _page;
    private Transform2D _stage = Transform2D.Identity;
    private Transform2D _toCanvas;
    private Rect2 _playArea;
    private float _height;
    private float _top;
    private float _bottom;
    private float _screenHeight;
    private float _viewScale;
    private Vector2 _viewPoint;
    private bool _ownsPause;
    private static bool OffHand => GameOptions.PhoneLeftHand;
    private int _guideStep;
    private double _paintAfter;
    private double _noticeUntil;
    private string _notice = "";
    private volatile bool _busy;
    private string _progress = "";
    private Action? _afterPaint;
    private int _loadFrames;
    private int _sheetIndex;
    private string? _confirmSlot;
    private IReadOnlyList<SaveSlotInfo> _slots = [];
    private double Now => Time.GetTicksMsec() / 1000.0;
    private float Available => _bottom - _top;

    private void EnterPortrait()
    {
        _page = Page.Play;
        _pages.Clear();
        Unpause();
        _busy = false;
        _progress = "";
        _afterPaint = null;
        _notice = "";
        _targets.Clear();
        _viewScale = 1;
        _viewPoint = WorldCenter;
        _guideStep = _sheetIndex = 0;
        _confirmSlot = null;
        _paintAfter = 0;
        ResetPhoneScenes();
        if (_scene is TitleScene title) title.PreparePhone();
        if (_scene is BattleScene battle) battle.SetPhoneHud(true);
        if (_scene != null) GD.Print("Portrait scene ", _scene.SceneFilePath);
    }

    private void SizePortrait()
    {
        Window window = GetWindow();
        Vector2 pixels = window.Size;
        if (pixels.X <= 0 || pixels.Y <= 0) return;
        ResetInput();
        Size = new(PhoneWidth, PhoneWidth * pixels.Y / pixels.X);
        _screenHeight = Size.Y;
        _height = PhoneStream ? Mathf.Min(_screenHeight, _streamHeight) : _screenHeight;
        _top = 0;
        _bottom = _height;
        if (OS.HasFeature("mobile"))
        {
            var safe = DisplayServer.GetDisplaySafeArea();
            if (safe.HasArea())
            {
                _top = Mathf.Clamp(safe.Position.Y / pixels.X * PhoneWidth, 0, 65);
                _bottom -= Mathf.Clamp((pixels.Y - safe.End.Y) / pixels.X * PhoneWidth, 0, 48);
            }
        }
        // Tablets and split windows keep the same minimum design height and centre the deck.
        float inset = 0;
        if (Available < 556)
        {
            float reduce = Mathf.Max(.1f, Available / 556f);
            _top /= reduce;
            _bottom /= reduce;
            _screenHeight /= reduce;
            _height /= reduce;
            inset = Middle * (1 / reduce - 1);
        }
        _toCanvas = new Transform2D(new Vector2(640f / (PhoneWidth + 2 * inset), 0), new Vector2(0, 360f / _screenHeight),
            new Vector2(inset * 640 / (PhoneWidth + 2 * inset), 0));
        _targets.Clear();
        Reframe();
        QueueRedraw();
        GD.Print($"Portrait layout 360 x {_height:0} safe {_top:0}..{_bottom:0}");
    }

    private void Reframe()
    {
        if (_height <= 0) return;
        // Full phone pages cover every pixel of the atlas and street. Stop
        // their offscreen draws, preserving the clock, camera and scene quality.
        if (_scene is CampaignScene campaign && IsInstanceValid(campaign))
            campaign.PhoneCovered = _page == Page.Details ? Reading : _page != Page.Play;
        Rect2 area = new(0, _top, PhoneWidth, Available);
        float scale = PhoneWidth / 640;
        Vector2 focus = WorldCenter;
        if (_page == Page.Details)
        {
            area = DetailArea;
            scale = _viewScale;
            focus = _viewPoint;
        }
        else if (_page == Page.Play)
        {
            if (_scene is BattleScene battle) BattleFrame(battle, ref area, ref scale, ref focus);
            if (_scene is CampaignScene map) CampaignFrame(map, ref area, ref scale, ref focus);
        }

        _playArea = area;
        var t = new Transform2D(new Vector2(scale, 0), new Vector2(0, scale), area.GetCenter() - focus * scale);
        var canvas = _toCanvas * t;
        if (_stage == t && GetViewport().GlobalCanvasTransform == canvas) return;
        _stage = t;
        GetViewport().GlobalCanvasTransform = canvas;
        GetParent<CanvasLayer>().Transform = t.AffineInverse();
        QueueRedraw();
    }

    private void UpdatePortrait(double delta)
    {
        if (PhoneStream) ReadStream();
        GlideBook(delta);
        if (_afterPaint != null && --_loadFrames <= 0)
        {
            var action = _afterPaint;
            _afterPaint = null;
            action();
        }
        if (!IsInstanceValid(_scene) || _scene != GetTree().CurrentScene) return;
        if (_busy && _afterPaint == null && Now > _noticeUntil) _busy = false;
        if (_notice.Length > 0 && Now > _noticeUntil)
        {
            _notice = "";
            QueueRedraw();
        }
        if (Now < _paintAfter) return;
        _paintAfter = Now + (_scene is BattleScene ? .075 : .14);
        UpdatePhoneScene();
        Reframe();
        if (_busy || _scene is not TitleScene || _page == Page.Details) QueueRedraw();
    }

    private void Loading(string label, Action action)
    {
        ResetInput();
        _busy = true;
        _progress = label;
        _notice = "";
        _noticeUntil = Now + 12;
        _afterPaint = action;
        _loadFrames = 2;
        QueueRedraw();
    }

    private void Message(string text)
    {
        _busy = false;
        _notice = text;
        _noticeUntil = Now + 3;
        QueueRedraw();
    }

    private void GoTo(Page next)
    {
        if (next == _page) return;
        _pages.Push(_page);
        ShowPage(next);
    }

    private void BackPage()
    {
        ShowPage(_pages.TryPop(out Page previous) ? previous : Page.Play);
    }

    private void ResumePlay()
    {
        _pages.Clear();
        ShowPage(Page.Play);
    }

    private void ShowPage(Page next)
    {
        ResetInput();
        _targets.Clear();
        _notice = "";
        if (_page == Page.MarchPlan && _scene is CampaignScene map) map.PhoneRejectOrder(next == Page.Play);
        if (_page == Page.Candidates) _originalHero = _newHero = null;
        _page = next;
        if (next == Page.Pause) GD.Print("Portrait menu opened");
        if (next is Page.Pause or Page.Journal or Page.Forces or Page.MarchPlan or Page.Chart && !GetTree().Paused && PhoneMenu?.PauseTree == true)
        {
            GetTree().Paused = true;
            _ownsPause = true;
        }
        if (next == Page.Play) Unpause();
        if (next == Page.Guide) { _guideStep = 0; GD.Print("Phone control guide opened"); }
        if (next is Page.Load or Page.Save)
        {
            _slots = SaveSlots.List();
            _confirmSlot = null;
            _sheetIndex = 0;
        }
        if (next == Page.Details)
        {
            _viewPoint = WorldCenter;
            _viewScale = 1;
            if (_scene is TitleScene or BattleScene) ClearBook();
        }
        SetDetailMode(next == Page.Details);
        if (next == Page.Details && _scene is TitleScene or BattleScene) UpdateBook();
        Reframe();
        QueueRedraw();
    }

    private void Unpause()
    {
        if (_ownsPause) GetTree().Paused = false;
        _ownsPause = false;
    }

    private void ShutdownPortrait()
    {
        _remoteEnded = true;
        if (_scene is CampaignScene campaign && IsInstanceValid(campaign)) campaign.PhoneCovered = false;
        if (PhoneStream) RenderingServer.FramePostDraw -= ReadyToStream;
        Unpause();
        GetViewport().GlobalCanvasTransform = Transform2D.Identity;
    }

    private GameMenu? PhoneMenu => _scene switch
    {
        TitleScene title => title.PhoneMenu,
        BattleScene battle => battle.PhoneMenu,
        CampaignScene campaign => campaign.PhoneMenu,
        _ => null,
    };

    private void PhoneBack()
    {
        if (_busy) return;
        if (_editor != null) { CloseName(); return; }
        if (_page == Page.Details) { ExitDetail(); return; }
        if (_page != Page.Play) { BackPage(); return; }
        switch (_scene)
        {
            case TitleScene title:
                if (title.PhoneSetup != null) { title.ClosePhoneSetup(); QueueRedraw(); }
                else GoTo(Page.Guide);
                break;
            case HeroSetupScene:
                CampaignHandoff.ClearHeroChoice();
                SceneFade.Go(GetTree(), Main.TitleScenePath);
                break;
            case CampaignScene { PhoneMarch: true } map: map.PhoneCommand("map.march_target"); break;
            case CampaignScene { PhoneWalking: true, PhoneIntroduction: null } walk: walk.PhoneClose(); break;
            default: GoTo(Page.Pause); break;
        }
    }

    private void DrawPortrait()
    {
        _targets.Clear();
        if (_height <= 0) return;
        if (_busy || !IsInstanceValid(_scene) || _scene is Main) DrawLoading();
        else if (_page != Page.Play) DrawPage();
        else switch (_scene)
        {
            case TitleScene title: DrawPhoneTitle(title); break;
            case HeroSetupScene hero: DrawHero(hero); break;
            case BattleScene battle: DrawBattle(battle); break;
            case CampaignScene map: DrawCampaign(map); break;
            default: DrawLoading(); break;
        }
        if (_notice.Length > 0)
        {
            var toast = new Rect2(12, _bottom - 125, 336, 54);
            Box(toast, new("111d2b"), LineGold, 12);
            Paragraph(_notice, toast.Grow(-7), 14, Paper, 2, true);
        }
        if (_rename != null) DrawEditor();
        if (_screenHeight > _height) DrawRect(new(0, _height, PhoneWidth, _screenHeight - _height), Night);
        if (_height > 0)
        {
            DrawRect(new(-720, -1, 720, _screenHeight + 2), Night);
            DrawRect(new(360, -1, 720, _screenHeight + 2), Night);
        }
    }

    private void PortraitInput(InputEvent input)
    {
        if (input is InputEventScreenTouch touch)
        {
            GetViewport().SetInputAsHandled();
            TouchPoint(touch.Index, touch.Canceled ? 'c' : touch.Pressed ? 'd' : 'u', _stage * touch.Position);
        }
        else if (input is InputEventScreenDrag drag)
        {
            GetViewport().SetInputAsHandled();
            TouchPoint(drag.Index, 'm', _stage * drag.Position);
        }
        else if (input is InputEventKey { Keycode: Key.Escape, Pressed: true, Echo: false } && (_page != Page.Details || Reading || _rename != null))
        {
            GetViewport().SetInputAsHandled();
            PhoneBack();
        }
    }

    private void Dismiss()
    {
        if (_scene is HeroSetupScene) { PhoneBack(); return; }
        // The overlay handles Escape itself while reading. Send Back directly
        // to the panel so it cannot come back here as a second press.
        if (_scene is TitleScene title) { title.ClosePhonePage(); return; }
        if (_scene is CampaignScene map) { map.PhoneClose(); return; }
        Tap(Key.Escape);
    }

    private void TouchPoint(int id, char phase, Vector2 at)
    {
        if (_page == Page.Chart && !_busy && TouchChart(id, phase, at)) return;
        if (_rename == null && Reading && SlideBook(id,phase,at)) return;
        if (phase is 'u' or 'c')
        {
            if (_presses.Remove(id, out var pressed))
            {
                _dragAt.Remove(id);
                Release(id, phase == 'c');
                if (phase == 'u' && !_busy && pressed.Kind == TouchKind.Button && pressed.Contains(at))
                {
                    pressed.Run?.Invoke();
                    pressed.Pick?.Invoke(at);
                    _targets.Clear();
                    Reframe();
                }
                QueueRedraw();
            }
            else Release(id, phase == 'c');
            return;
        }
        if (_busy || _scene == null) return;
        if (phase == 'm')
        {
            if (_stick == id) Move(at);
            else if (_dragAt.TryGetValue(id, out var last))
            {
                PanDetail(at - last);
                _dragAt[id] = at;
            }
            else if (_screen.ContainsKey(id)) Drag(id, _stage.AffineInverse() * at);
            return;
        }
        if (phase != 'd' || _presses.ContainsKey(id) || _screen.ContainsKey(id)) return;
        for (int j = _targets.Count - 1; j >= 0; j--)
        {
            Target t = _targets[j];
            if (!t.Contains(at)) continue;
            _presses[id] = t;
            switch (t.Kind)
            {
                case TouchKind.Stick:
                    if (_stick == -1) { _stick = id; _center = t.Box.GetCenter(); Move(at); }
                    break;
                case TouchKind.Key: t.Run?.Invoke(); Hold(id, t.Key); break;
                case TouchKind.Pan: _dragAt[id] = at; break;
                case TouchKind.Action: t.Run?.Invoke(); break;
            }
            QueueRedraw();
            return;
        }
        if (Reading || !_playArea.HasPoint(at)) return;
        if (_page == Page.Play && _scene is CampaignScene { PhoneIntroduction: not null } or CampaignScene { PhoneBattle: true }) return;
        if (_page == Page.Details && _panMode)
        {
            _dragAt[id] = at;
            _presses[id] = new Target(_playArea, null, Kind: TouchKind.Pan);
            return;
        }
        if (_page != Page.Details && !(_page == Page.Play && _scene is BattleScene or CampaignScene)) return;
        var point = _stage.AffineInverse() * at;
        if (point.X is < 0 or > 640 || point.Y is < 0 or > 360) return;
        _screen[id] = point;
        if (_screen.Count > 1)
        {
            EndGesture();
            Pinch();
            return;
        }
        _gesture = true;
        _origin = _last = point;
        _delay = .42;
        Motion(point);
    }

    private void ReleasePhoneButtons()
    {
        _presses.Clear();
        _chartTouches.Clear();
        _swipe = -1;
        _sliding = false;
        _fling = 0;
        if (_scene is BattleScene battle && IsInstanceValid(battle)) battle.CancelPhoneStrike();
        _dragAt.Clear();
    }
}
