using System.Globalization;
using System.Text;
using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Hanul.Sim.Numerics;

namespace Hanul.Client.Campaign;

/// <summary>
/// The campaign map: the border's regions and roads, the armies on them, the player's orders (click an army,
/// right-click a region) and the chronicle. When one of the player's armies meets the enemy the map stops and
/// offers the field; the battle scene brings the result back through <see cref="CampaignHandoff"/>.
/// </summary>
public partial class CampaignScene : Node2D
{
    private const int ViewWidth = 640;
    private const int ViewHeight = 360;
    private const int PromptWidth = 420;
    private const int PromptHeight = 92;
    private const float ArmyPickRadius = 14f;
    private static readonly Rect2 MapArea = new(30, 68, 456, 178);
    private static readonly Color Parchment = new("#e6d9b8");
    private static readonly Color MapFill = new("#dccb9f");
    private static readonly Color Ink = new("#2b2117");
    private static readonly Color Track = new("#9a856a");
    private static readonly Color RoadEdge = new("#6b4f2a");
    private static readonly Color RoadFill = new("#e8cf96");
    private static readonly Color Neutral = new("#8a857c");
    private static readonly Color Selection = new("#fff6dc");
    private static readonly Color BattleColor = new("#c8321e");
    private static readonly Color PathColor = new("#4a3a2a");

    private readonly Dictionary<int, Color> _factionColor = new();
    private readonly Dictionary<int, Vector2> _armyPixels = new();
    private readonly Dictionary<int, int> _stackAt = new();
    private Vector2[] _regionPixels = Array.Empty<Vector2>();
    private CampaignRun? _run;
    private ContentDatabase? _content;
    private UnitSprites? _sprites;
    private int _selectedArmy = -1;
    private int _hoverRegion = -1;
    private int _pausedSpeed = 8;
    private Label? _hud;
    private Label? _info;
    private Label? _log;
    private Label? _help;
    private Panel? _prompt;
    private Label? _promptText;
    private string? _screenshotPath;
    private int _screenshotFrame = 4;
    private int _frames;

    private CampaignWorld World => _run!.World;

