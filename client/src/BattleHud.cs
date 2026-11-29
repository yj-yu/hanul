using Godot;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;

namespace Hanul.Client;

/// <summary>
/// The squad cards of the battle HUD: one card per friendly squad with its soldier, name, men left and morale,
/// the number key that selects it, and a bright border while selected. Rebuilt from the world every frame.
/// </summary>
public partial class BattleHud : Control
{
    private const int CardWidth = 132;
    private const int CardHeight = 26;
    private const int Gap = 2;
    private const int BarX = 30;
    private const int BarWidth = 96;

    private static readonly Color CardBack = new(0.07f, 0.07f, 0.10f, 0.80f);
    private static readonly Color CardBackSelected = new(0.13f, 0.12f, 0.16f, 0.90f);
    private static readonly Color CardBorder = new(0.32f, 0.30f, 0.26f);
    private static readonly Color BarBack = new(0f, 0f, 0f, 0.6f);
    private static readonly Color MoraleHigh = new("#7fc46a");
    private static readonly Color MoraleMid = new("#e0b63c");
    private static readonly Color MoraleLow = new("#d9503f");

    private readonly List<Card> _cards = new();
    private double _time;

    private sealed class Card
    {
        public required Panel Panel { get; init; }

        public required StyleBoxFlat Style { get; init; }

        public required TextureRect Icon { get; init; }

        public required Label Name { get; init; }

        public required Label Key { get; init; }

        public required ColorRect Strength { get; init; }

        public required ColorRect Morale { get; init; }

        public required ColorRect Fatigue { get; init; }
    }

    public override void _Process(double delta) => _time += delta;

    /// <summary>Lays the cards out above the help line for the local side's squads.</summary>
    public void Present(BattleWorld world, int side, IReadOnlySet<int> selected, UnitSprites sprites, Color accent)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(sprites);
        int shown = 0;
        foreach (Squad squad in world.Squads)
        {
            if (squad.Side != side)
            {
                continue;
            }

            Card card = CardAt(shown);
            UnitType unit = world.UnitTypeOf(squad);
            bool isSelected = selected.Contains(squad.Id);
            card.Panel.Visible = true;
            card.Panel.Position = new Vector2(0, shown * (CardHeight + Gap));
            card.Style.BgColor = isSelected ? CardBackSelected : CardBack;
            card.Style.BorderColor = isSelected ? Colors.White : CardBorder;
            card.Key.Text = (shown + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            card.Name.Text = $"{unit.Names.Ko}  {squad.Alive}/{squad.SoldierCount}";
            if (card.Icon.Texture is not AtlasTexture atlas || atlas.Atlas != sprites.ForUnit(unit.Id))
            {
                ImageTexture? sheet = sprites.ForUnit(unit.Id);
                card.Icon.Texture = sheet is null ? null : new AtlasTexture { Atlas = sheet, Region = sprites.FrameRect(0) };
            }

            float strength = (float)squad.Alive / Math.Max(1, squad.SoldierCount);
            float morale = Mathf.Clamp((float)squad.Morale.ToDouble() / Math.Max(1, unit.Stats.Morale), 0f, 1f);
            card.Strength.Size = new Vector2(MathF.Round(BarWidth * strength), 3);
            card.Strength.Color = accent;
            card.Morale.Size = new Vector2(MathF.Round(BarWidth * morale), 2);
            Color moraleColor = morale > 0.5f ? MoraleMid.Lerp(MoraleHigh, (morale - 0.5f) * 2f) : MoraleLow.Lerp(MoraleMid, morale * 2f);
            if (squad.State == SquadState.Routing)
            {
                moraleColor = MoraleLow.Lerp(Colors.White, 0.5f + 0.5f * MathF.Sin((float)_time * 12f));
            }

            card.Morale.Color = moraleColor;
            card.Fatigue.Visible = false;
            shown++;
        }

        for (int i = shown; i < _cards.Count; i++)
        {
            _cards[i].Panel.Visible = false;
        }

        Position = new Vector2(4, 330 - shown * (CardHeight + Gap));
    }

