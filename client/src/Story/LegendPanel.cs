using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Story;

/// <summary>
/// 퍼지는 전설: the viewer's own legend and how far it has spread, the legends told most widely in the land, and the
/// kinds of legend they may pay to have told, each with its price, its reach and what stands in the way.
/// </summary>
public partial class LegendPanel : Panel
{
    private const int Width = 410;
    private const int Height = 300;
    private const int Split = 196;

    private CampaignRun? _run;
    private Label? _mine;
    private Label? _land;
    private Label? _ways;
    private VBoxContainer? _kinds;

    /// <summary>Raised when the panel closes.</summary>
    public event Action? Closed;

    public override void _Ready()
    {
        // It sits to the right, so the towns its legends hold stay in sight on the map.
        Position = new Vector2(640 - Width - 8, (360 - Height) / 2f);
        Size = new Vector2(Width, Height);
        MouseFilter = MouseFilterEnum.Stop;
        Widgets.Skin(this, "panel_title");
        Visible = false;
        AddChild(Widgets.Text(Loc.T("퍼지는 전설"), TextStyle.Title, new Vector2(12, 8), new Vector2(Width - 40, 20), UiPalette.GoldHi));
        AddChild(PanelChrome.CloseButton(Width, "Esc", Close));
        PanelChrome.MakeDraggable(this, "legends");

        AddChild(Widgets.Panel("well", new Vector2(8, 32), new Vector2(Split - 12, 142)));
        _mine = Widgets.Text(string.Empty, TextStyle.Body, new Vector2(14, 36), new Vector2(Split - 24, 134));
        _mine.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _mine.ClipText = true;
        AddChild(_mine);
        AddChild(Widgets.Text(Loc.T("널리 퍼진 전설"), TextStyle.Small, new Vector2(12, 180), new Vector2(Split - 20, 14), UiPalette.GoldHi));
        _land = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, 196), new Vector2(Split - 20, 56));
        _land.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _land.ClipText = true;
        AddChild(_land);
        AddChild(Widgets.Text(Loc.T("우리 전통"), TextStyle.Small, new Vector2(12, 254), new Vector2(Split - 20, 14), UiPalette.GoldHi));
        _ways = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, 268), new Vector2(Split - 20, 28));
        _ways.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _ways.ClipText = true;
        _ways.MouseFilter = MouseFilterEnum.Pass;
        AddChild(_ways);

        AddChild(Widgets.Text(Loc.T("지을 수 있는 전설"), TextStyle.Small, new Vector2(Split + 4, 32), new Vector2(Width - Split - 16, 14), UiPalette.GoldHi));
        var scroll = new ScrollContainer
        {
            Position = new Vector2(Split + 2, 48),
            Size = new Vector2(Width - Split - 10, Height - 56),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _kinds = new VBoxContainer { CustomMinimumSize = new Vector2(Width - Split - 22, 0) };
        _kinds.AddThemeConstantOverride("separation", 3);
        scroll.AddChild(_kinds);
        AddChild(scroll);
    }

    /// <summary>Opens (or refreshes) the panel for the viewer.</summary>
    public void Open(CampaignRun run)
    {
        _run = run ?? throw new ArgumentNullException(nameof(run));
        Refresh();
        Visible = true;
        GameAudio.Play("bookOpen", -8f, 100);
    }

    public void Close()
    {
        if (!Visible)
        {
            return;
        }

        Visible = false;
        Closed?.Invoke();
    }

    /// <summary>Redraws what the panel shows from the world as it is now.</summary>
    public void Refresh()
    {
        if (_run is not { } run)
        {
            return;
        }

        CampaignWorld world = run.World;
        Character? patron = run.LegendPatron;
        SpreadLegend? own = patron is null ? null : world.SpreadLegends.LastOrDefault(l => l.Subject == patron.Id && l.Regions.Count > 0);
        if (own is null)
        {
            _mine!.Text = Loc.T("아직 그대를 두고 도는 전설은 없다.\n\n은을 내고 이야기꾼과 장돌뱅이에게 전설을 지어 풀면, 고을에서 고을로 번지며 다달이 명성과 가문의 명망을 가져온다. 더 센 전설은 약한 전설의 고을을 빼앗는다.");
        }
        else
        {
            LegendDef def = world.LegendDefOf(own);
            string state = own.Complete ? Loc.T("다 퍼졌다") : Loc.F("{0}/{1}고을", own.Regions.Count, def.Regions);
            _mine!.Text = $"「{def.Names.Local()}」 · {LegendText.Theme(def.Theme)}\n{state} · {Loc.F("세기 {0}", own.Strength)}\n\n{LegendText.Fill(run, own)}";
        }

        var widest = world.SpreadLegends.Where(l => l.Regions.Count > 0).OrderByDescending(l => l.Regions.Count).ThenBy(l => l.Id).Take(5).ToList();
        _land!.Text = widest.Count == 0
            ? Loc.T("아직 고을마다 도는 전설이 없다")
            : string.Join("\n", widest.Select(l => Loc.F("{0} · {1} · {2}고을{3}", world.LegendDefOf(l).Names.Local(), run.PersonName(l.Subject), l.Regions.Count, l.Complete ? " ★" : string.Empty)));

        int[] ways = patron is null ? Array.Empty<int>() : world.TraditionsOf(patron.Culture);
        _ways!.Text = ways.Length == 0 ? "-" : string.Join(" · ", ways.Select(t => world.TraditionDefs[t].Names.Local()));
        _ways.TooltipText = string.Join("\n\n", ways.Select(t => $"{world.TraditionDefs[t].Names.Local()}: {world.TraditionDefs[t].Text.Local()}{TraditionReach(world.TraditionDefs[t])}"));

        foreach (Node child in _kinds!.GetChildren())
        {
            child.QueueFree();
        }

        int purse = run.LegendPurse;
        foreach (LegendDef def in world.LegendDefs.OrderBy(d => d.Theme).ThenBy(d => d.Cost))
        {
            string? why = patron is null ? "place" : world.LegendObstacle(patron, def, purse);
            var row = new Button
            {
                Text = Loc.F("{0} · 은 {1} · {2}고을", def.Names.Local(), def.Cost, def.Regions),
                Alignment = HorizontalAlignment.Left,
                ClipText = true,
                CustomMinimumSize = new Vector2(0, 18),
                Disabled = why is not null,
            };
            row.AddThemeFontSizeOverride("font_size", PixelFont.SmallSize);
            string sample = LegendText.Fill(def.Text.Local(), patron?.Shown() ?? Loc.T("누군가"), patron is null ? Loc.T("누군가") : world.HouseOf(patron)?.Shown() ?? patron.Shown(), patron is null ? Loc.T("어느 고을") : run.RegionName(world.LocationOf(patron)));
            string reach = Loc.F("{0} · {1}일마다 한 고을 · 세기 {2}", LegendText.Theme(def.Theme), def.SpreadDays, patron is null ? def.Strength : world.LegendStrength(patron, def));
            row.TooltipText = $"{sample}\n\n{reach}" + (why is null ? string.Empty : "\n" + LegendText.Obstacle(why, def));
            ContentId id = def.Id;
            row.Pressed += () =>
            {
                run.TellLegend(id);
                run.Note(Loc.F("전설 '{0}'을(를) 짓게 했다. 이제 고을에서 고을로 번진다", def.Names.Local()));
                GameAudio.Play("bookFlip2", -6f, 100);
                CallDeferred(nameof(Refresh));
            };
            _kinds.AddChild(row);
        }
    }

    /// <summary>What a tradition does for legends and victories, in words.</summary>
    private static string TraditionReach(TraditionDef def)
    {
        var parts = new List<string>();
        if (def.LegendStrength > 0)
        {
            parts.Add(def.LegendTheme is { } theme
                ? Loc.F("{0} 전설의 세기 +{1}", LegendText.Theme(theme), def.LegendStrength)
                : Loc.F("전설의 세기 +{0}", def.LegendStrength));
        }

        if (def.VictorySpread > 0)
        {
            parts.Add(Loc.F("이기면 전설이 {0}고을 더 퍼짐", def.VictorySpread));
        }

        if (def.VictoryFame > 0)
        {
            parts.Add(Loc.F("이기면 명성 +{0}", def.VictoryFame));
        }

        return parts.Count == 0 ? string.Empty : $" ({string.Join(", ", parts)})";
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true })
        {
            AcceptEvent();
        }
    }

    /// <summary>Esc closes the panel; it keeps the other keys while open.</summary>
    public bool HandleKey(InputEventKey key)
    {
        if (!Visible)
        {
            return false;
        }

        if (key.Keycode == Key.Escape)
        {
            Close();
            return true;
        }

        return false;
    }
}