    public override void _Ready()
    {
        ulong seed = (ulong)Time.GetTicksMsec();
        bool autoplay = false;
        string left = "core:culture/hanmoe";
        string right = "core:culture/cheonwon";
        int fastForward = 0;
        int speed = 8;
        bool fight = false;
        int select = -1;
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            // godot --path client -- --campaign --seed=2 --left=core:culture/hanmoe --right=core:culture/cheonwon
            //   [--autoplay] [--fast-forward=TICKS] [--fight] [--select=ARMY] [--speed=N]
            //   [--map-screenshot=PATH] [--screenshot-frame=N]
            // --fight stops the fast-forward at the player's first battle and takes the field; with the battle
            // scene's --auto-return the result comes back here, which is how the whole loop is checked headless.
            if (arg == "--autoplay")
            {
                autoplay = true;
            }
            else if (arg == "--fight")
            {
                fight = true;
            }
            else if (arg.StartsWith("--select=", StringComparison.Ordinal))
            {
                select = int.Parse(arg["--select=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--left=", StringComparison.Ordinal))
            {
                left = arg["--left=".Length..];
            }
            else if (arg.StartsWith("--right=", StringComparison.Ordinal))
            {
                right = arg["--right=".Length..];
            }
            else if (arg.StartsWith("--seed=", StringComparison.Ordinal))
            {
                seed = ulong.Parse(arg["--seed=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--fast-forward=", StringComparison.Ordinal))
            {
                fastForward = int.Parse(arg["--fast-forward=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--speed=", StringComparison.Ordinal))
            {
                speed = int.Parse(arg["--speed=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--map-screenshot=", StringComparison.Ordinal))
            {
                _screenshotPath = arg["--map-screenshot=".Length..];
            }
            else if (arg.StartsWith("--screenshot-frame=", StringComparison.Ordinal))
            {
                _screenshotFrame = int.Parse(arg["--screenshot-frame=".Length..], CultureInfo.InvariantCulture);
            }
        }

        _content = ContentDatabase.LoadDirectory(ContentPaths.Resolve());
        _sprites = UnitSprites.Load();
        bool fresh = CampaignHandoff.Run is null;
        if (CampaignHandoff.Run is { } resumed)
        {
            _run = resumed;
        }
        else
        {
            CampaignSetup setup = CampaignSetup.BorderWar(_content, seed, ContentId.Parse(left), ContentId.Parse(right));
            _run = new CampaignRun(_content, setup, playerFaction: 0, autoplay) { Speed = speed, FightOwnBattles = !autoplay || fight };
            CampaignHandoff.Run = _run;
        }

        _pausedSpeed = _run.Speed > 0 ? _run.Speed : 8;
        for (int f = 0; f < World.Factions.Count; f++)
        {
            _factionColor[f] = new Color(_content.GetCulture(World.Factions[f].Culture).Palette.Base);
        }

        LayOutRegions();
        BuildHud();
        if (!fresh)
        {
            return;
        }

        _selectedArmy = select;
        for (int i = 0; i < fastForward && _run.StepOnce(); i++)
        {
        }

        if (fight && _run.AwaitingBattle is { } waiting)
        {
            CampaignHandoff.Open(_run, waiting);
            _screenshotPath = null;
            GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, Main.BattleScenePath);
        }
    }

    public override void _Process(double delta)
    {
        if (_run is null)
        {
            return;
        }

        _run.Update(delta);
        PlaceArmies();
        _hoverRegion = RegionAt(GetLocalMousePosition());
        if (_selectedArmy >= 0 && World.ArmyById(_selectedArmy) is not { IsAlive: true })
        {
            _selectedArmy = -1;
        }

        UpdateHud();
        UpdatePrompt();
        QueueRedraw();

        if (_screenshotPath is not null && ++_frames > _screenshotFrame)
        {
            Error saved = GetViewport().GetTexture().GetImage().SavePng(_screenshotPath);
            GD.Print($"screenshot {_screenshotPath} {saved} tick={World.Tick} hash={_run.LastHash:x16}");
            GetTree().Quit();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_run is null)
        {
            return;
        }

        if (@event is InputEventMouseButton { Pressed: true } mouse)
        {
            Vector2 at = GetLocalMousePosition();
            if (mouse.ButtonIndex == MouseButton.Left)
            {
                _selectedArmy = ArmyAt(at);
            }
            else if (mouse.ButtonIndex == MouseButton.Right && _selectedArmy >= 0 && _run.AwaitingBattle is null)
            {
                int region = RegionAt(at);
                if (region >= 0)
                {
                    _run.March(_selectedArmy, World.RegionData(region).Id);
                }
            }

            return;
        }

        if (@event is not InputEventKey { Pressed: true, Echo: false } key)
        {
            return;
        }

        if (_run.AwaitingBattle is { } waiting)
        {
            if (key.Keycode is Key.Enter or Key.KpEnter)
            {
                CampaignHandoff.Open(_run, waiting);
                GetTree().ChangeSceneToFile(Main.BattleScenePath);
            }
            else if (key.Keycode == Key.A)
            {
                _run.AutoResolve(waiting);
            }
            else if (key.Keycode == Key.Escape)
            {
                GetTree().Quit();
            }

            return;
        }

        switch (key.Keycode)
        {
            case Key.Space:
                if (_run.Speed > 0)
                {
                    _pausedSpeed = _run.Speed;
                    _run.Speed = 0;
                }
                else
                {
                    _run.Speed = _pausedSpeed;
                }

                break;
            case Key.Key1:
                _run.Speed = 1;
                break;
            case Key.Key2:
                _run.Speed = 8;
                break;
            case Key.Key3:
                _run.Speed = 32;
                break;
            case Key.Tab:
                SelectNextArmy();
                break;
            case Key.H:
                if (_selectedArmy >= 0)
                {
                    _run.Halt(_selectedArmy);
                }

                break;
            case Key.Escape:
                GetTree().Quit();
                break;
            default:
                break;
        }
    }

    public override void _Draw()
    {
        if (_run is null)
        {
            return;
        }

        DrawRect(new Rect2(0, 0, ViewWidth, ViewHeight), Parchment);
        Rect2 frame = MapArea.Grow(18);
        DrawRect(frame, MapFill);
        DrawRect(frame, Ink, filled: false, width: 2);
        DrawLinks();
        DrawSelectedPath();
        DrawRegions();
        DrawBattles();
        DrawArmies();
    }

    private void LayOutRegions()
    {
        int n = World.RegionCount;
        _regionPixels = new Vector2[n];
        float minX = float.MaxValue;
        float minY = float.MaxValue;
        float maxX = float.MinValue;
        float maxY = float.MinValue;
        for (int r = 0; r < n; r++)
        {
            MapPoint p = World.RegionData(r).Position;
            minX = Math.Min(minX, p.X);
            minY = Math.Min(minY, p.Y);
            maxX = Math.Max(maxX, p.X);
            maxY = Math.Max(maxY, p.Y);
        }

        float scale = Math.Min(MapArea.Size.X / Math.Max(1, maxX - minX), MapArea.Size.Y / Math.Max(1, maxY - minY));
        var span = new Vector2((maxX - minX) * scale, (maxY - minY) * scale);
        Vector2 origin = MapArea.Position + (MapArea.Size - span) / 2;
        for (int r = 0; r < n; r++)
        {
            MapPoint p = World.RegionData(r).Position;
            _regionPixels[r] = (origin + new Vector2((p.X - minX) * scale, (p.Y - minY) * scale)).Round();
        }
    }

    /// <summary>Converts a map position to pixels with the same fit as the regions.</summary>
    private Vector2 ToPixels(FixVec2 position)
    {
        // Interpolate along the army's link using the region pixels, so armies stay on the drawn roads.
        return new Vector2((float)position.X.ToDouble(), (float)position.Y.ToDouble());
    }

    private void PlaceArmies()
    {
        _armyPixels.Clear();
        _stackAt.Clear();
        IReadOnlyList<Army> armies = World.Armies;
        for (int i = 0; i < armies.Count; i++)
        {
            Army army = armies[i];
            if (!army.IsAlive)
            {
                continue;
            }

            Vector2 at;
            int stackKey;
            if (army.Node >= 0)
            {
                at = _regionPixels[army.Node];
                stackKey = army.Node;
            }
            else
            {
                Vector2 from = _regionPixels[army.EdgeFrom];
                Vector2 to = _regionPixels[army.EdgeTo];
                Fix64 length = World.LinkLength(army.EdgeFrom, army.EdgeTo);
                float t = length.Sign > 0 ? (float)(army.Progress / length).ToDouble() : 0f;
                at = from.Lerp(to, Math.Clamp(t, 0f, 1f));
                stackKey = 1000 + Math.Min(army.EdgeFrom, army.EdgeTo) * 100 + Math.Max(army.EdgeFrom, army.EdgeTo);
            }

            _stackAt.TryGetValue(stackKey, out int stacked);
            _stackAt[stackKey] = stacked + 1;
            at += new Vector2(stacked * 9 - 6, -13 - stacked * 3);
            _armyPixels[army.Id] = at.Round();
        }
    }

    private int RegionAt(Vector2 point)
    {
        int best = -1;
        float bestDistance = 16f;
        for (int r = 0; r < _regionPixels.Length; r++)
        {
            float distance = _regionPixels[r].DistanceTo(point);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = r;
            }
        }

        return best;
    }

    private int ArmyAt(Vector2 point)
    {
        int best = -1;
        float bestDistance = ArmyPickRadius;
        foreach ((int id, Vector2 at) in _armyPixels)
        {
            Army? army = World.ArmyById(id);
            if (army is null || army.Faction != _run!.PlayerFaction)
            {
                continue;
            }

            float distance = at.DistanceTo(point);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = id;
            }
        }

        return best;
    }

