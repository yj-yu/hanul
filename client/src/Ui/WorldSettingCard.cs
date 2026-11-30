using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.Story;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Ui;

/// <summary>
/// The world setting of a new game (세계 설정): the age the war opens in and which story chains play. Each chain is a
/// toggle; the age's quiet chains start switched off and can still be switched on. Opened from the new-game card.
/// </summary>
public sealed partial class WorldSettingCard : Control
{
    private const float CardWidth = 420;
    private const float CardHeight = 320;

    private readonly SagaEraDef[] _eras;
    private readonly SagaChainDef[] _chains;
    private readonly bool[] _on;
    private readonly List<Button> _toggles = new();
    private int _era;
    private Panel? _card;
    private Button? _eraButton;
    private Label? _eraAbout;
    private Label? _count;

    public WorldSettingCard(ContentDatabase content)
    {
        ArgumentNullException.ThrowIfNull(content);
        _eras = content.SagaEras.ToArray();
        _chains = content.SagaChains.OrderBy(c => c.Kind == "realm" ? 1 : 0).ThenBy(c => c.Id).ToArray();
        _on = new bool[_chains.Length];
        _era = Math.Max(0, Array.FindIndex(_eras, e => e.Year == CampaignWorld.FirstStrifeYear));
        Size = new Vector2(640, 360);
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        Defaults();
    }

    /// <summary>Raised when the card closes; the new-game card shows the setting it now holds.</summary>
    public event Action? Closed;

    /// <summary>The age picked, or null when there is no age content at all.</summary>
    public SagaEraDef? Era => _eras.Length > 0 ? _eras[_era] : null;

    /// <summary>How many chains will play.</summary>
    public int Playing => _on.Count(on => on);

    public int ChainCount => _chains.Length;

    /// <summary>The setting to hand the new war: the age, and the chains switched away from what that age plays by itself.</summary>
    public SagaSetting Setting()
    {
        var off = new List<ContentId>();
        var on = new List<ContentId>();
        for (int i = 0; i < _chains.Length; i++)
        {
            bool natural = PlaysByItself(_chains[i]);
            if (natural && !_on[i])
            {
                off.Add(_chains[i].Id);
            }
            else if (!natural && _on[i])
            {
                on.Add(_chains[i].Id);
            }
        }

        return new SagaSetting(Era?.Id, off, on);
    }

    /// <summary>Steps the age (from the new-game card's row); the chains go back to what that age plays.</summary>
    public void StepEra(int step)
    {
        if (_eras.Length == 0)
        {
            return;
        }

        _era = ((_era + step) % _eras.Length + _eras.Length) % _eras.Length;
        Defaults();
        Refresh();
    }

    private bool PlaysByItself(SagaChainDef chain) => chain.Default && !(Era?.Quiet.Contains(chain.Id) ?? false);

    private void Defaults()
    {
        for (int i = 0; i < _chains.Length; i++)
        {
            _on[i] = PlaysByItself(_chains[i]);
        }
    }