    private Card CardAt(int index)
    {
        while (_cards.Count <= index)
        {
            var style = new StyleBoxFlat { BgColor = CardBack, BorderColor = CardBorder };
            style.SetBorderWidthAll(1);
            style.SetCornerRadiusAll(2);
            var panel = new Panel { Size = new Vector2(CardWidth, CardHeight), MouseFilter = MouseFilterEnum.Ignore };
            panel.AddThemeStyleboxOverride("panel", style);
            AddChild(panel);

            var icon = new TextureRect
            {
                Position = new Vector2(2, 1),
                Size = new Vector2(24, 24),
                StretchMode = TextureRect.StretchModeEnum.Keep,
                TextureFilter = TextureFilterEnum.Nearest,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            panel.AddChild(icon);

            var name = new Label { Position = new Vector2(BarX, 1), Size = new Vector2(BarWidth, 12), ClipText = true };
            PixelFont.Apply(name, small: true);
            panel.AddChild(name);

            var key = new Label { Position = new Vector2(CardWidth - 12, 1), Size = new Vector2(10, 12), HorizontalAlignment = HorizontalAlignment.Right };
            PixelFont.Apply(key, small: true);
            key.AddThemeColorOverride("font_color", new Color("#d8c9a3"));
            panel.AddChild(key);

            panel.AddChild(new ColorRect { Position = new Vector2(BarX, 15), Size = new Vector2(BarWidth, 3), Color = BarBack, MouseFilter = MouseFilterEnum.Ignore });
            var strength = new ColorRect { Position = new Vector2(BarX, 15), Size = new Vector2(BarWidth, 3), MouseFilter = MouseFilterEnum.Ignore };
            panel.AddChild(strength);
            panel.AddChild(new ColorRect { Position = new Vector2(BarX, 20), Size = new Vector2(BarWidth, 2), Color = BarBack, MouseFilter = MouseFilterEnum.Ignore });
            var morale = new ColorRect { Position = new Vector2(BarX, 20), Size = new Vector2(BarWidth, 2), MouseFilter = MouseFilterEnum.Ignore };
            panel.AddChild(morale);
            var fatigue = new ColorRect { Visible = false, MouseFilter = MouseFilterEnum.Ignore };
            panel.AddChild(fatigue);

            _cards.Add(new Card { Panel = panel, Style = style, Icon = icon, Name = name, Key = key, Strength = strength, Morale = morale, Fatigue = fatigue });
        }

        return _cards[index];
    }
}

/// <summary>
/// The top strip of the battle HUD: the general's health, stamina and skill slots beside the portrait, the clock and
/// the balance of men between the two armies in the middle, and a fading line for the last order given.
/// </summary>
public partial class BattleTopHud : Control
{
    private const int PanelX = 76;
    private const int BarWidth = 92;
    private const int SlotSize = 22;
    private const int BalanceX = 236;
    private const int BalanceWidth = 168;

    private static readonly Color HpColor = new("#c94a32");
    private static readonly Color StaminaColor = new("#e0b23c");
    private static readonly Color Back = new(0f, 0f, 0f, 0.55f);
    private static readonly Color SlotBack = new(0.08f, 0.08f, 0.11f, 0.85f);
    private static readonly Color SlotReady = new("#f2e6c8");
    private static readonly Color SlotCooling = new(0.35f, 0.33f, 0.30f);
    private static readonly Color Cooldown = new(0f, 0f, 0f, 0.62f);

    private readonly List<Slot> _slots = new();
    private ColorRect? _hp;
    private ColorRect? _stamina;
    private Label? _hpText;
    private Label? _kills;
    private ColorRect? _us;
    private ColorRect? _them;
    private Label? _usCount;
    private Label? _themCount;
    private Label? _clock;
    private Label? _toast;
    private string _toastText = string.Empty;
    private double _toastAge;

    private sealed class Slot
    {
        public required Panel Panel { get; init; }

        public required StyleBoxFlat Style { get; init; }

        public required Label Key { get; init; }

        public required Label Name { get; init; }