    private void SelectNextArmy()
    {
        IReadOnlyList<Army> armies = World.Armies;
        int start = 0;
        for (int i = 0; i < armies.Count; i++)
        {
            if (armies[i].Id == _selectedArmy)
            {
                start = i + 1;
                break;
            }
        }

        for (int step = 0; step < armies.Count; step++)
        {
            Army army = armies[(start + step) % armies.Count];
            if (army.IsAlive && army.Faction == _run!.PlayerFaction)
            {
                _selectedArmy = army.Id;
                return;
            }
        }
    }

    private void DrawLinks()
    {
        for (int r = 0; r < World.RegionCount; r++)
        {
            foreach (RegionLink link in World.RegionData(r).Neighbours)
            {
                int other = World.RegionIndexOf(link.Region);
                if (other < r)
                {
                    continue;
                }

                Vector2 a = _regionPixels[r];
                Vector2 b = _regionPixels[other];
                if (link.Road)
                {
                    DrawLine(a, b, RoadEdge, 5);
                    DrawLine(a, b, RoadFill, 2);
                }
                else
                {
                    DrawLine(a, b, Track, 2);
                }
            }
        }
    }

    private void DrawSelectedPath()
    {
        Army? army = _selectedArmy >= 0 ? World.ArmyById(_selectedArmy) : null;
        if (army is null || !army.IsAlive || army.Path.Count == 0 || !_armyPixels.TryGetValue(army.Id, out Vector2 from))
        {
            return;
        }

        Vector2 at = from + new Vector2(0, 13);
        for (int i = 0; i < army.Path.Count; i++)
        {
            Vector2 next = _regionPixels[army.Path[i]];
            DrawDashedLine(at, next, PathColor, 2, 4);
            at = next;
        }
    }

