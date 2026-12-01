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
    private const int Portrait = 64;
    private const int SideWidth = 206;
    private const int SiegeSummaryHeight = 28;

    private Label? _banner;
    private Label? _subtitle;
    private Label? _grade;
    private Label? _siegeSummary;
    private ColorRect? _footerDivider;
    private HBoxContainer? _footer;
    private Panel? _panel;
    private Button? _tacticsButton;
    private bool _showTactics;
    private bool _isSiege;
    private HFlowContainer? _squads;
    private readonly List<Panel> _sideCards = new(2);
    private readonly List<Control> _tacticsCards = new(2);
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

        _banner = Widgets.Text(string.Empty, TextStyle.Title, new Vector2(80, 8), new Vector2(Width - 160, 40), align: HorizontalAlignment.Center);
        _banner.AddThemeFontSizeOverride("font_size", 32);
        _banner.AddThemeConstantOverride("outline_size", 3);
        _panel.AddChild(_banner);
        // The grade of the battle, S to D, stamped beside the banner.
        _grade = Widgets.Text(string.Empty, TextStyle.Title, new Vector2(Width / 2f + 96, 10), new Vector2(30, 29), align: HorizontalAlignment.Center);
        _grade.AddThemeFontSizeOverride("font_size", 25);
        _grade.AddThemeConstantOverride("outline_size", 2);
        _panel.AddChild(_grade);
        _panel.AddChild(Widgets.Text(Loc.T("등급"), TextStyle.Small, new Vector2(Width / 2f + 96, 46), new Vector2(30, 10), UiPalette.CreamLo, HorizontalAlignment.Center));
        _subtitle = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(80, 48), new Vector2(Width - 160, 30), UiPalette.CreamLo, HorizontalAlignment.Center);
        _subtitle.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _panel.AddChild(_subtitle);

        for (int side = 0; side < 2; side++)
        {
            float x = side == 0 ? 12 : Width - 12 - SideWidth;
            Panel card = Widgets.Panel("card", new Vector2(x, 80), new Vector2(SideWidth, 82));
            _panel.AddChild(card);
            _sideCards.Add(card);
            _sideTitles[side] = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(8, 4), new Vector2(SideWidth - 16, 14));
            card.AddChild(_sideTitles[side]);
            _sideBodies[side] = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(8, 20), new Vector2(SideWidth - 16, 60));
            card.AddChild(_sideBodies[side]);
        }

        _siegeSummary = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(16, 166),
            new Vector2(Width - 32, SiegeSummaryHeight), UiPalette.GoldHi, HorizontalAlignment.Center);
        _siegeSummary.Name = "SiegeSummary";
        _siegeSummary.Hide();
        _panel.AddChild(_siegeSummary);

        _squads = new HFlowContainer { Position = new Vector2(12, 170), Size = new Vector2(Width - 24, 40), MouseFilter = Control.MouseFilterEnum.Ignore };
        _squads.AddThemeConstantOverride("h_separation", 4);
        _squads.AddThemeConstantOverride("v_separation", 3);
        _panel.AddChild(_squads);

        _footerDivider = new ColorRect { Position = new Vector2(10, Height - 28), Size = new Vector2(Width - 20, 1),
            Color = new Color(UiPalette.Line, 0.6f), MouseFilter = Control.MouseFilterEnum.Ignore };
        _panel.AddChild(_footerDivider);
        _footer = new HBoxContainer { Position = new Vector2(12, Height - 25), Size = new Vector2(Width - 24, 20), Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        _footer.AddThemeConstantOverride("separation", 6);
        _panel.AddChild(_footer);
    }

    private void ShowTactics(bool show)
    {
        _showTactics = show;
        foreach (Panel card in _sideCards)
        {
            card.Visible = !show;
        }
        foreach (Control card in _tacticsCards)
        {
            card.Visible = show;
        }
        _squads!.Visible = !show;
        _siegeSummary!.Visible = !show && _isSiege;
        _tacticsButton!.Text = show ? Loc.T("전과 요약") : Loc.T("전술 기록");
    }

    private Control CreateTacticsCard(BattleWorld world, int side, Color accent)
    {
        float x = side == 0 ? 12 : Width - 12 - SideWidth;
        int height = Height - 116 + (_isSiege ? SiegeSummaryHeight : 0);
        Panel card = Widgets.Panel("card", new Vector2(x, 80), new Vector2(SideWidth, height));
        card.AddChild(Widgets.Text(_sideTitles[side]!.Text, TextStyle.Heading, new Vector2(8, 4),
            new Vector2(SideWidth - 16, 14), accent));
        card.AddChild(Widgets.Text(Loc.T("측후면 피격과 포위"), TextStyle.Small,
            new Vector2(8, 21), new Vector2(SideWidth - 16, 11), UiPalette.CreamLo));
        var scroll = new ScrollContainer
        {
            Position = new Vector2(8, 35),
            Size = new Vector2(SideWidth - 16, height - 40),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        var rows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        rows.AddThemeConstantOverride("separation", 2);
        scroll.AddChild(rows);
        card.AddChild(scroll);

        Squad[] exposed = world.Squads
            .Where(squad => squad.Side == side && (squad.FlankHits > 0 || squad.RearHits > 0 || squad.TimesEncircled > 0))
            .OrderByDescending(squad => squad.TimesEncircled)
            .ThenByDescending(squad => squad.FlankHits + squad.RearHits)
            .ThenBy(squad => squad.Id)
            .ToArray();
        if (exposed.Length == 0)
        {
            rows.AddChild(Widgets.Text(Loc.T("기록된 피격과 포위 없음"), TextStyle.Small, Vector2.Zero, color: UiPalette.CreamLo));
        }
        foreach (Squad squad in exposed)
        {
            var row = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Pass };
            row.AddThemeConstantOverride("separation", 0);
            rows.AddChild(row);
            var title = Widgets.Text($"#{squad.Id + 1} · {Loc.Of(world.UnitTypeOf(squad).Names)}",
                TextStyle.Small, Vector2.Zero);
            title.ClipText = true;
            title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            title.MouseFilter = Control.MouseFilterEnum.Pass;
            title.TooltipText = title.Text;
            row.AddChild(title);
            row.AddChild(Widgets.Text(Loc.F("측면 {0} · 배후 {1} · 포위 {2}", squad.FlankHits, squad.RearHits, squad.TimesEncircled),
                TextStyle.Small, Vector2.Zero, color: UiPalette.CreamLo));
        }
        return card;
    }

    private void PresentSiegeSummary(BattleWorld world)
    {
        int extra = world.IsSiege ? SiegeSummaryHeight : 0;
        _panel!.Position = new Vector2((640 - Width) / 2f, (360 - Height - extra) / 2f);
        _panel.Size = new Vector2(Width, Height + extra);
        _squads!.Position = new Vector2(12, 170 + extra);
        _footerDivider!.Position = new Vector2(10, Height + extra - 28);
        _footer!.Position = new Vector2(12, Height + extra - 25);
        _siegeSummary!.Visible = world.IsSiege;
        if (!world.IsSiege)
        {
            return;
        }

        int durability = (int)Math.Ceiling(100.0 * world.GateHp / Math.Max(1, world.GateStartingHp));
        string gate = world.GateStands ? Loc.F("성문 유지 · 내구도 {0}%", durability)
            : world.GateStartingHp > 0 ? Loc.T("성문 돌파 완료") : Loc.T("성문은 처음부터 열려 있었다.");
        if (world.GateBraceBuilt)
        {
            gate += " · " + Loc.F("성문 보강으로 막은 피해 {0}", world.GateBraceMaxHp - world.GateBraceHp);
        }

        var losses = new List<string>(3);
        foreach (var (kind, name) in new[] {
            (SiegeEngineKind.Ram, Loc.T("충차")), (SiegeEngineKind.Tower, Loc.T("공성탑")), (SiegeEngineKind.Ladder, Loc.T("사다리")),
        })
        {
            int total = world.Engines.Count(engine => engine.Kind == kind);
            if (total > 0)
            {
                int destroyed = world.Engines.Count(engine => engine.Kind == kind && !engine.Stands);
                losses.Add($"{name} {destroyed}/{total}");
            }
        }

        _siegeSummary.Text = losses.Count > 0
            ? gate + "\n" + Loc.F("파괴된 공성 장비 · {0}", string.Join(" · ", losses)) : gate;
    }

    /// <summary>
    /// Fills the card from a finished world and shows it. <paramref name="footer"/> lists the ways on as
    /// "Enter:words|Esc:words"; each becomes a button that presses its key (the first is the primary one).
    /// </summary>
    public void Present(BattleWorld world, ContentDatabase content, IReadOnlyDictionary<int, ContentId> sideCulture, int localSide, string footer)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(sideCulture);
        _isSiege = world.IsSiege;
        PresentSiegeSummary(world);
        foreach (Control old in _tacticsCards)
        {
            old.Hide();
            old.QueueFree();
        }
        _tacticsCards.Clear();

        string NameOf(int side) => sideCulture.TryGetValue(side, out ContentId id) ? Loc.Of(content.GetCulture(id).Names) : Loc.F("{0}편", side);

        bool draw = world.Winner == 2;
        bool won = !draw && (localSide < 0 || world.Winner == localSide);
        _banner!.Text = draw ? Loc.T("무승부") : localSide < 0 ? Loc.T("승부") : won ? Loc.T("승리") : Loc.T("패배");
        _banner.AddThemeColorOverride("font_color", draw ? UiPalette.Cream : won ? UiPalette.GoldHi : UiPalette.Vermilion);
        int seconds = System.Math.Max(0, world.EndTick) / SimClock.BattleTicksPerSecond;
        int rallies = 0;
        foreach (Squad squad in world.Squads)
        {
            rallies += squad.Rallies;
        }

        string keeper = draw ? Loc.T("어느 쪽도 전장을 지키지 못했다") : Loc.F("{0} 전장을 지켰다", Campaign.PeopleText.Subject(NameOf(world.Winner)));
        int reportSide = localSide >= 0 ? localSide : System.Math.Max(0, world.Winner == 2 ? 0 : world.Winner);
        BattleReport report = BattleReport.For(world, reportSide);
        string stratagems = report.Stratagems.Count == 0
            ? Loc.T("쓴 계책 없음")
            : Loc.T("계책:") + " " + string.Join(" · ", report.Stratagems.Select(t => $"{StratagemName(t.Kind)} {t.Count}"));
        _subtitle!.Text = keeper + "\n" + Loc.F("전투 {0}분 {1}초 · 재집결 {2}회", seconds / 60, seconds % 60, rallies) + "\n" + stratagems;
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
            Control frame = PortraitArt.Framed(FaceArt.BattleSide(side, id), Portrait, accent, new Vector2(x, 12));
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
            int veterans = 0;
            int seasoned = 0;
            foreach (Squad squad in world.Squads)
            {
                if (squad.Side != side)
                {
                    continue;
                }

                total += squad.SoldierCount;
                alive += squad.Alive;
                fled += squad.Fled;
                veterans += squad.Veterans;
                seasoned += Math.Max(0, squad.Survivors - squad.Veterans);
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
                generals.Append(general.IsAlive ? Loc.T("건재") : Loc.T("전사")).Append(' ');
            }

            Color accent = sideCulture.TryGetValue(side, out ContentId cid) ? new Color(content.GetCulture(cid).Palette.Accent1) : UiPalette.Cream;
            _sideTitles[side]!.Text = NameOf(side) + (side == localSide ? Loc.T(" (나)") : string.Empty);
            Color heading = accent.Lerp(UiPalette.Cream, 0.35f);
            _sideTitles[side]!.AddThemeColorOverride("font_color", heading);
            _sideBodies[side]!.Text =
                Loc.F("생존 {0}/{1} · 전사 {2}", alive + fled, total, total - alive - fled) + "\n"
                + Loc.F("탈출 {0} · 패주 중 {1}", fled, routing) + "\n"
                + Loc.F("장군 {0} · 직접 처치 {1}", generals.Length > 0 ? generals.ToString().TrimEnd() : Loc.T("없음"), kills) + "\n"
                + Loc.F("집결 외침 {0} · 문화 기술 {1}", shouts, casts) + "\n"
                + Loc.F("노련병 {0}명으로 싸워 {1}명이 새로 노련해졌다", veterans, seasoned);
            Control tactics = CreateTacticsCard(world, side, heading);
            _panel!.AddChild(tactics);
            _tacticsCards.Add(tactics);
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
                var label = new Label { Text = $"{Loc.Of(unit.Names)} {squad.Alive}/{squad.SoldierCount} · {StateName(squad.State)}" };
                Widgets.Style(label, TextStyle.Small, piece == "chip" ? UiPalette.Cream : UiPalette.OnGold);
                label.RemoveThemeColorOverride("font_shadow_color");
                chip.AddChild(label);
                _squads.AddChild(chip);
            }
        }

        foreach (Node old in _footer!.GetChildren())
        {
            old.QueueFree();
        }

        bool first = true;
        foreach (string entry in footer.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            int colon = entry.IndexOf(':', StringComparison.Ordinal);
            string key = colon > 0 ? entry[..colon] : string.Empty;
            string words = colon > 0 ? entry[(colon + 1)..] : entry;
            Key code = HotkeyButtons.Parse(key, out bool shift);
            if (code == Key.None)
            {
                Label note = Widgets.Text(words, TextStyle.Small, Vector2.Zero, color: UiPalette.CreamLo);
                note.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                _footer.AddChild(note);
                continue;
            }

            Button button = Widgets.Button(words, Vector2.Zero, Vector2.Zero, primary: first, small: true);
            button.CustomMinimumSize = new Vector2(Math.Max(80, button.GetCombinedMinimumSize().X + 12), 19);
            button.TooltipText = $"[{key}]";
            button.Pressed += () => HotkeyButtons.Send(code, shift);
            _footer.AddChild(button);
            first = false;
        }
        _tacticsButton = Widgets.Button(Loc.T("전술 기록"), Vector2.Zero, Vector2.Zero, small: true);
        _tacticsButton.Name = "BattleTacticsToggle";
        _tacticsButton.CustomMinimumSize = new Vector2(88, 19);
        _tacticsButton.Pressed += () => ShowTactics(!_showTactics);
        _footer.AddChild(_tacticsButton);
        ShowTactics(false);

        Visible = true;
        UiFx.PopIn(_panel!);
        UiFx.Punch(_banner, 0.3f);
    }

    /// <summary>Korean name of a stratagem for the report line.</summary>
    public static string StratagemName(StratagemKind kind) => kind switch
    {
        StratagemKind.Flank => Loc.T("측면 공격"),
        StratagemKind.Rear => Loc.T("배후 공격"),
        StratagemKind.Ambush => Loc.T("매복"),
        StratagemKind.Encirclement => Loc.T("포위"),
        StratagemKind.FeignedRetreat => Loc.T("유인 역습"),
        StratagemKind.Duel => Loc.T("일기토 승"),
        _ => Loc.T("성문 돌파"),
    };

    private static string StateName(SquadState state) => state switch
    {
        SquadState.Steady => Loc.T("굳건"),
        SquadState.Wavering => Loc.T("동요"),
        SquadState.Routing => Loc.T("패주"),
        _ => Loc.T("전멸"),
    };
}
