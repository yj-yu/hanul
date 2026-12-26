using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.KeyMap;
using Hanul.Client.Ui;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;

namespace Hanul.Client;

/// <summary>
/// The squad cards of the battle HUD: one rounded card per friendly squad with its soldier, name, men left and
/// morale, the number key that selects it, and a gold trim while selected. Statistics follow the live battle.
/// </summary>
public partial class BattleHud : Control
{
    private const int CardWidth = 168;
    private const int CardHeight = 26;
    private const int Gap = 3;
    private const int CardBottom = 322;

    private const int BarX = 30;
    private const int TroopCountWidth = 44;
    private const int GroupSelectionWidth = 34;
    private const int CardRightInset = 6;
    private const int NameWidth = CardWidth - BarX - 16;
    private const int BarWidth = CardWidth - BarX - TroopCountWidth - CardRightInset - 4;
    private const int SelectedBarWidth = BarWidth - GroupSelectionWidth;

    private static readonly Color MoraleHigh = UiPalette.Jade;
    private static readonly Color MoraleMid = UiPalette.Gold;
    private static readonly Color MoraleLow = UiPalette.Vermilion;

    private readonly List<Card> _cards = new();
    private readonly List<(UnitType Unit, List<Squad> Squads)> _groups = new();
    private BattleWorld? _rosterWorld;
    private IReadOnlyList<Squad>? _rosterSquads;
    private int _rosterSide;
    private StyleBox? _cardSkin;
    private StyleBox? _selectedCardSkin;
    private ScrollContainer? _scroll;
    private Control? _roster;
    private int _reveal = -1;
    private double _time;

    private sealed class Card
    {
        public required Panel Panel { get; init; }

        public required TextureRect Icon { get; init; }

        public required Label Name { get; init; }

        public required Label Count { get; init; }
        public required Label Alert { get; init; }
        public required Label Selection { get; init; }
        public required Label RouteBlock { get; init; }

        public required PanelContainer Key { get; init; }

        public required ColorRect Strength { get; init; }

        public required ColorRect Morale { get; init; }
        public required ColorRect StrengthTrack { get; init; }
        public required ColorRect MoraleTrack { get; init; }

        public bool Selected { get; set; }

        public int LastAlive { get; set; } = -1;

        /// <summary>The squads a grouped card stands for (a great host shows one card per kind of squad).</summary>
        public List<int> Ids { get; } = new();

        public bool Grouped { get; set; }
    }

    /// <summary>More of the side's squads than this and the cards gather by kind: one card for all the spearmen.</summary>
    public const int GroupAbove = 9;

    /// <summary>Raised with a card's place (0 for the first) when the player clicks it.</summary>
    public event Action<int, bool>? CardClicked;