    public override void _Ready()
    {
        AddChild(new ColorRect { Size = Size, Color = new Color(UiPalette.Void, 0.6f), MouseFilter = MouseFilterEnum.Ignore });
        _card = Widgets.Panel("panel", new Vector2((640 - CardWidth) / 2f, (360 - CardHeight) / 2f), new Vector2(CardWidth, CardHeight));
        _card.PivotOffset = _card.Size / 2f;
        AddChild(_card);
        _card.AddChild(Widgets.Text(Loc.T("세계 설정"), TextStyle.Title, new Vector2(0, 8), new Vector2(CardWidth, 20), UiPalette.GoldHi, HorizontalAlignment.Center));

        _card.AddChild(Widgets.Text(Loc.T("시대"), TextStyle.Muted, new Vector2(18, 41), new Vector2(60, 14)));
        _eraButton = Widgets.Button(string.Empty, new Vector2(70, 36), new Vector2(CardWidth - 88, 22), small: true);
        _eraButton.ClipText = true;
        _eraButton.Pressed += () => StepEra(+1);
        _eraButton.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right })
            {
                StepEra(-1);
            }
        };
        _card.AddChild(_eraButton);
        _eraAbout = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(18, 62), new Vector2(CardWidth - 36, 28));
        _eraAbout.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _card.AddChild(_eraAbout);

        _card.AddChild(Widgets.Text(Loc.T("펼쳐질 이야기"), TextStyle.Muted, new Vector2(18, 94), new Vector2(160, 14)));
        _count = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(CardWidth - 178, 95), new Vector2(160, 12), UiPalette.Gold, HorizontalAlignment.Right);
        _card.AddChild(_count);
        float column = (CardWidth - 40) / 2f;
        for (int i = 0; i < _chains.Length; i++)
        {
            int index = i;
            float x = 18 + (i % 2) * (column + 4);
            float y = 112 + (i / 2) * 20;
            Button toggle = Widgets.Button(string.Empty, new Vector2(x, y), new Vector2(column, 18), small: true);
            toggle.Alignment = HorizontalAlignment.Left;
            toggle.ClipText = true;
            toggle.TooltipText = $"{SagaText.ChainKind(_chains[i])}\n{_chains[i].Summary.Local()}";
            toggle.Pressed += () =>
            {
                _on[index] = !_on[index];
                GameAudio.Play("tick_001", -10f, 30);
                Refresh();
            };
            _card.AddChild(toggle);
            _toggles.Add(toggle);
        }

        Button all = Widgets.Button(Loc.T("모두 켜기"), new Vector2(18, CardHeight - 34), new Vector2(84, 22), small: true);
        all.Pressed += () =>
        {
            Array.Fill(_on, true);
            Refresh();
        };
        _card.AddChild(all);
        Button reset = Widgets.Button(Loc.T("기본값"), new Vector2(108, CardHeight - 34), new Vector2(72, 22), small: true);
        reset.Pressed += () =>
        {
            Defaults();
            Refresh();
        };
        _card.AddChild(reset);
        Button done = Widgets.Button(Loc.T("정했다"), new Vector2(CardWidth - 110, CardHeight - 34), new Vector2(92, 22), primary: true);
        done.Pressed += Close;
        _card.AddChild(done);
        HBoxContainer hints = Widgets.KeyHints(Loc.T("←→:시대|클릭:이야기 켜고 끄기|Esc:닫기"));
        hints.Position = new Vector2((640 - CardWidth) / 2f + 4, (360 + CardHeight) / 2f + 6);
        AddChild(hints);
        Refresh();
    }

    public void Open()
    {
        Visible = true;
        Refresh();
        if (_card is not null)
        {
            UiFx.PopIn(_card);
        }
    }

    public void Close()
    {
        Visible = false;
        Closed?.Invoke();
    }

    /// <summary>Keys while the card is up: left/right for the age, Esc or Enter to close.</summary>
    public bool HandleKey(InputEventKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!Visible || !key.Pressed)
        {
            return false;
        }

        switch (key.Keycode)
        {
            case Key.Left or Key.A:
                StepEra(-1);
                break;
            case Key.Right or Key.D:
                StepEra(+1);
                break;
            case Key.Escape or Key.Enter or Key.KpEnter or Key.E:
                Close();
                break;
        }

        return true;
    }

    private void Refresh()
    {
        if (_eraButton is null || _eraAbout is null || _count is null)
        {
            return;
        }

        SagaEraDef? era = Era;
        _eraButton.Text = era is null ? Loc.T("기본") : $"◀  {era.Names.Local()}  ▶";
        _eraAbout.Text = era?.Summary.Local() ?? string.Empty;
        _count.Text = Loc.F("{0} / {1}개", Playing, _chains.Length);
        for (int i = 0; i < _toggles.Count; i++)
        {
            bool quiet = !PlaysByItself(_chains[i]);
            _toggles[i].Text = (_on[i] ? "■ " : "□ ") + _chains[i].Names.Local() + (quiet ? " · " + Loc.T("잠듦") : string.Empty);
            _toggles[i].AddThemeColorOverride("font_color", _on[i] ? UiPalette.Cream : UiPalette.Muted);
        }
    }
}
