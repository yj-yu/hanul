using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Battle;

namespace Hanul.Client;

/// <summary>
/// The small card by the cursor in command mode when the chosen squads hover over an enemy (ui-principles 6): how the
/// attack should go (유리 / 백중 / 불리 with the strength share) and the rules that lean it, before the right click.
/// </summary>
public sealed partial class BattleOddsCard : PanelContainer
{
    private Label? _verdict;
    private Label? _why;
    private string _shown = string.Empty;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        AddThemeStyleboxOverride("panel", UiTheme.Flat(UiTheme.SurfaceRaised, UiTheme.HairlineStrong, UiTheme.RadiusCard, shadow: 6, content: new[] { 5, 2, 5, 3 }));
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 0);
        _verdict = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero);
        _why = Widgets.Text(string.Empty, TextStyle.Muted, Vector2.Zero, color: UiPalette.CreamLo);
        column.AddChild(_verdict);
        column.AddChild(_why);
        AddChild(column);
    }

    /// <summary>Shows the estimate beside <paramref name="cursor"/> (canvas pixels), or hides the card when null.</summary>
    public void Show(BattleOdds? odds, Vector2 cursor)
    {
        if (odds is not { } o)
        {
            Visible = false;
            _shown = string.Empty;
            return;
        }

        (string word, Color color) = o.Verdict switch
        {
            OddsVerdict.Favourable => (Loc.T("유리"), UiPalette.Jade),
            OddsVerdict.Unfavourable => (Loc.T("불리"), UiPalette.Vermilion),
            _ => (Loc.T("백중"), UiPalette.Gold),
        };
        string verdict = Loc.F("공격하면 {0} · 우리 힘 {1}%", word, o.Percent);
        string why = Why(o.Reasons);
        string key = verdict + why;
        if (key != _shown)
        {
            _shown = key;
            _verdict!.Text = verdict;
            _verdict.AddThemeColorOverride("font_color", color);
            _why!.Text = why;
            _why.Visible = why.Length > 0;
            Size = GetCombinedMinimumSize();
        }

        bool appearing = !Visible;
        Visible = true;
        Vector2 at = cursor + new Vector2(12, 10);
        at.X = Mathf.Min(at.X, 640 - Size.X - 2);
        at.Y = Mathf.Min(at.Y, 360 - Size.Y - 2);
        Position = at;
        if (appearing)
        {
            UiFx.PopIn(this);
        }
    }

    /// <summary>The rules behind the estimate in a few words each, joined into one line.</summary>
    public static string Why(OddsReason reasons)
    {
        var words = new List<string>();
        void Add(OddsReason flag, string text)
        {
            if ((reasons & flag) != 0)
            {
                words.Add(text);
            }
        }

        Add(OddsReason.PikesOnHorse, Loc.T("창이 말을 막는다"));
        Add(OddsReason.HorseOnPikes, Loc.T("창끝으로 돌격한다"));
        Add(OddsReason.Charge, Loc.T("돌격의 힘"));
        Add(OddsReason.Piercing, Loc.T("갑옷을 뚫는 화살"));
        Add(OddsReason.Numbers, Loc.T("수가 두 배"));
        Add(OddsReason.Outnumbered, Loc.T("수가 절반"));
        Add(OddsReason.TheyWaver, Loc.T("적이 흔들린다"));
        Add(OddsReason.WeWaver, Loc.T("우리가 흔들린다"));
        return string.Join(" · ", words);
    }
}