    /// <summary>Raised with the squads of a grouped card when the player clicks it.</summary>
    public event Action<IReadOnlyList<int>, bool>? GroupClicked;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _cardSkin = UiKit.Box("map_card");
        _selectedCardSkin = UiKit.Box("map_card_selected");
        _scroll = new ScrollContainer
        {
            Name = "SquadRoster",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
            FocusMode = FocusModeEnum.None,
            MouseForcePassScrollEvents = false,
        };
        AddChild(_scroll);
        _roster = new Control { MouseFilter = MouseFilterEnum.Ignore };
        _scroll.AddChild(_roster);
        Widgets.StyleVerticalScroll(_scroll);
    }

    public override void _Process(double delta) => _time += delta;

    /// <summary>Keep a keyboard selection in view, leaving manual scrolling alone on later frames.</summary>
    internal void Reveal(int index) => _reveal = index;

    internal Rect2 VisibleRosterRect => _scroll is { } roster && roster.IsVisibleInTree() ? roster.GetGlobalRect() : default;

    /// <summary>Lays the cards out above the help line for the local side's squads.</summary>
    public void Present(BattleWorld world, int side, IReadOnlySet<int> selected, UnitSprites sprites, Color accent, float top,
        IReadOnlySet<int>? blockedMarchSquads, bool showingMoveReceipt, float nextToSiege = 4f)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(sprites);
        BindGroups(world, side);
        if (_groups.Count > 0)
        {
            PositionRoster(PresentGrouped(selected, sprites, accent, blockedMarchSquads, showingMoveReceipt), top, nextToSiege);
            return;
        }

        int shown = 0;
        foreach (Squad squad in world.Squads)
        {
            if (squad.Side != side)
            {
                continue;
            }

            Card card = CardAt(shown);
            card.Grouped = false;
            card.Selection.Hide();
            SizeTracks(card, BarWidth);
            UnitType unit = world.UnitTypeOf(squad);
            bool isSelected = selected.Contains(squad.Id);
            card.Panel.Visible = true;
            card.Panel.Position = new Vector2(0, shown * (CardHeight + Gap));
            if (card.Selected != isSelected || card.LastAlive < 0)
            {
                card.Selected = isSelected;
                card.Panel.AddThemeStyleboxOverride("panel", isSelected ? _selectedCardSkin! : _cardSkin!);
            }

            card.Key.Show();
            ((Label)card.Key.GetChild(0)).Text = (shown + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            card.Name.Text = Loc.Of(unit.Names);
            string? alert = SquadAlert(squad);
            card.Alert.Visible = alert is not null;
            PresentAlert(card, IsRoutingOnField(squad), squad.State == SquadState.Destroyed);
            card.Panel.TooltipText = alert is null ? card.Name.Text : card.Name.Text + ", " + alert;
            if (squad.Alive > 0 && squad.State != SquadState.Destroyed)
                card.Panel.TooltipText += "\n" + Loc.T("두 번 눌러 전장에서 찾기");
            PresentRouteBlock(card, squad.IsFighting && blockedMarchSquads?.Contains(squad.Id) == true ? 1 : 0, showingMoveReceipt);

            card.Count.Text = $"{squad.Alive}/{squad.SoldierCount}";
            if (card.LastAlive >= 0 && squad.Alive < card.LastAlive)
            {
                // A loss flashes the count red for a moment.
                card.Count.Modulate = new Color(1.6f, 0.6f, 0.5f);
                card.Count.CreateTween().TweenProperty(card.Count, "modulate", Colors.White, 0.4);
            }

            card.LastAlive = squad.Alive;
            ImageTexture? sheet = sprites.ForDirectionalUnit(unit.Id, rear: false) ?? sprites.ForUnit(unit.Id);
            if (card.Icon.Texture is not AtlasTexture atlas || atlas.Atlas != sheet)
            {
                card.Icon.Texture = sheet is null ? null : new AtlasTexture { Atlas = sheet, Region = sprites.Bust(0) };
            }

            float strength = (float)squad.Alive / Math.Max(1, squad.SoldierCount);
            float morale = Mathf.Clamp((float)squad.Morale.ToDouble() / Math.Max(1, unit.Stats.Morale), 0f, 1f);
            card.Strength.Size = new Vector2(MathF.Round((BarWidth - 2) * strength), 2);
            card.Strength.Color = accent;
            card.Morale.Size = new Vector2(MathF.Round((BarWidth - 2) * morale), 2);
            Color moraleColor = morale > 0.5f ? MoraleMid.Lerp(MoraleHigh, (morale - 0.5f) * 2f) : MoraleLow.Lerp(MoraleMid, morale * 2f);
            if (squad.State == SquadState.Routing)
            {
                moraleColor = MoraleLow.Lerp(Colors.White, 0.5f + 0.5f * MathF.Sin((float)_time * 12f));
            }

            card.Morale.Color = moraleColor;
            shown++;
        }

        PositionRoster(shown, top, nextToSiege);
    }

    private void BindGroups(BattleWorld world, int side)
    {
        IReadOnlyList<Squad> squads = world.Squads;
        // A restored battle can replace the squad array while keeping the world instance.
        if (ReferenceEquals(_rosterWorld, world) && ReferenceEquals(_rosterSquads, squads) && _rosterSide == side)
        {
            return;
        }

        _rosterWorld = world;
        _rosterSquads = squads;
        _rosterSide = side;
        _groups.Clear();
        if (squads.Count(squad => squad.Side == side) <= GroupAbove)
        {
            return;
        }

        foreach (Squad squad in squads)
        {
            if (squad.Side != side)
            {
                continue;
            }

            UnitType unit = world.UnitTypeOf(squad);
            int index = _groups.FindIndex(group => group.Unit.Id == unit.Id);
            if (index < 0)
            {
                index = _groups.Count;
                _groups.Add((unit, []));
            }
            _groups[index].Squads.Add(squad);
        }
    }

    /// <summary>A great host: one card per kind of squad with the men and morale of all of them together.</summary>
    private int PresentGrouped(IReadOnlySet<int> selected, UnitSprites sprites, Color accent,
        IReadOnlySet<int>? blockedMarchSquads, bool showingMoveReceipt)
    {
        for (int shown = 0; shown < _groups.Count; shown++)
        {
            (UnitType unit, List<Squad> squads) = _groups[shown];
            Card card = CardAt(shown);
            card.Grouped = true;
            card.Ids.Clear();
            int selectedCount = 0;
            int selectedFighting = 0;
            int blockedSelected = 0;
            int alive = 0;
            int total = 0;
            int alerted = 0;
            int routing = 0;
            int escaped = 0;
            int escapedSoldiers = 0;
            int wiped = 0;
            float morale = 0f;
            int fighting = 0;
            int maxMorale = Math.Max(1, unit.Stats.Morale);
            foreach (Squad squad in squads)
            {
                card.Ids.Add(squad.Id);
                if (selected.Contains(squad.Id))
                {
                    selectedCount++;
                    if (squad.IsFighting)
                        selectedFighting++;
                    if (squad.IsFighting && blockedMarchSquads?.Contains(squad.Id) == true)
                        blockedSelected++;
                }
                alive += squad.Alive;
                total += squad.SoldierCount;
                if (IsRoutingOnField(squad))
                {
                    routing++;
                }
                else if (squad.State == SquadState.Destroyed)
                {
                    if (squad.Fled > 0)
                    {
                        escaped++;
                        escapedSoldiers += squad.Fled;
                    }
                    else
                    {
                        wiped++;
                    }
                }
                else if (SquadAlert(squad) is not null)
                {
                    alerted++;
                }
                if (squad.IsFighting)
                {
                    morale += Mathf.Clamp((float)squad.Morale.ToDouble() / maxMorale, 0f, 1f);
                    fighting++;
                }
            }
            card.Panel.Visible = true;
            card.Panel.Position = new Vector2(0, shown * (CardHeight + Gap));
            bool isSelected = selectedCount > 0;
            if (card.Selected != isSelected || card.LastAlive < 0)
            {
                card.Selected = isSelected;
                card.Panel.AddThemeStyleboxOverride("panel", isSelected ? _selectedCardSkin! : _cardSkin!);
            }

            card.Key.Visible = shown < GroupAbove;
            ((Label)card.Key.GetChild(0)).Text = (shown + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            card.Name.Text = Loc.Of(unit.Names);
            card.Alert.Visible = alerted + routing + escaped + wiped > 0;
            PresentAlert(card, routing > 0, alerted == 0 && routing == 0);
            card.Selection.Visible = isSelected;
            if (isSelected)
                card.Selection.Text = $"{selectedCount}/{squads.Count}";
            card.Count.Text = $"{alive}/{total}";
            if (card.LastAlive >= 0 && alive < card.LastAlive)
            {
                card.Count.Modulate = new Color(1.6f, 0.6f, 0.5f);
                card.Count.CreateTween().TweenProperty(card.Count, "modulate", Colors.White, 0.4);
            }

            card.LastAlive = alive;
            ImageTexture? sheet = sprites.ForDirectionalUnit(unit.Id, rear: false) ?? sprites.ForUnit(unit.Id);
            if (card.Icon.Texture is not AtlasTexture atlas || atlas.Atlas != sheet)
            {
                card.Icon.Texture = sheet is null ? null : new AtlasTexture { Atlas = sheet, Region = sprites.Bust(0) };
            }

            card.Panel.TooltipText = card.Name.Text + "\n" + Loc.F("교전 가능한 부대 {0}개 / 모두 {1}개", fighting, squads.Count);
            if (isSelected)
                card.Panel.TooltipText += "\n" + Loc.F("선택 {0}개 중 명령 가능 {1}개", selectedCount, selectedFighting);
            if (routing > 0)
                card.Panel.TooltipText += "\n" + Loc.F("패주 중인 부대 {0}개", routing);
            if (alerted > 0)
                card.Panel.TooltipText += "\n" + Loc.F("전열에 이상이 있는 부대 {0}", alerted);
            if (escaped > 0)
                card.Panel.TooltipText += "\n" + Loc.F("전투에서 빠진 부대 {0}개, 생존 {1}명", escaped, escapedSoldiers);
            if (wiped > 0)
                card.Panel.TooltipText += "\n" + Loc.F("전멸한 부대 {0}개", wiped);
            if (fighting + routing > 0)
                card.Panel.TooltipText += "\n" + Loc.T("두 번 눌러 전장에서 찾기");
            PresentRouteBlock(card, blockedSelected, showingMoveReceipt);
            morale = fighting > 0 ? morale / fighting : 0f;
            int barWidth = isSelected ? SelectedBarWidth : BarWidth;
            SizeTracks(card, barWidth);
            card.Strength.Size = new Vector2(MathF.Round((barWidth - 2) * alive / (float)Math.Max(1, total)), 2);
            card.Strength.Color = accent;
            card.Morale.Size = new Vector2(MathF.Round((barWidth - 2) * morale), 2);
            card.Morale.Color = morale > 0.5f ? MoraleMid.Lerp(MoraleHigh, (morale - 0.5f) * 2f) : MoraleLow.Lerp(MoraleMid, morale * 2f);
        }

        return _groups.Count;
    }

    private void PositionRoster(int count, float top, float nextToSiege)
    {
        for (int i = count; i < _cards.Count; i++)
        {
            _cards[i].Panel.Hide();
        }

        Visible = count > 0;
        int span = Math.Max(0, count * (CardHeight + Gap) - Gap);
        bool besideSiege = top > CardBottom - CardHeight && nextToSiege > 4f;
        float availableTop = besideSiege ? BattleTopHud.BelowTechniqueBar : top;
        float height = Math.Min(span, Math.Max(CardHeight, CardBottom - availableTop));
        Position = new Vector2(besideSiege ? nextToSiege : 4f, CardBottom - height);
        _roster!.CustomMinimumSize = new Vector2(CardWidth, span);
        _scroll!.Size = new Vector2(CardWidth + (span > height ? Widgets.VerticalScrollbarWidth : 0), height);

        if (_reveal >= 0)
        {
            if (_reveal < count && span > height)
            {
                _scroll.CallDeferred(ScrollContainer.MethodName.EnsureControlVisible, _cards[_reveal].Panel);
            }
            _reveal = -1;
        }
    }

    private static void PresentAlert(Card card, bool routing, bool terminal)
    {
        card.Alert.Text = routing ? "↓" : terminal ? "–" : "!";
        card.Alert.Modulate = terminal ? new Color(0.82f, 0.84f, 0.90f, 0.82f) : Colors.White;
    }

    private static void PresentRouteBlock(Card card, int blocked, bool showingMoveReceipt)
    {
        card.RouteBlock.Visible = blocked > 0;
        if (blocked == 0)
        {
            return;
        }

        card.RouteBlock.Text = card.Grouped ? $"×{blocked}" : "×";
        card.RouteBlock.Size = new Vector2(card.Grouped ? 23 : 12, 11);
        string detail = (showingMoveReceipt, card.Grouped) switch
        {
            (true, true) => Loc.F("직전 이동에서 길을 찾지 못한 부대 {0}개", blocked),
            (true, false) => Loc.T("직전 이동에서 경로를 찾지 못함"),
            (false, true) => Loc.F("{0}개 부대 경로 없음", blocked),
            _ => Loc.T("이 지점까지 이동 경로 없음"),
        };
        card.Panel.TooltipText += "\n" + detail;
    }

    private static void SizeTracks(Card card, int width)
    {
        Vector2 size = new(width, 4);
        card.StrengthTrack.Size = size;
        card.MoraleTrack.Size = size;
    }

    internal static bool IsRoutingOnField(Squad squad) => squad.State == SquadState.Routing && squad.Alive > 0;

    internal static string? SquadAlert(Squad squad)
    {
        if (squad.State == SquadState.Destroyed)
        {
            return squad.Fled > 0 ? Loc.F("전열 이탈, 생존 {0}명", squad.Fled) : Loc.T("전멸");
        }

        if (squad.State == SquadState.Routing)
        {
            return Loc.T("패주");
        }

        if (squad.Encirclement != Encirclement.None)
        {
            return squad.Encirclement == Encirclement.Trapped ? Loc.T("퇴로 차단") : Loc.T("포위됨");
        }

        if (squad.DisorderTicks > 0)
        {
            return Loc.T("추격 중 진형 흐트러짐");
        }

        return squad.State == SquadState.Wavering ? Loc.T("전열 동요") : null;
    }

    private Card CardAt(int index)
    {
        while (_cards.Count <= index)
        {
            Panel panel = Widgets.Panel("map_card", Vector2.Zero, new Vector2(CardWidth, CardHeight));
            int at = _cards.Count;
            panel.Name = $"BattleSquadCard{at}";
            panel.MouseFilter = MouseFilterEnum.Stop;
            panel.MouseDefaultCursorShape = CursorShape.PointingHand;
            panel.TooltipText = Terms.Annotate(Loc.T("클릭해 고른다, Ctrl+클릭으로 더한다, 위 막대는 병력, 아래 막대는 사기"), "사기");
            panel.GuiInput += input =>
            {
                if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click)
                {
                    Card clicked = _cards[at];
                    if (clicked.Grouped)
                    {
                        GroupClicked?.Invoke(clicked.Ids.ToList(), click.DoubleClick);
                    }
                    else
                    {
                        CardClicked?.Invoke(at, click.DoubleClick);
                    }

                    panel.AcceptEvent();
                }
            };
            _roster!.AddChild(panel);

            panel.AddChild(new ColorRect { Position = new Vector2(3, 3), Size = new Vector2(22, 20), Color = new Color(UiPalette.Well, 0.8f), MouseFilter = MouseFilterEnum.Ignore });
            var icon = new TextureRect
            {
                Position = new Vector2(2, 1),
                Size = new Vector2(24, 24),
                StretchMode = TextureRect.StretchModeEnum.Keep,
                TextureFilter = TextureFilterEnum.Nearest,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            panel.AddChild(icon);

            Label name = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(BarX, 2), new Vector2(NameWidth, 12));
            name.Name = "SquadName";
            name.ClipText = true;
            name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            panel.AddChild(name);
            name.Size = new Vector2(NameWidth, 12);
            Label count = Widgets.Text(string.Empty, TextStyle.Overlay,
                new Vector2(CardWidth - CardRightInset - TroopCountWidth, 13), new Vector2(TroopCountWidth, 11),
                UiPalette.CreamLo, HorizontalAlignment.Right);
            count.Name = "SquadTroopCount";
            panel.AddChild(count);
            Label alert = Widgets.Text("!", TextStyle.Small, new Vector2(6, 15), new Vector2(12, 10), UiPalette.GoldHi);
            alert.Visible = false;
            panel.AddChild(alert);

            Label routeBlock = Widgets.Text("×", TextStyle.Small, new Vector2(2, 1), new Vector2(12, 11),
                UiPalette.Vermilion.Lightened(0.40f), HorizontalAlignment.Center);
            routeBlock.Name = "BattleSquadRouteBlock";
            routeBlock.AddThemeStyleboxOverride("normal", UiTheme.Flat(UiPalette.Void, UiPalette.Vermilion, 3));
            routeBlock.Hide();
            panel.AddChild(routeBlock);

            PanelContainer key = Widgets.KeyCap("1");
            key.Position = new Vector2(CardWidth - 14, 3);
            panel.AddChild(key);

            Label selection = Widgets.Text(string.Empty, TextStyle.Overlay, new Vector2(BarX + SelectedBarWidth + 2, 13),
                new Vector2(GroupSelectionWidth - 3, 11), UiPalette.GoldHi, HorizontalAlignment.Right);
            selection.ClipText = true;
            selection.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            selection.Name = "GroupedSelectionCount";
            selection.Hide();
            panel.AddChild(selection);

            var strengthTrack = new ColorRect { Position = new Vector2(BarX, 15), Size = new Vector2(BarWidth, 4), Color = UiPalette.Void, MouseFilter = MouseFilterEnum.Ignore };
            panel.AddChild(strengthTrack);
            var strength = new ColorRect { Position = new Vector2(BarX + 1, 16), Size = new Vector2(BarWidth - 2, 2), MouseFilter = MouseFilterEnum.Ignore };
            panel.AddChild(strength);
            var moraleTrack = new ColorRect { Position = new Vector2(BarX, 19), Size = new Vector2(BarWidth, 4), Color = UiPalette.Void, MouseFilter = MouseFilterEnum.Ignore };
            panel.AddChild(moraleTrack);
            var morale = new ColorRect { Position = new Vector2(BarX + 1, 20), Size = new Vector2(BarWidth - 2, 2), MouseFilter = MouseFilterEnum.Ignore };
            panel.AddChild(morale);

            _cards.Add(new Card
            {
                Panel = panel, Icon = icon, Name = name, Count = count, Alert = alert, Key = key,
                Selection = selection, RouteBlock = routeBlock,
                StrengthTrack = strengthTrack, Strength = strength, MoraleTrack = moraleTrack, Morale = morale,
            });

        }

        return _cards[index];
    }
}

