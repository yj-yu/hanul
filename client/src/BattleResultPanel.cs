using System.Text;
using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Client;

/// <summary>
/// The end-of-battle card: a victory or defeat banner between the two generals, a card of losses and deeds for
/// each side, the local squads as tags, and what Enter does next. It reads the finished world only, so local and
/// online sessions show the same card.
/// </summary>
public partial class BattleResultPanel : CanvasLayer
{
    private const int Width = 456;
    private const int Height = 250;
    private const int Portrait = 56;
    private const int SideWidth = 206;

    private Label? _banner;
    private Label? _subtitle;
    private Label? _grade;
    private Label? _footer;
    private Panel? _panel;
    private HFlowContainer? _squads;
    private readonly Label?[] _sideTitles = new Label?[2];
    private readonly Label?[] _sideBodies = new Label?[2];
    private readonly List<Control> _portraits = new();
    private ColorRect? _dim;

    public override void _Ready()
    {
        Layer = 10;
        Visible = false;

        _dim = new ColorRect { Color = new Color(UiPalette.Void, 0.6f), MouseFilter = Control.MouseFilterEnum.Ignore };
        _dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_dim);

        _panel = Widgets.Panel("panel_title", new Vector2((640 - Width) / 2f, (360 - Height) / 2f), new Vector2(Width, Height));
        AddChild(_panel);