    private void DrawRegions()
    {
        for (int r = 0; r < World.RegionCount; r++)
        {
            Region data = World.RegionData(r);
            RegionState state = World.Regions[r];
            Vector2 p = _regionPixels[r];
            float radius = data.Capital ? 11 : 8;
            Color owner = state.Owner >= 0 && _factionColor.TryGetValue(state.Owner, out Color c) ? c : Neutral;
            DrawCircle(p, radius + 2, Ink);
            DrawCircle(p, radius, owner);
            DrawCircle(p, radius - 3, TerrainColor(data.Terrain));
            if (state.CapturingFaction >= 0 && _factionColor.TryGetValue(state.CapturingFaction, out Color capturing))
            {
                float t = Math.Clamp(state.CaptureTicks / (float)World.CaptureTicksRequired(r), 0f, 1f);
                DrawArc(p, radius + 5, -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * t, 32, capturing, 2);
            }

            if (r == _hoverRegion)
            {
                DrawArc(p, radius + 5, 0, Mathf.Tau, 32, Selection, 1);
            }

            string mark = data.Capital ? "★" : data.City.Walls.ToString(CultureInfo.InvariantCulture);
            DrawString(PixelFont.Small, new Vector2(p.X - 10, p.Y + 4), mark, HorizontalAlignment.Center, 20, PixelFont.SmallSize, Ink);
            DrawString(PixelFont.Small, new Vector2(p.X - 40, p.Y + radius + 12), data.Names.Ko, HorizontalAlignment.Center, 80, PixelFont.SmallSize, Ink);
        }
    }

    private void DrawBattles()
    {
        foreach (PendingBattle battle in World.PendingBattles)
        {
            Vector2 p = _regionPixels[battle.Region] + new Vector2(0, -26);
            DrawLine(p + new Vector2(-6, -6), p + new Vector2(6, 6), BattleColor, 2);
            DrawLine(p + new Vector2(6, -6), p + new Vector2(-6, 6), BattleColor, 2);
            DrawString(PixelFont.Small, new Vector2(p.X - 20, p.Y - 9), "전투", HorizontalAlignment.Center, 40, PixelFont.SmallSize, BattleColor);
        }
    }