public readonly record struct BattleAbilityWindows(int TechniqueSlots, int RallyPreventions, int RallyRecoveries,
    int? FirstCounterDeadline = null, int? SecondCounterDeadline = null)
{
    public int? CounterDeadline(int slot) => slot switch { 1 => FirstCounterDeadline, 2 => SecondCounterDeadline, _ => null };
}

/// <summary>
/// The top strip of the battle HUD: the general's health, stamina and skill slots on a glass plate beside the
/// portrait, the clock and the balance of men between the two armies in a centre chip, and a toast for the last
/// order given.
/// </summary>
public partial class BattleTopHud : Control
{
    /// <summary>Where the portrait goes, so the scene can place it on the plate.</summary>
    public static readonly Vector2 PortraitAt = new(11, 9);

    /// <summary>The portrait's picture size.</summary>
    public const int PortraitSize = 34;

    public string? Location { get; init; }
    private Label? _objective;

    private const int PanelX = 58;
    private const int BarWidth = 92;
    private const int CommanderPlateWidth = PanelX + BarWidth + 36;
    private const int SlotTop = 52;
    private const int SlotHeight = 22;
    private const int SlotTextX = 23;
    private const int SlotRightInset = 5;
    internal const int BelowTechniqueBar = SlotTop + SlotHeight + 5;
    private const int BalanceX = 248;
    private const int BalanceWidth = 144;