        _banner = Widgets.Text(string.Empty, TextStyle.Title, new Vector2(Width / 2f - 80, 10), new Vector2(80, 18), align: HorizontalAlignment.Center);
        _banner.Scale = new Vector2(2, 2);
        _banner.AddThemeConstantOverride("outline_size", 2);
        _panel.AddChild(_banner);
        // The grade of the battle, S to D, stamped beside the banner.
        _grade = Widgets.Text(string.Empty, TextStyle.Title, new Vector2(Width / 2f + 86, 8), new Vector2(24, 18), align: HorizontalAlignment.Center);
        _grade.Scale = new Vector2(2, 2);
        _grade.AddThemeConstantOverride("outline_size", 2);
        _panel.AddChild(_grade);
        _panel.AddChild(Widgets.Text("등급", TextStyle.Small, new Vector2(Width / 2f + 96, 46), new Vector2(30, 10), UiPalette.CreamLo, HorizontalAlignment.Center));
        _subtitle = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(80, 48), new Vector2(Width - 160, 30), UiPalette.CreamLo, HorizontalAlignment.Center);
        _subtitle.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _panel.AddChild(_subtitle);

        for (int side = 0; side < 2; side++)
        {
            float x = side == 0 ? 12 : Width - 12 - SideWidth;
            Panel card = Widgets.Panel("card", new Vector2(x, 80), new Vector2(SideWidth, 82));
            _panel.AddChild(card);
            _sideTitles[side] = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(8, 4), new Vector2(SideWidth - 16, 14));
            card.AddChild(_sideTitles[side]);
            _sideBodies[side] = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(8, 20), new Vector2(SideWidth - 16, 60));
            card.AddChild(_sideBodies[side]);
        }

        _squads = new HFlowContainer { Position = new Vector2(12, 170), Size = new Vector2(Width - 24, 40), MouseFilter = Control.MouseFilterEnum.Ignore };
        _squads.AddThemeConstantOverride("h_separation", 4);
        _squads.AddThemeConstantOverride("v_separation", 3);
        _panel.AddChild(_squads);

        _panel.AddChild(new ColorRect { Position = new Vector2(10, Height - 28), Size = new Vector2(Width - 20, 1), Color = new Color(UiPalette.Line, 0.6f), MouseFilter = Control.MouseFilterEnum.Ignore });
        _footer = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, Height - 22), new Vector2(Width - 24, 12), UiPalette.CreamLo, HorizontalAlignment.Center);
        _panel.AddChild(_footer);
    }

    /// <summary>Fills the card from a finished world and shows it.</summary>
    public void Present(BattleWorld world, ContentDatabase content, IReadOnlyDictionary<int, ContentId> sideCulture, int localSide, string footer)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(sideCulture);

        string NameOf(int side) => sideCulture.TryGetValue(side, out ContentId id) ? content.GetCulture(id).Names.Ko : $"side {side}";

        bool draw = world.Winner == 2;
        bool won = !draw && (localSide < 0 || world.Winner == localSide);
        _banner!.Text = draw ? "무승부" : localSide < 0 ? "승부" : won ? "승리" : "패배";
        _banner.AddThemeColorOverride("font_color", draw ? UiPalette.Cream : won ? UiPalette.GoldHi : UiPalette.Vermilion);
        int seconds = System.Math.Max(0, world.EndTick) / SimClock.BattleTicksPerSecond;
        int rallies = 0;
        foreach (Squad squad in world.Squads)
        {
            rallies += squad.Rallies;
        }

        string keeper = draw ? "어느 쪽도 전장을 지키지 못했다" : $"{NameOf(world.Winner)}이 전장을 지켰다";
        int reportSide = localSide >= 0 ? localSide : System.Math.Max(0, world.Winner == 2 ? 0 : world.Winner);
        BattleReport report = BattleReport.For(world, reportSide);
        string stratagems = report.Stratagems.Count == 0
            ? "쓴 계책 없음"
            : "계책: " + string.Join(" · ", report.Stratagems.Select(t => $"{StratagemName(t.Kind)} {t.Count}"));
        _subtitle!.Text = $"{keeper}\n전투 {seconds / 60}분 {seconds % 60}초 · 재집결 {rallies}회\n{stratagems}";
        _grade!.Text = report.Grade.ToString();
        _grade.AddThemeColorOverride("font_color", report.Grade switch
        {
            'S' => UiPalette.GoldHi,
            'A' => UiPalette.Gold,
            'B' => UiPalette.Cream,
            _ => UiPalette.CreamLo,
        });

        foreach (Control old in _portraits)
        {
            old.QueueFree();
        }

        _portraits.Clear();
        for (int side = 0; side < 2; side++)
        {
            if (!sideCulture.TryGetValue(side, out ContentId id))
            {
                continue;
            }

            Color accent = new Color(content.GetCulture(id).Palette.Accent1);
            float x = side == 0 ? 14 : Width - 14 - Portrait - 4;
            Control frame = PortraitArt.Framed(PortraitArt.General(id, 64), Portrait, accent, new Vector2(x, 12));
            _panel!.AddChild(frame);
            _portraits.Add(frame);
            if (side == world.Winner)
            {
                var crown = new TextureRect { Texture = UiKit.Icon("crown"), Position = new Vector2(x + Portrait / 2f - 3, 4), MouseFilter = Control.MouseFilterEnum.Ignore };
                _panel.AddChild(crown);
                _portraits.Add(crown);
            }
        }

        for (int side = 0; side < 2; side++)
        {
            int total = 0;
            int alive = 0;
            int routing = 0;
            int fled = 0;
            foreach (Squad squad in world.Squads)
            {
                if (squad.Side != side)
                {
                    continue;
                }

                total += squad.SoldierCount;
                alive += squad.Alive;
                fled += squad.Fled;
                if (squad.State == SquadState.Routing)
                {
                    routing += squad.Alive;
                }
            }

            int kills = 0;
            int shouts = 0;
            int casts = 0;
            var generals = new StringBuilder();
            foreach (General general in world.Generals)
            {
                if (general.Side != side)
                {
                    continue;
                }

                kills += general.Kills;
                shouts += general.RallyShouts;
                casts += general.SkillCasts;
                generals.Append(general.IsAlive ? "건재" : "전사").Append(' ');
            }

            Color accent = sideCulture.TryGetValue(side, out ContentId cid) ? new Color(content.GetCulture(cid).Palette.Accent1) : UiPalette.Cream;
            _sideTitles[side]!.Text = NameOf(side) + (side == localSide ? " (나)" : string.Empty);
            _sideTitles[side]!.AddThemeColorOverride("font_color", accent.Lerp(UiPalette.Cream, 0.35f));
            _sideBodies[side]!.Text =
                $"생존 {alive + fled}/{total} · 전사 {total - alive - fled}\n"
                + $"탈출 {fled} · 패주 중 {routing}\n"
                + $"장군 {(generals.Length > 0 ? generals.ToString().TrimEnd() : "없음")} · 직접 처치 {kills}\n"
                + $"집결 외침 {shouts} · 문화 기술 {casts}";
        }

        foreach (Node child in _squads!.GetChildren())
        {
            child.QueueFree();
        }

        if (localSide >= 0)
        {
            foreach (Squad squad in world.Squads)
            {
                if (squad.Side != localSide)
                {
                    continue;
                }

                UnitType unit = world.UnitTypeOf(squad);
                string piece = squad.State switch { SquadState.Steady => "chip_jade", SquadState.Wavering => "chip_gold", SquadState.Routing => "chip_red", _ => "chip" };
                PanelContainer chip = Widgets.Chip(piece);
                var label = new Label { Text = $"{unit.Names.Ko} {squad.Alive}/{squad.SoldierCount} · {StateName(squad.State)}" };
                Widgets.Style(label, TextStyle.Small, piece == "chip" ? UiPalette.Cream : UiPalette.OnGold);
                label.RemoveThemeColorOverride("font_shadow_color");
                chip.AddChild(label);
                _squads.AddChild(chip);
            }
        }

        _footer!.Text = footer;
        Visible = true;
        UiFx.PopIn(_panel!);
        UiFx.Punch(_banner, 0.3f);
    }

    /// <summary>Korean name of a stratagem for the report line.</summary>
    public static string StratagemName(StratagemKind kind) => kind switch
    {
        StratagemKind.Flank => "측면 공격",
        StratagemKind.Rear => "배후 공격",
        StratagemKind.Ambush => "매복",
        StratagemKind.Encirclement => "포위",
        StratagemKind.FeignedRetreat => "유인 역습",
        StratagemKind.Duel => "일기토 승",
        _ => "성문 돌파",
    };

    private static string StateName(SquadState state) => state switch
    {
        SquadState.Steady => "굳건",
        SquadState.Wavering => "동요",
        SquadState.Routing => "패주",
        _ => "전멸",
    };
}
