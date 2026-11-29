using System.Text;
using Godot;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Client;

/// <summary>
/// The end-of-battle card: who won, how long it took, what each side lost and what the generals did.
/// It reads the finished world only, so local and online sessions show the same card.
/// </summary>
public partial class BattleResultPanel : CanvasLayer
{
    private const int Width = 480;
    private const int Height = 262;
    private const int Portrait = 64;

    private Label? _title;
    private Label? _body;
    private Label? _footer;
    private Label? _versus;
    private Panel? _panel;
    private readonly List<Control> _portraits = new();

    public override void _Ready()
    {
        Layer = 10;
        Visible = false;

        var dim = new ColorRect { Color = new Color(0, 0, 0, 0.55f) };
        dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(dim);

        var style = new StyleBoxFlat { BgColor = new Color("#1b1b24"), BorderColor = new Color("#efe6d0") };
        style.SetBorderWidthAll(2);
        var panel = new Panel
        {
            Position = new Vector2((640 - Width) / 2f, (360 - Height) / 2f),
            Size = new Vector2(Width, Height),
        };
        panel.AddThemeStyleboxOverride("panel", style);
        AddChild(panel);
        _panel = panel;

        _title = new Label { Position = new Vector2(12 + Portrait + 12, 16) };
        _versus = new Label { Position = new Vector2(12 + Portrait + 12, 40) };
        _body = new Label { Position = new Vector2(12, 12 + Portrait + 12) };
        _footer = new Label { Position = new Vector2(12, Height - 22) };
        PixelFont.Apply(_title);
        PixelFont.Apply(_versus, small: true);
        PixelFont.Apply(_body, small: true);
        PixelFont.Apply(_footer, small: true);
        panel.AddChild(_title);
        panel.AddChild(_versus);
        panel.AddChild(_body);
        panel.AddChild(_footer);
    }

    /// <summary>Fills the card from a finished world and shows it.</summary>
    public void Present(BattleWorld world, ContentDatabase content, IReadOnlyDictionary<int, ContentId> sideCulture, int localSide, string footer)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(sideCulture);

        string NameOf(int side) => sideCulture.TryGetValue(side, out ContentId id) ? content.GetCulture(id).Names.Ko : $"side {side}";

        string outcome = world.Winner == 2 ? "무승부" : localSide < 0 ? $"{NameOf(world.Winner)} 승리" : world.Winner == localSide ? "승리" : "패배";
        string winner = world.Winner == 2 || localSide < 0 ? string.Empty : $" — {NameOf(world.Winner)}이 전장을 지켰다";
        _title!.Text = outcome + winner;
        _versus!.Text = $"{NameOf(0)} 장군  ↔  {NameOf(1)} 장군";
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
            float x = side == 0 ? 12 : Width - 12 - Portrait - 4;
            Control frame = PortraitArt.Framed(PortraitArt.General(id, Portrait), Portrait, accent, new Vector2(x, 8));
            _panel!.AddChild(frame);
            _portraits.Add(frame);
        }

        int seconds = System.Math.Max(0, world.EndTick) / SimClock.BattleTicksPerSecond;
        int rallies = 0;
        foreach (Squad squad in world.Squads)
        {
            rallies += squad.Rallies;
        }

        var body = new StringBuilder();
        body.Append("전투 시간 ").Append(seconds / 60).Append('분').Append(' ').Append(seconds % 60).Append("초 · 재집결 ").Append(rallies).Append("회\n\n");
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

            string me = side == localSide ? " (나)" : string.Empty;
            body.Append(NameOf(side)).Append(me).Append(": 생존 ").Append(alive + fled).Append('/').Append(total)
                .Append(" · 전사 ").Append(total - alive - fled).Append(" · 탈출 ").Append(fled).Append(" · 패주 중 ").Append(routing).Append('\n');
            body.Append("  장군 ").Append(generals.Length > 0 ? generals.ToString().TrimEnd() : "없음")
                .Append(" · 직접 처치 ").Append(kills).Append(" · 집결 외침 ").Append(shouts).Append(" · 문화 기술 ").Append(casts).Append('\n');
        }

        if (localSide >= 0)
        {
            body.Append('\n');
            foreach (Squad squad in world.Squads)
            {
                if (squad.Side != localSide)
                {
                    continue;
                }

                UnitType unit = world.UnitTypeOf(squad);
                body.Append("  ").Append(unit.Names.Ko).Append(' ').Append(squad.Alive).Append('/').Append(squad.SoldierCount)
                    .Append(' ').Append(StateName(squad.State)).Append('\n');
            }
        }

        _body!.Text = body.ToString().TrimEnd();
        _footer!.Text = footer;
        Visible = true;
    }

    private static string StateName(SquadState state) => state switch
    {
        SquadState.Steady => "굳건",
        SquadState.Wavering => "동요",
        SquadState.Routing => "패주",
        _ => "전멸",
    };
}