    private static readonly Color HpColor = UiPalette.Vermilion;
    private static readonly Color StaminaColor = UiPalette.Gold;

    private readonly List<Slot> _slots = new();

    /// <summary>Raised with a slot's place (0 rally, 1 first skill, 2 second) when the player clicks it.</summary>
    public event Action<int, MouseButton>? SlotClicked;

    internal int PinnedAbilitySlot { get; set; } = -1;

    internal int HoveredAbilitySlot
    {
        get
        {
            Control? hovered = GetViewport().GuiGetHoveredControl();
            if (hovered is not null)
            {
                for (int i = 0; i < _slots.Count; i++)
                {
                    Panel panel = _slots[i].Panel;
                    if (panel.IsVisibleInTree() && (hovered == panel || panel.IsAncestorOf(hovered)))
                    {
                        return i;
                    }
                }
            }
            return -1;
        }
    }
    private TextureRect? _healthIcon;
    private TextureRect? _staminaIcon;
    private ColorRect? _hp;
    private ColorRect? _stamina;
    private ColorRect? _staminaNeeded;
    private Label? _hpText;
    private Label? _kills;
    private Label? _commanderDown;
    private ColorRect? _us;
    private ColorRect? _them;
    private Label? _usCount;
    private Label? _themCount;
    private Label? _clock;
    private bool _clockPaused;
    private PanelContainer? _toast;
    private Label? _toastLabel;
    private Panel? _abilityPreview;
    private Label? _abilityPreviewLabel;
    private string _toastText = string.Empty;
    private double _toastAge = 99;
    private Panel? _plate;

    private sealed class Slot
    {
        public required Panel Panel { get; init; }

        public required GeneralSkillIcon Icon { get; init; }

        public required Label Name { get; init; }

