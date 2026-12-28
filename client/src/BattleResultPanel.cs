using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.Ui;
using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;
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
    private const int Height = 278;
    private const int ObjectiveMargin = 640 - Width - 14;
    internal const float ObjectiveCentreX = ObjectiveMargin * .5f;
    private const int CardTop = 104;
    private const int Portrait = 64;
    private const int SideWidth = 206;
    private const int SideCardHeight = 116;
    private const int SiegeSummaryHeight = 28;

    private Label? _banner;
    private Label? _subtitle;
    private Label? _grade;
    private Label? _siegeSummary;
    private ColorRect? _footerDivider;
    private HBoxContainer? _footer;
    private Panel? _panel;
    private enum Page { Summary, Squads, Tactics }
    private Page _page;
    private HBoxContainer? _tabs;
    private bool _isSiege;
    private readonly List<Panel> _sideCards = new(2);
    private readonly List<Control> _tacticsCards = new(2);
    private readonly List<Control> _squadCards = new(2);
    private readonly Label?[] _sideTitles = new Label?[2];
    private readonly Label?[] _sideBodies = new Label?[2];
    private readonly List<Control> _portraits = new();
    private ColorRect? _dim;

    private readonly record struct Losses(int Fielded, int InFormation, int Routing, int Fled)
    {
        public int Survivors => InFormation + Routing + Fled;
        public int Fallen => Fielded - Survivors;

        public Losses Add(Losses other) => new(Fielded + other.Fielded, InFormation + other.InFormation,
            Routing + other.Routing, Fled + other.Fled);

        public static Losses Of(Squad squad)
        {
            int routing = squad.State == SquadState.Routing ? squad.Alive : 0;
            return new Losses(squad.SoldierCount, squad.Alive - routing, routing, squad.Fled);
        }
    }

    public override void _Ready()
    {
        Layer = 10;
        Visible = false;

        _dim = new ColorRect { Color = new Color(UiPalette.Void, 0.6f), MouseFilter = Control.MouseFilterEnum.Stop };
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

        _tabs = PanelChrome.TabStrip(new[] { Loc.T("전과 요약"), Loc.T("편대별 피해"), Loc.T("전술 기록") },
            Width - 12, 81, page => ShowPage((Page)page));
        _panel.AddChild(_tabs);
        var tabKey = Widgets.Text("Tab", TextStyle.Muted, new Vector2(Width - 48, 86),
            new Vector2(36, 12), UiPalette.CreamLo, HorizontalAlignment.Right);
        _panel.AddChild(tabKey);

        for (int side = 0; side < 2; side++)
        {
            float x = side == 0 ? 12 : Width - 12 - SideWidth;
            Panel card = Widgets.Panel("card", new Vector2(x, CardTop), new Vector2(SideWidth, SideCardHeight));
            _panel.AddChild(card);
            _sideCards.Add(card);
            _sideTitles[side] = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(8, 4), new Vector2(SideWidth - 16, 14));
            card.AddChild(_sideTitles[side]);
            _sideBodies[side] = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(8, 20), new Vector2(SideWidth - 16, SideCardHeight - 24));
            _sideBodies[side]!.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            card.AddChild(_sideBodies[side]);
        }

        _siegeSummary = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(16, CardTop + SideCardHeight + 8),
            new Vector2(Width - 32, SiegeSummaryHeight), UiPalette.GoldHi, HorizontalAlignment.Center);
        _siegeSummary.Name = "SiegeSummary";
        _siegeSummary.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _siegeSummary.Hide();
        _panel.AddChild(_siegeSummary);

        _footerDivider = new ColorRect { Position = new Vector2(10, Height - 28), Size = new Vector2(Width - 20, 1),
            Color = new Color(UiPalette.Line, 0.6f), MouseFilter = Control.MouseFilterEnum.Ignore };
        _panel.AddChild(_footerDivider);
        _footer = new HBoxContainer { Position = new Vector2(12, Height - 25), Size = new Vector2(Width - 24, 20), Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        _footer.AddThemeConstantOverride("separation", 6);
        _panel.AddChild(_footer);
    }

    private void ShowPage(Page page)
    {
        _page = page;
        PanelChrome.PaintTabs(_tabs!, (int)page);
        foreach (Control card in _sideCards) card.Visible = page == Page.Summary;
        foreach (Control card in _squadCards) card.Visible = page == Page.Squads;
        foreach (Control card in _tacticsCards) card.Visible = page == Page.Tactics;
        _siegeSummary!.Visible = page == Page.Summary && _isSiege;
    }

    internal bool HandleKey(InputEventKey key)
    {
        switch (key.Keycode)
        {
            case Key.Tab:
                ShowPage((Page)(((int)_page + (key.ShiftPressed ? 2 : 1)) % 3));
                return true;
            case Key.Escape when _page != Page.Summary:
                ShowPage(Page.Summary);
                return true;
            default:
                return false;
        }
    }

    private static void FitSideTitle(Label title)
    {
        var font = title.GetThemeFont("font");
        int size = title.GetThemeFontSize("font_size");
        while (size > PixelFont.SmallSize && font.GetStringSize(title.Text, fontSize: size).X > SideWidth - 16)
            size--;
        title.AddThemeFontSizeOverride("font_size", size);
        title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        title.TooltipText = title.Text;
    }

    private Panel CreateDetailCard(int side, Color accent, string caption, out VBoxContainer rows)
    {
        float x = side == 0 ? 12 : Width - 12 - SideWidth;
        int height = Height - CardTop - 34 + (_isSiege ? SiegeSummaryHeight : 0);
        Panel card = Widgets.Panel("card", new Vector2(x, CardTop), new Vector2(SideWidth, height));
        Label title = Widgets.Text(_sideTitles[side]!.Text, TextStyle.Heading, new Vector2(8, 4),
            new Vector2(SideWidth - 16, 14), accent);
        FitSideTitle(title);
        card.AddChild(title);
        card.AddChild(Widgets.Text(caption, TextStyle.Small, new Vector2(8, 21),
            new Vector2(SideWidth - 16, 12), UiPalette.CreamLo));
        var scroll = new ScrollContainer
        {
            Position = new Vector2(8, 36),
            Size = new Vector2(SideWidth - 16, height - 42),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        Widgets.StyleVerticalScroll(scroll);
        rows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        rows.AddThemeConstantOverride("separation", 4);
        var gutter = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        gutter.AddThemeConstantOverride("margin_right", Widgets.VerticalScrollbarWidth + 2);
        gutter.AddChild(rows);
        scroll.AddChild(gutter);
        card.AddChild(scroll);
        return card;
    }

    private Control CreateSquadCard(BattleWorld world, int side, Color accent)
    {
        Panel card = CreateDetailCard(side, accent, Loc.T("전사자가 많은 편대부터"), out VBoxContainer rows);
        var squads = world.Squads.Where(squad => squad.Side == side)
            .Select(squad => (Unit: squad, Losses: Losses.Of(squad)))
            .OrderByDescending(entry => entry.Losses.Fallen)
            .ThenByDescending(entry => entry.Losses.Routing + entry.Losses.Fled)
            .ThenBy(entry => entry.Unit.Id);
        foreach (var (squad, losses) in squads)
        {
            var row = new VBoxContainer();
            row.AddThemeConstantOverride("separation", 0);
            var heading = new HBoxContainer();
            Label name = Widgets.Text($"#{squad.Id + 1}, {Loc.Of(world.UnitTypeOf(squad).Names)}",
                TextStyle.Small, Vector2.Zero, color: accent);
            name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            name.ClipText = true;
            name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            name.MouseFilter = Control.MouseFilterEnum.Pass;
            name.TooltipText = name.Text;
            heading.AddChild(name);
            heading.AddChild(Widgets.Text(StateName(squad), TextStyle.Small, Vector2.Zero,
                color: UiPalette.CreamLo));
            row.AddChild(heading);
            Color lossesColor = losses.Fallen > 0 ? UiPalette.Vermilion.Lightened(0.22f) : UiPalette.Cream;
            row.AddChild(Widgets.Text(LossLine(losses), TextStyle.Small, Vector2.Zero, color: lossesColor));
            if (losses.Fled > 0 || losses.Routing > 0)
            {
                row.AddChild(Widgets.Text(Loc.F("패주 중 {0}, 전장 이탈 {1}", losses.Routing, losses.Fled),
                    TextStyle.Small, Vector2.Zero, color: UiPalette.CreamLo));
            }
            rows.AddChild(row);
        }
        return card;
    }

    private Control CreateTacticsCard(BattleWorld world, int side, Color accent, BattleReport report, bool showUnused)
    {
        Panel card = CreateDetailCard(side, accent, Loc.T("계책, 기술, 피격 기록"), out VBoxContainer rows);
        string stratagems = report.Stratagems.Count == 0
            ? Loc.T("쓴 계책 없음")
            : string.Join(", ", report.Stratagems.Select(t => $"{StratagemName(t.Kind)} {t.Count}"));
        Label note = Widgets.Text(stratagems, TextStyle.Small, Vector2.Zero, color: UiPalette.GoldHi);
        note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        rows.AddChild(note);
        General[] generals = world.Generals.Where(general => general.Side == side).ToArray();
        if (generals.Length > 0)
        {
            Label deeds = Widgets.Text(Loc.F("장수와 부관, 직접 격파 {0}, 집결 {1}, 무예 {2}",
                generals.Sum(g => g.Kills), generals.Sum(g => g.RallyShouts), generals.Sum(g => g.SkillCasts)),
                TextStyle.Small, Vector2.Zero, color: UiPalette.CreamLo);
            deeds.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            rows.AddChild(deeds);
            AddTechniqueResults(rows, generals, CampaignPractice(world, side), showUnused);
        }
        rows.AddChild(new HSeparator());
        rows.AddChild(Widgets.Text(Loc.T("측후면 피격과 포위"), TextStyle.Small, Vector2.Zero, color: UiPalette.CreamLo));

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
            var title = Widgets.Text($"#{squad.Id + 1}, {Loc.Of(world.UnitTypeOf(squad).Names)}",
                TextStyle.Small, Vector2.Zero);
            title.ClipText = true;
            title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            title.MouseFilter = Control.MouseFilterEnum.Pass;
            title.TooltipText = title.Text;
            row.AddChild(title);
            row.AddChild(Widgets.Text(Loc.F("측면 {0}, 배후 {1}, 포위 {2}", squad.FlankHits, squad.RearHits, squad.TimesEncircled),
                TextStyle.Small, Vector2.Zero, color: UiPalette.CreamLo));
        }
        return card;
    }

    private static IReadOnlyDictionary<string, string> CampaignPractice(BattleWorld field, int side)
    {
        var bySkill = new Dictionary<string, string>(StringComparer.Ordinal);
        if (CampaignHandoff.Run is not { } campaign || CampaignHandoff.ArmyOnSide(side) is not { } army)
            return bySkill;

        General? commander = field.Generals.FirstOrDefault(general => general.Side == side && general.FieldCorps == 0);
        var practice = CampaignBattles.TechniquePracticeOf(field, armyBOnLeft: false);
        foreach (var (effort, training, points) in campaign.World.BattleTechniqueGains(army.General, army.Culture, side, practice))
        {
            int progress = training.Practice + points;
            bool advanced = progress >= training.NextPractice && training.NextMastery is not null;
            string line = !training.Learned
                ? progress >= training.RequiredPractice
                    ? Loc.F("실전 수련 +{0}, {1} 습득", points, training.Signature.Names.Local())
                    : Loc.F("{0} 수련 +{1} ({2}/{3})", training.Signature.Names.Local(), points, progress, training.NextPractice)
                : advanced && training.NextMastery is { } next
                    ? Loc.F("실전 수련 +{0}, 숙련 {1}단계 도달", points, next.Rank)
                    : Loc.F("실전 수련 +{0} ({1}/{2})", points, progress, training.NextPractice);
            if (points == BattleTechniquePractice.MaxPoints && commander is not null)
            {
                for (int slot = 0; slot < commander.Stats.Skills.Count; slot++)
                {
                    BattleTechniqueTally tally = commander.TechniqueTallyAt(slot);
                    if (commander.Stats.Skills[slot].Id == effort.Skill && tally.DecisiveCasts > 0
                        && tally.EffectiveCasts < BattleTechniquePractice.EffectiveCastsForMaxPoints)
                        line += "\n" + Loc.T(commander.Stats.Skills[slot].Kind == GeneralSkillKind.FieldAid
                            ? "중상 치료로 추가 수련 +1" : "사기 변화로 추가 수련 +1");
                }
            }
            if (advanced && training.NextMastery is { } mastered
                && GeneralSkillText.AdvanceDetails(new TechniqueAdvance(training.Signature, mastered)) is { Length: > 0 } details)
                line += "\n" + details;
            bySkill[effort.Skill] = line;
        }
        return bySkill;
    }

    private static void AddTechniqueResults(VBoxContainer rows, IEnumerable<General> generals, IReadOnlyDictionary<string, string> practice, bool showUnused)
    {
        var used = generals
            .SelectMany(general => general.Stats.Skills.Select((skill, slot) =>
                (Skill: skill, Tally: general.TechniqueTallyAt(slot), Main: general.FieldCorps == 0)))
            .Where(entry => entry.Tally.Casts > 0 || (showUnused && entry.Main))
            .GroupBy(entry => entry.Skill.Id, StringComparer.Ordinal)
            .Select(group => (Skill: group.First().Skill, Tally: group.Aggregate(default(BattleTechniqueTally),
                (total, entry) => total.Add(entry.Tally))))
            .OrderByDescending(entry => entry.Tally.EffectiveCasts)
            .ThenByDescending(entry => entry.Tally.Casts)
            .ThenBy(entry => entry.Skill.Id, StringComparer.Ordinal);
        foreach (var (skill, tally) in used)
        {
            var row = new VBoxContainer();
            row.AddThemeConstantOverride("separation", 0);
            rows.AddChild(row);
            Label heading = Widgets.Text(skill.Names.Local(), TextStyle.Small, Vector2.Zero, color: GeneralSkillIcon.Accent(skill.Kind));
            heading.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            row.AddChild(heading);
            if (tally.Casts == 0)
            {
                row.AddChild(Widgets.Text(Loc.T("이번 전투에서 쓰지 않음"), TextStyle.Small, Vector2.Zero, color: UiPalette.CreamLo));
                continue;
            }

            var facts = new List<string>(6) { Loc.F("유효 {0}/{1}회", tally.EffectiveCasts, tally.Casts) };
            if (tally.FormationsAffected > 0)
                facts.Add(Loc.F("부대에 적용 {0}회", tally.FormationsAffected));
            if (tally.SteadiedFormations > 0)
                facts.Add(Loc.F("아군 동요 진정 {0}회", tally.SteadiedFormations));
            if (tally.WaveringThresholdCrossings > 0)
                facts.Add(Loc.F("적 사기 동요 기준 아래로 {0}회", tally.WaveringThresholdCrossings));
            if (tally.RoutThresholdCrossings > 0)
                facts.Add(Loc.F("적 사기 패주 기준 아래로 {0}회", tally.RoutThresholdCrossings));
            if (tally.SoldiersHit > 0)
                facts.Add(Loc.F("병사 명중 {0}회", tally.SoldiersHit));
            if (tally.CommandersHit > 0)
                facts.Add(Loc.F("장수 명중 {0}회", tally.CommandersHit));
            if (tally.SoldiersTreated > 0)
                facts.Add(Loc.F("부상병 치료 {0}회", tally.SoldiersTreated));
            if (tally.SevereWoundsCleared > 0)
                facts.Add(Loc.F("중상 회복 {0}회", tally.SevereWoundsCleared));
            if (tally.ChargeHitsWeakened > 0)
                facts.Add(Loc.F("돌격 {0}회 약화, 피해 {1} 감소", tally.ChargeHitsWeakened, tally.ChargeDamagePrevented));
            if (tally.HealthRestored > 0)
                facts.Add(Loc.F("체력 회복 {0}", tally.HealthRestored));
            if (tally.EffectiveCasts == 0)
                facts.Add(Loc.T("효과를 받은 대상 없음"));
            Label details = Widgets.Text(string.Join(", ", facts), TextStyle.Small, Vector2.Zero, color: UiPalette.CreamLo);
            details.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            row.AddChild(details);
            if (practice.TryGetValue(skill.Id, out string? gain))
            {
                Label training = Widgets.Text(gain, TextStyle.Small, Vector2.Zero, color: UiPalette.Jade);
                training.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                row.AddChild(training);
            }
        }
    }

    private void ArrangeResult(BattleWorld world, bool showObjective)
    {
        int extra = world.IsSiege ? SiegeSummaryHeight : 0;
        float x = showObjective ? ObjectiveMargin : (640 - Width) / 2f;
        _dim!.Color = new Color(UiPalette.Void, showObjective ? .18f : .6f);
        _panel!.Position = new Vector2(x, (360 - Height - extra) / 2f);
        _panel.Size = new Vector2(Width, Height + extra);
        _footerDivider!.Position = new Vector2(10, Height + extra - 28);
        _footer!.Position = new Vector2(12, Height + extra - 25);
        _siegeSummary!.Visible = world.IsSiege;
        if (!world.IsSiege)
        {
            return;
        }

        int durability = (int)Math.Ceiling(100.0 * world.GateHp / Math.Max(1, world.GateStartingHp));
        string gate = world.GateStands ? Loc.F("성문 유지, 내구도 {0}%", durability)
            : world.GateStartingHp > 0 ? Loc.T("성문 돌파 완료") : Loc.T("성문은 처음부터 열려 있었다.");
        if (world.GateBraceBuilt)
        {
            gate += ", " + Loc.F("성문 보강으로 막은 피해 {0}", world.GateBraceMaxHp - world.GateBraceHp);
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
            ? gate + "\n" + Loc.F("파괴된 공성 장비, {0}", string.Join(", ", losses)) : gate;
    }

    private static string WoundsLine(BattleWorld world, int side)
    {
        Army? army = CampaignHandoff.ArmyOnSide(side);
        IEnumerable<Squad> blocks = world.Squads.Where(squad => squad.Side == side);
        var roster = (army is null ? blocks : blocks.Take(army.Squads.Count)).ToArray();
        int wounded = roster.Sum(world.SeverelyWounded);
        if (wounded <= 0)
            return string.Empty;

        string line = Loc.F("중상을 입은 생존병 {0}명", wounded);
        if (army is not null)
        {
            var (morale, fatigue) = CampaignWorld.BattleWoundBurden(wounded, roster.Sum(squad => squad.Survivors));
            if (morale > 0 || fatigue > 0)
                line += "\n" + Loc.F("복귀 시 사기 −{0}, 피로 +{1}까지", morale, fatigue);
        }
        return line;
    }

    /// <summary>
    /// Fills the card from a finished world and shows it. <paramref name="footer"/> lists the ways on as
    /// "Enter:words|Esc:words"; each becomes a button that presses its key (the first is the primary one).
    /// </summary>
    public void Present(BattleWorld world, ContentDatabase content, IReadOnlyDictionary<int, ContentId> sideCulture, int localSide, string footer, bool showObjective = false)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(sideCulture);
        _isSiege = world.IsSiege;
        ArrangeResult(world, showObjective);
        foreach (Control old in _tacticsCards.Concat(_squadCards))
        {
            _panel!.RemoveChild(old);
            old.QueueFree();
        }
        _tacticsCards.Clear();
        _squadCards.Clear();

        // Neighbours with the same culture can be enemies. Use the same
        // army as the encounter and portraits, including reversed setups.
        string NameOf(int side)
        {
            if (CampaignHandoff.Run is { } run && CampaignHandoff.ArmyOnSide(side) is { } army)
            {
                if (army.Free && !army.Outlaw && army.Employer >= 0)
                {
                    string court = run.FactionName(army.Employer);
                    return Loc.IsEnglish ? $"{court} mercenaries" : $"{court} 용병대";
                }
                return run.ArmyLabel(army.Id);
            }
            return sideCulture.TryGetValue(side, out ContentId id) ? Loc.Of(content.GetCulture(id).Names) : Loc.F("{0}편", side);
        }
        Color SideAccent(int side)
        {
            if (CampaignHandoff.Run is { } run && CampaignHandoff.ArmyOnSide(side) is { } army)
            {
                if (army.Outlaw) return UiPalette.Vermilion;
                if (army.Free && army.Employer >= 0)
                    return new Color(content.GetCulture(run.World.Factions[army.Employer].Culture).Palette.Accent1);
            }
            return sideCulture.TryGetValue(side, out ContentId id) ? new Color(content.GetCulture(id).Palette.Accent1) : UiPalette.Cream;
        }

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
        _subtitle!.Text = keeper + "\n" + Loc.F("전투 {0}분 {1}초, 재집결 {2}회", seconds / 60, seconds % 60, rallies);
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

            Color accent = SideAccent(side);
            float x = side == 0 ? 14 : Width - 14 - Portrait - 6;
            Control frame = PortraitArt.BattleFrame(side, id, Portrait, accent, new Vector2(x, 12));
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
            (Losses losses, int veterans) = SideLosses(world, side);
            Color accent = SideAccent(side);
            _sideTitles[side]!.Text = localSide < 0 ? NameOf(side)
                : side == localSide ? Loc.F("{0} (아군)", NameOf(side)) : Loc.F("{0} (적군)", NameOf(side));
            FitSideTitle(_sideTitles[side]!);
            Color heading = accent.Lerp(UiPalette.Cream, 0.35f);
            _sideTitles[side]!.AddThemeColorOverride("font_color", heading);
            Label body = _sideBodies[side]!;
            body.Text = string.Join("\n", LossLine(losses),
                Loc.F("대열 유지 {0}, 패주 중 {1}, 전장 이탈 {2}", losses.InFormation, losses.Routing, losses.Fled),
                CommanderLine(world, side));
            if (veterans > 0)
                body.Text += "\n" + Loc.F("출전 노련병 {0}명", veterans);
            string wounds = WoundsLine(world, side);
            if (wounds.Length > 0)
                body.Text += "\n" + wounds;
            Control squads = CreateSquadCard(world, side, heading);
            _panel!.AddChild(squads);
            _squadCards.Add(squads);
            Control tactics = CreateTacticsCard(world, side, heading, side == reportSide ? report : BattleReport.For(world, side), showUnused: side == localSide);
            _panel!.AddChild(tactics);
            _tacticsCards.Add(tactics);
        }

        foreach (Node old in _footer!.GetChildren())
        {
            _footer.RemoveChild(old);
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

            Button button = Widgets.Button($"{words}  [{key}]", Vector2.Zero, Vector2.Zero, primary: first, small: true);
            button.CustomMinimumSize = new Vector2(Math.Max(80, button.GetCombinedMinimumSize().X + 12), 19);
            button.TooltipText = $"[{key}]";
            button.Pressed += () => HotkeyButtons.Send(code, shift);
            _footer.AddChild(button);
            first = false;
        }
        _tabs!.Position = new Vector2((Width - _tabs.GetCombinedMinimumSize().X) / 2f, 81);
        ShowPage(Page.Summary);

        Visible = true;
        UiFx.PopIn(_panel!);
        UiFx.Punch(_banner, 0.3f);
    }

    private static (Losses Losses, int Veterans) SideLosses(BattleWorld world, int side)
    {
        Losses losses = default;
        int veterans = 0;
        foreach (Squad squad in world.Squads)
        {
            if (squad.Side == side)
            {
                losses = losses.Add(Losses.Of(squad));
                veterans += squad.Veterans;
            }
        }
        return (losses, veterans);
    }

    private static string LossLine(Losses losses) => Loc.F("생존 {0}/{1}, 전사 {2}", losses.Survivors, losses.Fielded, losses.Fallen);

    private static string CommanderLine(BattleWorld world, int side)
    {
        General? commander = world.Generals.FirstOrDefault(g => g.Side == side && g.FieldCorps == 0);
        string state = commander is null ? Loc.T("장수 없음")
            : commander.IsAlive ? Loc.T("장수 건재") : Loc.T("장수 전투 불능");
        if (commander is not null && CampaignHandoff.Run is { } campaign
            && CampaignHandoff.ArmyOnSide(side) is { General: >= 0 } army)
        {
            state += $" ({campaign.PersonName(army.General)})";
        }

        int stationed = 0;
        int standing = 0;
        foreach (General officer in world.Generals)
        {
            if (officer.Side == side && officer.FieldCorps > 0)
            {
                stationed++;
                if (officer.IsAlive) standing++;
            }
        }

        return stationed > 0 ? $"{state}\n{Loc.F("부관 건재 {0}/{1}", standing, stationed)}" : state;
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

    private static string StateName(Squad squad) => squad.State switch
    {
        SquadState.Steady => Loc.T("굳건"),
        SquadState.Wavering => Loc.T("동요"),
        SquadState.Routing => Loc.T("패주"),
        _ => squad.Survivors > 0 ? Loc.T("전장 이탈") : Loc.T("전멸"),
    };
}