    private void DrawArmies()
    {
        IReadOnlyList<Army> armies = World.Armies;
        for (int i = 0; i < armies.Count; i++)
        {
            Army army = armies[i];
            if (!army.IsAlive || !_armyPixels.TryGetValue(army.Id, out Vector2 at))
            {
                continue;
            }

            Color color = _factionColor.TryGetValue(army.Faction, out Color c) ? c : Neutral;
            ImageTexture? sheet = _sprites?.ForGeneral(army.Culture);
            if (sheet is not null && _sprites is not null)
            {
                int size = _sprites.FrameSize;
                DrawTextureRectRegion(sheet, new Rect2(at.X - size / 2f, at.Y - size + 4, size, size), _sprites.FrameRect(0));
            }
            else
            {
                DrawRect(new Rect2(at.X - 4, at.Y - 10, 8, 10), color);
            }

            DrawRect(new Rect2(at.X - 7, at.Y + 4, 14, 3), Ink);
            DrawRect(new Rect2(at.X - 6, at.Y + 5, 12, 1), color);
            string label = army.Strength.ToString(CultureInfo.InvariantCulture);
            DrawString(PixelFont.Small, new Vector2(at.X - 20, at.Y - 12), label, HorizontalAlignment.Center, 40, PixelFont.SmallSize, Ink);
            if (army.Id == _selectedArmy)
            {
                DrawArc(at + new Vector2(0, -2), 11, 0, Mathf.Tau, 24, Selection, 1);
            }

            if (army.State == ArmyState.InBattle)
            {
                DrawArc(at + new Vector2(0, -2), 9, 0, Mathf.Tau, 16, BattleColor, 1);
            }
        }
    }