        public required Label Status { get; init; }

        public required ColorRect Shade { get; init; }

        public bool Ready { get; set; } = true;

        public bool Pinned { get; set; }

        public bool Opportunity { get; set; }
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _plate = Widgets.Panel("panel_glass", new Vector2(3, 3), new Vector2(CommanderPlateWidth, 45));
        AddChild(_plate);

        _healthIcon = new TextureRect { Texture = UiKit.Icon("heart"), Position = new Vector2(PanelX, 6), MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_healthIcon);
        (Panel hpTrack, ColorRect hp) = Widgets.Bar(new Vector2(PanelX + 11, 7), new Vector2(BarWidth, 7), HpColor);
        AddChild(hpTrack);
        _hp = hp;
        _staminaIcon = new TextureRect { Texture = UiKit.Icon("bolt"), Position = new Vector2(PanelX, 15), MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_staminaIcon);
        (Panel staminaTrack, ColorRect stamina) = Widgets.Bar(new Vector2(PanelX + 11, 17), new Vector2(BarWidth, 5), StaminaColor);
        AddChild(staminaTrack);
        _stamina = stamina;
        _staminaNeeded = new ColorRect
        {
            Name = "AbilityStaminaThreshold",
            Size = new Vector2(1, 7),
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        AddChild(_staminaNeeded);
        _hpText = SmallLabel(new Vector2(PanelX + BarWidth + 14, 4), 30, HorizontalAlignment.Left, UiPalette.Cream);
        _kills = SmallLabel(new Vector2(PanelX + BarWidth + 14, 14), 30, HorizontalAlignment.Left, UiPalette.GoldHi);
        _commanderDown = SmallLabel(new Vector2(PanelX, 18), 126, HorizontalAlignment.Left, UiPalette.Vermilion.Lightened(0.3f));
        _commanderDown.Name = "CommanderDown";
        _commanderDown.Hide();

        Panel centre = Widgets.Panel("panel_glass", new Vector2(BalanceX - 40, 3), new Vector2(BalanceWidth + 80, Location is null ? 28 : 37));
        AddChild(centre);
        AddChild(new ColorRect { Position = new Vector2(BalanceX - 1, 8), Size = new Vector2(BalanceWidth + 2, 7), Color = UiPalette.Void, MouseFilter = MouseFilterEnum.Ignore });
        _us = new ColorRect { Position = new Vector2(BalanceX, 9), Size = new Vector2(BalanceWidth / 2f, 5), MouseFilter = MouseFilterEnum.Ignore };
        _them = new ColorRect { Position = new Vector2(BalanceX + BalanceWidth / 2f, 9), Size = new Vector2(BalanceWidth / 2f, 5), MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_us);
        AddChild(_them);
        AddChild(new ColorRect { Position = new Vector2(BalanceX, 9), Size = new Vector2(BalanceWidth, 1), Color = new Color(1f, 1f, 1f, 0.25f), MouseFilter = MouseFilterEnum.Ignore });
        _usCount = SmallLabel(new Vector2(BalanceX - 38, 5), 34, HorizontalAlignment.Right, UiPalette.Cream);
        _themCount = SmallLabel(new Vector2(BalanceX + BalanceWidth + 4, 5), 34, HorizontalAlignment.Left, UiPalette.Cream);
        _clock = SmallLabel(new Vector2(BalanceX, 16), BalanceWidth, HorizontalAlignment.Center, UiPalette.CreamLo);
        if (Location is { } name)
        {
            Label location = SmallLabel(new Vector2(BalanceX - 34, 27), BalanceWidth + 68, HorizontalAlignment.Center, UiPalette.Cream);
            location.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            location.Text = name;
            _objective = location;
        }

        _toast = Widgets.Chip();
        _toast.Modulate = new Color(1f, 1f, 1f, 0f);
        _toastLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        Widgets.Style(_toastLabel, TextStyle.Body, UiPalette.GoldHi);
        _toast.AddChild(_toastLabel);
        AddChild(_toast);

        _abilityPreview = Widgets.Panel("panel_glass", Vector2.Zero, new Vector2(1, 27));
        _abilityPreview.MouseFilter = MouseFilterEnum.Ignore;
        _abilityPreview.Hide();
        AddChild(_abilityPreview);
        _abilityPreviewLabel = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(6, 1), new Vector2(1, 25),
            UiPalette.Cream, HorizontalAlignment.Center);
        _abilityPreviewLabel.Name = "AbilityPreviewSummary";
        _abilityPreviewLabel.VerticalAlignment = VerticalAlignment.Center;
        _abilityPreviewLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _abilityPreviewLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _abilityPreviewLabel.ClipText = true;
        _abilityPreview.AddChild(_abilityPreviewLabel);
    }

    internal bool AbilityPreviewVisible => _abilityPreview is { Visible: true };

    internal void PresentAbilityPreview(string title, string targets, GeneralAbilityStatus? status = null, int stamina = 0,
        int maxStamina = 0, string practice = "", string followUp = "")
    {
        if (_abilityPreview is null || _abilityPreviewLabel is null)
            return;

        if (_staminaNeeded is { } marker)
        {
            marker.Visible = status is { StaminaCost: > 0 } && maxStamina > 0;
            if (marker.Visible && status is { } selected)
            {
                float target = Mathf.Clamp((float)selected.StaminaCost / maxStamina, 0f, 1f);
                marker.Position = new Vector2(PanelX + 12 + MathF.Round((BarWidth - 2) * target), 16);
                marker.Color = GeneralSkillText.StaminaShortfall(selected, stamina) > 0
                    ? UiPalette.Vermilion.Lightened(0.32f) : UiPalette.Cream;
            }
        }

        _abilityPreview.Visible = title.Length > 0;
        if (!_abilityPreview.Visible)
            return;

        _abilityPreviewLabel.Text = $"{title}\n{targets}";
        if (followUp.Length > 0)
            _abilityPreviewLabel.Text += "\n" + followUp;
        if (practice.Length > 0)
            _abilityPreviewLabel.Text += "\n" + practice;
        Font font = _abilityPreviewLabel.GetThemeFont("font");
        int fontSize = _abilityPreviewLabel.GetThemeFontSize("font_size");
        float longest = _abilityPreviewLabel.Text.Split('\n').Max(line => font.GetStringSize(line, fontSize: fontSize).X);
        float width = Mathf.Min(Mathf.Ceil(longest) + 14, 350);
        _abilityPreviewLabel.Size = new Vector2(width - 12, 25);
        int lines = _abilityPreviewLabel.GetLineCount();
        float lineHeight = font.GetHeight(fontSize);
        float spacing = _abilityPreviewLabel.GetThemeConstant("line_spacing");
        float height = Mathf.Max(25f, Mathf.Ceil(lines * lineHeight + Math.Max(0, lines - 1) * spacing) + 2f);
        _abilityPreviewLabel.Size = new Vector2(width - 12, height);
        _abilityPreview.Size = new Vector2(width, height + 2f);
    }

