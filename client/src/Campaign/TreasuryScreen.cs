using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The treasury (보물고, Shift+B): the patron's artifacts with their fame stage, renown toward the next stage, title, what
/// they give, the houses that once held them and their history; a naming feast for a famed piece; and the workshop page,
/// where a pattern, an artisan (a member of the court, a companion, or a hired town master) and the funding are chosen and
/// the work is commissioned, with the works in hand listed. Pure presentation: actions go through <see cref="CampaignRun"/>.
/// </summary>
public partial class TreasuryScreen : Panel
{
    private const int W = 580;
    private const int H = 310;
    private const int ListW = 196;
    private const int Row = 20;
    private const int ListTop = 30;
    private const int FirstItemTop = ListTop + 24;
    private const int Rows = 11;

    private static string[] PageNames => new[] { Loc.T("보물"), Loc.T("공방") };

    private CampaignRun? _run;
    private int _page;
    private int _selected;
    private int _selectedItem = -1;
    private int _selectionPatron = -1;
    private int _craft;
    private int _artisanId = -1;
    private int _funds = 1;
    private string _built = string.Empty;
    private Label? _title;
    private HBoxContainer? _tabs;
    private Control? _body;
    private LineEdit? _search;
    private ScrollContainer? _detailScroll;
    private int _detailItem = -1;
    private Label? _hint;
    private Label? _notice;
    private double _noticeLeft;
    private Tween? _tween;