    private void BuildHud()
    {
        var layer = new CanvasLayer();
        AddChild(layer);
        _hud = new Label { Position = new Vector2(4, 3) };
        _info = new Label { Position = new Vector2(510, 56), Size = new Vector2(126, 190), AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _log = new Label { Position = new Vector2(12, 268) };
        _help = new Label
        {
            Position = new Vector2(4, 346),
            Text = "좌클릭 부대 · 우클릭 지역으로 행군 · H 정지 · Tab 다음 부대 · Space 멈춤 · 1/2/3 속도 · Esc 종료",
        };
        PixelFont.Apply(_hud);
        PixelFont.Apply(_info, small: true);
        PixelFont.Apply(_log, small: true);
        PixelFont.Apply(_help, small: true);
        layer.AddChild(_hud);
        layer.AddChild(_info);
        layer.AddChild(_log);
        layer.AddChild(_help);

        var style = new StyleBoxFlat { BgColor = new Color("#1b1b24"), BorderColor = new Color("#efe6d0") };
        style.SetBorderWidthAll(2);
        _prompt = new Panel
        {
            Position = new Vector2((ViewWidth - PromptWidth) / 2f, (ViewHeight - PromptHeight) / 2f),
            Size = new Vector2(PromptWidth, PromptHeight),
            Visible = false,
        };
        _prompt.AddThemeStyleboxOverride("panel", style);
        _promptText = new Label { Position = new Vector2(12, 10), Size = new Vector2(PromptWidth - 24, PromptHeight - 20), AutowrapMode = TextServer.AutowrapMode.WordSmart };
        PixelFont.Apply(_promptText);
        _prompt.AddChild(_promptText);
        layer.AddChild(_prompt);
    }

    private void UpdateHud()
    {
        CampaignRun run = _run!;
        int owned = 0;
        for (int r = 0; r < World.RegionCount; r++)
        {
            if (World.Regions[r].Owner == run.PlayerFaction)
            {
                owned++;
            }
        }

        string speed = run.Speed == 0 ? "멈춤" : $"{run.Speed}×";
        string mode = run.Autoplay ? " · 자동" : string.Empty;
        string winner = run.Winner >= 0 ? $"   국경 전쟁 끝: {run.FactionName(run.Winner)} 승리" : string.Empty;
        _hud!.Text = $"{CampaignRun.Clock(World.Tick)} · 속도 {speed}{mode} · {run.FactionName(run.PlayerFaction)} 영토 {owned}/{World.RegionCount} · hash {run.LastHash:x8}{winner}";

        var info = new StringBuilder();
        Army? army = _selectedArmy >= 0 ? World.ArmyById(_selectedArmy) : null;
        if (army is not null)
        {
            string where = army.Node >= 0
                ? run.RegionName(army.Node)
                : $"{run.RegionName(army.EdgeFrom)} → {run.RegionName(army.EdgeTo)}";
            info.Append(run.ArmyName(army.Id)).Append(" / 정원 ").Append(army.FullStrength).Append('\n');
            info.Append(StateName(army.State)).Append(' ').Append(where).Append('\n');
            info.Append("식량 ").Append(army.Food.FloorToInt()).Append("일 · 사기 ").Append(army.Morale.FloorToInt()).Append(" · 피로 ").Append(army.Fatigue.FloorToInt()).Append('\n');
            info.Append("전투 ").Append(army.Victories).Append('/').Append(army.Battles).Append('\n');
            foreach (ArmySquad squad in army.Squads)
            {
                info.Append(_content!.GetUnit(squad.Unit).Names.Ko).Append(' ').Append(squad.Count).Append('\n');
            }
        }
        else if (_hoverRegion >= 0)
        {
            Region data = World.RegionData(_hoverRegion);
            RegionState state = World.Regions[_hoverRegion];
            info.Append(data.Names.Ko).Append(data.Capital ? " (수도)" : string.Empty).Append('\n');
            info.Append(TerrainName(data.Terrain)).Append(" · 성벽 ").Append(data.City.Walls).Append('\n');
            info.Append("식량 ").Append(state.Food).Append('/').Append(data.Food).Append(" · 징집병 ").Append(state.Recruits).Append('\n');
            info.Append("주인 ").Append(run.FactionName(state.Owner)).Append('\n');
            if (state.CapturingFaction >= 0)
            {
                info.Append(run.FactionName(state.CapturingFaction)).Append(" 점령 중 ").Append(state.CaptureTicks * 100 / World.CaptureTicksRequired(_hoverRegion)).Append('%').Append('\n');
            }
        }
        else
        {
            info.Append("부대를 고르면 상태가, 지역에 마우스를 올리면 정보가 나온다");
        }

        _info!.Text = info.ToString().TrimEnd();

        IReadOnlyList<string> chronicle = run.Chronicle;
        var log = new StringBuilder();
        for (int i = Math.Max(0, chronicle.Count - 5); i < chronicle.Count; i++)
        {
            log.Append(chronicle[i]).Append('\n');
        }

        _log!.Text = log.Length > 0 ? log.ToString().TrimEnd() : "연대기: 아직 아무 일도 없다";
    }

    private void UpdatePrompt()
    {
        PendingBattle? waiting = _run!.AwaitingBattle;
        _prompt!.Visible = waiting is not null;
        if (waiting is null)
        {
            return;
        }

        _promptText!.Text =
            $"조우! {_run.RegionName(waiting.Region)}에서 {_run.ArmyName(waiting.ArmyA)}이(가) {_run.ArmyName(waiting.ArmyB)}과(와) 맞섰다\n\n"
            + "Enter 직접 지휘(전장으로)   A 자동 전투";
    }

    private static Color TerrainColor(Terrain terrain) => terrain switch
    {
        Terrain.Plain => new Color("#d9cd92"),
        Terrain.River => new Color("#8fb3c4"),
        Terrain.Coast => new Color("#9cc3cf"),
        Terrain.Forest => new Color("#6f8f5a"),
        Terrain.Hills => new Color("#b8a06c"),
        Terrain.Mountain => new Color("#a09890"),
        Terrain.Steppe => new Color("#d8c98a"),
        Terrain.Desert => new Color("#e3cc8e"),
        Terrain.Jungle => new Color("#4f7f4a"),
        _ => new Color("#cccccc"),
    };

    private static string TerrainName(Terrain terrain) => terrain switch
    {
        Terrain.Plain => "평야",
        Terrain.River => "강가",
        Terrain.Coast => "바닷가",
        Terrain.Forest => "숲",
        Terrain.Hills => "구릉",
        Terrain.Mountain => "산악",
        Terrain.Steppe => "초원",
        Terrain.Desert => "사막",
        Terrain.Jungle => "밀림",
        _ => terrain.ToString(),
    };

    private static string StateName(ArmyState state) => state switch
    {
        ArmyState.Idle => "주둔",
        ArmyState.Marching => "행군",
        ArmyState.InBattle => "교전",
        _ => "전멸",
    };
}