    internal void PlaceAbilityPreview(ReadOnlySpan<Rect2> blocked)
    {
        if (_abilityPreview is not { Visible: true } panel)
            return;

        Vector2 size = panel.Size;
        float center = Mathf.Round((640f - size.X) / 2f);
        Vector2 best = new(center, BelowTechniqueBar);
        float bestDistance = float.PositiveInfinity;

        // A free position starts at the preferred top or below a panel. At that height it can sit
        // in the middle, or against either side of an obstacle.
        for (int row = -1; row < blocked.Length; row++)
        {
            float y = row < 0 ? BelowTechniqueBar : Mathf.Ceil(blocked[row].End.Y);
            if (y < BelowTechniqueBar || y - BelowTechniqueBar > bestDistance || y + size.Y > 330f)
                continue;

            for (int column = -1; column < blocked.Length; column++)
            {
                Consider(column < 0 ? center : Mathf.Ceil(blocked[column].End.X), y, size, blocked);
                if (column >= 0)
                    Consider(Mathf.Floor(blocked[column].Position.X - size.X), y, size, blocked);
                if (bestDistance == 0)
                {
                    panel.Position = best;
                    return;
                }
            }
        }

        panel.Position = best;

        void Consider(float x, float y, Vector2 previewSize, ReadOnlySpan<Rect2> obstacles)
        {
            float distance = y - BelowTechniqueBar + 0.35f * MathF.Abs(x - center);
            if (x < 4f || x + previewSize.X > 636f || distance >= bestDistance)
                return;

            var box = new Rect2(x, y, previewSize.X, previewSize.Y);
            foreach (Rect2 obstacle in obstacles)
            {
                if (box.Intersects(obstacle))
                    return;
            }

            best = box.Position;
            bestDistance = distance;
        }
    }

    public override void _Process(double delta)
    {
        _toastAge += delta;
        if (_toast is not null)
        {
            float alpha = _toastAge < 1.6 ? Mathf.Clamp((float)_toastAge / 0.12f, 0f, 1f) : Mathf.Clamp(1f - ((float)_toastAge - 1.6f) / 0.5f, 0f, 1f);
            _toast.Modulate = new Color(1f, 1f, 1f, alpha);
            float drop = _toastAge < 0.2 ? (float)(1.0 - _toastAge / 0.2) * -6f : 0f;
            _toast.Position = new Vector2(MathF.Round((640 - _toast.Size.X) / 2f), MathF.Round((Location is null ? 36 : 45) + drop));
        }
    }

    internal static string SpeedMark(double speed) => speed < 1.0 ? "×0.5" : speed >= 2.0 ? "×2" : "×1";

    /// <summary>Reads the general and both armies for this frame.</summary>
    public void Present(BattleWorld world, int localSide, int localGeneral, Color accentUs, Color accentThem,
        string lastOrder, bool paused, double speed, BattleAbilityWindows windows = default)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(lastOrder);
        int us = localSide >= 0 ? localSide : 0;
        int alive = world.AliveCount(us);
        int enemies = world.AliveCount(1 - us);
        float share = alive + enemies == 0 ? 0.5f : (float)alive / (alive + enemies);
        float usWidth = MathF.Round(BalanceWidth * share);
        _us!.Size = new Vector2(usWidth, 5);
        _us.Color = accentUs;
        _them!.Position = new Vector2(BalanceX + usWidth, 9);
        _them.Size = new Vector2(BalanceWidth - usWidth, 5);
        _them.Color = accentThem;
        _usCount!.Text = alive.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _themCount!.Text = enemies.ToString(System.Globalization.CultureInfo.InvariantCulture);
        int seconds = world.Tick / Sim.Core.SimClock.BattleTicksPerSecond;
        string time = $"{seconds / 60}:{seconds % 60:00}";
        if (world.Weather != BattleWeather.Clear)
        {
            time += $"    {BattleWeatherFx.NameOf(world.Weather)}";
        }
        if (paused)
        {
            time += "    " + Loc.T("잠시 멈춤");
        }
        else if (speed != 1.0)
        {
            time += "    " + SpeedMark(speed);
        }

        if (world.GuardCart && world.IsOver && _objective is { } outcome)
        {
            outcome.Text = world.Winner == 0
                ? Loc.IsEnglish ? "Wagon safe" : "수레를 지켰다"
                : Loc.IsEnglish ? "Wagon lost" : "수레를 빼앗겼다";
        }
        else if (world.GuardCart && _objective is { } goal)
        {
            const int hz = Sim.Core.SimClock.BattleTicksPerSecond;
            int hold = Math.Max(0, BattleWorld.CartHoldTicks - world.Tick + hz - 1) / hz;
            int danger = (BattleWorld.CartLossTicks - world.CartDangerTicks + hz - 1) / hz;
            string regroup = Hotkeys.Caption("battle.plan.regroup");
            int sacks = CampaignHandoff.Rally?.Delivery(world.CartDamage) ?? 0;
            string task = world.CartDangerTicks > 0
                ? Loc.IsEnglish ? $"Lost in {danger}s" : $"탈취까지 {danger}초"
                : Loc.IsEnglish ? $"Guard {hold}s" : $"수레 엄호 {hold}초";
            goal.Text = Loc.IsEnglish
                ? $"{task} · {sacks} {(sacks == 1 ? "sack" : "sacks")} · {regroup} Regroup"
                : $"{task} · 쌀 {sacks}자루 · {regroup} 집결";
            goal.Modulate = world.CartDangerTicks > 0 ? new Color("#ff9c74") : Colors.White;
        }
        _clock!.Text = time;
        if (_clockPaused != paused)
        {
            _clockPaused = paused;
            _clock.AddThemeColorOverride("font_color", paused ? UiPalette.GoldHi : UiPalette.CreamLo);
        }