        public required ColorRect Shade { get; init; }
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(new ColorRect { Position = new Vector2(PanelX, 6), Size = new Vector2(BarWidth, 6), Color = Back, MouseFilter = MouseFilterEnum.Ignore });
        _hp = new ColorRect { Position = new Vector2(PanelX + 1, 7), Size = new Vector2(BarWidth - 2, 4), Color = HpColor, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_hp);
        AddChild(new ColorRect { Position = new Vector2(PanelX, 14), Size = new Vector2(BarWidth, 4), Color = Back, MouseFilter = MouseFilterEnum.Ignore });
        _stamina = new ColorRect { Position = new Vector2(PanelX + 1, 15), Size = new Vector2(BarWidth - 2, 2), Color = StaminaColor, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_stamina);
        _hpText = SmallLabel(new Vector2(PanelX + BarWidth + 4, 3), 60, HorizontalAlignment.Left, new Color("#f2e6c8"));
        _kills = SmallLabel(new Vector2(PanelX + BarWidth + 4, 13), 60, HorizontalAlignment.Left, new Color("#d8c9a3"));

        AddChild(new ColorRect { Position = new Vector2(BalanceX - 1, 7), Size = new Vector2(BalanceWidth + 2, 7), Color = Back, MouseFilter = MouseFilterEnum.Ignore });
        _us = new ColorRect { Position = new Vector2(BalanceX, 8), Size = new Vector2(BalanceWidth / 2f, 5), MouseFilter = MouseFilterEnum.Ignore };
        _them = new ColorRect { Position = new Vector2(BalanceX + BalanceWidth / 2f, 8), Size = new Vector2(BalanceWidth / 2f, 5), MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_us);
        AddChild(_them);
        _usCount = SmallLabel(new Vector2(BalanceX - 40, 4), 36, HorizontalAlignment.Right, new Color("#f2e6c8"));
        _themCount = SmallLabel(new Vector2(BalanceX + BalanceWidth + 4, 4), 36, HorizontalAlignment.Left, new Color("#f2e6c8"));
        _clock = SmallLabel(new Vector2(BalanceX, 16), BalanceWidth, HorizontalAlignment.Center, new Color("#d8c9a3"));
        _toast = new Label { Position = new Vector2(120, 30), Size = new Vector2(400, 14), HorizontalAlignment = HorizontalAlignment.Center, Modulate = new Color(1f, 1f, 1f, 0f) };
        PixelFont.Apply(_toast);
        _toast.AddThemeColorOverride("font_color", new Color("#f2e6c8"));
        _toast.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.9f));
        _toast.AddThemeConstantOverride("outline_size", 2);
        AddChild(_toast);
    }

    public override void _Process(double delta)
    {
        _toastAge += delta;
        if (_toast is not null)
        {
            float alpha = _toastAge < 1.6 ? 1f : Mathf.Clamp(1f - ((float)_toastAge - 1.6f) / 0.5f, 0f, 1f);
            _toast.Modulate = new Color(1f, 1f, 1f, alpha);
        }
    }

    /// <summary>Reads the general and both armies for this frame.</summary>
    public void Present(BattleWorld world, int localSide, int localGeneral, Color accentUs, Color accentThem, string lastOrder)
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
        _them!.Position = new Vector2(BalanceX + usWidth, 8);
        _them.Size = new Vector2(BalanceWidth - usWidth, 5);
        _them.Color = accentThem;
        _usCount!.Text = alive.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _themCount!.Text = enemies.ToString(System.Globalization.CultureInfo.InvariantCulture);
        int seconds = world.Tick / Sim.Core.SimClock.BattleTicksPerSecond;
        _clock!.Text = $"{seconds / 60}:{seconds % 60:00}";

        bool hasGeneral = localGeneral >= 0 && localGeneral < world.Generals.Count;
        _hp!.Visible = _stamina!.Visible = _hpText!.Visible = _kills!.Visible = hasGeneral;
        if (hasGeneral)
        {
            General general = world.Generals[localGeneral];
            float hp = Mathf.Clamp((float)general.Hp / Math.Max(1, general.Stats.Hp), 0f, 1f);
            float stamina = Mathf.Clamp((float)general.Stamina.ToDouble() / Math.Max(1, general.Stats.MaxStamina), 0f, 1f);
            _hp.Size = new Vector2(MathF.Round((BarWidth - 2) * hp), 4);
            _hp.Color = hp < 0.3f ? HpColor.Lerp(Colors.White, 0.5f + 0.5f * MathF.Sin((float)Time.GetTicksMsec() / 120f)) : HpColor;
            _stamina.Size = new Vector2(MathF.Round((BarWidth - 2) * stamina), 2);
            _hpText.Text = $"{general.Hp}";
            _kills.Text = general.Kills > 0 ? $"격파 {general.Kills}" : string.Empty;
            PresentSlots(general);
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
            _toastAge = 0;
            _toast!.Text = lastOrder;
        }
    }

    private void PresentSlots(General general)
    {
        int shown = 0;
        Fill(shown++, "Q", "집결", general.RallyCooldown, BattleWorld.RallyCooldownTicks);
        for (int k = 0; k < general.Stats.Skills.Count && k < General.MaxSkills; k++)
        {
            GeneralSkill skill = general.Stats.Skills[k];
            int total = Math.Max(1, skill.Cooldown * Sim.Core.SimClock.BattleTicksPerSecond);
            Fill(shown++, k == 0 ? "E" : "R", skill.Names.Ko, general.SkillCooldowns[k], total);
        }

        for (int i = shown; i < _slots.Count; i++)
        {
            _slots[i].Panel.Visible = false;
        }
    }

    private void Fill(int index, string key, string name, int cooldown, int total)
    {
        Slot slot = SlotAt(index);
        slot.Panel.Visible = true;
        slot.Key.Text = key;
        slot.Name.Text = name;
        float fraction = total <= 0 ? 0f : Mathf.Clamp((float)cooldown / total, 0f, 1f);
        slot.Shade.Size = new Vector2(SlotSize - 2, MathF.Round((SlotSize - 2) * fraction));
        slot.Shade.Position = new Vector2(1, 1 + (SlotSize - 2) - slot.Shade.Size.Y);
        slot.Style.BorderColor = cooldown == 0 ? SlotReady : SlotCooling;
        slot.Key.Modulate = cooldown == 0 ? Colors.White : new Color(1f, 1f, 1f, 0.6f);
    }

    private Slot SlotAt(int index)
    {
        while (_slots.Count <= index)
        {
            var style = new StyleBoxFlat { BgColor = SlotBack, BorderColor = SlotCooling };
            style.SetBorderWidthAll(1);
            style.SetCornerRadiusAll(2);
            var panel = new Panel { Position = new Vector2(PanelX + _slots.Count * (SlotSize + 4), 24), Size = new Vector2(SlotSize, SlotSize), MouseFilter = MouseFilterEnum.Ignore };
            panel.AddThemeStyleboxOverride("panel", style);
            AddChild(panel);
            var shade = new ColorRect { Position = new Vector2(1, 1), Size = new Vector2(SlotSize - 2, 0), Color = Cooldown, MouseFilter = MouseFilterEnum.Ignore };
            panel.AddChild(shade);
            var key = new Label { Position = new Vector2(0, 0), Size = new Vector2(SlotSize, SlotSize), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            PixelFont.Apply(key);
            key.AddThemeColorOverride("font_color", new Color("#f2e6c8"));
            panel.AddChild(key);
            var name = new Label { Position = new Vector2(-8, SlotSize + 1), Size = new Vector2(SlotSize + 16, 10), HorizontalAlignment = HorizontalAlignment.Center, ClipText = true };
            PixelFont.Apply(name, small: true);
            name.AddThemeColorOverride("font_color", new Color("#bfb08c"));
            panel.AddChild(name);
            _slots.Add(new Slot { Panel = panel, Style = style, Key = key, Name = name, Shade = shade });
        }

        return _slots[index];
    }

    private Label SmallLabel(Vector2 position, float width, HorizontalAlignment align, Color color)
    {
        var label = new Label { Position = position, Size = new Vector2(width, 12), HorizontalAlignment = align };
        PixelFont.Apply(label, small: true);
        label.AddThemeColorOverride("font_color", color);
        label.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.85f));
        label.AddThemeConstantOverride("outline_size", 2);
        AddChild(label);
        return label;
    }
}