    public override void _Ready()
    {
        Position = new Vector2((640 - W) / 2f, (360 - H) / 2f - 8);
        Size = new Vector2(W, H);
        Widgets.Skin(this, "panel_title");
        Visible = false;
        ZIndex = 20;
        _title = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(10, 6), new Vector2(300, 14), UiPalette.GoldHi);
        AddChild(_title);
        _tabs = PanelChrome.TabStrip(PageNames, W - 30, 5, index =>
        {
            _page = index;
            _built = string.Empty;
            GameAudio.Play("bookFlip1", -10f, 60);
            Refresh();
        });
        AddChild(_tabs);
        _body = new Control { Position = Vector2.Zero, Size = Size, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_body);
        _search = PanelChrome.FilterField(new Vector2(12, ListTop), ListW - 8, () =>
        {
            _built = string.Empty;
            Refresh();
        });
        _search.Name = "InventorySearch";
        AddChild(_search);
        _hint = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(10, H - 16), new Vector2(W - 20, 12), UiPalette.Muted);
        _hint.ClipText = true;
        AddChild(_hint);
        _notice = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(W - 330, H - 30), new Vector2(320, 12), UiPalette.Gold, HorizontalAlignment.Right);
        AddChild(_notice);
        PanelChrome.MakeDraggable(this, "treasury");
        AddChild(PanelChrome.CloseButton(W, "Shift+B / Esc", Close));
    }

    public override void _Process(double delta)
    {
        if (_noticeLeft > 0)
        {
            _noticeLeft -= delta;
            if (_noticeLeft <= 0 && _notice is not null)
            {
                _notice.Text = string.Empty;
            }
        }
    }

    public void Open(CampaignRun run, int page = 0)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (!ReferenceEquals(_run, run))
        {
            _detailItem = -1;
            _selectedItem = -1;
            _selectionPatron = -1;
            _search!.Text = string.Empty;
            _selected = 0;
            _artisanId = -1;
        }
        _run = run;
        _page = Math.Clamp(page, 0, 1);
        bool wasOpen = Visible;
        Visible = true;
        _built = string.Empty;
        if (!wasOpen && !UiFx.Still)
        {
            _tween?.Kill();
            PivotOffset = Size / 2;
            Modulate = new Color(1f, 1f, 1f, 0f);
            Scale = new Vector2(0.94f, 0.94f);
            _tween = CreateTween().SetParallel();
            _tween.TweenProperty(this, "modulate:a", 1f, UiTheme.Quick);
            _tween.TweenProperty(this, "scale", Vector2.One, UiTheme.Normal).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            _tween.Chain().TweenCallback(Callable.From(() => _tween = null));
        }

        Refresh();
    }

    public void Close()
    {
        _search?.ReleaseFocus();
        Visible = false;
        GameAudio.Play("bookClose", -8f, 100);
    }

    private void Notice(string text)
    {
        if (_notice is not null)
        {
            _notice.Text = text;
            _noticeLeft = 3;
        }
    }

    // ---------------------------------------------------------------- data

    private List<Item> Pieces()
    {
        var list = new List<Item>();
        if (_run?.Patron is not { } patron)
        {
            return list;
        }

        CampaignWorld world = _run.World;
        world.ItemsOf(patron, list);
        string? search = _search?.Text;
        list.RemoveAll(item => world.ItemDefOf(item).Chart is not null
            || (!string.IsNullOrWhiteSpace(search) && !PanelChrome.Matches(search,
                [_run.ArtifactName(item), world.ItemDefOf(item).Names.Local()])));
        list.Sort((a, b) => world.RenownOf(b).CompareTo(world.RenownOf(a)) is var c && c != 0 ? c : a.Id.CompareTo(b.Id));
        return list;
    }

    /// <summary>Who may make the work: a hired town master (-1) first, then the patron's court or companions, best first.</summary>
    private List<int> Artisans(CraftDef craft)
    {
        var list = new List<int> { -1 };
        if (_run?.Patron is not { } patron)
        {
            return list;
        }

        CampaignWorld world = _run.World;
        var people = new List<(int Id, int Skill)>();
        foreach (Character person in world.People)
        {
            if (person.Id == patron.Id || !person.IsAlive || !person.IsAdultAt(world.Day, world.DaysPerYear))
            {
                continue;
            }

            bool court = patron.Faction >= 0 && person.Faction == patron.Faction && person.Post is not (CharacterPost.Ruler or CharacterPost.Prisoner or CharacterPost.Drifter);
            bool companion = person.Post == CharacterPost.Companion && person.Follows == patron.Id;
            if (court || companion)
            {
                people.Add((person.Id, world.ArtisanSkill(person, craft)));
            }
        }

        people.Sort((a, b) => b.Skill != a.Skill ? b.Skill.CompareTo(a.Skill) : a.Id.CompareTo(b.Id));
        list.AddRange(people.Take(12).Select(p => p.Id));
        return list;
    }

    // ---------------------------------------------------------------- drawing

    public void Refresh()
    {
        if (!Visible || _run is null || _body is null)
        {
            return;
        }

        CampaignWorld world = _run.World;
        Character? patron = _run.Patron;
        if (_selectionPatron != (patron?.Id ?? -1))
        {
            _selectionPatron = patron?.Id ?? -1;
            _selectedItem = -1;
            _detailItem = -1;
            _selected = 0;
            _artisanId = -1;
        }

        string key = $"{_selectionPatron}|{_page}|{_selected}|{_craft}|{_artisanId}|{_funds}|{world.Day}|{world.Items.Count}|{world.Commissions.Count}|{patron?.Silver}|{Loc.IsEnglish}";
        if (key == _built)
        {
            return;
        }

        _built = key;
        _search!.Visible = _page == 0 && patron is not null;
        int previousItem = _detailItem;
        int previousScroll = _detailScroll?.ScrollVertical ?? 0;
        _detailScroll = null;
        foreach (Node child in _body.GetChildren())
        {
            _body.RemoveChild(child);
            child.QueueFree();
        }

        PanelChrome.PaintTabs(_tabs!, _page);
        _title!.Text = patron is null ? Loc.T("보물고") : Loc.F("{0}의 보물고", patron.Shown());
        if (patron is null)
        {
            return;
        }

        if (_page == 0)
        {
            DrawTreasures(world, patron);
            if (_detailItem == previousItem && previousScroll > 0)
            {
                _detailScroll?.SetDeferred(ScrollContainer.PropertyName.ScrollVertical, previousScroll);
            }
        }
        else
        {
            DrawWorkshop(world, patron);
        }
    }

    private void DrawTreasures(CampaignWorld world, Character patron)
    {
        CampaignRun run = _run!;
        List<Item> pieces = Pieces();
        int indexToShow = TreasurySelection.Resolve(pieces, _selectedItem, _selected);
        _selected = Math.Max(0, indexToShow);
        _selectedItem = indexToShow < 0 ? -1 : pieces[indexToShow].Id;
        if (indexToShow < 0)
        {
            _detailItem = -1;
        }
        _body!.AddChild(Widgets.Panel("well", new Vector2(8, ListTop - 4), new Vector2(ListW, H - ListTop - 18)));
        if (pieces.Count == 0)
        {
            string empty = string.IsNullOrWhiteSpace(_search?.Text)
                ? Loc.T("아직 지닌 보물이 없다. 공방에서 하나 맡겨 보자.")
                : Loc.T("검색과 일치하는 보물이 없다.");
            _body.AddChild(Widgets.Text(empty, TextStyle.Small, new Vector2(14, FirstItemTop), new Vector2(ListW - 12, 40), UiPalette.Muted));
            _hint!.Text = Loc.T("Tab 공방, Esc 닫기");
            return;
        }

        int first = Math.Clamp(_selected - (Rows / 2), 0, Math.Max(0, pieces.Count - Rows));
        for (int r = 0; r < Rows && first + r < pieces.Count; r++)
        {
            int index = first + r;
            Item item = pieces[index];
            float y = FirstItemTop + (r * Row);
            if (index == _selected)
            {
                _body.AddChild(new ColorRect { Position = new Vector2(10, y - 2), Size = new Vector2(ListW - 4, Row - 2), Color = new Color(UiPalette.CardHi, 0.9f), MouseFilter = MouseFilterEnum.Ignore });
            }

            _body.AddChild(Icon(item, new Vector2(12, y - 1), 16));
            int stage = CampaignWorld.StageOf(item);
            Label name = Widgets.Text(run.ArtifactName(item), TextStyle.Small, new Vector2(32, y), new Vector2(ListW - 70, 12), StageColour(stage));
            name.ClipText = true;
            _body.AddChild(name);
            _body.AddChild(Widgets.Text(new string('★', stage), TextStyle.Small, new Vector2(ListW - 36, y), new Vector2(34, 12), UiPalette.Gold, HorizontalAlignment.Right));
            var hit = new Control { Position = new Vector2(10, y - 2), Size = new Vector2(ListW - 4, Row - 2), MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand };
            hit.GuiInput += input =>
            {
                if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
                {
                    _search?.ReleaseFocus();
                    _selected = index;
                    _selectedItem = item.Id;
                    _built = string.Empty;
                    Refresh();
                }
            };
            _body.AddChild(hit);
        }

        DrawDetail(world, patron, pieces[_selected]);
    }

    private void DrawDetail(CampaignWorld world, Character patron, Item item)
    {
        CampaignRun run = _run!;
        ItemDef def = world.ItemDefOf(item);
        float x = ListW + 18;
        float w = W - x - 10;
        int stage = CampaignWorld.StageOf(item);
        _body!.AddChild(Widgets.Panel("card", new Vector2(x, ListTop - 4), new Vector2(44, 44)));
        _body.AddChild(Icon(item, new Vector2(x + 6, ListTop + 2), 32));
        Label name = Widgets.Text(run.ArtifactName(item), TextStyle.Heading, new Vector2(x + 52, ListTop - 2), new Vector2(w - 52, 16), StageColour(stage));
        name.ClipText = true;
        _body.AddChild(name);
        string kind = item.Title >= 0 ? def.Names.Local() + ", " : string.Empty;
        _body.AddChild(Widgets.Text(kind + Loc.F("{0} {1}", PeopleText.TierName(def.Tier), CampaignRun.StageName(stage)) + "  " + new string('★', stage) + new string('☆', CampaignWorld.MaxStage - stage),
            TextStyle.Small, new Vector2(x + 52, ListTop + 16), new Vector2(w - 52, 12), UiPalette.Gold));

        int renown = world.RenownOf(item);
        int next = world.NextStageRenown(item);
        int from = CampaignWorld.StageRenown[Math.Min(CampaignWorld.MaxStage, CampaignWorld.StageFor(renown))];
        string renownText = next < 0 ? Loc.F("명성 {0} (최고 단계)", renown) : Loc.F("명성 {0} / {1}", renown, next);
        _body.AddChild(Widgets.Text(renownText, TextStyle.Small, new Vector2(x + 52, ListTop + 29), new Vector2(110, 12), UiPalette.Cream));
        (Panel track, ColorRect fill) = Widgets.Bar(new Vector2(x + 166, ListTop + 33), new Vector2(w - 170, 6), UiPalette.Gold);
        _body.AddChild(track);
        float share = next < 0 ? 1f : Math.Clamp((renown - from) / (float)Math.Max(1, next - from), 0f, 1f);
        fill.Size = new Vector2((w - 172) * share, fill.Size.Y);

        const int top = ListTop + 48;
        bool canEquip = world.CanEquipItem(run.PlayerId, item);
        int bottom = H - (canEquip ? 54 : 22);
        _detailScroll = new ScrollContainer
        {
            Name = "TreasuryDetails",
            Position = new Vector2(x, top),
            Size = new Vector2(w, bottom - top),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
        };
        _detailItem = item.Id;
        _body.AddChild(_detailScroll);
        Widgets.StyleVerticalScroll(_detailScroll);
        var detail = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Pass };
        detail.AddThemeConstantOverride("separation", 6);
        _detailScroll.AddChild(detail);

        void Line(string text, Color colour, TextStyle style = TextStyle.Small)
        {
            Label line = Widgets.Text(text, style, Vector2.Zero, color: colour);
            line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            detail.AddChild(line);
        }

        var gear = TreasuryGearEffects.Of(def, item);
        var stats = new[]
        {
            (Label: Loc.T("공격"), Value: gear.AttackPercent, Suffix: "%"),
            (Label: Loc.T("체력"), Value: gear.HpPercent, Suffix: "%"),
            (Label: Loc.T("방어"), Value: gear.Defense, Suffix: ""),
            (Label: Loc.T("속도"), Value: gear.SpeedPercent, Suffix: "%"),
        }.Where(row => row.Value != 0).ToArray();
        if (stats.Length > 0)
        {
            var modifiers = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "GearModifiers" };
            modifiers.AddThemeConstantOverride("separation", 5);
            foreach (var stat in stats)
            {
                var tile = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
                tile.AddThemeStyleboxOverride("panel", UiKit.Box("well", 5));
                var values = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
                values.AddThemeConstantOverride("separation", 1);
                values.AddChild(Widgets.Text(stat.Label, TextStyle.Muted, Vector2.Zero, align: HorizontalAlignment.Center));
                string number = stat.Value.ToString("+0;−0", System.Globalization.CultureInfo.InvariantCulture) + stat.Suffix;
                values.AddChild(Widgets.Text(number, TextStyle.Body, Vector2.Zero,
                    color: stat.Value > 0 ? UiPalette.Jade : UiPalette.Vermilion, align: HorizontalAlignment.Center));
                tile.AddChild(values);
                modifiers.AddChild(tile);
            }
            detail.AddChild(modifiers);
        }

        if (def.Description is { } description)
        {
            Line(description.Local(), UiPalette.CreamLo);
        }
        string gives = Gives(def, item);
        if (gives.Length > 0)
        {
            Line(gives, UiPalette.Jade);
        }
        if (PeopleText.WarBannerBonus(item) is { } banner)
        {
            Line(banner, UiPalette.Jade);
        }
        if (item.Maker >= 0)
        {
            Line(Loc.F("만든 이: {0}", run.PersonName(item.Maker)), UiPalette.Cream);
        }
        if (item.Legend > 0)
        {
            Line(Loc.F("함께 이긴 싸움 {0}번", item.Legend), UiPalette.Cream);
        }

        IReadOnlyList<int> claimants = world.OldClaimantsOf(item);
        if (claimants.Count > 0)
        {
            Line(Loc.F("옛 주인 가문: {0}", string.Join(", ", claimants.Select(h => world.HouseById(h)?.Shown() ?? "?"))), UiPalette.Vermilion);
        }
        if (item.Marks.Count > 0)
        {
            Line(Loc.T("내력"), UiPalette.GoldHi);
            for (int i = item.Marks.Count - 1; i >= 0; i--)
            {
                Line(run.MarkLine(item.Marks[i]), UiPalette.CreamLo);
            }
        }

        if (canEquip)
        {
            string action = (item.Equipped ? Loc.T("장착 해제") : Loc.T("장착")) + "  [E]";
            var buttonSize = new Vector2(102, 20);
            Button equip = Widgets.Button(action, new Vector2(x, H - 49), buttonSize, small: true);
            equip.SetDeferred(Control.PropertyName.Size, buttonSize);
            equip.Pressed += () => ToggleEquip(item);
            _body.AddChild(equip);
        }

        string? naming = world.NamingObstacle(patron, item);
        _hint!.Text = naming is null
            ? Loc.F("↑↓ 고르기, N 이름 짓는 잔치 (은 {0}), Tab 공방, Esc 닫기", CampaignWorld.NamingFeastCost)
            : Loc.T("↑↓ 고르기, Tab 공방, Esc 닫기") + (naming == "stage" ? Loc.T(", 이름난 물건이 되면 잔치를 열어 이름을 지을 수 있다") : string.Empty);
    }

    // Keyboard commands target the displayed item, never a new occupant of its old sorted row.
    private Item? SelectedPiece()
    {
        if (_run?.Patron?.Id != _selectionPatron)
        {
            return null;
        }

        List<Item> pieces = Pieces();
        int index = TreasurySelection.Find(pieces, _selectedItem);
        return index < 0 ? null : pieces[index];
    }

    private void MovePiece(int direction)
    {
        List<Item> pieces = Pieces();
        int index = TreasurySelection.Resolve(pieces, _selectedItem, _selected);
        if (index < 0)
        {
            return;
        }

        _selected = Math.Clamp(index + direction, 0, pieces.Count - 1);
        _selectedItem = pieces[_selected].Id;
    }

    private void ToggleEquip(Item item)
    {
        if (_run is not { } run || !run.World.CanEquipItem(run.PlayerId, item))
        {
            return;
        }

        _search?.ReleaseFocus();
        run.EquipItem(item.Id, !item.Equipped);
        run.StepOnce();
        _built = string.Empty;
        Refresh();
    }

    private string Gives(ItemDef def, Item item)
    {
        int stage = CampaignWorld.StageOf(item);
        var parts = new List<string>();
        foreach (KeyValuePair<string, int> ability in def.Abilities.OrderBy(a => a.Key, StringComparer.Ordinal))
        {
            int bonus = ability.Value + (ability.Value > 0 ? stage : 0);
            parts.Add($"{AbilityWord(ability.Key)} {(bonus > 0 ? "+" : string.Empty)}{bonus}");
        }


        int prestige = def.Prestige + CampaignWorld.StagePrestige(item);
        if (prestige > 0)
        {
            parts.Add(Loc.F("해마다 가문 위세 +{0}", prestige));
        }

        return string.Join("    ", parts);
    }

    private static string AbilityWord(string ability) => ability switch
    {
        "valour" => Loc.T("무용"),
        "wisdom" => Loc.T("지략"),
        "command" => Loc.T("통솔"),
        "governance" => Loc.T("정치"),
        _ => Loc.T("매력"),
    };

    private void DrawWorkshop(CampaignWorld world, Character patron)
    {
        CampaignRun run = _run!;
        IReadOnlyList<CraftDef> crafts = world.CraftDefs;
        if (crafts.Count == 0)
        {
            return;
        }

        _craft = Math.Clamp(_craft, 0, crafts.Count - 1);
        _body!.AddChild(Widgets.Panel("well", new Vector2(8, ListTop - 4), new Vector2(ListW, H - ListTop - 18)));
        int first = Math.Clamp(_craft - (Rows / 2), 0, Math.Max(0, crafts.Count - Rows));
        for (int r = 0; r < Rows && first + r < crafts.Count; r++)
        {
            int index = first + r;
            CraftDef craft = crafts[index];
            float rowY = ListTop + (r * Row);
            if (index == _craft)
            {
                _body.AddChild(new ColorRect { Position = new Vector2(10, rowY - 2), Size = new Vector2(ListW - 4, Row - 2), Color = new Color(UiPalette.CardHi, 0.9f), MouseFilter = MouseFilterEnum.Ignore });
            }

            var icon = new TextureRect { Texture = ItemIcons.For(craft.Item), Position = new Vector2(12, rowY - 1), Size = new Vector2(16, 16), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, TextureFilter = TextureFilterEnum.Nearest, MouseFilter = MouseFilterEnum.Ignore };
            _body.AddChild(icon);
            string itemName = world.Content.TryGetItem(craft.Item, out ItemDef? made) ? made!.Names.Local() : craft.Names.Local();
            Label name = Widgets.Text(itemName, TextStyle.Small, new Vector2(32, rowY), new Vector2(ListW - 80, 12), UiPalette.Cream);
            name.ClipText = true;
            _body.AddChild(name);
            _body.AddChild(Widgets.Text(Loc.F("은 {0}", craft.Silver), TextStyle.Small, new Vector2(ListW - 52, rowY), new Vector2(50, 12), UiPalette.Gold, HorizontalAlignment.Right));
            var hit = new Control { Position = new Vector2(10, rowY - 2), Size = new Vector2(ListW - 4, Row - 2), MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand };
            hit.GuiInput += input =>
            {
                if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
                {
                    if (_craft != index)
                    {
                        _craft = index;
                        _artisanId = -1;
                        Refresh();
                    }
                }
            };
            _body.AddChild(hit);
        }

        CraftDef chosen = crafts[_craft];
        List<int> artisans = Artisans(chosen);
        // Preserve the named maker when skill rankings change. Only drawing may fall back.
        if (TreasurySelection.FindArtisan(artisans, _artisanId) < 0)
        {
            _artisanId = -1;
            Notice(Loc.T("맡길 수 없다"));
        }
        int artisan = _artisanId;
        Character? maker = world.CharacterById(artisan);
        float x = ListW + 18;
        float w = W - x - 10;
        float top = ListTop - 2;
        _body.AddChild(Widgets.Text(chosen.Names.Local(), TextStyle.Heading, new Vector2(x, top), new Vector2(w, 16), UiPalette.GoldHi));
        if (chosen.Description is { } description)
        {
            Label text = Widgets.Text(description.Local(), TextStyle.Small, new Vector2(x, top + 18), new Vector2(w, 26), UiPalette.CreamLo);
            text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _body.AddChild(text);
            text.Size = new Vector2(w, 26);
        }

        if (world.Content.TryGetItem(chosen.Item, out ItemDef? def))
        {
            _body.AddChild(Widgets.Text(Gives(def!, new Item(-1, def!.Id, 0)), TextStyle.Small, new Vector2(x, top + 46), new Vector2(w, 12), UiPalette.Jade));
        }

        int skill = world.ArtisanSkill(maker, chosen);
        string who = maker is null ? Loc.F("이름난 장인을 고용한다 (솜씨 {0}, 값 1.5배)", skill) : Loc.F("{0} (솜씨 {1})", maker.Shown(), skill);
        string[] fundsWords = { Loc.T("검소하게"), Loc.T("넉넉히"), Loc.T("아낌없이") };
        int cost = CampaignWorld.CommissionCost(chosen, _funds, artisan < 0);
        (int low, int high) = (skill + (_funds * 15), skill + (_funds * 15) + 39);
        string[] rows =
        {
            Loc.F("A 만들 사람: {0}", who),
            Loc.F("F 지원: {0}, 값 은 {1}, {2}일 걸림", fundsWords[_funds], cost, chosen.Days),
            Loc.F("기대할 만한 솜씨: {0} ~ {1}", CampaignRun.StageName(CampaignWorld.StageFor(CampaignWorld.RenownForQuality(low))), CampaignRun.StageName(CampaignWorld.StageFor(CampaignWorld.RenownForQuality(high)))),
        };
        for (int i = 0; i < rows.Length; i++)
        {
            Label row = Widgets.Text(rows[i], TextStyle.Small, new Vector2(x, top + 64 + (i * 14)), new Vector2(w, 12), i == 2 ? UiPalette.Gold : UiPalette.Cream);
            row.ClipText = true;
            _body.AddChild(row);
        }

        string? obstacle = world.CommissionObstacle(patron, _craft, artisan, _funds);
        Button order = Widgets.Button(Loc.T("Enter 맡긴다"), new Vector2(x, top + 110), new Vector2(110, 20), primary: obstacle is null, small: true);
        order.Disabled = obstacle is not null;
        order.Pressed += Order;
        _body.AddChild(order);
        if (obstacle is not null)
        {
            _body.AddChild(Widgets.Text(ObstacleWords(obstacle), TextStyle.Small, new Vector2(x + 118, top + 114), new Vector2(w - 120, 12), UiPalette.Vermilion));
        }

        float y = top + 150;
        _body.AddChild(Widgets.Text(Loc.F("맡긴 일 ({0}/{1})", world.CommissionsOf(patron.Id), CampaignWorld.MaxCommissions), TextStyle.Small, new Vector2(x, y), new Vector2(w, 12), UiPalette.GoldHi));
        y += 14;
        foreach (Commission commission in world.Commissions.Where(c => c.Patron == patron.Id))
        {
            string craftName = world.Content.TryGetCraft(commission.Craft, out CraftDef? c) ? c!.Names.Local() : "?";
            string by = commission.Artisan >= 0 ? run.PersonName(commission.Artisan) : Loc.T("고용한 장인");
            int left = Math.Max(0, commission.DoneDay - world.Day);
            _body.AddChild(Widgets.Text(Loc.F(", {0} — {1}, {2}일 남음", craftName, by, left), TextStyle.Small, new Vector2(x + 4, y), new Vector2(w - 4, 12), UiPalette.CreamLo));
            y += 12;
        }

        _hint!.Text = Loc.T("↑↓ 도안, A 만들 사람, F 지원, Enter 맡긴다, Tab 보물, Esc 닫기");
    }

    private static string ObstacleWords(string obstacle) => obstacle switch
    {
        "busy" => Loc.F("이미 {0}가지 일을 맡겼다", CampaignWorld.MaxCommissions),
        "artisan" => Loc.T("그 사람은 지금 다른 일을 하고 있다"),
        "silver" => Loc.T("은이 모자라다"),
        _ => Loc.T("맡길 수 없다"),
    };

    private void Order()
    {
        if (_run?.Patron is not { } patron)
        {
            return;
        }

        CampaignWorld world = _run.World;
        if (_page != 1 || patron.Id != _selectionPatron || _craft < 0 || _craft >= world.CraftDefs.Count)
        {
            _built = string.Empty;
            Refresh();
            return;
        }

        List<int> artisans = Artisans(world.CraftDefs[_craft]);
        int artisan = _artisanId;
        if (TreasurySelection.FindArtisan(artisans, artisan) < 0)
        {
            // Never substitute a different maker (including a paid master) for a stale offer.
            Notice(Loc.T("맡길 수 없다"));
            _built = string.Empty;
            Refresh();
            return;
        }
        if (world.CommissionObstacle(patron, _craft, artisan, _funds) is { } obstacle)
        {
            Notice(ObstacleWords(obstacle));
            GameAudio.Play("error_004", -10f, 200);
            return;
        }

        _run.Commission(_craft, artisan, _funds);
        _run.StepOnce();
        _built = string.Empty;
        Notice(Loc.T("일을 맡겼다. 다 되면 기별이 온다."));
        GameAudio.Play("confirmation_002", -6f, 200);
        Refresh();
    }

    private Control Icon(Item item, Vector2 at, int size)
    {
        var icon = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            Texture = ItemIcons.For(item.Def),
            Position = at,
            Size = new Vector2(size, size),
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        if (CampaignWorld.StageOf(item) >= 2 && !UiFx.Still)
        {
            icon.Ready += () =>
            {
                var tween = icon.CreateTween().SetLoops();
                tween.TweenProperty(icon, "modulate", new Color(1.25f, 1.15f, 0.85f), 0.9);
                tween.TweenProperty(icon, "modulate", Colors.White, 0.9);
            };
        }

        return icon;
    }

    private static Color StageColour(int stage) => stage switch
    {
        3 => UiPalette.GoldHi,
        2 => UiPalette.Plum,
        1 => UiPalette.Sky,
        _ => UiPalette.Cream,
    };

    private void MoveCraft(int direction)
    {
        int count = _run!.World.CraftDefs.Count;
        if (count == 0)
        {
            return;
        }

        int next = Math.Clamp(_craft + direction, 0, count - 1);
        if (next != _craft)
        {
            _craft = next;
            _artisanId = -1;
        }
    }

    // ---------------------------------------------------------------- input

    /// <summary>Keys while the screen is open; returns true when the key was the screen's.</summary>
    public bool HandleKey(InputEventKey key)
    {
        if (_run is null || !Visible)
        {
            return false;
        }

        if (_page == 0 && PanelChrome.FocusFilter(key, _search))
        {
            return true;
        }

        switch (key.Keycode)
        {
            case Key.Escape:
                Close();
                return true;
            case Key.T when key.ShiftPressed:
                Close();
                return true;
            case Key.Tab:
                _page = 1 - _page;
                break;
            case Key.Up:
                if (_page == 0)
                {
                    MovePiece(-1);
                }
                else
                {
                    MoveCraft(-1);
                }

                break;
            case Key.Down:
                if (_page == 0)
                {
                    MovePiece(1);
                }
                else
                {
                    MoveCraft(1);
                }

                break;
            case Key.A when _page == 1:
                if (_craft >= 0 && _craft < _run.World.CraftDefs.Count)
                {
                    _artisanId = TreasurySelection.NextArtisan(Artisans(_run.World.CraftDefs[_craft]), _artisanId);
                }
                break;
            case Key.F when _page == 1:
                _funds = (_funds + 1) % 3;
                break;
            case Key.Enter or Key.KpEnter when _page == 1:
                Order();
                return true;
            case Key.E when _page == 0:
                if (SelectedPiece() is { } gear)
                {
                    ToggleEquip(gear);
                }

                return true;
            case Key.N when _page == 0:
                if (_run.Patron is { } patron && SelectedPiece() is { } piece)
                {
                    if (_run.World.NamingObstacle(patron, piece) is null)
                    {
                        _run.NameArtifact(piece.Id);
                        _run.StepOnce();
                        Notice(Loc.T("잔치를 열고 이름을 지었다"));
                        GameAudio.Play("confirmation_002", -6f, 200);
                    }
                    else
                    {
                        GameAudio.Play("error_004", -10f, 200);
                    }
                }

                break;
            default:
                return true;
        }

        _built = string.Empty;
        Refresh();
        return true;
    }
}