        bool hasGeneral = localGeneral >= 0 && localGeneral < world.Generals.Count;
        General? general = hasGeneral ? world.Generals[localGeneral] : null;
        bool down = general is { IsAlive: false };
        _commanderDown!.Visible = down;
        if (down)
            _commanderDown.Text = Loc.T("장수 전투 불능");
        _plate!.Visible = hasGeneral;
        _plate.Size = new Vector2(down ? PanelX + 106 : CommanderPlateWidth, 45);
        bool hasVitals = general is { IsAlive: true };
        _healthIcon!.Visible = _staminaIcon!.Visible = _hp!.GetParent<Control>().Visible
            = _stamina!.GetParent<Control>().Visible = _hpText!.Visible = _kills!.Visible = hasVitals;
        if (general is { IsAlive: true })
        {
            float hp = Mathf.Clamp((float)general.Hp / Math.Max(1, general.Stats.Hp), 0f, 1f);
            float stamina = Mathf.Clamp((float)general.Stamina.ToDouble() / Math.Max(1, general.Stats.MaxStamina), 0f, 1f);
            _hp.Size = new Vector2(MathF.Round((BarWidth - 2) * hp), 5);
            _hp.Color = hp < 0.3f ? HpColor.Lerp(Colors.White, 0.5f + 0.5f * MathF.Sin((float)Time.GetTicksMsec() / 120f)) : HpColor;
            _stamina.Size = new Vector2(MathF.Round((BarWidth - 2) * stamina), 3);
            _hpText.Text = $"{general.Hp}";
            _kills.Text = general.Kills > 0 ? Loc.F("격파 {0}", general.Kills) : string.Empty;
            PresentSlots(general, windows);
        }
        else
        {
            foreach (Slot slot in _slots)
            {
                slot.Panel.Visible = false;
            }
        }

        if (lastOrder != _toastText)
        {
            _toastText = lastOrder;
            _toastAge = lastOrder.Length > 0 ? 0 : 99;
            _toastLabel!.Text = lastOrder;
            _toast!.ResetSize();
        }
    }

    private void PresentSlots(General general, BattleAbilityWindows windows)
    {
        int shown = 0;
        string rally = Loc.T("집결");
        string rallyTip = Loc.T("집결: 흩어진 병사를 장수 곁으로 불러 사기를 올린다") + "\n"
            + Loc.F("기력 {0}, 재사용 {1}초", General.RallyStaminaCost, SecondsRemaining(BattleWorld.RallyCooldownTicks));
        Fill(shown++, KeyBinds.Label(KeyBinds.Of(GeneralKey.Rally)), rally, general.RallyStatus, BattleWorld.RallyCooldownTicks,
            general.Stamina.FloorToInt(), rallyTip, null, windows);
        for (int k = 0; k < general.Stats.Skills.Count && k < General.MaxSkills; k++)
        {
            GeneralSkill skill = general.Stats.Skills[k];
            int total = Math.Max(1, skill.Cooldown * Sim.Core.SimClock.BattleTicksPerSecond);
            // A skill grown along a path shows its rank as stars and the path in the tooltip.
            string stars = skill.Rank > 0 ? new string('★', skill.Rank) : string.Empty;
            string tip = SkillDetails(skill);
            Fill(shown++, KeyBinds.Label(KeyBinds.Of(k == 0 ? GeneralKey.Skill1 : GeneralKey.Skill2)),
                Loc.Of(skill.Names) + stars, general.SkillStatus(k), total, general.Stamina.FloorToInt(), tip, skill.Kind, windows);
        }

        float x = 3;
        for (int i = 0; i < shown; i++)
        {
            Panel panel = _slots[i].Panel;
            panel.Position = new Vector2(x, SlotTop);
            x += panel.Size.X + 4;
        }

        for (int i = shown; i < _slots.Count; i++)
        {
            _slots[i].Panel.Visible = false;
        }
    }

    private static string SkillDetails(GeneralSkill skill)
    {
        string title = skill.Path is null ? Loc.Of(skill.Names)
            : Loc.F("{0}, {1} {2}단계", Loc.Of(skill.Names), Loc.Of(skill.Path), skill.Rank);
        string flourish = GeneralSkillText.Flourish(skill);
        string details = $"{title}\n{GeneralSkillText.Effect(skill)}\n{GeneralSkillText.Terms(skill)}";
        return flourish.Length == 0 ? details : $"{details}\n{flourish}";
    }

    private static int SecondsRemaining(int ticks) =>
        (ticks + Sim.Core.SimClock.BattleTicksPerSecond - 1) / Sim.Core.SimClock.BattleTicksPerSecond;

    private void Fill(int index, string key, string name, GeneralAbilityStatus status, int total, int stamina, string tooltip, GeneralSkillKind? kind, BattleAbilityWindows windows)
    {
        Slot slot = SlotAt(index);
        slot.Panel.Visible = true;
        int seconds = SecondsRemaining(status.CooldownTicks);
        int shortfall = GeneralSkillText.StaminaShortfall(status, stamina);
        string state = GeneralSkillText.Readiness(status, stamina);
        string previewHelp = _clockPaused
            ? Loc.T("왼쪽이나 오른쪽 클릭으로 범위 고정 또는 해제")
            : Loc.T("왼쪽 클릭으로 발동, 오른쪽 클릭으로 범위 고정 또는 해제");
        bool rallyPrevention = kind is null && windows.RallyPreventions > 0;
        bool rallyRecovery = kind is null && windows.RallyRecoveries > 0;
        bool opportunity = status.Ready && (rallyPrevention || rallyRecovery || (windows.TechniqueSlots & (1 << index)) != 0);
        int fogReload = kind == GeneralSkillKind.Fog ? SecondsRemaining(windows.CounterDeadline(index) ?? 0) : 0;
        string timelyUse = opportunity ? kind switch
        {
            GeneralSkillKind.Fog => Loc.T("지금 사격 위협을 막을 수 있다."),
            GeneralSkillKind.BreakCharge => Loc.T("지금 다가오는 돌격을 저지할 수 있다."),
            GeneralSkillKind.Bind or GeneralSkillKind.Fervour => Loc.T("지금 쓰면 아군의 패주를 막을 수 있다."),
            GeneralSkillKind.Terror => Loc.T("지금 쓰면 적 부대를 패주시킬 수 있다."),
            GeneralSkillKind.FieldAid => Loc.T("지금 중상병 여러 명을 회복시킬 수 있다."),
            GeneralSkillKind.Bulwark => Loc.T("곧 화살이 닿을 부대를 보호할 수 있다."),
            _ when rallyPrevention && rallyRecovery => Loc.F("패주 방지 {0}개 부대, 재집결 {1}개 부대",
                windows.RallyPreventions, windows.RallyRecoveries),
            _ when rallyPrevention => Loc.F("아군 {0}개 부대의 패주를 막을 수 있다.", windows.RallyPreventions),
            _ => Loc.F("패주한 아군 {0}개 부대를 다시 모을 수 있다.", windows.RallyRecoveries),
        } : string.Empty;
        string advice = opportunity ? timelyUse : fogReload > 0 ? GeneralSkillText.FogReload(fogReload) : state;
        slot.Panel.TooltipText = $"{tooltip}  [{key}]\n{advice}\n{previewHelp}";
        slot.Icon.SetKind(kind);
        if (!string.Equals(slot.Name.Text, name, StringComparison.Ordinal))
        {
            slot.Name.Text = name;
            Font font = slot.Name.GetThemeFont("font");
            int size = slot.Name.GetThemeFontSize("font_size");
            float labelWidth = Mathf.Clamp(Mathf.Ceil(font.GetStringSize(name, fontSize: size).X) + 2, 28, 132);
            slot.Panel.Size = new Vector2(SlotTextX + labelWidth + SlotRightInset, SlotHeight);
            slot.Name.Size = new Vector2(labelWidth, 12);
            slot.Status.Size = new Vector2(labelWidth, 10);
        }
        slot.Status.Text = status.Blocker switch
        {
            GeneralAbilityBlocker.Cooldown => $"{key}  {Loc.F("{0}초", seconds)}",
            GeneralAbilityBlocker.Stamina => $"{key} −{shortfall}",
            _ when opportunity && rallyRecovery && !rallyPrevention => $"↑  {key}",
            _ when fogReload > 0 => $"{key}  ≈{Loc.F("{0}초", fogReload)}",
            _ => opportunity ? $"!  {key}" : key,
        };
        slot.Status.Modulate = opportunity ? UiPalette.GoldHi
            : status.Blocker == GeneralAbilityBlocker.Stamina ? UiPalette.Vermilion.Lightened(0.28f)
            : fogReload > 0 ? UiPalette.Sky : UiPalette.Cream;
        float fraction = total <= 0 ? 0f : Mathf.Clamp((float)status.CooldownTicks / total, 0f, 1f);
        float shadeSize = slot.Icon.Size.X + 2;
        slot.Shade.Size = new Vector2(shadeSize, MathF.Round(shadeSize * fraction));
        slot.Shade.Position = new Vector2(3, 3 + shadeSize - slot.Shade.Size.Y);
        bool ready = status.Ready;
        bool pinned = index == PinnedAbilitySlot;
        if (ready != slot.Ready || pinned != slot.Pinned || opportunity != slot.Opportunity)
        {
            if (ready && !slot.Ready)
                UiFx.Punch(slot.Panel, 0.25f);

            slot.Ready = ready;
            slot.Pinned = pinned;
            slot.Opportunity = opportunity;
            slot.Panel.AddThemeStyleboxOverride("panel", TechniqueCardStyle(ready, pinned, opportunity));
            slot.Name.AddThemeColorOverride("font_color", pinned ? UiPalette.Sky : UiPalette.Cream);
        }

        slot.Icon.Modulate = new Color(Colors.White, ready ? 1f : 0.65f);
    }

    private static StyleBoxFlat TechniqueCardStyle(bool ready, bool pinned, bool opportunity = false)
    {
        Color border = pinned ? new Color(UiPalette.Sky, 0.8f)
            : opportunity ? UiPalette.GoldHi : ready ? new Color(UiPalette.Gold, 0.42f) : UiTheme.HairlineStrong;
        return UiTheme.Flat(UiTheme.Glass, border, UiTheme.RadiusSmall);
    }

    private Slot SlotAt(int index)
    {
        while (_slots.Count <= index)
        {
            int at = _slots.Count;
            var panel = new Panel
            {
                Name = $"BattleTechnique{at}",
                Size = new Vector2(SlotTextX + SlotRightInset, SlotHeight),
                MouseFilter = MouseFilterEnum.Stop,
                MouseDefaultCursorShape = CursorShape.PointingHand,
            };
            panel.AddThemeStyleboxOverride("panel", TechniqueCardStyle(ready: true, pinned: false));
            AddChild(panel);
            var icon = new GeneralSkillIcon { Position = new Vector2(4, 4), Size = new Vector2(14, 14) };
            panel.AddChild(icon);
            var shade = new ColorRect { Color = new Color(0f, 0f, 0f, 0.6f), MouseFilter = MouseFilterEnum.Ignore };
            panel.AddChild(shade);
            Label name = Widgets.Text(string.Empty, TextStyle.Overlay, new Vector2(SlotTextX, 1), color: UiPalette.Cream);
            name.Name = "TechniqueName";
            name.ClipText = true;
            name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            panel.AddChild(name);
            Label status = Widgets.Text(string.Empty, TextStyle.Overlay, new Vector2(SlotTextX, 11));
            status.Name = "TechniqueStatus";
            status.AddThemeFontSizeOverride("font_size", 6);
            status.ClipText = true;
            status.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            panel.AddChild(status);
            panel.GuiInput += input =>
            {
                if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right } click)
                {
                    SlotClicked?.Invoke(at, click.ButtonIndex);
                    panel.AcceptEvent();
                }
            };
            _slots.Add(new Slot { Panel = panel, Icon = icon, Name = name, Status = status, Shade = shade });
        }

        return _slots[index];
    }

    private Label SmallLabel(Vector2 position, float width, HorizontalAlignment align, Color color)
    {
        Label label = Widgets.Text(string.Empty, TextStyle.Overlay, position, new Vector2(width, 12), color, align);
        AddChild(label);
        return label;
    }
}
